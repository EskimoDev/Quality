using System;
using System.Collections.Generic;
using System.Linq;

namespace QualityLib;

/// <summary>
/// The game's totals mix maps that were watched with maps that were skipped, and those have different averages. This keeps how much each watched
/// map changes its players' ratings. Only the club's own matches can be watched, so it is a short list.
/// </summary>
internal static class WatchedMaps
{
    /// <summary>Goes up when the averages in <see cref="PlayerStats"/> change, so that older careers are looked through again.</summary>
    private const int Averages = 1;

    public sealed class Kept
    {
        public int Averages;
        /// <summary>Matches before this day have not been looked at yet.</summary>
        public DateTime LookedBackTo = DateTime.MaxValue;
        /// <summary>By player and match.</summary>
        public Dictionary<string, Dictionary<string, double>> Changes = new();
    }

    private static Kept Now => LibraryData.Now.WatchedMaps;

    /// <summary>What to add to a player's rating times rounds in this total.</summary>
    internal static double Change(GameStats total, string playerId) =>
        GameEvents.IsCareerOpen && Now.Changes.TryGetValue(playerId, out var matches) ? matches.Where(match => total.HasMatch(match.Key)).Sum(match => match.Value) : 0;

    /// <summary>Goes up when anything here changes.</summary>
    internal static int Version { get; private set; }

    internal static void Add(DataMatch match)
    {
        if (!IsOurs(match)) return;
        foreach (var map in match.MapStats.Snapshot())
        {
            if (map?._playerStats == null) continue;
            foreach (var player in map._playerStats)
            {
                if (!player.Value.CountsAsLiveSim) break; // The whole map was skipped.
                if (!Now.Changes.TryGetValue(player.Key, out var matches)) Now.Changes[player.Key] = matches = new();
                Version++;
                matches[match.Id] = matches.GetValueOrDefault(match.Id) + PlayerStats.WatchedChange(player.Value);
            }
        }
    }

    /// <summary>
    /// Goes through one more month of the matches from before the mod was installed. Opening old maps takes the game a quarter of a second for
    /// each month, so this is done while a day passes.
    /// </summary>
    internal static void LookBack()
    {
        var kept = Now;
        var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
        if (kept.Averages != Averages) { kept.Changes.Clear(); Version++; }
        if (kept.Averages != Averages || kept.LookedBackTo > today) (kept.Averages, kept.LookedBackTo) = (Averages, today.AddDays(1));

        var first = Clubs().Select(id => TeamStatsDatabase.Get(id)?.OverAll?._matchHistory.Snapshot().FirstOrDefault()).Where(id => id != null)
            .Select(id => MatchStorage.Get(id)).Where(match => match != null).Select(match => new DateTime(match.Date.Ticks)).DefaultIfEmpty(DateTime.MaxValue).Min();
        if (kept.LookedBackTo <= first) return;

        var from = kept.LookedBackTo.AddMonths(-1);
        foreach (var match in MatchStorage.GetByDateRange(new(from.Ticks), new(kept.LookedBackTo.AddTicks(-1).Ticks), null).Snapshot())
            if (match.IsMatchOver && !kept.Changes.Values.Any(matches => matches.ContainsKey(match.Id))) Add(match);
        kept.LookedBackTo = from;
    }

    private static bool IsOurs(DataMatch match) => Clubs().Any(id => id == match.Team1Id || id == match.Team2Id);

    private static IEnumerable<string> Clubs()
    {
        yield return GlobalValues.TeamId;
        if (GlobalValues.DataTeam?.GetAcademyTeam() is { } academy) yield return academy.Id;
    }
}
