using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace QualityLib;

/// <summary>How often something was played, and how often it was won.</summary>
public readonly record struct Tally(int Played, int Won)
{
    /// <summary>From 0 to 1, or null if it was never played.</summary>
    public double? Share => Played == 0 ? null : (double)Won / Played;

    public static Tally operator +(Tally a, Tally b) => new(a.Played + b.Played, a.Won + b.Won);
}

/// <summary>
/// What a player did on each map, on each side, in pistol rounds, in clutches and in opening duels. The game keeps kills and damage by map only,
/// so there is a rating for each map, and rounds won for the rest.
/// </summary>
public sealed class PlayerDepth
{
    /// <summary>The most opponents a clutch can have.</summary>
    public const int MostOpponents = 5;

    private readonly Dictionary<MapType, PlayerStats> _maps = new();
    private readonly Dictionary<(MapType Map, Side Side), Tally> _rounds = new();
    private readonly Tally[] _duels = new Tally[2]; // By side.
    private readonly Tally[] _clutches = new Tally[MostOpponents + 1]; // By opponents, from 1.

    public IReadOnlyDictionary<MapType, PlayerStats> Maps => _maps;
    public PlayerStats All => _maps.Values.Aggregate(default(PlayerStats), (sum, map) => sum + map);

    /// <summary>Pistol rounds the team played with them, and won.</summary>
    public Tally Pistols { get; private set; }

    /// <summary>Rounds the team played on a side with them, and won.</summary>
    /// <param name="map">Only on this one, or null for all.</param>
    public Tally Rounds(Side side, MapType? map = null) =>
        _rounds.Where(r => r.Key.Side == side && (map == null || r.Key.Map == map)).Aggregate(default(Tally), (sum, r) => sum + r.Value);

    /// <summary>Rounds in which they had the first kill or the first death. Won is the first kill.</summary>
    public Tally OpeningDuels(Side side) => _duels[(int)side];

    /// <summary>Rounds in which they were the last one left against this many opponents, from 1 to <see cref="MostOpponents"/>.</summary>
    public Tally Clutches(int opponents) => _clutches[opponents];

    internal void Add(MapRecord record)
    {
        var map = record.Map;
        _maps[map] = _maps.GetValueOrDefault(map) + PlayerStats.Of(record);
        foreach (var side in new[] { Side.CT, Side.T })
        {
            if (record._statsBySide is { } rounds && rounds.TryGetValue(side, out var results)) _rounds[(map, side)] = _rounds.GetValueOrDefault((map, side)) + Of(results);
            if (record.EntryStats?._data is { } duels && duels.TryGetValue(side, out var first) && first != null) _duels[(int)side] += new Tally(first.Kills + first.Deaths, first.Kills);
        }
        if (record._roundPerformanceByType is { } types && types.TryGetValue(RoundType.Pistol, out var pistols)) Pistols += Of(pistols?.WinLossTieStats);
        if (record._clutchStatsByType is { } clutches)
            for (var opponents = 1; opponents <= MostOpponents; opponents++)
                if (clutches.TryGetValue(opponents, out var clutch) && clutch != null) _clutches[opponents] += new Tally(clutch.Attempts, clutch.Successes);

        static Tally Of(WinLossTieStats? results) => results == null ? default : new(results.Played, results.GetStat(ResultType.Win));
    }

    /// <summary>Adds another player's numbers, or another part of a career, to these.</summary>
    public void Add(PlayerDepth other)
    {
        foreach (var (map, stats) in other._maps) _maps[map] = _maps.GetValueOrDefault(map) + stats;
        foreach (var (key, rounds) in other._rounds) _rounds[key] = _rounds.GetValueOrDefault(key) + rounds;
        for (var i = 0; i < _duels.Length; i++) _duels[i] += other._duels[i];
        for (var i = 0; i < _clutches.Length; i++) _clutches[i] += other._clutches[i];
        Pistols += other.Pistols;
    }
}

/// <summary>
/// Adds up <see cref="PlayerDepth"/> for everyone. The game has no such totals by year, and none with a rating for each map, so this goes through
/// the maps themselves, from now back in time. Opening an old month holds up the game for about a quarter of a second, so it only reads while a
/// <see cref="ModPage"/> is open. What was added up is kept until the career is closed.
/// </summary>
public static class InDepth
{
    private static Dictionary<string, PlayerDepth> _thisYear = new(), _before = new();
    private static Dictionary<string, PlayerDepth>? _both;
    private static readonly Queue<DataMatch> Left = new();
    private static HashSet<string> _today = new(); // The matches of the newest day that are already counted. More can follow on the same day.
    private static DateTime _newest, _oldest, _told;
    private static int _career = -1, _changes = -1, _year, _rest;
    private static bool _whole, _asked;
    private static Exception? _failed;

    /// <summary>Raised when everything someone asked for has been read, and each time another year is complete on the way there.</summary>
    internal static event Action? Read;

    /// <summary>
    /// Everyone who played in a match this year or in the whole career, by player id, as far as it has been read. Leaves out qualifiers and
    /// scrims. A match counts on the day it was played. Ask again each time you need it, and don't change what you get.
    /// </summary>
    public static IReadOnlyDictionary<string, PlayerDepth> Of(bool wholeCareer)
    {
        if (_career != GameEvents.Career) Forget();
        if (_failed != null) throw new InvalidOperationException("The maps of this career could not be read.", _failed);
        var today = Today;
        if (_year == 0) (_career, _year, _newest, _oldest) = (GameEvents.Career, today.Year, FirstOfMonth(today), FirstOfMonth(today));
        if (_year != today.Year)
        {
            Merge(_thisYear, _before);
            (_thisYear, _both, _year) = (new(), null, today.Year);
        }
        (_whole, _asked) = (wholeCareer, true);
        // Enough for the matches of one day, so a page that was complete stays so.
        try { ReadOn(budget: 10); }
        catch (Exception e) { Fail(e); throw; }
        if (!wholeCareer || _before.Count == 0) return _thisYear; // In the first year they are the same, so there is no need for a copy.
        if (_both == null)
        {
            _both = new();
            Merge(_before, _both);
            Merge(_thisYear, _both);
        }
        return _both;
    }

