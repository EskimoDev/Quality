using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusPlaceTests;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

internal static partial class PlanTests
{
    private const string SaleLetter = "Payment from the sale of ";

    internal static void RegisterSales()
    {
        Test("sold on the 25th", SoldOn25th);
        Test("sold through a release clause", ClauseSale);
        Test("sold after a loan", LoanSale);
        Test("an academy sale and a missing credit", NoCredit);
        Test("a loan, renewal, release and retirement", NoSale);
        Test("two core sales and the older file", CoreSales);
        Test("a sale in parts with late payments", PartialSale);
        Test("a failed sale payment and the 25th", FailedSale);
        Test("a sale receipt without a note", BareSale);
        Test("a sale and a monthly receipt together", SaleAndMonthly);
        Test("a late payment paid by a sale and the older file", SplitPayment);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("plus: payment plans, " + name, Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    private static Dictionary<string, int> Sales(object plan) => Read<Dictionary<string, int>>(plan, "Sales");
    private static object Member(object plan, int index) => Read<IList>(plan, "Players")[index]!;
    private static bool Settled(object plan, int index = 0) => Read<bool>(Member(plan, index), "Settled");
    private static DataTeam OtherSeller(DataTeam buyer) => Experiments.Rivals().First(t =>
        !t.IsAcademy && !t.IsDisbanded && !DataTeam.IsOwnedByUser(t) && t.Id != buyer.Id);

    private static IEnumerable<Wait> SoldOn25th()
    {
        Enable();
        Set(Mod, "PaymentPlans", false); // Already running.
        ToThe24th();
        var buyer = PlusClauseTests.Buyer();
        var seller = OtherSeller(buyer);
        var theirs = seller.TransferBudget;
        var players = Players(2);
        var player = players[1];
        Budgets(0, 0);
        Others(0);
        var other = Put(seller, 150_000, offer: "earlier");
        var plan = Put(seller, 150_000, players: new[] { player });
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        var deal = Offer(player, buyer.Id);
        deal.TransferPrice = 100_000;
        try
        {
            CalendarController.IsDayBeingComputed = true;
            OfferLifecycle.CompleteAiBuyerSellerSideTransfer(deal);
            Same(buyer.Id, player.TeamId, "the buyer");
            Same(100_000, Sales(plan)[player.Id], "the fee noted while the day is worked out");
            Same((100_000, theirs, 0), (DataFinances.TransferBudget, seller.TransferBudget, Receipts().Count), "before the day ends");
            Check(!Settled(plan) && Mails(SaleLetter) == 0, "settled or wrote a letter during the day");
        }
        finally { CalendarController.IsDayBeingComputed = false; }
        DayAdvance.HasBegun();
        Same((0, theirs + 100_000), (DataFinances.TransferBudget, seller.TransferBudget), "both clubs after the sale");
        Same("75000, late 75000/0/0, booked 1", Of(other), "the earlier plan after the sale took priority");
        Same("0, late 50000/0/0, booked 2", Of(plan), "only the remainder came due");
        Check(Settled(plan) && Sales(plan).Count == 0, "the sale is still waiting");
        var receipt = Receipts().Single();
        Same((-100_000, FinanceType.TRANSFER, BudgetType.TRANSFER), (receipt.Amount, receipt.TypeTransaction, receipt.TypeBudget), "the sale payment");
        Check(receipt.Description.EndsWith("[QP:plan:offer-1:2:s:100000]"), $"the receipt is {receipt.Description}");
        DayAdvance.HasBegun();
        Same(1, Mails(SaleLetter), "letters for the sale");
        Check(AnyLetter(SaleLetter + player.Nick, $"{Money(100_000)} of the fee for {Emails.Link(player)} went to {Emails.Link(seller)}"), "wrong sum, player or seller in the letter");
        yield break;
    }

    private static IEnumerable<Wait> ClauseSale()
    {
        var player = PlusClauseTests.Ours();
        var buyer = PlusClauseTests.Buyer();
        var seller = OtherSeller(buyer);
        var theirs = seller.TransferBudget;
        var plan = Put(seller, 45_000, next: 40, players: new[] { player });
        Budgets(0, 0);
        Others(0);
        PlusClauseTests.Bid(player, buyer);
        Days(7);
        Same(0, Sales(plan).Count, "sales at agreement");
        PlusClauseTests.Finish(player);
        Same((buyer.Id, 60_000, 60_000), (player.TeamId, DataFinances.TransferBudget, Sales(plan)[player.Id]), "the move before settlement");
        DayAdvance.HasBegun();
        Days(1);
        Same((15_000, theirs + 45_000, 0), (DataFinances.TransferBudget, seller.TransferBudget, Plans().Count), "surplus, credit and plans");
        Same(-45_000, Receipts().Single().Amount, "only the outstanding debt");
        Same((1, 0), (Mails(Finished), Mails(SaleLetter)), "one letter when the sale ends the plan");
        Check(AnyLetter(Finished + " " + player.Nick, Money(45_000) + " of the fee"), "the last letter doesn't explain the sale");
        yield break;
    }

    private static IEnumerable<Wait> LoanSale()
    {
        var (player, borrower, price) = PlusLoanTests.LentOut();
        var seller = OtherSeller(borrower);
        var theirs = seller.TransferBudget;
        var plan = Put(seller, 900_000, next: 20, players: new[] { player });
        Others(0);
        var paid = Math.Min(price, 900_000);
        PlusLoanTests.LastDay(player);
        Check(PlusLoanTests.IsAt(player, borrower), "the borrower didn't buy");
        Same((price / 10 + price - paid, price - price / 10, theirs + paid),
            (DataFinances.TransferBudget, borrower.TransferBudget, seller.TransferBudget), "club, borrower and original seller after buying");
        Same(-paid, Receipts().Single().Amount, "the option price towards the plan");
        Check(Settled(plan) && Sales(plan).Count == 0, "the option didn't settle the player");
        yield break;
    }

    private static IEnumerable<Wait> NoCredit()
    {
        Enable();
        var players = Players(3);
        var buyer = PlusClauseTests.Buyer();
        var seller = OtherSeller(buyer);
        var academy = Experiments.Academy();
        var reserve = academy.GetAllPlayers().Snapshot().First(p => !p.Retired && !ContractEngine.IsOnLoan(p));
        if (reserve.Contract is not { IsContract: true }) ComingUpTests.Hire(reserve);
        players[0] = reserve;
        var plan = Put(seller, 900_000, next: 20, players: players);
        var ledger = DataFinances.LedgerOfUserSquad(academy);
        var academyBefore = ledger.TransferBudget;
        var deal = Offer(reserve, buyer.Id);
        deal.TransferPrice = 40_000;
        OfferLifecycle.CompleteAiBuyerSellerSideTransfer(deal);
        Same((buyer.Id, academyBefore + 40_000), (reserve.TeamId, ledger.TransferBudget), "the academy sale");
        // Another player's credit for the same amount and a loan credit for this player are no proof of a sale.
        FinancesEventEngine.Instance.FinanceOperation(40_000, FinanceType.TRANSFER, Emails.Link(players[2]), DataFinances.Club);
        FinancesEventEngine.Instance.FinanceOperation(40_000, FinanceType.LOAN, Emails.Link(players[1]), DataFinances.Club);
        var missing = Offer(players[1], buyer.Id);
        missing.TransferPrice = 40_000;
        ContractEngine.CreateNewContractPlayer(missing);
        Same(buyer.Id, players[1].TeamId, "the move without a credit");
        Same(0, Sales(plan).Count, "sales noted without a club transfer credit");
        Days(1);
        Same(("900000, late , booked 1", 0), (Of(plan), Receipts().Count), "debt and receipts without a credit");
        yield break;
    }

    private static IEnumerable<Wait> NoSale()
    {
        Enable();
        var players = Players(4);
        var buyer = PlusClauseTests.Buyer();
        var plan = Put(OtherSeller(buyer), 900_000, next: 20, players: players);
        var loan = new ContractOffer(GlobalValues.CurrentDate, 6, players[0], buyer.Id, 5_000, 10_000, TypeContract.LOAN, 6) { TeamOutput = GlobalValues.TeamId };
        OfferLifecycle.CompleteAiBuyerSellerSideTransfer(loan);
        Check(ContractEngine.IsOnLoan(players[0]), "the loan didn't start");
        ContractEngine.CreateNewContractPlayer(Offer(players[1], GlobalValues.TeamId));
        ContractEngine.Instance.FirePlayer(players[2]);
        RetirementRoll.ForceRetire(players[3]);
        yield return Wait.Pause(0.2f);
        Check(players[1].TeamId == GlobalValues.TeamId && !players[2].Contract.IsContract && players[3].Retired, "the moves didn't happen");
        Days(1);
        Same(("900000, late , booked 1", 0, 0), (Of(plan), Sales(plan).Count, Receipts().Count), "debt, sales and bookings");
        Check(!Enumerable.Range(0, 4).Any(i => Settled(plan, i)), "a player was settled without a sale");
    }

    private static IEnumerable<Wait> CoreSales()
    {
        Enable();
        var players = Players(3);
        var buyer = PlusClauseTests.Buyer();
        buyer.TransferBudget = 2_000_000;
        var seller = OtherSeller(buyer);
        var (id, theirs) = (seller.Id, seller.TransferBudget);
        var plan = Put(seller, 900_000, next: 20, players: players);
        Member(plan, 1).GetType().GetProperty("Value")!.SetValue(Member(plan, 1), 2_000_000);
        Budgets(0, 0);
        Others(0);
        SaveNow();
        var early = File.ReadAllBytes(PathHere);
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        foreach (var (index, fee) in new[] { (2, 60_000), (1, 1_000_000) })
        {
            var deal = Offer(players[index], buyer.Id);
            deal.TransferPrice = fee;
            OfferLifecycle.CompleteAiBuyerSellerSideTransfer(deal);
        }
        Same(2, Sales(plan).Count, "sales before the day ended");
        DayAdvance.HasBegun();
        // The first fee fell short. The second player carries two thirds of the remaining 840,000.
        Same("-60000 -560000", string.Join(" ", Receipts().Select(t => t.Amount)), "both payments in order of sale");
        CheckPlan();
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot, () => File.WriteAllBytes(PathHere, early))) yield return wait;
        plan = Plans()[0]!;
        CheckPlan();
        Ask("PaymentPlans", "Recover");
        Days(1);
        CheckPlan();

        void CheckPlan()
        {
            Same("280000, late , booked 3", Of(plan), "the debt of the core");
            Same((false, true, true, 0), (Settled(plan), Settled(plan, 1), Settled(plan, 2), Sales(plan).Count), "who is settled and what waits");
            Same((440_000, theirs + 620_000, 2, 2), (DataFinances.TransferBudget, DataTeams.Get(id).TransferBudget, Receipts().Count, Mails(SaleLetter)), "both budgets, receipts and letters");
        }
    }

