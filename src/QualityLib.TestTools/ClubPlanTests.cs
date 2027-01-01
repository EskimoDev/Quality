using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusOfferTests;
using static QualityLib.TestTools.PlusPlaceTests;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>Other clubs that pay for your players in parts. The bids, the moves and the bookings are the game's own.</summary>
internal static class ClubPlanTests
{
    private const string Rules = "ClubPlans", Option = "ClubPaymentPlans", Own = "PaymentPlans";

    internal static void Register()
    {
        TestCommands.Register("clubplan", "clubplan: another club bids for one of your players with a payment plan. It gets the money for it. This changes the open career.", Command);
        Test("a large bid comes with a plan in some cases", Large);
        Test("a price the club can't pay at once", Dear);
        Test("nothing with the option off", Off);
        Test("accept, then three months to the dollar", Accepted);
        Test("decline and ask for cash", OtherAnswers);
        Test("saved between two payments, and an older save", Saved);
        Test("the books are ahead of the file", Ahead);
        Test("a missing offer, agreement and move", Missing);
        Test("a future agreement and a future payment", Future);
        Test("before the bid and after asking for cash", NoDebt);
        Test("a late club after loading either file", Behind);
        Test("a payment short on move day", Short);
        Test("a late fee and a resale on the 25th", SaleDay);
        Test("the last dollars in either save order", Last);
        Test("a move and resale with contracts off", Away);
        Test("the same plan in two slots", Copy);
        Test("a Monday clause in either save order", Monday);
        Test("late, 5% more, stopped and paid", Late);
        Test("sold on", SoldOn);
        Test("switched off and on again", Resting);
        Test("beside your own plan", Beside);
        Test("the format of the file", Format);
        Test("a damaged entry stops only these plans", Damaged);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("clubs plans: " + name, PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    private static void Command(string[] words)
    {
        Check(InCareer, "open a test career first");
        if (words.Length > 0) TestCommands.Fail("use clubplan");
        OpenLetter();
    }

    internal static PendingOffer OpenLetter()
    {
        On(Own, Option, "OfferPage");
        var (player, buyer, rate) = Prepare();
        var plan = Offered(player, buyer, rate);
        var bid = BidFor(player) ?? throw new TestFailed("the bid disappeared");
        Emails.Open(bid.Email);
        TestCommands.Print($"{buyer.Name} bid ${Read<int>(plan, "Cash"):N0} for {player.Nick}, or ${Read<int>(plan, "Total"):N0}: {Of(plan)}");
        return bid;
    }

    // The situation

    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;
    internal static IList TheirPlans() => (IList)Ask(Store, "get_TheirPlans")!;
    private static object Only() => TheirPlans().Count == 1 ? TheirPlans()[0]! : throw new TestFailed($"there are {TheirPlans().Count} plans of clubs, not one");
    private static int Mine { get => DataFinances.TransferBudget; set => DataFinances.TransferBudget = value; }

    private static string Of(object plan) => $"{Read<int>(plan, "First")} first, {Read<int>(plan, "Months")} x {Read<int>(plan, "Monthly")}, {Read<int>(plan, "Left")} left, {Read<IList>(plan, "Late").Count} late, booked {Read<int>(plan, "Booked")}";

    private static PendingOffer? BidFor(DataPlayer player) => Offers.Pending.SingleOrDefault(o => o.Kind == OfferKind.BidForYours && o.Offer.UserId == player.Id);
    internal static List<DataTransaction> Receipts() => DataFinances.Club.Transactions.Snapshot().Where(t => t.Description?.Contains("[QP:owed:") == true).ToList();

    /// <summary>A player of yours, a club that may buy them, and what the game thinks they are worth to it.</summary>
    private static (DataPlayer Player, DataTeam Buyer, int Rate) Prepare(string except = "")
    {
        var ours = GlobalValues.DataTeam;
        var found = Players(20).Where(p => !p.WillRetire && ours.MainSquad.Contains(p.Id) && !DataOffers.HasActiveNegotiations(p))
            .Select(p => (Player: p, Rate: SellingTeamWillingnessCalculator.GetEffectiveMarketRate(p, ours))).Where(p => p.Rate >= 300_000).OrderBy(p => p.Rate).FirstOrDefault();
        SkipIf(found.Player == null, "use a baseline with a player worth $300,000");
        found.Player!.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        var buyer = PlusClauseTests.Buyer(except, club => (long)Ask(Rules, "GiftOf", club)! >= found.Rate / 8);
        return (found.Player, buyer, found.Rate);
    }

    /// <summary>A bid of 90% of the rate, with a plan. Without the chance the option leaves it to.</summary>
    private static object Offered(DataPlayer player, DataTeam buyer, int rate)
    {
        var (price, before) = (rate / 10 * 9, TheirPlans().Count);
        buyer.TransferBudget = price * 2; // Not a large bid, so no plan comes by chance.
        PlusClauseTests.Bid(player, buyer, price);
        var bid = BidFor(player) ?? throw new TestFailed("the game made no bid");
        Same(before, TheirPlans().Count, "plans with a small bid");
        Check((bool)Ask(Rules, "Propose", bid)!, "the club offered no plan");
        Same(before + 1, TheirPlans().Count, "plans after the offer");
        return TheirPlans()[before]!;
    }

    // The buyer can afford the plan, but the player can still refuse the club or make demands.
    // Stop at agreement. On move day AlwaysAccepted would also give the buyer any missing money.
    private static void FinishSale(DataPlayer player)
    {
        var deal = DataOffers.ContractTransfers.Snapshot().Single(o => o._isActiveNegolations && o.UserId == player.Id);
        bool Yes(ContractOffer offer) => offer.Id == deal.Id && !offer.PlayerDemandResolved;
        Negotiations.AlwaysAccepted += Yes;
        try { ClauseMarketTests.Arrive(player); }
        finally { Negotiations.AlwaysAccepted -= Yes; }
        Same(deal.TeamInput, player.TeamId, "the player's club after the sale");
    }

    /// <summary>The player has moved, and the plan runs.</summary>
    internal static (object Plan, string Player, DataTeam Buyer) Running(string except = "")
    {
        On(Own, Option);
        var (player, buyer, rate) = Prepare(except);
        var plan = Offered(player, buyer, rate);
        Ask(Rules, "Accept", Read<string>(plan, "Offer"));
        FinishSale(player);
        Same("Running", Read<object>(plan, "State").ToString(), "the plan after the move");
        Same(buyer.Id, player.TeamId, "the player's club");
        DayAdvance.HasBegun(); // The letter, without crossing the first 25th.
        buyer.TransferBudget = 5_000_000;
        return (plan, player.Id, buyer);
    }

    /// <summary>To the day after the next 25th.</summary>
    internal static void PastThe25th()
    {
        do Days(1);
        while (Today.Day != 25);
        Days(1);
    }

    private static void SumsFit(object plan, int ask, int cash)
    {
        var (total, first, months, monthly, worth) = (Read<int>(plan, "Total"), Read<int>(plan, "First"), Read<int>(plan, "Months"), Read<int>(plan, "Monthly"), Read<int>(plan, "Worth"));
        Same(cash, Read<int>(plan, "Cash"), "the bid in cash");
        Check(worth >= ask - 1_000 && worth > cash && worth < total, $"the plan is worth {worth}, for a price of {ask} and {cash} in cash");
        Check(first >= total * 0.299 && first <= total * 0.501, $"{first} of {total} is paid first");
        Check(months is 12 or 24, $"the plan takes {months} months");
        Same((total - first) / months, monthly, "the monthly payment");
    }

    // The tests

    private static IEnumerable<Wait> Large()
    {
        On(Own, Option);
        var (player, buyer, rate) = Prepare();
        var price = rate / 10 * 9;
        buyer.TransferBudget = (int)(price / 0.55);
        var (with, without) = (0, 0);
        for (var i = 0; i < 60 && (with == 0 || without == 0); i++)
        {
            PlusClauseTests.Bid(player, buyer, price);
            var bid = BidFor(player) ?? throw new TestFailed("the game made no bid");
            Same(price, bid.Price, "the bid in cash");
            if (TheirPlans().Count == 0) without++;
            else
            {
                with++;
                SumsFit(Only(), (int)(price * 1.05), price);
                Check(bid.Email.BodyBeforeContent.Contains("in parts"), "the letter doesn't name the plan");
            }
            PlusClauseTests.CloseOrdinary(player);
            Ask(Rules, "Follow");
            Same(0, TheirPlans().Count, "plans after the bid is gone");
        }
        Check(with > 0 && without > 0, $"{with} bids with a plan and {without} without");
        yield break;
    }

    /// <summary>The club bids half of the rate and hears the whole one, which is more than 60% of its budget.</summary>
    private static ContractOffer Haggle(DataPlayer player, DataTeam buyer, int rate, int ask)
    {
        buyer.TransferBudget = (int)(rate * 1.2);
        PlusClauseTests.Bid(player, buyer, rate / 2);
        var bid = BidFor(player) ?? throw new TestFailed("the game made no bid");
        Same(0, TheirPlans().Count, "plans with a small bid");
        DataEmails.Deactivate(bid.Email);
        ContractEngine.Instance.SendUserCounterTransferOfferAsSeller(bid.Offer, ask, bid.Offer.TransferDate, TypeContract.FULLTIME, 0);
        var sent = DataOffers.TransferOffers.Snapshot().Last(o => o._isActiveNegolations && o.UserId == player.Id);
        Same(ask, sent.TransferPrice, "the price you asked");
        OfferResponseEngine.CreateAIResponseToUserCounterEmail(ContractEngine.Instance, sent);
        return sent;
    }

    private static IEnumerable<Wait> Dear()
    {
        On(Own, Option);
        var (player, buyer, rate) = Prepare();
        Haggle(player, buyer, rate, rate);
        SumsFit(Only(), rate, rate / 2);
        var bid = BidFor(player) ?? throw new TestFailed("no letter came with the plan");
        Same((rate / 2, Read<string>(Only(), "Offer")), (bid.Price, bid.Offer.Id), "the bid beside the plan");

        // Far more than the game would let the club agree to.
        PlusClauseTests.CloseOrdinary(player);
        Ask(Rules, "Follow");
        Haggle(player, buyer, rate, rate * 10);
        Same(0, TheirPlans().Count, "plans for ten times the value");
        yield break;
    }

    private static IEnumerable<Wait> Off()
    {
        On(Own);
        Set(Mod, Option, false);
        var (player, buyer, rate) = Prepare();
        for (var i = 0; i < 20; i++)
        {
            buyer.TransferBudget = (int)(rate / 0.55);
            PlusClauseTests.Bid(player, buyer, rate);
            Same(0, TheirPlans().Count, "plans with the option off");
            Check(BidFor(player) is { } bid && !(bool)Ask(Rules, "Propose", bid)!, "the bid is missing or got a plan");
            PlusClauseTests.CloseOrdinary(player);
        }
        Haggle(player, buyer, rate, rate);
        Same(0, TheirPlans().Count, "plans after your price with the option off");
        yield break;
    }

    private static IEnumerable<Wait> Accepted()
    {
        On(Own, Option);
        var (player, buyer, rate) = Prepare();
        var plan = Offered(player, buyer, rate);
        var (first, monthly, total) = (Read<int>(plan, "First"), Read<int>(plan, "Monthly"), Read<int>(plan, "Total"));
        Ask(Rules, "Accept", Read<string>(plan, "Offer"));
        Check(BidFor(player) == null, "the bid still waits for an answer");
        var (mine, theirs) = (Mine, buyer.TransferBudget);
        FinishSale(player);
        Same((mine + first, theirs - first), (Mine, buyer.TransferBudget), "both budgets after the move");
        Same(total, player.Contract.History.Snapshot().Last(o => o.Id == Read<string>(plan, "Offer")).TransferPrice, "the price in the history");
        DayAdvance.HasBegun();
        Same(1, Mails("Payment plan for " + player.Nick), "letters with the first day");

        buyer.TransferBudget = 5_000_000;
        mine = Mine;
        for (var month = 1; month <= 3; month++)
        {
            PastThe25th();
            DayAdvance.HasBegun(); // The same day again.
            Same((mine + month * monthly, 5_000_000 - month * monthly), (Mine, buyer.TransferBudget), $"both budgets after {month} payments");
            Same(month, Receipts().Count, "bookings");
        }
        Check(Receipts().All(t => t.Amount == monthly && t.TypeTransaction == FinanceType.TRANSFER && t.TypeBudget == BudgetType.TRANSFER), "a booking has another sum or kind");
        Same(total - first - 3 * monthly, Read<int>(plan, "Left"), "what is left");
        yield break;
    }

    private static IEnumerable<Wait> OtherAnswers()
    {
        On(Own, Option);
        var (player, buyer, rate) = Prepare();
        var plan = Offered(player, buyer, rate);
        var cash = Read<int>(plan, "Cash");
        Ask(Rules, "AskCash", Read<string>(plan, "Offer"));
        Same(0, TheirPlans().Count, "plans after asking for cash");
        var bid = BidFor(player) ?? throw new TestFailed("the bid in cash is gone");
        Same(cash, bid.Price, "the bid in cash");
        Check(!bid.Email.BodyBeforeContent.Contains("in parts"), "the letter still names the plan");

        PlusClauseTests.CloseOrdinary(player);
        plan = Offered(player, buyer, rate);
        Ask(Rules, "Decline", Read<string>(plan, "Offer"));
        Check(TheirPlans().Count == 0 && BidFor(player) == null, "the bid or its plan is still there");
        Check(!DataOffers.ReturnIsUserInTransfers(player), "the player leaves after a no");
        yield break;
    }

    private static IEnumerable<Wait> Saved()
    {
        var (plan, _, buyer) = Running();
        var (monthly, id) = (Read<int>(plan, "Monthly"), buyer.Id);
        PastThe25th();
        var (state, mine, theirs) = (Of(plan), Mine, buyer.TransferBudget);
        SaveNow();
        PastThe25th(); // Lost with the older save.
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        Same(state, Of(Only()), "the plan after loading");
        Same((mine, theirs), (Mine, DataTeams.Get(id).TransferBudget), "both budgets after loading");
        PastThe25th();
        Same((mine + monthly, theirs - monthly), (Mine, DataTeams.Get(id).TransferBudget), "both budgets after the next payment");
        Same(2, Receipts().Count, "bookings");
    }

    private static IEnumerable<Wait> Ahead()
    {
        var (plan, _, buyer) = Running();
        var id = buyer.Id;
        SaveNow();
        var older = File.ReadAllBytes(PathHere);
        PastThe25th();
        PastThe25th();
        var (state, mine, theirs) = (Of(plan), Mine, buyer.TransferBudget);
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot, () => File.WriteAllBytes(PathHere, older))) yield return wait;
        Same(state, Of(Only()), "the plan with an older file");
        Days(1);
        Same((mine, theirs, 2), (Mine, DataTeams.Get(id).TransferBudget, Receipts().Count), "both budgets and the bookings");
    }

