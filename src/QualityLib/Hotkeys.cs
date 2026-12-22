using System;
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

    /// <summary>
    /// Runs <paramref name="run"/> each time the key is pressed. Keys are ignored while the player is typing, or holding Ctrl, Alt or Shift.
    /// </summary>
    /// <param name="when">Return false to ignore the key for now. Leave it out to always react.</param>
    public static void Register(string modId, ConfigEntry<KeyCode> key, Action run, Func<bool>? when = null) => Registered.Add(modId, new(key, run, when));

    /// <summary>Hands the next key to the menu instead of running a hotkey.</summary>
    internal static void Listen(Action<KeyCode>? listener) => _listener = listener;

    internal static void Tick()
    {
        if (!Input.anyKeyDown) return;
        if (_listener is { } listener)
        {
            foreach (var key in Enum.GetValues<KeyCode>())
            {
                if (key is KeyCode.None or >= KeyCode.Mouse0 || !Input.GetKeyDown(key)) continue; // Past Mouse0 are mouse and controller buttons.
                _listener = null;
                listener(key);
                return;
            }
            return;
        }
        if (IsTyping() || Held(KeyCode.LeftControl, KeyCode.RightControl) || Held(KeyCode.LeftAlt, KeyCode.RightAlt) || Held(KeyCode.LeftShift, KeyCode.RightShift)) return;
        Run(Input.GetKeyDown);
    }

    internal static void Run(Func<KeyCode, bool> pressed)
    {
        Registered.Each(hotkey =>
        {
            var key = hotkey.Key.Value;
            if (key != KeyCode.None && pressed(key) && hotkey.When?.Invoke() != false) hotkey.Run();
        });
    }

    private static bool Held(KeyCode left, KeyCode right) => Input.GetKey(left) || Input.GetKey(right);

    private static bool IsTyping()
    {
        var selected = EventSystem.current?.currentSelectedGameObject;
        return selected != null && selected.GetComponent<TMP_InputField>()?.isFocused == true;
    }
}

/// <summary>DOTween's own updater runs on every screen, so it does the ticking and no component has to be added to the game.</summary>
[HarmonyPatch(typeof(DG.Tweening.Core.DOTweenComponent), "Update")]
internal static class FramePatch
{
    private static int _frame;

    private static void Postfix()
    {
        Ui.Safely("game events", GameEvents.Tick);
        Ui.Safely("the skip report", Skips.Tick);
        Ui.Safely("messages", Messages.Tick);
        Ui.Safely("keys", Hotkeys.Tick);
        Ui.Safely("shop locks", ShopLockPatch.Refresh);
        if (++_frame % 15 != 0) return;
        Ui.Safely("screen buttons", ScreenButtons.Refresh);
        Ui.Safely("the settings button", SettingsButton.Refresh);
    }
}
