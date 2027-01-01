using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using Players = Il2CppSystem.Collections.Generic.IReadOnlyList<DataPlayer>;

namespace Quality;

internal sealed class CupMap
{
    public int Map, A, B;
    public string Mvp = "";
    public List<CupFigures> Players = new();
}

internal sealed class CupFigures
{
    public string Id = "", Country = "";
    public int Maps = 1, Rounds, Kills, Deaths, Assists, Damage, KastRounds, OpeningKills, OpeningDeaths, MultiKills, Clutches, SniperKills;
    public double Rating;

    /// <summary>One player's maps together. The rating counts each map by its rounds, as for the MVP.</summary>
    internal static CupFigures Total(List<CupFigures> maps) => new()
    {
        Id = maps[0].Id, Country = maps[0].Country, Maps = maps.Sum(m => m.Maps), Rounds = maps.Sum(m => m.Rounds),
        Kills = maps.Sum(m => m.Kills), Deaths = maps.Sum(m => m.Deaths), Assists = maps.Sum(m => m.Assists),
        Damage = maps.Sum(m => m.Damage), KastRounds = maps.Sum(m => m.KastRounds),
        OpeningKills = maps.Sum(m => m.OpeningKills), OpeningDeaths = maps.Sum(m => m.OpeningDeaths),
        MultiKills = maps.Sum(m => m.MultiKills), Clutches = maps.Sum(m => m.Clutches), SniperKills = maps.Sum(m => m.SniperKills),
        Rating = maps.Sum(m => m.Rating * m.Rounds) / maps.Sum(m => m.Rounds)
    };
}

internal sealed class CupSeries
{
    public int Day;
    public string One = "", Two = "", Winner = "";
    public List<CupMap> Maps = new();
    public List<string> Friends = new();
    /// <summary>The five of each side who played, by player id. Empty in a finished event if they were simply the country's five, and in an older file.</summary>
    public List<string> OnePlayed = new(), TwoPlayed = new();
    public float Chance;
    /// <summary>The player left the live match. The series counts as 0-1, whatever the maps played before that say.</summary>
    public bool TechnicalLoss;
    /// <summary>Decided without a match, because a country couldn't field five.</summary>
    internal bool IsWalkover => Maps.Count == 0 && !TechnicalLoss;
    internal bool Has(string country) => One == country || Two == country;
    internal string Loser => Winner == One ? Two : One;
    internal List<string> PlayedFor(string country) => country == One ? OnePlayed : TwoPlayed;

    private static CupSeries Between(CupEdition cup, int day, CupTeam one, CupTeam two, List<List<string>> sides)
    {
        var result = new CupSeries { Day = day, One = one.Country, Two = two.Country };
        if (!cup.HasSubstitutes) return result;
        result.OnePlayed.AddRange(sides[0]);
        result.TwoPlayed.AddRange(sides[1]);
        return result;
    }

    /// <summary>Who leads the coach's side: the one they chose if that one plays, or else the best leader of the five.</summary>
    private static DataPlayer? Captain(CupEdition cup, List<DataPlayer> five) => five.Find(p => p.Id == cup.Leader)
        ?? (cup.HasSubstitutes ? five.OrderByDescending(p => p.Attributes?.GetValue(AttributeType.Leader) ?? 0f).FirstOrDefault() : null);

    // Leadership is worth up to one percentage point. Taking risks narrows a gap, caution favours the stronger side.
    internal static float PlannedChance(float chance, float skill, bool firstSide, CupStyle style)
    {
        var risk = style switch { CupStyle.Aggressive => -1f, CupStyle.Cautious => 1f, _ => 0f };
        var change = Math.Clamp((skill - 10f) / 1000f, -.01f, .01f) * (firstSide ? 1 : -1);
        return Math.Clamp(chance + change + risk * Math.Clamp((chance - .5f) / 10f, -.015f, .015f), .01f, .99f);
    }

    internal static string LeaderOf(CupEdition cup, CupTeam team) => Captain(cup, CupSquads.PlayersOf(cup, team))?.Id ?? "";

