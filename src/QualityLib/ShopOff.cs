using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>
/// What happens while <see cref="Shop.IsOff"/>. Gear stays owned and installed but adds nothing, nothing can be bought, sold or
/// installed, and nobody asks for gear or a better office. Only <see cref="Drop"/> changes anything that is saved.
/// While a save loads, the gear counts and nothing is dropped, as the game brings an older save up to date with it.
/// </summary>
internal static class ShopOff
{
    /// <summary>What everything of ours on the two pages is in.</summary>
    internal const string Name = "QualityShopOff";

    /// <summary>A page of the game while the notice is on it.</summary>
    private sealed class Cover
    {
        internal RectTransform Window = null!;
        internal RectTransform? Notice;
        internal string Language = "";
        internal readonly List<(CanvasGroup Group, float Alpha, bool Interactable, bool Blocks)> Hidden = new();
    }

    private static readonly Dictionary<string, Cover> Covers = new();
    // A career is known by its team list, which another save replaces.
    private static IntPtr _teams; // The loaded career's. Zero from the start of a load until the career is there.
    private static (bool Off, IntPtr Teams) _last;
    private static IntPtr _redraw; // The career a chat was taken out of, until the game has drawn that.
    private static bool _release; // Continue was greyed out for a waiting prompt when a chat was taken out.
    private static bool _rank; // The game's top 20 by strength has to be worked out again.
    private static float _retry;

    /// <summary>The shop is off, and the career that is loaded is there in full.</summary>
    internal static bool Applies => _teams != default && Shop.IsOff && DataTeams.List is { } teams && teams.Pointer == _teams;

    internal static bool About(DialogSubject subject) =>
        subject is DialogSubject.purchasing_new_peripherals or DialogSubject.player_complaints_about_office;

    /// <summary>Lets go of everything that waits for the career, as it is closed or about to be replaced.</summary>
    internal static void Forget() => (_teams, _last, _redraw, _rank, _release) = (default, default, default, false, false);

    /// <summary>
    /// Takes out what still waits about the two subjects, without the game's penalty: running promises are removed, open chats are
    /// marked as ended and read without an outcome, and queued chats are removed. Safe on the day thread, as it only changes data.
    /// </summary>
    internal static void Drop()
    {
        if (!Applies) return;

        // Only then is Continue ours to give back: another mod may have greyed it out while it saves.
        var calendar = CalendarController.Instance;
        var held = calendar != null && !calendar.IsDayInProgress && !calendar.IsContinueInteractable && ContinueLockPatch.SomethingIsWaiting();

        foreach (var promise in DataTalks.Promises.Snapshot())
        {
            if (!About(promise.Subject)) continue;
            DataTalks.RemovePromise(promise); // The game tells those who show promises.
            Plugin.Logger.LogInfo($"The shop is off: removed a promise about {promise.Subject}.");
        }

        foreach (var talk in DataTalks.Talks.Snapshot())
        {
            if (talk.IsEnd) continue;
            var messages = talk.Messages.Snapshot();
            if (messages.Count == 0 || messages[messages.Count - 1].Message is not { } last || !About(last.Subject)) continue;
            foreach (var message in messages)
                if (message.Message is { } said && About(said.Subject)) message.IsRead = true;
            // The field, not the property: the property applies the outcome. The game's CloseTalksNobodyCanAnswer does the same.
            talk._isEnd = true;
            _redraw = _teams;
            _release |= held;
            Plugin.Logger.LogInfo($"The shop is off: ended a chat about {last.Subject}.");
        }

        var pools = DataTalks.Pools;
        for (var i = pools.Count - 1; i >= 0; i--)
        {
            if (DataChatDialogs.ReturnChatDialogById(pools[i].IdDialog) is not { } dialog || !About(dialog.Subject)) continue;
            pools.RemoveAt(i);
            _redraw = _teams;
            Plugin.Logger.LogInfo($"The shop is off: removed a queued chat about {dialog.Subject}.");
        }
    }

    internal static void Tick()
    {
        if (!GameEvents.IsCareerOpen) Forget();
        var teams = GameEvents.LoadedTeams;
        if (teams == default) return;
        _teams = teams;

        var now = (Off: Shop.IsOff, Teams: teams);
        if (now != _last)
        {
            var before = _last;
            _last = now;
            Ui.Safely("turning the shop off or on", () => Changed(before.Off, now.Off, before.Teams == now.Teams));
        }
        if (_rank) Ui.Safely("ranking the players again", Rank);
        if (_redraw != default) Ui.Safely("refreshing the chats", Redraw);
        Pages(now.Off);
    }

