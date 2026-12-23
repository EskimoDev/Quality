using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace QualityLib;

public enum InviteReply
{
    /// <summary>Leave the invitation for the player.</summary>
    Leave,
    /// <summary>Register the team. If it is only signed up for another tournament, it is withdrawn from that one.</summary>
    Accept,
    Decline,
}

/// <summary>A tournament invitation waiting in the inbox.</summary>
public sealed class Invitation
{
    private readonly TournamentRegistrationContent _content;

    private Invitation(DataEmail email, TournamentRegistrationContent content, DataTeam team)
    {
        Email = email;
        _content = content;
        Team = team;
    }

    public DataEmail Email { get; }
    public DataTeam Team { get; }
    public DataTournament Tournament => _content.TournamentData;
    public bool ForAcademy => _content.ForAcademy;

    /// <summary>
    /// False while the team is playing another tournament, or the club's other team is in this one.
    /// A team that is only signed up for another can still switch, as on the game's Tournaments page.
    /// </summary>
    public bool CanRegister
    {
        get
        {
            if ((ForAcademy ? Tournament.IsParticipant : Tournament.IsAcademyParticipant) && !Invitations.BothTeamsMayEnter(Tournament)) return false;
            return Invitations.SignedUpFor(Team) != null || (ForAcademy ? _content.CanRegisterAcademyTeam() : _content.CanRegisterMainTeam());
        }
    }

    internal static Invitation? From(DataEmail? email)
    {
        if (email is not { IsActive: true, Content: not null }) return null;
        var content = email.Content.TryCast<TournamentRegistrationContent>();
        if (content?.TournamentData == null) return null;
        var team = content.ForAcademy ? GlobalValues.DataTeam?.GetAcademyTeam() : GlobalValues.DataTeam;
        return team == null ? null : new Invitation(email, content, team);
    }
}

/// <summary>
/// Answers tournament invitations when the player presses Continue or skip, without the pages and popups the buttons open.
/// Rules are asked often, so they must only decide, never change anything.
/// </summary>
public static class Invitations
{
    private static readonly Rules<Func<Invitation, InviteReply>> Registered = new("invitation", Mark("tournament invitations"));

    /// <summary>Adds a rule. The first rule that does not return Leave decides.</summary>
    public static void Register(string modId, Func<Invitation, InviteReply> rule) => Registered.Add(modId, rule);

    /// <summary>Return true to let the main team and the academy enter this tournament together. The game allows only one of them.</summary>
    public static event Func<DataTournament, bool>? BothTeamsAllowed
    {
        add { Plugin.Need(Mark("both teams in one tournament"), typeof(BothTeamsPatch), typeof(MainTeamInPatch), typeof(AcademyInPatch), typeof(OtherInvitationPatch)); _bothAllowed += value; }
        remove => _bothAllowed -= value;
    }
    private static Func<DataTournament, bool>? _bothAllowed;

    /// <summary>Whether a mod lets the club's two teams enter this tournament together.</summary>
    public static bool BothTeamsMayEnter(DataTournament tournament) => Ask.Any(_bothAllowed, tournament);

    /// <summary>Every invitation still waiting for an answer.</summary>
    public static IEnumerable<Invitation> Pending => DataEmails.Emails.Snapshot().Select(Invitation.From).Where(i => i != null)!;

    /// <summary>Tournaments the game has scheduled around now, including ones that have not opened yet.</summary>
    public static IEnumerable<DataTournament> Scheduled =>
        DataTournaments.ActiveTournaments.Cast<Il2CppSystem.Collections.Generic.List<DataTournament>>().Snapshot().Where(t => t is { HasSchedule: true });

    /// <summary>Whether the game would invite this team, going by its place in the ERS ranking.</summary>
    public static bool WouldInvite(DataTournament tournament, DataTeam team) => TournamentEngine.IsTeamInviteEligible(tournament, team);

    /// <summary>The tournament this team is signed up for that has not started, if any.</summary>
    public static DataTournament? SignedUpFor(DataTeam team) =>
        Scheduled.FirstOrDefault(t => t.State == TournamentState.Registration && t.Participants.ContainsKey(team.Id));

