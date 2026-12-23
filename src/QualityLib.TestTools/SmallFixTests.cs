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
        Tests.BuiltIn("charts: a line from each team to its logo", Mod, Logos);
        Tests.BuiltIn("home: teams around you, with a line to each logo", Mod, TeamsAround, applies: StatsTests.HomeApplies);
        Tests.BuiltIn("home: one row for the wages of both teams", Mod, OneWagesRow, fresh: true, applies: StatsTests.HomeApplies);
        Tests.BuiltIn("honours: the best top 20 place first", Mod, BestPlaceFirst);
        Tests.BuiltIn("home: top players need 20 maps", Mod, TopPlayers, applies: StatsTests.HomeApplies);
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
            Check(middle.y - size.y / 2f >= -0.1f && middle.y + size.y / 2f <= graph.sizeDelta.y - below + 0.1f && middle.x + size.x / 2f <= graph.sizeDelta.x + 0.1f, $"logo {i + 1} is outside the graph");
            if (i > 0)
            {
                Check(start.y >= ends[i - 1] - 0.1f, $"logo {i + 1} belongs above the one before it");
                Check(middle.y - middles[i - 1] >= size.y, $"logo {i + 1} covers the one above it");
            }
            (ends[i], middles[i]) = (start.y, middle.y);
        }
        return (ends, middles);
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

    private static IEnumerable<Wait> TeamsAround()
    {
        const string title = "Your Ranking";
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        var graph = Parts(HomePanel(title), "Graph").SingleOrDefault();
        SkipIf(graph == null, "the club has no ranking history yet");
        Same(0, Parts(graph, "Lead").Length + Parts(graph, "Logo").Length, "thin lines and logos with the option off");

        Set(Mod, "RankingRivals", true);
        graph = Parts(HomePanel(title), "Graph").Single();
        SkipIf(Parts(graph, "Logo").Length == 0, "the club isn't in the ranking");
        CheckLogos(graph, 11);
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
            kept.Years = new() { [year] = new() { Players = { ["nobody"] = "" }, LineUps = new(), Fourths = new() } };

            foreach (var wait in PlayerCareerTests.OpenCareer(player, "Accolades")) yield return wait;
            var rows = PlayerCareerTests.Rows().Select(r => $"{r[^2]} {r[^1]}").ToArray();
            Same($"#1 in the world {year - 4}, #2 in the world {year - 1}, #2 in the world {year - 3}, #5 in the world {year}, #8 in the world {year - 2}", string.Join(", ", rows.Take(5)), "top 20 places on the player's page");
            Check(rows[5].EndsWith($" {year}") && rows[^1].EndsWith($" {year - 1}"), "the titles no longer have the newest first");

            Set(Mod, "HallOfFame", false);
            Set(Mod, "HallOfFame", true);
            foreach (var wait in HallOfFameTests.OpenHall()) yield return wait;
            var field = HallOfFameTests.Parts("Dropdown").Single().GetComponent<StyledDropdown>();
            if (field.value != 0) field.SelectOption(0);
            RectTransform? Card() => HallOfFameTests.Parts("Card").FirstOrDefault(c => HallOfFameTests.Texts(c).Any(t => t.StartsWith("#") && t.EndsWith($" {player.Nick}")));
            yield return Wait.Until(() => Card() != null, "the player's card in the hall of fame", 20f);
            var texts = HallOfFameTests.Texts(Card());
            Check(texts.Contains($"Top 20: #1 in {year - 4}, #2 in {year - 1}, #2 in {year - 3}, #5 in {year} and 1 more"), $"the card says {string.Join(" | ", texts)}");
        }
        finally
        {
            (stats._careerHonours, engine._topHistory, engine._frozenYear, engine._emailsSent) = before;
            (kept.First, kept.Years) = years;
            GamePages.Open("home");
        }
    }

    /// <summary>Two players get made-up numbers in a tournament that is being played: one with 20 maps, and a better one with 19.</summary>
    private static IEnumerable<Wait> TopPlayers()
    {
        const string title = "Top Players";
        for (var day = 0; day < 14 && Running() == null; day++)
        {
            Situation.Clear();
            foreach (var wait in QualityTests.AdvanceWithoutPause(skip: false)) yield return wait;
        }
        SkipIf(Running() == null, "no tournament was played within two weeks");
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

        static DateTime Today() => new(GlobalValues.CurrentDate.Ticks);
        // The numbers of a finished tournament are remembered, so those wouldn't change.
        static DataTournament? Running() => Ratings.Tournaments(new(Today().Year, 1, 1), Today()).FirstOrDefault(t => t.State == TournamentState.InProgress);
        static Dictionary<string, PlayerStats> Big() => Ratings.InTournaments(new(Today().Year, 1, 1), Today(), Seasons.IsBig);
        static int Maps(DataPlayer player) => Big().GetValueOrDefault(player.Id).Maps;
        static string[] Names() => Texts(HomePanel(title));

        void Fill(params (DataPlayer Player, int Maps, int KillsPerMap)[] all)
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
