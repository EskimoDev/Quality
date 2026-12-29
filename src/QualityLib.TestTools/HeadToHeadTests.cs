using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>
/// The record against the other team's line-up before a match. The tests count every match of the career one by one, instead of going by the
/// teams' and players' own lists. They need the clean career "y3", with a few years of matches.
/// </summary>
internal static class HeadToHeadTests
{
    private const string Mod = "eskimodev.quality", Career = "y3";
    private const string Above = "Against this line-up", Below = "Other matches";

    /// <param name="Meetings">Newest first.</param>
    private sealed record Rival(DataTeam Team, List<DataMatch> Meetings)
    {
        internal List<DataMatch> ThisYear => Meetings.Where(m => DateOf(m).Year == Today.Year).ToList();
    }

    internal static void Register()
    {
        BuiltIn("head to head: the table and the side lists match the whole history", Mod, Counted, opens: true);
        BuiltIn("head to head: a first meeting and one in an earlier year", Mod, FirstAndOld, opens: true);
        TestCommands.Register("h2h", "h2h [first|old]: opens the window before a match against the rival with the most meetings, or one never met, or one met in earlier years only, with both side panels open. Don't continue or save afterwards.", Picture);
    }

    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;
    private static DateTime DateOf(DataMatch match) => new(match.Date.Ticks);
    private static PopupStartDebugMatch Window => PopupCreator.Instance._debugMatch;

    /// <summary>Every rival with five players, and the matches in which our club played against at least three of them.</summary>
    private static List<Rival> Rivals()
    {
        var mine = GlobalValues.TeamId;
        var ours = MatchStorage.GetByDateRange(new(Today.AddYears(-10).Ticks), new(Today.AddDays(1).Ticks), null).Snapshot()
            .Where(m => m.IsMatchOver && !m.ByTechicalIssue && m.Type is not (TypeMatch.TRAINING or TypeMatch.QUALIFICATION) && (m.Team1Id == mine || m.Team2Id == mine))
            .OrderByDescending(m => m.Date.Ticks)
            .Select(m => (Match: m, Other: m.Team1Id == mine ? m.Team2Id : m.Team1Id, Maps: m.MapStats.Snapshot()))
            .ToList();
        return DataTeams.ERSTable().Snapshot().Where(t => !DataTeam.IsOwnedByUser(t)).Select(team =>
        {
            var five = team.GetMainSquadPlayers().Snapshot().Select(p => p.Id).ToList();
            var met = ours.Where(o => five.Count(id => o.Maps.Any(map => map._playerStats != null && map._playerStats.ContainsKey(id) && map.GetPlayerTeam(id) == o.Other)) >= 3);
            return (Team: team, Five: five.Count, Met: met.Select(o => o.Match).ToList());
        }).Where(r => r.Five >= 5).Select(r => new Rival(r.Team, r.Met)).ToList();
    }

    private static IEnumerable<Wait> Open(string rival, bool first = true)
    {
        var tournament = Ratings.Tournaments(Today.AddMonths(-6), Today).LastOrDefault(t => t.PlayersStats is { Count: > 0 })
            ?? throw new TestFailed("nobody has played in a tournament yet");
        GlobalValues.CurrentMatch = new DataMatch
        {
            Id = $"quality-h2h-{Guid.NewGuid():N}", Team1Id = first ? GlobalValues.TeamId : rival, Team2Id = first ? rival : GlobalValues.TeamId,
            TournamentId = tournament.Id, SeriesType = SeriesType.Bo3, Type = TypeMatch.GROUP, Date = GlobalValues.CurrentDate,
        };
        Window.Init();
        yield return Wait.Pause(0.5f);
        Check(Window.gameObject.activeInHierarchy, "the window before a match didn't open");
    }

    /// <summary>The lines of the panels between the logos from the head to head on, each with its texts.</summary>
    private static string Table()
    {
        var box = Window._holderCg.transform.Find("QualityMatchPanel");
        if (box == null) return "";
        var lines = Enumerable.Range(0, box.childCount).Select(i => box.GetChild(i)).Where(c => c.name is "Titles" or "Row")
            .Select(c => string.Join("|", c.GetComponentsInChildren<TMP_Text>().Select(t => t.text)));
        return string.Join("; ", lines.SkipWhile(l => !l.StartsWith("Head to head", StringComparison.Ordinal)));
    }

    /// <summary>What the table should say, from our side.</summary>
    private static string Expected(Rival rival)
    {
        var mine = GlobalValues.TeamId;
        (int Us, int Them) Score(DataMatch m) => m.Team1Id == mine ? (m.Team1Score, m.Team2Score) : (m.Team2Score, m.Team1Score);
        if (rival.Meetings.Count == 0) return "Head to head; First meeting with this line-up";
        var now = rival.ThisYear;
        if (now.Count == 0)
        {
            var last = rival.Meetings[0];
            return $"Head to head · {Today.Year}|; No meetings yet this year|; Last meeting, {DateOf(last):dd'.'MM'.'yyyy}|{Score(last).Us} : {Score(last).Them}";
        }
        var won = now.Count(m => m.WinnerId == mine);
        return $"Head to head · {Today.Year}|Won|Lost; Series|{won}|{now.Count - won}; Maps|{now.Sum(m => Score(m).Us)}|{now.Sum(m => Score(m).Them)}";
    }

