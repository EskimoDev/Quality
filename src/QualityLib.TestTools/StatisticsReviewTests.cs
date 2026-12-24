using System;
using System.Collections.Generic;
using System.Linq;
using static QualityLib.TestTools.Tests;
using Page = QualityLib.TestTools.StatisticsPageTests;

namespace QualityLib.TestTools;

/// <summary>Old numbers and marks on the statistics pages: after New Year, after a release, and after watched maps were found.</summary>
internal static class StatisticsReviewTests
{
    private const string Mod = "eskimodev.quality";
    private const int AllEvents = 1; // In the first dropdown.
    private const int MonthChoices = 4; // In the second one, before the past years.

    internal static void Register()
    {
        Tests.BuiltIn("statistics review: the chosen time stays after New Year", Mod, TimeStays, fresh: true);
        Tests.BuiltIn("statistics review: a released player loses the club's mark", Mod, Released, fresh: true);
        Tests.BuiltIn("statistics review: a watched map found later counts this year", Mod, () => FoundLater(pastYear: false), fresh: true);
        Tests.BuiltIn("statistics review: a watched map found later counts in a past year", Mod, () => FoundLater(pastYear: true), fresh: true);
    }

    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;
    private static string Shown() => string.Join("\n", Page.Rows().Select(r => string.Join(" ", r)));

    private static IEnumerable<Wait> TimeStays()
    {
        foreach (var wait in StatsTests.Played(_ => { }, toTheEnd: true)) yield return wait;
        var (now, year) = (GlobalValues.CurrentDate.Ticks, Today.Year);
        foreach (var wait in Page.OpenPage()) yield return wait;
        foreach (var wait in Page.Tab("Players")) yield return wait;
        foreach (var wait in Page.Events(AllEvents)) yield return wait;
        try
        {
            foreach (var wait in Pick(MonthChoices + year - Statistics.FirstYear)) yield return wait;
            CheckTime("Whole career", "after picking it");
            foreach (var wait in MoveTo(year + 1)) yield return wait;
            CheckTime("Whole career", "after New Year");

            foreach (var wait in Pick(MonthChoices)) yield return wait; // The newest past year.
            CheckTime($"{year}", "after picking it");
            var rows = Shown();
            Check(rows != "", "nobody is listed in the year that was played");
            foreach (var wait in MoveTo(year + 2)) yield return wait;
            CheckTime($"{year}", "after another New Year");
            Same(rows, Shown(), "the players of the chosen year after another New Year");
            GamePages.Open("home");
            yield return BuiltInCommands.PageReady("home", 0.5f);
        }
        finally
        {
            GlobalValues.CurrentDate = new(now);
            Statistics.Forget();
            foreach (var moved in new[] { year, year + 1 }) StatisticsArchive.Forget(moved);
            SeasonArchive.Now.Forget(year);
        }
        foreach (var wait in FinishClean(() => { })) yield return wait;

        static IEnumerable<Wait> Pick(int choice)
        {
            Page.Parts("Dropdown")[1].GetComponent<StyledDropdown>().SelectOption(choice);
            foreach (var wait in Page.Drawn()) yield return wait;
        }

        static IEnumerable<Wait> MoveTo(int year)
        {
            GlobalValues.CurrentDate = new(new DateTime(year, 1, 1).Ticks);
            foreach (var wait in Page.Drawn()) yield return wait;
        }

        static void CheckTime(string expected, string when)
        {
            var shown = Page.Texts(Page.Parts("Dropdown")[1]);
            Check(shown.Contains(expected), $"the list for the time shows {string.Join(" | ", shown)} instead of {expected} {when}");
        }
    }

    private static IEnumerable<Wait> Released()
    {
        foreach (var wait in StatsTests.Played(_ => { }, toTheEnd: true)) yield return wait;
        foreach (var wait in Page.OpenPage()) yield return wait;
        foreach (var wait in Page.Tab("Players")) yield return wait;
        foreach (var wait in Page.Events(AllEvents)) yield return wait;

        var nicks = Page.Rows().Select(r => r[1]).ToList();
        var players = Experiments.Players().Where(p => nicks.Count(n => n == p.Nick) == 1 && !ContractEngine.IsOnLoan(p)).Take(2).ToList();
        SkipIf(players.Count < 2, "the list doesn't show two players who can be signed");
        var (player, other) = (players[0], players[1]);
        Check(!IsMarked(), "another club's player is marked as the club's own");
        RosterTests.Sign(player, GlobalValues.DataTeam);
        foreach (var wait in Page.Drawn()) yield return wait;
        Check(IsMarked(), "a player who just signed isn't marked as the club's own");

        ContractEngine.Instance.FirePlayer(player);
        Check(string.IsNullOrEmpty(player.TeamId), "the game didn't release the player");
        foreach (var wait in Page.Drawn()) yield return wait;
        Check(!IsMarked(), "a released player is still marked as the club's own");

        Set(Mod, "StatisticsPage", false);
        yield return Wait.Until(() => Page.Page == null, "Quality's page to go after the option was turned off", 3f);
        RosterTests.Sign(other, GlobalValues.DataTeam);
        ContractEngine.Instance.FirePlayer(other);
        yield return Wait.Pause(0.5f);
        Check(Page.Page == null, "a release brought Quality's page back with the option off");
        GamePages.Open("home");

        bool IsMarked()
        {
            var row = Page.Parts("Row").FirstOrDefault(r => r.parent.name == "Rows" && Page.Texts(r).Contains(player.Nick));
            Check(row != null, "the player isn't in the list any more");
            return row!.Find("Own") != null;
        }
    }

