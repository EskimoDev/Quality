using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusOfferTests;
using static QualityLib.TestTools.PlusPlaceTests;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

internal static partial class PlusClauseTests
{
    internal static void RegisterRepairs()
    {
        Test("a release bid left in a save while off", Overdue);
        Test("a loan bid during the seven days", LoanBid);
        Test("Monday's limit on release bids", Monday);
        Test("an ordinary renewal keeps the first 90 days", OrdinaryRenewal);
        Test("the old salary loses to the buyer's wage", OldWage);
        Test("typing a clause with an unknown value", HiddenValue);
        Test("a renewal when the buyer runs out of money", Withdrawn);
        Test("a holiday on decision day", Vacation);
        Test("a renewal that beat a bid starts while off", KeptWhileOff);
        Test("two renewals keep the first 90 days", TwoRenewals);
    }

    private static IEnumerable<Wait> Overdue()
    {
        var player = Ours();
        var id = player.Id;
        Bid(player, Buyer());
        Check(!Waiting(player), "the first bid didn't bind");
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot, () => Set(Mod, "QPContracts", false))) yield return wait;
        player = DataPlayers.Get(id);
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddMonths(2);
        DayAdvance.HasBegun();
        var subject = $"The bid for {player.Nick} is closed";
        Same(0, Mails(subject), "decisions while off");
        Set(Mod, "QPContracts", true);
        Days(1);
        Same(1, Mails(subject), "letters closing the old bid");
        Check(!DataOffers.ReturnIsUserInTransfers(player), "an overdue bid sold the player");
    }

    private static IEnumerable<Wait> LoanBid()
    {
        var player = Ours();
        var buyer = Buyer();
        var borrower = Buyer(buyer.Id);
        Set(Mod, Clauses, false);
        Loan();
        CloseOrdinary(player);
        Set(Mod, Clauses, true);
        Bid(player, buyer);
        Loan();
        Check(!Waiting(player) && !DataOffers.HasActiveNegotiations(player), "the game offered a loan during the seven days");
        Days(7);
        Finish(player);
        Same(buyer.Id, player.TeamId, "the buyer after the attempted loan");
        yield break;

        void Loan() => ContractEngine.Instance.CreateAIOfferToUserPlayer(borrower, player, 1000, 24, TypeContract.LOAN, 6,
            GlobalValues.CurrentDate.AddDays(14), BuyerUrgency.Medium, player.Salary);
    }

    private static void OrdinaryWhenOff(DataPlayer player, DataTeam buyer, int price = Fee)
    {
        Set(Mod, Clauses, false);
        Bid(player, buyer, price);
        CloseOrdinary(player);
        Set(Mod, Clauses, true);
    }

    private static IEnumerable<Wait> Monday()
    {
        On(Clauses);
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddMonths(5);
        ToMonday();
        var player = Players(20).Where(p => !p.WillRetire && !DataOffers.HasActiveNegotiations(p)).OrderByDescending(p => p.Rating).First();
        player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        foreach (var club in Experiments.Rivals().Where(t => !t.IsAcademy && AiMarketTiers.IsSameRoleUpgrade(t, player)).Take(10))
        {
            club.ERS = 3000;
            club.TransferBudget = 100_000_000;
        }
        var limit = (int)(player.TransferCost * 1.5);
        var before = DataOffers.TransferOffers.Count;
        Clause(player, limit + 1);
        DayAdvance.HasBegun();
        Same(before, DataOffers.TransferOffers.Count, "Monday bids a dollar above the limit");
        Clause(player, limit);
        Set(Mod, Clauses, false);
        DayAdvance.HasBegun();
        Same(before, DataOffers.TransferOffers.Count, "Monday bids while off");
        Set(Mod, Clauses, true);
        DayAdvance.HasBegun();
        Same(before + 1, DataOffers.TransferOffers.Count, "Monday bids at the limit");
        Check(!Waiting(player), "Monday's bid didn't bind");
        yield break;
    }

    private static IEnumerable<Wait> OrdinaryRenewal()
    {
        var player = Ours();
        Clause(player, player.TransferCost, 30);
        var first = GlobalValues.CurrentDate.AddDays(30);
        var renewal = PlusOfferTests.Offer(player, player.Salary) ?? throw new TestFailed("no renewal");
        Ask(Store, "Offered", renewal, Terms(player), null);
        renewal.Points = 100;
        ContractEngine.Instance.AddToTransfer(renewal);
        Finish(player);
        var buyer = Buyer();
        var price = 4 * player.TransferCost; // The game's own bid counts even above Monday's limit.
        buyer.TransferBudget = 2 * price;
        GlobalValues.CurrentDate = first.AddDays(-1);
        Bid(player, buyer, price);
        CloseOrdinary(player);
        GlobalValues.CurrentDate = first;
        OrdinaryWhenOff(player, buyer, price);
        Bid(player, buyer, price);
        Days(7);
        Finish(player);
        Same(buyer.Id, player.TeamId, "the club that bid on the original first day");
        yield break;
    }

    private static IEnumerable<Wait> OldWage()
    {
        var player = Ours();
        On(Places);
        var buyer = Buyer();
        player.Contract.Salary = 100;
        OrdinaryWhenOff(player, buyer);
        var wage = player.ComputeWage(buyer.Id, false);
        Check(wage > player.Salary, "the buyer would pay no more than the old wage");
        ContractEngine.Instance.CreateAIOfferToUserPlayer(buyer, player, Fee, 24, TypeContract.FULLTIME, 0,
            GlobalValues.CurrentDate.AddDays(14), BuyerUrgency.Medium, 0);
        var place = buyer.GetAllPlayers().Snapshot().Count(p => p.Rating >= player.Rating) < 5 ? "Starter" : "Rotation";
        var terms = $"${wage:N0} a month ({place})";
        Check(DataEmails.Emails.Snapshot().Any(e => e.BodyBeforeContent?.Contains(terms) == true), "the letter doesn't name the rival's terms");
        foreach (var wait in Answer(player, player.Salary, terms)) yield return wait;
        Days(7);
        Finish(player);
        Same(buyer.Id, player.TeamId, "the club chosen over the old wage and a promised start");
    }

    private static string PageWords() => string.Join("\n", Page!.GetComponentsInChildren<TMP_Text>()
        .Where(t => t.GetComponentInParent<TMP_InputField>() == null).Select(t => t.text));

    private static IEnumerable<Wait> HiddenValue()
    {
        On(Clauses, Places, Stars);
        // A scout who can't judge anyone.
        if (DataStaffs.GetMyStaffByRole(StaffRole.Scout) is { } scout) scout.Attributes.SetValue(AttributeType.Playerability, 0, false, false);
        var player = OfferWindowTests.Targets().Where(p => !p.WillRetire && MarketValue.Of(p) == null && p.TransferCost > 0)
            .OrderByDescending(p => p.Rating).First();
        GlobalValues.DataTeam.ERS = DataTeams.Get(player.TeamId).ERS * 73 / 100;
        var offer = PlusTests.Offer(player, GlobalValues.TeamId, 14);
        offer.CounterOffer = 20_000;
        DataOffers.ContractOffers.Add(offer);
        var reply = new ContractOfferContent(offer);
        DataEmails.Add(new DataEmail(EmailAuthorFactory.CreateBoardOfDirectorsAuthor(GlobalValues.DataTeam), true, reply) { IsActive = true, Subject = "Wage" });
        PopupCreator.Instance.EditContractOffer(reply);
        yield return Opened();
        yield return Wait.Pause(.5f);
        Same(20_000, Form.NamedWage, "the wage before typing");
        Field("Contract months").text = "24";
        yield return Wait.Pause(.1f);
        // Nothing is hidden while the clause is blank, so the page has to name the 10% that Send counts.
        Check(PageWords().Contains("$22,000 a month") && PageWords().Contains("Wants a clause or a higher wage"), "the page names a wage that is too low without a clause");
        Field("Term clause").text = $"{player.TransferCost}";
        yield return Wait.Pause(.1f);
        var words = PageWords();
        Check(words.Contains("not known to you") && !words.Contains("Helps a lot"), "the page priced a hidden clause");
        Field("Term clause").text = $"{player.TransferCost * 3}";
        yield return Wait.Pause(.1f);
        Same(words, PageWords(), "the advice and asked wage at one and three times a hidden value");
        Set(Mod, Clauses, false);
        yield return Wait.Pause(.2f);
        Check(Find("Term clause") == null, "a clause can still be typed while off");
        MainWindows._instance.GoBack();
        yield return Left();
    }

    private static IEnumerable<Wait> Withdrawn()
    {
        var player = Ours();
        var buyer = Buyer();
        OrdinaryWhenOff(player, buyer);
        Bid(player, buyer);
        DataFinances.WageBudget = 10_000_000;
        foreach (var wait in Answer(player, 3 * player.ComputeWage(GlobalValues.TeamId, false))) yield return wait;
        Check(!DataOffers.HasActiveNegotiations(player), "the renewal was never held");
        buyer.TransferBudget = 0;
        Days(7);
        Check(!DataOffers.ReturnIsUserInTransfers(player), "the contract was signed without ordinary talks");
        var offer = DataOffers.ContractOffers.Snapshot().Single(o => o.UserId == player.Id && o._isActiveNegolations);
        Near(.88, Share(offer), "the wage the game scores on the resumed offer");
        Days(1);
        ContractEngine.Instance.TickDueContractOfferReplies();
        Check(IsAgreed(offer), "the game didn't answer the resumed renewal");
    }

    private static IEnumerable<Wait> Vacation()
    {
        var player = Ours();
        var buyer = Buyer();
        OrdinaryWhenOff(player, buyer);
        Bid(player, buyer);
        Days(6);
        player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Vacation;
        Days(1);
        Finish(player);
        Same(buyer.Id, player.TeamId, "the club after a holiday on day seven");
        yield break;
    }
}
