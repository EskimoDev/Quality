using System;
using System.Collections.Generic;
using System.Linq;

namespace QualityLib;

/// <summary>How a team did over a period, counting only tournaments, without their qualifiers.</summary>
public sealed class TeamStats
{
    private const TypeMatch Playoff = TypeMatch.QUARTER | TypeMatch.SEMI_FINAL | TypeMatch.FINAL | TypeMatch.UB_QUARTER | TypeMatch.UB_SEMI_FINAL | TypeMatch.UB_FINAL
        | TypeMatch.UB_GRAND_FINAL | TypeMatch.LB_ROUND_1 | TypeMatch.LB_QUARTER | TypeMatch.LB_SEMI_FINAL | TypeMatch.LB_FINAL;

    private readonly Dictionary<MapType, (int Played, int Won)> _maps = new();

    public int Tournaments { get; private set; }

    /// <summary>Tournaments in which they played at least one match after the groups.</summary>
    public int Playoffs { get; private set; }
    public int Titles { get; private set; }

    /// <summary>Maps played and won on each map, most played first.</summary>
    public IReadOnlyList<(MapType Map, int Played, int Won)> Maps => _maps.Select(m => (m.Key, m.Value.Played, m.Value.Won)).OrderByDescending(m => m.Played).ToList();
    public int MapsPlayed => _maps.Values.Sum(m => m.Played);
    public int MapsWon => _maps.Values.Sum(m => m.Won);

    /// <param name="counts">Which tournaments to count, or null for all.</param>
    public static TeamStats InTournaments(string teamId, DateTime from, DateTime to, Func<DataTournament, bool>? counts = null)
    {
        var stats = new TeamStats();
        foreach (var tournament in Ratings.Tournaments(from, to))
        {
            if (counts?.Invoke(tournament) == false || !tournament.TeamsStats.TryGetValue(teamId, out var part) || part.Stats is not { MapPlayed: > 0 } total) continue;
            stats.Tournaments++;
            if (part.IsDone && part.Place == 1) stats.Titles++;
            foreach (var id in tournament.MatchIdList)
                if (MatchStorage.Get(id) is { } match && (match.Type & Playoff) != 0 && (match.Team1Id == teamId || match.Team2Id == teamId)) { stats.Playoffs++; break; }
            foreach (var map in total._mapStatistics)
            {
                var (played, won) = stats._maps.GetValueOrDefault(map.Key);
                stats._maps[map.Key] = (played + map.Value.OverallStats.Played, won + map.Value.OverallStats.GetStat(ResultType.Win));
            }
        }
        return stats;
    }
}