    private static byte[] Earlier(string? backup = null)
    {
        SaveNow();
        if (backup != null) BackupStorage.Create(backup, BackupType.Manual, SlotController.CurrentSlot, GlobalValues.CurrentDate, "Quality test");
        return File.ReadAllBytes(PathHere);
    }

    private static IEnumerable<Wait> Mixed(byte[]? older = null, string? backup = null)
    {
        SaveNow();
        var slot = SlotController.CurrentSlot;
        var file = older ?? File.ReadAllBytes(PathHere);
        foreach (var wait in Load(slot, () =>
        {
            if (backup != null) Check(BackupStorage.Restore(backup, slot), "the game couldn't restore its backup");
            File.WriteAllBytes(PathHere, file);
        })) yield return wait;
    }

    private static void Paid(string club, int mine, int theirs, int sum, int count) =>
        Same((mine + sum, theirs - sum, count), (Mine, DataTeams.Get(club).TransferBudget, Receipts().Count), "both budgets and receipts");

    private static IEnumerable<Wait> Missing()
    {
        On(Own, Option);
        var before = Earlier();
        var (player, buyer, rate) = Prepare();
        var plan = Offered(player, buyer, rate);
        var (id, club, offer) = (player.Id, buyer.Id, Read<string>(plan, "Offer"));
        var (first, monthly) = (Read<int>(plan, "First"), Read<int>(plan, "Monthly"));
        var (mine, theirs) = (Mine, buyer.TransferBudget);
        foreach (var wait in Mixed(before)) yield return wait;
        Ask(Rules, "Accept", offer);
        foreach (var wait in Mixed(before)) yield return wait;
        Paid(club, mine, theirs, 0, 0);
        FinishSale(DataPlayers.Get(id));
        Same(club, DataPlayers.Get(id).TeamId, "the club after loading the agreement");
        foreach (var wait in Mixed(before)) yield return wait;
        Paid(club, mine, theirs, first, 0);
        PastThe25th();
        Paid(club, mine, theirs, first + monthly, 1);
    }

