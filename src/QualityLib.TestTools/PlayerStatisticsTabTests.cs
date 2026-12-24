using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Quality's own Statistic tab on a player's page, compared with numbers counted from the game's tournaments and matches.</summary>
internal static class PlayerStatisticsTabTests
{
    private const string Mod = "eskimodev.quality";
    private const int AllEvents = 1; // In the second dropdown.

    // The other choices there, in the same order.
    private static readonly (int Choice, TournamentType[] Tiers)[] Kinds =
    {
        (0, new[] { TournamentType.Major, TournamentType.T1 }), (2, new[] { TournamentType.Major }), (3, new[] { TournamentType.T1 }), (4, new[] { TournamentType.T2 }),
    };

    internal static void Register()
    {
        // The tab keeps its choices while a career is open, and these are about how it starts.
        Tests.BuiltIn("player statistics: dial and tournaments", Mod, Numbers, fresh: true);
        Tests.BuiltIn("player statistics: matches and rating", Mod, MatchesAndRating, fresh: true);
        Tests.BuiltIn("player statistics: comes and goes", Mod, ComesAndGoes, fresh: true);
    }

    private sealed record Part(DataTournament Tournament, GameStats Total);

    internal static Player Window => MainWindows._instance._player.Cast<Player>();
    internal static PlayerStatsView GameTab => Window._statistic.GetComponent<PlayerStatsView>();
    internal static OverallStatsView Dial => GameTab._overallStatsView;
    internal static Transform? Tab => GameTab.transform.Find("QualityPart");

    // In the order they were drawn.
    private static RectTransform[] Parts(string name) => Tab is { } tab && tab != null ? tab.GetComponentsInChildren<RectTransform>().Where(r => r.name == name).ToArray() : Array.Empty<RectTransform>();
    private static StyledDropdown[] Lists() => Parts("Dropdown").Select(r => r.GetComponent<StyledDropdown>()).Where(d => d != null).ToArray();
    // Without a logo, its place in a row is an empty text.
    private static string[] Texts(Component of) => of.GetComponentsInChildren<TMP_Text>().Select(t => t.text).Where(t => t != "").ToArray();
    private static string Two(double value) => value.ToString("0.00", Translations.Culture);
    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    private static IEnumerable<Wait> Drawn()
    {
        yield return Wait.Pause(0.3f);
        yield return Wait.Until(() => Lists().Length == 2 && !Statistics.IsReading, "the tab with everything read", 30f);
        yield return Wait.Pause(0.3f); // It is drawn again when the reading ends.
    }

