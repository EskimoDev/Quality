using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace QualityLib;

/// <summary>Kinds of tournaments. Add them up, such as <c>EventTiers.Major | EventTiers.Tier1</c>.</summary>
[Flags]
public enum EventTiers { None = 0, Major = 1, Tier1 = 2, Tier2 = 4, Tier3 = 8, Tier4 = 16, Big = Major | Tier1, All = 31 }

/// <summary>Where a tournament is played.</summary>
public enum EventPlace { Anywhere, Lan, Online }

/// <summary>Which tournaments to count. One counts if it ended in the period or was being played at the end of it. Two with the same content are the same question.</summary>
public sealed record StatsQuestion(DateTime From, DateTime To)
{
    public EventTiers Tiers { get; init; } = EventTiers.All;
    public EventPlace Place { get; init; }
}

/// <summary>What a player did in some tournaments. Add them up with <c>+</c>, the older one first.</summary>
public readonly record struct PlayerLine(PlayerStats Stats, int MapsWon, int Headshots, int MapMvps, int Events, string TeamId)
{
    /// <summary>From 0 to 1, or null without a map.</summary>
    public double? MapWinShare => Stats.Maps == 0 ? null : (double)MapsWon / Stats.Maps;

    /// <summary>The share of kills that were headshots, from 0 to 1, or null without a kill.</summary>
    public double? HeadshotShare => Stats.Kills == 0 ? null : (double)Headshots / Stats.Kills;

    /// <summary>The team they last played for in these tournaments.</summary>
    public string TeamId { get; init; } = TeamId;

    public static PlayerLine operator +(PlayerLine a, PlayerLine b) =>
        new(a.Stats + b.Stats, a.MapsWon + b.MapsWon, a.Headshots + b.Headshots, a.MapMvps + b.MapMvps, a.Events + b.Events, string.IsNullOrEmpty(b.TeamId) ? a.TeamId : b.TeamId);
}

/// <summary>What a team did in some tournaments.</summary>
public sealed class TeamLine
{
    private readonly Dictionary<MapType, Tally> _maps = new();

    public int Events { get; private set; }
    public int Titles { get; private set; }

    /// <summary>Everything its players did for it, so the rating is the average of its players.</summary>
    public PlayerStats Players { get; internal set; }

    public IReadOnlyDictionary<MapType, Tally> ByMap => _maps;
    public Tally Maps => _maps.Values.Aggregate(default(Tally), (sum, map) => sum + map);

    /// <summary>Rounds played and won on each side.</summary>
    public Tally Attack { get; private set; }
    public Tally Defence { get; private set; }
    public Tally Pistols { get; private set; }

    internal static TeamLine Of(TournamentStats part, GameStats total)
    {
        var line = new TeamLine { Events = 1, Titles = part.IsDone && part.Place == 1 ? 1 : 0 };
        foreach (var map in total._mapStatistics)
        {
            line._maps[map.Key] = Counted(map.Value.OverallStats);
            if (map.Value._statsBySide is not { } sides) continue;
            if (sides.TryGetValue(Side.T, out var attack)) line.Attack += Counted(attack);
            if (sides.TryGetValue(Side.CT, out var defence)) line.Defence += Counted(defence);
        }
        // The game adds these up once for each of the five players.
        if (total._roundPerfomanceByType is { } types && types.TryGetValue(RoundType.Pistol, out var pistols) && Counted(pistols?.WinLossTieStats) is var five)
            line.Pistols = new(five.Played / Five, five.Won / Five);
        return line;
    }

    private const int Five = 5;
    private static Tally Counted(WinLossTieStats? results) => results == null ? default : new(results.Played, results.GetStat(ResultType.Win));

    /// <summary>One tournament as short as possible, without <see cref="Players"/>, which can be added up again.</summary>
    internal string Pack() => string.Join(",", new[] { Titles, Attack.Played, Attack.Won, Defence.Played, Defence.Won, Pistols.Played, Pistols.Won }
        .Concat(_maps.SelectMany(m => new[] { (int)m.Key, m.Value.Played, m.Value.Won })).Select(n => n.ToString(CultureInfo.InvariantCulture)));

