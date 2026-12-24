using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace QualityLib;

/// <summary>The world ranking, which the game calls ERS.</summary>
public static class Rankings
{
    /// <summary>
    /// A team's points and place at the end of each of the last twelve months, from oldest to newest. The last one is now. Before a career's
    /// first day these are the game's own invention.
    /// </summary>
    public static IReadOnlyList<RankingMonth> History(DataTeam team)
    {
        var months = new List<RankingMonth>();
        var all = Read();
        if (!all.TryGetValue(team.Id, out var own)) own = PointsOf(team);
        var others = all.Where(other => other.Key != team.Id).Select(other => other.Value).ToList();

        var today = GlobalValues.CurrentDate;
        var month = new DateTime(today.Year, today.Month, 1);
        for (var ago = own.Length - 1; ago >= 0; ago--)
        {
            var points = own[^(ago + 1)];
            if (points <= 0) continue; // The game fills months it knows nothing about with zero.
            var place = 1 + others.Count(other => other.Length > ago && other[^(ago + 1)] > points);
            months.Add(new(month.AddMonths(-ago), (int)points, place) { IsExact = true });
        }
        return months;
    }

    // Every place takes the points of all teams, and a graph asks for many teams in a row. Reading them from the game is the slow part.
    private static (int Frame, Dictionary<string, float[]> Points) _read = (-1, new());

    private static Dictionary<string, float[]> Read()
    {
        if (_read.Frame == Time.frameCount) return _read.Points;
        var points = new Dictionary<string, float[]>();
        foreach (var team in DataTeams.ERSTable()) points[team.Id] = PointsOf(team);
        _read = (Time.frameCount, points);
        return points;
    }

    private static float[] PointsOf(DataTeam team)
    {
        if (team.ERSData?.History is not { Count: > 0 } history) return Array.Empty<float>();
        var points = new float[history.Count];
        for (var i = 0; i < points.Length; i++) points[i] = history[i];
        return points;
    }

    /// <summary>
    /// The same for as far back as the career goes, in months without gaps. Months from more than a year ago come from the tournaments teams
    /// entered, so a month in which this team entered none repeats the one before, and only teams that played have a place.
    /// </summary>
    public static IReadOnlyList<RankingMonth> LongHistory(DataTeam team)
    {
        var recent = History(team);
        var months = new List<RankingMonth>();
        var before = recent.Count > 0 ? recent[0].Month : new DateTime(GlobalValues.CurrentDate.Year, GlobalValues.CurrentDate.Month, 1);
        var known = new Dictionary<string, int>(); // The latest points of every team while going through the years.
        foreach (var year in Seasons.Years.Where(y => y != Seasons.ThisYear).OrderBy(y => y))
        {
            var points = SeasonArchive.Now.Years[year].Points.ToDictionary(p => p.Key, p => p.Value.Split(','));
            for (var month = new DateTime(year, 1, 1); month.Year == year && month < before; month = month.AddMonths(1))
            {
                foreach (var (id, values) in points) if (values[month.Month - 1] != "") known[id] = int.Parse(values[month.Month - 1], CultureInfo.InvariantCulture);
                if (known.TryGetValue(team.Id, out var own)) months.Add(new(month, own, 1 + known.Count(k => k.Value > own)));
            }
        }
        months.AddRange(recent);
        return months;
    }

    /// <summary>
    /// The ids of the five who played most for a team in the last tournament it finished in each month, by the first day of that month. Months
    /// without one are left out. Past years are read as for <see cref="Seasons"/>.
    /// </summary>
    public static IReadOnlyDictionary<DateTime, IReadOnlyList<string>> LineUps(DataTeam team)
    {
        Seasons.Want(lineUps: true);
        var months = new Dictionary<DateTime, IReadOnlyList<string>>();
        foreach (var (year, kept) in SeasonArchive.Now.Years)
            foreach (var (month, players) in LineUpArchive.Unpack(year, kept, team.Id)) months[month] = players;

        var played = Seasons.CurrentTournaments().Where(t => t.State == TournamentState.Finished && t.TeamsStats.ContainsKey(team.Id));
        foreach (var tournament in played.OrderBy(t => t.DateEnd.Ticks))
            if (LineUpArchive.Of(tournament, team.Id).TryGetValue(team.Id, out var players)) months[new(tournament.DateEnd.Year, tournament.DateEnd.Month, 1)] = players;
        return months;
    }

    /// <summary>
    /// What a match would do to a team's points and place if it won or lost now. The game shows the same estimate after a match. It works the
    /// ranking out again when the tournament ends, and that can come out differently.
    /// </summary>
    public static (Outlook Win, Outlook Loss)? Preview(DataMatch match, DataTeam team)
    {
        var rival = DataTeams.Get(match.Team1Id == team.Id ? match.Team2Id : match.Team1Id);
        // Scrims don't count.
        if (rival == null || rival.Id == team.Id || match.Type == TypeMatch.TRAINING || string.IsNullOrEmpty(match.TournamentId)) return null;
        var weight = VrsModel.TierWeight(DataTournaments.Get(match.TournamentId)?.Tier ?? TournamentType.T1);
        var others = new List<int>();
        foreach (var other in DataTeams.ERSTable()) if (other.Id != team.Id && other.Id != rival.Id) others.Add(other.ERS);

        Outlook After(DataTeam winner, DataTeam loser)
        {
            var change = Math.Max(1, (int)Math.Round(VrsModel.WinnerDelta(winner.ERS, loser.ERS, weight), MidpointRounding.AwayFromZero));
            if (loser.Id == team.Id) change = -change;
            var points = team.ERS + change;
            return new(change, points, 1 + others.FindAll(ers => ers > points).Count + (rival.ERS - change > points ? 1 : 0));
        }
        return (After(team, rival), After(rival, team));
    }
}

/// <summary>A team's points and place after a match, and how many points that is up or down.</summary>
public readonly record struct Outlook(int Change, int Points, int Place);

/// <summary>A team's points and place at the end of a month.</summary>
public readonly record struct RankingMonth(DateTime Month, int Points, int Place)
{
    /// <summary>Whether the game still has this month itself. Otherwise it was put together from tournament entries.</summary>
    public bool IsExact { get; init; }
}
