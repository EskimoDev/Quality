using System;
using System.Collections.Generic;
using System.Linq;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class ReviewTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Tests.BuiltIn("review: first season enters history", Mod, FirstSeason, fresh: true);
        Tests.BuiltIn("review: Home recovers after a stopped skip", Mod, StoppedSkip, fresh: true);
        Tests.BuiltIn("review: allocating wages unlocks Continue", Mod, AllocateWages, fresh: true);
        Tests.BuiltIn("review: a squad change unlocks Continue", Mod, ChangeSquad, fresh: true);
        Tests.BuiltIn("review: a raise with a contractless teammate", Mod, MissingContract, fresh: true);
    }

    private static IEnumerable<Wait> FirstSeason()
    {
        var year = GlobalValues.CurrentDate.Year;
        _ = Seasons.Years;
        yield return Wait.Until(() => Seasons.AllRead, "the first year's empty history to be checked", 10f);
        Same(year.ToString(), string.Join(",", Seasons.Years), "years in a new career");

        string? player = null;
        for (var days = 0; days <= 14 && player == null; days++)
        {
            foreach (var tournament in Ratings.Tournaments(new(year, 1, 1), new(GlobalValues.CurrentDate.Ticks)))
                foreach (var entry in tournament.PlayersStats)
                    if (entry.Value?.Stats is { MapPlayed: > 0 }) player = entry.Key;
            if (player != null || days == 14) break;
            Situation.Clear();
            foreach (var wait in QualityTests.AdvanceWithoutPause(skip: false)) yield return wait;
        }
        Check(player != null, "no player played a map in the first season");
        var before = GlobalValues.CurrentDate;
        try
        {
            // Move the date without simulating a full season. The tournament results came from the game.
            GlobalValues.CurrentDate = new(new DateTime(year + 1, 1, 1).Ticks);
            Check(!Seasons.AllRead, "the first season was marked read before it entered history");
            _ = Seasons.Years;
            yield return Wait.Until(() => Seasons.AllRead, "the first season to be read after New Year", 10f);
            Check(Seasons.Years.Contains(year) && Seasons.Of(player!, year)?.All.Maps > 0, "the first year's tournament results were missing from history");
        }
        finally
        {
            GlobalValues.CurrentDate = before;
            SeasonArchive.Now.Forget(year);
        }
    }

    private static IEnumerable<Wait> StoppedSkip()
    {
        Set(Mod, "Home:Enabled", false);
        GamePages.Open("home");
        yield return BuiltInCommands.PageReady("home", 0.5f);
        Check(!HasPanels(), "Home has panels with the option off");
        Check(Trigger.ScoutTip(), "there is no scout to give a tip");
        var popup = PopupCreator.Instance._popupTransferOffer;
        var calendar = CalendarController.Instance;
        var day = GlobalValues.CurrentDate.Ticks;
        var report = Skips.Last;
        Check(Situation.DayIsHeld() && !popup.gameObject.activeInHierarchy, "the scout tip didn't wait on Ask me");
        calendar.SetButtonActive(false);
        Check(!calendar.IsContinueInteractable, "Continue was usable while the scout tip was waiting on Ask me");
        Set(Mod, "ScoutTips", "Accept");
        try
        {
            calendar.ClickContinue(true);
            yield return Wait.Until(() => popup.gameObject.activeInHierarchy, "the scout's transfer window to open", 5f);
            popup.gameObject.SetActive(false);
            Set(Mod, "Home:Enabled", true);
            yield return Wait.Until(HasPanels, "Home panels after the stopped skip", 5f);
            Same(day, GlobalValues.CurrentDate.Ticks, "the date after the stopped skip");
            Same(report, Skips.Last, "the report after the stopped skip");
        }
        finally { popup.gameObject.SetActive(false); }

        static bool HasPanels() => BuiltInCommands.Active<UnityEngine.RectTransform>().Any(r => r.name == "QualityPanel");
    }

    private static IEnumerable<Wait> AllocateWages()
    {
        var player = BuiltInCommands.Player();
        var (offer, email) = Terms(player);
        var (wages, unallocated) = (DataFinances.WageBudget, DataFinances.UnlocatedBudget);
        try
        {
            DataFinances.WageBudget = 0;
            Set(Mod, "AgreedTerms", "Confirm");
            Check(!Situation.ContinueIsUsable, "unaffordable terms didn't hold Continue");

            GamePages.Open("finances");
            yield return BuiltInCommands.PageReady("finances", 0.5f);
            var finances = BuiltInCommands.Active<FinancesWindow>().Single();
            DataFinances.UnlocatedBudget = 10_000_000;
            finances.TransferAllUnallocatedBudgetTo(BudgetType.WAGE);
            yield return Wait.Until(() => Situation.ContinueIsUsable, "Continue to unlock after allocating wages", 5f);
            Check(email.IsActive && !Booked(offer), "allocating wages confirmed the offer before Continue");

            Set(Mod, "AgreedTerms", "AskMe");
            Situation.DayIsHeld();
            Check(!Situation.ContinueIsUsable && email.IsActive && !Booked(offer), "affordable terms were booked on Ask me");
            Set(Mod, "AgreedTerms", "Confirm");
            Situation.DayIsHeld();
            Check(!email.IsActive && Booked(offer), "Continue didn't book the affordable terms");
        }
        finally
        {
            (DataFinances.WageBudget, DataFinances.UnlocatedBudget) = (wages, unallocated);
            RemoveBooking(offer);
        }
    }

    private static IEnumerable<Wait> ChangeSquad()
    {
        var team = GlobalValues.DataTeam;
        var player = BuiltInCommands.Player();
        var staff = team.GetAllStaffs().Snapshot().First(s => s.Contract is { Salary: > 0 });
        var wageBudget = UserEventEngine.GetFirstTeamPayroll(team).Snapshot().Sum(m => m.Contract?.Salary ?? 0);
        var (offer, email) = Terms(player);
        DataFinances.WageBudget = wageBudget - staff.Contract.Salary;
        Set(Mod, "AgreedTerms", "AskMe");
        try
        {
            team.RemoveUser(staff);
            yield return Wait.Pause(0.15f);
            Check(!Situation.ContinueIsUsable && email.IsActive && !Booked(offer), "removing staff booked terms on Ask me");
        }
        finally { team.AddUser(staff); }

        Set(Mod, "AgreedTerms", "Confirm");
        Check(!Situation.ContinueIsUsable, "the old payroll didn't hold Continue");
        try
        {
            team.RemoveUser(staff);
            yield return Wait.Until(() => Situation.ContinueIsUsable, "Continue to unlock after the squad change", 5f);
            Check(email.IsActive && !Booked(offer), "the squad change confirmed the offer before Continue");
            Situation.DayIsHeld();
            Check(!email.IsActive && Booked(offer), "Continue didn't book the terms after the squad change");
        }
        finally { team.AddUser(staff); RemoveBooking(offer); }
    }

    private static IEnumerable<Wait> MissingContract()
    {
        var player = GlobalValues.DataTeam.GetAllPlayers().Snapshot().First(p => !ContractEngine.IsOnLoan(p));
        var staff = GlobalValues.DataTeam.GetAllStaffs()[0];
        var contract = staff.Contract;
        var before = player.Contract.Salary;
        DataFinances.WageBudget = 10_000_000;
        try
        {
            staff.Contract = null;
            Check(UserEventEngine.GetFirstTeamPayroll(GlobalValues.DataTeam).Snapshot().Any(m => m.Id == staff.Id), "the contractless staff member isn't on the payroll list");
            TalkEventEngine.Instance.CreateDialogBySubject(DialogSubject.wage_demand, player, (before + 500).ToString());
            Situation.DayIsHeld();
            Same(before, player.Contract.Salary, "the salary on Ask me");
            Set(Mod, "WageDemands", "Accept");
            Situation.DayIsHeld();
            Same(before + 500, player.Contract.Salary, "the salary after Continue");
        }
        finally { staff.Contract = contract; }
        yield break;
    }

    private static (ContractOffer Offer, DataEmail Email) Terms(DataPlayer player)
    {
        var team = GlobalValues.DataTeam;
        var offer = new ContractOffer(GlobalValues.CurrentDate.AddDays(3), 24, player, team.Id, player.Contract.Salary, 0, TypeContract.FULLTIME, 0) { Points = 5 };
        DataOffers.ContractOffers.Add(offer);
        var email = new DataEmail(EmailAuthorFactory.CreateBoardOfDirectorsAuthor(team), true, new ContractOfferContent(offer)) { IsActive = true, Subject = "Agreed terms" };
        DataEmails.Add(email);
        return (offer, email);
    }

    private static bool Booked(ContractOffer offer) => DataOffers.ContractTransfers.Snapshot().Any(o => o.UserId == offer.UserId);

    private static void RemoveBooking(ContractOffer offer)
    {
        for (var i = DataOffers.ContractTransfers.Count - 1; i >= 0; i--)
            if (DataOffers.ContractTransfers[i].Pointer == offer.Pointer) DataOffers.ContractTransfers.RemoveAt(i);
    }
}
