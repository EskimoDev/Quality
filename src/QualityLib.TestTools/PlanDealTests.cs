using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusOfferTests;
using static QualityLib.TestTools.PlusPlaceTests;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>
/// Buying one player with a payment plan, from the page to the first payment. The transfer budget never covers the whole price where that matters, so a
/// deal that wrongly takes all of it shows. The career is loaded again afterwards.
/// </summary>
internal static class PlanDealTests
{
    private const string PlanSwitch = "PaymentPlans";
    private const int Total = 1_800_000, Percent = 20, Months = 24, First = 360_000, Monthly = 60_000; // Example B of the design.

    internal static void Register()
    {
        Test("from the bid to the first payment", FromBidToPayment);
        Test("a second round", SecondRound);
        Test("cash after a plan", CashAfterPlan);
        Test("no release clause with a plan", ReleaseClause);
        Test("an error while they answer", ErrorInAnswer);
        Test("a contract that isn't agreed", NotAgreed);
        Test("off on the day of arrival", OffOnArrival);
        Test("the start of the plan is lost", LostStart);
        Test("buying a player back", BoughtBack);
        Test("the cards for what the club wants", Cards);
        Test("a bid in cash is as before", Cash);
        Test("a plan that is too small stays on the page", TooSmall);
        Test("nothing on the page while it's off", PageOff);
        Test("day 60 in the game's window", WindowStop);
        Test("day 60 on the page and a free loan", PageStop);
        Test("day 60 and an option to buy", OptionStop);
        Test("selling on day 60", SellDuringStop);
        Test("an agreed deal arrives after day 60", ArriveDuringStop);
        Test("switching off with a bid out and a deal agreed", SwitchWithBid);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("plus: payment plans, one player, " + name, Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    // The situation

    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;
    private static int Share => DataTeams.GetERSPlace(GlobalValues.DataTeam) <= 100 ? 80 : 75;
    private static string Dollars(long sum) => "$" + sum.ToString("N0", Translations.Culture);
    private static string Payments(int first, int months, int monthly) => $"{Dollars(first)} now, then {months} x {Dollars(monthly)}";

    /// <summary>Three full months with more income than any plan needs, and nothing owed in the other budgets.</summary>
    internal static void Ready(int transfer)
    {
        On(PlanSwitch);
        var month = new DateTime(Today.Year, Today.Month, 1);
        for (var back = 1; back <= 3; back++)
            DataFinances.Club.Transactions.Add(new DataTransaction { Date = new(month.AddMonths(-back).Ticks), TypeTransaction = FinanceType.SPONSOR, Amount = 1_000_000_000, Description = "Test" });
        (DataFinances.TransferBudget, DataFinances.UnlocatedBudget, DataFinances.WageBudget, DataFinances.MarketingBudget, DataFinances.Club.OperationalBudget) = (transfer, 0, 1_000_000, 0, 1_000_000);
    }

    /// <summary>Someone worth less than the plan of example B, whose club can let them go now.</summary>
    internal static DataPlayer Target() => OfferWindowTests.Targets().FirstOrDefault(p => !p.WillRetire && p.TransferCost is > 100_000 and < 1_200_000 && !ContractEngine.IsOnLoan(p)
        && DataTeams.Get(p.TeamId) is { IsAcademy: false, IsDisbanded: false } club && club.GetAllPlayers().Count > 5
        && MarketBook.MayDealWhilePlaying(club.Id) == MarketVerdict.Allowed && MarketBook.MayLoseRiflerCover(club, p) == MarketVerdict.Allowed
        && MarketBook.MayLoseAfterTitle(club) == MarketVerdict.Allowed && MarketBook.MayLeaveBeforeMajor(club, null) == MarketVerdict.Allowed
        && !StandingsCore.InCoreFreeze(club)) ?? throw new TestFailed("nobody can be bought in this career");

    private static object ThePlan() => Plans().Cast<object>().Single();
    private static int Of(object plan, string sum) => Read<int>(plan, sum);
    private static string StateOf(object plan) => $"{Read<object>(plan, "State")}";
    private static int Rule(string name, params object?[] values) => (int)Ask("PlanRules", name, values)!;

    /// <summary>Makes a bid that is out already one with a plan, as the page does.</summary>
    internal static object WithPlan(ContractOffer bid, int total)
    {
        var first = Rule("First", total, Percent);
        var plan = MadeUpPlan(bid.Id);
        plan["Seller"] = bid.TeamOutput;
        plan["Players"]![0]!["Id"] = bid.UserId;
        (plan["Total"], plan["First"], plan["Months"], plan["Left"]) = (total, first, Months, total - first);
        (plan["Monthly"], plan["Worth"], plan["LastWorth"]) = (Rule("Monthly", total, first, Months), Rule("Worth", total, first, Share), 0);
        (plan["State"], plan["Started"], plan["Next"], plan["Seen"]) = ("Open", null, null, null);
        (plan["Late"], plan["Sales"], plan["Booked"]) = (new JsonArray(), new JsonObject(), 0);
        var real = Real(plan);
        Check(Read<bool>(real, "Valid"), "the test made a plan that isn't valid");
        Plans().Clear();
        Plans().Add(real);
        bid.TransferPrice = first;
        return real;
    }

    private static ContractOffer BidFor(DataPlayer player) => DataOffers.TransferOffers.Snapshot().Single(o => o.UserId == player.Id && o._isActiveNegolations);

    /// <summary>A bid without the page.</summary>
    internal static ContractOffer SendDirectly(DataPlayer player, int price)
    {
        ContractEngine.Instance.CreateTransferOffer(player, TypeContract.FULLTIME, 0, price, GlobalValues.CurrentDate.AddDays(20), false);
        return BidFor(player);
    }

    /// <summary>An answer to a plan with a price. The plan is worth what the cash bid was.</summary>
    private static (PendingOffer Reply, object Plan) Haggling()
    {
        var reply = OfferWindowTests.TheirPrice(400_000, bid => WithPlan(bid, (int)(bid.TransferPrice * 10_000L / (Percent * 100 + (100 - Percent) * Share))));
        return (reply, ThePlan());
    }

    // The page

    private static RectTransform Part(string name) => DealPageTests.Part(name) ?? throw new TestFailed($"there is no {name} on the page{Reason()}");
    private static string Reason() => DealPageTests.Part("Why not") is { } why ? $". It says: {TextOf(why)}" : "";
    private static string TextOf(RectTransform part) => part.GetComponentInChildren<TMP_Text>().text;
    private static TMP_InputField Fee => Part("Offer fee").GetComponent<TMP_InputField>();
    private static int Typed => int.Parse(string.Concat(Fee.text.Where(char.IsDigit)));
    private static string FormFee => OfferWindow.Current?.Fee ?? throw new TestFailed("no form is open behind the page");

    /// <summary>What the box says about the plan: now, each month, the total and what it is worth to the club.</summary>
    private static (string Now, string Monthly, string Total, string Worth) InBox() => (TextOf(Part("Plan now")), TextOf(Part("Plan monthly")), TextOf(Part("Plan total")), TextOf(Part("Plan worth")));

    /// <summary>The cards on the page, from left to right.</summary>
    private static string[] Ways() => new[] { "Cash", "MoreNow", "Shorter", "HigherTotal" }.Where(way => DealPageTests.Part($"Plan {way}") != null).ToArray();
    private static string[] Marked() => Ways().Where(way => Part($"Plan {way}").GetComponentsInChildren<RectTransform>().Any(r => r.name == "Picked")).ToArray();
    private static bool OnCard(string way, string text) => Part($"Plan {way}").GetComponentsInChildren<TMP_Text>().Any(t => t.text == text);

    private static IEnumerable<Wait> Pick(string way)
    {
        RectTransform Button() => Part($"Plan {way}").GetComponentInChildren<Button>().GetComponent<RectTransform>();
        // Cards that were just drawn again can only be clicked from the next frame on.
        yield return Wait.Until(() => NativeTests.Hit(NativeTests.Middle(Button(), 0.5f)) is { } hit && hit.transform.IsChildOf(Button()), $"the mouse to reach the card {way}", 5f);
        NativeTests.Press(Button());
        yield return Wait.Pause(0.3f);
    }

    internal static IEnumerable<Wait> OpenFor(DataPlayer player)
    {
        foreach (var wait in DealPageTests.FromProfile(player)) yield return wait;
        yield return DealPageTests.Opened();
        yield return Wait.Pause(0.5f);
    }

    private static IEnumerable<Wait> OpenReply(PendingOffer reply)
    {
        reply.Email.Content.Actions.Confirm();
        yield return DealPageTests.Opened();
        yield return Wait.Pause(0.5f);
    }

    private static IEnumerable<Wait> Choose(string list, int at)
    {
        Part(list).GetComponentInChildren<TMP_Dropdown>().value = at;
        yield return Wait.Pause(0.3f);
    }

    internal static IEnumerable<Wait> ChoosePlan(int total)
    {
        Fee.text = $"{total}";
        foreach (var wait in Choose("Pay over", 2)) yield return wait; // 24 months.
        foreach (var wait in Choose("Pay now", 0)) yield return wait; // 20%.
    }

    /// <summary>A bid with the plan of example B, through the page.</summary>
    private static IEnumerable<Wait> SendExample(DataPlayer player)
    {
        foreach (var wait in OpenFor(player)) yield return wait;
        foreach (var wait in ChoosePlan(Total)) yield return wait;
        foreach (var wait in DealPageTests.Send()) yield return wait;
    }

    // The answers

    private static void WithYes(Action answer)
    {
        Func<ContractOffer, bool> yes = _ => true;
        Negotiations.AlwaysAccepted += yes;
        try { answer(); }
        finally { Negotiations.AlwaysAccepted -= yes; }
    }

    /// <summary>The club agrees.</summary>
    /// <returns>Its answer, and the two prices other mods saw in the bid meanwhile.</returns>
    internal static (PendingOffer Answer, (int Now, int Before) Seen) Agree(ContractOffer bid)
    {
        var seen = new List<(int, int)>();
        Action<PendingOffer> look = answer => { if (answer.Offer.Id == bid.Id) seen.Add((answer.Offer.TransferPrice, answer.Offer.PrevTransferPrice)); };
        Offers.BidAnswered += look;
        try { WithYes(() => ContractEngine.Instance.CreateSigningTransferEmail(bid)); }
        finally { Offers.BidAnswered -= look; }
        var agreed = Offers.Pending.FirstOrDefault(o => o.Kind == OfferKind.BidAgreed && o.Offer.Id == bid.Id) ?? throw new TestFailed("the club didn't agree");
        Same(1, seen.Count, "answers other mods heard of");
        return (agreed, seen[0]);
    }

    /// <summary>The offer to the player after their club has agreed.</summary>
    private static IEnumerable<Wait> SendTerms(PendingOffer agreed, Action onPage)
    {
        var player = agreed.Person.Cast<DataPlayer>();
        // The game's note about the bid covers the pages for two seconds, and the game's own window would open meanwhile. In play the answer comes days later.
        yield return Wait.Until(() => !PopupCreator.Instance._offerSendedPopup.gameObject.activeInHierarchy, "the game's note that the offer was sent to close", 5f);
        agreed.Email.Content.Actions.Confirm();
        yield return Opened();
        yield return Wait.Pause(0.5f);
        onPage();
        Field("Contract wage").text = $"{3 * player.ComputeWage(GlobalValues.TeamId, false)}";
        Field("Contract months").text = "24";
        PlusOfferTests.Press("Send");
        yield return Left();
    }

    private static ContractOffer Terms(string player) => DataOffers.ContractOffers.Snapshot().Single(o => o.UserId == player && o._isActiveNegolations);

    private static ContractOffer AgreeTerms(string player)
    {
        var sent = Terms(player);
        WithYes(() => ContractEngine.Instance.CreateSigningContractEmail(sent));
        Check(IsAgreed(sent), "the player didn't accept the high wage");
        if (!DataOffers.ContractTransfers.Contains(sent)) ContractEngine.Instance.AddToTransfer(sent);
        return DataOffers.ContractTransfers.Snapshot().Single(o => o.UserId == player && o._isActiveNegolations);
    }

    private static void Arrive(DataPlayer player, ContractOffer deal)
    {
        GlobalValues.CurrentDate = deal.TransferDate;
        ContractEngine.Instance.TickDueTransfersForTest(GlobalValues.TeamId);
        ContractEngine.Instance.TickDueTransfersForTest(GlobalValues.TeamId);
        Same(GlobalValues.TeamId, player.TeamId, "the player's club after the first day");
    }

    /// <summary>The fee in the player's history.</summary>
    private static int InHistory(DataPlayer player) => player.Contract.History.Snapshot().Last(o => o.Id == player.Contract.CurrentOffer.Id).TransferPrice;

    // The tests

    private static IEnumerable<Wait> FromBidToPayment()
    {
        const int budget = 1_000_000; // Less than the whole price.
        Ready(budget);
        var player = Target();
        var seller = DataTeams.Get(player.TeamId);
        var theirs = seller.TransferBudget;
        var worth = First + (Total - First) / 100 * Share;

        foreach (var wait in OpenFor(player)) yield return wait;
        foreach (var wait in ChoosePlan(Total)) yield return wait;
        Same((Total, $"{worth}"), (Typed, FormFee), "the fee on the page, and what the scout and the CFO judge");
        Same((Dollars(First), Dollars(Monthly), Dollars(Total), Dollars(worth)), InBox(), "the plan on the page");
        Check(DealPageTests.Says($"Each month, {Months} x") && DealPageTests.Says($"after {Dollars(First)} now"), "the number of payments or the part paid now isn't on the page");
        Check(Ways().Length == 0, $"a new bid has cards: {string.Join(", ", Ways())}");
        Check(DealPageTests.Says(Dollars(budget - First)), "the page doesn't show the transfer budget after the part up front");
        Check(DealPageTests.Part("Why not") == null, $"a plan that is fine has something in its way{Reason()}");
        foreach (var wait in DealPageTests.Send()) yield return wait;

        var bid = BidFor(player);
        var plan = ThePlan();
        Same((First, 0), (bid.TransferPrice, bid.PrevTransferPrice), "the prices in the game's bid");
        Same((bid.Id, "Open"), (Read<string>(plan, "Offer"), StateOf(plan)), "the plan of the bid");
        Same((Total, First, Months, Monthly, worth, 0), (Of(plan, "Total"), Of(plan, "First"), Of(plan, "Months"), Of(plan, "Monthly"), Of(plan, "Worth"), Of(plan, "LastWorth")), "the sums of the plan");

        var (agreed, seen) = Agree(bid);
        Same((worth, 0), seen, "the prices other mods see during the answer");
        Same((First, 0), (bid.TransferPrice, bid.PrevTransferPrice), "the prices in the game's bid after the answer");
        var letter = agreed.Email.BodyBeforeContent ?? "";
        Check(letter.Contains($"You offered {Dollars(Total)} with a payment plan: {Payments(First, Months, Monthly)}."), $"the letter doesn't name the plan: {letter}");
        Check(!letter.Contains(Dollars(worth)) && !letter.Contains($"{worth:N0}"), $"the letter names what the plan is worth: {letter}");

        foreach (var wait in SendTerms(agreed, () =>
        {
            Same((Dollars(Total), Payments(First, Months, Monthly)), (OnContractPage("Agreed fee"), OnContractPage("Payments")), "the fee and the payments on the contract page");
        })) yield return wait;
        Days(1);
        Same((1, "Open"), (Plans().Count, StateOf(plan)), "the plan during the contract talks");
        Same((0L, (long)Monthly), ((long, long)?)Ask("PaymentPlans", "MonthlyWith", Terms(player.Id), player.Id, false) ?? default, "what plans take a month, now and with this contract, for a later reply");
        var deal = AgreeTerms(player.Id);
        Same((First, deal.Id, "Agreed"), (deal.TransferPrice, Read<string>(plan, "Offer"), StateOf(plan)), "the agreed deal and its plan");
        Same((budget, theirs), (DataFinances.TransferBudget, seller.TransferBudget), "both transfer budgets before the first day");

        Arrive(player, deal);
        Same((budget - First, theirs + First), (DataFinances.TransferBudget, seller.TransferBudget), "both transfer budgets after the first day");
        Same(-First, DataFinances.Club.Transactions.Snapshot().Last(t => t.TypeTransaction == FinanceType.TRANSFER).Amount, "the booking of the first day");
        Same(Total, InHistory(player), "the fee in the player's history");
        Same(("Running", Total - First, 0), (StateOf(plan), Of(plan, "Left"), Of(plan, "Booked")), "the plan after the first day");
        Same(Today, Read<DateTime?>(plan, "Started"), "the day the plan began");

        while (Today.Day != 24) GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        DataFinances.TransferBudget = Monthly + 5;
        Days(1);
        Same((5, theirs + First + Monthly), (DataFinances.TransferBudget, seller.TransferBudget), "both transfer budgets on the 25th");
        Same((Total - First - Monthly, 1), (Of(plan, "Left"), Of(plan, "Booked")), "the plan on the 25th");
        Same(-Monthly, DataFinances.Club.Transactions.Snapshot().Last(t => t.TypeTransaction == FinanceType.TRANSFER).Amount, "the booking on the 25th");
        Same(Total, InHistory(player), "the fee in the player's history on the 25th");

        static string OnContractPage(string name) => TextOf(PlusOfferTests.Page!.GetComponentsInChildren<RectTransform>().FirstOrDefault(r => r.name == name) ?? throw new TestFailed($"the contract page has no {name}"));
    }

    private static IEnumerable<Wait> SecondRound()
    {
        Ready(1_000_000);
        var (reply, last) = Haggling();
        var (player, ask) = (reply.Person.Cast<DataPlayer>(), reply.Offer.CounterOffer);
        var (total, first, worth) = (Of(last, "Total"), Of(last, "First"), Of(last, "Worth"));
        Same((first, 0), (reply.Offer.TransferPrice, reply.Offer.PrevTransferPrice), "the prices in the first bid after the answer");
        Check(ask > worth, $"the club wants {ask}, not more than the {worth} the plan is worth");
        Check(reply.Email.BodyBeforeContent?.Contains("The price they name is for cash.") == true, "the letter doesn't say that the price is for cash");
        Ready(4 * ask);

        foreach (var wait in OpenReply(reply)) yield return wait;
        Same((total, $"{worth}"), (Typed, FormFee), "the reply starts with the last plan");
        Check(OnCard("Cash", $"{Dollars(ask)} now"), "the page doesn't name their price");
        foreach (var wait in Pick("HigherTotal")) yield return wait;
        Check(Typed > total && int.Parse(FormFee) >= ask, $"the card filled in {Typed}, which is worth {FormFee} of the {ask} they want");

        var second = 2 * ask;
        foreach (var wait in ChoosePlan(second)) yield return wait;
        foreach (var wait in DealPageTests.Send()) yield return wait;
        var bid = BidFor(player);
        var plan = ThePlan();
        Check(bid.Id != reply.Offer.Id && !reply.Offer._isActiveNegolations, "the first bid wasn't replaced");
        Same((Rule("First", second, Percent), first), (bid.TransferPrice, bid.PrevTransferPrice), "the prices in the second bid");
        Same((bid.Id, second, worth), (Read<string>(plan, "Offer"), Of(plan, "Total"), Of(plan, "LastWorth")), "the plan of the second bid");
        var (_, seen) = Agree(bid);
        Same((Of(plan, "Worth"), worth), seen, "the prices other mods see during the second answer");
        Same((Of(plan, "First"), first), (bid.TransferPrice, bid.PrevTransferPrice), "the prices in the second bid after the answer");
    }

    /// <summary>Which cards there are, what a pick fills in, and the mark. The cards stay the ones for your own plan until a field is changed by hand.</summary>
    private static IEnumerable<Wait> Cards()
    {
        Ready(1_000_000);
        var (reply, last) = Haggling();
        var (ask, total) = (reply.Offer.CounterOffer, Of(last, "Total"));
        Ready(4 * ask);
        foreach (var wait in OpenReply(reply)) yield return wait;

        // Worked out here once more: the least part now, the longest shorter plan and the total that are worth their price.
        var more = Enumerable.Range(1, 12).Select(i => Percent + 5 * i).FirstOrDefault(p => Rule("Worth", total, Rule("First", total, p), Share) >= ask);
        var isShorter = Rule("Worth", total, Rule("First", total, Percent), Share + 10) >= ask;
        var expected = new List<string> { "Cash" };
        if (more > 0) expected.Add("MoreNow");
        if (isShorter) expected.Add("Shorter");
        expected.Add("HigherTotal");
        var names = string.Join(", ", expected);
        Same(names, string.Join(", ", Ways()), "the cards");
        Same(0, Marked().Length, "marked cards before a pick");
        Same("Over 24 months", TextOf(Part("Bid plan")), "your own bid under the offers so far");
        Check(DealPageTests.Says("ask, in cash"), "their price isn't named as the one in cash");
        InPlace();

        if (more > 0)
        {
            foreach (var wait in Pick("MoreNow")) yield return wait;
            Same((total, more), (Typed, 20 + 5 * Part("Pay now").GetComponentInChildren<TMP_Dropdown>().value), "the total and the part now after More now");
            Same(("MoreNow", names), (string.Join(", ", Marked()), string.Join(", ", Ways())), "the mark and the cards after More now");
        }
        if (isShorter)
        {
            foreach (var wait in Pick("Shorter")) yield return wait;
            Same((total, 1, 0), (Typed, Part("Pay over").GetComponentInChildren<TMP_Dropdown>().value, Part("Pay now").GetComponentInChildren<TMP_Dropdown>().value), "the fields after Shorter");
            Same("Shorter", string.Join(", ", Marked()), "the mark after Shorter");
        }

        foreach (var wait in Pick("Cash")) yield return wait;
        Same((ask, $"{ask}", 0), (Typed, FormFee, Part("Pay over").GetComponentInChildren<TMP_Dropdown>().value), "the fields after Cash");
        Same(("Cash", names), (string.Join(", ", Marked()), string.Join(", ", Ways())), "the mark and the cards after Cash");
        InPlace();

        foreach (var wait in Pick("HigherTotal")) yield return wait;
        Check(Typed > total && int.Parse(FormFee) >= ask, $"Higher total filled in {Typed}, which is worth {FormFee} of the {ask} they want");
        Same(2, Part("Pay over").GetComponentInChildren<TMP_Dropdown>().value, "the length after Higher total");
        Same("HigherTotal", string.Join(", ", Marked()), "the mark after Higher total");

        Fee.text = $"{total}";
        Same((names, 0), (string.Join(", ", Ways()), Marked().Length), "the cards and marks after typing");
        foreach (var wait in Pick("HigherTotal")) yield return wait;
        foreach (var wait in Choose("Pay now", 1)) yield return wait;
        Same(0, Marked().Length, "marked cards after another part now");

        // Too little money, so a reason and the cards are there at once.
        Fee.text = $"{total}";
        DataFinances.TransferBudget = 0;
        foreach (var wait in Choose("Pay now", 0)) yield return wait;
        Check(Ways().Length > 1 && DealPageTests.Part("Why not") != null, "no reason together with the cards");
        InPlace();

        // Everything about the plan is below the lists, and above the buttons.
        void InPlace()
        {
            Canvas.ForceUpdateCanvases();
            var cards = Ways().Select(way => Edges(Part($"Plan {way}"))).ToList();
            var (box, lists, send) = (Edges(Part("Plan")), Edges(Part("Pay over")), Edges(Part("Send")));
            Check(lists.Low >= box.High - 1f && cards.All(c => box.Low > c.High), "the box or the cards overlap what is above them");
            Check(cards.Zip(cards.Skip(1)).All(pair => pair.First.Right < pair.Second.Left), "two cards overlap");
            var end = cards.Min(c => c.Low);
            if (DealPageTests.Part("Why not") is { } why)
            {
                Check(Edges(why).High < end, "the reason overlaps the cards");
                end = Edges(why).Low;
            }
            Check(end > send.High - 9f * Part("Plan").lossyScale.y, "the plan reaches into the buttons"); // The button's own size has 8 for its glow.
        }

        static (float Left, float Right, float Low, float High) Edges(RectTransform part)
        {
            var (low, high) = (part.TransformPoint(part.rect.min), part.TransformPoint(part.rect.max));
            return (low.x, high.x, low.y, high.y);
        }
    }

    private static IEnumerable<Wait> CashAfterPlan()
    {
        Ready(1_000_000);
        var (reply, last) = Haggling();
        var (player, ask, worth) = (reply.Person.Cast<DataPlayer>(), reply.Offer.CounterOffer, Of(last, "Worth"));
        Ready(4 * ask);
        foreach (var wait in OpenReply(reply)) yield return wait;
        foreach (var wait in Choose("Pay over", 0)) yield return wait;
        Same($"{Of(last, "Total")}", FormFee, "the game's fee once no plan is chosen");
        Check(DealPageTests.Part("Pay now") == null && DealPageTests.Part("Plan") == null && Ways().Length == 0, "the page still shows a plan");
        Fee.text = $"{ask}";
        foreach (var wait in DealPageTests.Send()) yield return wait;
        var bid = BidFor(player);
        Same(0, Plans().Count, "plans after a bid in cash");
        Same((ask, worth), (bid.TransferPrice, bid.PrevTransferPrice), "the price in cash, and what the plan before it was worth");
        var (_, seen) = Agree(bid);
        Same((ask, worth), seen, "the prices other mods see during the answer to cash");
    }

    private static IEnumerable<Wait> ReleaseClause()
    {
        Ready(1_000_000);
        On(PlusClauseTests.Clauses);
        var player = Target();
        player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        PlusClauseTests.Clause(player, 1_000);
        var bid = SendDirectly(player, First);
        Check((bool)Ask("PlusClauses", "MeetsPrice", bid)!, "cash doesn't meet the clause, so the test shows nothing");
        WithPlan(bid, Total);
        Check(!(bool)Ask("PlusClauses", "MeetsPrice", bid)!, "a plan meets the clause");

        var bound = 0;
        Action<ContractOffer> count = _ => bound++;
        Negotiations.PriceAgreed += count;
        try { ContractEngine.Instance.CreateSigningTransferEmail(bid); }
        finally { Negotiations.PriceAgreed -= count; }
        Same((0, First), (bound, bid.TransferPrice), "clauses used, and the price in the bid after the answer");
        yield break;
    }

    /// <summary>
    /// Runs what QualityLib does before or after a function of the game, without that function. An error inside the function can't be made here: one
    /// thrown from a patch isn't caught and closes the game.
    /// </summary>
    /// <param name="values">What the patch gets. An out parameter is filled in here.</param>
    internal static object? Hook(Type patch, string name, object?[] values) =>
        (AccessTools.Method(patch, name) ?? throw new TestFailed($"{patch.Name}.{name} is gone")).Invoke(null, values);

    /// <summary>The game stops between the two halves of our patch, so there is no answer.</summary>
    private static IEnumerable<Wait> ErrorInAnswer()
    {
        Ready(1_000_000);
        var bid = SendDirectly(Target(), First);
        var plan = WithPlan(bid, Total);
        Check(Negotiations.CanCountAs, "the patch isn't attached");
        var before = new object?[] { bid, null };
        Hook(typeof(CountedBidPatch), "Prefix", before);
        Same((Of(plan, "Worth"), 0), (bid.TransferPrice, bid.PrevTransferPrice), "the prices when the error came");
        Hook(typeof(CountedBidPatch), "Finalizer", new[] { before[1] });
        Same((First, 0), (bid.TransferPrice, bid.PrevTransferPrice), "the prices after the error");
        Same((1, "Open"), (Plans().Count, StateOf(plan)), "the plan after the error");
        Same((Of(plan, "Worth"), 0), Agree(bid).Seen, "the prices other mods see when they answer after all");
        yield break;
    }

    private static IEnumerable<Wait> NotAgreed()
    {
        const int budget = 1_000_000;
        Ready(budget);
        var player = Target();
        var (club, theirs) = (player.TeamId, DataTeams.Get(player.TeamId).TransferBudget);
        foreach (var wait in SendExample(player)) yield return wait;
        foreach (var wait in SendTerms(Agree(BidFor(player)).Answer, () => { })) yield return wait;
        var sent = Terms(player.Id);
        Days(1);
        Same(1, Plans().Count, "plans while the player thinks about it");

        Func<ContractOffer, bool> no = offer => offer.Id == sent.Id;
        Negotiations.Refuses += no;
        try { ContractEngine.Instance.CreateSigningContractEmail(sent); }
        finally { Negotiations.Refuses -= no; }
        Check(!IsAgreed(sent) && !sent._isActiveNegolations, "the player didn't end the talks");
        Days(1);
        Same((0, club), (Plans().Count, player.TeamId), "plans after the talks, and the player's club");
        Same((budget, theirs), (DataFinances.TransferBudget, DataTeams.Get(club).TransferBudget), "both transfer budgets after the talks");
    }

    /// <summary>The player comes for the part up front, as the game knows only that. The plan begins once Quality Plus is on again.</summary>
    private static IEnumerable<Wait> OffOnArrival()
    {
        const int budget = 1_000_000;
        Ready(budget);
        var player = Target();
        foreach (var wait in SendExample(player)) yield return wait;
        foreach (var wait in SendTerms(Agree(BidFor(player)).Answer, () => { })) yield return wait;
        var deal = AgreeTerms(player.Id);
        var plan = ThePlan();
        Set(Mod, "QualityPlus", false);
        Arrive(player, deal);
        Same((budget - First, First), (DataFinances.TransferBudget, InHistory(player)), "the transfer budget and the history with Quality Plus off");
        Same("Agreed", StateOf(plan), "the plan with Quality Plus off");

        Set(Mod, "QualityPlus", true);
        plan = ThePlan();
        Same(("Running", Total - First), (StateOf(plan), Of(plan, "Left")), "the plan once Quality Plus is on again");
        Same((budget - First, Total), (DataFinances.TransferBudget, InHistory(player)), "the transfer budget and the history once Quality Plus is on again");
        var next = Read<DateTime?>(plan, "Next") ?? throw new TestFailed("no payment is to come");
        Check(next.Day == 25 && next > Today, $"the next payment is on {next:yyyy-MM-dd}");
    }

    /// <summary>As after an error or a crash: the history has the whole price, but the plan is still the one of the bid.</summary>
    private static IEnumerable<Wait> LostStart()
    {
        const int budget = 1_000_000;
        Ready(budget);
        var player = Target();
        foreach (var wait in SendExample(player)) yield return wait;
        var bid = BidFor(player);
        var id = bid.Id;
        foreach (var wait in SendTerms(Agree(bid).Answer, () => { })) yield return wait;
        Arrive(player, AgreeTerms(player.Id));
        var plan = ThePlan();
        Same(("Running", Total), (StateOf(plan), InHistory(player)), "the plan and the history after the first day");

        AsBid();
        Ask("PaymentPlans", "Repair");
        Same((1, "Running", Total - First), (Plans().Count, StateOf(plan), Of(plan, "Left")), "the plan once its start was lost");
        Same((budget - First, Total), (DataFinances.TransferBudget, InHistory(player)), "the transfer budget and the history once its start was lost");

        // Paid at once for the same price, so nothing is owed.
        DataFinances.Club.Transactions.Snapshot().Last(t => t.TypeTransaction == FinanceType.TRANSFER && t.Amount == -First).Amount = -Total;
        AsBid();
        Ask("PaymentPlans", "Repair");
        Same(0, Plans().Count, "plans for a player who was paid at once");

        void AsBid()
        {
            var state = plan.GetType().GetProperty("State")!;
            state.SetValue(plan, Enum.Parse(state.PropertyType, "Open"));
            plan.GetType().GetProperty("Offer")!.SetValue(plan, id);
        }
    }

    /// <summary>Bought from the same club before for the same sum, and sold back. That deal isn't the arrival of the new bid.</summary>
    private static IEnumerable<Wait> BoughtBack()
    {
        Ready(1_000_000);
        var player = Target();
        var (mine, seller) = (GlobalValues.TeamId, player.TeamId);
        var bid = SendDirectly(player, First);
        var plan = WithPlan(bid, Total);
        Add(-400, mine, seller, First);
        Add(-200, seller, mine, 500_000);
        Ask("PaymentPlans", "Repair");
        Same((1, "Open", Total - First), (Plans().Count, StateOf(plan), Of(plan, "Left")), "the plan of a bid for a player you had before");
        Same((First, bid.Id), (bid.TransferPrice, Read<string>(plan, "Offer")), "the price in the bid, and the bid of the plan");

        // The player really comes now.
        Add(0, mine, seller, First);
        Ask("PaymentPlans", "Repair");
        Same("Running", StateOf(plan), "the plan once the player has come");
        yield break;

        void Add(int days, string to, string from, int price)
        {
            var deal = new ContractOffer(GlobalValues.CurrentDate.AddDays(days), 24, player, to, 0, price, TypeContract.FULLTIME, 0) { TeamOutput = from };
            deal._isActiveNegolations = false;
            player.Contract.History.Add(deal);
        }
    }

    private static IEnumerable<Wait> Cash()
    {
        const int fee = 300_000;
        Ready(1_000_000);
        var player = Target();
        foreach (var wait in OpenFor(player)) yield return wait;
        Same(0, Part("Pay over").GetComponentInChildren<TMP_Dropdown>().value, "a plan nobody asked for");
        Check(DealPageTests.Part("Pay now") == null && DealPageTests.Part("Plan") == null, "the page shows a plan nobody asked for");
        Fee.text = $"{fee}";
        Same($"{fee}", FormFee, "the fee in the game's form");
        foreach (var wait in DealPageTests.Send()) yield return wait;
        var bid = BidFor(player);
        Same((0, fee, 0), (Plans().Count, bid.TransferPrice, bid.PrevTransferPrice), "plans, and the prices in a bid in cash");
        var (agreed, seen) = Agree(bid);
        Same((fee, 0), seen, "the prices other mods see during the answer");
        Same((fee, 0), (bid.TransferPrice, bid.PrevTransferPrice), "the prices after the answer");
        Check(agreed.Email.BodyBeforeContent?.Contains("payment plan") != true, "the letter speaks of a plan");
    }

    private static IEnumerable<Wait> TooSmall()
    {
        Ready(1_000_000);
        var player = Target();
        foreach (var wait in OpenFor(player)) yield return wait;
        foreach (var wait in ChoosePlan(249_999)) yield return wait;
        Check(TextOf(Part("Why not")).Contains(Dollars(250_000)), $"the page doesn't say where plans start{Reason()}");
        DealPageTests.Click("Send");
        yield return Wait.Pause(0.3f);
        Check(DealPageTests.Part("Offer fee") != null, "the page closed");
        Check(!DataOffers.TransferOffers.Snapshot().Any(o => o.UserId == player.Id && o._isActiveNegolations), "a plan that is too small went out");
        Same((249_999, 0), (Typed, Plans().Count), "the fee on the page, and the plans");
    }

    private const string StopWords = "Pay it before bidding with a fee";

    private static object Late(int days) => PlanTests.Put(Experiments.Rivals().First(), 0, late: (75_000, days, 3_750));

    private static IEnumerable<Wait> WindowStop()
    {
        Ready(1_000_000);
        Set(Mod, PlanSwitch, false);
        Set(Mod, "OfferPage", false);
        Check(Offers.CanStopFees, "the two fee hooks aren't both attached");
        var player = Target();
        var plan = Late(60);
        foreach (var wait in DealPageTests.FromProfile(player)) yield return wait;
        yield return Wait.Pause(0.5f);
        var popup = OfferWindowTests.Popup;
        Check(popup.gameObject.activeInHierarchy && OfferWindow.Current == null, "the game's window didn't open");
        var before = OfferWindowTests.State();
        foreach (var fee in new[] { 300_000, 1_100_000 })
        {
            Send(fee);
            var notice = PopupCreator.Instance._notification;
            Check(notice.gameObject.activeInHierarchy && popup.gameObject.activeInHierarchy, $"no refusal for {fee}");
            Same(fee == 300_000, notice.GetComponentsInChildren<TMP_Text>().Any(t => t.text?.Contains(StopWords) == true), "our reason only for the affordable fee");
            notice.Close();
            Same(before, OfferWindowTests.State(), "the refused bid, mail and budgets");
        }
        Check((bool)Ask("PaymentPlans", "PayOff", plan, 78_750)!, "couldn't clear the late payment");
        Send(300_000);
        Same(300_000, BidFor(player).TransferPrice, "the same bid after payment");
        PopupCreator.Instance._offerSendedPopup.gameObject.SetActive(false);

        void Send(int fee)
        {
            popup._feeTxt.text = $"{fee}";
            popup._feeTxt.onEndEdit.Invoke(popup._feeTxt.text);
            popup.CreateOffer();
        }
    }

    private static IEnumerable<Wait> PageStop()
    {
        Ready(1_000_000);
        var player = OfferWindowTests.Targets().First(p => p.Contract.EndDate.Ticks > GlobalValues.CurrentDate.AddYears(1).Ticks);
        Late(59);
        foreach (var wait in OpenFor(player)) yield return wait;
        Fee.text = "300000";
        Check(!DealPageTests.Says(StopWords), "stopped a cash bid on day 59");
        Plans().Clear();
        Late(61); // Send must check again even when the page still shows the old answer.
        DealPageTests.Click("Send");
        yield return Wait.Pause(0.3f);
        Check(DealPageTests.Says(StopWords) && !GamePages.IsCovered() && !DataOffers.HasActiveNegotiations(player), "the page didn't stop the cash bid itself");
        foreach (var wait in Choose("Offer type", 1)) yield return wait;
        Fee.text = "20000";
        Check(DealPageTests.Says(StopWords), "no stop for a loan fee");
        Fee.text = "0";
        Check(!DealPageTests.Says(StopWords), "stopped a free loan");
        foreach (var wait in DealPageTests.Send()) yield return wait;
        var bid = BidFor(player);
        Same((TypeContract.LOAN, 0), (bid.TypeContract, bid.TransferPrice), "the loan bid");
    }

    /// <summary>The loan itself is free, but the option costs 10% of its price on the first day.</summary>
    private static IEnumerable<Wait> OptionStop()
    {
        Ready(1_000_000);
        Set(Mod, "LoanOptions", true);
        // No club gives an option on its two best.
        var player = OfferWindowTests.Targets().First(p => !p.WillRetire && p.Contract.EndDate.Ticks > GlobalValues.CurrentDate.AddYears(1).Ticks
            && DataTeams.Get(p.TeamId) is { IsAcademy: false } club && club.GetAllPlayers().Snapshot().Count(other => other.Rating > p.Rating) >= 2);
        Late(60);
        foreach (var wait in OpenFor(player)) yield return wait;
        foreach (var wait in Choose("Offer type", 1)) yield return wait;
        Fee.text = "0";
        Check(!DealPageTests.Says(StopWords), "stopped a free loan without an option");
        foreach (var wait in Choose("Offer option", 1)) yield return wait;
        Same(0, Typed, "the loan fee with an option");
        Check(DealPageTests.Says(StopWords), "no stop for the fee of an option");
        DealPageTests.Click("Send");
        yield return Wait.Pause(0.3f);
        Check(!DataOffers.HasActiveNegotiations(player), "a loan with a paid option went out");
        foreach (var wait in Choose("Offer option", 0)) yield return wait;
        Check(!DealPageTests.Says(StopWords), "the stop stayed after the option was taken back");
    }

    private static IEnumerable<Wait> SellDuringStop()
    {
        Ready(1_000_000);
        Late(60);
        var bid = OfferWindowTests.Incoming();
        foreach (var wait in OpenReply(bid)) yield return wait;
        Check(!DealPageTests.Says(StopWords), "stopped a sale");
        foreach (var wait in DealPageTests.Send()) yield return wait;
        Check(DataOffers.ContractTransfers.Contains(bid.Offer), "the sale didn't go through");
    }

    private static IEnumerable<Wait> ArriveDuringStop()
    {
        Ready(1_000_000);
        var player = Target();
        foreach (var wait in SendExample(player)) yield return wait;
        foreach (var wait in SendTerms(Agree(BidFor(player)).Answer, () => { })) yield return wait;
        var deal = AgreeTerms(player.Id);
        var plan = ThePlan();
        Late(60);
        Arrive(player, deal);
        Same(("Running", Total, 1_000_000 - First), (StateOf(plan), InHistory(player), DataFinances.TransferBudget), "the agreed purchase during the stop");
    }

    private static IEnumerable<Wait> SwitchWithBid()
    {
        Ready(1_000_000);
        var player = Target();
        foreach (var wait in SendExample(player)) yield return wait;
        var plan = ThePlan();
        PlanTests.PlanRow.Set(false);
        Check(Visible($"Your bid for {player.Nick} includes {Dollars(First)} up front and {Dollars(Total - First)} later") == 1, "missing bid or wrong price");
        ModesTests.Click("Close");
        ModMenu.Close();
        Check(PlanTests.PlanRow.Get() && ThePlan() == plan && BidFor(player).TransferPrice == First, "Cancel changed the bid");
        foreach (var wait in SendTerms(Agree(BidFor(player)).Answer, () => { })) yield return wait;
        var deal = AgreeTerms(player.Id);
        PlanTests.PlanRow.Set(false);
        Check(Visible($"You agreed to pay {Dollars(First)} for {player.Nick} on arrival and {Dollars(Total - First)} later") == 1, "missing agreed price");
        ModesTests.Click("Switch off");
        ModMenu.Close();
        Check(!PlanTests.PlanRow.Get() && ThePlan() == plan, "the agreement changed");
        Arrive(player, deal);
        Same(("Running", Total, 1_000_000 - First), (StateOf(plan), InHistory(player), DataFinances.TransferBudget), "the existing agreement with new plans off");
    }

    private static IEnumerable<Wait> PageOff()
    {
        Ready(1_000_000);
        Set(Mod, PlanSwitch, false);
        var player = Target();
        foreach (var wait in OpenFor(player)) yield return wait;
        Fee.text = "300000";
        yield return Wait.Pause(0.3f);
        foreach (var name in new[] { "Pay over", "Pay now", "Plan", "Plan Cash", "Bid plan", "Why not" }) Check(DealPageTests.Part(name) == null, $"{name} is on the page although payment plans are off");
        Same("300000", FormFee, "the fee in the game's form");
        foreach (var wait in DealPageTests.Send()) yield return wait;
        Same((300_000, 0), (BidFor(player).TransferPrice, Plans().Count), "the price in the bid, and the plans while they are off");
    }
}
