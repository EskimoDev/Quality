using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace QualityLib;

/// <summary>Changes the club in an open career. Call on the main thread, between days.</summary>
public static class ClubMove
{
    /// <summary>Old club and new club, after the backup and before either CEO leaves.</summary>
    public static event Action<DataTeam, DataTeam>? Before;
    /// <summary>Old club and new club, once both managers and budgets are in place.</summary>
    public static event Action<DataTeam, DataTeam>? After;

    private static bool _moving;
    private static int _unsafeCareer = -1;
    internal static bool SavingBlocked => _unsafeCareer == GameEvents.Career;

    [HarmonyPatch(typeof(SlotController), nameof(SlotController.AutoSave))]
    private static class SaveGuard
    {
        private static bool Prefix() => !SavingBlocked;
    }

    /// <summary>Neither club nor its academy is still playing an event or has a match today.</summary>
    public static bool IsQuietDay(DataTeam destination) => Quiet(destination, out _, out _, out _);

    /// <summary>Check the fixtures during a skip. Wait for the calendar to be idle before trying the move.</summary>
    public static bool HasQuietSchedule(DataTeam destination) => Quiet(destination, out _, out _, out _, scheduleOnly: true);

    private static bool Quiet(DataTeam destination, out DataTeam? oldAcademy, out DataTeam? newAcademy, out HashSet<string> sides, bool scheduleOnly = false)
    {
        oldAcademy = newAcademy = null;
        sides = new();
        if (!MainThreadGuard.IsMainThread || GameEvents.LoadedTeams == IntPtr.Zero || SceneController.Instance?.CurrentState != GameState.Managing
            || !scheduleOnly && (Skips.IsSkipping || CalendarController.Instance is not { IsDayInProgress: false })
            || GlobalValues.CurrentMatch != null || GlobalValues.WatchingMatch || GlobalValues.SuspendedUserMatch != null
            || GlobalValues.DataTeam is not { } home || destination == null || GlobalValues.TodayMatches == null) return false;
        sides.Add(home.Id);
        sides.Add(destination.Id);
        oldAcademy = home.GetAcademyTeam();
        newAcademy = destination.GetAcademyTeam();
        if (oldAcademy != null) sides.Add(oldAcademy.Id);
        if (newAcademy != null) sides.Add(newAcademy.Id);
        foreach (var match in GlobalValues.TodayMatches.Snapshot())
            if (match != null && (sides.Contains(match.Team1Id) || sides.Contains(match.Team2Id))) return false;

        // Active tournaments include registration. A place in a future event alone needn't delay the move.
        foreach (var tournament in DataTournaments.ActiveTournaments.Cast<Il2CppSystem.Collections.Generic.List<DataTournament>>().Snapshot())
            if (tournament != null && tournament.State is TournamentState.Qualification or TournamentState.InProgress
                && sides.Any(id => tournament.IsActiveParticipant(id))) return false;
        return !sides.Any(id => DataTournaments.GetTeamTournamentClashOnDate(id, GlobalValues.CurrentDate)
            == DataTournaments.TournamentDateClash.Confirmed);
    }

    private static DataStaff? Manager(DataTeam team)
    {
        var managers = team.GetAllStaffs().Snapshot().Where(s => s != null && (s.Role & StaffRole.CEO) != 0).ToList();
        return managers.Count == 1 && managers[0].TeamId == team.Id ? managers[0] : null;
    }

