using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace QualityLib;

/// <summary>Runs something when the player presses a key. Let them choose the key with <see cref="MenuPage.Key"/>.</summary>
public static class Hotkeys
{
    private sealed record Hotkey(ConfigEntry<KeyCode> Key, Action Run, Func<bool>? When);

    private static readonly Rules<Hotkey> Registered = new("hotkey");
    private static Action<KeyCode>? _listener;
    private static int _escapeFrame = -1;

    /// <summary>Whether Tab moves between text boxes while editing. On by default.</summary>
    public static bool TabBetweenFields { get; set; } = true;

    /// <summary>
    /// Runs <paramref name="run"/> each time the key is pressed. Keys are ignored while the player is typing, or holding Ctrl, Alt or Shift.
    /// </summary>
    /// <param name="when">Return false to ignore the key for now. Leave it out to always react.</param>
    public static void Register(string modId, ConfigEntry<KeyCode> key, Action run, Func<bool>? when = null) => Registered.Add(modId, new(key, run, when));

    /// <summary>Hands the next key to the menu instead of running a hotkey.</summary>
    internal static void Listen(Action<KeyCode>? listener) => _listener = listener;

    // The input field can finish cancelling before our Update sees the key.
    internal static void EndEdit()
    {
        if (Input.GetKeyDown(KeyCode.Escape)) _escapeFrame = Time.frameCount;
    }

    internal static bool BlocksEscape => _escapeFrame == Time.frameCount || ModMenu.IsOpen && Input.GetKeyDown(KeyCode.Escape);

    internal static void Tick()
    {
        if (Input.anyKeyDown) Run(Input.GetKeyDown);
    }

    internal static void Run(Func<KeyCode, bool> pressed, Func<KeyCode, bool>? held = null)
    {
        var isHeld = held ?? Input.GetKey;
        if (pressed(KeyCode.Escape))
        {
            if (_escapeFrame == Time.frameCount) return;
            if (MenuWindow.Current is { } menu)
            {
                _escapeFrame = Time.frameCount;
                if (IsTyping() || menu.CloseList() || menu.CloseFeedback()) return;
                if (_listener == null) { menu.Close(); return; }
            }
            else if (!IsTyping() && (HomeEditor.Escape() || ModPages.GoBack() || MailWindow.Escape())) { _escapeFrame = Time.frameCount; return; }
        }
        if (_listener is { } listener)
        {
            foreach (var key in Enum.GetValues<KeyCode>())
            {
                if (key is KeyCode.None or >= KeyCode.Mouse0 || !pressed(key)) continue; // Past Mouse0 are mouse and controller buttons.
                _listener = null;
                listener(key);
                return;
            }
            return;
        }
        if (FocusedField() is { } field)
        {
            if (TabBetweenFields && pressed(KeyCode.Tab) && !pressed(KeyCode.Escape) && !pressed(KeyCode.Return)
                && !pressed(KeyCode.KeypadEnter) && !Held(KeyCode.LeftControl, KeyCode.RightControl) && !Held(KeyCode.LeftAlt, KeyCode.RightAlt))
                TextFieldTab.Queue(field, Held(KeyCode.LeftShift, KeyCode.RightShift));
            return;
        }
        if (Held(KeyCode.LeftControl, KeyCode.RightControl) || Held(KeyCode.LeftAlt, KeyCode.RightAlt) || Held(KeyCode.LeftShift, KeyCode.RightShift)) return;
        if (HomeEditor.IsOpen) return; // A key could open another page in the middle of a drag.
        Registered.Each(hotkey =>
        {
            var key = hotkey.Key.Value;
            if (key != KeyCode.None && pressed(key) && hotkey.When?.Invoke() != false) hotkey.Run();
        });

        bool Held(KeyCode left, KeyCode right) => isHeld(left) || isHeld(right);
    }

    internal static bool IsTyping() => FocusedField() != null;

    private static TMP_InputField? FocusedField()
    {
        var selected = EventSystem.current?.currentSelectedGameObject;
        var field = selected != null ? selected.GetComponent<TMP_InputField>() : null;
        return field != null && field.isFocused ? field : null;
    }
}

/// <summary>These windows poll Escape themselves. They can run before our Update or after it closed the menu.</summary>
internal static class EscapePatch
{
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        // The game also receives Cancel from Unity's event system on the selected dropdown.
        yield return AccessTools.DeclaredMethod(typeof(StyledDropdown), nameof(StyledDropdown.OnCancel));
        foreach (var type in new[]
        {
            typeof(CloudModalKeys), typeof(CoreBreakWarningKeys), typeof(RosterBuyoutWindowCloser),
            typeof(StickerZoomWindowKeys), typeof(StyledDropdownCloser), typeof(TrophyRoomWindow),
            typeof(UserComparePickerCloser), typeof(UserComparisonWindowCloser), typeof(UserContextMenuCloser),
        })
            yield return AccessTools.DeclaredMethod(type, "Update") ?? throw new MissingMethodException(type.Name, "Update");
    }

    private static bool Prefix()
    {
        try { return !Hotkeys.BlocksEscape; }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check Escape: {e}"); return true; }
    }
}

/// <summary>DOTween's own updater runs on every screen, so it does the ticking and no component has to be added to the game.</summary>
[HarmonyPatch(typeof(DG.Tweening.Core.DOTweenComponent), "Update")]
internal static class FramePatch
{
    private static void Postfix()
    {
        Ui.Safely("the game's language", Translations.Tick);
        Ui.Safely("game events", GameEvents.Tick);
        Ui.Safely("Continue after budget and squad changes", DayAdvance.RefreshIfChanged);
        Ui.Safely("windows when a day begins", DayAdvance.CloseWindows);
        Autosaves.Tick();
        Ui.Safely("the skip report", Skips.Tick);
        Ui.Safely("messages", Messages.Tick);
        Ui.Safely("keys", Hotkeys.Tick);
        Ui.Safely("the shop being off", ShopOff.Tick);
        Ui.Safely("shop locks", ShopLockPatch.Refresh);
        Ui.Safely("shop shortcuts", ShopCart.Tick);
        Ui.Safely("the last matches", RecentMatches.Tick);
        Ui.Safely("Home panels", HomePanels.Tick);
        Ui.Safely("the rest of a table", Panel.DrawWaiting);
        Panel.DrawSeen();
        Ui.Safely("the numbers on medals", Honours.DrawNumbers); // After what draws pictures.
        Ui.Safely("pages", ModPages.Tick);
        Ui.Safely("parts of the game's pages", GameParts.Tick);
        Ui.Safely("the cloth of a flag", FlagCloth.Tick);
        MailWindow.Tick();
        Ui.Safely("the card of a graph", GraphCard.Tick);
        Ui.Safely("a tooltip", Tooltips.Tick);
        Ui.Safely("past years", Seasons.Tick);
        Ui.Safely("the top 20 email", TopPlayerEmails.Tick);
        Ui.Safely("the card in an email", EmailCards.Tick);
        Ui.Safely("the card in a report email", ReportEmails.Tick);
        Ui.Safely("the maps of a career", InDepth.Tick);
        Ui.Safely("the tournaments of a career", Statistics.Tick);
        Ui.Safely("screen buttons", ScreenButtons.Tick);
        Ui.Safely("panels before a match", MatchPanels.Tick);
        Ui.Safely("windows", NativeWindow.Tick);
        GamePages.Tick();
    }
}
