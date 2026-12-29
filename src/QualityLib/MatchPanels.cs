using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace QualityLib;

/// <summary>Adds something between the two logos in the window that opens before one of the club's matches.</summary>
public static class MatchPanels
{
    internal sealed record Entry(string ModId, Func<bool> IsShown, Action<DataMatch, Panel> Draw, int Order);

    internal static readonly List<Entry> All = new();

    /// <summary>Adds a panel. There is room for about five rows in total, so keep it short.</summary>
    /// <param name="isShown">Asked each time the window opens.</param>
    /// <param name="order">Panels with a lower number come first.</param>
    public static void Add(string modId, Func<bool> isShown, Action<DataMatch, Panel> draw, int order = 0)
    {
        Plugin.Need(Mark("panels before a match"), typeof(MatchWindowPatch), typeof(MatchOddsPatch));
        All.Add(new(modId, isShown, draw, order));
    }

    /// <summary>
    /// True while the window before a match shows the odds. The game's VS is higher up then, so there is less room. The panels are drawn again
    /// each time the odds are shown or hidden, so <c>isShown</c> and <c>draw</c> run more than once for one opening.
    /// </summary>
    public static bool ShowsOdds => _match != null && _match._quickMatchWindowCg != null && _match._quickMatchWindowCg.gameObject.activeSelf;

    private static RectTransform? _box;
    private static TMP_Text? _versus;

    internal static void Follow(RectTransform box, RectTransform versus) => (_box, _versus) = (box, versus.GetComponentInChildren<TMP_Text>(true));

    private static PopupStartDebugMatch? _match;
    private static bool _covered;

    internal static void Opened(PopupStartDebugMatch match)
    {
        _match = match;
        Glow(_covered = false);
    }

    /// <summary>The glow behind the two logos is part of the scene, not of the window, so it shines through a window of ours on top of it.</summary>
    private static void Glow(bool covered)
    {
        foreach (var part in _match!._logo1ps.Concat(_match._logo2ps))
            if (part != null && part.GetComponent<ParticleSystemRenderer>() is { } drawn && drawn != null) drawn.enabled = !covered;
    }


    /// <summary>The game moves its VS up when the odds are shown. The panels get smaller for as long as there is less room above it.</summary>
    internal static void Tick()
    {
        if (_match != null && (ModMenu.IsOpen || NativeWindow.IsAnyOpen) != _covered) Glow(_covered = !_covered);

        const float gap = 14f, smallest = 0.6f;
        if (_box == null || _versus == null || !_box.gameObject.activeInHierarchy || _box.rect.height <= 0f) return;
        var window = _box.parent.GetComponent<RectTransform>();
        var top = window.InverseTransformPoint(_versus.transform.TransformPoint(_versus.textBounds.max)).y;
        var scale = Mathf.Clamp((_box.localPosition.y - top - gap) / _box.rect.height, smallest, 1f);
        if (Mathf.Abs(scale - _box.localScale.x) > 0.001f) _box.localScale = new Vector3(scale, scale, 1f);
    }
}

[HarmonyPatch(typeof(PopupStartDebugMatch), nameof(PopupStartDebugMatch.Init))]
internal static class MatchWindowPatch
{
    private const string Mark = "QualityMatchPanel";
    private const float Width = 390f, Top = 262f, Middle = 540f; // On a screen 1080 high, which the game scales to any other.

    private static void Postfix(PopupStartDebugMatch __instance)
    {
        try
        {
            MatchPanels.Opened(__instance);
            Draw(__instance);
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not add to the match window: {e}"); }
    }

    internal static void Draw(PopupStartDebugMatch shown)
    {
        var window = shown._holderCg.transform;
        // Drawn again for the odds, it is still the same box, so whoever holds on to it still has it.
        var old = window.Find(Mark);
        if (shown._currentMatch is not { } match)
        {
            if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
            return;
        }
        Ui.Font ??= shown._text1.font;

        var box = old != null ? old.GetComponent<RectTransform>() : Ui.Empty(window, Mark);
        for (var i = box.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(box.GetChild(i).gameObject);
        box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f);
        box.pivot = new Vector2(0.5f, 1f);
        var panel = new Panel(box, Width);
        foreach (var entry in MatchPanels.All.OrderBy(e => e.Order))
            Ui.Safely($"{entry.ModId}'s part of the match window", () => { if (entry.IsShown()) entry.Draw(match, panel); });
        box.sizeDelta = new Vector2(Width, panel.Height);
        box.anchoredPosition = new Vector2(0f, Middle - Top);
        MatchPanels.Follow(box, shown._vsRt);
    }
}

[HarmonyPatch(typeof(PopupStartDebugMatch), nameof(PopupStartDebugMatch.ClickQuickMatch))]
internal static class MatchOddsPatch
{
    private static void Postfix(PopupStartDebugMatch __instance)
    {
        try { MatchWindowPatch.Draw(__instance); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not draw the match window again: {e}"); }
    }
}