    /// <summary>A side panel's list from the top: the ids of its matches, and the words of its headings.</summary>
    private static List<string> Listed(RectTransform holder) =>
        Enumerable.Range(0, holder.childCount).Select(i => holder.GetChild(i)).Where(c => c.gameObject.activeSelf)
            .Select(c => c.GetComponent<HomeMatchObj>() is { } row ? row.matchId : c.GetComponentInChildren<TMP_Text>().text).ToList();

    private static IEnumerable<Wait> Side(bool left)
    {
        if (left) Window.ToggleTeam1Wing();
        else Window.ToggleTeam2Wing();
        yield return Wait.Pause(0.6f);
    }

    private static RectTransform Holder(bool left) => left ? Window._t1HistoryContent : Window._t2HistoryContent;

    /// <summary>The list with our meetings first, made from the game's own list without the option.</summary>
    private static void CheckList(Rival rival, bool left, bool ourPanel, List<string> games)
    {
        var shown = Listed(Holder(left));
        var side = $"the {(left ? "left" : "right")} panel against {rival.Team.Name}";
        if (rival.Meetings.Count == 0)
        {
            Same(string.Join(", ", games), string.Join(", ", shown), $"{side}, never met");
            return;
        }
        var count = Math.Min(3, rival.Meetings.Count);
        Check(shown.Count > count && shown[0] == Above, $"{side} doesn't start with the heading and the meetings: {string.Join(", ", shown)}");
        var listed = shown.Skip(1).Take(count).ToList();
        Same(count, listed.Distinct().Count(), $"different meetings in {side}");
        var found = listed.Select(id => rival.Meetings.FirstOrDefault(m => m.Id == id) ?? throw new TestFailed($"{side} lists {id}, which is no meeting")).ToList();
        Same(string.Join(", ", rival.Meetings.Take(count).Select(m => $"{DateOf(m):d}")), string.Join(", ", found.Select(m => $"{DateOf(m):d}")), $"the dates of the newest meetings in {side}");
        var others = games.Where(id => !listed.Contains(id)).ToList();
        Same(string.Join(", ", others.Count > 0 ? others.Prepend(Below) : others), string.Join(", ", shown.Skip(count + 1)), $"the rest of {side}");

        var rows = Holder(left).GetComponentsInChildren<HomeMatchObj>();
        foreach (var match in found)
        {
            var tint = rows.First(r => r.matchId == match.Id)._resultBg.color;
            Check(tint.g > tint.r == ((match.WinnerId == GlobalValues.TeamId) == ourPanel), $"a meeting of {DateOf(match):d} has the wrong colour in {side}");
        }
    }

    private static IEnumerable<Wait> Load()
    {
        SkipIf(!Directory.Exists(Path.Combine(SeparateSaves.Folder, $"Baseline-{Career}")), $"there is no clean career called {Career}");
        foreach (var wait in Fresh(Career)) yield return wait;
        Situation.Clear();
    }

