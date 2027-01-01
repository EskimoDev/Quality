using System;
using System.Collections.Generic;
using System.Linq;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusOfferTests;
using static QualityLib.TestTools.PlusPlaceTests;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

internal static partial class PlusClauseTests
{
    internal const string Clauses = "ReleaseClauses";
    private const int Fee = 60_000;

    internal static void Register()
    {
        Test("the wage for a release clause", Wage);
        Test("a clause falls once after a broken promise", BrokenOnce);
        Test("two buyers and one release fee after loading", Sold);
        Test("a matching contract keeps the player", Stays);
        Test("an academy clause credits the academy", Academy);
        Test("a clause cannot sell a player already agreed elsewhere", AlreadyAgreed);
        Test("a clause switched off before the decision", Off);
        Test("a buyer waits 30 days for a second clause", AnotherPlayer);
        Test("a clause during an injury and at the budget limit", Resting);
        Test("a loan interrupts a release bid", LoanRest);
        Test("our bid at a release price", () => Buy(true));
        Test("our bid with clauses switched off", () => Buy(false));
    }

    private static void Test(string name, Func<IEnumerable<Wait>> run) =>
        Tests.BuiltIn("plus: " + name, Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);

    private static IEnumerable<Wait> Wage()
    {
        On(Clauses);
        var player = Renewing();
        PopupCreator.Instance.ShowOffer(player);
        yield return Opened();
        yield return Wait.Pause(0.5f);
        Field("Contract wage").text = $"{player.Salary}";
        Field("Contract months").text = "24";
        Field("Term clause").text = $"{player.TransferCost * 2}";
        PlusOfferTests.Press("Send");
        yield return Left();
        var sent = DataOffers.ContractOffers.Snapshot().Single(o => o.UserId == player.Id && o._isActiveNegolations);
        Near(.96, Share(sent), "the wage the game scores at twice market value");
        Set(Mod, Clauses, false);
        Near(1, Share(sent), "the wage after switching off");
    }

    // A clause signed earlier, so the test doesn't need to simulate three months before each bid.
    internal static void Clause(DataPlayer player, int price = Fee, int daysLeft = 0)
    {
        Add(player);
        var terms = Terms(player)!;
        var property = terms.GetType().GetProperty("Clause")!;
        property.SetValue(terms, Activator.CreateInstance(property.PropertyType, price, 0d));
        terms.GetType().GetProperty("UsableFrom")!.SetValue(terms, new DateTime(GlobalValues.CurrentDate.Date.Ticks).AddDays(daysLeft));
    }

    private static IEnumerable<Wait> BrokenOnce()
    {
        var player = WithPromise("Starter");
        On(Clauses);
        Clause(player, daysLeft: 60);
        Play(12, Other(player));
        yield return Wait.Pause(.3f);
        ToMonday();
        Play(12, Other(player));
        yield return Wait.Pause(.3f);
        Days(28);
        Check(!player.WantsTransfer && Mails(Broken) == 1, "the player asked to leave or the letter is missing");
        DayAdvance.HasBegun();
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(60);
        var buyer = Buyer();
        Bid(player, buyer, 44_999);
        CloseOrdinary(player);
        Bid(player, buyer, 45_000);
        Check(!Waiting(player), "the club could refuse the reduced fee");
    }

    // Not a team of the other gender, or one that had someone of yours a short while ago. The game keeps those from buying.
    internal static DataTeam Buyer(string except = "", Func<DataTeam, bool>? suitable = null)
    {
        var squad = Players(20);
        var buyer = Experiments.Rivals().First(t => !t.IsAcademy && !t.IsDisbanded && t.Id != except
            && squad.All(p => MarketBook.MayJoinByGender(p, t) == MarketVerdict.Allowed && MarketBook.MayBuyBack(t, p) == MarketVerdict.Allowed)
            && MarketBook.MayAddAfterTitle(t) == MarketVerdict.Allowed && MarketBook.MayDealWhilePlaying(t.Id) == MarketVerdict.Allowed
            && AiMarketRules.CommittedSquadSize(t, 1) <= AiMarketRules.MaxFullSquadSize
            && (suitable == null || suitable(t)));
        buyer.TransferBudget = 100_000;
        return buyer;
    }