    private static IEnumerable<Wait> Future()
    {
        On(Own, Option);
        var (player, buyer, rate) = Prepare();
        var plan = Offered(player, buyer, rate);
        var (id, club, offer) = (player.Id, buyer.Id, Read<string>(plan, "Offer"));
        var (mine, theirs) = (Mine, buyer.TransferBudget);
        var (first, monthly) = (Read<int>(plan, "First"), Read<int>(plan, "Monthly"));
        Earlier("clubs-bid");
        Ask(Rules, "Accept", offer);
        foreach (var wait in Mixed(backup: "clubs-bid")) yield return wait;
        Check(BidFor(DataPlayers.Get(id)) != null, "the cash bid was lost");
        Paid(club, mine, theirs, 0, 0);
        Ask(Rules, "Accept", offer);
        Earlier("clubs-agreed");
        FinishSale(DataPlayers.Get(id));
        PastThe25th();
        Paid(club, mine, theirs, first + monthly, 1);
        foreach (var wait in Mixed(backup: "clubs-agreed")) yield return wait;
        Paid(club, mine, theirs, 0, 0);
        FinishSale(DataPlayers.Get(id));
        PastThe25th();
        Paid(club, mine, theirs, first + monthly, 1);
    }

    private static IEnumerable<Wait> Short()
    {
        On(Own, Option);
        var (player, buyer, rate) = Prepare();
        var plan = Offered(player, buyer, rate);
        var (first, club, mine) = (Read<int>(plan, "First"), buyer.Id, Mine);
        Ask(Rules, "Accept", Read<string>(plan, "Offer"));
        var before = Earlier();
        buyer.TransferBudget = first - 123;
        FinishSale(player);
        Paid(club, mine, first - 123, first - 123, 0);
        foreach (var wait in Mixed(before)) yield return wait;
        DataTeams.Get(club).TransferBudget = 123;
        Days(1);
        Paid(club, mine, first, first, 1);
        var letter = DataEmails.Emails.Snapshot().Last(e => e.Subject?.Contains("Payment plan for ") == true).BodyBeforeContent;
        Check(letter.Contains("They couldn't pay $123 of the first part"), $"the letter doesn't name the missing part: {letter}");
    }