    private static IEnumerable<Wait> PartialSale()
    {
        Enable();
        var seller = Seller();
        var theirs = seller.TransferBudget;
        var players = Players(3);
        var id = players[1].Id;
        var plan = Put(seller, 900_000, next: 20, late: (Monthly, 17, 3_750), players: players);
        Sales(plan)[id] = 500_000; // Equal shares of 978,750. Only 326,250 of the fee belongs to the plan.
        Budgets(30_000, 100_000);
        Others(-130_000);
        Days(1);
        Same((500_000, false, 0), (Sales(plan)[id], Settled(plan, 1), Receipts().Count), "nothing available");
        Others(-80_000);
        Days(1);
        Same(((0, 80_000), theirs + 50_000), (Budgets(), seller.TransferBudget), "only what all five budgets allow");
        Same("900000, late 28750/19/0, booked 2", Of(plan), "the fee and part of the oldest payment");
        Same((276_250, false), (Sales(plan)[id], Settled(plan, 1)), "the part still to come");

        Plans().Clear(); // The old file knows neither the sale nor the partial booking.
        plan = Put(seller, 900_000, next: 20, late: (Monthly, 19, 3_750), players: players);
        Ask("PaymentPlans", "Recover");
        Same("900000, late 28750/19/0, booked 2", Of(plan), "the part recovered from the books");
        Same((276_250, false, 1), (Sales(plan)[id], Settled(plan, 1), Mails(SaleLetter)), "the recovered remainder and letters");
        Budgets(400_000, 0);
        Others(0);
        DayAdvance.HasBegun();
        Same(1, Receipts().Count, "no second attempt today");
        Days(1);
        Same("652500, late , booked 3", Of(plan), "after the rest of the share");
        Same((123_750, theirs + 326_250, 0, true), (DataFinances.TransferBudget, seller.TransferBudget, Sales(plan).Count, Settled(plan, 1)), "the old cap after both payments");
        Same("-50000 -276250", string.Join(" ", Receipts().Select(t => t.Amount)), "the two parts");
        yield break;
    }

