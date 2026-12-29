using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace QualityLib;

/// <summary>Lines below the game's tooltip on Continue and skip while they are greyed out, such as why something still waits.</summary>
public static class ContinueTooltip
{
    private const int Most = 4;
    private static readonly Rules<Func<IEnumerable<string>>> Registered = new("tooltip", allRun: true);

    /// <summary>Adds a rule that returns your lines, or none. Asked each time the tooltip is shown, so it must only read, never change anything.</summary>
    public static void Register(string modId, Func<IEnumerable<string>> rule)
    {
        Registered.Add(modId, rule);
        Plugin.Need(Mark("the tooltip on Continue"), typeof(ContinueTooltipPatch), typeof(SkipTooltipPatch));
    }

    /// <summary>The game's text with the lines below it.</summary>
    internal static string With(string text, CanvasGroup? button)
    {
        try
        {
            if (button == null || button.interactable || GlobalValues.IsTutorial || !GameEvents.IsCareerOpen
                || CalendarController.Instance is { IsDayInProgress: true }) return text;
            var all = new List<string>();
            Registered.Each(rule => all.AddRange(rule().ToArray()));
            var lines = all.Where(line => !string.IsNullOrEmpty(line)).Distinct().ToList();
            if (lines.Count == 0) return text;
            var more = lines.Count - Most;
            if (more > 0) lines = lines.Take(Most).Append(T($"and {more} more")).ToList();
            var added = string.Join("\n", lines);
            return string.IsNullOrEmpty(text) ? added : $"{text}\n\n{added}";
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Could not add to the tooltip on Continue: {e}");
            return text;
        }
    }
}

[HarmonyPatch(typeof(ToolTip.ContinueBtnGetter), nameof(ToolTip.ContinueBtnGetter.GetText))]
internal static class ContinueTooltipPatch
{
    private static void Postfix(ToolTip.ContinueBtnGetter __instance, ref string __result) => __result = ContinueTooltip.With(__result, __instance._continueBtn);
}

[HarmonyPatch(typeof(ToolTip.ContLoopBtnGetter), nameof(ToolTip.ContLoopBtnGetter.GetText))]
internal static class SkipTooltipPatch
{
    private static void Postfix(ToolTip.ContLoopBtnGetter __instance, ref string __result) => __result = ContinueTooltip.With(__result, __instance._continueBtn);
}
