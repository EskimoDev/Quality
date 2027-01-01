using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class PageRegressionTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        BuiltIn("team page: names of past tournaments", Mod, PastMatchNames);
        BuiltIn("team pages: ranking in the first month", Mod, FirstMonth, fresh: true);
        BuiltIn("page layout: Escape after leaving a page with a dropdown", Mod, EscapeAfterDropdown);
        BuiltIn("contracts: the button is only on your own teams", Mod, ContractsButton);
        BuiltIn("page layout: buttons at the top go with their page", Mod, TopButtons);
        BuiltIn("match window: panels stay clear of the VS", Mod, ClearOfVersus);
        BuiltIn("ers history: time scales", Mod, TimeScales);
        BuiltIn("past years: only the ones that are needed", Mod, OnlyNeededYears, fresh: true);
    }

    private static IEnumerable<Wait> EscapeAfterDropdown()
    {
        const string hall = Mod + ".hall-of-fame";
        Check(GamePages.Open("squad") || GamePages.Current == "squad", "Squad could not open");
        yield return PageReady("squad", 0.5f);
        var squad = MainWindows._instance._currentWindow.TryCast<SquadWindow>();
        Check(squad != null && squad.IsShown, "Squad isn't shown");
        var rect = Ui.Empty(squad!.transform, "Test dropdown");
        Ui.Place(rect, 250f, 100f, 150f, 30f);
        var pointer = new PointerEventData(EventSystem.current);
        // The page has a dropdown only with more years than fit beside each other.
        var engine = PlayerOfYearEngine.Instance;
        var history = engine._topHistory;
        var years = new Il2CppSystem.Collections.Generic.Dictionary<int, Il2CppSystem.Collections.Generic.List<string>>();
        for (var ago = 1; ago <= 6; ago++)
        {
            var top = new Il2CppSystem.Collections.Generic.List<string>();
            top.Add(GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot()[0].Id);
            years[Seasons.ThisYear - 10 - ago] = top;
        }
        try
        {
            engine._topHistory = years;
            var field = rect.gameObject.AddComponent<StyledDropdown>();
            field.options.Add(new TMP_Dropdown.OptionData("One"));
            field.OnPointerClick(pointer);
            Check(StyledDropdown.IsListOpen, "the dropdown on Squad didn't open");
            MainWindows._instance.SwitchWindows("home");
            Check(field.isActiveAndEnabled && !squad.IsShown, "the game didn't keep Squad built off screen");
            Check(!StyledDropdown.IsListOpen, "the shared list stayed open after the page was parked");
            yield return PageReady("home", 0.5f, next: hall);
            Check(GamePages.Open(hall), "Hall of fame could not open from Home");
            // The page keeps what it showed before until the next frame draws it, so wait until it is the one on show.
            yield return Wait.Until(() => ModPages.IsShown && GamePages.Current == hall && HallDropdown() != null, "Hall of fame and its dropdown", 10f);

            HallDropdown()!.OnPointerClick(pointer);
            Check(StyledDropdown.IsListOpen, "the Hall of fame dropdown didn't open");
            Hotkeys.Run(key => key == KeyCode.Escape);
            Check(!StyledDropdown.IsListOpen && GamePages.Current == hall, "Escape didn't just close the visible dropdown");
            yield return Wait.Pause(0f);
            Hotkeys.Run(key => key == KeyCode.Escape);
            Same("home", GamePages.Current, "the page after pressing Escape again");
        }
        finally
        {
            StyledDropdown.CloseList();
            Ui.Remove(rect);
            engine._topHistory = history;
        }

        static StyledDropdown? HallDropdown() => Active<TacticWindow>().FirstOrDefault(p => p.name == hall)?.GetComponentInChildren<StyledDropdown>();
    }

    private static IEnumerable<Wait> TopButtons()
    {
        static bool Shown() => Active<Button>().Any(b => b.name == "Contracts");
        Set(Mod, "SquadPage", false); // Quality's page has a button of its own instead.
        for (var time = 0; time < 3; time++)
        {
            GamePages.Open("squad");
            yield return Wait.Pause(0f);
            yield return Wait.Pause(0f);
            Check(Shown(), "Contracts isn't there right after Squad opened");
            GamePages.Open("home");
            yield return Wait.Pause(0f);
            yield return Wait.Pause(0f);
            Check(!Shown(), "Contracts is still there after Squad was left");
        }
    }

    /// <summary>Showing the odds moves the VS up, to where the panels are.</summary>
    private static IEnumerable<Wait> ClearOfVersus()
    {
        Set(Mod, "Ratings:PointsPreview", true);
        Set(Mod, "Ratings:MatchReport", true);
        Set(Mod, "Ratings:HeadToHead", false); // With its table too, the panels can be a little smaller. "head to head" checks that they stay clear.
        DataTournament tournament = null!;
        foreach (var wait in StatsTests.Played(t => tournament = t)) yield return wait;
        var rival = DataTeams.ERSTable().Snapshot().First(t => t.Id != GlobalValues.TeamId);
        var (window, current) = (PopupCreator.Instance._debugMatch, GlobalValues.CurrentMatch);
        GlobalValues.CurrentMatch = new DataMatch { Id = "quality-versus", Team1Id = GlobalValues.TeamId, Team2Id = rival.Id, TournamentId = tournament.Id, SeriesType = SeriesType.Bo3, Type = TypeMatch.GROUP, Date = GlobalValues.CurrentDate };
        window.Init();
        yield return Wait.Pause(1f);
        var panel = window._holderCg.transform.Find("QualityMatchPanel").GetComponent<RectTransform>();
        Same(1f, panel.localScale.x, "size of the panels with the odds closed");
        Apart("with the odds closed");
        window._quickMatchWindowCg.transform.root.GetComponentsInChildren<Button>().First(b => b.name == "oddBt").onClick.Invoke();
        yield return Wait.Pause(1.5f);
        Check(panel.localScale.x > 0.7f, $"the panels got as small as {panel.localScale.x:P0}");
        Apart("with the odds open");
        window.Close();
        GlobalValues.CurrentMatch = current;

        void Apart(string when)
        {
            var versus = window._vsRt.GetComponentInChildren<TMP_Text>();
            float Y(Transform of, Vector3 at) => window.transform.InverseTransformPoint(of.TransformPoint(at)).y;
            var (bottom, top) = (Y(panel, panel.rect.min), Y(versus.transform, versus.textBounds.max));
            Check(bottom > top + 5f, $"the panels end at {bottom:0} and the VS starts at {top:0} {when}");
        }
    }

    private static IEnumerable<Wait> TimeScales()
    {
        const string history = Mod + ".ers-history";
        var (team, rival) = (GlobalValues.DataTeam, DataTeams.ERSTable().Snapshot().First(t => t.Id != GlobalValues.TeamId));
        using var past = new ErsHistoryTests.PastYears(team, rival);
        foreach (var wait in TeamNavigationTests.OpenOrganization(team)) yield return wait;
        TeamNavigationTests.Organization(team)!.GetComponentsInChildren<Button>().Single(b => b.name == "Whole career").onClick.Invoke();
        // Until the next frame draws it, the page still has what it showed before.
        yield return Wait.Until(() => ModPages.IsShown && GamePages.Current == history && HasTab("Whole career") && Years() > 0, "the graph and its tabs", 10f);
        Tab("Whole career").onClick.Invoke();
        yield return Wait.Pause(0.2f);
        var all = Years();
        Check(all >= 2, $"the whole career shows {all} years");
        Tab("1 year").onClick.Invoke();
        yield return Wait.Pause(0.2f);
        Check(Years() < all && Years() > 0, $"one year shows {Years()} of {all} years");
        Tab("Whole career").onClick.Invoke();
        yield return Wait.Pause(0.2f);
        Same(all, Years(), "years after going back to the whole career");
        GamePages.Open("home");

        TacticWindow Page() => Active<TacticWindow>().Single(p => p.name == history);
        bool HasTab(string name) => Page().GetComponentsInChildren<Button>().Any(b => b.name == $"Tab {name}");
        Button Tab(string name) => Page().GetComponentsInChildren<Button>().First(b => b.name == $"Tab {name}");
        // The years stand below the graph.
        int Years() => Page().GetComponentsInChildren<TMP_Text>().Count(t => t.text.Length == 4 && int.TryParse(t.text, out var year) && year > 2000);
    }

    private static IEnumerable<Wait> ContractsButton()
    {
        static bool Shown()
        {
            ScreenButtons.Refresh();
            return Active<Button>().Any(b => b.name == "Contracts");
        }
        Set(Mod, "SquadPage", false); // Quality's page has a button of its own instead.
        foreach (var (team, own) in new[] { (GlobalValues.DataTeam, true), (DataTeams.ERSTable().Snapshot().First(t => t.Id != GlobalValues.TeamId), false) })
        {
            GamePages.Open("home");
            yield return PageReady("home", 0.5f);
            GamePages.OpenTeam(team);
            yield return Wait.Until(() => Active<SquadWindow>().Any(w => w._team?.Id == team.Id && w.IsShown), $"the Squad page of {team.Name}", 10f);
            yield return Wait.Pause(0.1f);
            Same(own, Shown(), $"whether Contracts is offered on {team.Name}'s page");
        }
        GamePages.Open("home");
    }

    /// <summary>Opening a past year holds up the game, so an email about one year must not read the whole career.</summary>
    private static IEnumerable<Wait> OnlyNeededYears()
    {
        var (kept, start, last) = (SeasonArchive.Now, GlobalValues.StartGameDate, Seasons.ThisYear - 1);
        GlobalValues.StartGameDate = new(new DateTime(last - 2, 1, 1).Ticks);
        try
        {
            (kept.First, kept.Years) = (0, new());
            _ = Seasons.Of("nobody", last);
            yield return Wait.Until(() => !Seasons.IsReading, "last year to be read", 10f);
            Same($"{last}", string.Join(",", kept.Years.Keys), "years read for one year");
            _ = Seasons.Years;
            yield return Wait.Until(() => Seasons.AllRead, "all years to be read", 20f);
            Same($"{last},{last - 1},{last - 2}", string.Join(",", kept.Years.Keys), "years read for a page");
        }
        finally
        {
            GlobalValues.StartGameDate = start;
            (kept.First, kept.Years) = (0, new());
        }
    }

    private static IEnumerable<Wait> FirstMonth()
    {
        const string overview = Mod + ".team", history = Mod + ".ers-history";
        var team = DataTeams.ERSTable().Snapshot().First(t => t.Id != GlobalValues.TeamId);
        foreach (var wait in TeamPageTests.OpenPage(team)) yield return wait;
        EmptyGraph(overview);
        MainWindows._instance.GoBack();
        yield return Wait.Until(() => TeamNavigationTests.Organization(team) != null, "Organization after leaving Overview", 5f);
        TeamNavigationTests.Organization(team)!.GetComponentsInChildren<Button>().Single(b => b.name == "Whole career").onClick.Invoke();
        yield return Wait.Until(() => GamePages.Current == history && Active<Button>().Any(b => b.name == "Team Squad"), "ERS history", 5f);
        EmptyGraph(history);
        MainWindows._instance.GoBack();
        yield return Wait.Until(() => TeamNavigationTests.Organization(team) != null, "Organization after leaving ERS history", 5f);
        Set(Mod, "TeamPage", false);
        Set(Mod, "ErsHistory", false);
        Check(!TeamNavigationTests.Organization(team)!.GetComponentsInChildren<Button>().Any(b => b.name is "Overview" or "Whole career"),
            "Organization still offers the ranking pages with the options off");
        GamePages.Open("home");

        static void EmptyGraph(string name)
        {
            var page = Active<TacticWindow>().Single(p => p.name == name);
            Check(!page.GetComponentsInChildren<RectTransform>().Any(r => r.name == "Graph"), "a graph appeared with only one month");
            var texts = page.GetComponentsInChildren<TMP_Text>().Select(t => t.text).ToList();
            Same(1, texts.Count(t => t == "There is only one month of ranking history so far."), "the first month's message");
            Check(!texts.Any(t => t.StartsWith("Each point") || t.StartsWith("Still reading") || t.StartsWith("The game notes the ranking")), "graph notes appeared with no graph");
        }
    }

    private static IEnumerable<Wait> PastMatchNames()
    {
        DataTeam team = null!;
        foreach (var wait in TeamPageTests.SomeTeamPlayed(t => team = t)) yield return wait;
        var rival = DataTeams.ERSTable().Snapshot().First(t => t.Id != team.Id);
        var stats = TeamStatsDatabase.Get(team.Id);
        var history = stats.OverAll._matchHistory;
        var honours = stats._careerHonours;
        var year = Seasons.ThisYear - 1;
        var date = new DateTime(year, 12, 30);
        var match = new DataMatch
        {
            Id = "quality-test-past-match", TournamentId = "quality-test-past-tournament", Date = new(date.Ticks),
            Team1Id = team.Id, Team2Id = rival.Id, Team1Score = 2, Team2Score = 1, Type = TypeMatch.GROUP, IsMatchOver = true,
        };
        var archive = SeasonArchive.Now.Finishes;
        var trophyRows = DataTournaments.Instance._pastHistoryRows;
        MatchStorage.Add(match);
        history.Add(match.Id);
        try
        {
            foreach (var wait in TeamPageTests.OpenPage(team, "Matches")) yield return wait;
            Check(Result().Where(t => t != "").SequenceEqual(new[] { $"{date:d MMM yyyy}", rival.Name, "2-1" }), "an unknown past tournament had a name");

            archive[match.TournamentId] = new() { Name = "Past cup", End = date };
            foreach (var wait in ShowMatchesAgain()) yield return wait;
            Check(Result().Contains("Past cup"), "the archive name was missing from the match result");

            archive.Remove(match.TournamentId);
            trophyRows[match.TournamentId] = new() { Id = match.TournamentId, Name = "Past series", DateEnd = new(date.Ticks) };
            foreach (var wait in ShowMatchesAgain()) yield return wait;
            Check(Result().Contains("Past series"), "the trophy board name was missing from the match result");

            trophyRows.Remove(match.TournamentId);
            stats._careerHonours = new();
            stats._careerHonours.Add(new CareerHonour { TournamentId = match.TournamentId, TournamentName = "Past final", Year = year, Tier = TournamentType.T2, Place = 1 });
            foreach (var wait in ShowMatchesAgain()) yield return wait;
            Check(Result().Contains("Past final"), "the trophy name was missing from the match result");

            Set(Mod, "TeamPage", false);
            foreach (var wait in TeamNavigationTests.OpenOrganization(team)) yield return wait;
            Check(!TeamNavigationTests.Organization(team)!.GetComponentsInChildren<Button>().Any(b => b.name == "Overview"), "Overview was available with Team overview off");
        }
        finally
        {
            archive.Remove(match.TournamentId);
            trophyRows.Remove(match.TournamentId);
            stats._careerHonours = honours;
            history.Remove(match.Id);
            MatchStorage.Remove(match.Id);
            GamePages.Open("home");
        }

        string[] Result() => TeamPageTests.Rows().Single(r => r[0] == $"{date:d MMM yyyy}" && r[^1] == "2-1" && r.Contains(rival.Name));
        static IEnumerable<Wait> ShowMatchesAgain()
        {
            Click("Tab Trophies");
            yield return Wait.Pause(0.1f);
            Click("Tab Matches");
            yield return Wait.Pause(0.1f);
        }
    }
}
