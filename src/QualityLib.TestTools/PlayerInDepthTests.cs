using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using static QualityLib.TestTools.PlayerCareerTests;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>The In depth tab on a player's career page. The game records made-up rounds, and what the page shows of them is counted by hand.</summary>
internal static class PlayerInDepthTests
{
    private const string Mod = "eskimodev.quality", Tab = "In depth", Id = "quality-test-depth-";

    internal static void Register()
    {
        Tests.BuiltIn("player in depth: maps counted by hand", Mod, Counted);
        Tests.BuiltIn("player in depth: a skipped match has these numbers", Mod, Skipped);
        Tests.BuiltIn("player in depth: off", Mod, Off);
    }

    internal sealed record Round(Side Side, RoundType Type, bool Won, int Kills = 0, bool FirstKill = false, bool Died = false, bool FirstDeath = false, int Clutch = 0);

    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    /// <summary>Someone the career has no maps of, so that only the made-up ones count.</summary>
    internal static DataPlayer Newcomer()
    {
        var played = new HashSet<string>();
        foreach (var map in MapStatsStorage.GetByDateRange(new(new DateTime(Today.Year - 1, 1, 1).Ticks), new(Today.AddDays(1).Ticks), null).Snapshot())
            foreach (var player in map._playerStats) played.Add(player.Key);
        return DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot().FirstOrDefault(p => !p.Retired && !played.Contains(p.Id))
            ?? throw new TestFailed("everyone in the career has played");
    }

    private static DataTeam Rival() => DataTeams.ERSTable().Snapshot().First(t => !DataTeam.IsOwnedByUser(t) && t.GetMainSquadPlayers().Count >= 5);

    internal static void AddMatch(string name, DateTime date, DataPlayer player, MapType type, IEnumerable<Round> rounds, TypeMatch kind = TypeMatch.GROUP)
    {
        var map = new MapOverallRecord(type, new(date.Ticks)) { Id = $"{Id}{name}-map" };
        var record = new MapRecord(type, map.Id, false);
        foreach (var made in rounds)
        {
            var round = new RoundRecord(made.Side, made.Type);
            for (var i = 0; i < made.Kills; i++)
            {
                round.Kill(WeaponType.AK47, false, made.FirstKill && i == 0, 10f, false);
                round.DealDamage(100);
            }
            if (made.Died) round.DeathHandler(20f, made.FirstDeath);
            if (made.Clutch > 0) round.SetClutchType(made.Clutch);
            round.SetResult(made.Won ? ResultType.Win : ResultType.Loss, 60f);
            record.AddRoundStats(round);
        }
        map._playerStats[player.Id] = record;
        MapStatsStorage.Add(map);
        var match = new DataMatch
        {
            Id = Id + name, TournamentId = "", Date = new(date.Ticks), Team1Id = GlobalValues.TeamId, Team2Id = Rival().Id, SeriesType = SeriesType.Bo1, Type = kind, IsMatchOver = true,
        };
        match.AddMapStats(map);
        MatchStorage.Add(match);
    }

    internal static void RemoveMatches(params string[] names)
    {
        foreach (var name in names)
        {
            if (!MatchStorage.IsIndexed(Id + name)) continue;
            foreach (var map in MatchStorage.Get(Id + name).MapStatsIds.Snapshot()) MapStatsStorage.Remove(map);
            MatchStorage.Remove(Id + name);
        }
        InDepth.Forget();
    }

    private static Wait Complete() => Wait.Until(() => Parts("Dropdown").Length == 1 && !Says("Still reading"), "the maps to be read", 60f);

    private static IEnumerable<Wait> PickPeriod(int choice)
    {
        var field = Parts("Dropdown").Single().GetComponent<StyledDropdown>();
        if (field.value != choice) field.SelectOption(choice);
        yield return Wait.Pause(0.2f);
        yield return Complete();
    }

    /// <summary>The start of the row with this name. After that come averages, which depend on everyone else.</summary>
    private static string Row(string name, int cells) =>
        string.Join(" | ", (Rows().FirstOrDefault(r => r.Length > 0 && r[0] == name) ?? throw new TestFailed($"there is no row {name}")).Take(cells));

