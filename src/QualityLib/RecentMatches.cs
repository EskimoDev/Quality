using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace QualityLib;

/// <summary>
/// What everyone did in the matches of the last days. The game only adds players up by tournament, so this goes through the maps themselves, a
/// little in every frame. Each match is read once.
/// </summary>
internal static class RecentMatches
{
    private static readonly Dictionary<string, (DateTime Day, Dictionary<string, PlayerStats> Players)> Known = new();
    private static readonly Queue<DataMatch> Left = new();
    private static (long Day, int Career, int Changes) _listedFor;
    private static int _days;
    private static Exception? _failed;

    /// <summary>Raised when everything someone asked for has been read, if it couldn't be done at once.</summary>
    internal static event Action? Read;

    internal static bool IsReading => Left.Count > 0;

    internal static void Forget()
    {
        Known.Clear();
        Left.Clear();
        (_listedFor, _days, _failed) = (default, 0, null);
    }

    internal static Dictionary<string, PlayerStats>? Of(int days)
    {
        var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
        var now = (today.Ticks, GameEvents.Career, GameEvents.Changes);
        if (GameEvents.Career != _listedFor.Career) Forget();
        if (_failed != null) throw new InvalidOperationException("The last matches could not be read.", _failed);
        if (now != _listedFor || days > _days)
        {
            var most = Math.Max(days, _days);
            List(today, today.AddDays(-most));
            (_listedFor, _days) = (now, most);
        }
        // Enough for the matches of one day, so a page seldom has to be drawn twice.
        if (!ReadOn(budget: 10)) return null;

        var players = new Dictionary<string, PlayerStats>();
        foreach (var match in Known.Values.Where(m => m.Day >= today.AddDays(-days)))
            foreach (var (id, stats) in match.Players) players[id] = players.GetValueOrDefault(id) + stats;
        return players;
    }

    /// <summary>Finds the matches that haven't been read yet, and forgets the ones that are too old.</summary>
    private static void List(DateTime today, DateTime from)
    {
        foreach (var id in Known.Where(m => m.Value.Day < from).Select(m => m.Key).ToList()) Known.Remove(id);
        Left.Clear();
        // By day, as the maps are kept in a file for each month.
        foreach (var match in MatchStorage.GetByDateRange(new(from.Ticks), new(today.AddDays(1).AddTicks(-1).Ticks), null).Snapshot().OrderBy(m => m.Date.Ticks))
            if (match.IsMatchOver && match.Type is not (TypeMatch.TRAINING or TypeMatch.QUALIFICATION) && !Known.ContainsKey(match.Id)) Left.Enqueue(match);
    }

    /// <returns>Whether nothing is left.</returns>
    private static bool ReadOn(int budget)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            while (Left.Count > 0)
            {
                if (watch.ElapsedMilliseconds >= budget) return false;
                Add(Left.Dequeue());
            }
            return true;
        }
        catch (Exception e)
        {
            // It would fail again each time. Another try waits until a career is opened.
            _failed = e;
            Left.Clear();
            throw;
        }
    }

    private static void Add(DataMatch match)
    {
        var players = new Dictionary<string, PlayerStats>();
        foreach (var map in match.MapStats.Snapshot())
        {
            if (map?._playerStats == null) continue;
            foreach (var player in map._playerStats)
                if (player.Value != null) players[player.Key] = players.GetValueOrDefault(player.Key) + PlayerStats.Of(player.Value);
        }
        if (players.Count > 0) Known[match.Id] = (new DateTime(match.Date.Ticks), players);
    }

    /// <summary>Reads on for a few milliseconds. Called every frame, and does nothing unless something was asked for and isn't complete.</summary>
    internal static void Tick()
    {
        if (Left.Count == 0 || !GameEvents.IsCareerOpen || GameEvents.Career != _listedFor.Career || Skips.IsSkipping) return;
        if (CalendarController.Instance is not { IsDayInProgress: false }) return;
        try { if (!ReadOn(budget: 4)) return; }
        catch (Exception e) { Plugin.Logger.LogError($"The last matches could not be read: {e}"); }
        Read?.Invoke();
    }
}
