using System;
using System.Collections.Generic;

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
        if (team.ERSData?.History is not { Count: > 0 } own) return months;
        var others = new List<Il2CppSystem.Collections.Generic.List<float>>();
        foreach (var other in DataTeams.ERSTable()) if (other.Id != team.Id && other.ERSData?.History is { } history) others.Add(history);

        var today = GlobalValues.CurrentDate;
        var month = new DateTime(today.Year, today.Month, 1);
        for (var ago = own.Count - 1; ago >= 0; ago--)
        {
            var points = own[own.Count - 1 - ago];
            if (points <= 0) continue; // The game fills months it knows nothing about with zero.
            var place = 1;
            foreach (var history in others) if (history.Count > ago && history[history.Count - 1 - ago] > points) place++;
            months.Add(new(month.AddMonths(-ago), (int)points, place));
        }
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
public readonly record struct RankingMonth(DateTime Month, int Points, int Place);
