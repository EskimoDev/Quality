using System;
using System.Collections.Generic;
using System.Linq;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.RosterTests;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Moves between a club and its academy on the Roster tab, made the way the game's squad page makes them.</summary>
internal static class RosterMoveTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Tests.BuiltIn("roster: a move to the academy and back shows with its days", Mod, ThereAndBack, fresh: true);
        Tests.BuiltIn("roster: a move from before Quality looked has no day", Mod, Unseen, fresh: true);
        Tests.BuiltIn("roster: there from the start is one bar", Mod, FromTheStart, fresh: true);
        Tests.BuiltIn("roster: without a move there is nothing about the academy", Mod, NothingMoved, fresh: true);
        Tests.BuiltIn("roster: released from the academy on the day of the move", Mod, MovedAndReleased, fresh: true);
    }

    private static IEnumerable<Wait> MovedAndReleased()
    {
        var (club, academy, rival, player) = PickClub();
        using var past = new ErsHistoryTests.PastYears(club, rival);
        var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
        var tips = new List<string>();
        try
        {
            foreach (var wait in Open(club)) yield return wait;
            Move(player, club, academy);
            foreach (var wait in Open(club)) yield return wait;
            ContractEngine.Instance.EndContract(player, false, DepartureReason.ReleasedByClub);
            Check(string.IsNullOrEmpty(player.TeamId), "the game didn't release the player");
            foreach (var wait in Open(club)) yield return wait;
            foreach (var wait in Tips(player, tips)) yield return wait;
            Says(tips, $"To: {today:d MMMM yyyy}", "Moved to the academy");
            // The time in the academy ends with the release. In the wrong order it begins there and never ends.
            Says(tips, "In the academy", $"From: {today:d MMMM yyyy}", $"To: {today:d MMMM yyyy}");
            Check(!tips.Any(t => t.Contains("To: today")), $"someone who has left is shown as still there: {string.Join(" | ", tips)}");
        }
        finally { GamePages.Open("home"); }
    }

    /// <summary>A club with an academy, and someone in its five who has been there all along.</summary>
    private static (DataTeam Club, DataTeam Academy, DataTeam Rival, DataPlayer Player) PickClub()
    {
        foreach (var club in Experiments.Rivals())
        {
            if (club.IsAcademy || club.GetAcademyTeam() is not { } academy || academy.Id == club.Id || academy.FullSquad.Count >= 10) continue;
            var player = club.GetMainSquadPlayers().Snapshot().FirstOrDefault(p => !ContractEngine.IsOnLoan(p)
                && (p.Contract is not { } contract || contract.History.Count == 0 && contract.Departures.Count == 0));
            if (player != null) return (club, academy, Experiments.Rivals().First(t => t.Id != club.Id && t.Id != academy.Id), player);
        }
        SkipIf(true, "no club with an academy has someone from the start in its five");
        return default;
    }

    private static void Move(DataPlayer player, DataTeam from, DataTeam to)
    {
        from.RemoveUser(player);
        to.AddUser(player);
        Same(to.Id, player.TeamId, "the player's team after the move");
    }

    /// <summary>The texts under the mouse over each of a player's bars.</summary>
    private static IEnumerable<Wait> Tips(DataPlayer player, List<string> tips)
    {
        tips.Clear();
        var bars = Parts("Reach", RowOf(player)).Length;
        for (var i = 0; i < bars; i++)
            foreach (var wait in Point(player, i, tips.Add)) yield return wait;
    }

    private static void Says(List<string> tips, params string[] expected) =>
        Check(tips.Any(tip => expected.All(tip.Contains)), $"no bar shows all of {string.Join(", ", expected)}: {string.Join(" | ", tips)}");

    private static IEnumerable<Wait> ThereAndBack()
    {
        var (club, academy, rival, player) = PickClub();
        using var past = new ErsHistoryTests.PastYears(club, rival);
        var now = GlobalValues.CurrentDate;
        var today = new DateTime(now.Ticks).Date;
        var tips = new List<string>();
        try
        {
            foreach (var wait in Open(club)) yield return wait;
            Move(player, club, academy);
            foreach (var wait in Open(club)) yield return wait;
            Same(1, Parts("Other bar", RowOf(player)).Length, "bars for the time in the academy");
            Check(Texts().Contains("In the academy"), "the legend doesn't say what the second colour is");
            Check(Texts().Any(t => t.Contains("Quality notes them from")), "the page doesn't say since when moves are noted");
            foreach (var wait in Tips(player, tips)) yield return wait;
            Says(tips, $"To: {today:d MMMM yyyy}", "Moved to the academy");
            Says(tips, "In the academy", $"From: {today:d MMMM yyyy}", "To: today");

            GlobalValues.CurrentDate = new(today.AddDays(1).Ticks);
            Move(player, academy, club);
            foreach (var wait in Open(club)) yield return wait;
            foreach (var wait in Tips(player, tips)) yield return wait;
            Says(tips, $"From: {today.AddDays(1):d MMMM yyyy}", "To: today", "Came from the academy");
            Says(tips, "In the academy", $"From: {today:d MMMM yyyy}", $"To: {today.AddDays(1):d MMMM yyyy}");
        }
        finally
        {
            GlobalValues.CurrentDate = now;
            GamePages.Open("home");
        }
    }

    private static IEnumerable<Wait> Unseen()
    {
        var (club, academy, rival, player) = PickClub();
        using var past = new ErsHistoryTests.PastYears(club, rival);
        var now = GlobalValues.CurrentDate;
        var tips = new List<string>();
        try
        {
            Move(player, club, academy);
            // Two days on, Quality can't say when anything happened.
            GlobalValues.CurrentDate = new(new DateTime(now.Ticks).AddDays(2).Ticks);
            foreach (var wait in Open(club)) yield return wait;
            var bars = Parts("Other bar", RowOf(player));
            Same(1, bars.Length, "bars for the time in the academy");
            Same(1, Parts("Open start", bars[0]).Length, "a start that fades in");
            foreach (var wait in Tips(player, tips)) yield return wait;
            Says(tips, "To: not known", "Moved to the academy");
            Says(tips, "In the academy", "From: not known", "To: today");
        }
        finally
        {
            GlobalValues.CurrentDate = now;
            GamePages.Open("home");
        }
    }

    /// <summary>In the line-up of the career's first month, then half a year of line-ups without them.</summary>
    private static IEnumerable<Wait> FromTheStart()
    {
        var (club, _, rival, player) = PickClub();
        using var past = new ErsHistoryTests.PastYears(club, rival);
        var kept = SeasonArchive.Now.Years[past.First + 1];
        var others = string.Join(".", Enumerable.Range(0, kept.People.Count).Where(i => kept.People[i] != player.Id).Take(4));
        kept.LineUps![club.Id] = string.Join(",", Enumerable.Repeat(others, 6).Append($"{others}.{kept.People.IndexOf(player.Id)}")) + ",,,,,";
        try
        {
            foreach (var wait in Open(club)) yield return wait;
            SameDays(player, "Bar", (new(past.First, 1, 1), new DateTime(GlobalValues.CurrentDate.Ticks).Date));
            var tip = "";
            foreach (var wait in Point(player, 0, t => tip = t)) yield return wait;
            Check(tip.Contains("before the career"), $"the bar shows \"{tip}\"");
        }
        finally { GamePages.Open("home"); }
    }

    private static IEnumerable<Wait> NothingMoved()
    {
        var (club, _, rival, player) = PickClub();
        using var past = new ErsHistoryTests.PastYears(club, rival);
        var tips = new List<string>();
        try
        {
            foreach (var wait in Open(club)) yield return wait;
            Same(0, Parts("Other bar", RowOf(player)).Length, "bars for the time in the academy");
            Check(!Texts().Contains("In the academy"), "the legend names a colour that isn't drawn");
            foreach (var wait in Tips(player, tips)) yield return wait;
            Check(tips.Count > 0 && !tips.Any(t => t.Contains("academy")), $"the bars show {string.Join(" | ", tips)}");
        }
        finally { GamePages.Open("home"); }
    }
}
