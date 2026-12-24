using System;
using System.Globalization;
using System.Linq;

namespace QualityLib;

/// <summary>
/// What a player did on one map or over many. Add them up with <c>+</c>. <see cref="Ratings"/> collects them for a player, a season or a kind
/// of tournament.
/// </summary>
public readonly record struct PlayerStats
{
    public int Maps { get; private init; }
    public int Rounds { get; private init; }
    public int Kills { get; private init; }
    public int Deaths { get; private init; }
    public int Assists { get; private init; }
    public int Damage { get; private init; }

    /// <summary>Rounds with a kill, an assist, a survival or a traded death.</summary>
    public int KastRounds { get; private init; }

    /// <summary>Rounds won or lost as the first kill or the first death.</summary>
    public int OpeningKills { get; private init; }
    public int OpeningDeaths { get; private init; }

    /// <summary>Rounds with at least two kills.</summary>
    public int MultiKillRounds { get; private init; }

    public int ClutchesWon { get; private init; }

    /// <summary>Clutches won and lost. Zero in a past year that an older version of the library has read.</summary>
    public int ClutchesPlayed { get; private init; }

    /// <summary>Kills with the AWP. Zero in a past year that an older version of the library has read.</summary>
    public int SniperKills { get; private init; }

    // Rating times rounds, so that it adds up. Watched and skipped maps are rated against their own averages, which a sum no longer shows.
    private double Score { get; init; }

    public double KillsPerRound => Per(Kills);
    public double DeathsPerRound => Per(Deaths);
    public double DamagePerRound => Per(Damage);

    /// <summary>The share of rounds with a kill, an assist, a survival or a traded death, from 0 to 1.</summary>
    public double Kast => Per(KastRounds);

    /// <summary>
    /// How well they played, where 1.00 is average. Weighs kills, deaths, damage, KAST, multi-kills, opening kills and clutches much like HLTV's
    /// 2.0 rating, whose exact formula isn't public. The game's own rating hardly counts deaths and KAST.
    /// </summary>
    public double Rating => Rounds == 0 ? 0 : Math.Max(0, Score / Rounds);

    private double Per(int count) => Rounds == 0 ? 0 : (double)count / Rounds;

    public static PlayerStats operator +(PlayerStats a, PlayerStats b) => new()
    {
        Maps = a.Maps + b.Maps, Rounds = a.Rounds + b.Rounds, Kills = a.Kills + b.Kills, Deaths = a.Deaths + b.Deaths, Assists = a.Assists + b.Assists,
        Damage = a.Damage + b.Damage, KastRounds = a.KastRounds + b.KastRounds, OpeningKills = a.OpeningKills + b.OpeningKills,
        OpeningDeaths = a.OpeningDeaths + b.OpeningDeaths, MultiKillRounds = a.MultiKillRounds + b.MultiKillRounds, ClutchesWon = a.ClutchesWon + b.ClutchesWon,
        ClutchesPlayed = a.ClutchesPlayed + b.ClutchesPlayed, SniperKills = a.SniperKills + b.SniperKills, Score = a.Score + b.Score,
    };

    /// <summary>One player on one map.</summary>
    public static PlayerStats Of(MapRecord map) => ForRating(map) with
    {
        Maps = 1, OpeningDeaths = map.EntryStats?.Deaths ?? 0, ClutchesPlayed = ClutchAttempts(map._clutchStatsByType), SniperKills = AwpKills(map.WeaponStats),
    };

    /// <summary>One of the game's own totals for a player, such as their career or their part in a tournament.</summary>
    public static PlayerStats Of(GameStats total, string playerId) => ForRating(total, playerId) with
    {
        Maps = total.MapPlayed, OpeningDeaths = total.EntryStats?.Deaths ?? 0, ClutchesPlayed = ClutchAttempts(total._clutchStatsByType), SniperKills = AwpKills(total.WeaponStats),
    };

    /// <summary>The same rating as from <see cref="Of(MapRecord)"/>, without looking up what it doesn't use.</summary>
    internal static double RatingOf(MapRecord map) => ForRating(map).Rating;

    /// <summary>The same rating as from <see cref="Of(GameStats, string)"/>, without looking up what it doesn't use.</summary>
    internal static double RatingOf(GameStats total, string playerId) => ForRating(total, playerId).Rating;

    // Only what Rated needs. The yearly awards ask for every player on every map of a year.
    private static PlayerStats ForRating(MapRecord map) => new PlayerStats
    {
        Rounds = map.RoundCount, Kills = map.Kills, Deaths = map.Deaths, Assists = map.Assists, Damage = map.Damage, KastRounds = map.KASTCount,
        OpeningKills = map.EntryStats?.Kills ?? 0, MultiKillRounds = MultiKills(map._multiKillCounts), ClutchesWon = WonClutches(map._clutchStatsByType),
    }.Rated(map.CountsAsLiveSim);

    private static PlayerStats ForRating(GameStats total, string playerId)
    {
        var stats = new PlayerStats
        {
            Rounds = total.RoundsPlayed, Kills = total.Kills, Deaths = total.Deaths, Assists = total.Assists, Damage = total.Damage, KastRounds = total.KASTCount,
            OpeningKills = total.EntryStats?.Kills ?? 0, MultiKillRounds = MultiKills(total._multiKillCounts), ClutchesWon = WonClutches(total._clutchStatsByType),
        }.Rated(watched: false);
        return stats with { Score = stats.Score + WatchedMaps.Change(total, playerId) };
    }

    /// <summary>How much a watched map's rating times rounds differs from what it would be if the map had been skipped.</summary>
    internal static double WatchedChange(MapRecord map) => ForRating(map) is var stats ? stats.Score - stats.Rated(watched: false).Score : 0;

    internal string Pack() => Maps == 0 ? "" : string.Join(",", new[] { Maps, Rounds, Kills, Deaths, Assists, Damage, KastRounds, OpeningKills, OpeningDeaths, MultiKillRounds, ClutchesWon }.Select(n => n.ToString(CultureInfo.InvariantCulture)))
        + FormattableString.Invariant($",{Score:0.#},{ClutchesPlayed},{SniperKills}"); // The last two came later, so they go after the rest.

    internal static PlayerStats Unpack(string line)
    {
        if (line == "") return default;
        var n = line.Split(',').Select(p => double.Parse(p, CultureInfo.InvariantCulture)).ToArray();
        return new()
        {
            Maps = (int)n[0], Rounds = (int)n[1], Kills = (int)n[2], Deaths = (int)n[3], Assists = (int)n[4], Damage = (int)n[5], KastRounds = (int)n[6],
            OpeningKills = (int)n[7], OpeningDeaths = (int)n[8], MultiKillRounds = (int)n[9], ClutchesWon = (int)n[10], Score = n[11],
            ClutchesPlayed = n.Length > 12 ? (int)n[12] : 0, SniperKills = n.Length > 13 ? (int)n[13] : 0,
        };
    }

    private static int MultiKills(Il2CppSystem.Collections.Generic.Dictionary<int, int>? rounds)
    {
        if (rounds == null) return 0;
        // Going through one of the game's dictionaries makes several objects for each entry, so ask for the usual numbers of kills first.
        var (count, left) = (0, rounds.Count);
        for (var kills = 1; left > 0 && kills <= 5; kills++)
        {
            if (!rounds.ContainsKey(kills)) continue;
            left--;
            if (kills >= 2) count += rounds[kills];
        }
        if (left == 0) return count;
        count = 0;
        foreach (var kills in rounds) if (kills.Key >= 2) count += kills.Value;
        return count;
    }

    // The game can add up the clutches of a total in one call. This empty total borrows the list of any record for that.
    [ThreadStatic] private static GameStats? _adder;

    private static int WonClutches(Il2CppSystem.Collections.Generic.Dictionary<int, ClutchStats>? kinds)
    {
        if (kinds == null) return 0;
        var adder = _adder ??= new GameStats();
        adder._clutchStatsByType = kinds;
        return adder.GetSuccessfulClutches();
    }

    private static int ClutchAttempts(Il2CppSystem.Collections.Generic.Dictionary<int, ClutchStats>? kinds)
    {
        var count = 0;
        if (kinds != null) foreach (var kind in kinds) count += kind.Value.Attempts;
        return count;
    }

    private static int AwpKills(WeaponStatsContainer? weapons) =>
        weapons?._data is { } kinds && kinds.TryGetValue(WeaponType.AWP, out var awp) && awp != null ? awp.Kills : 0;

    // What an average player does each round, measured in the game. Matches the player watches are played out in full, and come out differently.
    private readonly record struct Average(double Kills, double Deaths, double Assists, double Damage, double Kast, double Opening, double Multi, double Clutch);
    private static readonly Average Skipped = new(0.59, 0.59, 0.125, 76, 0.667, 0.10, 0.123, 0.005);
    private static readonly Average Watched = new(0.69, 0.69, 0.29, 75.5, 0.715, 0.10, 0.165, 0.01);

    internal PlayerStats Rated(bool watched)
    {
        var usual = watched ? Watched : Skipped;
        // Per round, times rounds. Each part is how far the player is above or below the average.
        var rounds = Rounds;
        double Part(double weight, int count, double average) => weight * (count / average - rounds);
        return this with
        {
            // The last factor sets how far apart players are, so that a season looks like HLTV's: around 1.30 for the best.
            Score = Rounds + 0.85 * (Part(0.40, Kills, usual.Kills) + Part(-0.357, Deaths, usual.Deaths) + Part(0.518, KastRounds, usual.Kast) + Part(0.24, Damage, usual.Damage)
                + Part(0.10, MultiKillRounds, usual.Multi) + Part(0.07, OpeningKills, usual.Opening) + Part(0.015, Assists, usual.Assists) + Part(0.007, ClutchesWon, usual.Clutch)),
        };
    }
}