    private static IEnumerable<Wait> FailedSale()
    {
        PatchBooking();
        Enable();
        ToThe24th();
        var seller = Seller();
        var theirs = seller.TransferBudget;
        var plan = Put(seller, 150_000);
        var id = Players(1).Single().Id;
        Sales(plan)[id] = 40_000;
        Budgets(10_000, 150_000);
        Others(0);
        try
        {
            _fails = true;
            Days(1);
        }
        finally { _fails = false; }
        Same(1, Errors.Take().Count, "one failed booking, no attempt at the monthly payment");
        Same(((10_000, 150_000), theirs, 0, 0), (Budgets(), seller.TransferBudget, Receipts().Count, Mails(SaleLetter)), "both pots, seller, bookings and letters");
        Same((40_000, false, "75000, late 75000/0/0, booked 1"), (Sales(plan)[id], Settled(plan), Of(plan)), "nothing lost");
        Days(1);
        Same("-40000 -35000", string.Join(" ", Receipts().Select(t => t.Amount)), "sale before the rest of the late payment");
        Same(("75000, late , booked 3", true, 0), (Of(plan), Settled(plan), Sales(plan).Count), "after the retry");
        Same(((0, 85_000), theirs + Monthly, 1), (Budgets(), seller.TransferBudget, Mails(SaleLetter)), "the budgets and letters after the retry");
        yield break;
    }

