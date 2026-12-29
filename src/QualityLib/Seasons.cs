using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace QualityLib;

/// <summary>What a player did in one year, in every tournament and in the big ones only, and the teams they played for.</summary>
public sealed record PlayerSeason(int Year, PlayerStats All, PlayerStats Big, IReadOnlyList<string> Teams);

/// <summary>A player's in-career prize shares by tournament end year, in dollars. Null means that coverage is missing or incomplete.</summary>
public sealed record PlayerPrizeMoney(IReadOnlyDictionary<int, decimal?> Years, decimal? Total, bool IsReading);

/// <summary>
/// Every year of a career. The game keeps old tournaments on disk and takes about half a second to open a year, so a summary of each finished
/// year is made once, a little in every frame, and kept next to the save.
/// </summary>
public static class Seasons
{
    static Seasons() => GameEvents.TournamentFinished += Finished;

    /// <summary>Whether a tournament counts as a big one: tier 1 and Majors.</summary>
    public static bool IsBig(DataTournament tournament) => tournament.Tier is TournamentType.Major or TournamentType.T1;

    /// <summary>Raised when another past year has been read or a tournament finishes.</summary>
    internal static event Action? Read;

    /// <summary>The years that have been read, newest first. Years still missing are read one at a time, a little in every frame.</summary>
    public static IReadOnlyList<int> Years
    {
        get
        {
            Want();
            return SeasonArchive.Now.Years.Where(y => y.Value.Players.Count > 0).Select(y => y.Key).Append(ThisYear).OrderByDescending(y => y).ToList();
        }
    }

    /// <summary>True once every past year of this career has been read.</summary>
    public static bool AllRead => SeasonArchive.Now is { First: not 0 } kept && Enumerable.Range(kept.First, Math.Max(0, ThisYear - kept.First)).All(kept.Years.ContainsKey);

    /// <summary>
    /// True while something a page has asked for is still being read. Ask after getting your numbers. A <see cref="ModPage"/> is drawn again
    /// each time another year is there.
    /// </summary>
    public static bool IsReading => GameEvents.IsCareerOpen && _wantedIn == GameEvents.Career && _wanted && Next() != null;

    public static int ThisYear => GlobalValues.CurrentDate.Year;

    /// <summary>A tournament name already kept by Quality or in the game's trophy records, or empty. Never reads a past year.</summary>
    public static string KnownTournamentName(string? tournamentId, string teamId)
    {
        if (string.IsNullOrEmpty(tournamentId)) return "";
        if (SeasonArchive.Now.Finishes.TryGetValue(tournamentId, out var finish) && !string.IsNullOrEmpty(finish.Name)) return finish.Name;
        if (DataTournaments.Instance?._pastHistoryRows is { } rows && rows.TryGetValue(tournamentId, out var row)
            && !string.IsNullOrEmpty(row?.Name)) return row!.Name;
        if (TeamStatsDatabase.Get(teamId)?._careerHonours is { } honours)
            foreach (var honour in honours)
                if (honour?.TournamentId == tournamentId && !string.IsNullOrEmpty(honour.TournamentName)) return honour.TournamentName;
        return "";
    }

    /// <summary>One player's season, or null if they played no tournament that year.</summary>
    public static PlayerSeason? Of(string playerId, int year)
    {
        if (year == ThisYear) return Current().GetValueOrDefault(playerId);
        if (!SeasonArchive.Now.Years.TryGetValue(year, out var kept)) { Want(from: year); return null; }
        return kept.Players.TryGetValue(playerId, out var line) ? kept.Unpack(year, line) : null;
    }

    /// <summary>Every season of a player that has been read, newest first.</summary>
    public static IReadOnlyList<PlayerSeason> Of(string playerId) => Years.Select(y => Of(playerId, y)).Where(s => s != null).ToList()!;

    /// <summary>
    /// This player's prize shares since the career began. Asks the season reader for missing years. A mod page is drawn again when they arrive.
    /// </summary>
    public static PlayerPrizeMoney PrizeMoneyOf(string playerId)
    {
        var first = GlobalValues.StartGameDate.Year;
        var last = ThisYear;
        Want(from: first, prizes: true);
        var kept = SeasonArchive.Now;
        var years = new Dictionary<int, decimal?>();
        var reading = false;
        Current();
        for (var year = first; year <= last; year++)
        {
            var prizes = year == last ? _currentPrizes : kept.Years.GetValueOrDefault(year)?.Prizes;
            years[year] = prizes?.Of(playerId);
            reading |= prizes == null && year < last && !_failed;
        }
        return new(years, years.Values.All(amount => amount.HasValue) ? years.Values.Sum() : null, reading);
    }

