using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>The page with how often each tactic wins rounds. The rounds are made up and counted by hand.</summary>
internal static class TacticResultTests
{
    private const string Mod = "eskimodev.quality", PageName = "eskimodev.quality.tactic-results";
    // The page remembers matches by their id, so the one the game plays has its own.
    internal const string Recent = "quality-test-tactics";
    private const string Old = "quality-test-tactics-old", Elsewhere = "quality-test-tactics-elsewhere", ByTheGame = "quality-test-tactics-game";

    internal static void Register()
    {
        Tests.BuiltIn("tactic results: rounds counted by hand", Mod, Counted);
        Tests.BuiltIn("tactic results: a match the game skipped is left out", Mod, Skipped);
        Tests.BuiltIn("tactic results: off", Mod, Off);
    }

    // The button on the left has the same name as the page.
    private static Transform? Page => Active<RectTransform>().FirstOrDefault(r => r.name == PageName && r.GetComponent<Button>() == null);
    private static Button? SideButton => Active<Button>().FirstOrDefault(b => b.name == PageName);
    private static RectTransform[] Parts(string name) =>
        Page?.GetComponentsInChildren<RectTransform>().Where(r => r.name == name).OrderByDescending(r => r.position.y).ToArray() ?? Array.Empty<RectTransform>();
    private static TMP_Text[] Texts(Component? of) => of == null ? Array.Empty<TMP_Text>() : of.GetComponentsInChildren<TMP_Text>().ToArray();
    internal static string Rows() => string.Join("\n", Parts("Row").Select(r => string.Join(" | ", Texts(r).Select(t => t.text))));
    private static bool Says(string start) => Texts(Page).Any(t => t.text.StartsWith(start));

    internal static IEnumerable<Wait> Open()
    {
        Set(Mod, "TacticResults", true);
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        (SideButton ?? throw new TestFailed("there is no button on the left")).onClick.Invoke();
        yield return Wait.Until(() => GamePages.Current == PageName && IsReady(), "the page", 20f);
        foreach (var wait in Pick(0, 1)) yield return wait; // It keeps the period from the last time.

        static bool IsReady() => Parts("Dropdown").Length > 0 && !Says("Still counting");
    }

    private static IEnumerable<Wait> Pick(int dropdown, int choice)
    {
        var field = Parts("Dropdown")[dropdown].GetComponent<StyledDropdown>();
        if (field.value != choice) field.SelectOption(choice);
        yield return Wait.Pause(0.2f);
        yield return Wait.Until(() => Parts("Dropdown").Length > 0 && !Says("Still counting"), "the rounds to be counted", 20f);
    }

    internal static IEnumerable<Wait> Press(string button)
    {
        Click(button);
        yield return Wait.Pause(0.2f);
    }

    private static void Same(string what, params string[] rows) => Tests.Same(string.Join("\n", rows), Rows(), what);

    private static string Share(double share, int rounds = 0) => $"{share:P0}{(rounds > 0 ? $" of {rounds}" : "")}";

    /// <summary>Gives the game an empty list of rounds, and puts the real one back afterwards.</summary>
    internal static IEnumerable<Wait> WithRounds(Func<TacticsUsageStats, IEnumerable<Wait>> run)
    {
        var manager = StrategyPersistance.GetStrategyManager();
        var (before, stats) = (manager.usageStats, new TacticsUsageStats());
        try
        {
            manager.usageStats = stats;
            foreach (var wait in run(stats)) yield return wait;
        }
        finally
        {
            manager.usageStats = before;
            StrategyPersistance.Instance.SaveUsageStats(); // The game saves the list after each match it plays by itself.
            foreach (var id in new[] { Recent, Old, ByTheGame })
            {
                if (!MatchStorage.IsIndexed(id)) continue;
                foreach (var map in MatchStorage.Get(id).MapStatsIds.Snapshot()) MapStatsStorage.Remove(map);
                MatchStorage.Remove(id);
            }
            GamePages.Open("home");
        }
    }

    private static DataTeam Rival() => DataTeams.ERSTable().Snapshot().First(t => !DataTeam.IsOwnedByUser(t) && t.GetMainSquadPlayers().Count >= 5);

