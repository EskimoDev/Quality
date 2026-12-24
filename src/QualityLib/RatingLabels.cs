using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Components;

namespace QualityLib;

/// <summary>While our rating is on the game's pages, says so there. The game calls its own "Impact Rating" or "IR".</summary>
internal static class RatingLabels
{
    private const string Name = "EMTV";

    /// <summary>A title as the game had it, and what would write that again.</summary>
    private sealed record Label(TMP_Text Text, string Own, List<Behaviour> Writers);

    private static readonly List<Label> Changed = new();

    internal static void OnPlayer(PlayerStatsView page)
    {
        if (!Ratings.OnGamePages) { Restore(page); return; }
        foreach (var (text, name) in TitlesOf(page, Find))
            Write(text, name switch { "irName" => $"{Name}\n{T("Rating")}", "drpName" => "DPR", "krpName" => "KPR", _ => Name }); // DRP and KRP are typing mistakes of the game.

        IEnumerable<(TMP_Text?, string)> Find()
        {
            for (var i = 0; i < page.transform.childCount; i++)
            {
                var child = page.transform.GetChild(i);
                if (child.name == GameParts.Name) continue; // Hundreds of objects, and none of them the game's.
                foreach (var part in child.GetComponentsInChildren<RectTransform>(true))
                    if (part.name is var name && (name is "irName" or "drpName" or "krpName" || name == "IR" && IsTitle(part))) yield return (part.GetComponentInChildren<TMP_Text>(true), name);
            }
        }

        // In the titles above the tournaments and above the matches.
        static bool IsTitle(Transform part) => part.parent is { name: "Stats" } stats && stats.parent != null && stats.parent.name.Trim() is "Title" or "FormTitle";
    }

    /// <summary>A list of players, and the last maps of the one that is chosen. "IR 1+" counts maps by the game's own rating, so that stays.</summary>
    internal static void OnList(Component page)
    {
        if (!Ratings.OnGamePages) { Restore(page); return; }
        foreach (var (text, name) in TitlesOf(page, Find)) Write(text, name);

        IEnumerable<(TMP_Text?, string)> Find()
        {
            foreach (var title in page.GetComponentsInChildren<StringTableHeader>(true))
                if (title.name is "#" or "iR") yield return (title.GetComponentInChildren<TMP_Text>(true), title.name == "#" ? "#" : Name);
            // The last column there has kept the name of another list's.
            foreach (var maps in page.GetComponentsInChildren<RecentMapList>(true))
                foreach (var text in maps.GetComponentsInChildren<TMP_Text>(true))
                    if (text.name == "Tier1" && text.transform.parent.name.Trim() == "FormTitle") yield return (text, Name);
        }
    }

    // The game fills these pages often, and looking through one takes a while.
    private static readonly Dictionary<IntPtr, List<(TMP_Text Text, string Name)>> Titles = new();

    private static List<(TMP_Text Text, string Name)> TitlesOf(Component page, Func<IEnumerable<(TMP_Text? Text, string Name)>> find)
    {
        if (Titles.TryGetValue(page.Pointer, out var known) && known.All(t => t.Text != null)) return known;
        foreach (var gone in Titles.Where(p => p.Value.Any(t => t.Text == null)).Select(p => p.Key).ToList()) Titles.Remove(gone); // With an earlier career.
        var found = find().Where(t => t.Text != null).Select(t => (t.Text!, t.Name)).ToList();
        if (found.Count > 0) Titles[page.Pointer] = found;
        return found;
    }

    private static void Write(TMP_Text text, string ours)
    {
        if (!Changed.Exists(l => l.Text == text))
        {
            var writers = new List<Behaviour>();
            if (text.GetComponent<LocalizeStringEvent>() is { enabled: true } translation) writers.Add(translation);
            if (text.GetComponent<StatTableHeaderLabel>() is { enabled: true } label) writers.Add(label);
            foreach (var writer in writers) writer.enabled = false;
            Changed.Add(new(text, text.text, writers));
        }
        if (text.text != ours) text.text = ours;
    }

    private static void Restore(Component page)
    {
        Changed.RemoveAll(l => l.Text == null); // Gone with an earlier career.
        foreach (var label in Changed.Where(l => l.Text.transform.IsChildOf(page.transform)).ToList())
        {
            Changed.Remove(label);
            label.Text.text = label.Own;
            foreach (var writer in label.Writers)
            {
                writer.enabled = true;
                writer.TryCast<LocalizeStringEvent>()?.RefreshString(); // The language may be another one by now.
            }
        }
    }
}

[HarmonyPatch(typeof(PlayerStatsView), nameof(PlayerStatsView.Setup))]
internal static class PlayerLabelsPatch
{
    private static void Postfix(PlayerStatsView __instance) => Ui.Safely("the titles on a player's page", () => RatingLabels.OnPlayer(__instance));
}

internal static class ListLabelsPatch
{
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods() => new[]
    {
        AccessTools.DeclaredMethod(typeof(PlayersStatsView), nameof(PlayersStatsView.OnEnable)),
        AccessTools.DeclaredMethod(typeof(PlayersStatsView), nameof(PlayersStatsView.Renew)),
        AccessTools.DeclaredMethod(typeof(PlayersStatsView), nameof(PlayersStatsView.Refresh)),
        AccessTools.DeclaredMethod(typeof(TournamentPlayersStatsView), nameof(TournamentPlayersStatsView.OnEnable)),
        AccessTools.DeclaredMethod(typeof(TournamentPlayersStatsView), nameof(TournamentPlayersStatsView.Setup)),
        AccessTools.DeclaredMethod(typeof(TournamentPlayersStatsView), nameof(TournamentPlayersStatsView.Renew)),
    };

    private static void Postfix(MonoBehaviour __instance) => Ui.Safely("the titles of a list of players", () => RatingLabels.OnList(__instance));
}
