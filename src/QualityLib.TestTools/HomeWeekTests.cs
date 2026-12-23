using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>The two Home panels that start switched off: player of the week and next events.</summary>
internal static class HomeWeekTests
{
    private const string Mod = "eskimodev.quality", WeekTitle = "Player of the Week", EventsTitle = "Next Events";

    internal static void Register()
    {
        Tests.BuiltIn("home: player of the week", Mod, PlayerOfTheWeek, applies: StatsTests.HomeApplies);
        Tests.BuiltIn("home: next events start on the day", Mod, NextEvents, applies: StatsTests.HomeApplies);
    }

    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    private static RectTransform? Find(string title) =>
        Active<RectTransform>().FirstOrDefault(r => r.name == "QualityPanel" && r.GetChild(1).GetComponent<TMP_Text>().text == title);

    private static string[] Texts(Component? of) => of == null ? Array.Empty<string>() : of.GetComponentsInChildren<TMP_Text>().Select(t => t.text).ToArray();

    private static RectTransform[] Rows(string title) => Find(title) is { } panel
        ? panel.GetComponentsInChildren<RectTransform>().Where(r => r.name == "Row").OrderByDescending(r => r.position.y).ToArray() : Array.Empty<RectTransform>();

    private static IEnumerable<Wait> OpenHome()
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
    }

    private static IEnumerable<Wait> NextDay()
    {
        Situation.Clear();
        foreach (var wait in QualityTests.AdvanceWithoutPause(skip: false)) yield return wait;
        foreach (var wait in OpenHome()) yield return wait;
    }

    /// <summary>Worked out from the matches each tournament lists, where the panel goes by their dates.</summary>
    private static (string Id, PlayerStats Stats)? Best()
    {
        var players = new Dictionary<string, PlayerStats>();
        foreach (var tournament in Ratings.Tournaments(Today.AddDays(-6), Today))
            foreach (var id in tournament.MatchIdList)
            {
                if (MatchStorage.Get(id) is not { IsMatchOver: true } match || match.Type is TypeMatch.QUALIFICATION or TypeMatch.TRAINING) continue;
                if (new DateTime(match.Date.Ticks) < Today.AddDays(-6)) continue;
                foreach (var map in match.MapStats.Snapshot())
                    foreach (var player in map._playerStats) players[player.Key] = players.GetValueOrDefault(player.Key) + PlayerStats.Of(player.Value);
            }
        var enough = players.Where(p => p.Value.Maps >= 5 && DataPlayers.Get(p.Key) != null).OrderByDescending(p => p.Value.Rating).ThenByDescending(p => p.Value.Maps).ToList();
        return enough.Count == 0 ? null : (enough[0].Key, enough[0].Value);
    }

    private static IEnumerable<Wait> PlayerOfTheWeek()
    {
        foreach (var wait in OpenHome()) yield return wait;
        for (var day = 0; day < 21 && Best() == null; day++)
            foreach (var wait in NextDay()) yield return wait;
        SkipIf(Best() == null, "nobody played five maps in a week within three weeks");
        Check(Find(WeekTitle) == null, "the panel is there with the option off");

        Set(Mod, "PlayerOfTheWeek", true);
        foreach (var wait in ShowsBest()) yield return wait;
        // Only the new matches are read now, and the oldest ones no longer count.
        foreach (var wait in NextDay()) yield return wait;
        foreach (var wait in ShowsBest()) yield return wait;

        if (Best() is { } best)
        {
            Rows(WeekTitle).Single().GetComponent<Button>().onClick.Invoke();
            yield return Wait.Until(() => Active<Player>().Any(p => p._player?.Id == best.Id), "the player's page after a click", 10f);
            foreach (var wait in OpenHome()) yield return wait;
        }
        Set(Mod, "PlayerOfTheWeek", false);
        Check(Find(WeekTitle) == null, "the panel stayed with the option off");

        static IEnumerable<Wait> ShowsBest()
        {
            yield return Wait.Until(() => Find(WeekTitle) is { } panel && !Texts(panel).Any(t => t.StartsWith("Still reading")), "the last matches to be read", 20f);
            var texts = Texts(Find(WeekTitle));
            if (Best() is not { } best)
            {
                Check(texts.Any(t => t.StartsWith("Nobody has played")), $"nobody played enough, but the panel says {string.Join(" | ", texts)}");
                yield break;
            }
            foreach (var expected in new[] { DataPlayers.Get(best.Id).Nick, $"{best.Stats.Rating:0.00}", $"{best.Stats.Maps}" })
                Check(texts.Contains(expected), $"{expected} is missing from the panel: {string.Join(" | ", texts)}");
        }
    }

    /// <summary>Counts the days down on the panel, and then looks whether the game really starts the tournament.</summary>
    private static IEnumerable<Wait> NextEvents()
    {
        foreach (var wait in OpenHome()) yield return wait;
        Check(Find(EventsTitle) == null, "the panel is there with the option off");
        Set(Mod, "NextEvents", true);
        Check(Find(EventsTitle) != null, "the panel isn't there with the option on");
        var rows = Rows(EventsTitle).Select(r => Texts(r)).ToArray();
        SkipIf(rows.Length == 0, "no big tournament is scheduled");
        Check(rows.Length <= 6, $"there are {rows.Length} events");

        var events = rows.Select(EventOf).ToList();
        foreach (var shown in events)
            Check(shown.Tier is TournamentType.Major or TournamentType.T1 || shown.IsParticipant || shown.IsAcademyParticipant, $"{shown.Name} is neither big nor the club's own");
        Check(events.Zip(events.Skip(1), (one, next) => one.DateStart.Ticks <= next.DateStart.Ticks).All(inOrder => inOrder), "the events aren't in order");

        Rows(EventsTitle)[0].GetComponent<Button>().onClick.Invoke();
        yield return Wait.Until(() => Active<TournamentWindow>().Length > 0, "the tournament's page after a click", 10f);
        foreach (var wait in OpenHome()) yield return wait;

        var (row, first) = (rows[0], events[0]);
        var left = row[^1] == "today" ? 0 : int.Parse(row[^1].Split(' ')[0]);
        SkipIf(left is 0 or > 21, $"the next event starts in {left} days");
        while (true)
        {
            foreach (var wait in NextDay()) yield return wait;
            if (--left == 0) break;
            var now = RowOf() ?? throw new TestFailed($"{first.Name} left the panel {left} days early");
            Same(left == 1 ? "1 day" : $"{left} days", now[^1], $"the days until {first.Name}");
        }
        Same(TournamentState.InProgress, first.State, $"{first.Name} on the day the panel gave");
        Check(RowOf() == null, "an event that has started is still on the panel");

        Set(Mod, "NextEvents", false);
        Check(Find(EventsTitle) == null, "the panel stayed with the option off");

        string[]? RowOf() => Rows(EventsTitle).Select(r => Texts(r)).FirstOrDefault(t => t[^3] == row[^3] && t[^2] == row[^2]);

        // The last three texts of a row are the name, the date and the days.
        static DataTournament EventOf(string[] row) =>
            Invitations.Scheduled.FirstOrDefault(t => t.Name == row[^3] && $"{new DateTime(t.DateStart.Ticks):d MMM}" == row[^2]) ?? throw new TestFailed($"the game has no {row[^3]} on {row[^2]}");
    }
}
