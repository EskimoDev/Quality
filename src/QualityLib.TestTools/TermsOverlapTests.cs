using System;
using System.Collections.Generic;
using System.Linq;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>Payment plans of clubs, rival bids and release clauses together with QP Finances, a change of club and the academy sale. Budgets, books, clubs and emails decide.</summary>
internal static class TermsOverlapTests
{
    private const string Mod = PlusTests.Mod;
    private const int Fee = 60_000; // Within what PlusClauseTests.Buyer can pay.

    internal static void Register()
    {
        Test("a club's payments with the finances on", () => Payments(true));
        Test("a club's payments with the finances off", () => Payments(false));
        Test("a rival bid with the finances on", () => Rival(true));
        Test("a rival bid with the finances off", () => Rival(false));
        Test("plans and a rival bid when you accept a job", () => Leaves("offer"));
        Test("plans and a rival bid when you resign", () => Leaves("resign"));
        Test("plans and a rival bid when you are sacked", () => Leaves("sacked"));
        Test("a release clause before the academy sale", ClauseFirst);
        Test("a release clause during an agreed academy sale", () => SaleFirst(false));
        Test("a release clause with the academy sale off", () => SaleFirst(true));
        Test("a club that is late can't buy the academy", LateBuyer);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("terms overlap " + name, Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    // Steps

    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;
    private static string Sale(string command) => RosterSaleTests.Text(command);
    private static void NextDate() => GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);

    /// <summary>All five budgets, and the one for transfers.</summary>
    private static (long All, int Transfer) Mine => ((long)DataFinances.TotalBudget, DataFinances.TransferBudget);

    private static void Finances(bool on)
    {
        if (on) SponsorDealTests.On();
        else Set(Mod, "QPFinances", false);
        // So much that the income decides the shared limit, and not the club's place.
        FinancesEventEngine.Instance.FinanceOperation(100_000_000, FinanceType.STICKERS, "Test income", DataFinances.Club);
    }

    private static int Cash(string club) => DataTeams.Get(club)._transferBudget;

    // The finances

    /// <summary>Two payments with a reload after each. The rules of the finances are asked before and after it on the same day, so that only the payment lies between.</summary>
    private static IEnumerable<Wait> Payments(bool finances)
    {
        Finances(finances);
        var (plan, _, buyer) = ClubPlanTests.Running();
        var (club, monthly) = (buyer.Id, Read<int>(plan, "Monthly"));
        for (var paid = 1; paid <= 2; paid++)
        {
            while (Today.Day != 24) PlusPlaceTests.Days(1);
            NextDate();
            var (rules, mine, theirs) = (SaleOverlapTests.Rules(finances), Mine, Cash(club));
            DayAdvance.HasBegun();
            Booked();
            foreach (var wait in RosterSaleTests.Reload()) yield return wait;
            DayAdvance.HasBegun(); // The same day again.
            Booked();

            void Booked()
            {
                Same((mine.All + monthly, mine.Transfer + monthly), Mine, "all budgets and the one for transfers after the payment");
                Same(theirs - monthly, Cash(club), "the other club's budget");
                Same(paid, ClubPlanTests.Receipts().Count, "bookings");
                Check(ClubPlanTests.Receipts().All(t => t.Amount == monthly && t.TypeTransaction == FinanceType.TRANSFER && t.TypeBudget == BudgetType.TRANSFER), "a booking has another sum or kind");
                Same(rules, SaleOverlapTests.Rules(finances), "loss, limit and regular income after the payment");
            }
        }
    }

    private static IEnumerable<Wait> Rival(bool finances)
    {
        Finances(finances);
        // The player decides five days after the offer, and sponsors or wages mustn't come on that day.
        while (Today.AddMonths(5).AddDays(5).Day is 1 or 15 or 20 or 25) NextDate();
        var t = RivalBidTests.Prepare(false);
        RivalBidTests.Send(t, 1);
        RivalBidTests.Morning();
        var (rival, bonus, _) = RivalBidTests.TheirOffer();
        foreach (var wait in RosterSaleTests.Reload()) yield return wait;
        for (var i = 0; i < 3; i++) RivalBidTests.Morning();
        Check(RivalBidTests.Deal(t) == null, "an early decision");
        NextDate();
        var (rules, mine, theirs, seller) = (SaleOverlapTests.Rules(finances), Mine, Cash(rival), t.Seller);
        DayAdvance.HasBegun();
        Decided();
        foreach (var wait in RosterSaleTests.Reload()) yield return wait;
        DayAdvance.HasBegun();
        Decided();

        void Decided()
        {
            Same(rival, RivalBidTests.Deal(t)?.TeamInput, "the club the player goes to");
            Same((mine, theirs - t.Price - bonus, seller + t.Price), (Mine, Cash(rival), t.Seller), "your budgets, the rival's and the seller's");
            Same(rules, SaleOverlapTests.Rules(finances), "loss, limit and regular income after the decision");
        }
    }

    // Another club

    /// <summary>A club owes you, you owe one, and a rival bid is open. By an offer you start a week later, so that bid is decided at the old club.</summary>
    private static IEnumerable<Wait> Leaves(string how)
    {
        Situation.Clear();
        SponsorDealTests.On();
        var (_, _, buyer) = ClubPlanTests.Running();
        var t = RivalBidTests.Prepare(false);
        var seller = PlusClauseTests.Buyer(buyer.Id);
        PlanTests.Put(seller, 1_725_000);
        RivalBidTests.Send(t, 1);
        RivalBidTests.Morning();
        var old = GlobalValues.TeamId;
        var rival = RivalBidTests.TheirOffer().Club;
        var clubs = new[] { old, buyer.Id, seller.Id, rival, t.From };
        foreach (var wait in RosterSaleTests.Reload()) yield return wait;
        Check(EmailCards.NeedsAnswer(RivalBidTests.Letter(t)), "no open rival bid before the move");
        Same((1, 1), (PlusTests.Plans().Count, ClubPlanTests.TheirPlans().Count), "your plan and the other club's before the move");

        int letters;
        if (how == "offer")
        {
            JobsTests.Enable();
            var team = ClubMoveTests.Free(c => !clubs.Contains(c.Id));
            var next = team.Id;
            Emails.Open(JobsTests.Offer(team));
            yield return Wait.Pause(0.4f);
            Click("Accept job");
            for (var day = 0; day < 7 || day < 20&& !ClubMove.IsQuietDay(DataTeams.Get(next)); day++) RivalBidTests.Morning();
            SkipIf(!ClubMove.IsQuietDay(DataTeams.Get(next)), "the new club isn't free");
            letters = Letters();
            yield return Wait.Until(() => GlobalValues.TeamId == next, "the move", 5f);
        }
        else
        {
            JobsRoundTests.StartWithQuietChoice();
            GlobalValues.ManagerUndismissable = false;
            letters = Letters();
            if (how == "resign") Ask("Jobs", "Resign");
            else JobsTests.Fire(false);
            yield return Wait.Pause(0.4f);
            foreach (var wait in TestCommands.Run("jobspage open")) yield return wait;
            Same(1, ClubPlanTests.TheirPlans().Count, "the other club's plan before you choose a club");
            foreach (var wait in JobsPageTests.Choose(JobsPageTests.QuietChoice())) yield return wait;
        }

        var home = GlobalValues.TeamId;
        Check(home != old, "still at the old club");
        var others = clubs.Where(id => id != home).Distinct().ToArray();
        var cash = Budgets();
        Over("right after the move");
        PlusPlaceTests.Days(3);
        Over("three days later");
        foreach (var wait in RosterSaleTests.Reload()) yield return wait;
        PlusPlaceTests.Days(35); // Past a 25th.
        Over("a month later");

        string Budgets() => string.Join(" ", others.Select(id => $"{id}:{Cash(id)}"));

        void Over(string when)
        {
            Same((0, 0), (PlusTests.Plans().Count, ClubPlanTests.TheirPlans().Count), $"plans at the new club {when}");
            Same(cash, Budgets(), $"the other clubs' budgets {when}");
            Check(!DataFinances.Club.Transactions.Snapshot().Any(b => b.Description?.Contains("[QP:plan:") == true || b.Description?.Contains("[QP:owed:") == true), $"a payment in the new books {when}");
            Same(letters, Letters(), $"letters about plans and the rival bid {when}");
            Check(!EmailCards.NeedsAnswer(RivalBidTests.Letter(t)), $"the rival bid still wants an answer {when}");
            Check(!DataOffers.ContractOffers.Snapshot().Any(o => o._isActiveNegolations && o.UserId == t.Id && (o.TeamInput == old || o.TeamInput == home)), $"your offer is still open {when}");
            Check(t.Person.TeamId != home || t.From == home, $"the player came to the new club {when}");
        }
    }

    private static int Letters() => new[] { "Two offers for", "The decision on", "The other bid is closed", "Payment plan for", "has paid for", "is late with a payment",
        "The payments for", "A payment for", "Late payment for", "No more transfer fees for now", "Paid off:", "Payment from the sale of" }.Sum(subject => PlusPlaceTests.Mails(subject));

    // The academy sale

    /// <summary>A roster letter, one of its players with a clause, and a second club that can pay it.</summary>
    private static (string[] Ids, string Player, string Second) WithClause()
    {
        PlusOfferTests.On(PlusClauseTests.Clauses);
        // The academy made for a test has players without a contract, and a clause needs one.
        foreach (var young in Experiments.Academy().GetAllPlayers().Snapshot().Where(p => p.Contract is not { IsContract: true })) ComingUpTests.Hire(young);
        var ids = RosterSaleTests.FourGo();
        var player = DataPlayers.Get(ids[0]);
        player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        PlusClauseTests.Clause(player, Fee);
        return (ids, player.Id, PlusClauseTests.Buyer(Sale("buyer")).Id);
    }

    private static bool IsHeld(string player) => Ask("PlusClauses", "BidFor", DataPlayers.Get(player)) != null;
    private static void Bid(string player, string club) => PlusClauseTests.Bid(DataPlayers.Get(player), DataTeams.Get(club), Fee);

    /// <summary>The club can't be refused, so the player goes to it, and the whole sale ends without a payment.</summary>
    private static IEnumerable<Wait> ClauseFirst()
    {
        using var on = new RosterSaleTests.Hold();
        var (ids, player, second) = WithClause();
        var (buyer, key, home) = (Sale("buyer"), Sale("key"), GlobalValues.DataTeam.GetAcademyTeam().Id);
        var (academy, theirs) = (RosterSaleTests.Budget(), Cash(buyer));
        Bid(player, second);
        Check(IsHeld(player), "the clause wasn't met");
        Check(Sale("answer yes") == "yes", "the letter took no answer");
        foreach (var wait in RosterSaleTests.Reload()) yield return wait;
        using var loaded = new RosterSaleTests.Hold();
        SaleOverlapTests.Day();
        Same("no 0", $"{Sale("open")} {Sale("count " + key)}", "an open letter and the sales");
        foreach (var id in ids) Same(home, SaleOverlapTests.ClubsOf(id), id);

        PlusPlaceTests.Days(6); // The seventh day after the bid.
        foreach (var wait in RosterSaleTests.Reload()) yield return wait;
        using var again = new RosterSaleTests.Hold();
        Check(DataOffers.ReturnIsUserInTransfers(DataPlayers.Get(player)), "the clause led to no move");
        ClauseMarketTests.Arrive(DataPlayers.Get(player));
        Same(second, SaleOverlapTests.ClubsOf(player), "the club that paid the clause");
        foreach (var id in ids.Skip(1)) Same(home, SaleOverlapTests.ClubsOf(id), id);
        Same((academy + Fee, theirs, 100_000 - Fee), (RosterSaleTests.Budget(), Cash(buyer), Cash(second)), "the budgets of the academy and both buyers");
    }

    /// <param name="off">Whether the academy sale is switched off after your yes. Then the clause counts as always.</param>
    private static IEnumerable<Wait> SaleFirst(bool off)
    {
        using var on = new RosterSaleTests.Hold();
        var (ids, player, second) = WithClause();
        var (buyer, key, price) = (Sale("buyer"), Sale("key"), int.Parse(Sale("price")));
        var (academy, theirs) = (RosterSaleTests.Budget(), Cash(buyer));
        Check(Sale("answer yes") == "yes", "the letter took no answer");
        if (off)
        {
            Set(Mod, "SellingTheAcademy", false);
            Bid(player, second);
            Check(IsHeld(player), "the clause doesn't count with the sale off");
            yield break;
        }
        foreach (var wait in RosterSaleTests.Reload()) yield return wait;
        using var loaded = new RosterSaleTests.Hold();
        Bid(player, second);
        Check(!IsHeld(player) && !DataOffers.HasActiveNegotiations(DataPlayers.Get(player)), "a club could bid for someone who is sold");
        SaleOverlapTests.Day();
        Sold();
        foreach (var wait in RosterSaleTests.Reload()) yield return wait;
        using var again = new RosterSaleTests.Hold();
        PlusPlaceTests.Days(8);
        Sold();

        void Sold()
        {
            Same("no 1", $"{Sale("open")} {Sale("count " + key)}", "an open letter and the sales");
            foreach (var id in ids) Same(buyer, SaleOverlapTests.ClubsOf(id), id);
            Same((academy + price, theirs - price, 100_000), (RosterSaleTests.Budget(), Cash(buyer), Cash(second)), "the budgets of the academy and both buyers");
        }
    }

    /// <summary>The payment plan sold one of the five. With a free place in the main team, everyone in the academy would rather stay.</summary>
    private static void FillMain()
    {
        var main = GlobalValues.DataTeam;
        int Five() => main.MainSquad.Snapshot().Count(id => !string.IsNullOrEmpty(id));
        if (Five() >= 5) return;
        var free = DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot()
            .First(p => string.IsNullOrEmpty(p.TeamId) && !p.Retired && !p.WillRetire && !DataOffers.HasActiveNegotiations(p));
        ContractEngine.CreateNewContractPlayer(new ContractOffer(GlobalValues.CurrentDate, 24, free, main.Id, 1000, 0, TypeContract.FULLTIME, 0));
        main.EnsureMainSquadFilled(true);
        Same(5, Five(), "players in the main five");
    }

    private static IEnumerable<Wait> LateBuyer()
    {
        using var on = new RosterSaleTests.Hold();
        var (plan, _, debtor) = ClubPlanTests.Running();
        debtor.TransferBudget = 0;
        ClubPlanTests.PastThe25th();
        PlusPlaceTests.Days(59);
        FillMain();
        // The letter comes from the club that fits best, so the debt moves to it. Until then no other club has one, or that club couldn't write.
        var owes = plan.GetType().GetProperty("Debtor")!;
        owes.SetValue(plan, GlobalValues.TeamId);
        var ids = RosterSaleTests.FourGo();
        var (buyer, key, home) = (Sale("buyer"), Sale("key"), GlobalValues.DataTeam.GetAcademyTeam().Id);
        owes.SetValue(plan, buyer);
        var (academy, theirs) = (RosterSaleTests.Budget(), Cash(buyer));
        Check(Sale("answer yes") == "yes", "the letter took no answer");
        SaleOverlapTests.Day();
        Same("no 0", $"{Sale("open")} {Sale("count " + key)}", "an open letter and the sales");
        foreach (var id in ids) Same(home, SaleOverlapTests.ClubsOf(id), id);
        Same((academy, theirs), (RosterSaleTests.Budget(), Cash(buyer)), "both budgets");
        yield break;
    }
}