    internal static TeamLine Unpack(string packed)
    {
        var n = packed.Split(',').Select(p => int.Parse(p, CultureInfo.InvariantCulture)).ToArray();
        var line = new TeamLine { Events = 1, Titles = n[0], Attack = new(n[1], n[2]), Defence = new(n[3], n[4]), Pistols = new(n[5], n[6]) };
        for (var i = 7; i < n.Length; i += 3) line._maps[(MapType)n[i]] = new(n[i + 1], n[i + 2]);
        return line;
    }

    internal void Add(TeamLine other)
    {
        (Events, Titles, Players) = (Events + other.Events, Titles + other.Titles, Players + other.Players);
        (Attack, Defence, Pistols) = (Attack + other.Attack, Defence + other.Defence, Pistols + other.Pistols);
        foreach (var (map, tally) in other._maps) _maps[map] = _maps.GetValueOrDefault(map) + tally;
    }
}

/// <summary>One tournament of a player.</summary>
/// <param name="Place">Where their team finished, or 0 while that isn't known.</param>
public sealed record PlayerEvent(string TournamentId, string Name, string LogoKey, TournamentType Tier, bool IsLan, DateTime End, bool IsOver, int Place, bool IsMvp, PlayerLine Line);

/// <summary>Everyone who played in the tournaments of a <see cref="StatsQuestion"/>, by id, as far as they have been read.</summary>
public sealed record StatsAnswer(IReadOnlyDictionary<string, PlayerLine> Players, IReadOnlyDictionary<string, TeamLine> Teams, int Events, int Maps);

/// <summary>
/// Players and teams over any period and kind of tournament. The game adds them up for each tournament. Those sums are made once, a little in
/// every frame. Finished years are kept next to the save, and this year until the career is closed. Qualifiers and scrims aren't in them.
/// </summary>
public static class Statistics
{
    internal sealed record Summary(string Id, string Name, string LogoKey, TournamentType Tier, bool IsLan, DateTime Begin, DateTime End, bool IsOver, string MvpId)
    {
        internal Dictionary<string, (PlayerLine Line, int Place)> Players { get; } = new();
        internal Dictionary<string, TeamLine> Teams { get; } = new();

        /// <summary>Add the teams first, as each player counts for theirs.</summary>
        internal void Add(string playerId, PlayerLine line, int place)
        {
            Players[playerId] = (line, place);
            if (Teams.TryGetValue(line.TeamId, out var team)) team.Players += line.Stats;
        }

        internal bool Fits(StatsQuestion question) => (TierOf(Tier) & question.Tiers) != 0
            && (question.Place == EventPlace.Anywhere || IsLan == (question.Place == EventPlace.Lan))
            && End.Date >= question.From.Date && (End.Date <= question.To.Date || Begin.Date <= question.To.Date);
    }

    /// <summary>The tournaments that ended in a year. The game opens a whole year at once.</summary>
    private sealed class Year
    {
        internal readonly Dictionary<string, Summary> Done = new();
        internal (long Day, int Changes) ListedFor;
        /// <summary>Goes through the tournaments that were listed. Null once that is done.</summary>
        internal IEnumerator<bool>? Reading;
        internal Task<List<Summary>>? Unpacking;
    }

    private const int MostKept = 12;
    private static readonly Dictionary<int, Year> Years = new();
    private static readonly HashSet<int> Wanted = new();
    private static readonly Dictionary<StatsQuestion, StatsAnswer> Answers = new();
    private static (int Career, int Watched) _for = (-1, -1);
    private static int _rest;
    private static Exception? _failed;
    private static bool _closed = true; // Whether no career was open the last time everything was forgotten.