    private static IEnumerable<Wait> NoDebt()
    {
        On(Own, Option);
        var (player, buyer, rate) = Prepare();
        var (id, club, mine) = (player.Id, buyer.Id, Mine);
        Earlier("clubs-before-bid");
        var offer = Read<string>(Offered(player, buyer, rate), "Offer");
        var before = Earlier();
        Ask(Rules, "AskCash", offer);
        foreach (var wait in Mixed(before)) yield return wait;
        Ask(Rules, "Accept", offer);
        Check(BidFor(DataPlayers.Get(id)) != null, "the withdrawn plan took the cash bid");
        PlusClauseTests.CloseOrdinary(DataPlayers.Get(id));
        var plan = Offered(DataPlayers.Get(id), DataTeams.Get(club), rate);
        Ask(Rules, "Accept", Read<string>(plan, "Offer"));
        FinishSale(DataPlayers.Get(id));
        Same(club, DataPlayers.Get(id).TeamId, "the player's club before restoring the earlier save");
        foreach (var wait in Mixed(backup: "clubs-before-bid")) yield return wait;
        var theirs = DataTeams.Get(club).TransferBudget;
        PastThe25th();
        Paid(club, mine, theirs, 0, 0);
        Same(GlobalValues.TeamId, DataPlayers.Get(id).TeamId, "the player before the bid");
    }