    internal static DataPlayer Ours()
    {
        On(Clauses);
        var player = Players(20).First(p => !p.WillRetire && GlobalValues.DataTeam.MainSquad.Contains(p.Id) && !DataOffers.HasActiveNegotiations(p));
        player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        Clause(player);
        return player;
    }

    internal static void Bid(DataPlayer player, DataTeam buyer, int price = Fee) =>
        ContractEngine.Instance.CreateAIOfferToUserPlayer(buyer, player, price, 24, TypeContract.FULLTIME, 0,
            GlobalValues.CurrentDate.AddDays(14), BuyerUrgency.Medium, player.Salary);

    private static bool Waiting(DataPlayer player) => Offers.Pending.Any(o => o.Kind == OfferKind.BidForYours && o.Offer.UserId == player.Id);

    internal static void CloseOrdinary(DataPlayer player)
    {
        var offer = Offers.Pending.Single(o => o.Kind == OfferKind.BidForYours && o.Offer.UserId == player.Id);
        ContractEngine.Instance.DeactivatedOffer(offer.Offer);
        DataEmails.Deactivate(offer.Email);
    }

    internal static void Finish(DataPlayer player)
    {
        var deal = DataOffers.ContractTransfers.Snapshot().Single(o => o.UserId == player.Id && o._isActiveNegolations);
        GlobalValues.CurrentDate = deal.TransferDate;
        ContractEngine.Instance.TickDueTransfersForTest(GlobalValues.TeamId);
        ContractEngine.Instance.TickDueTransfersForTest(GlobalValues.TeamId);
    }

    private static IEnumerable<Wait> Sold()
    {
        var player = Ours();
        var buyer = Buyer();
        var second = Buyer(buyer.Id);
        var (id, first, other) = (player.Id, buyer.Id, second.Id);
        var (money, operating, rank) = (DataFinances.TransferBudget, Operating, GlobalValues.DataTeam.ERS);
        Bid(player, buyer);
        Bid(player, second);
        Check(!Waiting(player) && !DataOffers.HasActiveNegotiations(player), "the fee can still be negotiated");
        Days(6);
        Check(!DataOffers.ReturnIsUserInTransfers(player), "the player agreed before the seventh day");
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        player = DataPlayers.Get(id);
        Days(1);
        DayAdvance.HasBegun();
        Same(money, DataFinances.TransferBudget, "the fee before the player moved");
        Finish(player);
        Same(first, player.TeamId, "who signed the player");
        Same((money + Fee, operating), (DataFinances.TransferBudget, Operating), "the club's two budgets after two checks");
        Same((100_000 - Fee, 100_000), (DataTeams.Get(first).TransferBudget, DataTeams.Get(other).TransferBudget), "the two bidders' budgets");
        Same(rank, GlobalValues.DataTeam.ERS, "ranking points after the sale");
    }

    internal static IEnumerable<Wait> Answer(DataPlayer player, int wage, string? rival = null)
    {
        PopupCreator.Instance.ShowOffer(player);
        yield return Opened();
        yield return Wait.Pause(.5f);
        if (rival != null) Check(PageWords().Contains(rival), "the page doesn't name the rival's terms");
        Field("Contract wage").text = $"{wage}";
        Field("Contract months").text = "24";
        Field("Term clause").text = $"{player.TransferCost}";
        PlusOfferTests.Press("Send");
        yield return Left();
    }