    private static IEnumerable<Wait> OpenGameTab(DataPlayer player)
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        GamePages.OpenPlayerStatistics(player);
        yield return Wait.Until(() => MainWindows._instance._currentWindow == MainWindows._instance._player && Window._player?.Id == player.Id && Window._currentWindow == Window._statistic, "the Statistic tab", 10f);
        yield return Wait.Pause(0.5f);
    }

    internal static IEnumerable<Wait> Open(DataPlayer player)
    {
        foreach (var wait in OpenGameTab(player)) yield return wait;
        foreach (var wait in Drawn()) yield return wait;
    }

    internal static IEnumerable<Wait> Events(int choice)
    {
        Lists()[1].SelectOption(choice);
        foreach (var wait in Drawn()) yield return wait;
    }

    private static IEnumerable<Wait> Pick(string tab)
    {
        Parts($"Tab {tab}").Single().GetComponent<Button>().onClick.Invoke();
        foreach (var wait in Drawn()) yield return wait;
    }

    /// <summary>What a player did in each tournament of the last twelve months, newest first.</summary>
    private static List<Part> ByHand(string id, TournamentType[]? tiers = null)
    {
        var found = new List<Part>();
        foreach (var tournament in Ratings.Tournaments(Today.AddMonths(-12), Today))
            if (tiers?.Contains(tournament.Tier) != false && tournament.PlayersStats.TryGetValue(id, out var part) && part?.Stats is { MapPlayed: > 0 } total) found.Add(new(tournament, total));
        return found.OrderByDescending(p => p.Tournament.DateEnd.Ticks).ToList();
    }

    /// <summary>Two players with different numbers, and first the one with the most kinds of tournaments.</summary>
    internal static IEnumerable<Wait> TwoPlayed(Action<DataPlayer, DataPlayer> use)
    {
        DataTournament played = null!;
        foreach (var wait in StatsTests.Played(t => played = t, toTheEnd: true)) yield return wait;
        var ids = new List<string>();
        foreach (var player in played.PlayersStats) if (player.Value?.Stats is { MapPlayed: > 0 } && DataPlayers.Get(player.Key) != null) ids.Add(player.Key);
        var first = ids.OrderByDescending(id => ByHand(id).Select(p => p.Tournament.Tier).Distinct().Count()).ThenByDescending(id => ByHand(id).Count).First();
        var other = ids.FirstOrDefault(id => ByHand(id).Sum(p => p.Total.Kills) != ByHand(first).Sum(p => p.Total.Kills)) ?? throw new TestFailed("everyone has the same kills");
        use(DataPlayers.Get(first), DataPlayers.Get(other));
    }

    private static IEnumerable<Wait> Numbers()
    {
        var (player, other) = (default(DataPlayer)!, default(DataPlayer)!);
        foreach (var wait in TwoPlayed((a, b) => (player, other) = (a, b))) yield return wait;
        foreach (var wait in Open(player)) yield return wait;
        CheckNumbers(player, null, "all events");
        var all = Shown();

        var changed = false;
        foreach (var (choice, tiers) in Kinds)
        {
            foreach (var wait in Events(choice)) yield return wait;
            CheckNumbers(player, tiers, $"choice {choice}");
            if (ByHand(player.Id, tiers).Count == ByHand(player.Id).Count) continue;
            changed = true;
            Check(Shown() != all, $"choice {choice} shows the same as all events");
        }
        Check(changed, $"{player.Nick} has the same tournaments with every choice");

        // The choice stays for the next player.
        foreach (var wait in Open(other)) yield return wait;
        CheckNumbers(other, Kinds[^1].Tiers, "the other player with the same choice");
        foreach (var wait in Events(AllEvents)) yield return wait;
        CheckNumbers(other, null, "all events of the other player");

        var newest = ByHand(other.Id)[0].Tournament;
        Parts("Row")[0].GetComponent<Button>().onClick.Invoke();
        yield return Wait.Until(() => MainWindows._instance._currentWindow?.TryCast<TournamentWindow>()?._tournament?.Id == newest.Id, "the tournament after a click on it", 10f);
        GamePages.Open("home");

        static string Shown() => $"{Dial._kpr.text} {Dial.ratingValue:F2} {string.Join("|", Parts("Row").Select(r => string.Join(" ", Texts(r))))}";
    }

    private static void CheckNumbers(DataPlayer player, TournamentType[]? tiers, string which)
    {
        var parts = ByHand(player.Id, tiers);
        var rows = Parts("Row");
        Same(parts.Count, rows.Length, $"tournaments with {which}");
        var sum = parts.Aggregate(default(PlayerStats), (all, p) => all + PlayerStats.Of(p.Total, player.Id));
        Near(sum.Rating, Dial.ratingValue, $"the rating in the dial with {which}");
        if (parts.Count == 0)
        {
            Check(Texts(Tab!).Any(t => t.StartsWith("No maps in these tournaments.")), $"nothing says that there are no maps with {which}");
            return;
        }
        var rounds = (double)parts.Sum(p => p.Total.RoundsPlayed);
        Near(parts.Sum(p => p.Total.Kills) / rounds, float.Parse(Dial._kpr.text), $"kills per round in the dial with {which}");
        Near(parts.Sum(p => p.Total.Deaths) / rounds, float.Parse(Dial._dpr.text), $"deaths per round in the dial with {which}");
        var (maps, won) = (parts.Sum(p => p.Total.MapPlayed), parts.Sum(p => p.Total.GetOverallResults(ResultType.Win)));
        Check(Texts(Tab!).Any(t => t.StartsWith($"{won} of {maps} map")), $"the line with {maps} maps and {won} won is missing with {which}");

        // Name, year, tier, place, maps, K/D and more, with the rating at the end.
        var (tournament, total) = parts[0];
        var row = Texts(rows[0]);
        Same((tournament.Name, $"{tournament.DateEnd.Year}", $"{total.MapPlayed}", Two(PlayerStats.Of(total, player.Id).Rating)), (row[0], row[1], row[4], row[^1]), $"name, year, maps and rating in the first row with {which}");
        if (total.Deaths > 0) Same(Two((double)total.Kills / total.Deaths), row[5], $"K/D in the first row with {which}");
    }

    private static void Near(double expected, double actual, string what) => Check(Math.Abs(expected - actual) < 0.006, $"{what} should be {expected:0.000} but is {actual:0.000}");

    private static IEnumerable<Wait> MatchesAndRating()
    {
        var player = default(DataPlayer)!;
        foreach (var wait in TwoPlayed((a, _) => player = a)) yield return wait;
        foreach (var wait in Open(player)) yield return wait;

        // From the game's matches themselves, newest first.
        var tournaments = ByHand(player.Id);
        var ids = tournaments.Select(p => p.Tournament.Id).ToHashSet();
        var expected = new List<(string Rival, string Numbers, string Score)>();
        foreach (var id in Enumerable.Reverse(PlayerStatsDatabase.Get(player.Id).OverAll._matchHistory.Snapshot()))
        {
            if (expected.Count == 20) break;
            if (MatchStorage.Get(id) is not { IsMatchOver: true } match || match.Type is TypeMatch.TRAINING or TypeMatch.QUALIFICATION || !ids.Contains(match.TournamentId)) continue;
            var (kills, deaths, team) = (0, 0, "");
            foreach (var map in match.MapStats.Snapshot())
                if (map._playerStats.TryGetValue(player.Id, out var record)) (kills, deaths, team) = (kills + record.Kills, deaths + record.Deaths, map.GetPlayerTeam(player.Id));
            if (team == "") continue;
            expected.Add(team == match.Team1Id ? (match.Team2.Name, $"{kills}-{deaths}", $"{match.Team1Score}-{match.Team2Score}") : (match.Team1.Name, $"{kills}-{deaths}", $"{match.Team2Score}-{match.Team1Score}"));
        }
        Check(expected.Count > 0, "the player has no matches");

        foreach (var wait in Pick("Matches")) yield return wait;
        yield return Wait.Until(() => !Texts(Tab!).Any(t => t.StartsWith("Still reading")), "the matches", 20f);
        var rows = Parts("Row");
        Same(expected.Count, rows.Length, "matches");
        for (var i = 0; i < rows.Length; i++)
        {
            // Date, opponent, tournament, K-D, ADR, rating and score.
            var row = Texts(rows[i]);
            Same(expected[i], (row[1], row[^4], row[^1]), $"opponent, kills and deaths, and score of match {i + 1}");
        }
        rows[0].GetComponent<Button>().onClick.Invoke();
        yield return Wait.Until(() => PopupCreator.Instance._matchDetailsPopup.gameObject.activeInHierarchy, "the game's match details", 5f);
        PopupCreator.Instance._matchDetailsPopup.Close();

        foreach (var wait in Pick("Rating")) yield return wait;
        if (tournaments.Count < 2) Check(Parts("Graph").Length == 0 && Texts(Tab!).Any(t => t.StartsWith("The graph starts once")), "a graph for one tournament");
        else Same(tournaments.Count, Parts("Reach").Length, "tournaments in the graph");
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> ComesAndGoes()
    {
        var player = default(DataPlayer)!;
        foreach (var wait in TwoPlayed((a, _) => player = a)) yield return wait;
        foreach (var wait in Open(player)) yield return wait;
        var lists = new Component[] { GameTab._matchHistoryListView, GameTab._tournamentHistoryListView };
        Check(!lists.Any(GamePartsTests.IsSeen), "the game's own lists still show");
        // Something else than the whole career in the dial.
        var other = Kinds.First(k => ByHand(player.Id, k.Tiers).Count != ByHand(player.Id).Count);
        foreach (var wait in Events(other.Choice)) yield return wait;

        Set(Mod, "PlayerStatisticsTab", false);
        yield return Wait.Until(() => Tab == null, "Quality's tab to go after the option was turned off", 3f); // A slow frame can take longer than a short pause.
        yield return Wait.Pause(0.2f);
        CheckGameTab("after the option was turned off");
        foreach (var wait in OpenGameTab(player)) yield return wait;
        CheckGameTab("when it opens with the option off");

        Set(Mod, "PlayerStatisticsTab", true);
        foreach (var wait in Drawn()) yield return wait;
        Check(!lists.Any(GamePartsTests.IsSeen), "the game's own lists stayed with the option on again");
        GamePages.Open("home");

        void CheckGameTab(string when)
        {
            Check(Tab == null, $"Quality's tab is there {when}");
            Check(lists.All(l => l.gameObject.activeInHierarchy && GamePartsTests.IsSeen(l)), $"the game's own lists aren't there {when}");
            var career = PlayerStatsDatabase.Get(player.Id).OverAll;
            Near(Ratings.OnGamePages ? PlayerStats.Of(career, player.Id).Rating : career.CurrentImpactRating.Value, Dial.ratingValue, $"the career rating in the dial {when}");
        }
    }
}