    // It has to be a real one: Home looks up the tournament of every recent match, and stops halfway if there is none.
    private static string Tournament => Invitations.Scheduled.First().Id;

    internal static void AddMatch(string id, DateTime date, params (MapType Map, bool Watched)[] maps)
    {
        var match = new DataMatch
        {
            Id = id, TournamentId = Tournament,Date = new(date.Ticks), Team1Id = GlobalValues.TeamId, Team2Id = Rival().Id, SeriesType = SeriesType.Bo3, Type = TypeMatch.GROUP, IsMatchOver = true,
        };
        foreach (var (type, watched) in maps)
        {
            var map = new MapOverallRecord(type, new(date.Ticks)) { Id = $"{id}-{type}" };
            map._playerStats[BuiltInCommands.Player().Id] = new MapRecord(type, map.Id, watched);
            MapStatsStorage.Add(map);
            match.AddMapStats(map);
        }
        MatchStorage.Add(match);
    }

    private static IEnumerable<Wait> Counted() => WithRounds(CountedIn);

    private static IEnumerable<Wait> CountedIn(TacticsUsageStats stats)
    {
        var all = StrategyPersistance.GetStrategyManager().GetAllTactics().Snapshot().Where(t => !string.IsNullOrEmpty(t.name)).ToList();
        var (often, rarely) = (all[0], all.First(t => t.name != all[0].name));
        var (today, opponent) = (new DateTime(GlobalValues.CurrentDate.Ticks).Date, Rival().Id);
        AddMatch(Old, today.AddMonths(-5), (MapType.Inferno, true));
        AddMatch(Recent, today.AddDays(-1), (MapType.Inferno, true), (MapType.Mirage, false));

        // Oldest first, as the game keeps them.
        Add(Old, often, "inferno", TeamSide.Attack, BuyType.FullBuy, 10, 0);
        Add(Elsewhere, often, "inferno", TeamSide.Attack, BuyType.FullBuy, 30, 30); // Of a match this career doesn't have.
        Add(Recent, often, "inferno", TeamSide.Attack, BuyType.FullBuy, 20, 11);
        Add(Recent, often, "inferno", TeamSide.Attack, BuyType.Eco, 4, 3);
        Add(Recent, often, "inferno", TeamSide.Attack, BuyType.FullBuy, 3, 3, rival: "somebody else");
        Add(Recent, rarely, "inferno", TeamSide.Attack, BuyType.Pistol, 5, 5);
        Add(Recent, often, "inferno", TeamSide.Defend, BuyType.Force, 20, 5);
        Add(Recent, often, "mirage", TeamSide.Attack, BuyType.SemiBuy, 7, 7); // Skipped.
        Add(Recent, rarely, "mirage", TeamSide.Attack, BuyType.SemiBuy, 2, 1, theirs: "their tactic"); // Watched before the map was left.
        var before = Written();

        foreach (var wait in Open()) yield return wait;
        foreach (var wait in Press("Tab Attack")) yield return wait;
        var few = $"{rarely.name} | Inferno | 5 | {Share(1)} | {Share(1, 5)} | - | - | - | -";
        var left = $"{rarely.name} | Mirage | 2 | {Share(0.5)} | - | - | - | {Share(0.5, 2)} | -";
        // 14 of 24 rounds.
        var most = $"{often.name} | Inferno | 24 | {Share(0.58)} | - | {Share(0.75, 4)} | - | - | {Share(0.55, 20)}";
        Same("the attack on all maps", most, few, left);
        Check(Says("7 rounds from skipped matches are left out"), "the page doesn't say that 7 rounds were left out");

        var (first, second) = (Texts(Parts("Row")[0]), Texts(Parts("Row")[1]));
        Check(first[0].color == Look.Text && first[3].color == Look.Text && first[8].color == Look.Text, "a tactic with 24 rounds is grey");
        Check(first[5].color == Look.Soft, "the share of 4 rounds against an eco isn't grey");
        Check(second.All(t => t.color == Look.Soft), "a tactic with 5 rounds isn't grey");
        foreach (var turn in new[] { "highest", "lowest" })
        {
            foreach (var wait in Press("Sort Won")) yield return wait;
            Check(Rows().StartsWith(most), $"with the {turn} share first, a tactic with a few rounds is at the top");
        }
        foreach (var wait in Press("Sort Rounds")) yield return wait;

        foreach (var wait in Press("Tab Defence")) yield return wait;
        Same("the defence", $"{often.name} | Inferno | 20 | {Share(0.25)} | - | - | {Share(0.25, 20)} | - | -");
        foreach (var wait in Press("Tab Attack")) yield return wait;

        Tests.Same("All maps, Inferno, Mirage", string.Join(", ", Parts("Dropdown")[1].GetComponent<StyledDropdown>().options.Snapshot().Select(o => o.text)), "the maps to pick from");
        foreach (var wait in Pick(1, 2)) yield return wait;
        Same("the attack on Mirage", left);
        foreach (var wait in Pick(1, 0)) yield return wait;

        // The last 6 months have the old match too: 14 of 34 rounds, and 11 of 30 against a full buy.
        foreach (var wait in Pick(0, 2)) yield return wait;
        Same("the attack over 6 months", $"{often.name} | Inferno | 34 | {Share(0.41)} | - | {Share(0.75, 4)} | - | - | {Share(0.37, 30)}", few, left);
        foreach (var wait in Pick(0, 1)) yield return wait;
        Same("the attack over 3 months again", most, few, left);
        Tests.Same(before, Written(), "the game's own list of rounds");

        void Add(string match, TacticsData tactic, string map, TeamSide side, BuyType buy, int played, int won, string? rival = null, string theirs = "")
        {
            for (var i = 0; i < played; i++)
                stats.records.Add(new TacticUsageRecord
                {
                    tacticId = tactic.id, matchId = match, map = map, side = side, opponentBuyType = buy, won = i < won, opponentTeamId = rival ?? opponent, opponentTacticId = theirs,
                });
        }

        string Written() => string.Join("\n", stats.records.Snapshot().Select(r => $"{r.matchId} {r.tacticId} {r.map} {r.side} {r.opponentBuyType} {r.won}"));
    }

