using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class PageLayoutTests
{
    private const string Mod = "eskimodev.quality";
    private const string Hall = Mod + ".hall-of-fame", History = Mod + ".ers-history", Overview = Mod + ".team";

    internal static void Register()
    {
        BuiltIn("page layout: Hall of fame leaves room for Settings and Escape goes back", Mod, SideMenu);
        BuiltIn("page layout: names above the groups on the left", Mod, Sections);
        BuiltIn("page layout: team buttons open the right team and history has a taller graph", Mod, TeamGraphs);
    }

    private static IEnumerable<Wait> Sections()
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        var buttons = MainWindows._instance._topLogo._allLeftButtons.Where(b => b != null).Select(b => b.GetComponent<RectTransform>()).ToArray();
        var menu = buttons.First(b => b.name == "home").parent;
        RectTransform[] Names() => menu.GetComponentsInChildren<RectTransform>().Where(r => r.name == "QualitySection").ToArray();
        float Top(RectTransform rect) => menu.InverseTransformPoint(rect.TransformPoint(new Vector3(0f, rect.rect.yMax))).y;
        float Bottom(RectTransform rect) => menu.InverseTransformPoint(rect.TransformPoint(new Vector3(0f, rect.rect.yMin))).y;

        Set(Mod, "HallOfFame", false);
        Set(Mod, "MenuSections", false);
        yield return Wait.Pause(0.2f);
        Same(0, Names().Length, "names with the option off");
        var before = buttons.Where(b => b.gameObject.activeInHierarchy).Select(b => (b.name, Top: Mathf.Round(Top(b)), Bottom: Mathf.Round(Bottom(b)))).ToList();

        foreach (var hall in new[] { false, true })
        {
            Set(Mod, "HallOfFame", hall);
            Set(Mod, "MenuSections", true);
            yield return Wait.Pause(0.2f);
            foreach (var first in new[] { "squad", "scouting", "tournaments", "basecamp", "sponsors" })
            {
                var button = buttons.First(b => b.name == first);
                Same(1, Names().Count(n => Mathf.Abs(Bottom(n) - Top(button)) < 2f), $"names right above {first}, Hall of fame {hall}");
            }
            var shown = buttons.Where(b => b.gameObject.activeInHierarchy).Concat(Names()).OrderByDescending(Top).ToList();
            foreach (var (above, below) in shown.Zip(shown.Skip(1), (a, b) => (a, b)))
                Check(Bottom(above) + 0.5f >= Top(below), $"{above.name} overlaps {below.name}, Hall of fame {hall}");
            Check(buttons.Where(b => b.gameObject.activeInHierarchy).All(b => b.rect.height > 36f), $"the buttons got too low to click, Hall of fame {hall}");
        }

        Set(Mod, "HallOfFame", false);
        Set(Mod, "MenuSections", false);
        yield return Wait.Pause(0.2f);
        Same(string.Join(", ", before), string.Join(", ", buttons.Where(b => b.gameObject.activeInHierarchy).Select(b => (b.name, Top: Mathf.Round(Top(b)), Bottom: Mathf.Round(Bottom(b))))), "the menu after turning the names off");
    }

    private static IEnumerable<Wait> SideMenu()
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        Same("home", GamePages.Current, "the page before opening Hall of fame");
        var menu = MainWindows._instance._topLogo;
        var buttons = menu._allLeftButtons;
        var settings = buttons.First(b => b != null && b.name == "settings").GetComponent<RectTransform>();
        var tournaments = buttons.First(b => b != null && b.name == "tournaments").GetComponent<RectTransform>();
        var statistics = buttons.First(b => b != null && b.name == "statistic").GetComponent<RectTransform>();
        var parent = settings.parent;
        var spacers = Enumerable.Range(0, parent.childCount).Select(i => parent.GetChild(i))
            .Where(t => t.name.StartsWith("------spacer")).Select(t => t.GetComponent<RectTransform>()).ToArray();
        Set(Mod, "MenuSections", false); // Those need the space themselves.
        Set(Mod, "HallOfFame", false);
        yield return Wait.Pause(0f);
        Check(!buttons.Any(b => b != null && b.name == Hall && b.gameObject.activeInHierarchy), "Hall of fame stayed visible when turned off");
        var settingsAt = settings.position;
        var tournamentsHeight = tournaments.rect.height;
        var statisticsAt = statistics.position;
        var spacerHeights = spacers.Select(s => s.rect.height).ToArray();
        Set(Mod, "HallOfFame", true);
        yield return Wait.Pause(0f);
        var hall = buttons.First(b => b != null && b.name == Hall && b.gameObject.activeInHierarchy);
        // A hidden International button can be between these two siblings.
        Check(!buttons.Any(b => b != null && b.name == NationalMatchDayTests.InternationalPage && b.gameObject.activeInHierarchy),
            "International is visible with national events off");
        var ordered = buttons.Where(b => b != null && b.gameObject.activeInHierarchy)
            .Select(b => b.GetComponent<RectTransform>()).OrderByDescending(r => Edge(r, r.rect.yMax)).ToArray();
        var at = System.Array.IndexOf(ordered.Select(r => r.name).ToArray(), Hall);
        Check(at > 0 && ordered[at - 1].name == tournaments.name, "Hall of fame isn't directly under Tournaments");
        for (var i = 1; i < ordered.Length; i++)
            Check(Edge(ordered[i - 1], ordered[i - 1].rect.yMin) + 0.01f >= Edge(ordered[i], ordered[i].rect.yMax), $"{ordered[i - 1].name} overlaps {ordered[i].name}");
        Same(settingsAt, settings.position, "the Settings button's position");
        Same(tournamentsHeight, tournaments.rect.height, "the Tournaments button's height");
        Check(spacers.Length > 0 && spacers[0].rect.height < spacerHeights[0], "the spacers didn't make room for Hall of fame");
        for (var i = 1; i < spacers.Length; i++)
            Check(Mathf.Abs((spacerHeights[i] - spacers[i].rect.height) - (spacerHeights[0] - spacers[0].rect.height)) < 0.01f, "the spacers shrank by different amounts");

        Check(GamePages.Open(Hall), "Hall of fame could not be clicked");
        yield return Wait.Until(() => GamePages.Current == Hall && HallOfFameTests.Parts("Tab Best players").Length == 1, "the Hall of fame page", 10f);
        CheckHighlight(hall.GetComponent<RectTransform>());
        yield return Wait.Pause(0f);
        var beforeEscape = $"Quality menu open: {ModMenu.IsOpen}, popup active: {GamePages.IsCovered()}, shared list open: {StyledDropdown.IsListOpen}, back entries: {MainWindows._instance._historyBack.Count}";
        Hotkeys.Run(key => key == KeyCode.Escape);
        Same("home", GamePages.Current, $"the page after Escape ({beforeEscape})");
        yield return PageReady("home", 0.5f, next: "settings");

        Check(GamePages.Open("settings"), "Settings could not be clicked with Hall of fame shown");
        yield return PageReady("settings", 0.5f, next: "statistic");
        CheckHighlight(settings);
        Check(GamePages.Open("statistic"), "Statistics could not be clicked");
        yield return PageReady("statistic", 0.5f);
        CheckHighlight(statistics);
        Set(Mod, "HallOfFame", false);
        yield return Wait.Pause(0f);
        Check(!hall.gameObject.activeInHierarchy, "Hall of fame stayed visible when turned off again");
        Same(statisticsAt, statistics.position, "the restored Statistics position");
        for (var i = 0; i < spacers.Length; i++) Same(spacerHeights[i], spacers[i].rect.height, "the restored spacer height");
        CheckHighlight(statistics);
        GamePages.Open("home");

        float Edge(RectTransform rect, float y) => settings.parent.InverseTransformPoint(rect.TransformPoint(new Vector3(rect.rect.center.x, y))).y;
        void CheckHighlight(RectTransform selected)
        {
            var bar = menu._bgForBtns.rectTransform;
            Check(bar.gameObject.activeInHierarchy, $"the gold bar is hidden on {selected.name}");
            Check((bar.position - selected.position).sqrMagnitude < 0.01f, $"the gold bar missed {selected.name}");
            Check(Mathf.Abs(bar.rect.height - selected.rect.height) < 0.01f, $"the gold bar is the wrong height for {selected.name}");
        }
    }

    private static IEnumerable<Wait> TeamGraphs()
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        var team = DataTeams.ERSTable().Snapshot().First(t => t.Id != GlobalValues.TeamId);
        using var past = new ErsHistoryTests.PastYears(team, GlobalValues.DataTeam);
        Set(Mod, "ErsHistory", false);
        Set(Mod, "TeamPage", false);
        foreach (var wait in TeamNavigationTests.OpenOrganization(team)) yield return wait;
        Check(TeamButton("Whole career") == null && TeamButton("Overview") == null, "a button appeared with its option off");

        Set(Mod, "ErsHistory", true);
        Set(Mod, "TeamPage", true);
        yield return Wait.Until(() => TeamButton("Whole career") != null && TeamButton("Overview") != null, "both buttons on Organization", 5f);
        TeamButton("Overview")!.onClick.Invoke();
        // The page opens on the tab that was used last.
        yield return Wait.Until(() => Active<Button>().Any(b => b.name == "Tab World ranking"), "the overview", 10f);
        Active<Button>().First(b => b.name == "Tab World ranking").onClick.Invoke();
        yield return Wait.Until(() => Graph(Overview) != null, "the team's overview graph", 10f);
        var shortGraph = Graph(Overview)!.rect.height;
        MainWindows._instance.GoBack();
        yield return Wait.Until(() => TeamButton("Whole career") != null, "Organization after going back", 10f);
        TeamButton("Whole career")!.onClick.Invoke();
        yield return Wait.Until(() => Graph(History) != null, "the whole career graph", 10f);
        yield return Wait.Until(() => MainWindows._instance._nameWindow.text.Contains(team.Name), "the title with the right team", 3f);
        Check(Graph(History)!.rect.height > shortGraph, "the whole career graph is no taller than the overview graph");
        foreach (var wait in TeamNavigationTests.FollowSquadLink(History, team)) yield return wait;
        GamePages.Open("home");

        Button? TeamButton(string caption) => TeamNavigationTests.Organization(team)?.GetComponentsInChildren<Button>()
            .FirstOrDefault(b => b != null && b.name == caption && b.transform.parent.name == "QualityTeamButtons");
        static RectTransform? Graph(string name) => GamePages.Current == name
            ? Active<RectTransform>().FirstOrDefault(r => r.name == "Graph" && r.GetComponentInParent<TacticWindow>()?.name == name) : null;
    }
}