    static Statistics() => DayAdvance.After(Plugin.Id, () =>
    {
        if (!GameEvents.IsCareerOpen) return;
        Refresh();
        KeepLastYear();
    });

    /// <summary>Raised when everything someone asked for has been read, and each time another year is complete on the way there.</summary>
    internal static event Action? Read;

    /// <summary>The kind a tournament of the game is.</summary>
    public static EventTiers TierOf(TournamentType tier) => tier switch
    {
        TournamentType.Major => EventTiers.Major, TournamentType.T1 => EventTiers.Tier1, TournamentType.T2 => EventTiers.Tier2, TournamentType.T3 => EventTiers.Tier3, _ => EventTiers.Tier4,
    };

    /// <summary>The first year this career can have tournaments in.</summary>
    public static int FirstYear => GlobalValues.StartGameDate.Year;

    /// <summary>
    /// Everyone who played in these tournaments. Past years are read the first time they are needed, so check <see cref="IsReading"/> after this and
    /// say so on your page. It is drawn again when there is more.
    /// </summary>
    public static StatsAnswer In(StatsQuestion question)
    {
        Ask(question);
        if (Answers.TryGetValue(question, out var known)) return known;
        var (players, teams, events, maps) = (new Dictionary<string, PlayerLine>(), new Dictionary<string, TeamLine>(), 0, 0);
        foreach (var summary in Fitting(question))
        {
            if (summary.Players.Count > 0) events++;
            foreach (var (id, (line, _)) in summary.Players) players[id] = players.TryGetValue(id, out var sum) ? sum + line : line;
            foreach (var (id, line) in summary.Teams)
            {
                if (!teams.TryGetValue(id, out var sum)) teams[id] = sum = new();
                sum.Add(line);
                maps += line.Maps.Played;
            }
        }
        var answer = new StatsAnswer(players, teams, events, maps / 2); // Each map was played by two teams.
        if (Answers.Count >= MostKept) Answers.Clear();
        return Answers[question] = answer;
    }

    /// <summary>The tournaments of one player that fit, newest first.</summary>
    public static IReadOnlyList<PlayerEvent> EventsOf(string playerId, StatsQuestion question)
    {
        Ask(question);
        return Fitting(question).Where(s => s.Players.ContainsKey(playerId)).Reverse()
            .Select(s => new PlayerEvent(s.Id, s.Name, s.LogoKey, s.Tier, s.IsLan, s.End, s.IsOver, s.Players[playerId].Place, s.MvpId == playerId, s.Players[playerId].Line)).ToList();
    }

    /// <summary>True while something that was asked for is still being read.</summary>
    public static bool IsReading => _failed == null && GameEvents.IsCareerOpen && Wanted.Any(year => !IsComplete(year));

    private static long Day => GlobalValues.CurrentDate.Date.Ticks;
    private static int ThisYear => GlobalValues.CurrentDate.Year;
    internal static bool IsComplete(int year) => Years.TryGetValue(year, out var known) && IsListed(year, known) && known.Reading == null;

    /// <summary>Whether nothing can have been played since the tournaments of a year were listed.</summary>
    private static bool IsListed(int year, Year known) => known.ListedFor.Day >= new DateTime(year + 1, 1, 1).Ticks || known.ListedFor == (Day, GameEvents.Changes);

    private static IEnumerable<Summary> Fitting(StatsQuestion question) =>
        Years.Where(y => y.Key >= question.From.Year).SelectMany(y => y.Value.Done.Values).Where(s => s.Fits(question)).OrderBy(s => s.End).ThenBy(s => s.Id);

    private static void Ask(StatsQuestion question)
    {
        Refresh();
        if (_failed != null) throw new InvalidOperationException("The tournaments of this career could not be read.", _failed);
        // One that is being played at the end of the period can end early in the next year.
        for (var year = Math.Max(FirstYear, question.From.Year); year <= Math.Min(question.To.AddDays(Longest).Year, ThisYear + 1); year++) Wanted.Add(year);
        // This year is open anyway, and a day adds only a few tournaments, so a page that was complete stays so.
        try { ReadOn(ThisYear, budget: 12); }
        catch (Exception e) { Fail(e); throw; }
    }