    private static void Changed(bool wasOff, bool off, bool sameCareer)
    {
        if (!off && !wasOff) return;
        DataShopItems.InvalidateBonusCache();
        _rank = true; // A career that has just loaded ranked its players with the gear.
        Rank();
        if (off)
        {
            ShopOffer.Close();
            var order = PopupCreator.Instance?._orderPopup;
            if (order != null && order.gameObject.activeSelf) order.gameObject.SetActive(false);
            Drop();
        }
        // The pages are kept, so what they show has to be worked out again.
        if (sameCareer && wasOff != off) GamePages.Refresh();
    }

    /// <summary>Transfer prices are higher for the 20 strongest players, and the game keeps who they are until the market next moves.</summary>
    private static void Rank()
    {
        var calendar = CalendarController.Instance;
        if (calendar != null && calendar.IsDayInProgress) return; // The market may be reading it.
        _rank = false;
        if (DataPlayer._top20PowerIdsCache != null) DataPlayer.BeginTop20PowerCache();
    }

    /// <summary>
    /// After <see cref="Drop"/> has taken a chat, on the main thread. Only what shows chats is drawn again. The game's own notice of a
    /// new message is not sent, as on it the game also closes every other chat that nobody can answer, and drops queued ones.
    /// </summary>
    private static void Redraw()
    {
        if (_redraw != _teams) { (_redraw, _release) = (default, false); return; }
        var calendar = CalendarController.Instance;
        if (calendar == null || calendar.IsDayInProgress) return;
        _redraw = default;
        var release = _release;
        _release = false;

        foreach (var indicator in Resources.FindObjectsOfTypeAll<Indicator>())
            if (indicator.gameObject.scene.IsValid() && indicator._definition?.TryCast<UnreadTalkMessagesIndicatorDefinition>() != null)
                indicator.Renew();

        // The card of the newest unread chat beside Continue, set as the game's OnTalkMessage sets it.
        if (Native.Find<DayTaskVC>() is { } tasks && tasks._talkTaskView is { } card)
        {
            if (DataTalks.ReturnLastUnreadDialog() is not { } next) card.gameObject.SetActive(false);
            else card.Setup(next.UserId, next.User?.TryCast<DataPlayer>() != null ? ImageLoaderType.PLAYER : ImageLoaderType.STAFF);
            if (release) tasks.CheckContinueButtonState();
        }

        if (GamePages.Current == "talk") GamePages.Refresh();
        // The game greyed out Continue for what is gone now.
        if (release && !calendar.IsContinueInteractable && !ContinueLockPatch.SomethingIsWaiting()) calendar.SetButtonActive(true);
    }

    private static void Pages(bool off)
    {
        if (!off)
        {
            if (Covers.Count == 0) return;
            foreach (var cover in Covers.Values) Ui.Safely("giving a shop page back", () => Uncover(cover));
            Covers.Clear();
            return;
        }
        var current = GamePages.Current;
        if (current is not ("shop" or "basecamp") || Time.unscaledTime < _retry) return;
        try
        {
            var windows = MainWindows._instance;
            var page = current == "shop" ? windows._shop : windows._basecamp;
            if (page != null) Show(current, page.GetComponent<RectTransform>());
        }
        catch (Exception e)
        {
            _retry = Time.unscaledTime + 5f;
            Plugin.Logger.LogError($"Could not show that the shop is off: {e}");
        }
    }

    /// <summary>Hides what the game has on the page, every frame, as it can add to it, and puts the notice there.</summary>
    private static void Show(string name, RectTransform window)
    {
        if (!Covers.TryGetValue(name, out var cover) || cover.Window != window) Covers[name] = cover = new() { Window = window };
        if (cover.Notice == null || cover.Language != Translations.Language)
        {
            Ui.Remove(cover.Notice);
            cover.Notice = Notice(window);
            cover.Language = Translations.Language;
        }
        for (var i = 0; i < window.childCount; i++)
        {
            var child = window.GetChild(i);
            if (child.name == Name) continue;
            var group = child.GetComponent<CanvasGroup>() ?? child.gameObject.AddComponent<CanvasGroup>();
            if (!cover.Hidden.Exists(h => h.Group == group)) cover.Hidden.Add((group, group.alpha, group.interactable, group.blocksRaycasts));
            (group.alpha, group.interactable, group.blocksRaycasts) = (0f, false, false);
        }
    }