    private static IEnumerable<Wait> Behind()
    {
        var (plan, _, buyer) = Running();
        var (club, mine, monthly) = (buyer.Id, Mine, Read<int>(plan, "Monthly"));
        buyer.TransferBudget = 0;
        var before = Earlier("clubs-on-time");
        PastThe25th();
        Days(59);
        foreach (var wait in Mixed(before)) yield return wait;
        var other = Players(20).First(p => !DataOffers.HasActiveNegotiations(p) && !p.WillRetire);
        buyer = DataTeams.Get(club);
        buyer.TransferBudget = monthly - 1;
        PlusClauseTests.Bid(other, buyer, 1_000);
        Check(BidFor(other) == null, "a club 60 days late made a bid after loading");
        foreach (var wait in Mixed(backup: "clubs-on-time")) yield return wait;
        DataTeams.Get(club).TransferBudget = monthly;
        Days(1);
        Paid(club, mine, monthly, 0, 0);
        PastThe25th();
        Paid(club, mine, monthly, monthly, 1);
    }

    private static void Resell(string player, DataTeam buyer, int fee)
    {
        var next = PlusClauseTests.Buyer(buyer.Id);
        DataOffers.ContractTransfers.Add(new ContractOffer(GlobalValues.CurrentDate.AddDays(12), 24, DataPlayers.Get(player), next.Id, 1_000, fee, TypeContract.FULLTIME, 0) { IsActiveNegolations = true });
    }