    private static IEnumerable<Wait> Stays()
    {
        var player = Ours();
        On(Places);
        var buyer = Buyer();
        var (money, wage) = (DataFinances.TransferBudget, Math.Max(player.Salary, player.ComputeWage(buyer.Id, false)));
        var first = GlobalValues.CurrentDate.Date;
        Bid(player, buyer);
        foreach (var wait in Answer(player, wage)) yield return wait;
        Days(7);
        Finish(player);
        Same((GlobalValues.TeamId, wage), (player.TeamId, player.Salary), "the new contract after matching the rival");
        Same((money, 100_000), (DataFinances.TransferBudget, buyer.TransferBudget), "transfer budgets after staying");

        // The old buyer waits six months even though the contract is new. Others wait only the first 90 days.
        var other = Buyer(buyer.Id);
        var price = 4 * player.TransferCost;
        buyer.TransferBudget = other.TransferBudget = 2 * price;
        GlobalValues.CurrentDate = player.Contract.StartDate.AddDays(89);
        Bid(player, other, price);
        CloseOrdinary(player);
        GlobalValues.CurrentDate = player.Contract.StartDate.AddDays(90);
        Bid(player, buyer, price);
        CloseOrdinary(player);
        Bid(player, other, price);
        Check(!Waiting(player), "a new buyer couldn't use the clause after 90 days");
        player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Injured;
        Days(7);
        Check(!DataOffers.ReturnIsUserInTransfers(player), "an injury during the seven days went unnoticed");
        player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        GlobalValues.CurrentDate = first.AddMonths(6);
        Bid(player, buyer, price);
        Check(!Waiting(player), "the original bidder still couldn't use the clause after six months");
        Days(7);
        Check(DataOffers.ReturnIsUserInTransfers(player), "there was no sale six months later");
    }

    private static IEnumerable<Wait> Academy()
    {
        On(Clauses);
        var player = AcademyPromiseTests.Prepare(1).Single();
        foreach (var wait in AcademyPromiseTests.OpenSquad()) yield return wait;
        AcademyPromiseTests.Card(player).MovePlayerToAcademy();
        AcademyPromiseTests.Settle(player);
        var academy = GlobalValues.DataTeam.GetAcademyTeam();
        Same(academy.Id, player.TeamId, "the academy player");
        Clause(player);
        var buyer = Buyer();
        var ledger = DataFinances.LedgerOfUserSquad(academy);
        var (club, before) = (DataFinances.Club.TransferBudget, ledger.TransferBudget);
        Bid(player, buyer);
        Days(7);
        Finish(player);
        Same(buyer.Id, player.TeamId, "the academy player's new team");
        Same((club, before + Fee), (DataFinances.Club.TransferBudget, ledger.TransferBudget), "the seller's transfer budgets");
    }

    private static IEnumerable<Wait> AlreadyAgreed()
    {
        var player = Ours();
        var buyer = Buyer();
        var money = DataFinances.TransferBudget;
        Bid(player, buyer);
        DataOffers.ContractTransfers.Add(PlusTests.Offer(player, Buyer(buyer.Id).Id, 20));
        Days(7);
        Same(1, DataOffers.ContractTransfers.Snapshot().Count(o => o.UserId == player.Id && o._isActiveNegolations), "moves agreed for one player");
        Same((money, 100_000), (DataFinances.TransferBudget, buyer.TransferBudget), "money after another move was agreed");
        yield break;
    }

    private static IEnumerable<Wait> Off()
    {
        var player = Ours();
        var buyer = Buyer();
        var money = DataFinances.TransferBudget;
        Bid(player, buyer);
        Check(!Waiting(player), "a release bid still wants an answer");
        Set(Mod, Clauses, false);
        CloseOrdinary(player);
        Bid(player, buyer);
        CloseOrdinary(player);
        Days(8);
        Check(!DataOffers.ReturnIsUserInTransfers(player), "the player left after switching off");
        Same((money, 100_000), (DataFinances.TransferBudget, buyer.TransferBudget), "money with clauses off");
        yield break;
    }

    private static IEnumerable<Wait> AnotherPlayer()
    {
        var player = Ours();
        var second = Players(20).First(p => p.Id != player.Id && !p.WillRetire && !DataOffers.HasActiveNegotiations(p));
        second.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        Clause(second);
        var buyer = Buyer();
        Bid(player, buyer);
        Check(!Waiting(player), "the buyer didn't use the first clause");
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(29);
        Bid(second, buyer);
        CloseOrdinary(second);
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        Bid(second, buyer);
        Check(!Waiting(second), "the buyer still couldn't use another clause after 30 days");
        yield break;
    }

    private static IEnumerable<Wait> LoanRest()
    {
        var player = Ours();
        var buyer = Buyer();
        var before = DataFinances.TransferBudget;
        Bid(player, buyer);
        ComingUpTests.Lend(player, GlobalValues.DataTeam, Buyer(buyer.Id));
        Days(7);
        Check(ContractEngine.IsOnLoan(player) && !DataOffers.ReturnIsUserInTransfers(player), "the bid followed the player on loan");
        Same((before, 100_000), (DataFinances.TransferBudget, buyer.TransferBudget), "a release fee during a loan");
        yield break;
    }