    internal static CupSeries Play(CupEdition cup, int day, CupTeam one, CupTeam two, int seed)
    {
        var result = new CupSeries { Day = day, One = one.Country, Two = two.Country };
        var a = CupSquads.MatchLineup(cup, one);
        var b = CupSquads.MatchLineup(cup, two);
        if (a.Count != 5 || b.Count != 5)
        {
            // A walkover. If neither can field five, the higher seed advances.
            result.Winner = a.Count == 5 || b.Count != 5 && one.Seed < two.Seed ? one.Country : two.Country;
            return result;
        }

        if (cup.HasSubstitutes)
        {
            result.OnePlayed.AddRange(a.Select(p => p.Id));
            result.TwoPlayed.AddRange(b.Select(p => p.Id));
        }
        var type = cup.OneMap(day) ? SeriesType.Bo1 : SeriesType.Bo3;
        var firstTeam = one.MatchTeam(cup, a, one.Country);
        var secondTeam = two.MatchTeam(cup, b, two.Country);
        var maps = MatchOddsCalculator.SelectMaps(firstTeam, secondTeam, (int)type, new(seed ^ 0x435550)).ToArray();
        var powerA = Power(a);
        var powerB = Power(b);
        var firstSide = cup.Coach == one.Country;
        var ours = result.Has(cup.Coach);
        var captain = ours ? Captain(cup, firstSide ? a : b) : null;
        var skill = captain?.Attributes?.GetValue(AttributeType.Leader) ?? 10f;
        var chances = maps.Select(map =>
        {
            var adjustment = MatchOddsCalculator.MapAdjustment(0f, firstTeam, secondTeam, map,
                Effective(firstTeam, map), Effective(secondTeam, map));
            var chance = MatchOddsCalculator.MapChance(powerA - powerB + MatchOddsCalculator.ClampAdjustment(adjustment), type);
            return ours ? PlannedChance(chance, skill, firstSide, cup.Style) : chance;
        }).ToArray();
        var plan = new SeriesPlan(one.Country, two.Country, type, maps, chances, 1f, 1f);
        result.Chance = plan.Team1SeriesChance;
        var first = ListOf(a);
        var second = ListOf(b);

        // Resolve rolls MyRandom, and GenerateMapStats uses its side stream for ids. Rounds use a separate static Random.
        var old = MatchAIGenerator._rng;
        var scope = MyRandom.OpenScope(seed, day);
        try
        {
            MatchAIGenerator.SetSeed(seed ^ 0x524E44);
            var series = MatchOddsCalculator.Resolve(plan, type);
            if (series.MapsPlayed < plan.WinsNeeded || series.MapsPlayed > maps.Length)
                throw new InvalidOperationException("Incomplete World Cup series.");
            result.Winner = series.IsTeamOneWon ? one.Country : two.Country;
            for (var i = 0; i < series.MapsPlayed; i++)
            {
                var winner = series.MapWinnersTeamOne[i] ? one.Country : two.Country;
                var record = MatchAIGenerator.GenerateMapStats(new(cup.DateOf(day).Ticks), maps[i],
                    one.Country, first, two.Country, second, powerA, powerB, winner,
                    new Il2CppSystem.Nullable<float>(2 * chances[i] - 1), 1f, 1f, null);
                var map = new CupMap { Map = (int)maps[i], A = record.GetTeamScore(one.Country), B = record.GetTeamScore(two.Country),
                    Mvp = record.GetMvpPlayerId() ?? "" };
                if (map.A == map.B || (map.A > map.B) != (winner == one.Country)) throw new InvalidOperationException("World Cup map score disagrees with the result.");
                foreach (var player in a) Copy(player.Id, one.Country, record, map);
                foreach (var player in b) Copy(player.Id, two.Country, record, map);
                result.Maps.Add(map);
            }
        }
        finally
        {
            try { MatchAIGenerator._rng = old; }
            finally { scope.Dispose(); }
        }
        return result;

        // GetEffectiveMapStrength looks up a registered id. Apply its trained-club branch to both detached teams.
        static float Effective(DataTeam team, MapType map) => MapTrainingEngine.GetDerivedMapStrength(team)
            + Math.Clamp(team.MapTraining[map] - MapTrainingEngine.GetOwnMapAverage(team), -(float)MapPractice.MostBelow, (float)MapPractice.MostAbove);

        float Power(List<DataPlayer> players)
        {
            var together = players.Where(p => CupRelationships.PartnerOf(p.Id) is { } id && players.Any(other => other.Id == id)).ToList();
            result.Friends.AddRange(together.Select(p => p.Id));
            return players.Average(p => p.CalculatePower(together.Contains(p) ? 1.02f : 1f));
        }
    }

    /// <summary>A series that was just played in the live match. Fails if it isn't complete.</summary>
    /// <param name="first">The id of the first country's team in the live match.</param>
    /// <param name="sides">The five of each side as they went into the match, by player id. Someone's fitness can have changed since.</param>
    internal static CupSeries Watched(SimulationMod sim, CupEdition cup, int day, CupTeam one, CupTeam two, string first, List<List<string>> sides)
    {
        var result = Between(cup, day, one, two, sides);
        var figures = FiguresIn(sim);
        var played = sim.maps.Where(m => m != null && m.playedRounds.Count > 0).ToList();
        if (figures.Count != played.Count) throw new InvalidOperationException($"{played.Count} maps were played, but {figures.Count} have figures.");
        for (var i = 0; i < played.Count; i++) result.Maps.Add(MapOf(played[i], figures[i], i, one, two, first, sides));
        var won = result.Maps.Count(m => m.A > m.B);
        var lost = result.Maps.Count - won;
        if (Math.Max(won, lost) != (cup.OneMap(day) ? 1 : 2) || won == lost) throw new InvalidOperationException($"The series isn't over at {won}-{lost}.");
        result.Winner = won > lost ? one.Country : two.Country;
        return result;
    }

