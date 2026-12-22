using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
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
        Plugin.Need("panels before a match", typeof(MatchWindowPatch));
        All.Add(new(modId, isShown, draw, order));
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
            var window = __instance._holderCg.transform;
            for (var i = window.childCount - 1; i >= 0; i--)
                if (window.GetChild(i).name == Mark) UnityEngine.Object.DestroyImmediate(window.GetChild(i).gameObject);
            if (__instance._currentMatch is not { } match) return;
            Ui.Font ??= __instance._text1.font;

            var box = Ui.Empty(window, Mark);
            box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f);
            box.pivot = new Vector2(0.5f, 1f);
            var panel = new Panel(box, Width);
            foreach (var entry in MatchPanels.All.OrderBy(e => e.Order))
                Ui.Safely($"{entry.ModId}'s part of the match window", () => { if (entry.IsShown()) entry.Draw(match, panel); });
            box.sizeDelta = new Vector2(Width, panel.Height);
            box.anchoredPosition = new Vector2(0f, Middle - Top);
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not add to the match window: {e}"); }
    }
}
