using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

internal static class ClubChangeTests
{
    internal static void Register()
    {
        Test("Continue retries an accepted job after inactivity", Retry);
        Test("permanent refusal releases bids", Refusal);
        Test("bankruptcy after switching off", () => Off(true));
        Test("inactivity after switching off", () => Off(false));
        Test("late start", () => Goals(false));
        Test("two years off", () => Goals(true));
        Test("newer and damaged files", Files);
        Test("prepaid sale and loan", Fees);
        Test("claims and court verdicts", Claims);
        Test("interrupted move cannot save", Interrupted);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("clubs change " + name, PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    private static IEnumerable<Wait> Accept(DataTeam next)
    {
        Situation.Clear();
        JobsTests.Enable();
        Emails.Open(JobsTests.Offer(next));
        yield return Wait.Pause(0.4f);
        Click("Accept job");
        JobsTests.Bid(next, false);
    }

    private static IEnumerable<Wait> Retry()
    {
        var old = GlobalValues.TeamId;
        var next = ClubMoveTests.Free();
        foreach (var wait in Accept(next)) yield return wait;
        GlobalValues.ManagerUndismissable = false;
        JobsTests.Fire(false);
        yield return Wait.Pause(0.3f);
        Check(!InactivityEventEngine.Instance.IsCareerEnded && !Situation.DayIsHeld(), "inactivity took away the accepted job");
        SaveWriter.WaitForPendingSave();
        var file = Path.Combine(BackupStorage.GetSlotPath(SlotController.CurrentSlot), "SlotData.mpack");
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(7);
            Check(ClubMove.IsQuietDay(next), "not a quiet day");
            yield return Wait.Until(() => PlusTests.Visible("The backup failed") > 0, "the locked save warning", 5f);
            Same(old, GlobalValues.TeamId, "club while the save was locked");
        }
        var day = GlobalValues.CurrentDate.Date.Ticks;
        CalendarController.Instance.ClickContinue(false);
        yield return Wait.Until(() => GlobalValues.TeamId == next.Id, "Continue to retry the move", 5f);
        Same(day, GlobalValues.CurrentDate.Date.Ticks, "day after retry");
    }

    private static IEnumerable<Wait> Refusal()
    {
        var next = ClubMoveTests.Free();
        foreach (var wait in Accept(next)) yield return wait;
        var ceo = DataStaffs.GetByRoleAndTeam(StaffRole.CEO, next.Id);
        var role = ceo.Role;
        try
        {
            ceo.Role = 0;
            GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(7);
            yield return Wait.Until(() => Letter("Job withdrawn"), "the refusal letter", 5f);
        }
        finally { ceo.Role = role; }
        JobsTests.Bid(next, true);
        Check(!Situation.DayIsHeld(), "refused move still holds Continue");
    }

    private static bool Letter(string subject) => DataEmails.Emails.Snapshot().Any(e => e.Subject == subject);

    private static IEnumerable<Wait> Off(bool bankruptcy)
    {
        Situation.Clear();
        JobsTests.Enable();
        GlobalValues.ManagerUndismissable = false;
        JobsTests.Fire(bankruptcy);
        yield return Wait.Until(() => Letter("Choose your next club"), "the choice after dismissal", 5f);
        JobsTests.Enable(false);
        if (bankruptcy) BankruptcyEventEngine.Instance.NextDay();
        else InactivityEventEngine.Instance.NextDay();
        Check(bankruptcy ? BankruptcyEventEngine.Instance.IsCareerEnded : InactivityEventEngine.Instance.IsCareerEnded,
            "the game could no longer dismiss the manager");
    }

    private static IEnumerable<Wait> Goals(bool gap)
    {
        Situation.Clear();
        GlobalValues.ManagerUndismissable = false;
        Set(PlusTests.Mod, "SackForResults", true);
        JobsTests.Enable(false);
        var year = GlobalValues.CurrentDate.Year;
        GlobalValues.CurrentDate = new(new DateTime(year, gap ? 1 : 7, 1).Ticks);
        GlobalValues.DataTeam.ERS = 100000;
        Check(AnalystEventEngine.WorldPlace(GlobalValues.DataTeam) <= 8, "no Major goal");
        JobsTests.Enable();
        if (gap) JobsTests.Enable(false);
        GlobalValues.DataTeam.ERS = DataTeam.MinERS;
        GlobalValues.CurrentDate = new(new DateTime(year + (gap ? 2 : 1), gap ? 4 : 1, 1).Ticks);
        if (gap) JobsTests.Enable();
        Ask("Jobs", "NewDay");
        Check(!Letter("Goal reached") && !Letter("Goal missed") && !Letter("Choose your next club") && !Situation.DayIsHeld(),
            "judged an incomplete season");
        GlobalValues.CurrentDate = new(new DateTime(GlobalValues.CurrentDate.Year + 1, 1, 1).Ticks);
        Ask("Jobs", "NewDay");
        Check(Letter("Goal reached"), "the next complete season did not count");
        yield break;
    }

    private static IEnumerable<Wait> Files()
    {
        JobsTests.Enable();
        SaveNow();
        var slot = SlotController.CurrentSlot;
        var path = Path.Combine(BackupStorage.GetSlotPath(slot), "Mods", PlusTests.Mod + ".jobs.json");
        foreach (var text in new[] { "{\"Format\":42,\"Joined\":{}}", "{" })
        {
            foreach (var wait in Load(slot, () => File.WriteAllText(path, text))) yield return wait;
            JobsTests.Enable(false);
            JobsTests.Enable();
            SaveNow();
            Same(text, File.ReadAllText(path), "jobs file after saving");
            Check(!File.Exists(path + ".unreadable"), "jobs file treated as an empty career");
        }
    }

    private static IEnumerable<Wait> Fees()
    {
        static DataPlayer? Available(DataTeam team) => team.GetAllPlayers().Snapshot()
            .FirstOrDefault(p => p.TeamId == team.Id && MarketBook.MayAcquire(p) == MarketVerdict.Allowed && p.GetLoanFee(6) > 0);
        var next = ClubMoveTests.Free(t => Available(t) != null);
        var buyer = ClubMoveTests.Free(t => t.Id != next.Id);
        var seller = ClubMoveTests.Free(t => t.Id != next.Id && t.Id != buyer.Id && Available(t) != null);
        var cash = (int)AiEconomyPasses.AnnualBudgetGrant(WorldMath.RoundToInt(next.Rating)) / 2;
        next.TransferBudget = cash;
        var paid = buyer.TransferBudget;
        var received = seller.TransferBudget;
        Book(buyer, next, false);
        Book(next, seller, true);
        Check(buyer.TransferBudget < paid && seller.TransferBudget > received, "no fees booked");
        ClubMoveTests.Move(next);
        Same(paid, buyer.TransferBudget, "buyer's refund");
        Same(received, seller.TransferBudget, "loan fee taken back");
        Same(cash, DataFinances.TransferBudget, "new transfer budget without either fee");
        yield break;

        static void Book(DataTeam buyer, DataTeam seller, bool loan)
        {
            var player = Available(seller)!;
            var fee = loan ? player.GetLoanFee(6) : 123456;
            var months = loan ? 6 : 0;
            var deal = new ContractOffer(GlobalValues.CurrentDate.AddDays(10), loan ? 6 : 24, player, buyer.Id,
                9000, fee, loan ? TypeContract.LOAN : TypeContract.FULLTIME, months);
            AiDealSettlement.SettleAiSigning(buyer, seller, player, deal, fee, loan, months, new());
            Check(DataOffers.ContractTransfers.Contains(deal), "the game did not book the deal");
        }
    }

    private static IEnumerable<Wait> Claims()
    {
        Situation.Clear();
        var court = LawsuitEventEngine.Instance;
        court.SendLawsuit();
        var first = DataEmails.Emails.Snapshot().Last(e => e.IsActive);
        court.GoToCourt(first.Content.Cast<LawsuitEmailContent>());
        DataEmails.Deactivate(first);
        court.SendLawsuit();
        var claim = DataEmails.Emails.Snapshot().Last(e => e.IsActive);
        var due = court._pendingVerdicts.Snapshot().Last().VerdictDate;
        ClubMoveTests.Move(ClubMoveTests.Free());
        Check(!claim.IsActive, "the old claim still needs an answer");
        var mail = DataEmails.Emails.Count;
        GlobalValues.CurrentDate = due.AddDays(1);
        court.CheckPendingVerdicts();
        Same(mail, DataEmails.Emails.Count, "the new club received a verdict");
        yield break;
    }

    internal static void Interrupt(DataTeam next)
    {
        static void FailMove(DataTeam from, DataTeam to) => throw new InvalidOperationException("test interruption");
        ClubMove.After += FailMove;
        try { Check(!ClubMove.TryMove(next, out _), "failed listener did not stop the move"); }
        finally { ClubMove.After -= FailMove; }
        Check(Errors.Take().Single().Contains("test interruption"), "missing interruption error");
        Same(next.Id, GlobalValues.TeamId, "the test did not get past the swap");
    }

    private static IEnumerable<Wait> Interrupted()
    {
        var slot = SlotController.CurrentSlot;
        var old = GlobalValues.TeamId;
        SaveNow();
        Interrupt(ClubMoveTests.Free());
        SaveNow();
        foreach (var wait in Load(slot)) yield return wait;
        Same(old, GlobalValues.TeamId, "the interrupted move was saved");
        var cash = ++DataFinances.TransferBudget;
        SaveNow();
        foreach (var wait in Load(slot)) yield return wait;
        Same(cash, DataFinances.TransferBudget, "saving after reloading");
    }
}
