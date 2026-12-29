using System;
using System.Globalization;
using HarmonyLib;
using QualityLib;
using UnityEngine;
using static Quality.CupPage;

namespace Quality;

/// <summary>A national match in one of the game's own rows for results. A click opens the event's window of that match.</summary>
internal static class CupRows
{
    // The row only keeps an id. The country is last, because its name can have a point in it.
    private const string Prefix = QualityPlus.Id + ".cup-result.";
    private static bool _attached;

    internal static void Attach()
    {
        try
        {
            new Harmony(QualityPlus.Id + ".rows").Patch(AccessTools.Method(typeof(HomeMatchObj), nameof(HomeMatchObj.OnShowMatchDetails)),
                new HarmonyMethod(typeof(CupRows), nameof(Clicked)) { priority = Priority.First });
            _attached = true;
        }
        catch (Exception e) { Plugin.Logger.LogError($"A click on a national result opens nothing. {e}"); }
    }

    internal static string IdOf(CupEdition cup, CupSeries match) => $"{Prefix}{(int)cup.Event}.{cup.Year}.{match.Day}.{match.One}";
    internal static bool IsOurs(HomeMatchObj row) => row.matchId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    /// <summary>The edition and match of such an id, or null if the career no longer has it.</summary>
    private static (CupEdition Cup, CupSeries Match)? Find(string id)
    {
        var parts = id.Substring(Prefix.Length).Split('.', 4);
        if (parts.Length != 4 || !int.TryParse(parts[0], out var ev) || !int.TryParse(parts[1], out var year) || !int.TryParse(parts[2], out var day)) return null;
        var cup = EditionOf((CupEvent)ev, year);
        return cup?.Results.Find(m => m.Day == day && m.One == parts[3]) is { } match ? (cup, match) : null;
    }

    internal static CupEdition? EditionOf(CupEvent ev, int year) => WorldCup.Book is not { } book ? null
        : book.Current is { } now && now.Event == ev && now.Year == year ? now : book.History.Find(h => h.Event == ev && h.Year == year);

    private static bool Clicked(HomeMatchObj __instance)
    {
        try
        {
            if (!IsOurs(__instance)) return true;
            if (Find(__instance.matchId) is { } found) CupMatch.Open(found.Cup, found.Match);
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not open a national match. {e}"); }
        return false;
    }

    /// <param name="ours">The country the result is good or bad for, or "" if it is about neither.</param>
    internal static void Fill(HomeMatchObj row, CupEdition cup, CupSeries match, int number, string ours)
    {
        var (one, two) = CupOverview.Score(match);
        var first = match.Winner == match.One;
        var score = match.IsWalkover ? "-" : first ? $"<b>{one}</b> : {two}" : $"{one} : <b>{two}</b>";
        // The row looks up a colour by team, so it gets one that exists and shows the flags afterwards.
        row.Setup(_attached ? IdOf(cup, match) : "", "", EventName(cup.Event), CupOverview.StageOf(cup, match), GlobalValues.TeamId, score, GlobalValues.TeamId,
            number, false, Color.white, first ? 0 : 1);
        Flag(row.team1, match.One);
        Flag(row.team2, match.Two);
        if (row.tourneyLogo != null) row.tourneyLogo.gameObject.SetActive(false);
        // Its button would look the match up in the career.
        if (!_attached) foreach (var button in row.GetComponentsInChildren<UnityEngine.UI.Button>(true)) button.interactable = false;
        row.SetDate(cup.DateOf(match.Day).ToString("dd.MM.yyyy", CultureInfo.InvariantCulture));
        row.SetResultTint(ours != "", match.Winner == ours);

        void Flag(ImageLoader into, string country)
        {
            if (into != null) into.Init(cup.Field.Find(t => t.Country == country) is { } team ? FlagOf(team) : country, ImageLoaderType.FLAG, false);
        }
    }
}