    private static string[] Number(string label) => Parts("Number").Select(n => Texts(n)).First(t => t.Any(text => text.StartsWith(label)));

    private static IEnumerable<Wait> Counted()
    {
        var (player, year, started) = (Newcomer(), Today.Year, GlobalValues.StartGameDate);
        try
        {
            if (started.Year >= year) GlobalValues.StartGameDate = new(new DateTime(year - 1, 1, 1).Ticks); // Otherwise nothing before this year is looked for.
            AddMatch("new", Today, player, MapType.Inferno, new Round[]
            {
                new(Side.T, RoundType.Pistol, true, Kills: 2, FirstKill: true),
                new(Side.T, RoundType.FullBuy, false, Died: true, FirstDeath: true),
                new(Side.CT, RoundType.FullBuy, true, Kills: 2, Clutch: 2),
            });
            AddMatch("january", new(year, 1, 1), player, MapType.Inferno, new Round[]
            {
                new(Side.CT, RoundType.Pistol, false, Kills: 1, Died: true, Clutch: 2),
                new(Side.T, RoundType.Eco, true, Kills: 1, FirstKill: true),
            });
            AddMatch("old", new(year - 1, 12, 15), player, MapType.Mirage, new Round[] { new(Side.T, RoundType.Pistol, true, Kills: 1) });
            AddMatch("qualifier", Today, player, MapType.Nuke, new Round[] { new(Side.T, RoundType.Pistol, true, Kills: 5, FirstKill: true) }, TypeMatch.QUALIFICATION);
            InDepth.Forget(); // An earlier test can have read these months.

            foreach (var wait in OpenCareer(player, "Rating")) yield return wait;
            yield return Wait.Pause(0.3f);
            Check(!InDepth.IsReading, "maps are read before the tab is open");
            foreach (var wait in Pick(Tab)) yield return wait;
            yield return Complete();
            foreach (var wait in PickPeriod(0)) yield return wait;

            // Five rounds on two maps.
            Same("2", Number("maps")[0], "maps this year");
            Same("5", Number("rounds")[0], "rounds this year");
            Same($"{0.6:P0}", Number("first to fight")[0], "rounds they opened");
            Same($"Attack rounds won | 3 | {2 / 3.0:P0}", Row("Attack rounds won", 3), "the attack");
            Same($"Defence rounds won | 2 | {0.5:P0}", Row("Defence rounds won", 3), "the defence");
            Same($"Pistol rounds won | 2 | {0.5:P0}", Row("Pistol rounds won", 3), "pistol rounds");
            Same($"Opening duels on attack | 3 | {2 / 3.0:P0}", Row("Opening duels on attack", 3), "opening duels");
            Check(Rows().All(r => r[0] != "Opening duels on defence"), "there are opening duels on defence, but nobody made any");
            Same($"1 against 2 | 2 | {0.5:P0}", Row("1 against 2", 3), "clutches");
            Same("Inferno | 2 | 5", Row("Inferno", 3), "the map");
            var inferno = Rows().First(r => r[0] == "Inferno");
            Same($"{2 / 3.0:P0}", inferno[5], "the attack on the map");
            Same($"{0.5:P0}", inferno[7], "the defence on the map");
            var records = new[] { "new", "january" }.Select(name => PlayerStats.Of(MatchStorage.Get(Id + name).MapStats[0]._playerStats[player.Id])).ToList();
            Same($"{(records[0] + records[1]).Rating:0.00}", inferno[3], "the rating on the map");
            Check(Rows().All(r => r[0] is not ("Mirage" or "Nuke")), "a map from last year or a qualifier counts this year");

            Check(Parts("Bar").Length == 0, "a few rounds got a bar");
            Check(Parts("Row").All(r => r.GetComponentsInChildren<TMP_Text>().All(t => t.color == Look.Soft)), "a number from a few rounds or maps isn't grey");
            Check(Says("These are grey because"), "the page doesn't say why the rounds are grey");
            Check(Says("A map played fewer than"), "the page doesn't say why the map is grey");

            foreach (var wait in PickPeriod(1)) yield return wait;
            Same("3", Number("maps")[0], "maps in the whole career");
            Same($"Attack rounds won | 4 | {0.75:P0}", Row("Attack rounds won", 3), "the attack in the whole career");
            Same($"Pistol rounds won | 3 | {2 / 3.0:P0}", Row("Pistol rounds won", 3), "pistol rounds in the whole career");
            Same("Mirage | 1 | 1", Row("Mirage", 3), "the map from last year");
            Check(Rows().All(r => r[0] != "Nuke"), "a qualifier counts");
            foreach (var wait in PickPeriod(0)) yield return wait;
            Same("2", Number("maps")[0], "maps after going back to this year");

            // Twenty more rounds on attack, 13 of them won: 15 of 23.
            AddMatch("long", Today, player, MapType.Dust, Enumerable.Range(0, 20).Select(i => new Round(Side.T, RoundType.FullBuy, i < 13, Kills: 1)));
            InDepth.Forget();
            foreach (var wait in Pick(Tab)) yield return wait;
            yield return Complete();
            var bar = Parts("Bar").Select(b => Texts(b)).SingleOrDefault() ?? throw new TestFailed("23 rounds on attack have no bar");
            Check(bar.Contains("Attack rounds won") && bar.Contains($"{15 / 23.0:P0}") && bar.Any(t => t.StartsWith("average ")), $"the bar says {string.Join(" | ", bar)}");
            Check(Rows().All(r => r[0] != "Attack rounds won"), "the attack is still in the grey table");
        }
        finally
        {
            GlobalValues.StartGameDate = started;
            RemoveMatches("new", "january", "old", "qualifier", "long");
            GamePages.Open("home");
        }
    }

