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

/// <summary>The page with a team's ranking over the whole career, the ways to it, and the line-ups it shows.</summary>
internal static class ErsHistoryTests
{
    private const string Mod = "eskimodev.quality", PageName = "eskimodev.quality.ers-history", Caption = "Whole career";

    internal static void Register()
    {
        Tests.BuiltIn("ers history: years on one page", Mod, WholeCareer);
        Tests.BuiltIn("ers history: opens for any team", Mod, OpensForAnyTeam);
        Tests.BuiltIn("ers history: line-ups of past months", Mod, LineUps);
    }

    private static Transform? Page => Active<RectTransform>().FirstOrDefault(r => r.name == PageName);
    private static RectTransform[] Parts(string name) => Page is { } page ? page.GetComponentsInChildren<RectTransform>().Where(r => r.name == name).ToArray() : Array.Empty<RectTransform>();
    private static string[] Texts() => Page is { } page ? page.GetComponentsInChildren<TMP_Text>().Select(t => t.text).ToArray() : Array.Empty<string>();
    private static string Title => MainWindows._instance._nameWindow.text;

    /// <summary>Two past years with points and line-ups, without playing days or changing the game's current date.</summary>
    internal sealed class PastYears : IDisposable
    {
        private readonly SeasonArchive.Kept _kept = SeasonArchive.Now;
        private readonly (int First, Dictionary<int, SeasonArchive.Year> Years, Il2CppSystem.DateTime Start) _before;
        internal int First { get; } = Seasons.ThisYear - 2;

        internal PastYears(DataTeam team, DataTeam rival, bool findFirst = false)
        {
            _before = (_kept.First, _kept.Years, GlobalValues.StartGameDate);
            var squad = team.GetMainSquadPlayers().Snapshot();
            SeasonArchive.Year Year(string ours, string theirs, string lineUps) => new()
            {
                Players = { ["nobody"] = "" }, People = squad.Select(p => p.Id).ToList(),
                Points = { [team.Id] = ours + new string(',', 11), [rival.Id] = theirs }, LineUps = new() { [team.Id] = lineUps + new string(',', 11) },
            };
            GlobalValues.StartGameDate = new(new DateTime(First, 1, 1).Ticks);
            _kept.First = findFirst ? 0 : First;
            _kept.Years = new() { [First] = Year("3000", "2000,,4000,,,,,,,,,", string.Join(".", squad.Select((_, i) => i))), [First + 1] = Year("", new string(',', 11), "") };
        }

        public void Dispose() => (_kept.First, _kept.Years, GlobalValues.StartGameDate) = _before;
    }