    /// <summary>Swap CEOs now. On refusal the reason is for logs. This does not advance the day or save over the career.</summary>
    public static bool TryMove(DataTeam destination, out string reason)
    {
        reason = "no idle career";
        if (!MainThreadGuard.IsMainThread || _moving || !GameEvents.IsCareerOpen) return false;
        if (SavingBlocked) { reason = "club change interrupted, restore the backup"; return false; }
        _moving = true;
        string? recovery = null;
        try
        {
            var home = GlobalValues.DataTeam;
            var slot = SlotController.CurrentSlot;
            if (home == null || string.IsNullOrEmpty(home.Id) || home.Id != GlobalValues.TeamId || string.IsNullOrEmpty(slot)) return false;
            reason = "not another active club";
            if (destination == null || destination.IsAcademy || destination.IsDisbanded || string.IsNullOrEmpty(destination.Id)
                || destination.Id == home.Id || DataTeams.Get(destination.Id)?.Pointer != destination.Pointer) return false;
            reason = "a day, match or tournament is in progress";
            if (!Quiet(destination, out var oldAcademy, out var newAcademy, out var sides)) return false;

            reason = "incomplete club or career data";
            var bankruptcy = BankruptcyEventEngine.Instance;
            var inactivity = InactivityEventEngine.Instance;
            if (bankruptcy == null || inactivity == null || LawsuitEventEngine.Instance?._pendingVerdicts == null
                || DataFinances.Club == null || DataFinances.Academy == null
                || DataTalks.Talks == null || DataTalks.Pools == null || DataTalks.Promises == null
                || !ValidAcademy(home, oldAcademy) || !ValidAcademy(destination, newAcademy)
                || DataTrainings.Trainings == null || DataEmails.Emails == null || DataOffers.ContractOffers == null || DataOffers.TransferOffers == null
                || DataOffers.ContractTransfers == null || DataOffers.RosterBuyouts == null || DataOffers.Pricelist == null
                || sides.Any(id => DataTeams.Get(id) is not { FullStaff: not null, FullSquad: not null })) return false;
            if (!ValidSponsors(home) || !ValidSponsors(destination)) return false;
            reason = "each club needs one CEO";
            var manager = Manager(home);
            var other = Manager(destination);
            if (manager == null || other == null || manager.Id == other.Id || DataStaffs.GetMyStaffByRole(StaffRole.CEO)?.Id != manager.Id
                || DataStaffs.GetByRoleAndTeam(StaffRole.CEO, destination.Id)?.Id != other.Id) return false;

            reason = "could not work out the budgets";
            var leaving = ClubBudget.Settle(DataFinances.Club);
            var leavingAcademy = ClubBudget.Settle(DataFinances.Academy);
            var refunds = ClubBudget.Refunds(sides);
            var balances = new List<(DataTeam Team, int Cash)>();
            foreach (var (id, amount) in refunds)
            {
                if (DataTeams.Get(id) is not { } team) return false;
                balances.Add((team, checked(team._transferBudget + amount)));
            }
            var arriving = ClubBudget.For(destination, refunds);
            var arrivingAcademy = newAcademy == null ? default : ClubBudget.For(newAcademy, refunds);

            reason = "could not guard the save";
            Plugin.Need(Mark("Switch clubs"), typeof(SaveGuard));
            if (!Plugin.IsAttached(typeof(SaveGuard))) return false;
            reason = "could not back up the save";
            SaveWriter.WaitForPendingSave();
            // Refuse a locked save before Create starts a partial backup.
            try { using var file = File.OpenRead(Path.Combine(BackupStorage.GetSlotPath(slot), "SlotData.mpack")); }
            catch (IOException e)
            {
                Plugin.Logger.LogWarning($"Could not read the save before changing clubs. {e.Message}");
                return false;
            }
            var backupId = Guid.NewGuid().ToString("N");
            BackupStorage.Create(backupId, BackupType.Manual, slot, GlobalValues.CurrentDate, home.Name);
            var backup = BackupStorage.GetBackupPath(slot, backupId);
            if (!BackupStorage.IsValidBackupDirectory(backup) || !File.Exists(Path.Combine(backup, "SlotData.mpack"))) return false;

            reason = "club change interrupted, restore the backup";
            recovery = $"{home.Name} ({backupId})";
            _unsafeCareer = GameEvents.Career;
            // A failed listener can leave the old club's debts attached to the new one.
            Before?.Invoke(home, destination);
            foreach (var (team, cash) in balances) team.TransferBudget = cash;
            EndBusiness(sides);
            // Dispose stops tracking goals. A sponsor shared by both clubs has just one set.
            foreach (var sponsor in home.GetSponsors().Snapshot())
                if (!destination.SponsorList.Contains(sponsor.Id)) sponsor.Dispose();
            leaving.Store(home);
            if (oldAcademy != null) leavingAcademy.Store(oldAcademy);

            // RemoveUser knows which club owns the talks. AddUser replaces any CEO still there.
            home.RemoveUser(manager);
            destination.RemoveUser(other);
            Autosaves.MovingTo(destination);
            GlobalValues.SetTeam(destination);
            destination.AddUser(manager);
            home.AddUser(other);
            arriving.Start(DataFinances.Club);
            arrivingAcademy.Start(DataFinances.Academy);
            destination.InitSponsors();

            DataTrainings.Trainings.Clear();
            DataTalks.CloseTalksNobodyCanAnswer();
            foreach (var promise in DataTalks.Promises.Snapshot())
                if (promise != null && !DataTeam.IsOwnedByUser(promise.Author?.TeamId ?? "")) DataTalks.RemovePromise(promise);
            bankruptcy._stage = inactivity._stage = 0;
            bankruptcy._lastWarningDate = inactivity._lastCompetitiveMatchDate = GlobalValues.CurrentDate;
            bankruptcy._isCareerEnded = inactivity._isCareerEnded = false;
            GameEvents.ChangedClub(destination);
            After?.Invoke(home, destination);
            _unsafeCareer = -1;
            reason = "";
            try
            {
                DataFinances.OnChangeBudget?.Invoke();
                foreach (var bar in Resources.FindObjectsOfTypeAll<TopMenuLogoAndName>())
                    if (bar != null) bar.Init();
            }
            catch (Exception e) { Plugin.Logger.LogError($"Could not refresh the club display. {e}"); }
            return true;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Could not move clubs ({reason}). {e}");
            if (recovery != null)
            {
                try
                {
                    NativeUi.Tell(T("Change of club interrupted"),
                        T($"Saving is off until you reload. Restore the last manual backup for {recovery}."));
                }
                catch (Exception notice) { Plugin.Logger.LogError($"Could not show the recovery notice for backup {recovery}. {notice}"); }
            }
            return false;
        }
        finally { _moving = false; }
    }