    private static IEnumerable<Wait> SaleDay()
    {
        var (plan, player, buyer) = Running();
        var (mine, club, monthly) = (Mine, buyer.Id, Read<int>(plan, "Monthly"));
        buyer.TransferBudget = 0;
        var before = Earlier();
        PastThe25th();
        while (Today.Day != 24) Days(1);
        foreach (var wait in Mixed(before)) yield return wait;
        buyer = DataTeams.Get(club);
        var fee = monthly / 20;
        Resell(player, buyer, fee);
        buyer.TransferBudget = fee - 1; // Even the late fee isn't covered yet.
        Days(1);
        Paid(club, mine, fee - 1, fee - 1, 1);
        foreach (var wait in Mixed(before)) yield return wait;
        DataTeams.Get(club).TransferBudget = 5_000_000;
        Days(1);
        Paid(club, mine, 5_000_000 + fee - 1, fee + 2 * monthly, 4);
        foreach (var wait in Mixed(before)) yield return wait;
        Days(1);
        Paid(club, mine, 5_000_000 + fee - 1, fee + 2 * monthly, 4);
    }

    private static IEnumerable<Wait> Last()
    {
        var (plan, player, buyer) = Running();
        var (club, mine, left, monthly) = (buyer.Id, Mine, Read<int>(plan, "Left"), Read<int>(plan, "Monthly"));
        while (Today.Day != 24) Days(1);
        Resell(player, buyer, left - monthly - 1);
        buyer.TransferBudget = left;
        var before = Earlier("clubs-last");
        Days(1);
        Paid(club, mine, left, left, 2);
        Same(monthly + 1, Receipts().Last().Amount, "the last dollar on the day of the resale");
        foreach (var wait in Mixed(backup: "clubs-last")) yield return wait;
        Days(1);
        Paid(club, mine, left, left, 2);
        foreach (var wait in Mixed(before)) yield return wait;
        DataTeams.Get(club).TransferBudget = left;
        PastThe25th();
        Paid(club, mine, 2 * left, left, 2);
        Same(left, Receipts().Sum(t => t.Amount), "the whole remainder to the dollar");
    }

    private static IEnumerable<Wait> Away()
    {
        On(Own, Option);
        var (player, buyer, rate) = Prepare();
        var plan = Offered(player, buyer, rate);
        var (id, club, mine, first) = (player.Id, buyer.Id, Mine, Read<int>(plan, "First"));
        var before = Earlier();
        Ask(Rules, "Accept", Read<string>(plan, "Offer"));
        Set(Mod, "QPContracts", false);
        FinishSale(player);
        Same(club, player.TeamId, "the player's club before the resale");
        Resell(id, buyer, 10_000);
        ClauseMarketTests.Arrive(player);
        Check(player.TeamId != club, "the second move didn't finish");
        PastThe25th();
        Same((mine + first, 0), (Mine, Receipts().Count), "only the game's first part while off");
        var theirs = buyer.TransferBudget;
        foreach (var wait in Mixed(before)) yield return wait;
        Set(Mod, "QPContracts", true);
        Days(1);
        Paid(club, mine + first, theirs, 10_000, 1);
    }