    /// <summary>
    /// The mod was installed after the club watched a match. The page has added up the season before the match is found. One the game has played
    /// is made into such a match for that. The season is compared with the game's own totals of each tournament.
    /// </summary>
    private static IEnumerable<Wait> FoundLater(bool pastYear)
    {
        DataTournament tournament = null!;
        foreach (var wait in StatsTests.Played(t => tournament = t, toTheEnd: true)) yield return wait;
        var (now, year) = (GlobalValues.CurrentDate.Ticks, tournament.DateEnd.Year);
        SkipIf(year != Today.Year, "the tournament ended last year");

        // The player whose rating depends the most on whether the match was watched.
        var (matchId, player, change) = ("", "", 0.0);
        foreach (var id in tournament.MatchIdList)
        {
            if (MatchStorage.Get(id) is not { IsMatchOver: true } played || played.Date.Year != year) continue;
            var changes = new Dictionary<string, double>();
            foreach (var map in played.MapStats.Snapshot())
                foreach (var record in map._playerStats)
                {
                    if (record.Value.CountsAsLiveSim || !tournament.PlayersStats.TryGetValue(record.Key, out var part) || part?.Stats?.HasMatch(id) != true) continue;
                    record.Value.SetLiveSim(true);
                    changes[record.Key] = changes.GetValueOrDefault(record.Key) + PlayerStats.WatchedChange(record.Value);
                    record.Value.SetLiveSim(false);
                }
            foreach (var (who, by) in changes) if (Math.Abs(by) > Math.Abs(change)) (matchId, player, change) = (id, who, by);
        }
        const double least = 0.5, rounding = 0.1; // A kept year has one decimal for each player.
        SkipIf(Math.Abs(change) < least, "no match makes enough of a difference");

        var watched = LibraryData.Now.WatchedMaps;
        var before = (watched.Averages, watched.LookedBackTo);
        try
        {
            if (pastYear) GlobalValues.CurrentDate = new(new DateTime(year + 1, 1, 1).Ticks);
            yield return Wait.Until(() => Seasons.Of(player, year) != null, "the season", 20f);
            var old = Season();
            Check(Math.Abs(old - Game()) < rounding, $"the season has {old:0.00} rating times rounds, and the game's totals {Game():0.00}");

            var match = MatchStorage.Get(matchId);
            var team = match.Team1Id;
            try
            {
                match.Team1Id = GlobalValues.TeamId;
                SetWatched(match, true);
                (watched.Averages, watched.LookedBackTo) = (WatchedMaps.Averages, new DateTime(match.Date.Ticks).Date.AddDays(1));
                WatchedMaps.LookBack();
            }
            finally
            {
                match.Team1Id = team;
                SetWatched(match, false);
            }
            Check(Math.Abs(Game() - old) > least - rounding, "looking back didn't find the watched match");
            yield return Wait.Until(() => Seasons.Of(player, year) != null, "the season after a watched match was found", 20f);
            Check(Math.Abs(Season() - Game()) < rounding, $"the season has {Season():0.00} rating times rounds without the watched match, and not {Game():0.00}");
        }
        finally
        {
            GlobalValues.CurrentDate = new(now);
            (watched.Averages, watched.LookedBackTo) = before;
            foreach (var matches in watched.Changes.Values) matches.Remove(matchId);
            if (pastYear) SeasonArchive.Now.Forget(year);
        }
        foreach (var wait in FinishClean(() => { })) yield return wait;

        double Season() => Times(Seasons.Of(player, year)!.All);
        double Game() => Times(Ratings.SumOf(player, Ratings.Tournaments(new(year, 1, 1), new(year, 12, 31)), t => t.DateEnd.Year == year));
        static double Times(PlayerStats stats) => stats.Rating * stats.Rounds;

        static void SetWatched(DataMatch match, bool isWatched)
        {
            foreach (var map in match.MapStats.Snapshot())
                foreach (var record in map._playerStats) record.Value.SetLiveSim(isWatched);
        }
    }
}