    private static bool ValidAcademy(DataTeam club, DataTeam? academy) => academy == null
        ? string.IsNullOrEmpty(club.AcademyTeamName)
        : academy.IsAcademy && !academy.IsDisbanded && academy.OriginTeamId == club.Id;

    private static bool ValidSponsors(DataTeam team) => team.SponsorList != null && team.GetSponsors() is { } sponsors
        && sponsors.Count == team.SponsorList.Count && sponsors.Snapshot().All(s => s?.SponsorQuests != null
            && s.SponsorQuests.Snapshot().All(goal => goal?.Quest != null));

    private static void EndBusiness(HashSet<string> sides)
    {
        foreach (var email in DataEmails.Emails.Snapshot())
            if (email is { IsActive: true } && (email.Content?.TryCast<RosterBuyoutContent>() != null
                || email.Content?.TryCast<LawsuitEmailContent>() != null)) DataEmails.Deactivate(email);
        LawsuitEventEngine.Instance._pendingVerdicts.Clear();
        foreach (var invite in Invitations.Pending.ToList()) DataEmails.Deactivate(invite.Email);
        foreach (var pending in Offers.Pending.ToList())
            if (sides.Contains(pending.Offer.TeamInput) || sides.Contains(pending.Offer.TeamOutput)) DataEmails.Deactivate(pending.Email);
        foreach (var list in new[] { DataOffers.ContractOffers, DataOffers.TransferOffers, DataOffers.ContractTransfers })
            foreach (var offer in list.Snapshot())
                if (offer is { IsActiveNegolations: true } && (sides.Contains(offer.TeamInput) || sides.Contains(offer.TeamOutput)))
                {
                    offer.IsActiveNegolations = false; // Invalidates the game's busy player index.
                    list.Remove(offer);
                }
        // The player is always the buyer on a roster buyout. Only the seller is recorded.
        foreach (var bid in DataOffers.RosterBuyouts.Snapshot())
            if (bid is { IsAnswered: false }) DataOffers.RosterBuyouts.Remove(bid);
        foreach (var person in DataOffers.Pricelist.Snapshot())
            if (person != null && sides.Contains(person.TeamId))
            {
                DataOffers.Pricelist.Remove(person);
                DataOffers.ClearPricelistAdded(person.Id);
            }
    }
}
