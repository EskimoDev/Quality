using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Small things found while playing: logos beside a graph, one row of wages, the order of top 20 places, maps for Top players, and no CEO in Contracts.</summary>
internal static class SmallFixTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Tests.BuiltIn("charts: round numbers on the scale of a graph", Mod, Scale);
        Tests.BuiltIn("home: the ranking and its graph share a place", Mod, RankingTabs);
        Tests.BuiltIn("charts: a line from each team to its logo", Mod, Logos);
        Tests.BuiltIn("home: teams around you, with a line to each logo", Mod, TeamsAround);
        Tests.BuiltIn("home: one row for the wages of both teams", Mod, OneWagesRow, fresh: true);
        Tests.BuiltIn("honours: the best top 20 place first", Mod, BestPlaceFirst);
        Tests.BuiltIn("home: top players need 20 maps", Mod, TopPlayers);
        Tests.BuiltIn("contracts: without the CEO", Mod, NoCeo, fresh: true);
    }

    private static RectTransform? HomePanel(string title) =>
        Active<RectTransform>().FirstOrDefault(r => r.name == "QualityPanel" && r.GetChild(1).GetComponent<TMP_Text>().text == title);

    private static RectTransform[] Parts(Component? of, string name) =>
        of == null ? Array.Empty<RectTransform>() : of.GetComponentsInChildren<RectTransform>().Where(r => r.name == name).ToArray();

    private static string[] Texts(Component? of) => of == null ? Array.Empty<string>() : of.GetComponentsInChildren<TMP_Text>().Select(t => t.text).ToArray();

    // Both are measured from the top left of the graph, with y going down.
    private static Vector2 Start(RectTransform line) => new(line.anchoredPosition.x, -line.anchoredPosition.y);
    private static Vector2 End(RectTransform line)
    {
        var (length, angle) = (line.sizeDelta.x - 1f, line.localEulerAngles.z * Mathf.Deg2Rad);
        return Start(line) + new Vector2(length * Mathf.Cos(angle), -length * Mathf.Sin(angle));
    }

    /// <summary>Checks that every logo has a line from the end of a graph line, and gives where the ends and the logos are, from top to bottom.</summary>
    private static (float[] Ends, float[] Logos) CheckLogos(RectTransform graph, int teams)
    {
        var (leads, logos) = (Parts(graph, "Lead"), Parts(graph, "Logo"));
        Same((teams, teams), (leads.Length, logos.Length), "thin lines and logos");
        var last = Parts(graph, "Line").Select(l => (At: End(l), l.GetComponent<Image>().color)).ToList();
        var (ends, middles) = (new float[teams], new float[teams]);
        for (var i = 0; i < teams; i++)
        {
            var (start, end) = (Start(leads[i]), End(leads[i]));
            var color = leads[i].GetComponent<Image>().color;
            Check(last.Any(l => Vector2.Distance(l.At, start) < 0.5f && l.color with { a = color.a } == color), $"thin line {i + 1} doesn't start at the end of a line in its colour");
            Check(color.a < 0.7f, $"thin line {i + 1} is as strong as the graph, so it looks like a part of it");
            var size = logos[i].sizeDelta;
            var middle = Start(logos[i]) + size / 2f;
            Check(Vector2.Distance(end, middle) < 0.5f, $"thin line {i + 1} ends at {end}, but the middle of its logo is at {middle}");
            const float below = 30f; // The labels and the space under them.
            // The last logo can hang half below the graph, beside the labels.
            Check(middle.y - size.y / 2f >= -0.1f && middle.y <= graph.sizeDelta.y - below + 0.6f && middle.x + size.x / 2f <= graph.sizeDelta.x + 0.1f, $"logo {i + 1} is outside the graph");
            if (i > 0)
            {
                Check(start.y >= ends[i - 1] - 0.1f, $"logo {i + 1} belongs above the one before it");
                Check(middle.y - middles[i - 1] >= size.y, $"logo {i + 1} covers the one above it");
            }
            (ends[i], middles[i]) = (start.y, middle.y);
        }
        return (ends, middles);
    }

    private static IEnumerable<Wait> Scale()
    {
        foreach (var (values, format, lowIsBest, height, expected) in new (double[], string, bool, float, string)[]
        {
            (new double[] { 1, 33, 12 }, "#0", true, 230f, "#1 #10 #20 #30 #33"),
            (new double[] { 1, 33, 12 }, "#0", true, 90f, "#1 #20 #33"),
            (new double[] { 1, 33, 12 }, "#0", true, 40f, "#1 #33"),
            (new double[] { 1, 3, 2 }, "#0", true, 230f, "#1 #2 #3"), // Nobody is on place 1.5.
            (new double[] { 1200, 2000, 1500 }, "0", false, 230f, "2000 1800 1600 1400 1200"),
            (new double[] { 0.92, 1.18, 1.0 }, "0.00", false, 230f, "1.18 1.15 1.10 1.05 1.00 0.95 0.92"),
            (new double[] { 5, 5, 5 }, "0", false, 230f, "6 5 4"),
        })
        {
            ModMenu.Close();
            yield return Wait.Pause(0f);
            string Write(double v) => format == "#0" ? $"#{v:0}" : v.ToString(format, System.Globalization.CultureInfo.InvariantCulture);
            ModMenu.Open(ModMenu.Window("test", "Scale").Panel(panel => panel.Graph(values.Select(v => ("", v)).ToArray(), Write, lowIsBest, height)));
            yield return Ready(() => Parts(Overlay.Root, "Graph").Length == 1, 0.1f);
            var graph = Parts(Overlay.Root, "Graph").Single();
            // Only the numbers on the left, not the ones shown under the mouse.
            var scale = Enumerable.Range(0, graph.childCount).Select(i => graph.GetChild(i).GetComponent<TMP_Text>()).Where(t => t != null)
                .Select(t => t.rectTransform).Where(t => t.anchoredPosition.x < 1f).OrderByDescending(t => t.anchoredPosition.y).ToList();
            Same(expected, string.Join(" ", scale.Select(t => t.GetComponent<TMP_Text>().text)), $"the scale of {string.Join(", ", values)} at a height of {height}");
            for (var i = 1; i < scale.Count; i++) Check(scale[i - 1].anchoredPosition.y - scale[i].anchoredPosition.y >= 17f, $"{scale[i].GetComponent<TMP_Text>().text} is too close to the number above it");
        }
        ModMenu.Close();
    }

    private static IEnumerable<Wait> Logos()
    {
        var teams = DataTeams.ERSTable().Snapshot().Take(9).Select(t => t.Id).ToArray();
        // Level at one edge, four close together of which two are level, one by itself, and level at the other edge.
        var values = new[] { 100d, 100d, 60d, 59d, 58d, 30d, 0d, 0d };
        const double own = 59d;
        try
        {
            foreach (var (lowIsBest, height) in new[] { (false, 230f), (true, 230f), (false, 60f) })
            {
                foreach (var wait in Show(lowIsBest, height, others: true)) yield return wait;
                var (ends, logos) = CheckLogos(Graph(), values.Length + 1);
                if (height < 100f) continue; // Too low for all of them at their full size.

                var (alone, group) = lowIsBest ? (2, 3) : (6, 2);
                Check(Mathf.Abs(ends[alone] - logos[alone]) < 0.5f, $"the logo of a team by itself is {logos[alone] - ends[alone]} away from its line");
                var edge = Math.Abs(ends[^1] - logos[^1]);
                Check(lowIsBest || edge < 0.6f, $"the logo of the last team is {edge} away from its line at the bottom");
                var away = logos.Skip(group).Take(4).Average() - ends.Skip(group).Take(4).Average();
                Check(Math.Abs(away) < 0.5f, $"four logos close together are {away} away from the middle of their lines");
                Check(logos[group] < ends[group] && logos[group + 3] > ends[group + 3], "the logos of a group only move one way");
            }

            foreach (var wait in Show(false, 230f, others: false)) yield return wait;
            Same(0, Parts(Graph(), "Lead").Length + Parts(Graph(), "Logo").Length, "thin lines and logos in a graph of one team");
        }
        finally { ModMenu.Close(); }

        IEnumerable<Wait> Show(bool lowIsBest, float height, bool others)
        {
            ModMenu.Close();
            yield return Wait.Pause(0f);
            var lines = values.Select((v, i) => (teams[i], (IReadOnlyList<double>)new[] { 50d, 50d, v }));
            ModMenu.Open(ModMenu.Window("test", "Logos").Panel(panel => panel.Graph(new[] { ("a", 50d), ("b", 50d), ("c", own) }, lowIsBest: lowIsBest, height: height,
                others: others ? lines : null, team: teams[^1])));
            yield return Ready(() => Parts(Overlay.Root, "Graph").Length == 1, 0.1f);
        }

        static RectTransform Graph() => Parts(Overlay.Root, "Graph").Single();
    }

    /// <summary>The line with the tabs, and the panel if one of them is open.</summary>
    private static RectTransform[] RankingParts() => Active<HomeWindow_rd2>().SelectMany(home => home.GetComponentsInChildren<RectTransform>())
        .Where(r => r.name == "QualityRankingTab").OrderBy(r => r.GetSiblingIndex()).ToArray();

    private static IEnumerable<Wait> RankingTabs()
    {
        // So the game's own list has to be there. Only a click on a tab draws an open Home again.
        Set(Mod, "RankingGraphOpen", false);
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        yield return Wait.Until(() => RankingParts().Length > 0, "the tabs on Home", 3f);
        var home = Active<HomeWindow_rd2>()[0];
        var list = home.ranksScrollRect.GetComponent<RectTransform>();
        Check(list.gameObject.activeInHierarchy && RankingParts().Length == 1, "the game's ranking isn't what shows first");
        var place = Corners(list);
        Check(Corners(RankingParts()[0]).Min.y >= place.Max.y - 1f, "the tabs cover the ranking");

        Click("Tab Graph");
        yield return Wait.Until(() => RankingParts().Length == 2, "the graph", 3f);
        Check(!list.gameObject.activeInHierarchy, "the game's ranking is still there, under the graph");
        var panel = RankingParts()[1];
        Check(Vector2.Distance(Corners(panel).Min, place.Min) < 1f && Vector2.Distance(Corners(panel).Max, place.Max) < 1f, "the graph doesn't take the place of the ranking");
        var graph = Parts(panel, "Graph").SingleOrDefault();
        SkipIf(graph == null, "the club has no ranking history yet");
        Check(graph!.rect.height > 180f, $"the graph is only {graph.rect.height} high");
        foreach (var part in panel.GetComponentsInChildren<TMP_Text>())
            Check(Corners(part.rectTransform).Min.y >= place.Min.y - 1f, $"\"{part.text}\" is below the panel");

        // It is still open after another page, and after the game has filled Home again.
        GamePages.Open("squad");
        yield return PageReady("squad", 0.3f);
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        Check(RankingParts().Length == 2 && !list.gameObject.activeInHierarchy, "the graph didn't stay open");

        Click("Tab Ranking");
        yield return Wait.Until(() => RankingParts().Length == 1, "the ranking to come back", 3f);
        Check(list.gameObject.activeInHierarchy && Vector2.Distance(Corners(list).Min, place.Min) < 1f && Vector2.Distance(Corners(list).Max, place.Max) < 1f, "the game's ranking didn't get its place back");

        Set(Mod, "RankingGraphOpen", true);
        Set(Mod, "Home:Ranking", false);
        Check(RankingParts().Length == 0 && list.gameObject.activeInHierarchy, "the option is off, but the game's ranking isn't as it was");

        static (Vector2 Min, Vector2 Max) Corners(RectTransform rect) => (rect.TransformPoint(rect.rect.min), rect.TransformPoint(rect.rect.max));
    }

    private static IEnumerable<Wait> TeamsAround()
    {
        Set(Mod, "RankingGraphOpen", true);
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        yield return Wait.Until(() => RankingParts().Length == 2, "the Graph tab on Home", 3f);
        var graph = Parts(RankingParts()[1], "Graph").SingleOrDefault();
        SkipIf(graph == null, "the club has no ranking history yet");
        SkipIf(DataTeams.ERSTable().Snapshot().All(t => t.Id != GlobalValues.TeamId), "the club isn't in the ranking");
        CheckLogos(graph!, 11); // On from the start.

        Set(Mod, "RankingRivals", false);
        graph = Parts(RankingParts()[1], "Graph").Single();
        Same(0, Parts(graph, "Lead").Length + Parts(graph, "Logo").Length, "thin lines and logos with the option off");
    }

    /// <summary>The academy's own money lasts for one and a half paydays. The game pays the wages, and the row must then be one month shorter.</summary>
    private static IEnumerable<Wait> OneWagesRow()
    {
        const string title = "How Long the Money Lasts";
        var academy = Experiments.Academy();
        foreach (var player in academy.GetAllPlayers().Snapshot()) ComingUpTests.Hire(player);
        while (GlobalValues.CurrentDate.AddDays(1).Day != 1)
        {
            Situation.Clear();
            foreach (var wait in QualityTests.AdvanceWithoutPause(skip: false)) yield return wait;
        }
        var main = UserEventEngine.GetFirstTeamPayroll(GlobalValues.DataTeam).Snapshot().Sum(p => (long)(p.Contract?.Salary ?? 0));
        var reserves = academy.GetAllMembers().Snapshot().Sum(p => (long)(p.Contract?.Salary ?? 0));
        Check(main > 0 && reserves > 0, "both teams need wages for this");
        var purse = DataFinances.LedgerOfUserSquad(academy);
        (DataFinances.WageBudget, purse.WageBudget) = ((int)(main * 4 + reserves * 3), (int)(reserves * 3 / 2));
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        Check(HomePanel(title) == null, "the panel is there with the option off");

        Set(Mod, "Runway", true);
        // Four paydays cost four times both, of which the academy's own money pays one and a half times its wages.
        Same("Wages: 4 months at today's wages, Transfers: no fixed costs, Operating: no fixed costs, Marketing: no fixed costs", Shown(), "the rows before payday");

        foreach (var wait in ComingUpTests.NextDay()) yield return wait;
        Same(1, GlobalValues.CurrentDate.Day, "the day of the month");
        Check(purse.WageBudget < reserves, "the game didn't pay the academy from its own money first");
        Check(Shown().StartsWith("Wages: 3 months at today's wages, Transfers"), $"after payday the panel says {Shown()}");

        static string Shown() => string.Join(", ", Parts(HomePanel(title), "Row").OrderByDescending(r => r.position.y).Select(r => string.Join(": ", Texts(r))));
    }

    /// <summary>A player gets five made-up places in past years. The oldest is the best, and two are the same.</summary>
    private static IEnumerable<Wait> BestPlaceFirst()
    {
        var player = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().First();
        var (engine, kept, year) = (PlayerOfYearEngine.Instance, SeasonArchive.Now, Seasons.ThisYear - 1);
        var stats = PlayerStatsDatabase.Get(player.Id) ?? throw new TestFailed("the player has no statistics");
        var before = (stats._careerHonours, engine._topHistory, engine._frozenYear, engine._emailsSent);
        var years = (kept.First, kept.Years);
        try
        {
            var history = new Il2CppSystem.Collections.Generic.Dictionary<int, Il2CppSystem.Collections.Generic.List<string>>();
            var better = Experiments.Players().Take(7).Select(p => p.Id).ToArray();
            foreach (var (ago, place) in new[] { (0, 5), (1, 2), (2, 8), (3, 2), (4, 1) })
            {
                var top = new Il2CppSystem.Collections.Generic.List<string>();
                for (var i = 1; i < place; i++) top.Add(better[i - 1]);
                top.Add(player.Id);
                history[year - ago] = top;
            }
            // Enough titles to be among the best three in a developed test career too.
            var honours = new Il2CppSystem.Collections.Generic.List<CareerHonour>();
            foreach (var ago in new[] { 1, 0 })
                for (var i = 0; i < 20; i++)
                    honours.Add(new CareerHonour { TournamentId = $"test-major-{ago}-{i}", TournamentName = $"Major {ago}-{i}", LogoKey = "", Year = year - ago, Tier = TournamentType.Major, Place = 1 });
            (stats._careerHonours, engine._topHistory, engine._frozenYear, engine._emailsSent) = (honours, history, year, 20);
            kept.First = year;
            kept.Years = new() { [year] = new() { Players = { ["nobody"] = "||" }, LineUps = new(), Fourths = new() } };

            foreach (var wait in PlayerCareerTests.OpenCareer(player, "Accolades")) yield return wait;
            var rows = PlayerCareerTests.Rows().Select(r => $"{r[^2]} {r[^1]}").ToArray();
            Same($"#1 in the world {year - 4}, #2 in the world {year - 1}, #2 in the world {year - 3}, #5 in the world {year}, #8 in the world {year - 2}", string.Join(", ", rows.Take(5)), "top 20 places on the player's page");
            Check(rows[5].EndsWith($" {year}") && rows[^1].EndsWith($" {year - 1}"), "the titles no longer have the newest first");

            HallOfFameTests.CountAgain();
            foreach (var wait in HallOfFameTests.OpenHall()) yield return wait;
            foreach (var wait in HallOfFameTests.OpenTab("Best players")) yield return wait;
            var card = HallOfFameTests.Parts("HallCard").FirstOrDefault(c => HallOfFameTests.Texts(c).Contains(player.Nick)) ?? throw new TestFailed("the player has no card in the hall of fame");
            card.GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            // There the places go by year, the newest four from left to right.
            var texts = HallOfFameTests.Texts(HallOfFameTests.Right).Select(t => System.Text.RegularExpressions.Regex.Replace(t, "<[^>]+>", "")).ToArray();
            Check(texts.Contains($"#2 {year - 3}   #8 {year - 2}   #2 {year - 1}   #5 {year}   and 1 more"), $"the right part says {string.Join(" | ", texts)}");
        }
        finally
        {
            (stats._careerHonours, engine._topHistory, engine._frozenYear, engine._emailsSent) = before;
            (kept.First, kept.Years) = years;
            // The hall of fame has counted the made-up honours. Turning it off and on makes it count again.
            HallOfFameTests.CountAgain();
            GamePages.Open("home");
        }
    }

    /// <summary>Two players get made-up numbers in a tournament that is being played: one with 20 maps, and a better one with 19.</summary>
    private static IEnumerable<Wait> TopPlayers()
    {
        const string title = "Top Players";
        foreach (var wait in UntilOneRuns()) yield return wait;
        var tournament = Running()!;
        var squad = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot();
        var (enough, almost) = (squad[0], squad[1]);
        var before = (tournament.Tier, tournament.PlayersStats);
        try
        {
            tournament.Tier = TournamentType.T1;
            Fill((enough, 0, 1), (almost, 0, 1));
            var (played, close) = (Maps(enough), Maps(almost));
            SkipIf(played > 18 || close > 18, "the players have too many maps in big tournaments already");

            Fill((enough, 20 - played, 80), (almost, 19 - close, 100));
            Same((20, 19), (Maps(enough), Maps(almost)), "maps in big tournaments");
            GamePages.Open("home");
            yield return PageReady("home", 0.5f);
            HomePanels.Refresh();
            Check(Names().Contains(enough.Nick), $"a player with 20 maps isn't on the panel: {string.Join(" | ", Names())}");
            Check(!Names().Contains(almost.Nick), "a player with 19 maps is on the panel");

            Fill((enough, 20 - played, 80), (almost, 20 - close, 100));
            HomePanels.Refresh();
            Check(Names().Contains(almost.Nick), "the other player isn't on the panel after the 20th map");

            Fill((enough, 19 - played, 80), (almost, 19 - close, 100));
            HomePanels.Refresh();
            if (Big().Values.All(p => p.Maps < 20))
                Check(Names().Contains("Nobody has played 20 maps in tier 1 tournaments and Majors this year yet."), $"with nobody at 20 maps the panel says {string.Join(" | ", Names())}");
            else Check(!Names().Contains(enough.Nick) && !Names().Contains(almost.Nick), "players with 19 maps are on the panel");

            Set(Mod, "TopPlayers", false);
            Check(HomePanel(title) == null, "the panel stayed with the option off");
        }
        finally
        {
            (tournament.Tier, tournament.PlayersStats) = before;
            HomePanels.Refresh();
        }

        static int Maps(DataPlayer player) => Big().GetValueOrDefault(player.Id).Maps;
        static string[] Names() => Texts(HomePanel(title));

        void Fill(params (DataPlayer Player, int Maps, int KillsPerMap)[] all) => GiveMaps(tournament, all);
    }

    private static DateTime Today() => new(GlobalValues.CurrentDate.Ticks);

    /// <summary>A tournament that is being played. The numbers of a finished one are remembered, so those wouldn't change.</summary>
    internal static DataTournament? Running() => Ratings.Tournaments(new(Today().Year, 1, 1), Today()).FirstOrDefault(t => t.State == TournamentState.InProgress);

    /// <summary>What everyone did this year in the tournaments that count for Top players.</summary>
    internal static Dictionary<string, PlayerStats> Big() => Ratings.InTournaments(new(Today().Year, 1, 1), Today(), Seasons.IsBig);

    internal static IEnumerable<Wait> UntilOneRuns()
    {
        for (var day = 0; day < 14 && Running() == null; day++)
        {
            Situation.Clear();
            foreach (var wait in QualityTests.AdvanceWithoutPause(skip: false)) yield return wait;
        }
        SkipIf(Running() == null, "no tournament was played within two weeks");
    }

    /// <summary>Makes these the only players of a tournament, each with this many maps and kills.</summary>
    internal static void GiveMaps(DataTournament tournament, params (DataPlayer Player, int Maps, int KillsPerMap)[] all)
    {
        const int rounds = 20;
        var made = new Il2CppSystem.Collections.Generic.Dictionary<string, TournamentStats>();
        foreach (var (player, maps, kills) in all)
        {
            if (maps == 0) continue;
            var map = new MapOverviewStats(MapType.Dust);
            map.OverallStats.IncrementStat(ResultType.Win, maps);
            map._statsBySide[Side.CT].IncrementStat(ResultType.Win, maps * rounds);
            var total = new GameStats { Kills = maps * kills };
            total._mapStatistics[MapType.Dust] = map;
            made[player.Id] = new TournamentStats { Stats = total, TeamId = player.TeamId };
        }
        tournament.PlayersStats = made;
    }

    private static IEnumerable<Wait> NoCeo()
    {
        var club = GlobalValues.DataTeam;
        var payroll = UserEventEngine.GetFirstTeamPayroll(club).Snapshot().Concat(club.GetAcademyTeam()?.GetAllMembers().Snapshot() ?? new()).ToList();
        var staff = club.GetAllStaffs().Snapshot();
        var ceo = staff.FirstOrDefault(s => s.Role == StaffRole.CEO);
        var other = staff.FirstOrDefault(s => s.Role != StaffRole.CEO);
        SkipIf(ceo == null || other == null, "the club needs a CEO and someone else on the staff");
        var name = LinkFormatter.DisplayName(ceo);
        DataFinances.WageBudget = 100_000_000; // Nobody is left out because of the wage.

        Check(GamePages.Open("staffsquad"), "could not open Staff");
        yield return PageReady("staffsquad", 0.5f);
        Check(!Menu(ceo!).Contains("Contracts"), "the menu on the CEO has Contracts");
        Check(Menu(other!).Contains("Contracts"), "the menu on someone else on the staff has no Contracts");
        UserContextMenu.Hide();

        try
        {
            ScreenButtons.Refresh();
            Press("Contracts");
            yield return Ready(() => ModMenu.IsOpen, 0.1f);
            Same(payroll.Count - 1, Parts(Overlay.Root, "Check").Count(c => c.parent.name == "Row"), "people in the window");
            Check(!Texts(Overlay.Root).Contains(name), "the CEO is in the window");
            var wages = payroll.Sum(p => (long)(p.Contract?.Salary ?? 0));
            Check(Texts(Overlay.Root).Any(t => t.StartsWith($"Monthly wages  ${wages:N0} now")), "the total isn't what the game takes on payday");

            Click("Everyone");
            var offers = DataOffers.ContractOffers.Count;
            Press("Send offers");
            var sent = DataOffers.ContractOffers.Snapshot().Skip(offers).ToList();
            Check(sent.Count > 0, "nobody got an offer");
            Check(sent.All(o => o.UserId != ceo!.Id), "the CEO got an offer");
            yield return Wait.Pause(0.1f);
            Check(!Texts(Overlay.Root).Contains(name), "the CEO is among the people left out");
        }
        finally
        {
            UserContextMenu.Hide();
            ModMenu.Close();
        }

        static List<string> Menu(DataUser person)
        {
            UserContextMenu.Hide();
            Check(Overlay.HasFont(), "the game's font isn't there yet");
            UserContextMenuBuilder.ShowFor(person, new Vector2(Screen.width / 2f, Screen.height / 2f), Ui.Font, null);
            return UserContextMenu.IsOpen ? UserContextMenu._rows.Snapshot().Where(r => r.Go.activeSelf).Select(r => r.Label.text).ToList() : new();
        }
    }
}
