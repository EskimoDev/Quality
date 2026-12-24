using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>The page about a team, the buttons that open it, and what each of its parts shows.</summary>
internal static class TeamPageTests
{
    private const string Mod = "eskimodev.quality", PageName = "eskimodev.quality.team", Caption = "Overview";

    internal static void Register()
    {
        Tests.BuiltIn("team page: opens for any team", Mod, Opens);
        Tests.BuiltIn("team page: months in the top 30", Mod, TopThirty);
        Tests.BuiltIn("team page: trophies in order", Mod, Trophies);
        Tests.BuiltIn("team page: last matches", Mod, LastMatches);
        Tests.BuiltIn("team page: the coming match is the one played", Mod, ComingMatch);
    }

    private static Transform? Page => Active<RectTransform>().FirstOrDefault(r => r.name == PageName);
    private static RectTransform[] Parts(string name) => Page is { } page ? page.GetComponentsInChildren<RectTransform>().Where(r => r.name == name).ToArray() : Array.Empty<RectTransform>();
    private static string[] Texts(Component? of) => of == null ? Array.Empty<string>() : of.GetComponentsInChildren<TMP_Text>().Select(t => t.text).ToArray();
    internal static string[][] Rows() => Parts("Row").OrderByDescending(r => r.position.y).Select(r => Texts(r)).ToArray();
    private static string Title => MainWindows._instance._nameWindow.text;

    private static Button? ButtonIn<T>(string caption = Caption) where T : Component =>
        Active<T>().SelectMany(page => page.GetComponentsInChildren<Button>()).FirstOrDefault(b => b.name == caption && b.transform.parent.name == "QualityTeamButtons");