    /// <summary>True while something that was last asked for is still being read. Ask after getting your numbers.</summary>
    public static bool IsReading => _failed == null && _year != 0 && _career == GameEvents.Career && (Left.Count > 0 || HasNew || _oldest > Goal);

    /// <summary>True while something is still being read for the page that was drawn last.</summary>
    internal static bool IsWanted => _asked && IsReading;

    /// <summary>The first day that has been read. Everything from then on is counted, unless a newer match is still being read.</summary>
    public static DateTime ReadBackTo => Left.Count > 0 && _oldest < FirstOfMonth(_newest) ? _oldest.AddMonths(1) : _oldest;

    /// <summary>Stops reading until someone asks again. What was added up stays.</summary>
    internal static void Pause() => _asked = false;

    internal static void Forget()
    {
        Left.Clear();
        (_thisYear, _before, _both, _today) = (new(), new(), null, new());
        (_newest, _oldest, _told) = (default, default, default);
        (_career, _changes, _year, _rest, _whole, _asked, _failed) = (-1, -1, 0, 0, false, false, null);
    }

    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;
    private static DateTime FirstOfMonth(DateTime day) => new(day.Year, day.Month, 1);
    private static DateTime Goal => new(_whole ? Math.Min(_year, GlobalValues.StartGameDate.Year) : _year, 1, 1);
    private static bool HasNew => _newest < Today || _changes != GameEvents.Changes;

    /// <summary>Counts what is listed, and everything that was played since the last time.</summary>
    /// <returns>Whether nothing of that is left.</returns>
    private static bool ReadOn(int budget)
    {
        var watch = Stopwatch.StartNew();
        while (true)
        {
            if (watch.ElapsedMilliseconds >= budget) return Left.Count == 0 && !HasNew;
            if (Left.Count > 0) Add(Left.Dequeue());
            else if (HasNew) ListNew();
            else return true;
        }
    }

    private static void ListNew()
    {
        // A month at a time, as the page may not have been open for long.
        var (today, changes) = (Today, GameEvents.Changes);
        var end = FirstOfMonth(_newest).AddMonths(1).AddDays(-1);
        if (end > today) end = today;
        var matches = Finished(_newest, end);
        foreach (var match in matches) if (!_today.Contains(match.Id)) Left.Enqueue(match);
        _today = matches.Where(m => new DateTime(m.Date.Ticks).Date == today).Select(m => m.Id).ToHashSet();
        if (end == today) (_newest, _changes) = (today, changes);
        else _newest = end.AddDays(1);
    }

    private static List<DataMatch> Finished(DateTime from, DateTime to) =>
        MatchStorage.GetByDateRange(new(from.Ticks), new(to.AddDays(1).AddTicks(-1).Ticks), null).Snapshot()
            .Where(m => m.IsMatchOver && m.Type is not (TypeMatch.TRAINING or TypeMatch.QUALIFICATION)).ToList();

    private static void Add(DataMatch match)
    {
        var players = new DateTime(match.Date.Ticks).Year == _year ? _thisYear : _before;
        foreach (var map in match.MapStats.Snapshot())
        {
            if (map?._playerStats == null) continue;
            foreach (var player in map._playerStats)
            {
                if (player.Value is not { RoundCount: > 0 } record) continue;
                if (!players.TryGetValue(player.Key, out var depth)) players[player.Key] = depth = new();
                depth.Add(record);
            }
        }
        _both = null;
    }

    private static void Merge(Dictionary<string, PlayerDepth> from, Dictionary<string, PlayerDepth> into)
    {
        foreach (var (id, depth) in from)
        {
            if (!into.TryGetValue(id, out var sum)) into[id] = sum = new();
            sum.Add(depth);
        }
    }

    // It would fail again each time. Another try waits until a career is opened.
    private static void Fail(Exception e)
    {
        _failed = e;
        Left.Clear();
    }

    /// <summary>Reads on for a few milliseconds. Called every frame, and does nothing unless a page has asked for something that isn't complete.</summary>
    internal static void Tick()
    {
        const int budget = 8, rest = 10;
        if (!_asked || !GameEvents.IsCareerOpen || !(ModPages.IsShown || GameParts.IsShown) || Skips.IsSkipping || !IsReading) return;
        if (CalendarController.Instance is not { IsDayInProgress: false }) return;
        try
        {
            if (!ReadOn(budget)) return;
            if (_oldest > Goal)
            {
                if (_oldest.Month == 1 && _told != _oldest)
                {
                    _told = _oldest;
                    Read?.Invoke();
                }
                if (++_rest < rest) return; // Opening the next month holds up a frame, so the game gets a few to itself first.
                var from = _oldest.AddMonths(-1);
                foreach (var match in Finished(from, _oldest.AddDays(-1))) Left.Enqueue(match);
                (_rest, _oldest) = (0, from);
                if (IsReading) return;
            }
        }
        catch (Exception e)
        {
            Fail(e);
            Plugin.Logger.LogError($"The maps of this career could not be read: {e}");
        }
        Read?.Invoke();
    }
}
