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

    private const float Width = 120f, Height = 36f, Gap = 8f;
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

    internal static void Refresh()
    {
        if (Entries.Count == 0) return;
        var show = !ModMenu.IsOpen && GamePages.IsOpen ? Entries.Where(IsVisible).ToList() : new();
        var now = string.Join("\n", show.Select(e => e.ModId + e.Caption));
        if (now == _shown && (_bar != null || show.Count == 0)) return;
        _shown = now;
        if (_bar != null) UnityEngine.Object.Destroy(_bar.gameObject);
        _bar = null;
        if (show.Count == 0) return;

        _bar = Ui.Empty(Overlay.Root, "ScreenButtons");
        _bar.anchorMin = _bar.anchorMax = _bar.pivot = new Vector2(0.5f, 1f);
        _bar.anchoredPosition = new Vector2(190f, -22f); // Between the page title and the notifications.
        _bar.sizeDelta = new Vector2(show.Count * (Width + Gap) - Gap, Height);
        for (var i = 0; i < show.Count; i++)
        {
            var entry = show[i];
            var (rect, caption) = Ui.Button(_bar, entry.Caption, entry.Caption, Ui.Kind.Main, entry.OnClick);
            caption.fontSize = 18f;
            Ui.Place(rect, i * (Width + Gap), 0f, Width, Height);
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
            if (Ui.Font == null) Ui.Font = FindFont();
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

    private static TMP_FontAsset FindFont()
    {
        var settings = Resources.FindObjectsOfTypeAll<SettingsWindow>().FirstOrDefault(w => w._musicTxt != null);
        return settings != null ? settings._musicTxt.font : Resources.FindObjectsOfTypeAll<TextMeshProUGUI>().First(t => t.font != null).font;
    }
}