    private static (SeasonArchive.Year? Kept, Dictionary<string, PlayerSeason> Players) _past = (null, new());

    /// <summary>Identifies a finished year's totals for caching. Null while reading or for the changing current year.</summary>
    public static int? Revision(int year) => year < ThisYear ? SeasonArchive.Now.Years.GetValueOrDefault(year)?.Revision : null;

    /// <summary>The seasons of everyone who played in a year, by player id, to compare someone with. Empty until that year has been read.</summary>
    public static IReadOnlyDictionary<string, PlayerSeason> In(int year)
    {
        if (year == ThisYear) return Current();
        if (!SeasonArchive.Now.Years.TryGetValue(year, out var kept)) { Want(from: year); return new Dictionary<string, PlayerSeason>(); }
        if (_past.Kept != kept) _past = (kept, kept.Players.ToDictionary(p => p.Key, p => kept.Unpack(year, p.Value)));
        return _past.Players;
    }

    private static (long Day, int Career, int Changes, int Watched) _currentFor;
    private static Dictionary<string, PlayerSeason> _current = new();
    private static List<SeasonArchive.Fourth> _currentFourths = new();
    private static SeasonArchive.Prizes _currentPrizes = new();

    internal static void Forget() => (_past, _currentFor, _current, _currentFourths, _currentPrizes) = ((null, new()), default, new(), new(), new());

    internal static IEnumerable<DataTournament> CurrentTournaments()
    {
        var today = GlobalValues.CurrentDate;
        var first = new DateTime(today.Year, 1, 1);
        return DataTournaments.GetByDateRange(new(first.Ticks), new(first.AddYears(1).AddTicks(-1).Ticks), null).Snapshot()
            .Where(t => t.DateEnd.Year == today.Year && (t.State == TournamentState.Finished || t.DateQualification.Ticks <= today.Ticks));
    }

    private static Dictionary<string, PlayerSeason> Current()
    {
        var now = ModPages.Now;
        if (now != _currentFor)
        {
            try
            {
                var (players, fourths) = (new Sums(), new List<SeasonArchive.Fourth>());
                foreach (var tournament in CurrentTournaments().OrderBy(t => t.DateEnd.Ticks))
                {
                    players.Add(tournament);
                    if (tournament.PlayersStats is { Count: > 0 } && SeasonArchive.Fourth.Of(tournament) is { } fourth) fourths.Add(fourth);
                }
                (_currentFor, _current, _currentFourths, _currentPrizes) = (now, players.Of(ThisYear), fourths, players.Prizes);
            }
            catch (Exception e)
            {
                (_currentFor, _current, _currentFourths, _currentPrizes) = (now, new(), new(), new() { Missing = true });
                Plugin.Logger.LogError($"The current season could not be read: {e}");
            }
        }
        return _current;
    }

    /// <summary>The tournaments a player finished fourth in. Empty until that year has been read.</summary>
    internal static IEnumerable<SeasonArchive.Fourth> FourthsOf(string playerId, int year)
    {
        List<SeasonArchive.Fourth>? all;
        if (year == ThisYear) { Current(); all = _currentFourths; }
        else all = SeasonArchive.Now.Years.GetValueOrDefault(year)?.Fourths;
        if (all == null) { Want(fourths: true, from: year); return Array.Empty<SeasonArchive.Fourth>(); }
        return all.Where(f => f.Players.Contains(playerId));
    }

    /// <summary>Adds up what every player did, one tournament at a time.</summary>
    private sealed class Sums
    {
        private readonly Dictionary<string, (PlayerStats All, PlayerStats Big, List<string> Teams)> _players = new();
        internal readonly SeasonArchive.Prizes Prizes = new();