    private static RectTransform Notice(RectTransform window)
    {
        var root = Ui.Empty(window, Name);
        try
        {
            root.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Ui.Fill(root, 0f);
            var box = NativeUi.Panel(root, T("Shop turned off")).Rect;
            box.anchorMin = box.anchorMax = box.pivot = new Vector2(0.5f, 0.5f);
            box.anchoredPosition = Vector2.zero;
            box.sizeDelta = new Vector2(700f, 220f);
            NativeUi.Text(box, T("The shop is turned off in Quality's settings."), 22f).Place(30f, 66f, 640f, 60f);
            NativeUi.Text(box, T("Nothing you own is lost. It all works again when you turn the shop back on."), 18f, Tone.Soft)
                .Place(30f, 136f, 640f, 60f);
            return root;
        }
        catch
        {
            Ui.Remove(root);
            throw;
        }
    }

    private static void Uncover(Cover cover)
    {
        Ui.Remove(cover.Notice);
        foreach (var (group, alpha, interactable, blocks) in cover.Hidden)
            if (group != null) (group.alpha, group.interactable, group.blocksRaycasts) = (alpha, interactable, blocks);
    }
}

/// <summary>The game adds this to the player's own players only, so without it they are like everybody else's.</summary>
[HarmonyPatch(typeof(DataShopItems), nameof(DataShopItems.GetTotalBonus))]
internal static class GearOffPatch
{
    private static void Postfix(ref float __result)
    {
        try { if (ShopOff.Applies) __result = 0f; }
        catch (Exception e) { Plugin.Logger.LogError($"Could not leave out the gear bonus: {e}"); }
    }
}

/// <summary>Going back to a backup loads it from inside a career. The game clears its data just before.</summary>
[HarmonyPatch(typeof(SlotController), nameof(SlotController.ResetGameData))]
internal static class GearLoadPatch
{
    private static void Prefix()
    {
        try { ShopOff.Forget(); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not let go of the closed career: {e}"); }
    }
}

/// <summary>Everything that buys, sells, installs or opens the cart.</summary>
[HarmonyPatch]
internal static class ShopClosedPatch
{
    private static IEnumerable<MethodBase> TargetMethods() => new MethodBase[]
    {
        AccessTools.Method(typeof(ShopEngine), nameof(ShopEngine.BuyBucket)),
        AccessTools.Method(typeof(BasecampEngine), nameof(BasecampEngine.SellItem)),
        AccessTools.Method(typeof(DataShopItems), nameof(DataShopItems.AddToCart)),
        // The cards' ShowCart is the same code. PopupCreator.ShowCart is not patched: it shares its code with a light of the main scene.
        AccessTools.Method(typeof(ShopWindow_v2), nameof(ShopWindow_v2.ShowCart)),
        AccessTools.Method(typeof(PopupOrder), nameof(PopupOrder.Confirm)),
        AccessTools.Method(typeof(InventoryItemView), nameof(InventoryItemView.Equip)),
        AccessTools.Method(typeof(InventoryItemView), nameof(InventoryItemView.Sell)),
    };

    private static bool Prefix()
    {
        try { return !Shop.IsOff; }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check whether the shop is off: {e}"); return true; }
    }
}

/// <summary>Both only make a chat, so nothing else is lost by leaving them out.</summary>
[HarmonyPatch(typeof(TalkEventEngine), nameof(TalkEventEngine.CreateDialogBySubject))]
internal static class GearChatPatch
{
    private static bool Prefix(DialogSubject subject)
    {
        try { return !(Shop.IsOff && ShopOff.About(subject)); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check a new chat: {e}"); return true; }
    }
}

[HarmonyPatch(typeof(TalkEventEngine), nameof(TalkEventEngine.CreateDialog))]
internal static class GearDialogPatch
{
    private static bool Prefix(int idDialog)
    {
        try { return !(Shop.IsOff && DataChatDialogs.ReturnChatDialogById(idDialog) is { } dialog && ShopOff.About(dialog.Subject)); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check a new dialog: {e}"); return true; }
    }
}

[HarmonyPatch(typeof(TalkEventEngine), nameof(TalkEventEngine.CreatePromise))]
internal static class GearPromisePatch
{
    private static bool Prefix(DialogSubject subject)
    {
        try { return !(Shop.IsOff && ShopOff.About(subject)); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check a new promise: {e}"); return true; }
    }
}

/// <summary>Before the game ends unanswered chats, judges promises or starts queued chats.</summary>
[HarmonyPatch]
internal static class GearWaitingPatch
{
    private static IEnumerable<MethodBase> TargetMethods() => new MethodBase[]
    {
        AccessTools.Method(typeof(TalkEventEngine), nameof(TalkEventEngine.NextDay)),
        AccessTools.Method(typeof(TalkEventEngine), nameof(TalkEventEngine.CheckPromises)),
        AccessTools.Method(typeof(TalkEventEngine), nameof(TalkEventEngine.CreateDialogsByPool)),
    };

    private static void Prefix()
    {
        try { ShopOff.Drop(); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not drop the talk about gear and offices: {e}"); }
    }
}