    private static IEnumerable<Wait> Counted()
    {
        foreach (var wait in Load()) yield return wait;
        var rivals = Rivals();
        var rival = rivals.OrderByDescending(r => r.ThisYear.Count > 0).ThenByDescending(r => r.Meetings.Count).First();
        SkipIf(rival.Meetings.Count == 0, "our club has met nobody");
        var current = GlobalValues.CurrentMatch;
        try
        {
            foreach (var first in new[] { true, false })
            {
                // The game's own lists, and nothing of ours, with the option off.
                Set(Mod, "PointsPreview", false);
                Set(Mod, "HeadToHead", false);
                foreach (var wait in Open(rival.Team.Id, first)) yield return wait;
                Same("", Table(), "the table with the option off");
                foreach (var wait in Side(true)) yield return wait;
                foreach (var wait in Side(false)) yield return wait;
                var (left, right) = (Listed(Holder(true)), Listed(Holder(false)));
                Check(!left.Concat(right).Any(l => l is Above or Below), "there are headings with the option off");

                Set(Mod, "HeadToHead", true);
                foreach (var wait in Open(rival.Team.Id, first)) yield return wait;
                Same(Expected(rival), Table(), $"the table against {rival.Team.Name}");
                foreach (var wait in Side(true)) yield return wait;
                foreach (var wait in Side(false)) yield return wait;
                CheckList(rival, left: true, ourPanel: first, left);
                CheckList(rival, left: false, ourPanel: !first, right);

                var (before, beforeRight) = (string.Join(", ", Listed(Holder(true))), string.Join(", ", Listed(Holder(false))));
                foreach (var left2 in new[] { true, true, false, false })
                    foreach (var wait in Side(left2)) yield return wait;
                Same(before, string.Join(", ", Listed(Holder(true))), "the left list after closing and opening it");
                Same(beforeRight, string.Join(", ", Listed(Holder(false))), "the right list after closing and opening it");

                foreach (var wait in Open(rival.Team.Id, first)) yield return wait;
                foreach (var wait in Side(true)) yield return wait;
                CheckList(rival, left: true, ourPanel: first, left);
            }

            // The odds move the VS up. Only the titles of the table are left, or nothing of it when the report's button needs the room.
            Set(Mod, "PointsPreview", true);
            var now = rival.ThisYear;
            var won = now.Count(m => m.WinnerId == GlobalValues.TeamId);
            var newest = rival.Meetings[0];
            var home = newest.Team1Id == GlobalValues.TeamId;
            var value = now.Count > 0 ? $"{won} : {now.Count - won}" : $"Last {(home ? newest.Team1Score : newest.Team2Score)} : {(home ? newest.Team2Score : newest.Team1Score)}";
            foreach (var report in new[] { false, true })
            {
                Set(Mod, "MatchReport", report);
                foreach (var wait in Open(rival.Team.Id)) yield return wait;
                Same(Expected(rival), Table(), "the table with the odds hidden");
                Apart("with the odds hidden");
                var odds = Window._quickMatchWindowCg.transform.root.GetComponentsInChildren<Button>().First(b => b.name == "oddBt");
                odds.onClick.Invoke();
                yield return Wait.Pause(1.5f);
                Same(report ? "" : $"Head to head · {Today.Year}|{value}", Table(), $"the table with the odds shown, report button {(report ? "on" : "off")}");
                Apart("with the odds shown");
                odds.onClick.Invoke();
                yield return Wait.Pause(1.5f);
                Same(Expected(rival), Table(), "the table after hiding the odds again");
                Apart("after hiding the odds");
            }
        }
        finally
        {
            Window.Close();
            GlobalValues.CurrentMatch = current;
        }
        foreach (var wait in MainMenu()) yield return wait; // The next test loads its own career.

        static void Apart(string when)
        {
            var panel = Window._holderCg.transform.Find("QualityMatchPanel").GetComponent<RectTransform>();
            var versus = Window._vsRt.GetComponentInChildren<TMP_Text>();
            float Y(Transform of, Vector3 at) => Window.transform.InverseTransformPoint(of.TransformPoint(at)).y;
            var (bottom, top) = (Y(panel, panel.rect.min), Y(versus.transform, versus.textBounds.max));
            Check(bottom > top + 5f, $"the panels end at {bottom:0} and the VS starts at {top:0} {when}");
            Check(panel.localScale.x > 0.7f, $"the panels got as small as {panel.localScale.x:P0} {when}");
        }
    }

    private static IEnumerable<Wait> FirstAndOld()
    {
        foreach (var wait in Load()) yield return wait;
        var rivals = Rivals();
        var never = rivals.FirstOrDefault(r => r.Meetings.Count == 0);
        var old = rivals.Where(r => r.Meetings.Count > 0 && r.ThisYear.Count == 0).OrderByDescending(r => r.Meetings.Count).FirstOrDefault();
        SkipIf(never == null || old == null, "there is no rival never met, or none met in earlier years only");
        var current = GlobalValues.CurrentMatch;
        try
        {
            Set(Mod, "PointsPreview", false);
            foreach (var rival in new[] { never!, old! })
            {
                Set(Mod, "HeadToHead", false);
                foreach (var wait in Open(rival.Team.Id)) yield return wait;
                foreach (var wait in Side(true)) yield return wait;
                var games = Listed(Holder(true));
                Same("", Table(), "the table with the option off");

                Set(Mod, "HeadToHead", true);
                foreach (var wait in Open(rival.Team.Id)) yield return wait;
                Same(Expected(rival), Table(), $"the table against {rival.Team.Name}");
                foreach (var wait in Side(true)) yield return wait;
                CheckList(rival, left: true, ourPanel: true, games);
            }
        }
        finally
        {
            Window.Close();
            GlobalValues.CurrentMatch = current;
        }
        foreach (var wait in MainMenu()) yield return wait;
    }

    private static IEnumerable<Wait> Picture(string[] words)
    {
        var rivals = Rivals().OrderByDescending(r => r.ThisYear.Count).ThenByDescending(r => r.Meetings.Count);
        var rival = words.FirstOrDefault() switch
        {
            "first" => rivals.FirstOrDefault(r => r.Meetings.Count == 0),
            "old" => rivals.FirstOrDefault(r => r.Meetings.Count > 0 && r.ThisYear.Count == 0),
            null => rivals.FirstOrDefault(r => r.Meetings.Count > 0),
            _ => null,
        };
        if (rival == null) TestCommands.Fail("no such rival. Use h2h, h2h first or h2h old in a career with matches");
        foreach (var wait in Open(rival!.Team.Id)) yield return wait;
        foreach (var wait in Side(true)) yield return wait;
        foreach (var wait in Side(false)) yield return wait;
        TestCommands.Print($"{rival.Team.Name}: {rival.Meetings.Count} meetings, {rival.ThisYear.Count} this year");
    }
}
