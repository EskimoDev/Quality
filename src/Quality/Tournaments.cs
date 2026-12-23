using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>Which tournaments each team enters by itself.</summary>
internal sealed class Tournaments
{
    // Best first. The game numbers them differently.
    private static readonly (TournamentType Tier, string Key, string Label)[] Tiers =
    {
        (TournamentType.Major, "Major", Mark("Majors")),
        (TournamentType.T1, "Tier1", Mark("Tier 1")),
        (TournamentType.T2, "Tier2", Mark("Tier 2")),
        (TournamentType.T3, "Tier3", Mark("Tier 3")),
        (TournamentType.T4, "Tier4", Mark("Tier 4")),
    };

    private sealed record Team(ConfigEntry<OfferChoice>[] Choices, ConfigEntry<int> WaitDays);

    private readonly Team _main, _academy;

    internal Tournaments(ConfigFile file)
    {
        _main = Bind("Main team tournaments");
        _academy = Bind("Academy tournaments");

        Team Bind(string section) => new(
            Tiers.Select(t => file.Bind(section, t.Key, OfferChoice.AskMe, $"Answer to {t.Label} invitations.")).ToArray(),
            file.Bind(section, "WaitDays", 14, "Decline a tournament if a better accepted tier opens within this many days, while the team would still be playing. 0 never waits."));
    }

    internal void AddPage()
    {
        var page = ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Tournaments"))
            .Note(T("Answers invitations when you press Continue or skip. A team can only be in one tournament at a time, so better tiers come first. If both teams are invited to the same one, the main team gets it, unless a cheat lets both in."))
            .Group(() => Iamgri.IsHere, notes => notes
                .Note(T("The iamgri mod's Realism Pack has invitations of its own, which these options can't answer. Reply to those on the tournament's page.")));
        AddTeam(T("Main team"), _main);
        AddTeam(T("Academy"), _academy);

        void AddTeam(string name, Team team)
        {
            page.Header(name);
            for (var i = 0; i < Tiers.Length; i++)
                page.EnumChoice(Tiers[i].Label, team.Choices[i], Options.NameOf);
            page.Slider(T("Wait for a better tier"), team.WaitDays, 0, 30, v => v == 0 ? T("Never") : T(v, "1 day", $"{v} days"),
                T("Skips a tournament if a better tier you accept opens within this time and the two would clash."));
        }
    }

    internal InviteReply Answer(Invitation invite)
    {
        var team = invite.ForAcademy ? _academy : _main;
        switch (Choice(team, invite.Tournament))
        {
            case OfferChoice.AskMe: return InviteReply.Leave;
            case OfferChoice.Decline: return InviteReply.Decline;
        }

        var better = !invite.CanRegister
            || Invitations.SignedUpFor(invite.Team) is { } current && !IsBetter(invite.Tournament, current)
            || invite.ForAcademy && MainTeamTakes(invite.Tournament)
            || Invitations.Pending.Any(other => other.ForAcademy == invite.ForAcademy && other.CanRegister && Preferred(other.Tournament) && Answer(other) == InviteReply.Accept)
            || Invitations.Scheduled.Any(OpensInTheWay);
        return better ? InviteReply.Decline : InviteReply.Accept;

        // A better tier this team accepts, that the main team would not take from the academy.
        bool Preferred(DataTournament other) =>
            IsBetter(other, invite.Tournament) && Choice(team, other) == OfferChoice.Accept && !(invite.ForAcademy && MainTeamTakes(other));

        bool OpensInTheWay(DataTournament other)
        {
            if (other.State != TournamentState.Upcoming || team.WaitDays.Value == 0 || !Preferred(other)) return false;
            var opens = other.DateRegistration.Date;
            return opens <= GlobalValues.CurrentDate.Date.AddDays(team.WaitDays.Value)
                && opens <= invite.Tournament.DateEnd.Date
                && Invitations.WouldInvite(other, invite.Team);
        }
    }

    /// <summary>Whether the main team is set to enter this tournament and would be invited, which keeps the academy out.</summary>
    private bool MainTeamTakes(DataTournament tournament)
    {
        if (Choice(_main, tournament) != OfferChoice.Accept || Invitations.BothTeamsMayEnter(tournament)) return false;
        if (tournament.State == TournamentState.Upcoming)
        {
            // Not if it is in something at least as good by then.
            var opens = tournament.DateRegistration.Ticks;
            return Invitations.WouldInvite(tournament, GlobalValues.DataTeam)
                && !Invitations.Scheduled.Any(t => t.IsParticipant && t.State != TournamentState.Finished && t.DateEnd.Ticks >= opens && (t.State != TournamentState.Registration || !IsBetter(tournament, t)));
        }
        var invite = Invitations.Pending.FirstOrDefault(i => !i.ForAcademy && i.Tournament.Id == tournament.Id);
        return invite != null && Answer(invite) == InviteReply.Accept;
    }

    private static OfferChoice Choice(Team team, DataTournament tournament)
    {
        var rank = Rank(tournament);
        return rank < 0 ? OfferChoice.AskMe : team.Choices[rank].Value; // Values nobody can choose are put right when the settings are read.
    }

    private static bool IsBetter(DataTournament a, DataTournament b) => Rank(a) < Rank(b);

    private static int Rank(DataTournament tournament) => System.Array.FindIndex(Tiers, t => t.Tier == tournament.Tier);
}