        internal void Add(DataTournament tournament, bool keepStats = true)
        {
            var prizes = Prizes.For(tournament);
            if (!keepStats && prizes.Count == 0) return;
            var big = IsBig(tournament);
            if (tournament.PlayersStats is not { } parts)
            {
                Prizes.Missing |= prizes.Count > 0;
                return;
            }
            foreach (var player in parts)
            {
                // A team that forfeited everything has records without maps: its prize is nobody's share, not missing data.
                if (player.Value?.TeamId is { } entered && prizes.TryGetValue(entered, out var paid)) prizes[entered] = (paid.Money, true);
                if (player.Value?.Stats is not { MapPlayed: > 0 } total) continue;
                var teamId = player.Value.TeamId;
                if (string.IsNullOrEmpty(teamId)) Prizes.Missing |= prizes.Count > 0;
                else if (prizes.TryGetValue(teamId, out var prize)) Prizes.Fifths[player.Key] = Prizes.Fifths.GetValueOrDefault(player.Key) + prize.Money;

                if (!keepStats) continue;
                var stats = PlayerStats.Of(total, player.Key);
                var sum = _players.GetValueOrDefault(player.Key);
                var teams = sum.Teams ?? new();
                if (!string.IsNullOrEmpty(teamId))
                {
                    teams.Remove(teamId);
                    teams.Add(teamId);
                }
                _players[player.Key] = (sum.All + stats, big ? sum.Big + stats : sum.Big, teams);
            }
            Prizes.Missing |= prizes.Values.Any(prize => !prize.HasPlayers);
        }

        internal Dictionary<string, PlayerSeason> Of(int year) => _players.ToDictionary(p => p.Key, p => new PlayerSeason(year, p.Value.All, p.Value.Big, p.Value.Teams));
    }

    private static bool _wanted, _lineUpsWanted, _fourthsWanted, _prizesWanted, _failed;
    private static int _wantedIn = -1;
    private static int _from = int.MaxValue; // The oldest year anyone has asked for.
    private static IEnumerator<bool>? _reading;
    private static int _readingYear;
    private static int _rest;

    // Tournaments that had begun in this year and ended early in the next. They are found while that one is open.
    private static (int Year, List<DataTournament> Tournaments) _late;

    /// <summary>Asks for the years that are missing.</summary>
    /// <param name="lineUps">Also for the line-ups in years that were read before those were kept.</param>
    /// <param name="fourths">The same for fourth places.</param>
    /// <param name="from">The oldest year that is needed. Opening a year holds up the game for a moment, so don't ask for all of them without a page that says so.</param>
    /// <param name="prizes">The same for prize shares.</param>
    internal static void Want(bool lineUps = false, bool fourths = false, int from = 0, bool prizes = false)
    {
        ForgetOtherCareer();
        if (_failed) return;
        _wanted = true;
        _from = Math.Min(_from, from);
        _lineUpsWanted |= lineUps;
        _fourthsWanted |= fourths;
        _prizesWanted |= prizes;
    }

    private static void ForgetOtherCareer()
    {
        if (_wantedIn == GameEvents.Career) return;
        (_wantedIn, _wanted, _from, _lineUpsWanted, _fourthsWanted, _prizesWanted, _failed, _reading, _late) =
            (GameEvents.Career, false, int.MaxValue, false, false, false, false, null, default);
    }

    private static void Finished(DataTournament tournament)
    {
        var year = tournament.DateEnd.Year;
        if (year == ThisYear) _currentFor = default;
        else
        {
            // A past year's end date can pass before the game finishes the event.
            if (_readingYear == year) _reading = null;
            if (SeasonArchive.Now.Years.GetValueOrDefault(year) is { Prizes: { } } kept)
            {
                kept.Prizes = null;
                SeasonArchive.Changed();
            }
        }
        Read?.Invoke();
    }

    /// <summary>Watched maps were found that change ratings since this year, so those years are read again when a page asks for them.</summary>
    internal static void ReadAgain(int from)
    {
        _reading = null; // It can have added up a part of its year already.
        SeasonArchive.Now.ForgetYears(from);
        SeasonArchive.Changed();
    }

    /// <summary>The next year to read, or null if there is nothing left. Before the first year is known, it is found by reading one too many.</summary>
    private static int? Next()
    {
        var kept = SeasonArchive.Now;
        var first = _prizesWanted ? Math.Min(kept.First, GlobalValues.StartGameDate.Year) : kept.First;
        for (var year = ThisYear - 1; year >= _from && year >= first; year--)
            if (!kept.Years.TryGetValue(year, out var known) || _lineUpsWanted && known.LineUps == null || _fourthsWanted && known.Fourths == null
                || _prizesWanted && year >= GlobalValues.StartGameDate.Year && known.Prizes == null) return year;
        return null;
    }