    internal static IEnumerable<Wait> OpenPage(DataTeam team, string tab = "World ranking")
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        foreach (var wait in TeamNavigationTests.OpenOrganization(team)) yield return wait;
        yield return Wait.Until(() => ButtonIn<OrganizationWindow>() != null, "Overview on Organization", 5f);
        ButtonIn<OrganizationWindow>()!.onClick.Invoke();
        yield return Wait.Until(() => GamePages.Current == PageName && Title.Contains(team.Name) && Parts($"Tab {tab}").Length == 1, "the page about the team", 5f);
        Click($"Tab {tab}");
        yield return Wait.Pause(0.1f);
        Check(Parts($"Tab {tab}").Single().Find("Here")?.gameObject.activeSelf == true, $"{tab} isn't marked as the open tab");
    }

    private static string Fact(string label)
    {
        var texts = Texts(Parts("Profile").Single());
        var at = Array.IndexOf(texts, label);
        Check(at >= 0 && at + 1 < texts.Length, $"the top of the page has no {label}: {string.Join(" | ", texts)}");
        return texts[at + 1];
    }

    private static IEnumerable<Wait> Opens()
    {
        var table = new List<DataTeam>();
        foreach (var other in DataTeams.ERSTable()) table.Add(other);
        var team = table.Skip(10).First(t => t.Id != GlobalValues.DataTeam.Id && t.GetMainSquadPlayers().Count == 5);
        using var past = new ErsHistoryTests.PastYears(team, table[0]);
        foreach (var wait in OpenPage(team)) yield return wait;

        var squad = team.GetMainSquadPlayers().Snapshot();
        Same($"#{table.FindIndex(t => t.Id == team.Id) + 1}", Fact("World rank"), "the rank");
        Same($"{squad.Sum(p => p.Age) / 5.0:0.0}", Fact("Average age"), "the average age");
        var coach = DataStaffs.GetByRoleAndTeam(StaffRole.Coach, team.Id);
        Check(coach == null ? Fact("Coach") == "None" : Fact("Coach") != "None", $"the coach is {Fact("Coach")}");
        var people = Parts("Person").OrderBy(p => p.position.x).ToArray();
        Same(string.Join(", ", squad.Select(p => p.Nick)), string.Join(", ", people.Select(p => Texts(p)[0])), "the line-up");
        Check(people.All(p => p.GetComponentInChildren<ImageLoader>() != null), "someone has no photo");
        Check(Parts("Graph").Length == 1, "there is no ERS history");

        people[0].GetComponent<Button>().onClick.Invoke();
        yield return Wait.Until(() => GamePages.Current != PageName && Active<Player>().Any(p => p._player?.Id == squad[0].Id), "the player's page after a click on the photo", 10f);
        MainWindows._instance.GoBack();
        yield return Wait.Until(() => GamePages.Current == PageName && Title.Contains(team.Name), "the team again after going back", 5f);

        Set(Mod, "StatisticsPage", false); // The game only fills its own lists without Quality's page over them.
        yield return Wait.Pause(0.1f);
        GamePages.Open("statistic");
        yield return Wait.Until(() => Active<StatisticWindow>().Length > 0, "Statistics", 15f);
        Active<StatisticWindow>()[0].ShowTeams();
        yield return Wait.Until(() => ButtonIn<StatisticTeams>() != null, "the button on Statistics", 15f);
        var row = Active<StatisticTeams>()[0]._rows.Snapshot().Last(r => r.gameObject.activeInHierarchy && r.Team != null);
        var name = row.Team.Name;
        Active<StatisticTeams>()[0].OnRowClickHandler(row);
        yield return Wait.Pause(0.2f);
        ButtonIn<StatisticTeams>()!.onClick.Invoke();
        yield return Wait.Until(() => GamePages.Current == PageName && Title.Contains(name), $"the page for {name}", 5f);

        Set(Mod, "TeamPage", false);
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        foreach (var wait in TeamNavigationTests.OpenOrganization(team)) yield return wait;
        yield return Wait.Until(() => ButtonIn<OrganizationWindow>("Whole career") != null, "Whole career on Organization", 5f);
        Check(ButtonIn<OrganizationWindow>() == null, "the button stayed with the option off");
        Set(Mod, "TeamPage", true);
        yield return Wait.Pause(0.1f);
        Check(ButtonIn<OrganizationWindow>() != null, "the button didn't come back with the option on");
        GamePages.Open("home");
    }

    /// <summary>The career gets two made-up years in which this team is the only one with points, so it was first in all of those months.</summary>
    private static IEnumerable<Wait> TopThirty()
    {
        var table = new List<DataTeam>();
        foreach (var other in DataTeams.ERSTable()) table.Add(other);
        var team = table[40];
        var recent = Rankings.History(team);
        Check(recent.Count > 1, "the fixture needs a team with a ranking");
        var first = Seasons.ThisYear - 2;
        SeasonArchive.Year Year(string points) => new() { Players = { ["nobody"] = "" }, Points = { [team.Id] = points + new string(',', 11) }, LineUps = new() };
        var kept = SeasonArchive.Now;
        var (oldFirst, oldYears, oldStart) = (kept.First, kept.Years, GlobalValues.StartGameDate);
        try
        {
            GlobalValues.StartGameDate = new(new DateTime(first, 1, 1).Ticks);
            (kept.First, kept.Years) = (first, new() { [first] = Year("3000"), [first + 1] = Year("") });
            foreach (var wait in OpenPage(team)) yield return wait;
            yield return Wait.Until(() => !Texts(Page).Any(t => t.StartsWith("Still reading")), "the reading to end", 20f);

            var before = (recent[0].Month.Year - first) * 12 + recent[0].Month.Month - 1;
            // Today's place is 41, whatever teams with the same points make of it.
            var top = before + recent.Take(recent.Count - 1).Count(m => m.Place <= 30);
            Same($"about {top} of {before + recent.Count} months", Fact("In the top 30"), "the time in the top 30");
        }
        finally
        {
            (kept.First, kept.Years, GlobalValues.StartGameDate) = (oldFirst, oldYears, oldStart);
            GamePages.Open("home");
        }
    }

    /// <summary>A team that played in a finished tournament.</summary>
    internal static IEnumerable<Wait> SomeTeamPlayed(Action<DataTeam> use)
    {
        DataTournament tournament = null!;
        foreach (var wait in StatsTests.Played(t => tournament = t, toTheEnd: true)) yield return wait;
        DataTeam? found = null;
        foreach (var team in tournament.TeamsStats)
            if (found == null && team.Value?.Stats is { MapPlayed: > 0 }) found = DataTeams.Get(team.Key);
        use(found ?? throw new TestFailed("no team in the tournament is in the game's list"));
    }

    private static IEnumerable<Wait> Trophies()
    {
        DataTeam team = null!;
        foreach (var wait in SomeTeamPlayed(t => team = t)) yield return wait;
        var (stats, year) = (TeamStatsDatabase.Get(team.Id), Seasons.ThisYear - 1);
        Check(stats != null, "the team has no statistics");
        var before = stats!._careerHonours;
        try
        {
            var honours = new Il2CppSystem.Collections.Generic.List<CareerHonour>();
            void Won(string name, int when, TournamentType tier, int place) =>
                honours.Add(new CareerHonour { TournamentId = name, TournamentName = name, LogoKey = "", Year = when, Tier = tier, Place = place });
            Won("Old second", year - 1, TournamentType.T2, 2);
            Won("Small cup", year - 1, TournamentType.T2, 1);
            Won("Older big cup", year - 1, TournamentType.T1, 1);
            Won("Big cup", year, TournamentType.T1, 1);
            Won("A Major", year, TournamentType.Major, 1);
            Won("Lost final", year, TournamentType.T1, 2);
            Won("Tiny cup", year, TournamentType.T3, 1);
            stats._careerHonours = honours;
            foreach (var wait in OpenPage(team, "Trophies")) yield return wait;
            // The last two texts of a row are what it is and the year.
            Same("A Major, Big cup, Older big cup, Small cup, Old second", string.Join(", ", Rows().Select(r => r[^2])), "trophies");
            Same("1, 2, 1, 1", string.Join(", ", Parts("Trophy").OrderBy(t => t.position.x).Select(t => Texts(t).First(x => int.TryParse(x, out _)))), "numbers in the trophy row");

            stats._careerHonours = new();
            foreach (var wait in OpenPage(team, "Trophies")) yield return wait;
            Same(0, Parts("Trophy").Length + Rows().Length, "trophies of a team without any");
            Check(Texts(Page).Contains("No trophies yet."), "the page doesn't say that there are none");
        }
        finally
        {
            stats._careerHonours = before;
            GamePages.Open("home");
        }
    }

    private static IEnumerable<Wait> LastMatches()
    {
        DataTeam team = null!;
        foreach (var wait in SomeTeamPlayed(t => team = t)) yield return wait;
        // From the game's matches themselves, newest first.
        var expected = new List<(string Rival, string Score, bool Won)>();
        foreach (var id in Enumerable.Reverse(TeamStatsDatabase.Get(team.Id).OverAll._matchHistory.Snapshot()))
        {
            if (expected.Count == 10) break;
            if (MatchStorage.Get(id) is not { IsMatchOver: true } match || match.Type is TypeMatch.TRAINING or TypeMatch.QUALIFICATION) continue;
            var (own, theirs, rival) = match.Team1Id == team.Id ? (match.Team1Score, match.Team2Score, match.Team2) : (match.Team2Score, match.Team1Score, match.Team1);
            expected.Add((rival.Name, $"{own}-{theirs}", match.WinnerId == team.Id));
        }
        Check(expected.Count > 0, "the team has no matches");

        foreach (var wait in OpenPage(team, "Matches")) yield return wait;
        yield return Wait.Until(() => !Texts(Page).Any(t => t.StartsWith("Still reading")), "the matches", 20f);
        // Coming matches are in the same place, but have no score.
        var rows = Parts("Row").OrderByDescending(r => r.position.y).Select(r => r.GetComponentsInChildren<TMP_Text>().ToArray())
            .Where(t => System.Text.RegularExpressions.Regex.IsMatch(t[^1].text, @"^\d+-\d+$")).ToArray();
        Same(expected.Count, rows.Length, "matches on the page");
        for (var i = 0; i < rows.Length; i++)
        {
            Same(expected[i].Score, rows[i][^1].text, $"the score of match {i + 1}");
            Check(rows[i].Any(t => t.text == expected[i].Rival), $"match {i + 1} isn't against {expected[i].Rival}");
            Same(expected[i].Won, rows[i][^1].color == Look.Accent, $"whether match {i + 1} is green");
        }
        GamePages.Open("home");
    }

    /// <summary>Notes what the page says about a team's next match, and then lets the game play it.</summary>
    private static IEnumerable<Wait> ComingMatch()
    {
        (DataTeam Team, DataTeam Rival, DataTournament Tournament)? found = null;
        for (var day = 0; day < 21 && (found = Drawn()) == null; day++)
        {
            Situation.Clear();
            foreach (var wait in QualityTests.AdvanceWithoutPause(skip: false)) yield return wait;
        }
        SkipIf(found == null, "no tournament drew a match ahead within three weeks");
        var (team, rival, tournament) = found!.Value;

        foreach (var wait in OpenPage(team, "Matches")) yield return wait;
        var row = Rows().FirstOrDefault(r => r.Contains(rival.Name) && r.Contains(tournament.Name) && r[^1].StartsWith("Best of"));
        Check(row != null, $"the match against {rival.Name} in {tournament.Name} isn't on the page");
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);

        var history = TeamStatsDatabase.Get(team.Id).OverAll._matchHistory;
        var played = history.Count;
        for (var day = 0; day < 10 && history.Count == played; day++)
        {
            Situation.Clear();
            foreach (var wait in QualityTests.AdvanceWithoutPause(skip: false)) yield return wait;
            history = TeamStatsDatabase.Get(team.Id).OverAll._matchHistory;
        }
        Check(history.Count > played, $"{team.Name} didn't play within ten days");
        var match = MatchStorage.Get(history[played]);
        Same(rival.Id, match.Team1Id == team.Id ? match.Team2Id : match.Team1Id, "the opponent in the match that was played");
        Same(row![0], $"{new DateTime(match.Date.Ticks):d MMM yyyy}", "the day it was announced for");
        Same(row[^1], $"Best of {(int)match.SeriesType}", "the format");

        static (DataTeam, DataTeam, DataTournament)? Drawn()
        {
            foreach (var tournament in Invitations.Scheduled)
            {
                if (tournament.State != TournamentState.InProgress || tournament.CurrentStage is not { Round: > 0 } stage || stage.TryCast<SwissStage>() != null) continue;
                if (!stage.Rounds.TryGetValue(stage.Round, out var buckets)) continue;
                foreach (var pair in buckets.Snapshot().SelectMany(b => b.Pairs.Snapshot()))
                    if (pair.IsFull && !pair.HasMatch && pair.Team1Id != GlobalValues.DataTeam.Id && pair.Team2Id != GlobalValues.DataTeam.Id
                        && DataTeams.Get(pair.Team1Id) is { } one && DataTeams.Get(pair.Team2Id) is { } other) return (one, other, tournament);
            }
            return null;
        }
    }
}
