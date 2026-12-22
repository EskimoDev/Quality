using System;
using System.Linq;

namespace QualityLib;

/// <summary>Sets off the game's own events on demand. Useful for trying out rules. Each returns false if the club isn't in a state for it.</summary>
public static class Trigger
{
    /// <summary>Sends a legal case.</summary>
    public static bool LegalCase() => Try(LawsuitEventEngine.Instance, engine => engine.SendLawsuit());

    /// <summary>Sends the monthly media revenue.</summary>
    public static bool MediaRevenue() => Try(FinancesEventEngine.Instance, engine => engine.SendMonthlyBonus());

    /// <summary>The scout sends their report of recommended players. Needs a scout.</summary>
    public static bool ScoutReport() => DataStaffs.GetMyStaffByRole(StaffRole.Scout) != null && Try(ScoutEventEngine.Instance, engine => engine.TriggerScoutReportManual());

    /// <summary>The scout tips you off about another club's player in form. Needs a scout.</summary>
    public static bool ScoutTip()
    {
        var scout = DataStaffs.GetMyStaffByRole(StaffRole.Scout);
        var players = DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot()
            .Where(p => !string.IsNullOrEmpty(p.TeamId) && p.TeamId != GlobalValues.TeamId).ToList();
        if (scout == null || players.Count == 0) return false;
        var player = players[Random.Shared.Next(players.Count)];
        return Try(TalkEventEngine.Instance, engine => engine.CreateDialogBySubject(DialogSubject.form_surge_interest, scout, player.Id));
    }

    /// <summary>Opens registration for a tournament and invites the main team or the academy. Without a tournament, picks the next one the team isn't in.</summary>
    public static DataTournament? Invitation(DataTeam team, DataTournament? tournament = null)
    {
        var engine = TournamentEngine.Instance;
        var isMain = team.Id == GlobalValues.TeamId;
        tournament ??= Invitations.Scheduled
            .Where(t => !t.IsParticipant && !t.IsAcademyParticipant && t.State is TournamentState.Upcoming or TournamentState.Registration
                && !Invitations.Pending.Any(i => i.Tournament.Id == t.Id))
            .OrderByDescending(t => Invitations.WouldInvite(t, team)).ThenBy(t => t.DateStart.Ticks).FirstOrDefault();
        if (engine == null || tournament == null) return null;
        tournament.State = TournamentState.Registration;
        if (isMain) engine.SendInviteEmail(tournament);
        else engine.SendAcademyInviteEmail(tournament);
        return tournament;
    }

    /// <summary>Completes every goal your sponsors have set, ready to claim. Returns how many.</summary>
    public static int SponsorGoalsMet()
    {
        var goals = (GlobalValues.DataTeam?.GetSponsors()).Snapshot().SelectMany(s => s.SponsorQuests.Snapshot()).Where(g => g != null && !g.IsCompleted).ToList();
        foreach (var goal in goals) goal.OnQuestCompleted();
        return goals.Count;
    }

    private static bool Try<T>(T? engine, Action<T> run) where T : class
    {
        if (engine == null || GlobalValues.DataTeam == null) return false;
        run(engine);
        return true;
    }
}
