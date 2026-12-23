using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>Small buttons at the top of the screen while a career is open.</summary>
public static class ScreenButtons
{
    private sealed record Entry(string ModId, string Caption, Action OnClick, Func<bool>? Visible);

    private const float MinWidth = 120f, Height = 36f, Gap = 8f;
    private static readonly List<Entry> Entries = new();
    private static RectTransform? _bar;
    private static string _shown = "";

    /// <summary>Adds a button. It hides by itself in the main menu, in a watched match and while the options menu is open.</summary>
    /// <param name="visible">Checked a few times a second. Leave it out to always show the button.</param>
    public static void Add(string modId, string caption, Action onClick, Func<bool>? visible = null)
    {
        if (string.IsNullOrEmpty(modId)) throw new ArgumentException("Pass your plugin's id.", nameof(modId));
        Entries.Add(new(modId, caption, onClick, visible));
    }

    internal static void Redraw() => _shown = "\n"; // Never matches, so everything is drawn again.

    private static (IntPtr Page, IntPtr About) _page;
    private static int _frame;

    /// <summary>These buttons are not part of a page, so they have to go in the same frame as the page they belong to.</summary>
    internal static void Tick()
    {
        if (Entries.Count == 0) return;
        var windows = MainWindows._instance;
        var page = windows == null ? default : (windows._currentWindow?.Pointer ?? IntPtr.Zero, windows._currentWindowParams?.Pointer ?? IntPtr.Zero);
        // A window that opens on top hides them too, so look more often while there are any.
        if (page == _page && ++_frame % (_bar != null ? 3 : 15) != 0) return;
        _page = page;
        Refresh();
    }

    internal static void Refresh()
    {
        if (Entries.Count == 0) return;
        var show = !ModMenu.IsOpen && GamePages.IsOpen ? Entries.Where(IsVisible).ToList() : new();
        var now = string.Join("\n", show.Select(e => e.ModId + e.Caption));
        if (now == _shown && (_bar != null || show.Count == 0)) return;
        _shown = now;
        Ui.Remove(_bar);
        _bar = null;
        if (show.Count == 0) return;

        _bar = Ui.Empty(Overlay.Root, "ScreenButtons");
        _bar.anchorMin = _bar.anchorMax = _bar.pivot = new Vector2(0.5f, 1f);
        _bar.anchoredPosition = new Vector2(190f, -22f); // Between the page title and the notifications.
        var x = 0f;
        foreach (var entry in show)
        {
            var (rect, caption) = Ui.Button(_bar, entry.Caption, entry.Caption, Ui.Kind.Main, entry.OnClick);
            caption.fontSize = 18f;
            caption.textWrappingMode = TextWrappingModes.NoWrap;
            var width = Mathf.Max(MinWidth, Mathf.Ceil(caption.GetPreferredValues(caption.text, 1000f, 0f).x) + 36f);
            Ui.Place(rect, x, 0f, width, Height);
            x += width + Gap;
        }
        _bar.sizeDelta = new Vector2(x - Gap, Height);
    }

    private static bool IsVisible(Entry entry)
    {
        try { return entry.Visible?.Invoke() ?? true; }
        catch (Exception e) { Plugin.Logger.LogError($"{entry.ModId}: could not check a screen button. {e}"); return false; }
    }
}

/// <summary>A layer of its own above the game's screens, so nothing here depends on how those are built.</summary>
internal static class Overlay
{
    private static RectTransform? _root;

    internal static RectTransform Root
    {
        get
        {
            if (!HasFont()) throw new InvalidOperationException("The game's fonts are still loading.");
            if (_root != null) return _root;
            var go = new GameObject("QualityOverlay") { hideFlags = HideFlags.HideAndDontSave, layer = LayerMask.NameToLayer("UI") };
            UnityEngine.Object.DontDestroyOnLoad(go);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 20000;
            canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1; // Needed by the text.
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand; // The window always fits, whatever the screen's shape.
            go.AddComponent<GraphicRaycaster>();
            return _root = go.GetComponent<RectTransform>();
        }
    }

    internal static bool HasFont()
    {
        if (Ui.Font != null) return true;
        var settings = Resources.FindObjectsOfTypeAll<SettingsWindow>().FirstOrDefault(w => w._musicTxt != null && w._musicTxt.font != null);
        Ui.Font = (settings != null ? settings._musicTxt.font : Resources.FindObjectsOfTypeAll<TextMeshProUGUI>().FirstOrDefault(t => t.font != null)?.font)!;
        return Ui.Font != null;
    }
}
