using System;
using System.Collections.Generic;
using System.Linq;

namespace QualityLib;

/// <summary>Player ratings that can be compared with HLTV's, for a map, a tournament or a season.</summary>
public static class Ratings
{
    /// <summary>Show these ratings on the game's own pages, and pick MVPs and the yearly top 20 with them. Morale and prices keep using the game's own.</summary>
    public static bool OnGamePages
    {
        get => _onGamePages;
        set
        {
            if (value) Plugin.Need(Mark("the HLTV-style rating"), typeof(MapRatingPatch), typeof(StoredRatingPatch), typeof(MapHistoryPatch), typeof(PlayerPagePatch), typeof(TournamentHistoryPatch), typeof(ComparisonPatch),
                typeof(TournamentRatingPatch), typeof(YearRatingPatch), typeof(PlayerListPatch), typeof(PlayerRowPatch), typeof(PlayerSortPatch),
                typeof(SquadSeasonPatch), typeof(SquadRatingPatch));
            _onGamePages = value;
        }
    }
    private static bool _onGamePages;

    static Ratings()
    {
        // Only careers in which someone asks for ratings need this.
        GameEvents.CareerOpened += WatchedMaps.CatchUp;
        GameEvents.MatchFinished += WatchedMaps.Add;
        DayAdvance.After(Plugin.Id, WatchedMaps.LookBack);
    }

    /// <summary>What every player did in the tournaments of a period, added up. Counts tournaments that ended in it or were still going at its end.</summary>
    /// <param name="counts">Which tournaments to count, such as <c>t => t.Tier is TournamentType.Major or TournamentType.T1</c>. Null counts all.</param>
    public static Dictionary<string, PlayerStats> InTournaments(DateTime from, DateTime to, Func<DataTournament, bool>? counts = null)
    {
        var players = new Dictionary<string, PlayerStats>();
        foreach (var tournament in Tournaments(from, to))
        {
            if (counts?.Invoke(tournament) == false) continue;
            foreach (var (id, stats) in Tournament.Of(tournament)) players[id] = players.GetValueOrDefault(id) + stats;
        }
        return players;
    }

    /// <summary>What one player did in the tournaments of a period. Much quicker than asking for everyone.</summary>
    public static PlayerStats InTournaments(DataPlayer player, DateTime from, DateTime to, Func<DataTournament, bool>? counts = null) =>
        SumOf(player.Id, Tournaments(from, to), counts);

    /// <summary>
    /// What every player did in the matches of the last days, added up: those of today and of this many days before it. Leaves out qualifiers and
    /// scrims. Null while the matches are still being read. Panels on Home and a <see cref="ModPage"/> are drawn again once they are there.
    /// </summary>
    public static IReadOnlyDictionary<string, PlayerStats>? InLastDays(int days) => RecentMatches.Of(days);

    internal static PlayerStats SumOf(string id, IEnumerable<DataTournament> tournaments, Func<DataTournament, bool>? counts = null)
    {
        var sum = default(PlayerStats);
        foreach (var tournament in tournaments)
            if (counts?.Invoke(tournament) != false && tournament.PlayersStats.TryGetValue(id, out var part) && part.Stats is { } total) sum += PlayerStats.Of(total, id);
        return sum;
    }

    /// <summary>What everyone did in one tournament. A class of its own, so that forgetting it doesn't start what only careers with ratings need.</summary>
    internal static class Tournament
    {
        // Finished tournaments don't change any more, and adding one up takes a few milliseconds. Those of past years are hardly asked for again.
        private static readonly Dictionary<string, Dictionary<string, PlayerStats>> Finished = new();
        private static (int Career, int Watched, int Year) _finishedFor;

        internal static Dictionary<string, PlayerStats> Of(DataTournament tournament)
        {
            var now = (GameEvents.Career, WatchedMaps.Version, Seasons.ThisYear);
            if (_finishedFor != now) { Finished.Clear(); _finishedFor = now; }
            if (Finished.TryGetValue(tournament.Id, out var players)) return players;
            players = new();
            foreach (var player in tournament.PlayersStats)
                if (player.Value?.Stats is { } total) players[player.Key] = PlayerStats.Of(total, player.Key);
            if (tournament.State == TournamentState.Finished) Finished[tournament.Id] = players;
            return players;
        }

        internal static void Forget() => Finished.Clear();
    }

    // The game files tournaments under the day they end, and none takes longer than this.
    private const int Longest = 45;

    /// <summary>Tournaments that ended in this period, or were being played at the end of it.</summary>
    internal static IEnumerable<DataTournament> Tournaments(DateTime from, DateTime to) =>
        DataTournaments.GetByDateRange(new(from.Ticks), new(to.AddDays(Longest).Ticks), null).Snapshot().Where(t => t.DateQualification.Ticks <= to.Ticks);

    /// <summary>Whether <see cref="Tournaments"/> has this one in a period with this end, if it didn't end before the period.</summary>
    internal static bool HadBegun(DataTournament tournament, DateTime to) =>
        tournament.DateQualification.Ticks <= to.Ticks && tournament.DateEnd.Ticks <= to.AddDays(Longest).Ticks;
}