    private const int Longest = 45; // As in Ratings.

    internal static void Forget()
    {
        Years.Clear();
        Wanted.Clear();
        Answers.Clear();
        (_for, _rest, _failed, _closed) = ((GameEvents.Career, WatchedMaps.Version), 0, null, !GameEvents.IsCareerOpen);
    }

    /// <summary>Forgets the numbers of another career, or from before a watched map changed a rating. What a page still waits for in this career is read again.</summary>
    private static void Refresh()
    {
        if (_for == (GameEvents.Career, WatchedMaps.Version)) return;
        var waiting = _for.Career == GameEvents.Career ? Wanted.ToList() : new();
        Forget();
        Wanted.UnionWith(waiting);
    }

    /// <returns>Whether nothing of that year is left.</returns>
    private static bool ReadOn(int year, int budget)
    {
        if (IsComplete(year)) return true;
        if (!Years.TryGetValue(year, out var known)) Years[year] = known = new();
        var watch = Stopwatch.StartNew();
        if (!IsListed(year, known))
        {
            if (StatisticsArchive.Of(year) is { } kept) return Unpack(year, known, kept);
            var listed = DataTournaments.GetByDateRange(new(new DateTime(year, 1, 1).Ticks), new(new DateTime(year, 12, 31).AddDays(1).AddTicks(-1).Ticks), null).Snapshot();
            (known.Reading, known.ListedFor) = (AddUp(known, listed), (Day, GameEvents.Changes));
        }
        do
        {
            if (known.Reading!.MoveNext()) continue;
            known.Reading = null;
            Keep(year);
            return true;
        }
        while (watch.ElapsedMilliseconds < budget);
        return false;
    }

    /// <summary>Takes a year from the file. That is some ten milliseconds of work without the game's objects, so it happens on another thread.</summary>
    /// <returns>Whether it is there.</returns>
    private static bool Unpack(int year, Year known, StatisticsArchive.Year kept)
    {
        known.Unpacking ??= Task.Run(() => kept.Unpack());
        if (!known.Unpacking.IsCompleted) return false;
        var done = known.Unpacking;
        known.Unpacking = null;
        if (done.IsFaulted)
        {
            StatisticsArchive.Forget(year);
            Plugin.Logger.LogWarning($"The statistics kept for {year} could not be used, so they are read from the game again: {done.Exception!.GetBaseException()}");
            return false;
        }
        known.Done.Clear();
        foreach (var summary in done.Result) known.Done[summary.Id] = summary;
        known.ListedFor = (Day, GameEvents.Changes);
        Answers.Clear();
        return true;
    }

    /// <summary>Goes through the tournaments one player at a time, as a large one takes several milliseconds.</summary>
    private static IEnumerator<bool> AddUp(Year known, List<DataTournament> tournaments)
    {
        foreach (var tournament in tournaments)
        {
            yield return true;
            if (tournament.PlayersStats is not { Count: > 0 } || known.Done.TryGetValue(tournament.Id, out var done) && done.IsOver) continue;
            var summary = new Summary(tournament.Id, tournament.Name ?? "", tournament.LogoKey ?? "", tournament.Tier, tournament.IsLan, new(tournament.DateQualification.Ticks), new(tournament.DateEnd.Ticks),
                tournament.State == TournamentState.Finished, tournament.MVPId ?? "");
            foreach (var (id, part) in Parts(tournament.TeamsStats))
            {
                if (part.Stats is { MapPlayed: > 0 } total) summary.Teams[id] = TeamLine.Of(part, total);
                yield return true;
            }
            foreach (var (id, part) in Parts(tournament.PlayersStats))
            {
                if (part.Stats is { MapPlayed: > 0 } total)
                    summary.Add(id, new(PlayerStats.Of(total, id), total.GetOverallResults(ResultType.Win), total.Headshots, total.MapMVPCount, 1, part.TeamId ?? ""), part.Place);
                yield return true;
            }
            known.Done[summary.Id] = summary;
            Answers.Clear();
        }
    }