    private static IEnumerable<Wait> Copy()
    {
        var (plan, _, buyer) = Running();
        var (club, mine, monthly) = (buyer.Id, Mine, Read<int>(plan, "Monthly"));
        Ask("PlusCareer", "Give", true); // Save the answer for the original. The test runner normally supplies it only in memory.
        PlusAnswer.IsLeftToTest = true;
        try { foreach (var wait in PlusCareerTests.InCopy(InOther)) yield return wait; }
        finally { PlusAnswer.IsLeftToTest = false; }
        Paid(club, mine, 5_000_000, 0, 0);
        PastThe25th();
        Paid(club, mine, 5_000_000, monthly, 1);

        IEnumerable<Wait> InOther()
        {
            yield return PlusCareerTests.Question();
            Paid(club, mine, 5_000_000, 0, 0);
            ModesTests.Click("Use it here");
            PastThe25th();
            Paid(club, mine, 5_000_000, monthly, 1);
            SaveNow();
        }
    }

    private static IEnumerable<Wait> Monday()
    {
        var (player, seller, buyer, price) = ClauseMarketTests.Prepare();
        var (id, from, to) = (player.Id, seller.Id, buyer.Id);
        var before = Earlier("clubs-monday");
        DayAdvance.HasBegun();
        CheckPaid();
        foreach (var wait in Mixed(before)) yield return wait;
        DayAdvance.HasBegun();
        CheckPaid();
        ClauseMarketTests.Arrive(DataPlayers.Get(id));
        Same(to, DataPlayers.Get(id).TeamId, "the new club");
        CheckPaid();
        foreach (var wait in Mixed(backup: "clubs-monday")) yield return wait;
        Same((2 * price, 0), (DataTeams.Get(to).TransferBudget, DataTeams.Get(from).TransferBudget), "no payment in the earlier game");
        Check(!DataOffers.ReturnIsUserInTransfers(DataPlayers.Get(id)), "the future deal came back");

        void CheckPaid() => Same((price, price), (DataTeams.Get(to).TransferBudget, DataTeams.Get(from).TransferBudget), "one clause payment");
    }

    private static IEnumerable<Wait> Late()
    {
        var (plan, _, buyer) = Running();
        var monthly = Read<int>(plan, "Monthly");
        buyer.TransferBudget = 0;
        var mine = Mine;
        PastThe25th();
        Same(1, Mails($"{buyer.Name} is late with a payment"), "letters about the late payment");
        Days(13);
        Same(monthly / 20, Read<int>(Read<IList>(plan, "Late")[0]!, "Fee"), "5% after 14 days");
        Check(!Stopped(buyer), "the club is stopped after 14 days");
        Days(46);
        Check(Stopped(buyer), "the club can still buy after 60 days");
        Same((mine, 0), (Mine, buyer.TransferBudget), "both budgets while nothing is paid");

        // Another of your players: the bid never arrives.
        var other = Players(20).First(p => !DataOffers.HasActiveNegotiations(p) && !p.WillRetire);
        buyer.TransferBudget = monthly - 1;
        PlusClauseTests.Bid(other, buyer, 1_000);
        Check(BidFor(other) == null, "a bid of a stopped club arrived");

        var owed = Read<IList>(plan, "Late").Cast<object>().Sum(part => Read<int>(part, "Sum") + Read<int>(part, "Fee"));
        buyer.TransferBudget = 5_000_000;
        Days(1);
        Same((mine + owed, 5_000_000 - owed), (Mine, buyer.TransferBudget), "both budgets after the late payments");
        Check(!Stopped(buyer), "the club is still stopped");
        PlusClauseTests.Bid(other, buyer, 1_000);
        Check(BidFor(other) != null, "the club can't bid after it has paid");
        yield break;

        static bool Stopped(DataTeam club) => (bool)Ask(Rules, "IsStopped", club)!;
    }

    private static IEnumerable<Wait> SoldOn()
    {
        var (plan, id, buyer) = Running();
        var left = Read<int>(plan, "Left");
        var fee = left / 2;
        buyer.TransferBudget = fee;
        var mine = Mine;
        Resell(id, buyer, fee);
        Days(1);
        Same((mine + fee, 0), (Mine, buyer.TransferBudget), "both budgets after the resale");
        Same(left - fee, Read<int>(plan, "Left"), "what is left after the resale");
        buyer.TransferBudget = 5_000_000;
        Days(1);
        Same(mine + fee, Mine, "your budget a day later");
        yield break;
    }