    /// <summary>Reads on for a few milliseconds. Called every frame, and does nothing unless a page has asked for past years.</summary>
    internal static void Tick()
    {
        const int budget = 4, rest = 10;
        ForgetOtherCareer();
        if (!GameEvents.IsCareerOpen || !_wanted || CalendarController.Instance is not { IsDayInProgress: false }) return;
        if (_reading == null)
        {
            if (Next() is not { } year) { (_wanted, _from, _lineUpsWanted, _fourthsWanted, _prizesWanted, _late) = (false, int.MaxValue, false, false, false, default); return; }
            if (++_rest < rest) return; // Opening the next year holds up a frame, so the game gets a few to itself first.
            (_rest, _reading, _readingYear) = (0, ReadYear(year), year);
        }
        try
        {
            var watch = Stopwatch.StartNew();
            while (_reading.MoveNext()) if (watch.ElapsedMilliseconds >= budget) return;
            _reading = null;
        }
        catch (Exception e)
        {
            // It would fail again in the next frame. Another try waits until the career is opened again.
            (_reading, _wanted, _late, _failed) = (null, false, default, true);
            Plugin.Logger.LogError($"A past year could not be read: {e}");
        }
        SeasonArchive.Changed();
        Read?.Invoke();
    }

    /// <summary>
    /// Opens a finished year and goes through it one tournament at a time. The game keeps only one past year open, so everything is taken from
    /// it at once. Nothing is kept until the year is complete.
    /// </summary>
    private static IEnumerator<bool> ReadYear(int year)
    {
        var kept = SeasonArchive.Now;
        DateTime first = new(year, 1, 1), last = new(year, 12, 31);
        var known = kept.Years.GetValueOrDefault(year);
        var late = new List<DataTournament>();
        if (known == null)
        {
            late = _late.Year == year ? _late.Tournaments : Ratings.Tournaments(last.AddDays(1), last).ToList();
            yield return true;
        }
        var ended = DataTournaments.GetByDateRange(new(first.Ticks), new(last.AddDays(1).AddTicks(-1).Ticks), null).Snapshot();
        _late = (year - 1, ended.Where(t => Ratings.HadBegun(t, first.AddDays(-1))).ToList());
        yield return true;

        var tournaments = ended.Concat(late).OrderBy(t => t.DateEnd.Ticks).ToList();
        if (known == null && year < GlobalValues.StartGameDate.Year && !tournaments.Any(t => t.PlayersStats is { Count: > 0 }))
        {
            // Careers have no tournaments from before their first year.
            kept.First = year + 1;
            yield break;
        }

        var players = known?.Prizes == null ? new Sums() : null;
        if (players != null && ended.Count == 0 && (known?.Players.Count > 0 || kept.Finishes.Values.Any(f => f.End.Year == year)))
            players.Prizes.Missing = true;
        var lineUps = known?.LineUps == null ? new LineUpArchive() : null;
        var fourths = known?.Fourths == null ? new List<SeasonArchive.Fourth>() : null;
        foreach (var tournament in tournaments)
        {
            if (tournament.DateEnd.Year == year)
            {
                players?.Add(tournament, keepStats: known == null);
                if (tournament.PlayersStats is { Count: > 0 })
                {
                    lineUps?.Add(tournament);
                    if (fourths != null && SeasonArchive.Fourth.Of(tournament) is { } fourth) fourths.Add(fourth);
                }
            }
            yield return true;
        }
        if (known == null)
        {
            var points = new RankingArchive(year);
            foreach (var tournament in tournaments.OrderBy(t => t.DateStart.Ticks))
            {
                if (tournament.PlayersStats is { Count: > 0 }) points.Add(tournament);
                yield return true;
            }
            known = kept.Add(year, players!.Of(year), points.Pack());
        }
        lineUps?.Pack(known);
        known.Fourths ??= fourths;
        known.Prizes ??= players?.Prizes;
    }
}

/// <summary>The file with the summaries. It is only written when something in it is new.</summary>
internal sealed class SeasonArchive : CareerFile
{
    public sealed class Year
    {
        private static int _next;
        internal readonly int Revision = ++_next;
        // Short on purpose, as there are about 900 players and 300 teams a year.
        public List<string> Teams = new();
        public Dictionary<string, string> Players = new();
        /// <summary>By team: points at the end of each month, with nothing for months that aren't known.</summary>
        public Dictionary<string, string> Points = new();
        /// <summary>The players in <see cref="LineUps"/>.</summary>
        public List<string> People = new();
        /// <summary>By team: who played in each month, as places in <see cref="People"/>. Null for a year that was read before these were kept.</summary>
        public Dictionary<string, string>? LineUps;
        /// <summary>Null for a year that was read before these were kept.</summary>
        public List<Fourth>? Fourths;
        /// <summary>Null for a year that was read before prize shares were kept.</summary>
        public Prizes? Prizes;

