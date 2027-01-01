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
    /// <param name="Page">The only page it belongs to, or null for all of them.</param>
    /// <param name="At">Its place on that page, or null for the bar at the top.</param>
    internal sealed record Entry(string ModId, string Caption, Action OnClick, Func<bool>? Visible, string? Page = null, ButtonColor Color = ButtonColor.Green, Vector2? At = null)
    {
        internal NativeButton? OnPage;
        internal string Text => Translations.Of(ModId).Text(Caption);
    }

    private const float Height = 36f, Gap = 8f;
    private static readonly List<Entry> Entries = new();
    private static RectTransform? _bar;
    private static string _shown = "";

    /// <summary>Adds a button. It hides by itself in the main menu, in a watched match and while the options menu is open.</summary>
    /// <param name="visible">Checked a few times a second. Leave it out to always show the button.</param>
    public static void Add(string modId, string caption, Action onClick, Func<bool>? visible = null) => Add(new(modId, caption, onClick, visible));

    internal static void Add(Entry entry)
    {
        if (string.IsNullOrEmpty(entry.ModId)) throw new ArgumentException("Pass your plugin's id.");
        Entries.Add(entry);
        _page = default;
    }

    internal static void Redraw()
    {
        _shown = "\n"; // Never matches, so everything is drawn again.
        foreach (var entry in Entries)
        {
            if (entry.OnPage is { Exists: true } old) old.Remove();
            entry.OnPage = null;
        }
        _page = default;
    }

    private static (IntPtr Page, IntPtr About) _page; // Squad also shows other teams, and is then the same page about something else.
    private static int _frame;

    /// <summary>Runs at the end of every frame, so that a button goes in the same one as the page it belongs to.</summary>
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
        var page = GamePages.Current;
        var here = page == null ? new() : Entries.Where(e => (e.Page == null || e.Page == page) && IsVisible(e)).ToList();
        ShowOnPages(here);

        var show = ModMenu.IsOpen ? new() : here.Where(e => e.At == null).ToList();
        var now = string.Join("\n", show.Select(e => e.ModId + e.Text));
        if (now == _shown && (_bar != null || show.Count == 0)) return;
        _shown = now;
        Ui.Remove(_bar);
        _bar = null;
        if (show.Count == 0) return;

        // In the game's own bar, so windows cover them like the rest of it.
        _bar = Ui.Empty(MainWindows._instance._nameWindow.transform.parent.parent, "ScreenButtons");
        _bar.anchorMin = _bar.anchorMax = _bar.pivot = new Vector2(0.5f, 1f);
        _bar.anchoredPosition = new Vector2(190f, -22f); // Between the page title and the notifications.
        var x = 0f;
        foreach (var entry in show)
        {
            var button = NativeUi.Button(_bar, entry.Text, entry.OnClick, entry.Color);
            var width = button.Seen.x;
            button.Place(x, 0f, width, Height);
            x += width + Gap;
        }
        _bar.sizeDelta = new Vector2(x - Gap, Height);
    }

    /// <summary>Whether this is a button that a mod has put on a page.</summary>
    internal static bool IsOnPage(Transform part) => Entries.Exists(e => e.OnPage is { Exists: true } button && button.Rect == part);

    // These are part of their page, so they leave with it by themselves.
    private static void ShowOnPages(List<Entry> here)
    {
        foreach (var entry in Entries)
        {
            if (entry.At is not { } at) continue;
            var show = here.Contains(entry);
            if (show && entry.OnPage is not { Exists: true }) entry.OnPage = NativeUi.Button(MainWindows._instance._currentWindow.transform, entry.Text, entry.OnClick, entry.Color).Place(at.x, at.y);
            if (entry.OnPage is { Exists: true } button && entry.Page == GamePages.Current && button.Visible != show) button.Visible = show;
        }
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