    private static IEnumerable<Wait> BareSale()
    {
        Enable();
        var seller = Seller();
        Budgets(200_000, 0);
        var plan = Put(seller, 150_000, next: 20);
        Sales(plan)[Players(1).Single().Id] = 90_000;
        FinancesEventEngine.Instance.FinanceOperation(-40_000, FinanceType.TRANSFER, "Test [QP:plan:offer-1:2:s:40000]", DataFinances.Club);
        var before = (Budgets(), seller.TransferBudget, Receipts().Count);
        Ask("PaymentPlans", "Recover");
        Days(1);
        Same(("110000, late , booked 2", true, 0), (Of(plan), Settled(plan), Sales(plan).Count), "only the receipt sum with a stale sale");
        Same(before, (Budgets(), seller.TransferBudget, Receipts().Count), "no second payment");
        Same(0, Mails(SaleLetter), "no second letter");
        yield break;
    }

    private static IEnumerable<Wait> SaleAndMonthly()
    {
        Enable();
        ToThe24th();
        var seller = Seller();
        var theirs = seller.TransferBudget;
        Budgets(200_000, 0);
        Others(0);
        var old = Put(seller, 180_000);
        Plans().Remove(old);
        var plan = Put(seller, 180_000);
        Sales(plan)[Players(1).Single().Id] = 40_000;
        Days(1);
        var receipts = Receipts();
        Check(receipts.Count == 2 && receipts[0].Description.EndsWith("[QP:plan:offer-1:2:s:40000]")
            && receipts[1].Description.EndsWith("[QP:plan:offer-1:3:m:75000]"), "the sale and monthly receipts are missing or out of order");
        Same("65000, late , booked 3", Of(plan), "the balance after both payments");
        Plans().Clear();
        Plans().Add(old);
        Ask("PaymentPlans", "Recover");
        Same((Of(plan), Next(plan), true), (Of(old), Next(old), Settled(old)), "the plan recovered without a sale in the file");
        Days(1);
        Same((85_000, theirs + 115_000, 2, 1), (DataFinances.TransferBudget, seller.TransferBudget, Receipts().Count, Mails(SaleLetter)), "the day after recovery");
        yield break;
    }

    /// <summary>A sale pays a part of a late payment, and a monthly receipt the rest. The older file knows neither, nor that the payment came due.</summary>
    private static IEnumerable<Wait> SplitPayment()
    {
        Enable();
        var seller = Seller();
        Others(0);
        var old = Put(seller, 900_000);
        Plans().Remove(old);
        var plan = Put(seller, 900_000);
        Budgets(0, 0);
        Days(1);
        Same("825000, late 75000/0/0, booked 1", Of(plan), "the missed payment");
        Sales(plan)[Players(1).Single().Id] = 50_000;
        Budgets(50_000, 0);
        Days(1);
        Same("825000, late 25000/1/0, booked 2", Of(plan), "the rest of it after the sale");
        Budgets(25_000, 0);
        Days(1);
        Same("825000, late , booked 3", Of(plan), "the plan after the rest was paid");
        Same("-50000 -25000", string.Join(" ", Receipts().Select(t => t.Amount)), "the two receipts");

        Plans().Clear();
        Plans().Add(old);
        var before = (Budgets(), seller.TransferBudget, Receipts().Count);
        for (var time = 1; time <= 2; time++)
        {
            Ask("PaymentPlans", "Recover");
            Same((Of(plan), Next(plan)), (Of(old), Next(old)), $"the older plan after comparing {time} times");
        }
        Same(before, (Budgets(), seller.TransferBudget, Receipts().Count), "the budgets and bookings after comparing");

        // Less than one payment is left after the sale, so the one that comes due looks like the last.
        Plans().Clear();
        Budgets(200_000, 0);
        plan = Put(seller, 110_000, offer: "offer-2");
        var next = Next(plan);
        foreach (var receipt in new[] { "2:s:50000", "3:m:25000" })
            FinancesEventEngine.Instance.FinanceOperation(-int.Parse(receipt.Split(':')[2]), FinanceType.TRANSFER, $"Test [QP:plan:offer-2:{receipt}]", DataFinances.Club);
        Ask("PaymentPlans", "Recover");
        Same(("35000, late , booked 3", next.AddMonths(1)), (Of(plan), Next(plan)), "what is left for the last 25th, and its day");
        Check(Read<bool>(plan, "Valid"), "the file with this plan would be refused");
        yield break;
    }
}
