using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace QualityLib;

/// <summary>What a player did in one year, in every tournament and in the big ones only, and the teams they played for.</summary>
public sealed record PlayerSeason(int Year, PlayerStats All, PlayerStats Big, IReadOnlyList<string> Teams);

/// <summary>
/// Every year of a career. The game keeps old tournaments on disk and takes about half a second to open a year, so a summary of each finished
/// year is made once and kept next to the save.
/// </summary>
public static class Seasons
{
    /// <summary>Whether a tournament counts as a big one: tier 1 and Majors.</summary>
    public static bool IsBig(DataTournament tournament) => tournament.Tier is TournamentType.Major or TournamentType.T1;

    /// <summary>Raised when another past year has been read, after someone asked for it.</summary>
    internal static event Action? Read;

    /// <summary>The years that have been read, newest first. Years still missing are read one at a time, a frame apart.</summary>
    public static IReadOnlyList<int> Years
    {
        get
        {
            _wanted = true;
            return SeasonArchive.Now.Years.Where(y => y.Value.Players.Count > 0).Select(y => y.Key).Append(ThisYear).OrderByDescending(y => y).ToList();
        }
    }

    /// <summary>True once every past year of this career has been read.</summary>
    public static bool AllRead => SeasonArchive.Now is { First: not 0 } kept && Enumerable.Range(kept.First, Math.Max(0, ThisYear - kept.First)).All(kept.Years.ContainsKey);

    public static int ThisYear => GlobalValues.CurrentDate.Year;

    /// <summary>One player's season, or null if they played no tournament that year.</summary>
    public static PlayerSeason? Of(string playerId, int year)
    {
        if (year == ThisYear) return Current().GetValueOrDefault(playerId);
        if (!SeasonArchive.Now.Years.TryGetValue(year, out var kept)) { _wanted = true; return null; }
        return kept.Players.TryGetValue(playerId, out var line) ? kept.Unpack(year, line) : null;
    }

    /// <summary>Every season of a player that has been read, newest first.</summary>
    public static IReadOnlyList<PlayerSeason> Of(string playerId) => Years.Select(y => Of(playerId, y)).Where(s => s != null).ToList()!;

    private static (long Day, int Career, int Changes) _currentFor;
    private static Dictionary<string, PlayerSeason> _current = new();

    private static Dictionary<string, PlayerSeason> Current()
    {
        var now = (GlobalValues.CurrentDate.Ticks, GameEvents.Career, GameEvents.Changes);
        if (now != _currentFor) (_currentFor, _current) = (now, Build(ThisYear));
        return _current;
    }

    private static Dictionary<string, PlayerSeason> Build(int year)
    {
        var players = new Dictionary<string, (PlayerStats All, PlayerStats Big, List<string> Teams)>();
        foreach (var tournament in Ratings.Tournaments(new(year, 1, 1), year == ThisYear ? new(GlobalValues.CurrentDate.Ticks) : new(year, 12, 31)).OrderBy(t => t.DateEnd.Ticks))
        {
            var big = IsBig(tournament);
            foreach (var player in tournament.PlayersStats)
            {
                if (player.Value?.Stats is not { MapPlayed: > 0 } total) continue;
                var stats = PlayerStats.Of(total, player.Key);
                var sum = players.GetValueOrDefault(player.Key);
                var teams = sum.Teams ?? new();
                if (!string.IsNullOrEmpty(player.Value.TeamId) && !teams.Contains(player.Value.TeamId)) teams.Add(player.Value.TeamId);
                players[player.Key] = (sum.All + stats, big ? sum.Big + stats : sum.Big, teams);
            }
        }
        return players.ToDictionary(p => p.Key, p => new PlayerSeason(year, p.Value.All, p.Value.Big, p.Value.Teams));
    }

    private static bool _wanted;
    private static int _wantedIn = -1;

    /// <summary>Reads one missing year. Called every frame, and does nothing unless a page has asked for past years.</summary>
    internal static void Tick()
    {
        if (!GameEvents.IsCareerOpen) return;
        if (_wantedIn != GameEvents.Career) (_wantedIn, _wanted) = (GameEvents.Career, false);
        if (!_wanted || CalendarController.Instance is not { IsDayInProgress: false }) return;
        var kept = SeasonArchive.Now;
        var year = ThisYear - 1;
        while (kept.Years.ContainsKey(year) && year != kept.First) year--;
        // Also when last year was the first: it can have been asked for while it was still going on.
        if (kept.First != 0 && (year < kept.First || kept.Years.ContainsKey(year))) { _wanted = false; return; }

        var tournaments = Ratings.Tournaments(new(year, 1, 1), new(year, 12, 31)).Where(t => t.PlayersStats.Count > 0).ToList();
        // Careers have no tournaments from before their first year.
        if (tournaments.Count == 0) (kept.First, _wanted) = (year + 1, false);
        else kept.Add(year, Build(year), RankingArchive.Of(year, tournaments));
        SeasonArchive.Changed();
        Read?.Invoke();
    }
}