    private static IEnumerable<Wait> Resting()
    {
        var player = Ours();
        var buyer = Buyer();
        Clause(player, daysLeft: 1);
        Bid(player, buyer);
        CloseOrdinary(player);
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Injured;
        Bid(player, buyer);
        CloseOrdinary(player);
        player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        buyer.TransferBudget--;
        Bid(player, buyer);
        CloseOrdinary(player);
        buyer.TransferBudget++;
        Bid(player, buyer);
        Check(!Waiting(player), "the fee was refused at exactly 60% of the budget");
        Days(7);
        Check(DataOffers.ReturnIsUserInTransfers(player), "no move at the limit");
        yield break;
    }

    private static IEnumerable<Wait> Buy(bool on)
    {
        On(Clauses);
        GlobalValues.DataTeam.ERS = DataTeam.MinERS;
        var player = OfferWindowTests.Targets().First(p => !p.WillRetire && p.TransferCost > 100_000 && !ContractEngine.IsOnLoan(p)
            && DataTeams.Get(p.TeamId) is { IsAcademy: false } club && club.GetAllPlayers().Count > 5
            && DataTeams.GetERSPlace(club) < DataTeams.GetERSPlace(GlobalValues.DataTeam)
            && MarketBook.MayDealWhilePlaying(club.Id) == MarketVerdict.Allowed
            && MarketBook.MayLoseRiflerCover(club, p) == MarketVerdict.Allowed && MarketBook.MayLoseAfterTitle(club) == MarketVerdict.Allowed
            && MarketBook.MayLeaveBeforeMajor(club, null) == MarketVerdict.Allowed && !StandingsCore.InCoreFreeze(club));
        player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        const int price = 1000; // An old price, well below what the club would accept now.
        Clause(player, price);
        var (money, rank) = (DataFinances.TransferBudget, GlobalValues.DataTeam.ERS);
        var engine = ContractEngine.Instance;
        engine.CreateTransferOffer(player, TypeContract.FULLTIME, 0, price, GlobalValues.CurrentDate.AddDays(20), false);
        var bid = DataOffers.TransferOffers.Snapshot().Single(o => o.UserId == player.Id && o._isActiveNegolations);
        Set(Mod, Clauses, on);
        engine.CreateSigningTransferEmail(bid);
        Same(on, Offers.Pending.Any(o => o.Kind == OfferKind.BidAgreed && o.Offer.Id == bid.Id), "whether we can offer the player terms");
        Same((money, rank), (DataFinances.TransferBudget, GlobalValues.DataTeam.ERS), "money and points before agreeing terms");
        Check(!DataOffers.ReturnIsUserInTransfers(player), "agreeing the fee signed the player too");
        if (!on) yield break;
        var seller = DataTeams.Get(player.TeamId);
        var before = seller.TransferBudget;
        Offers.Pending.Single(o => o.Offer.Id == bid.Id).Email.Content.Actions.Confirm();
        yield return Opened();
        yield return Wait.Pause(.5f);
        Check(Field("Term clause").text == "", "the old clause carried over to the new club");
        Field("Contract wage").text = $"{3 * player.ComputeWage(GlobalValues.TeamId, false)}";
        Field("Contract months").text = "24";
        PlusOfferTests.Press("Send");
        yield return Left();
        var sent = DataOffers.ContractOffers.Snapshot().Single(o => o.UserId == player.Id && o._isActiveNegolations);
        Near(1.1, Share(sent), "the wage when a stronger club's player gets no clause");
        engine.CreateSigningContractEmail(sent);
        Check(IsAgreed(sent), "the player didn't accept the high wage");
        if (!DataOffers.ContractTransfers.Contains(sent)) engine.AddToTransfer(sent);
        Finish(player);
        Same(GlobalValues.TeamId, player.TeamId, "the club after personal terms");
        Same((money - price, before + price), (DataFinances.TransferBudget, seller.TransferBudget), "the single purchase fee");
        Same(rank, GlobalValues.DataTeam.ERS, "the buyer's ranking points");
    }
}