    /// <summary>The game plays a match by itself and notes down tactics for it.</summary>
    private static IEnumerable<Wait> Skipped() => WithRounds(SkippedIn);

    private static IEnumerable<Wait> SkippedIn(TacticsUsageStats stats)
    {
        var match = new DataMatch { Id = ByTheGame, TournamentId = Tournament, Date = GlobalValues.CurrentDate, Team1Id = GlobalValues.TeamId, Team2Id = Rival().Id, SeriesType = SeriesType.Bo3, Type = TypeMatch.GROUP, IsMatchOver = true };
        MatchStorage.Add(match);
        MatchesEngine.Instance.GenerateSeriesMaps(match, MatchesEngine.ResolveSeries(match), 0); // Stores the maps too.
        var records = stats.records.Snapshot();
        SkipIf(records.Count == 0, "the game noted no tactics, so the test career has no strategy filled in");
        Check(records.All(r => r.matchId == ByTheGame), "the rounds don't have the id of their match");
        Check(records.All(r => string.IsNullOrEmpty(r.opponentTacticId)), "a skipped round names the opponent's tactic, so the page would take it for a watched one");

        foreach (var wait in Open()) yield return wait;
        Tests.Same("", Rows(), "tactics on the page");
        Check(Says("No rounds from watched matches"), "the page doesn't say that there is nothing to show");
        Check(Says($"{records.Count(r => !string.IsNullOrEmpty(r.tacticId))} rounds from skipped matches are left out"), "the page has another number of skipped rounds");
    }

    private static IEnumerable<Wait> Off()
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        Check(SideButton == null, "the button is there before the option is turned on");
        Set(Mod, "TacticResults", true);
        yield return Wait.Pause(0f);
        var button = SideButton ?? throw new TestFailed("the button didn't appear");
        Tests.Same(Active<Button>().First(b => b.name == "tactic").transform.GetSiblingIndex() + 1, button.transform.GetSiblingIndex(), "the button's place below Strategies");
        Set(Mod, "TacticResults", false);
        yield return Wait.Pause(0f);
        Check(SideButton == null, "the button stayed with the option off");
        Check(Active<Button>().Any(b => b.name == "tactic"), "the game's own Strategies button is gone");
    }
}