        internal PlayerSeason Unpack(int year, string line)
        {
            var parts = line.Split('|');
            return new(year, PlayerStats.Unpack(parts[0]), PlayerStats.Unpack(parts[1]), parts[2] == "" ? Array.Empty<string>() : parts[2].Split(',').Select(i => Teams[int.Parse(i, CultureInfo.InvariantCulture)]).ToList());
        }
    }

    public sealed class Prizes
    {
        // Five times the dollar amount, so all fifths survive until the UI formats a total.
        public Dictionary<string, long> Fifths = new();
        public bool Missing;
        public bool Unsettled;

        internal decimal? Of(string playerId) => Missing ? null : Fifths.GetValueOrDefault(playerId) / 5m;

        internal Dictionary<string, (long Money, bool HasPlayers)> For(DataTournament tournament)
        {
            var prizes = new Dictionary<string, (long Money, bool HasPlayers)>();
            if (tournament.State != TournamentState.Finished)
            {
                Unsettled = true;
                return prizes;
            }
            if (tournament.FinalList is not { Count: > 0 } finals)
            {
                Missing |= tournament.PrizeFund > 0;
                return prizes;
            }
            foreach (var row in finals)
            {
                if (row is not { Money: > 0 }) continue;
                if (string.IsNullOrEmpty(row.TeamId)) Missing = true;
                else prizes[row.TeamId] = (prizes.GetValueOrDefault(row.TeamId).Money + row.Money, false);
            }
            return prizes;
        }
    }

    /// <summary>Who finished fourth in a tournament. The game remembers first to third places for a player's whole career, but not this one.</summary>
    public sealed class Fourth
    {
        public string Name = "", Logo = "";
        public int Tier;
        public List<string> Players = new();

        /// <summary>Null if it isn't over, or too small to count.</summary>
        internal static Fourth? Of(DataTournament tournament)
        {
            if (tournament.State != TournamentState.Finished || !Honours.Counts(tournament.Tier)) return null;
            var fourth = new Fourth { Name = tournament.Name ?? "", Logo = tournament.LogoKey ?? "", Tier = (int)tournament.Tier };
            foreach (var player in tournament.PlayersStats)
                if (player.Value?.Place == 4) fourth.Players.Add(player.Key);
            return fourth.Players.Count == 0 ? null : fourth;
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
        public int StatsVersion;
        /// <summary>The career's first year, once it is known.</summary>
        public int First;
        /// <summary>What a team's trophy board shows of each tournament from a finished year, by its id.</summary>
        public Dictionary<string, Finish> Finishes = new();
        public Dictionary<int, Year> Years = new();

        /// <summary>After an older save is put back, years can still have to happen, and they won't go the same way.</summary>
        internal void Forget(int from)
        {
            ForgetYears(from);
            foreach (var id in Finishes.Where(f => f.Value.End.Year >= from).Select(f => f.Key).ToList()) Finishes.Remove(id);
            if (First >= from) First = 0;
        }

        internal void ForgetYears(int from)
        {
            foreach (var year in Years.Keys.Where(y => y >= from).ToList()) Years.Remove(year);
        }

        internal Year Add(int year, Dictionary<string, PlayerSeason> players, Dictionary<string, string> points)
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
            return kept;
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
                // Older totals could include a tournament that went on into the next year.
                const int statsVersion = 1;
                if (Career._value.StatsVersion != statsVersion)
                {
                    Career._value.Years.Clear();
                    Career._value.First = 0;
                    Career._value.StatsVersion = statsVersion;
                    Career._changed = true;
                }
                Career._value.Forget(Seasons.ThisYear);
                // An event that was still running could have finished with Quality disabled, and a gap may have been temporary.
                foreach (var year in Career._value.Years.Values)
                    if (year.Prizes is { Unsettled: true } or { Missing: true }) year.Prizes = null;
            }
            return Career._value!;
        }
    }

    internal static void Changed() => Career._changed = true;

    // Kept as changed until the career is closed, in case a save fails.
    private protected override byte[]? Bytes => _changed && _career == GameEvents.Career ? JsonSerializer.SerializeToUtf8Bytes(_value, Format) : null;

    private protected override void Close() => (_value, _career, _changed) = (null, -1, false);
}