    internal static void Settle()
    {
        foreach (var email in DataEmails.Emails.Snapshot())
        {
            // Read again each time: registering a team also answers other invitations.
            var invite = Invitation.From(email);
            if (invite == null) continue;
            var (reply, mod) = Registered.First(rule => rule(invite), InviteReply.Leave);
            var tournament = $"{invite.Tournament.Name} ({invite.Tournament.TierRow})";
            if (reply == InviteReply.Decline)
            {
                DataEmails.Deactivate(email);
                Skips.Note(mod, invite.ForAcademy ? T($"Declined {tournament} for the academy") : T($"Declined {tournament} for the main team"));
            }
            else if (reply == InviteReply.Accept)
            {
                var done = invite.CanRegister && Accept(invite);
                if (done) Skips.Note(mod, invite.ForAcademy ? T($"Signed the academy up for {tournament}") : T($"Signed the main team up for {tournament}"));
                else Plugin.Logger.LogInfo($"{mod}: could not register {(invite.ForAcademy ? "the academy" : "the main team")} for {invite.Tournament.Name}.");
            }
        }
    }

    internal static bool HasReply(DataEmail email)
    {
        var invite = Invitation.From(email);
        return invite != null && Registered.First(rule => rule(invite), InviteReply.Leave).Answer != InviteReply.Leave;
    }

    private static bool Accept(Invitation invite)
    {
        var engine = TournamentEngine.Instance;
        switch (engine.TryRegisterPlayer(invite.Tournament, invite.Team))
        {
            case TournamentRegistration.Refused: return false;
            case TournamentRegistration.NeedsConfirmation: engine.ConfirmRegistration(invite.Tournament, invite.Team); break;
        }
        DataEmails.Deactivate(invite.Email);
        return true;
    }
}

/// <summary>The invitation looks up whether the club's other team is in the tournament. While it does, that team can be left out of the answer.</summary>
internal static class BothTeamsPatch
{
    internal enum Hidden { Nobody, MainTeam, Academy }
    internal static Hidden Now;

    private static IEnumerable<System.Reflection.MethodBase> TargetMethods() => new[]
    {
        AccessTools.DeclaredMethod(typeof(TournamentRegistrationContent), nameof(TournamentRegistrationContent.CanRegisterMainTeam)),
        AccessTools.DeclaredMethod(typeof(TournamentRegistrationContent), nameof(TournamentRegistrationContent.CanRegisterAcademyTeam)),
        AccessTools.DeclaredMethod(typeof(TournamentRegistrationContent), nameof(TournamentRegistrationContent.CheckForMessage)),
    };

    private static void Prefix(TournamentRegistrationContent __instance)
    {
        if (__instance.TournamentData is { } tournament && Invitations.BothTeamsMayEnter(tournament)) Now = __instance.ForAcademy ? Hidden.MainTeam : Hidden.Academy;
    }
    private static void Finalizer() => Now = Hidden.Nobody;
}

[HarmonyPatch(typeof(DataTournament), "get_IsParticipant")]
internal static class MainTeamInPatch
{
    internal static void Postfix(ref bool __result) => __result &= BothTeamsPatch.Now != BothTeamsPatch.Hidden.MainTeam;
}

[HarmonyPatch(typeof(DataTournament), "get_IsAcademyParticipant")]
internal static class AcademyInPatch
{
    internal static void Postfix(ref bool __result) => __result &= BothTeamsPatch.Now != BothTeamsPatch.Hidden.Academy;
}

/// <summary>Signing one team up closes every invitation to that tournament. The other team's is opened again.</summary>
[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.RegisterPlayer))]
internal static class OtherInvitationPatch
{
    private static void Prefix(DataTournament? tournament, DataTeam? team, out List<DataEmail>? __state) =>
        __state = tournament == null || team == null || !Invitations.BothTeamsMayEnter(tournament) ? null
            : Invitations.Pending.Where(i => i.Tournament.Id == tournament.Id && i.Team.Id != team.Id).Select(i => i.Email).ToList();

    private static void Postfix(List<DataEmail>? __state) => __state?.ForEach(email => email.IsActive = true);
}