    /// <summary>The career gets two made-up years, in which one other team overtakes this one in March of the first.</summary>
    private static IEnumerable<Wait> WholeCareer()
    {
        var table = new List<DataTeam>();
        foreach (var other in DataTeams.ERSTable()) table.Add(other);
        var (team, rival) = (table[40], table[41]);
        var recent = Rankings.History(team);
        Check(recent.Count > 1 && recent.All(m => m.Place > 1), "the fixture needs a team that wasn't first in the last year");
        var squad = team.GetMainSquadPlayers().Snapshot();
        // The first year isn't known yet, so the library has to look for one more.
        using var past = new PastYears(team, rival, findFirst: true);
        var first = past.First;
        try
        {
            foreach (var wait in TeamNavigationTests.OpenOrganization(team)) yield return wait;
            yield return Wait.Until(() => ButtonIn<OrganizationWindow>() != null, "Whole career on Organization", 5f);
            ButtonIn<OrganizationWindow>()!.onClick.Invoke();
            yield return Wait.Until(() => Texts().Any(t => t.StartsWith("Still reading")), "the page to say that it is reading", 5f);
            yield return Wait.Until(() => Seasons.AllRead && !Texts().Any(t => t.StartsWith("Still reading")), "the reading to end", 20f);
            Check(Title.Contains(team.Name), $"the title is {Title}");
            Parts("Tab Whole career").FirstOrDefault()?.GetComponent<Button>().onClick.Invoke();
            yield return Wait.Pause(0.1f);

            Check(Texts().Contains("about #1"), "the best rank isn't the one from two years ago");
            Check(Texts().Contains("months at the best rank") && Texts().Contains("2"), "the two months at the best rank aren't counted");
            var months = (GlobalValues.CurrentDate.Year - first) * 12 + GlobalValues.CurrentDate.Month;
            Same(months, Parts("Reach").Length, "months in the graph");
            Same(3, Parts("Mark").Length, "marks at a new year");
            var paler = Parts("Line").Count(l => l.GetComponent<Image>().color.a < 0.9f);
            Same((recent[0].Month.Year - first) * 12 + recent[0].Month.Month - 1, paler, "paler parts, one for each month the game has forgotten");

            var areas = Parts("Reach").OrderBy(r => r.position.x).ToArray();
            Same("", Shown(), "what is shown without the mouse");
            foreach (var (at, words) in new[]
            {
                (0, new[] { $"{new DateTime(first, 1, 1):MMMM yyyy}", "about #1", $"{3000:N0} points", squad[0].Nick }),
                (2, new[] { $"{new DateTime(first, 3, 1):MMMM yyyy}", "about #2 | down 1" }),
                (areas.Length - 1, new[] { $"#{table.IndexOf(team) + 1}", $"{team.ERS:N0} points", squad[0].Nick }),
            })
            {
                var pointer = new PointerEventData(EventSystem.current);
                var parts = areas[at].GetComponentsInChildren<Selectable>();
                foreach (var part in parts) part.OnPointerEnter(pointer);
                yield return Wait.Until(() => Shown() != "", $"the card of month {at + 1}", 5f);
                var shown = Shown();
                foreach (var word in words) Check(shown.Contains(word), $"month {at + 1} shows \"{shown}\" without {word}");
                foreach (var part in parts) part.OnPointerExit(pointer);
                yield return Wait.Until(() => Shown() == "", $"the card of month {at + 1} to go", 5f);
            }

            // Months from before the career are the game's invention and stay out.
            GlobalValues.StartGameDate = new(new DateTime(GlobalValues.CurrentDate.Year, GlobalValues.CurrentDate.Month, 1).AddMonths(-1).Ticks);
            GamePages.Open("home");
            yield return PageReady("home", 0.5f);
            foreach (var wait in TeamNavigationTests.OpenOrganization(team)) yield return wait;
            yield return Wait.Until(() => ButtonIn<OrganizationWindow>() != null, "Whole career on Organization again", 5f);
            ButtonIn<OrganizationWindow>()!.onClick.Invoke();
            yield return Wait.Until(() => Parts("Reach").Length == 2, "a graph from the career's first month on", 5f);
        }
        finally
        {
            GamePages.Open("home");
        }

        static string Shown() => string.Join(" | ", GraphCardTests.Texts());
    }

    private static Button? ButtonIn<T>() where T : Component =>
        Active<T>().SelectMany(page => page.GetComponentsInChildren<Button>()).FirstOrDefault(b => b.name == Caption);