    /// <summary>The tab may only show what the game also notes when it plays a match by itself.</summary>
    private static IEnumerable<Wait> Skipped()
    {
        const string name = "skipped";
        var manager = StrategyPersistance.GetStrategyManager();
        var before = manager.usageStats;
        try
        {
            manager.usageStats = new TacticsUsageStats(); // The game notes down tactics for the match.
            var match = new DataMatch { Id = Id + name, Date = GlobalValues.CurrentDate, Team1Id = GlobalValues.TeamId, Team2Id = Rival().Id, SeriesType = SeriesType.Bo3, Type = TypeMatch.GROUP, IsMatchOver = true };
            MatchStorage.Add(match);
            MatchesEngine.Instance.GenerateSeriesMaps(match, MatchesEngine.ResolveSeries(match), 0); // Stores the maps too.
            var maps = match.MapStats.Snapshot();
            Check(maps.Count >= 2, "the game made no maps");
            foreach (var map in maps)
            {
                var (rounds, duels, players) = (0, default(Tally), 0);
                foreach (var player in map._playerStats)
                {
                    var depth = new PlayerDepth();
                    depth.Add(player.Value);
                    (rounds, players) = (player.Value.RoundCount, players + 1);
                    Same(rounds, depth.Rounds(Side.T).Played + depth.Rounds(Side.CT).Played, "rounds on both sides");
                    Same(player.Value.RoundResults.Snapshot().Count(r => r == ResultType.Win), depth.Rounds(Side.T).Won + depth.Rounds(Side.CT).Won, "rounds won on both sides");
                    Same(2, depth.Pistols.Played, "pistol rounds on a map");
                    duels += depth.OpeningDuels(Side.T) + depth.OpeningDuels(Side.CT);
                }
                Same(10, players, "players on a map");
                // One player has the first kill and one the first death.
                Check(duels.Won > 0 && duels.Won <= rounds && duels.Played <= rounds * 2 && duels.Played > duels.Won, $"{rounds} rounds have {duels.Won} first kills and {duels.Played - duels.Won} first deaths");
            }
        }
        finally
        {
            manager.usageStats = before;
            StrategyPersistance.Instance.SaveUsageStats();
            RemoveMatches(name);
        }
        yield break;
    }

    private static IEnumerable<Wait> Off()
    {
        InDepth.Forget();
        Set(Mod, "PlayerCareer", false);
        foreach (var wait in OpenProfile(GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().First())) yield return wait;
        Check(CareerButton() == null, "the Career button is there with the option off");
        Check(!InDepth.IsReading, "maps are read with the option off");
        GamePages.Open("home");
    }
}