    // A copy, because the game's own list can't be left open from one frame to the next.
    private static List<(string Id, TournamentStats Part)> Parts(Il2CppSystem.Collections.Generic.Dictionary<string, TournamentStats> all)
    {
        var parts = new List<(string, TournamentStats)>();
        foreach (var part in all) if (part.Value != null) parts.Add((part.Key, part.Value));
        return parts;
    }

    /// <summary>Puts a finished year that was read from the game in the file, unless it can still change.</summary>
    private static void Keep(int year) => Ui.Safely("keeping the statistics of a year", () =>
    {
        if (year >= ThisYear || _for != (GameEvents.Career, WatchedMaps.Version) || !StatisticsArchive.CanKeep || StatisticsArchive.Of(year) != null) return;
        // One that ends on New Year's Eve can get its last results a little later. After a month nothing more will come.
        var done = Years[year].Done.Values;
        if (done.Any(s => !s.IsOver) && Day < new DateTime(year + 1, 2, 1).Ticks) return;
        StatisticsArchive.Add(year, done);
    });

    /// <summary>Reads last year in one go if it isn't kept yet. That holds up the game for about a second, so only call it where nobody notices.</summary>
    private static void KeepLastYear()
    {
        try
        {
            var last = ThisYear - 1;
            if (_failed != null || last < FirstYear || !StatisticsArchive.CanKeep || StatisticsArchive.Of(last) != null) return;
            // Look again at those that weren't over when a page read them.
            if (Years.TryGetValue(last, out var known) && known.Done.Values.Any(s => !s.IsOver)) known.ListedFor = default;
            ReadOn(last, int.MaxValue);
            Keep(last); // If it was read before it could be kept.
        }
        catch (Exception e) { Fail(e, log: true); }
    }

    // It would fail again each time. Another try waits until a career is opened.
    private static void Fail(Exception e, bool log = false)
    {
        _failed = e;
        if (log) Plugin.Logger.LogError($"The tournaments of this career could not be read: {e}");
    }

    /// <summary>Reads on for a few milliseconds. Called every frame. Without a question, it only gets this year ready for the next one.</summary>
    internal static void Tick()
    {
        const int budget = 6, ahead = 2, rest = 10;
        if (!GameEvents.IsCareerOpen) return;
        if (WorldHandover.InProgress)
        {
            // A career from the main menu is complete by now, and the loading screen still covers it. Going back to a backup opens one while the
            // game is still putting it together, so that has to wait for the next day.
            if (!_closed || LoadingScreenView.Instance is not { IsActive: true }) return;
            Refresh();
            KeepLastYear();
            return;
        }
        if (Skips.IsSkipping || CalendarController.Instance is not { IsDayInProgress: false }) return;
        Refresh();
        if (_failed != null) return;
        var missing = Wanted.Where(year => !IsComplete(year)).DefaultIfEmpty(0).Max(); // Newest first.
        if (missing == 0)
        {
            Wanted.Clear();
            if (IsComplete(ThisYear) || !GamePages.IsOpen) return;
            try { ReadOn(ThisYear, ahead); }
            catch (Exception e) { Fail(e, log: true); }
            return;
        }
        // Opening a year holds up a frame for about half a second, so the game gets a few to itself first. One from the file doesn't.
        if (!(Years.TryGetValue(missing, out var known) && IsListed(missing, known)) && StatisticsArchive.Of(missing) == null && ++_rest < rest) return;
        _rest = 0;
        try { if (!ReadOn(missing, budget)) return; }
        catch (Exception e) { Fail(e, log: true); }
        Read?.Invoke();
    }
}