/// <summary>
/// Finds out where teams stood in a past year. The game forgets a team's points after a year, but a tournament remembers what each team had
/// when it entered, so older years are put together from those.
/// </summary>
internal sealed class RankingArchive
{
    private readonly int _year;
    private readonly Dictionary<string, int[]> _points = new();

    internal RankingArchive(int year) => _year = year;

    private int[] Months(string team) => _points.TryGetValue(team, out var months) ? months : _points[team] = new int[12];

    /// <summary>Add them in the order they started, as the last one of a month counts.</summary>
    internal void Add(DataTournament tournament)
    {
        var start = tournament.DateStart;
        if (start.Year != _year) return;
        foreach (var entry in tournament.Participants)
            if (entry.Value is { StartERS: > 0 } state) Months(entry.Key)[start.Month - 1] = state.StartERS;
    }

    internal Dictionary<string, string> Pack()
    {
        // What the game still knows itself is better.
        var today = GlobalValues.CurrentDate;
        foreach (var team in DataTeams.ERSTable())
        {
            if (team.ERSData?.History is not { } history) continue;
            for (var ago = 1; ago < history.Count; ago++)
            {
                var month = new DateTime(today.Year, today.Month, 1).AddMonths(-ago);
                if (month.Year == _year && history[history.Count - 1 - ago] > 0) Months(team.Id)[month.Month - 1] = (int)history[history.Count - 1 - ago];
            }
        }
        return _points.ToDictionary(p => p.Key, p => string.Join(",", p.Value.Select(v => v == 0 ? "" : v.ToString(CultureInfo.InvariantCulture))));
    }
}

/// <summary>Finds out who played for each team. The game keeps no old line-ups, but a tournament remembers who played in it and for whom.</summary>
internal sealed class LineUpArchive
{
    private const int Players = 5;
    private readonly Dictionary<string, List<string>[]> _months = new();

    /// <summary>The five who played the most maps, by team.</summary>
    /// <param name="team">Only this one, or null for all.</param>
    internal static Dictionary<string, List<string>> Of(DataTournament tournament, string? team = null)
    {
        var maps = new Dictionary<string, List<(string Player, int Maps)>>();
        foreach (var player in tournament.PlayersStats)
        {
            if (player.Value?.Stats is not { MapPlayed: > 0 } total || player.Value.TeamId is not { Length: > 0 } id || team != null && id != team) continue;
            if (!maps.TryGetValue(id, out var squad)) maps[id] = squad = new();
            squad.Add((player.Key, total.MapPlayed));
        }
        return maps.ToDictionary(m => m.Key, m => m.Value.OrderByDescending(p => p.Maps).Take(Players).Select(p => p.Player).ToList());
    }

    /// <summary>Add them in the order they ended, as the last one of a month counts.</summary>
    internal void Add(DataTournament tournament)
    {
        var month = tournament.DateEnd.Month - 1;
        foreach (var (team, players) in Of(tournament))
        {
            if (!_months.TryGetValue(team, out var months)) _months[team] = months = new List<string>[12];
            months[month] = players;
        }
    }

    internal void Pack(SeasonArchive.Year into)
    {
        var places = new Dictionary<string, int>();
        string Place(string player)
        {
            if (!places.TryGetValue(player, out var place)) places[player] = place = places.Count;
            return place.ToString(CultureInfo.InvariantCulture);
        }
        into.LineUps = _months.ToDictionary(m => m.Key, m => string.Join(",", m.Value.Select(players => players == null ? "" : string.Join(".", players.Select(Place)))));
        into.People = places.OrderBy(p => p.Value).Select(p => p.Key).ToList();
    }

    /// <summary>A team's line-ups in a year that was read, by month.</summary>
    internal static IEnumerable<(DateTime Month, IReadOnlyList<string> Players)> Unpack(int year, SeasonArchive.Year kept, string team)
    {
        if (kept.LineUps?.GetValueOrDefault(team) is not { } line) yield break;
        var months = line.Split(',');
        for (var i = 0; i < months.Length; i++)
            if (months[i] != "") yield return (new(year, i + 1, 1), months[i].Split('.').Select(place => kept.People[int.Parse(place, CultureInfo.InvariantCulture)]).ToList());
    }
}