    private static IEnumerable<Wait> OpensForAnyTeam()
    {
        Set(Mod, "StatisticsPage", false); // The game only fills its own lists without Quality's page over them.
        yield return Wait.Pause(0.1f);
        GamePages.Open("statistic");
        yield return Wait.Until(() => Active<StatisticWindow>().Length > 0, "Statistics", 15f);
        Active<StatisticWindow>()[0].ShowTeams();
        yield return Wait.Until(() => ButtonIn<StatisticTeams>() != null, "the button on Statistics", 15f);
        var statistics = Active<StatisticTeams>()[0];
        var row = statistics._rows.Snapshot().Last(r => r.gameObject.activeInHierarchy && r.Team != null);
        var team = row.Team;
        var teamName = team.Name;
        statistics.OnRowClickHandler(row);
        yield return Wait.Pause(0.2f);
        Same(1, statistics.GetComponentsInChildren<Button>().Count(b => b.name == Caption), "buttons after picking another team");
        ButtonIn<StatisticTeams>()!.onClick.Invoke();
        yield return Wait.Until(() => GamePages.Current == PageName && Title.Contains(teamName), $"the page for {teamName}", 5f);

        // From there to the next team in the ranking, and back.
        var place = DataTeams.GetERSPlace(team);
        var next = Page!.GetComponentsInChildren<Button>().First(b => b.name.StartsWith($"#{place - 1} "));
        var nextName = next.name[(next.name.IndexOf(' ') + 1)..];
        next.onClick.Invoke();
        yield return Wait.Until(() => Title.Contains(nextName), "the page of the team above", 5f);
        MainWindows._instance.GoBack();
        yield return Wait.Until(() => Title.Contains(teamName), "the first team after going back", 5f);

        Set(Mod, "RankingGraphOpen", true);
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        Check(ButtonIn<HomeWindow_rd2>() != null, "the Graph tab on Home has no button");

        Set(Mod, "ErsHistory", false);
        yield return Wait.Pause(0.1f);
        Check(ButtonIn<HomeWindow_rd2>() == null, "the button on Home stayed with the option off");
        foreach (var wait in TeamNavigationTests.OpenOrganization(team)) yield return wait;
        yield return Wait.Pause(0.5f);
        Check(ButtonIn<OrganizationWindow>() == null, "the button on the team's page stayed with the option off");
        GamePages.Open("statistic");
        yield return Wait.Until(() => Active<StatisticWindow>().Length > 0, "Statistics again", 15f);
        Active<StatisticWindow>()[0].ShowTeams();
        yield return Wait.Until(() => Active<StatisticTeams>().Any(s => s._selectedTeam != null), "the teams on Statistics", 15f);
        yield return Wait.Pause(0.5f);
        Check(ButtonIn<StatisticTeams>() == null, "the button on Statistics stayed with the option off");
        GamePages.Open("home");
    }

    /// <summary>Counts who played from the maps themselves, and compares that with what the library gives.</summary>
    private static IEnumerable<Wait> LineUps()
    {
        DataTournament found = null!;
        foreach (var wait in StatsTests.Played(t => found = t, toTheEnd: true)) yield return wait;
        string? team = null;
        foreach (var player in found.PlayersStats) if (player.Value?.Stats is { MapPlayed: >= 3 }) team ??= player.Value.TeamId;
        Check(!string.IsNullOrEmpty(team), "nobody in the tournament has a team");

        // The team can have finished another one in the same month.
        var today = new DateTime(GlobalValues.CurrentDate.Ticks);
        var (year, month) = (found.DateEnd.Year, found.DateEnd.Month);
        var last = Ratings.Tournaments(new(year, month, 1), today).Where(t => t.State == TournamentState.Finished && t.DateEnd.Year == year && t.DateEnd.Month == month && t.TeamsStats.ContainsKey(team!)).OrderBy(t => t.DateEnd.Ticks).Last();
        var maps = new Dictionary<string, int>();
        foreach (var id in last.MatchIdList)
        {
            if (MatchStorage.Get(id) is not { } match || match.Type == TypeMatch.QUALIFICATION || match.Team1Id != team && match.Team2Id != team) continue;
            foreach (var map in match.MapStats.Snapshot())
                foreach (var player in map._playerStats)
                    if (map.GetPlayerTeam(player.Key) == team) maps[player.Key] = maps.GetValueOrDefault(player.Key) + 1;
        }
        var most = string.Join(" ", maps.Values.OrderByDescending(m => m).Take(5));

        if (year == Seasons.ThisYear)
        {
            var now = Rankings.LineUps(DataTeams.Get(team!))[new(year, month, 1)];
            Same(most, string.Join(" ", now.Select(id => maps.GetValueOrDefault(id))), "maps of the players in the line-up");
        }

        // The same once the year has been packed away.
        var (archive, kept) = (new LineUpArchive(), new SeasonArchive.Year());
        archive.Add(last);
        archive.Pack(kept);
        var (when, players) = LineUpArchive.Unpack(year, kept, team!).Single();
        Same(new DateTime(year, month, 1), when, "the month of the line-up");
        Same(most, string.Join(" ", players.Select(id => maps.GetValueOrDefault(id))), "maps of the players in a line-up from a past year");
    }
}
