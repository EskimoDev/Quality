using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>
/// Says in the offer windows and on a player's page that they have announced retirement. The game lets you pay for them without a word.
/// It only reads, so offers stay as they are.
/// </summary>
internal static class RetiringNotice
{
    internal const string Name = "QualityRetiring";
    private static int _warned;

    internal static bool Enabled { get; set; } = true; // The test tools also open the same windows with the fix off.

    internal static void Attach() => Plugin.Need(Mark("the line about players who retire"), typeof(ContractOfferRetiringPatch), typeof(TransferOfferRetiringPatch), typeof(PlayerPageRetiringPatch));

    internal static void Warn(string reason)
    {
        if (Interlocked.Exchange(ref _warned, 1) == 0) Plugin.Logger.LogWarning($"Could not show that a player has announced retirement. {reason}");
    }

    /// <summary>The line for a player of another club or without one, or null.</summary>
    internal static string? TextFor(DataUser? user)
    {
        if (!Enabled || user?.TryCast<DataPlayer>() is not { WillRetire: true, Retired: false } player) return null;
        if (!string.IsNullOrEmpty(player.TeamId) && DataTeam.IsOwnedByUser(player.TeamId)) return null;
        // Everyone gets a day, but under contract the game only keeps to it for an early retirement. The others play out any contract they sign.
        var day = new DateTime(player.RetirementLeaveDate.Ticks).Date;
        return player.IsEarlyRetirement && day >= new DateTime(GlobalValues.CurrentDate.Ticks).Date
            ? T($"Has announced retirement, retires on {day:d MMM yyyy}") : T("Has announced retirement");
    }

    /// <summary>Puts the line above the window, where nothing of the game's can be under it.</summary>
    /// <param name="field">A field of the window, and the advice is another part of it. The frame around both is the window the player sees.</param>
    internal static void Show(Component popup, Component field, Component advice, TMP_FontAsset font, DataUser? user)
    {
        foreach (var old in popup.GetComponentsInChildren<RectTransform>(true).Where(r => r.name == Name).ToList()) UnityEngine.Object.DestroyImmediate(old.gameObject);
        if (TextFor(user) is not { } line) return;
        Ui.Font ??= font;

        const float height = 40f, gap = 8f;
        var frame = Frame(popup.transform, field.transform, advice.transform);
        var box = Ui.Framed(frame != null ? frame : popup.transform, Name, Ui.Kind.Window);
        box.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        box.GetComponent<Image>().raycastTarget = false;
        var text = Ui.Text(box, line, 18f, Look.Amber, TextAlignmentOptions.Center);
        text.textWrappingMode = TextWrappingModes.NoWrap;
        Ui.Fill(text.rectTransform, 0f);
        box.anchorMin = box.anchorMax = new Vector2(0.5f, 1f);
        box.pivot = new Vector2(0.5f, frame != null ? 0f : 1f);
        box.anchoredPosition = new Vector2(0f, frame != null ? gap : -gap);
        box.sizeDelta = new Vector2(Mathf.Ceil(text.GetPreferredValues(line, 1000f, 0f).x) + 40f, height);
    }

    /// <summary>The largest part around both that still leaves room above it, or null if they only share one that fills the screen.</summary>
    private static RectTransform? Frame(Transform popup, Transform field, Transform advice)
    {
        var canvas = popup.GetComponentInParent<Canvas>(true);
        if (canvas == null) return null;
        var most = canvas.rootCanvas.GetComponent<RectTransform>().rect.height * 0.85f;
        RectTransform? frame = null;
        for (var part = field.parent; part != null; part = part == popup ? null : part.parent)
            if (advice.IsChildOf(part) && part.GetComponent<RectTransform>() is { } rect && rect != null && rect.rect.height > 0f && rect.rect.height <= most) frame = rect;
        return frame;
    }
}

/// <summary>Every way to open the contract offer window ends up here.</summary>
[HarmonyPatch(typeof(ContractOfferPopup), nameof(ContractOfferPopup.SetupWindow))]
internal static class ContractOfferRetiringPatch
{
    private static void Postfix(ContractOfferPopup __instance)
    {
        try { RetiringNotice.Show(__instance, __instance._wageTxt, __instance._scout, __instance._startDateTxt.font, __instance._user); }
        catch (Exception e) { RetiringNotice.Warn(e.Message); }
    }
}

/// <summary>The game keeps one window for bids, replies and listing your own players, so all three clear the line.</summary>
[HarmonyPatch]
internal static class TransferOfferRetiringPatch
{
    private static IEnumerable<MethodBase> TargetMethods() => new[]
    {
        nameof(TransferOfferPopup.Init), nameof(TransferOfferPopup.InitByOffer), nameof(TransferOfferPopup.InitForListing),
    }.Select(name => AccessTools.Method(typeof(TransferOfferPopup), name));

    private static void Postfix(TransferOfferPopup __instance)
    {
        try { RetiringNotice.Show(__instance, __instance._feeTxt, __instance._scoutRecomendation, __instance._feeTxt.textComponent.font, __instance._user); }
        catch (Exception e) { RetiringNotice.Warn(e.Message); }
    }
}

/// <summary>The page has a line for what a retired player does now. The game empties and hides it for everyone else each time, just before this.</summary>
[HarmonyPatch(typeof(PlayerOverview), nameof(PlayerOverview.ShowNowStaff))]
internal static class PlayerPageRetiringPatch
{
    private static void Postfix(PlayerOverview __instance, DataPlayer player)
    {
        try
        {
            if (RetiringNotice.TextFor(player) is not { } line) return;
            var text = __instance._nowStaffText;
            if (text == null) { RetiringNotice.Warn("The player's page has no place for it."); return; }
            // After a retired player the line still leads to their staff page. The game sets the link again when it needs it.
            if (text.GetComponent<ProfileLinkButton>() is { } link && link != null) link._linkId = "";
            text.text = line;
            text.gameObject.SetActive(true);
        }
        catch (Exception e) { RetiringNotice.Warn(e.Message); }
    }
}