    /// <summary>A series the player left with a technical loss. All of it is lost, and only maps played to their end have figures. Never fails, because the
    /// loss stands without them too.</summary>
    /// <param name="first">The id of the first country's team in the live match.</param>
    /// <param name="loser">The player's country.</param>
    /// <param name="sides">As for <see cref="Watched"/>.</param>
    internal static CupSeries Abandoned(SimulationMod sim, CupEdition cup, int day, CupTeam one, CupTeam two, string first, string loser, List<List<string>> sides)
    {
        var result = Between(cup, day, one, two, sides);
        (result.Winner, result.TechnicalLoss) = (loser == one.Country ? two.Country : one.Country, true);
        try
        {
            if (sim.maps is not { } maps) return result; // Still at the veto.
            var over = Math.Clamp(sim.currentMapNo, 0, maps.Length);
            // The round that is on is already among the played ones, so the game has to say whether the current map is over.
            if (over < maps.Length && maps[over] is { } current && current.playedRounds.Count > 0 && sim.IsCurrentMapFinished()) over++;
            if (over == 0) return result;
            var figures = FiguresIn(sim);
            if (figures.Count < over) throw new InvalidOperationException($"{over} maps were finished, but {figures.Count} have figures.");
            result.Maps = Enumerable.Range(0, over).Select(i => MapOf(maps[i], figures[i], i, one, two, first, sides)).ToList();
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not read the maps of a national match that was left. {e}"); }
        return result;
    }

    /// <summary>The figures of each map with a round, in the order they were played.</summary>
    private static List<SimLiveStats.MapStats> FiguresIn(SimulationMod sim)
    {
        // The game puts a map with the finished ones only when the next one starts, so the last is still the current one.
        var figures = sim.LiveStats.finishedMaps.Snapshot();
        if (sim.LiveStats.CurrentMap is { } last && !figures.Exists(m => m.Pointer == last.Pointer)) figures.Add(last);
        figures.RemoveAll(m => m.rounds.Count == 0);
        return figures;
    }

    private static CupMap MapOf(MapData played, SimLiveStats.MapStats figures, int number, CupTeam one, CupTeam two, string first, List<List<string>> sides)
    {
        var score = played.CalculateScore(first);
        var map = new CupMap { Map = (int)figures.map, A = score[0], B = score[1] };
        if (map.A == map.B || map.A + map.B != played.playedRounds.Count) throw new InvalidOperationException($"Map {number + 1} ended {map.A}-{map.B} after {played.playedRounds.Count} rounds.");
        foreach (var (team, five) in new[] { (one, sides[0]), (two, sides[1]) })
            foreach (var id in five)
                if (figures.records.ContainsKey(id) && PlayerStats.Of(figures.records[id]) is { Rounds: > 0 } stats)
                    map.Players.Add(FiguresOf(id, team.Country, stats));
        map.Mvp = SimulationMod.EndOfMapMvp(null, figures.records.Cast<Il2CppSystem.Collections.Generic.IReadOnlyDictionary<string, MapRecord>>()) ?? "";
        if (!map.Players.Exists(p => p.Id == map.Mvp)) map.Mvp = map.Players.OrderByDescending(p => p.Rating).FirstOrDefault()?.Id ?? "";
        return map;
    }

    private static Players ListOf(List<DataPlayer> five)
    {
        var result = new Il2CppSystem.Collections.Generic.List<DataPlayer>();
        foreach (var player in five) result.Add(player);
        return result.Cast<Players>();
    }

    private static void Copy(string id, string country, MapOverallRecord record, CupMap map)
    {
        var stats = PlayerStats.Of(record._playerStats[id]);
        if (stats.Rounds != map.A + map.B) throw new InvalidOperationException("Incomplete World Cup round figures.");
        map.Players.Add(FiguresOf(id, country, stats));
    }

    private static CupFigures FiguresOf(string id, string country, PlayerStats stats) => new()
    {
        Id = id, Country = country, Rounds = stats.Rounds, Kills = stats.Kills, Deaths = stats.Deaths, Assists = stats.Assists,
        Damage = stats.Damage, KastRounds = stats.KastRounds, OpeningKills = stats.OpeningKills, OpeningDeaths = stats.OpeningDeaths,
        MultiKills = stats.MultiKillRounds, Clutches = stats.ClutchesWon, SniperKills = stats.SniperKills, Rating = stats.Rating
    };
}