/// <summary>The file with the summaries. It is only written when something in it is new.</summary>
internal sealed class SeasonArchive : CareerFile
{
    public sealed class Year
    {
        // Short on purpose, as there are about 900 players and 300 teams a year.
        public List<string> Teams = new();
        public Dictionary<string, string> Players = new();
        /// <summary>By team: points at the end of each month, with nothing for months that aren't known.</summary>
        public Dictionary<string, string> Points = new();

        internal PlayerSeason Unpack(int year, string line)
        {
            var parts = line.Split('|');
            return new(year, PlayerStats.Unpack(parts[0]), PlayerStats.Unpack(parts[1]), parts[2] == "" ? Array.Empty<string>() : parts[2].Split(',').Select(i => Teams[int.Parse(i, CultureInfo.InvariantCulture)]).ToList());
        }
    }

    public sealed class Finish
    {
        public string Name = "", Logo = "";
        public int Tier;
        public DateTime End;
        public Dictionary<string, int> Places = new();
    }

    public sealed class Kept
    {
        /// <summary>The career's first year, once it is known.</summary>
        public int First;
        /// <summary>What a team's trophy board shows of each tournament from a finished year, by its id.</summary>
        public Dictionary<string, Finish> Finishes = new();
        public Dictionary<int, Year> Years = new();

        /// <summary>After an older save is put back, years can still have to happen, and they won't go the same way.</summary>
        internal void Forget(int from)
        {
            foreach (var year in Years.Keys.Where(y => y >= from).ToList()) Years.Remove(year);
            foreach (var id in Finishes.Where(f => f.Value.End.Year >= from).Select(f => f.Key).ToList()) Finishes.Remove(id);
            if (First >= from) First = 0;
        }

        internal void Add(int year, Dictionary<string, PlayerSeason> players, Dictionary<string, string> points)
        {
            var kept = Years[year] = new() { Points = points };
            foreach (var (id, season) in players)
            {
                var teams = season.Teams.Select(team =>
                {
                    if (!kept.Teams.Contains(team)) kept.Teams.Add(team);
                    return kept.Teams.IndexOf(team).ToString(CultureInfo.InvariantCulture);
                });
                kept.Players[id] = $"{season.All.Pack()}|{season.Big.Pack()}|{string.Join(",", teams)}";
            }
        }
    }

    private static readonly SeasonArchive Career = new();
    private Kept? _value;
    private int _career = -1;
    private bool _changed;

    private SeasonArchive() : base(Plugin.Id + ".seasons") { }

    internal static Kept Now
    {
        get
        {
            if (Career._career != GameEvents.Career)
            {
                (Career._value, Career._career, Career._changed) = (Career.Read<Kept>() ?? new(), GameEvents.Career, false);
                Career._value.Forget(Seasons.ThisYear);
            }
            return Career._value!;
        }
    }

    internal static void Changed() => Career._changed = true;

    // Kept as changed until the next career is opened, in case a save fails.
    private protected override byte[]? Bytes => _changed && _career == GameEvents.Career ? JsonSerializer.SerializeToUtf8Bytes(_value, Format) : null;
}

/// <summary>
/// Finds out where teams stood in a past year. The game forgets a team's points after a year, but a tournament remembers what each team had
/// when it entered, so older years are put together from those.
/// </summary>
internal static class RankingArchive
{
    internal static Dictionary<string, string> Of(int year, List<DataTournament> tournaments)
    {
        var points = new Dictionary<string, int[]>();
        int[] Months(string team) => points.TryGetValue(team, out var months) ? months : points[team] = new int[12];
        foreach (var tournament in tournaments.OrderBy(t => t.DateStart.Ticks))
            foreach (var entry in tournament.Participants)
                if (entry.Value is { StartERS: > 0 } state && tournament.DateStart.Year == year) Months(entry.Key)[tournament.DateStart.Month - 1] = state.StartERS;

        // What the game still knows itself is better.
        var today = GlobalValues.CurrentDate;
        foreach (var team in DataTeams.ERSTable())
        {
            if (team.ERSData?.History is not { } history) continue;
            for (var ago = 1; ago < history.Count; ago++)
            {
                var month = new DateTime(today.Year, today.Month, 1).AddMonths(-ago);
                if (month.Year == year && history[history.Count - 1 - ago] > 0) Months(team.Id)[month.Month - 1] = (int)history[history.Count - 1 - ago];
            }
        }
        return points.ToDictionary(p => p.Key, p => string.Join(",", p.Value.Select(v => v == 0 ? "" : v.ToString(CultureInfo.InvariantCulture))));
    }
}