    private static IEnumerable<Wait> Resting()
    {
        var (plan, _, buyer) = Running();
        var (monthly, mine) = (Read<int>(plan, "Monthly"), Mine);
        Set(Mod, Option, false);
        PastThe25th();
        Same(mine + monthly, Mine, "your budget with only the option off");
        Set(Mod, "QPContracts", false);
        PastThe25th();
        PastThe25th();
        Same((mine + monthly, 5_000_000 - monthly), (Mine, buyer.TransferBudget), "both budgets while QP Contracts is off");
        Set(Mod, "QPContracts", true);
        Days(1);
        Same(mine + monthly, Mine, "your budget on the day after");
        PastThe25th();
        Same((mine + 2 * monthly, 5_000_000 - 2 * monthly), (Mine, buyer.TransferBudget), "both budgets once it is on again");
        yield break;
    }

    private static IEnumerable<Wait> Beside()
    {
        var (plan, _, buyer) = Running();
        while (Today.Day != 24) Days(1);
        Mine = 1_000_000;
        var (monthly, theirs) = (Read<int>(plan, "Monthly"), buyer.TransferBudget);
        var seller = PlusClauseTests.Buyer(buyer.Id);
        var own = PlanTests.Put(seller, 1_725_000);
        var before = seller.TransferBudget;
        Days(1);
        Same((1_000_000 - 75_000 + monthly, theirs - monthly, before + 75_000), (Mine, buyer.TransferBudget, seller.TransferBudget), "the three budgets on the 25th");
        Same((1_650_000, 2), (Read<int>(own, "Left"), Read<int>(own, "Booked")), "your own plan");
        yield break;
    }

    private static IEnumerable<Wait> Damaged()
    {
        const string tag = "[QP:clubs:1:";
        var (_, _, buyer) = Running();
        var club = buyer.Id;
        SaveNow();
        var plans = PlansHere();
        Entry().Description = Entry().Description.Replace(tag, tag + "?");
        var damaged = Entry().Description;
        foreach (var wait in Mixed()) yield return wait;
        yield return Wait.Until(() => Visible("The payment plans of other clubs in this career are damaged") == 1, "one message about the damaged entry", 6f);
        Set(Mod, "QPContracts", false);
        Set(Mod, "QPContracts", true);
        Same(1, Errors.Take().Count, "errors from the damaged entry, also after switching off and on");

        while (Today.Day != 24) Days(1);
        Mine = 1_000_000;
        var seller = PlusClauseTests.Buyer(club);
        PlanTests.Put(seller, 1_725_000);
        var (theirs, before) = (DataTeams.Get(club).TransferBudget, seller.TransferBudget);
        Days(1);
        Same((925_000, theirs, before + 75_000, 0), (Mine, DataTeams.Get(club).TransferBudget, seller.TransferBudget, Receipts().Count), "only your own plan is paid");
        SaveNow();
        Same((damaged, plans), (Entry().Description, PlansHere()), "the damaged entry and the plans in the file");

        static DataTransaction Entry() => DataFinances.Club.Transactions.Snapshot().Single(t => t.Description?.Contains(tag) == true);

        static string PlansHere()
        {
            using var file = JsonDocument.Parse(File.ReadAllBytes(PathHere));
            return file.RootElement.GetProperty("ClubPlans").GetRawText();
        }
    }

    private static IEnumerable<Wait> Format()
    {
        On(Own, Option);
        SaveNow();
        var before = FormatHere();
        Check(before.Number < 3 && !before.HasPlans, "a career without a club's plan has a new file");
        var (player, buyer, rate) = Prepare();
        Offered(player, buyer, rate);
        SaveNow();
        Check(FormatHere() is { Number: > 2, HasPlans: true }, "older versions would read a file with a club's plan"); // They leave every format above 2 alone.
        PlusClauseTests.CloseOrdinary(player);
        Days(1);
        SaveNow();
        Same(before, FormatHere(), "the file once the plan is gone");
        yield break;

        static (int Number, bool HasPlans) FormatHere()
        {
            using var file = JsonDocument.Parse(File.ReadAllBytes(PathHere));
            return (file.RootElement.GetProperty("Format").GetInt32(), file.RootElement.TryGetProperty("ClubPlans", out _));
        }
    }
}
