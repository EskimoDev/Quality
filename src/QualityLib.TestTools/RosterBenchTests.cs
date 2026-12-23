using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.RosterTests;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Time on the bench on the Roster tab. The moves are made by the game itself, and the line-ups are made up.</summary>
internal static class RosterBenchTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Tests.BuiltIn("roster: benched and back in the five", Mod, Benched, fresh: true);
        Tests.BuiltIn("roster: months without a line-up aren't called bench", Mod, Gaps, fresh: true);
        Tests.BuiltIn("roster: today's line-up decides the right end", Mod, Now, fresh: true);
        Tests.BuiltIn("roster: a team without line-ups has no bench", Mod, NoLineUps, fresh: true);
        Tests.Register("charts: a short thin part of a timeline can be seen", Mod, ShortPart);
    }

    /// <summary>Makes up the line-ups of last year.</summary>
    /// <param name="months">A letter for each month: f with the player, b without them, and - for no line-up.</param>
    private static void LineUps(DataTeam team, DataPlayer player, string months)
    {
        var kept = SeasonArchive.Now.Years[Seasons.ThisYear - 1];
        if (!kept.People.Contains(player.Id)) kept.People.Add(player.Id);
        kept.LineUps![team.Id] = string.Join(",", months.Select(m => m switch { 'f' => $"0.1.2.3.{kept.People.IndexOf(player.Id)}", 'b' => "0.1.2.3", _ => "" }));
    }

    /// <summary>Has the player at the team from 10 February to 20 December of last year.</summary>
    private static (DateTime Joined, DateTime Left) Stay(DataTeam team, DataPlayer player)
    {
        var (joined, left) = (new DateTime(Seasons.ThisYear - 1, 2, 10), new DateTime(Seasons.ThisYear - 1, 12, 20));
        On(joined, () => Sign(player, team));
        On(left, () => ContractEngine.Instance.EndContract(player, false, DepartureReason.ReleasedByClub));
        Check(string.IsNullOrEmpty(player.TeamId), "the game didn't release the player");
        return (joined, left);
    }

    private static void Says(string tip, params string[] expected)
    {
        foreach (var words in expected) Check(tip.Contains(words), $"the bar shows \"{tip}\" without {words}");
    }

    private static string[] Legend() => Parts("Timeline").Single().GetComponentsInChildren<TMP_Text>().Select(t => t.text)
        .Where(t => t.StartsWith("In the five") && !t.Contains('\n') || t is "On the bench" or "Only known to the month").ToArray();

    private static IEnumerable<Wait> Benched()
    {
        var (team, rival, player) = Pick();
        using var past = new ErsHistoryTests.PastYears(team, rival);
        var (joined, left) = Stay(team, player);
        LineUps(team, player, "bfffbbbfffff");
        var year = joined.Year;
        try
        {
            foreach (var wait in Open(team)) yield return wait;
            SameDays(player, "Bar", (joined, left));
            SameDays(player, "Full", (joined, new(year, 5, 1)), (new(year, 8, 1), left));
            SameDays(player, "Thin", (new(year, 5, 1), new(year, 8, 1)));
            var (full, thin) = (Parts("Full", RowOf(player))[0], Parts("Thin", RowOf(player))[0]);
            Check(thin.rect.height < full.rect.height / 2f, "time on the bench isn't clearly thinner");
            Check(Legend().Contains("On the bench"), $"the legend is {string.Join(", ", Legend())}");

            var tip = "";
            foreach (var wait in Point(player, 0, t => tip = t)) yield return wait;
            // 2 months and 21 days, then 4 months and 19 days.
            Says(tip, $"{joined:d MMMM yyyy}", $"{left:d MMMM yyyy}", "10 months", "In the five: 7 months", "On the bench: 3 months");
            Check(!tip.Contains("Not known"), $"the bar shows \"{tip}\", but every month is known");

            // One month alone still shows.
            LineUps(team, player, "bffffbffffff");
            foreach (var wait in Open(team)) yield return wait;
            SameDays(player, "Thin", (new(year, 6, 1), new(year, 7, 1)));

            // Always in the five: the bar and its text have nothing to add.
            LineUps(team, player, "bfffffffffff");
            foreach (var wait in Open(team)) yield return wait;
            SameDays(player, "Full", (joined, left));
            Same(0, Parts("Thin", RowOf(player)).Length, "parts on the bench for someone who always played");
            foreach (var wait in Point(player, 0, t => tip = t)) yield return wait;
            Check(!tip.Contains("In the five") && !tip.Contains("On the bench"), $"someone who always played shows \"{tip}\"");
        }
        finally { GamePages.Open("home"); }
    }

    private static IEnumerable<Wait> Gaps()
    {
        var (team, rival, player) = Pick();
        using var past = new ErsHistoryTests.PastYears(team, rival);
        var (joined, left) = Stay(team, player);
        var year = joined.Year;
        try
        {
            // March and June to July have the same on both sides. September doesn't.
            LineUps(team, player, "bf-fb--b-fff");
            foreach (var wait in Open(team)) yield return wait;
            SameDays(player, "Thin", (new(year, 5, 1), new(year, 9, 1)));
            var tip = "";
            foreach (var wait in Point(player, 0, t => tip = t)) yield return wait;
            Says(tip, "In the five: 5 months", "On the bench: 4 months", "Not known: 1 month");

            // Three months are too many to guess. In the months of the moves, a line-up without the player says nothing.
            LineUps(team, player, "bbb---bffffb");
            foreach (var wait in Open(team)) yield return wait;
            SameDays(player, "Thin", (new(year, 3, 1), new(year, 4, 1)), (new(year, 7, 1), new(year, 8, 1)));
            foreach (var wait in Point(player, 0, t => tip = t)) yield return wait;
            // April to June, 19 days of February and 19 of December.
            Says(tip, "In the five: 4 months", "On the bench: 2 months", "Not known: 4 months");
        }
        finally { GamePages.Open("home"); }
    }

    private static IEnumerable<Wait> Now()
    {
        var (team, rival, player) = Pick();
        using var past = new ErsHistoryTests.PastYears(team, rival);
        On(new DateTime(Seasons.ThisYear - 1, 3, 10), () => Sign(player, team));
        LineUps(team, player, "bbbbbbbbbbbb");
        try
        {
            foreach (var plays in new[] { true, false })
            {
                if (!plays) team.MainSquad.Remove(player.Id);
                else if (!team.MainSquad.Contains(player.Id)) team.MainSquad[0] = player.Id;
                foreach (var wait in Open(team)) yield return wait;

                var last = Parts("Full", RowOf(player)).Concat(Parts("Thin", RowOf(player))).OrderBy(p => p.position.x).Last();
                Same(plays ? "Full" : "Thin", last.name, plays ? "the right end for someone in the five" : "the right end for someone on the bench");
                Check(last.rect.width > 3.9f, $"the last part is only {last.rect.width:0.0} wide");
                var tip = "";
                foreach (var wait in Point(player, 0, t => tip = t)) yield return wait;
                Says(tip, "To: today", "On the bench: ");
                // On the first of a month, today has no length yet.
                if (GlobalValues.CurrentDate.Day > 1) Same(plays, tip.Contains("In the five: "), $"whether \"{tip}\" has time in the five");
            }
        }
        finally { GamePages.Open("home"); }
    }

    private static IEnumerable<Wait> NoLineUps()
    {
        var (first, rival, player) = Pick();
        using var past = new ErsHistoryTests.PastYears(first, rival);
        var team = Experiments.Rivals().FirstOrDefault(t => t.Id != player.TeamId && t.GetAcademyTeam()?.Id != player.TeamId && DataTeam.ResolveOwningClub(t)?.Id != player.TeamId
            && Rankings.LineUps(t).Count == 0);
        SkipIf(team == null, "every team has finished a tournament this year");
        On(new DateTime(Seasons.ThisYear - 1, 3, 10), () => Sign(player, team!));
        team!.MainSquad.Remove(player.Id);
        try
        {
            foreach (var wait in Open(team)) yield return wait;
            Same(1, Parts("Full", RowOf(player)).Length, "parts of the bar");
            Same(0, Parts("Thin").Length, "parts on the bench");
            Same("", string.Join(", ", Legend()), "the legend");
            var tip = "";
            foreach (var wait in Point(player, 0, t => tip = t)) yield return wait;
            Says(tip, "To: today");
            Check(!tip.Contains("In the five") && !tip.Contains("On the bench") && !tip.Contains("Not known"), $"the bar shows \"{tip}\"");
        }
        finally { GamePages.Open("home"); }
    }

    /// <summary>One month in forty years would be about a pixel wide.</summary>
    private static IEnumerable<Wait> ShortPart()
    {
        var (from, to, month) = (new DateTime(2000, 1, 1), new DateTime(2040, 1, 1), new DateTime(2020, 5, 1));
        foreach (var style in new[] { MenuStyle.EM26, MenuStyle.System })
        {
            Set(Mod, "Look:Style", style);
            foreach (var benched in new[] { true, false })
            {
                var bar = new TimelineBar(from, to);
                if (benched) bar = bar with { Thin = new[] { (month, month.AddMonths(1)) } };
                ModMenu.Open(ModMenu.Window("test", "Timeline").Panel(panel =>
                    panel.Timeline(new[] { new TimelineRow("", "Al", new[] { bar }) }, from, to, new TimelineLegend("Thick", "Slim", "Pale"))));
                yield return Ready(() => Boxes("Bar").Length == 1, 0.1f);

                Same(benched ? 2 : 1, Boxes("Full").Length, "thick parts");
                Same(benched ? 1 : 0, Boxes("Thin").Length, "thin parts");
                Check(Boxes("Thin").All(r => r.rect.width > 3.9f), "the thin part is too narrow to see");
                Check(Mathf.Abs(Boxes("Full").Concat(Boxes("Thin")).Sum(r => r.rect.width) - Boxes("Bar").Single().rect.width) < 0.1f, "the parts don't fill the bar");
                var texts = Boxes("Timeline").Single().GetComponentsInChildren<TMP_Text>().Select(t => t.text).ToArray();
                Same(benched ? "Thick, Slim" : "Thick", string.Join(", ", texts.Where(t => t is "Thick" or "Slim" or "Pale")), "the legend");
                ModMenu.Close();
                yield return Wait.Pause(0.1f);
            }
        }

        static RectTransform[] Boxes(string name) => Active<RectTransform>().Where(r => r.name == name && r.IsChildOf(Overlay.Root)).ToArray();
    }
}
