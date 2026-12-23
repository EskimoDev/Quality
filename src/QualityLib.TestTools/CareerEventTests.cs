using System;
using System.Collections.Generic;
using System.Linq;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Tests for the events about people leaving, retiring and getting injured, and about tournaments. They only listen during a test.</summary>
internal static class CareerEventTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Tests.Register("events: leaving and retiring", Mod, PeopleLeave, fresh: true);
        Tests.Register("events: injuries", Mod, PeopleAreInjured, fresh: true);
        Tests.Register("events: nothing while loading", Mod, LoadingIsQuiet, fresh: true);
        Tests.BuiltIn("events: finished tournaments", Mod, TournamentsFinish, fresh: true, applies: QualityTests.NeedsGameInvitations);
    }

    private static string Ids(IEnumerable<DataUser> people) => string.Join(", ", people.Select(p => p.Id));

    private static IEnumerable<Wait> PeopleLeave()
    {
        var (left, retired) = (new List<Departure>(), new List<DataPlayer>());
        void Broken(Departure departure) => throw new InvalidOperationException("test departure");
        void Left(Departure departure) => left.Add(departure);
        void Retired(DataPlayer player) => retired.Add(player);

        var club = GlobalValues.DataTeam;
        var players = club.GetAllPlayers().Snapshot().Where(p => p.Contract is { IsContract: true, TypeContract: TypeContract.FULLTIME }).Take(3).ToList();
        Same(3, players.Count, "players with a contract");
        GameEvents.Left += Broken;
        GameEvents.Left += Left;
        GameEvents.Retired += Retired;
        try
        {
            // A renewal isn't a departure.
            ContractEngine.CreateNewContractPlayer(new ContractOffer(GlobalValues.CurrentDate, 24, players[2], club.Id, 9000, 0, TypeContract.FULLTIME, 0));
            yield return Wait.Pause(0.2f);
            Same(0, left.Count, "departures reported after a renewal");

            players[1].WillRetire = true;
            foreach (var player in players.Take(2)) ContractEngine.Instance.FirePlayer(player);
            yield return Wait.Pause(0.2f);
            Check(players.Take(2).All(p => string.IsNullOrEmpty(p.TeamId)), "the game kept a player who was released");
            Same(Ids(players.Take(2)), Ids(left.Select(d => d.Person)), "who left");
            Check(left.All(d => d.From?.Id == club.Id), "someone left the wrong club");
            Check(left.All(d => d.Reason == DepartureReason.ReleasedByClub), "the reason is wrong");
            Check(players[1].Retired, "the player who was going to retire didn't");
            Same(Ids(players.Take(2).Where(p => p.Retired)), Ids(retired), "who retired"); // The first may retire as well.
            var errors = Errors.Take();
            Check(errors.Count == 1 && errors[0].Contains("test departure"), $"expected only the broken listener's error, not {string.Join(" | ", errors)}");

            // Someone who has retired can't do it again.
            var before = retired.Count;
            RetirementRoll.ForceRetire(players[1]);
            yield return Wait.Pause(0.2f);
            Same(before, retired.Count, "retirements reported after asking again");
        }
        finally
        {
            GameEvents.Left -= Broken;
            GameEvents.Left -= Left;
            GameEvents.Retired -= Retired;
        }

        ContractEngine.Instance.FirePlayer(players[2]);
        yield return Wait.Pause(0.2f);
        Check(string.IsNullOrEmpty(players[2].TeamId), "a player couldn't be released with nobody listening");
        Same(2, left.Count, "departures reported after the listener was removed");
    }

    private static IEnumerable<Wait> PeopleAreInjured()
    {
        var injured = new List<DataUser>();
        void Injured(DataUser person) => injured.Add(person);
        GameEvents.Injured += Injured;
        try
        {
            var count = Experiments.Injuries();
            SkipIf(count == 0, "the game injures nobody while the main team plays a tournament");
            yield return Wait.Pause(0.2f);
            Same(count, injured.Count, "injuries reported");
            Check(injured.All(p => p.TeamId == GlobalValues.TeamId && p.PhysicalStatus.CurrentStatus is PhysicalStatusType.Injured or PhysicalStatusType.Sick), "someone reported isn't injured or ill");
        }
        finally { GameEvents.Injured -= Injured; }

        injured.Clear();
        Check(Experiments.Injuries() > 0, "nobody was injured with nobody listening");
        yield return Wait.Pause(0.2f);
        Same(0, injured.Count, "injuries reported after the listener was removed");
    }

    private static IEnumerable<Wait> LoadingIsQuiet()
    {
        var (left, others) = (new List<Departure>(), 0);
        void Left(Departure departure) => left.Add(departure);
        void Person(DataUser person) => others++;
        void Tournament(DataTournament tournament) => others++;

        // The game never ends a CEO's contract.
        var staff = Experiments.Staff().Where(s => s.Contract is { IsContract: true } && s.TryCast<DataStaff>()?.Role != StaffRole.CEO).Take(2).ToList();
        Same(2, staff.Count, "staff with a contract");
        var clubs = staff.Select(s => DataTeams.Get(s.TeamId)).ToList();
        GameEvents.Left += Left;
        GameEvents.Retired += Person;
        GameEvents.Injured += Person;
        GameEvents.TournamentFinished += Tournament;
        try
        {
            // What the game does while it loads an older save.
            SlotController.ReleaseStrandedAcademyStaff(staff[0].TryCast<DataStaff>(), clubs[0], clubs[0]);
            yield return Wait.Pause(0.2f);
            Check(!clubs[0].GetAllStaffs().Snapshot().Any(s => s.Id == staff[0].Id), "the game didn't release them");
            Same(0, left.Count, "departures reported for a repair");

            ContractEngine.Instance.EndContract(staff[1], false, DepartureReason.ContractExpired);
            yield return Wait.Pause(0.2f);
            Same(1, left.Count, "departures reported for a contract that ran out");
            Same((staff[1].Id, clubs[1].Id, DepartureReason.ContractExpired), (left[0].Person.Id, left[0].From?.Id, left[0].Reason), "who left, from where and why");

            left.Clear();
            foreach (var wait in BuiltInCommands.Fresh(null)) yield return wait;
            Same((0, 0), (left.Count, others), "events while loading a career");
        }
        finally
        {
            GameEvents.Left -= Left;
            GameEvents.Retired -= Person;
            GameEvents.Injured -= Person;
            GameEvents.TournamentFinished -= Tournament;
        }
    }

    private static IEnumerable<Wait> TournamentsFinish()
    {
        var (seen, reported) = (new Dictionary<string, DataTournament>(), new List<DataTournament>());
        void Finished(DataTournament tournament) => reported.Add(tournament);
        void Look()
        {
            foreach (var tournament in Invitations.Scheduled.Where(t => t.State != TournamentState.Finished)) seen[tournament.Id] = tournament;
        }

        GameEvents.TournamentFinished += Finished;
        try
        {
            for (var day = 0; day < 21 && reported.Count == 0; day++)
            {
                Situation.Clear();
                Look();
                foreach (var wait in QualityTests.AdvanceWithoutPause(skip: false)) yield return wait;
                Look();
                yield return Wait.Pause(0.2f);
            }
        }
        finally { GameEvents.TournamentFinished -= Finished; }

        var ended = seen.Values.Where(t => t.State == TournamentState.Finished).Select(t => t.Id).OrderBy(id => id).ToList();
        Check(ended.Count > 0, "no tournament ended in three weeks, so this proves nothing");
        Same(string.Join(", ", ended), string.Join(", ", reported.Select(t => t.Id).OrderBy(id => id)), "the tournaments reported");
        foreach (var tournament in reported) Same(1, tournament.FinalList.Snapshot().Count(p => p.Place == 1), $"winners of {tournament.Name}");
    }
}
