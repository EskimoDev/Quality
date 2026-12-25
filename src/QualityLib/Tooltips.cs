using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace QualityLib;

/// <summary>
/// The tooltips of <see cref="NativeUi.Tooltip{T}"/>. Each part keeps the game's <see cref="StatusTooltip"/>, but shows its text in a
/// <see cref="NativeUi.Bubble"/>. There is only one, made while the mouse is over such a part. The game's own tooltips stay as they are.
/// </summary>
internal static class Tooltips
{
    private const float Widest = 340f, Away = 8f, Edge = 8f;

    /// <summary>By their instance, which is never used twice.</summary>
    private static readonly HashSet<int> Ours = new();
    private static StatusTooltip? _of;
    private static string _text = "";
    private static string? _page;
    private static RectTransform? _canvas;

    /// <summary>The box on screen, or null.</summary>
    internal static NativePart? Shown { get; private set; }

    internal static void Take(StatusTooltip tip)
    {
        // Ticked and shown from the same place as the screen buttons.
        Plugin.Need(Words.Mark("hotkeys and screen buttons"), typeof(TooltipEnterPatch), typeof(TooltipExitPatch));
        Ours.Add(tip.GetInstanceID());
    }

    /// <summary>Whether this tooltip is one of ours, so the game has nothing to show.</summary>
    internal static bool Enter(StatusTooltip tip)
    {
        if (!Ours.Contains(tip.GetInstanceID())) return false;
        Ui.Safely("a tooltip", () => Show(tip));
        return true;
    }

    internal static bool Exit(StatusTooltip tip)
    {
        if (!Ours.Contains(tip.GetInstanceID())) return false;
        if (tip == _of) Ui.Safely("a tooltip", Remove);
        return true;
    }

    internal static void Tick()
    {
        if (_of is null) return;
        // The part is gone or hidden, or another page is open.
        if (_of == null || !IsOpen(_of) || GamePages.Current != _page || Shown is not { Exists: true }) Remove();
        else if (_of._statusText != _text) Show(_of);
        else Move();
    }

    /// <summary>The game parks some pages outside the view instead of closing them.</summary>
    internal static bool IsOpen(Component part) => part.gameObject.activeInHierarchy && part.GetComponentInParent<Windows>() is not { IsShown: false };

    private static void Show(StatusTooltip tip)
    {
        Remove();
        var text = tip._statusText;
        var canvas = tip.GetComponentInParent<Canvas>();
        if (string.IsNullOrEmpty(text) || canvas == null || !Overlay.HasFont()) return;
        // Outside the scroll area, which would cut it off.
        _canvas = canvas.rootCanvas.GetComponent<RectTransform>();
        (_of, _text, _page) = (tip, text, GamePages.Current);

        // As wide as the text needs, up to where it wraps.
        var words = Ui.Text(_canvas, text, 16f, Look.Soft);
        var wide = Mathf.Min(Widest, Mathf.Ceil(words.GetPreferredValues(text, 10000f, 0f).x) + 1f);
        Ui.Remove(words.rectTransform);
        // A note has a margin of 10 on each side, inside that of the bubble.
        Shown = NativeUi.Bubble(_canvas, wide + 2f * (10f + NativeUi.BubblePad), panel => panel.Note(text));
        Shown.Rect.name = "QualityTooltip";
        Move();
    }

    /// <summary>Above the part, or below it if there is no room, and always inside the screen.</summary>
    private static void Move()
    {
        var part = _of!.GetComponent<RectTransform>();
        var screen = _canvas!.rect;
        var (low, high) = (_canvas.InverseTransformPoint(part.TransformPoint(part.rect.min)), _canvas.InverseTransformPoint(part.TransformPoint(part.rect.max)));
        var (wide, deep) = (Shown!.Rect.sizeDelta.x, Shown.Rect.sizeDelta.y);
        var top = screen.yMax - high.y - deep - Away;
        if (top < Edge) top = Mathf.Max(Edge, Mathf.Min(screen.yMax - low.y + Away, screen.height - deep - Edge));
        var left = (low.x + high.x) / 2f - screen.xMin - wide / 2f;
        Ui.Place(Shown.Rect, Mathf.Clamp(left, Edge, Mathf.Max(Edge, screen.width - wide - Edge)), top, wide, deep);
        Shown.Rect.SetAsLastSibling();
    }

    private static void Remove()
    {
        if (Shown is { Exists: true }) Shown.Remove();
        (_of, _canvas, Shown) = (null, null, null);
    }
}

[HarmonyPatch(typeof(StatusTooltip), nameof(StatusTooltip.OnPointerEnter))]
internal static class TooltipEnterPatch
{
    private static bool Prefix(StatusTooltip __instance) => !Tooltips.Enter(__instance);
}

[HarmonyPatch(typeof(StatusTooltip), nameof(StatusTooltip.OnPointerExit))]
internal static class TooltipExitPatch
{
    private static bool Prefix(StatusTooltip __instance) => !Tooltips.Exit(__instance);
}
