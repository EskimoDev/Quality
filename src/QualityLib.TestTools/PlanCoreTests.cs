using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using HarmonyLib;
using TMPro;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusOfferTests;
using static QualityLib.TestTools.PlusPlaceTests;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>
/// Buying a core with a payment plan, 40% now and the rest over 24 months. Money is counted in the budgets of both clubs. There is always enough for the
/// whole price unless a test says otherwise, so a Confirm that wrongly takes all of it shows.
/// </summary>
internal static partial class CorePageTests
{
    private const string PlanSwitch = "PaymentPlans";
    private const int PartNow = 40, Over = 24;

    private static bool _executePatched, _executeFails, _sponsorsPatched, _sponsorsFail;
    private static int _executePrice;

    internal static void RegisterPlans()
    {
        CoreTests.Test("payment plan, the chance is the one of its worth", PlanChance);
        CoreTests.Test("payment plan, only the part up front is paid, then the 25th", PlanSale);
        CoreTests.Test("payment plan, a budget too small for the first two payments", PlanShort);
        CoreTests.Test("payment plan, all five budgets together too small", PlanTogether);
        CoreTests.Test("payment plan, the game refuses the sale", PlanRefused);
        CoreTests.Test("payment plan, an error before the sale", PlanErrorBefore);
        CoreTests.Test("payment plan, an error during the sale", PlanErrorDuring);
        CoreTests.Test("payment plan, an error once some have moved", PlanErrorHalfway);
        CoreTests.Test("payment plan, an error after everyone has moved", PlanErrorLate);
        CoreTests.Test("payment plan, the game's sale is stopped by an error", PlanErrorDuringInGame);
        CoreTests.Test("payment plan, the game's own error once some have moved", PlanErrorHalfwayInGame);
        CoreTests.Test("payment plan, the game's own error after everyone has moved", PlanErrorLateInGame);
        CoreTests.Test("payment plan, an error of ours after the sale", PlanLost);
        CoreTests.Test("payment plan, a sale at 4 times", PlanHighSale);
        CoreTests.Test("payment plan, 60 days after a club's no", PlanWait);
        CoreTests.Test("payment plan, another plan 60 days late at Confirm", PlanStop);
        CoreTests.Test("payment plan, the fees of a sale that didn't happen", PlanOldFees);
        CoreTests.Test("payment plan, the fees of a stopped sale during a day", PlanOldFeesInDay);
        CoreTests.Test("payment plan, another plan goes on while it's off", PlanOther);
        CoreTests.Test("payment plan, the page says why not", PlanReasons);
        CoreTests.Test("payment plan, switched off while the bid is out", PlanSwitchedOff);
        CoreTests.Test("payment plan, a career that answers no", PlanOffHere);
        CoreTests.Test("payment plan, the question about a career names the bid", PlanAsked);
        CoreTests.Test("payment plan, a bid after loading", PlanLoaded);
        CoreTests.Test("payment plan, the bid ends when Quality Plus stops", PlanStopped);
        CoreTests.Test("payment plan, a cash bid is as before", PlanCash);
        CoreTests.Test("payment plan, the page", PlanPage);
        CoreTests.Test("payment plan, worth less than the players", PlanTooLow);
        CoreTests.Test("payment plan, nothing on the page while it's off", PlanPageOff);
    }

    // The situation

    /// <summary>A club to buy from, and three full months with more income than any plan needs.</summary>
    private static (DataTeam Seller, List<DataPlayer> Three) ReadyForPlan()
    {
        var (seller, five) = CoreTests.Target();
        On(PlanSwitch);
        var month = new DateTime(CoreTests.Today.Year, CoreTests.Today.Month, 1);
        for (var back = 1; back <= 3; back++)
            DataFinances.Club.Transactions.Add(new DataTransaction { Date = new(month.AddMonths(-back).Ticks), TypeTransaction = FinanceType.SPONSOR, Amount = 1_000_000_000, Description = "Test" });
        return (seller, five.Take(3).ToList());
    }

    private static RosterBuyoutOffer SendPlan(DataTeam seller, List<DataPlayer> three, float times = 1.5f)
    {
        TrySendPlan(seller, three, times);
        return RosterBuyout.Pending() ?? throw new TestFailed("the bid with a plan didn't go out");
    }

    private static void TrySendPlan(DataTeam seller, List<DataPlayer> three, float times = 1.5f)
    {
        var type = AccessTools.TypeByName("Quality.PaymentPlans+Choice") ?? throw new TestFailed("Quality.PaymentPlans.Choice is gone");
        Ask("PaymentPlans", "Send", seller, three, times, Activator.CreateInstance(type, PartNow, Over));
        PopupCreator.Instance._offerSendedPopup.gameObject.SetActive(false);
    }

    private static object ThePlan() => Plans().Cast<object>().Single();
    private static int Of(object plan, string sum) => Read<int>(plan, sum);
    private static string StateOf(object plan) => $"{Read<object>(plan, "State")}";
    private static string Dollars(long sum) => "$" + sum.ToString("N0", Translations.Culture);

    /// <summary>After a Confirm that has to go through.</summary>
    private static void Came(RosterBuyoutOffer offer, List<DataPlayer> three)
    {
        if (three.Any(p => p.TeamId != GlobalValues.TeamId)) DataFinances.TransferBudget = 1_000_000_000; // Then a no by the game isn't about the money.
        CoreTests.Sold(offer, three);
    }

    private static void NobodyCame(DataTeam seller, List<DataPlayer> three, RosterBuyoutOffer offer, int total, (int Ours, int Theirs) before, string when)
    {
        Check(three.All(p => p.TeamId == seller.Id), $"someone moved {when}");
        Same(before, (DataFinances.TransferBudget, seller.TransferBudget), $"both transfer budgets {when}");
        Same(total, offer.Price, $"the price in the game's bid {when}");
        Same("Open", StateOf(ThePlan()), $"the plan {when}");
    }

    /// <summary>What the history of each player says about their fee.</summary>
    private static List<int> Fees(IEnumerable<DataPlayer> players) =>
        players.Select(p => p.Contract.History.Snapshot().Last(o => o.Id == p.Contract.CurrentOffer.Id).TransferPrice).ToList();

    /// <summary>Another plan that runs: 75,000 a month for one of your own players, due tomorrow.</summary>
    /// <param name="late">Days one of its payments is late, or below 0 for none.</param>
    private static object AddOther(DataTeam seller, string offer = "other-1", int late = -1)
    {
        var plan = MadeUpPlan(offer);
        plan["Seller"] = seller.Id;
        plan["Players"]![0]!["Id"] = Players(1).Single().Id;
        (plan["Left"], plan["Booked"], plan["Sales"]) = (1_725_000, 1, new JsonObject());
        plan["Late"] = late < 0 ? new JsonArray() : JsonSerializer.SerializeToNode(new[] { new { Sum = 75_000, Days = late, Fee = 0 } });
        (plan["Started"], plan["Seen"], plan["Next"]) = (CoreTests.Today.AddDays(-90), CoreTests.Today, CoreTests.Today.AddDays(1));
        var real = Real(plan);
        Check(Read<bool>(real, "Valid"), "the test made a plan that isn't valid");
        Plans().Add(real);
        return real;
    }

    // The three tests that end in InGame make a real error inside the game's sale. The others run QualityLib's two halves of Confirm without the game's part,
    // and bring about what the game would have left behind when it stopped.

    /// <summary>What happens on Confirm before the game's sale. The bid holds only the part up front afterwards.</summary>
    /// <returns>What <see cref="AfterError"/> needs.</returns>
    private static object BeforeSale(DataEmail letter, RosterBuyoutOffer offer)
    {
        Check(RosterBuyouts.CanWatch, "the patches aren't attached");
        var first = Of(ThePlan(), "First");
        var values = new object?[] { letter.Content.Actions.Cast<RosterBuyoutEmailActions>(), null };
        Check(PlanDealTests.Hook(typeof(BuyoutConfirmPatch), "Prefix", values) is true, "the sale was stopped before it began");
        Same(first, offer.Price, "the price during the sale");
        return values[1] ?? throw new TestFailed("nothing was noted before the sale");
    }

    /// <summary>What still happens when the game's sale stops with an error.</summary>
    private static void AfterError(object before) => PlanDealTests.Hook(typeof(BuyoutConfirmPatch), "Finalizer", new[] { before });

    /// <summary>The game takes the bid off its list first, then moves one after the other, and books the price last.</summary>
    /// <returns>Their fees together.</returns>
    private static int MoveUnpaid(RosterBuyoutOffer offer, IEnumerable<DataPlayer> players)
    {
        Check(RosterBuyout.Withdraw(offer), "the bid can't be taken off the game's list");
        var deals = players.Select(p => PlusTests.Offer(p, GlobalValues.TeamId)).ToList();
        foreach (var deal in deals) ContractEngine.CreateNewContractPlayer(deal);
        return deals.Sum(deal => deal.TransferPrice);
    }

    // The tests

    private static IEnumerable<Wait> PlanChance()
    {
        var (seller, three) = ReadyForPlan();
        var value = PriceAt(three, 1f);
        var share = DataTeams.GetERSPlace(GlobalValues.DataTeam) <= 100 ? 80 : 75;
        foreach (var times in new[] { 1.5f, 2f, 4f })
        {
            var offer = SendPlan(seller, three, times);
            var total = PriceAt(three, times);
            var first = (int)(total * 40L / 100);
            var worth = (int)(first + ((long)total - first) * share / 100);
            var plan = ThePlan();
            Same((total, total, first, worth, "Open"), (offer.Price, Of(plan, "Total"), Of(plan, "First"), Of(plan, "Worth"), StateOf(plan)), $"the bid and its plan at {times} times");

            // The curve once more, on its own: the game's chance up to 2 times, then up to 70 at 6.
            var counts = (float)((double)worth / value);
            var game = GameChance(seller, three, Math.Min(counts, 2f));
            var expected = counts <= 2f ? game : (int)Math.Round(game + (Math.Max(70, game) - game) * (1d - Math.Pow((6f - counts) / 4f, 1.5d)));
            Same(expected, offer.WillingnessPercent, $"the chance at {times} times");
            Check(RosterBuyout.Withdraw(offer), "the bid can't be withdrawn");
        }
        Days(1);
        Same(0, Plans().Count, "plans a day after the bid ended");
        yield break;
    }

    private static IEnumerable<Wait> PlanSale()
    {
        var (seller, three) = ReadyForPlan();
        var offer = SendPlan(seller, three);
        var plan = ThePlan();
        var (total, first, monthly) = (offer.Price, Of(plan, "First"), Of(plan, "Monthly"));
        var letter = CoreTests.Letter(offer);
        DataFinances.TransferBudget = first + monthly; // Far less than the whole price.
        var theirs = seller.TransferBudget;
        var values = three.Select(p => (long)p.TransferCost).ToList();
        var during = new List<int>(); // What other mods see while the sale goes on. Afterwards the fees are set once more.
        Action<Signing> look = signing => { if (three.Any(p => p.Id == signing.Person.Id)) during.Add(signing.Contract.TransferPrice); };
        GameEvents.ContractStarted += look;
        try { CoreTests.Confirm(letter); }
        finally { GameEvents.ContractStarted -= look; }
        Came(offer, three);
        Same((3, total), (during.Count, during.Sum()), "the contracts that started during the sale, and their fees together");

        Same((monthly, theirs + first), (DataFinances.TransferBudget, seller.TransferBudget), "both transfer budgets after the sale");
        Same(total, offer.Price, "the price in the game's bid after the sale");
        Check(!letter.IsActive, "the letter is still open");
        Same(("Running", total - first), (StateOf(plan), Of(plan, "Left")), "the plan after the sale");
        var fees = Fees(three);
        Same(total, fees.Sum(), "the fees in the players' histories together");
        for (var i = 0; i < 3; i++) Check(Math.Abs(fees[i] - (double)total * values[i] / values.Sum()) <= 2d, $"the fee of {three[i].Nick} is {fees[i]:N0}, which isn't their part of {total:N0}");

        while (CoreTests.Today.Day != 24) GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        DataFinances.TransferBudget = monthly + 5;
        Days(1);
        Same((5, theirs + first + monthly), (DataFinances.TransferBudget, seller.TransferBudget), "both transfer budgets on the 25th");
        Same((total - first - monthly, 1), (Of(plan, "Left"), Of(plan, "Booked")), "the plan on the 25th");
        yield break;
    }

    private static IEnumerable<Wait> PlanShort()
    {
        var (seller, three) = ReadyForPlan();
        var offer = SendPlan(seller, three);
        var (total, needed) = (offer.Price, Of(ThePlan(), "First") + Of(ThePlan(), "Monthly"));
        var letter = CoreTests.Letter(offer);
        DataFinances.TransferBudget = needed - 1;
        var before = (DataFinances.TransferBudget, seller.TransferBudget);
        CoreTests.Confirm(letter);
        NobodyCame(seller, three, offer, total, before, "with $1 too little");
        Check(letter.IsActive && RosterBuyout.HasPending(), "the bid ended, although money can still come in");
        yield return Wait.Pause(0.3f);
        Check(Visible(Dollars(needed)) > 0, "no message says how much is needed");
        DataFinances.TransferBudget = needed;
        CoreTests.Confirm(letter);
        Came(offer, three);
    }

    /// <summary>The transfer budget is large enough, but the marketing budget is far below zero. The game would start a bankruptcy.</summary>
    private static IEnumerable<Wait> PlanTogether()
    {
        var (seller, three) = ReadyForPlan();
        var offer = SendPlan(seller, three);
        var (total, needed) = (offer.Price, Of(ThePlan(), "First") + Of(ThePlan(), "Monthly"));
        Check(RosterBuyout.Withdraw(offer), "the bid can't be withdrawn");

        Together(-1);
        TrySendPlan(seller, three);
        Check(!RosterBuyout.HasPending(), "a plan went out with $1 too little in all five budgets");
        Together(0);
        offer = SendPlan(seller, three);
        Same(total, offer.Price, "the price of the second bid");

        var letter = CoreTests.Letter(offer);
        Together(-1);
        var before = (DataFinances.TransferBudget, seller.TransferBudget);
        CoreTests.Confirm(letter);
        NobodyCame(seller, three, offer, total, before, "with $1 too little in all five budgets");
        Check(letter.IsActive && RosterBuyout.HasPending(), "the bid ended, although money can still come in");
        yield return Wait.Pause(0.3f);
        Check(Visible("all five budgets together") > 0, "no message says that all budgets together are too small");
        Together(0);
        CoreTests.Confirm(letter);
        Came(offer, three);
        Check(DataFinances.TotalBudget >= 0, $"all five budgets together are at {DataFinances.TotalBudget:N0} after the sale");

        // What is left for the first part and the first payment once the severance and the moving bonuses are paid.
        void Together(int spare)
        {
            DataFinances.TransferBudget = needed + 1_000_000;
            var others = (long)DataFinances.TransferBudget + DataFinances.UnlocatedBudget + DataFinances.WageBudget + DataFinances.Club.OperationalBudget;
            DataFinances.MarketingBudget = (int)(needed + (long)CoreTests.Released(three).Sum + three.Sum(p => 2L * p.Salary) + spare - others);
        }
    }

    /// <summary>The wages are too high, which only the game checks, so after the price was changed.</summary>
    private static IEnumerable<Wait> PlanRefused()
    {
        var (seller, three) = ReadyForPlan();
        var offer = SendPlan(seller, three);
        var total = offer.Price;
        var letter = CoreTests.Letter(offer);
        DataFinances.WageBudget = 0;
        var before = (DataFinances.TransferBudget, seller.TransferBudget);
        CoreTests.Confirm(letter);
        SkipIf(three.All(p => p.TeamId == GlobalValues.TeamId), "the game takes players it has no wages for");
        NobodyCame(seller, three, offer, total, before, "after a refusal by the game");
        yield break;
    }

    private static IEnumerable<Wait> PlanErrorBefore()
    {
        var (seller, three) = ReadyForPlan();
        var offer = SendPlan(seller, three);
        var total = offer.Price;
        var letter = CoreTests.Letter(offer);
        var before = (DataFinances.TransferBudget, seller.TransferBudget);
        foreach (var (other, what) in new (Func<RosterBuyoutOffer, int>, string)[]
        {
            (_ => throw new InvalidOperationException("on purpose"), "after an error"), (_ => 1, "with two different parts"), (_ => -1, "with a part below zero"), (o => o.Price + 1, "with a part above the price"),
        })
        {
            RosterBuyouts.PaysNow += other;
            try { CoreTests.Confirm(letter); }
            finally { RosterBuyouts.PaysNow -= other; }
            NobodyCame(seller, three, offer, total, before, what);
            Check(letter.IsActive, $"the letter closed {what}");
            Same(1, Errors.Take().Count, $"errors logged {what}"); // Also keeps this one from failing the test.
        }
        CoreTests.Confirm(letter);
        Came(offer, three);
        yield break;
    }

    /// <summary>Before anyone has moved. The bid stays open, and the next Confirm works.</summary>
    private static IEnumerable<Wait> PlanErrorDuring()
    {
        var (seller, three) = ReadyForPlan();
        var offer = SendPlan(seller, three);
        var (total, first) = (offer.Price, Of(ThePlan(), "First"));
        var letter = CoreTests.Letter(offer);
        var before = (Ours: DataFinances.TransferBudget, Theirs: seller.TransferBudget);
        AfterError(BeforeSale(letter, offer));
        NobodyCame(seller, three, offer, total, before, "after an error in the game's sale");
        CoreTests.Confirm(letter);
        Came(offer, three);
        Same((before.Ours - first, before.Theirs + first), (DataFinances.TransferBudget, seller.TransferBudget), "both transfer budgets after the second Confirm");
        yield break;
    }

    /// <summary>One of the three has moved, and nothing is paid.</summary>
    private static IEnumerable<Wait> PlanErrorHalfway()
    {
        var (seller, three) = ReadyForPlan();
        var offer = SendPlan(seller, three);
        var total = offer.Price;
        var letter = CoreTests.Letter(offer);
        var before = (DataFinances.TransferBudget, seller.TransferBudget);
        var noted = BeforeSale(letter, offer);
        MoveUnpaid(offer, three.Take(1));
        AfterError(noted);
        Same(1, three.Count(p => p.TeamId == GlobalValues.TeamId), "players who have moved");
        Same(before, (DataFinances.TransferBudget, seller.TransferBudget), "both transfer budgets after an error halfway");
        Same((total, "Open"), (offer.Price, StateOf(ThePlan())), "the price in the game's bid and the plan after an error halfway");
        Days(1);
        Same(0, Plans().Count, "plans a day later");
        Check(Errors.Take().Any(e => e.Contains("only some of its players")), "the log doesn't say that the plan was dropped");
        Same(before, (DataFinances.TransferBudget, seller.TransferBudget), "both transfer budgets a day later");
        yield break;
    }

    /// <summary>Everyone has moved, and the price isn't booked yet.</summary>
    private static IEnumerable<Wait> PlanErrorLate()
    {
        var (seller, three) = ReadyForPlan();
        var offer = SendPlan(seller, three);
        var (total, first) = (offer.Price, Of(ThePlan(), "First"));
        var letter = CoreTests.Letter(offer);
        var before = (DataFinances.TransferBudget, seller.TransferBudget);
        var noted = BeforeSale(letter, offer);
        var fees = MoveUnpaid(offer, three);
        AfterError(noted);
        var errors = Errors.Take();
        Check(three.All(p => p.TeamId == GlobalValues.TeamId), "only some of the players came");
        Same(total, fees, "the fees of the three together");
        Same(before, (DataFinances.TransferBudget, seller.TransferBudget), "both transfer budgets after a late error");
        Same(total, offer.Price, "the price in the game's bid after a late error");
        Same(("Running", total - first), (StateOf(ThePlan()), Of(ThePlan(), "Left")), "the plan after a late error");
        Check(errors.Any(e => e.Contains("isn't in the game's books")), "the log doesn't say that the part up front is missing");
        yield return Wait.Pause(0.3f);
        Check(Visible("You paid") == 0 && Visible("Your payment plan has begun") > 0, "the message speaks of a payment that wasn't made, or there is none");
    }

    // The same three with a real error inside the sale. They show that our clean-up runs then too.

    /// <summary>A Confirm during which the game itself fails. Whether that error comes this far depends on the loader.</summary>
    private static void ConfirmWithError(DataEmail letter)
    {
        try { CoreTests.Confirm(letter); }
        catch (Exception e) when (e is not TestFailed) { }
    }

    private static IEnumerable<Wait> PlanErrorDuringInGame()
    {
        if (!_executePatched)
        {
            // The one with the refusal, which is what the letter calls.
            var execute = typeof(RosterBuyout).GetMethods().Single(m => m.Name == nameof(RosterBuyout.Execute) && m.GetParameters().Length == 3);
            new Harmony(Plugin.Id + ".plancore").Patch(execute, prefix: new HarmonyMethod(typeof(CorePageTests), nameof(FailExecute)));
            _executePatched = true;
        }
        var (seller, three) = ReadyForPlan();
        var offer = SendPlan(seller, three);
        var (total, first) = (offer.Price, Of(ThePlan(), "First"));
        var letter = CoreTests.Letter(offer);
        var before = (DataFinances.TransferBudget, seller.TransferBudget);
        try
        {
            (_executeFails, _executePrice) = (true, 0);
            CoreTests.Confirm(letter);
        }
        finally { _executeFails = false; }
        Errors.Take(); // The loader logs it in its own way.
        Same(first, _executePrice, "the price during the sale");
        NobodyCame(seller, three, offer, total, before, "after an error in the game's sale");
        yield break;
    }

    private static void FailExecute(RosterBuyoutOffer __0)
    {
        if (!_executeFails) return;
        _executePrice = __0.Price;
        throw new InvalidOperationException("on purpose");
    }

    // A patch that throws can't be used for the next two: the loader keeps its error inside the patched function, and the sale goes on. So the game gets
    // something it can't work with, and the error is its own.

    /// <summary>The last of the three has no contract to read once the first one has moved.</summary>
    private static IEnumerable<Wait> PlanErrorHalfwayInGame()
    {
        var (seller, three) = ReadyForPlan();
        var offer = SendPlan(seller, three);
        var total = offer.Price;
        var letter = CoreTests.Letter(offer);
        var before = (DataFinances.TransferBudget, seller.TransferBudget);
        var last = DataPlayers.Get(offer.PlayerIds.Snapshot().Last());
        MemberContract? contract = null;
        Action<Signing> spoil = signing =>
        {
            if (contract != null || signing.Person.Id == last.Id) return;
            contract = last.Contract;
            last.Contract = null;
        };
        GameEvents.ContractStarted += spoil;
        try { ConfirmWithError(letter); }
        finally
        {
            GameEvents.ContractStarted -= spoil;
            if (contract != null) last.Contract = contract;
        }
        Errors.Take(); // The loader logs it in its own way.
        SkipIf(contract == null, "nobody moved, so there was no error");
        SkipIf(three.All(p => p.TeamId == GlobalValues.TeamId), "the game went on without the contract");
        Check(three.Any(p => p.TeamId == GlobalValues.TeamId), "nobody has moved");
        Same(before, (DataFinances.TransferBudget, seller.TransferBudget), "both transfer budgets after an error halfway");
        Same((total, "Open"), (offer.Price, StateOf(ThePlan())), "the price in the game's bid and the plan after an error halfway");
        Days(1);
        Same(0, Plans().Count, "plans a day later");
        Check(Errors.Take().Any(e => e.Contains("only some of its players")), "the log doesn't say that the plan was dropped");
        Same(before, (DataFinances.TransferBudget, seller.TransferBudget), "both transfer budgets a day later");
        yield break;
    }

    /// <summary>The game asks for the sponsors who follow after everyone has moved and before it books the price. It can't do without an answer.</summary>
    private static IEnumerable<Wait> PlanErrorLateInGame()
    {
        if (!_sponsorsPatched)
        {
            new Harmony(Plugin.Id + ".plansponsors").Patch(AccessTools.Method(typeof(RosterBuyoutSponsors), nameof(RosterBuyoutSponsors.StillFollowing)),
                prefix: new HarmonyMethod(typeof(CorePageTests), nameof(HasSponsors)));
            _sponsorsPatched = true;
        }
        var (seller, three) = ReadyForPlan();
        var offer = SendPlan(seller, three);
        var (total, first) = (offer.Price, Of(ThePlan(), "First"));
        var letter = CoreTests.Letter(offer);
        var before = (Ours: DataFinances.TransferBudget, Theirs: seller.TransferBudget);
        try
        {
            _sponsorsFail = true;
            ConfirmWithError(letter);
        }
        finally { _sponsorsFail = false; }
        var errors = Errors.Take();
        SkipIf(three.All(p => p.TeamId == seller.Id), "the game refused the sale");
        SkipIf(DataFinances.TransferBudget == before.Ours - first, "the game went on without the sponsors");
        Check(three.All(p => p.TeamId == GlobalValues.TeamId), "only some of the players came");
        Same(before, (DataFinances.TransferBudget, seller.TransferBudget), "both transfer budgets after a late error");
        Same(total, offer.Price, "the price in the game's bid after a late error");
        Same(("Running", total - first), (StateOf(ThePlan()), Of(ThePlan(), "Left")), "the plan after a late error");
        Check(errors.Any(e => e.Contains("isn't in the game's books")), "the log doesn't say that the part up front is missing");
        yield return Wait.Pause(0.3f);
        Check(Visible("You paid") == 0 && Visible("Your payment plan has begun") > 0, "the message speaks of a payment that wasn't made, or there is none");
    }

    private static bool HasSponsors() => !_sponsorsFail; // Without the game's own function the answer is null.

    /// <summary>The sale is done, but an error of ours loses the start of its plan. The file still has the bid.</summary>
    private static IEnumerable<Wait> PlanLost()
    {
        var (seller, three) = ReadyForPlan();
        var (sellerId, ids) = (seller.Id, three.Select(p => p.Id).ToHashSet());
        var offer = SendPlan(seller, three);
        var (total, first, monthly) = (offer.Price, Of(ThePlan(), "First"), Of(ThePlan(), "Monthly"));
        var letter = CoreTests.Letter(offer);
        SaveNow();
        var before = (Ours: DataFinances.TransferBudget, Theirs: seller.TransferBudget);
        var moved = 0;
        Action<Signing> spoil = signing => { if (ids.Contains(signing.Person.Id) && ++moved == 3) ((IList)Ask(Store, "get_Cores")!).Insert(0, null); };
        GameEvents.ContractStarted += spoil;
        try
        {
            CoreTests.Confirm(letter);
            Came(offer, three);
            Check(Errors.Take().Any(e => e.Contains("Quality Plus stopped")), "there was no error after the sale");
            CoreTests.Restart();
            SaveNow(); // The game's file is from after the sale now. Ours stays as it was.
            foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        }
        finally
        {
            GameEvents.ContractStarted -= spoil;
            CoreTests.Restart();
        }
        seller = DataTeams.Get(sellerId);
        var plan = ThePlan();
        Same(("Running", total - first), (StateOf(plan), Of(plan, "Left")), "the plan after loading");
        Same(CoreTests.Today, Read<DateTime?>(plan, "Started"), "the day the plan began");
        Same((before.Ours - first, before.Theirs + first), (DataFinances.TransferBudget, seller.TransferBudget), "both transfer budgets after loading");

        while (CoreTests.Today.Day != 24) GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        Days(1);
        Same((before.Ours - first - monthly, before.Theirs + first + monthly), (DataFinances.TransferBudget, seller.TransferBudget), "both transfer budgets on the 25th");
        Same(1, Of(plan, "Booked"), "payments on the 25th");
    }

    private static IEnumerable<Wait> PlanHighSale()
    {
        var (seller, three) = ReadyForPlan();
        var offer = SendPlan(seller, three, 4f);
        var plan = ThePlan();
        var (total, first) = (offer.Price, Of(plan, "First"));
        Same(PriceAt(three, 4f), total, "the price at 4 times");
        var letter = CoreTests.Letter(offer);
        var before = (Ours: DataFinances.TransferBudget, Theirs: seller.TransferBudget);
        CoreTests.Confirm(letter);
        Came(offer, three);
        Same((before.Ours - first, before.Theirs + first), (DataFinances.TransferBudget, seller.TransferBudget), "both transfer budgets after a sale at 4 times");
        Same(("Running", total - first, total), (StateOf(plan), Of(plan, "Left"), Fees(three).Sum()), "the plan and the fees after a sale at 4 times");
        yield break;
    }

    /// <summary>A no to a plan counts like a no to cash, for both.</summary>
    private static IEnumerable<Wait> PlanWait()
    {
        var (seller, three) = ReadyForPlan();
        var day = CoreTests.Today;
        TurnDown(SendPlan(seller, three));
        foreach (var after in new[] { 0, 59 })
        {
            GlobalValues.CurrentDate = new(day.AddDays(after).Ticks);
            GameAllows(seller, three);
            TrySendPlan(seller, three);
            Check(!RosterBuyout.HasPending(), $"a plan went out {after} days after the no");
            Ask("CoreBuyouts", "Send", seller, three, 1.5f, null);
            Check(!RosterBuyout.HasPending(), $"a bid in cash went out {after} days after the no");
        }
        GlobalValues.CurrentDate = new(day.AddDays(60).Ticks);
        GameAllows(seller, three);
        SendPlan(seller, three);
        yield break;
    }

    private static IEnumerable<Wait> PlanStop()
    {
        var (seller, three) = ReadyForPlan();
        var offer = SendPlan(seller, three);
        var (plan, total) = (ThePlan(), offer.Price);
        var letter = CoreTests.Letter(offer);
        var before = (DataFinances.TransferBudget, seller.TransferBudget);
        var other = AddOther(seller, late: 60);
        CoreTests.Confirm(letter);
        Check(three.All(p => p.TeamId == seller.Id), "someone moved although a payment is 60 days late");
        Same(before, (DataFinances.TransferBudget, seller.TransferBudget), "both transfer budgets with a payment 60 days late");
        Same((total, "Open", true), (offer.Price, StateOf(plan), letter.IsActive), "the price, the plan and the letter with a payment 60 days late");
        yield return Wait.Pause(0.3f);
        Check(Visible("Pay what is late first") > 0, "no message says why");

        Plans().Remove(other);
        AddOther(seller, late: 59);
        CoreTests.Confirm(letter);
        Came(offer, three);
    }

    /// <summary>The game refuses the sale, and no plan is left afterwards. One of the players then comes in another way.</summary>
    private static IEnumerable<Wait> PlanOldFees()
    {
        const int fee = 123_456;
        var (seller, three) = ReadyForPlan();
        var letter = CoreTests.Letter(SendPlan(seller, three));
        var wages = DataFinances.WageBudget;
        DataFinances.WageBudget = 0;
        CoreTests.Confirm(letter);
        SkipIf(three.All(p => p.TeamId == GlobalValues.TeamId), "the game takes players it has no wages for");
        DataFinances.WageBudget = wages;
        Check(RosterBuyout.Withdraw(RosterBuyout.Pending()), "the bid with a plan can't be withdrawn");
        Ask("CoreBuyouts", "Send", seller, three, 1.5f, null);
        PopupCreator.Instance._offerSendedPopup.gameObject.SetActive(false);
        Check(RosterBuyout.Withdraw(RosterBuyout.Pending() ?? throw new TestFailed("the cash bid didn't go out")), "the cash bid can't be withdrawn");
        Same(0, Plans().Count, "plans after a cash bid");
        Days(1);
        var deal = PlusTests.Offer(three[0], GlobalValues.TeamId);
        deal.TransferPrice = fee;
        ContractEngine.CreateNewContractPlayer(deal);
        Same((GlobalValues.TeamId, fee), (three[0].TeamId, deal.TransferPrice), "the player's club and the fee in a contract of its own");
        yield break;
    }

    /// <summary>The sale stopped before anyone moved, and its bid is gone. A contract that starts while a day is worked out can't be part of it.</summary>
    private static IEnumerable<Wait> PlanOldFeesInDay()
    {
        const int fee = 123_456;
        var (seller, three) = ReadyForPlan();
        var offer = SendPlan(seller, three);
        AfterError(BeforeSale(CoreTests.Letter(offer), offer));
        Check(RosterBuyout.Withdraw(offer), "the bid can't be withdrawn");
        var deal = PlusTests.Offer(three[0], GlobalValues.TeamId);
        deal.TransferPrice = fee;
        try
        {
            CalendarController.IsDayBeingComputed = true;
            ContractEngine.CreateNewContractPlayer(deal);
        }
        finally { CalendarController.IsDayBeingComputed = false; }
        Same((GlobalValues.TeamId, fee), (three[0].TeamId, deal.TransferPrice), "the player's club and the fee in a contract of its own");
        yield break;
    }

    /// <summary>A plan that runs is still paid while the switch is off, and the page of a bid that is out counts it.</summary>
    private static IEnumerable<Wait> PlanOther()
    {
        var (seller, three) = ReadyForPlan();
        SendPlan(seller, three);
        var monthly = Of(ThePlan(), "Monthly");
        var other = AddOther(seller);
        Set(Mod, PlanSwitch, false);
        foreach (var wait in Open(seller)) yield return wait;
        Same(Dollars(75_000L + monthly), Text("After Payment plans a month"), "the plans a month with them, while payment plans are off");

        var before = (Ours: DataFinances.TransferBudget, Theirs: seller.TransferBudget);
        Days(1);
        Same((before.Ours - 75_000, before.Theirs + 75_000), (DataFinances.TransferBudget, seller.TransferBudget), "both transfer budgets with payment plans off");
        Same((1_650_000, 2), (Of(other, "Left"), Of(other, "Booked")), "the plan that runs with payment plans off");
    }

    private static IEnumerable<Wait> PlanReasons()
    {
        var (seller, three) = ReadyForPlan();
        foreach (var wait in Open(seller)) yield return wait;
        foreach (var wait in Pick(three)) yield return wait;
        foreach (var wait in PutPrice(1.5f)) yield return wait;
        PayList("Pay over").value = 2; // 24 months.
        yield return Wait.Pause(0.2f);
        Check(Send.interactable, "a plan can't be sent to begin with");
        foreach (var (change, words) in new (Action, string)[]
        {
            (() => AddOther(seller, late: 14), "Pay what is late first"),
            (() => { for (var i = 1; i <= 3; i++) AddOther(seller, $"other-{i}"); }, "3 plans at once"),
            (() => { foreach (var booking in DataFinances.Club.Transactions.Snapshot().Where(t => t.Description == "Test")) booking.Amount = -1_000_000_000; }, "You can pay at most $0 a month"),
        })
        {
            Plans().Clear();
            change();
            yield return Redraw();
            Check(!Send.interactable && Part("Notice") != null && Text("Notice").Contains(words), $"the page doesn't stop a plan with \"{words}\": {(Part("Notice") == null ? "no reason" : Text("Notice"))}");
        }
    }

    private static IEnumerable<Wait> PlanSwitchedOff()
    {
        var (seller, three) = ReadyForPlan();
        var offer = SendPlan(seller, three);
        var (plan, total, first) = (ThePlan(), offer.Price, Of(ThePlan(), "First"));
        var letter = CoreTests.Letter(offer);
        var before = (DataFinances.TransferBudget, seller.TransferBudget);
        PlanTests.PlanRow.Set(false);
        Check(Visible($"includes {Dollars(first)} up front and {Dollars(total - first)} later") == 1 && Visible("You can only confirm the core bid with Payment plans on") == 1, "the question doesn't name the core bid");
        ModesTests.Click("Close");
        ModMenu.Close();
        Check(PlanTests.PlanRow.Get() && ReferenceEquals(plan, ThePlan()) && letter.IsActive, "Cancel changed the core bid");
        const string both = "Quality Plus or QP Contracts is off";
        foreach (var (part, words) in new[] { (PlanSwitch, "payment plans are off"), (CoreTests.Core, "Switch on Buying a core"), ("QPContracts", both), ("QualityPlus", both) })
        {
            Set(Mod, part, false);
            var why = (string?)Ask("PaymentPlans", "Objection", offer);
            Check(why?.Contains(words) == true, $"the reason with {part} off is: {why}");
            CoreTests.Confirm(letter);
            NobodyCame(seller, three, offer, total, before, $"with {part} off");
            Check(letter.IsActive, $"the letter closed with {part} off");
            Set(Mod, part, true);
        }
        Same(0, Errors.Take().Count, "errors logged");
        Check(ReferenceEquals(plan, ThePlan()), "the plan was made anew");
        CoreTests.Confirm(letter);
        Came(offer, three);
        Same((before.Item1 - first, before.Item2 + first), (DataFinances.TransferBudget, seller.TransferBudget), "both transfer budgets once it is on again");
        yield break;
    }

    /// <summary>All switches stay on. There is enough money for the whole price, so the game could take it.</summary>
    private static IEnumerable<Wait> PlanOffHere()
    {
        var (seller, three) = ReadyForPlan();
        var offer = SendPlan(seller, three);
        var (total, first) = (offer.Price, Of(ThePlan(), "First"));
        var letter = CoreTests.Letter(offer);
        var before = (DataFinances.TransferBudget, seller.TransferBudget);
        Ask("QualityPlus", "Answer", false);
        var why = (string?)Ask("PaymentPlans", "Objection", offer);
        Check(why?.Contains("Quality Plus is off in this career") == true, $"the reason after a no is: {why}");
        CoreTests.Confirm(letter);
        NobodyCame(seller, three, offer, total, before, "after a no");
        Check(letter.IsActive, "the letter closed after a no");

        Ask("QualityPlus", "Answer", true);
        CoreTests.Confirm(letter);
        Came(offer, three);
        Same((before.Item1 - first, before.Item2 + first), (DataFinances.TransferBudget, seller.TransferBudget), "both transfer budgets after the yes");
        Same("Running", StateOf(ThePlan()), "the plan after the yes");
        yield break;
    }

    private static IEnumerable<Wait> PlanAsked()
    {
        const string line = "You can't confirm your bid with a payment plan for ";
        string? AtRisk() => (string?)Ask("PaymentPlans", "CoreAtRisk");
        var (seller, three) = ReadyForPlan();
        Check(AtRisk() == null, "a bid is named before there is one");
        var id = SendPlan(seller, three).Id;
        var names = AtRisk();
        Check(names != null && three.All(p => names.Contains(p.Nick)), $"the bid is for {string.Join(", ", three.Select(p => p.Nick))}, and the question names {names}");
        foreach (var part in new[] { PlanSwitch, CoreTests.Core })
        {
            Set(Mod, part, false);
            Check(AtRisk() == null, $"a bid is named that can't be confirmed with {part} off anyway");
            Set(Mod, part, true);
        }
        SaveNow();

        var (slot, answer) = (SlotController.CurrentSlot, PlusCareerTests.AnswerFile);
        PlusAnswer.IsLeftToTest = true;
        try
        {
            Set(Mod, "QPWorldCup", true); // It still asks with QP Contracts off.
            foreach (var contracts in new[] { false, true })
            {
                Set(Mod, "QPContracts", contracts);
                foreach (var wait in Load(slot, () => System.IO.File.Delete(answer))) yield return wait;
                yield return PlusCareerTests.Question();
                Same(contracts ? 1 : 0, Visible(line + names), $"lines about the bid with QP Contracts {(contracts ? "on" : "off")}");
                Same(contracts ? 1 : 0, Visible("If you choose \"Not here\":"), "the line above it");
                Same(0, Visible("You lose your job as coach"), "lines about a national job");
                if (!contracts) ModMenu.Close();
            }
            ModesTests.Click("Close"); // Not here.
            var offer = DataOffers.GetRosterBuyout(id) ?? throw new TestFailed("the game lost the bid");
            var why = (string?)Ask("PaymentPlans", "Objection", offer);
            Check(why?.Contains("Quality Plus is off in this career") == true, $"the reason after Not here is: {why}");
            Check(RosterBuyout.Withdraw(offer), "the bid can't be withdrawn");
            Same(1, Plans().Count, "plans in the file once the bid has ended");
            Check(AtRisk() == null, "a bid is named that the game has ended");
        }
        finally { PlusAnswer.IsLeftToTest = false; }
    }

    private static IEnumerable<Wait> PlanLoaded()
    {
        var (seller, three) = ReadyForPlan();
        var (sellerId, ids) = (seller.Id, three.Select(p => p.Id).ToList());
        var offer = SendPlan(seller, three);
        var (id, total, first) = (offer.Id, offer.Price, Of(ThePlan(), "First"));
        CoreTests.Letter(offer);
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        offer = DataOffers.GetRosterBuyout(id) ?? throw new TestFailed("the game lost the bid");
        (seller, three) = (DataTeams.Get(sellerId), ids.Select(p => DataPlayers.Get(p)).ToList());
        Same((total, "Open"), (offer.Price, StateOf(ThePlan())), "the bid and its plan after loading");
        var before = (Ours: DataFinances.TransferBudget, Theirs: seller.TransferBudget);
        CoreTests.Confirm(DataEmails.Emails.Snapshot().Last(e => e.IsActive && e.Content?.TryCast<RosterBuyoutContent>()?._offerId == id));
        Came(offer, three);
        Same((before.Ours - first, before.Theirs + first), (DataFinances.TransferBudget, seller.TransferBudget), "both transfer budgets after the sale");
    }

    private static IEnumerable<Wait> PlanStopped()
    {
        var (seller, three) = ReadyForPlan();
        SendPlan(seller, three);
        try
        {
            Ask("QualityPlus", "Stop", new InvalidOperationException("on purpose"));
            Check(!RosterBuyout.HasPending(), "the bid is still out, although nothing saves its plan any more");
            Same(1, Errors.Take().Count, "errors logged");
        }
        finally { CoreTests.Restart(); }
        yield break;
    }

    private static IEnumerable<Wait> PlanCash()
    {
        var (seller, three) = ReadyForPlan();
        Ask("CoreBuyouts", "Send", seller, three, 1.5f, null);
        PopupCreator.Instance._offerSendedPopup.gameObject.SetActive(false);
        var offer = RosterBuyout.Pending() ?? throw new TestFailed("the cash bid didn't go out");
        var total = PriceAt(three, 1.5f);
        Same((total, GameChance(seller, three, 1.5f)), (offer.Price, offer.WillingnessPercent), "the price and the chance of a cash bid");
        Same(0, Plans().Count, "plans for a cash bid");
        var letter = CoreTests.Letter(offer);
        var (ours, theirs) = (DataFinances.TransferBudget, seller.TransferBudget);
        CoreTests.Confirm(letter);
        Came(offer, three);
        Same((ours - total, theirs + total), (DataFinances.TransferBudget, seller.TransferBudget), "both transfer budgets after a cash sale");
        Same((0, total), (Plans().Count, Fees(three).Sum()), "plans, and the fees together, after a cash sale");

        // A plan for this bid must not begin, as the books have the whole price.
        var plan = MadeUpPlan(offer.Id, 3);
        for (var i = 0; i < 3; i++) plan["Players"]![i]!["Id"] = three[i].Id;
        (plan["Seller"], plan["Total"], plan["First"], plan["State"]) = (seller.Id, total, (int)(total * 40L / 100), "Open");
        Plans().Add(Real(plan));
        Days(1);
        Same(0, Plans().Count, "plans for a core that was paid at once");
        Check(Errors.Take().Any(e => e.Contains("without its part up front")), "the log doesn't say that the plan was dropped");
        yield break;
    }

    // The page

    private static TMP_Dropdown PayList(string name) => Part(name)?.GetComponentInChildren<TMP_Dropdown>() ?? throw new TestFailed($"there is no list {name}");

    private static (int Plan, int Cash) ShownPlanChance() => Page!.GetComponentsInChildren<TMP_Text>().Select(t => Regex.Match(t.text, @"^(\d+)% with this plan, (\d+)% in cash$")).Where(m => m.Success)
        .Select(m => (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value))).DefaultIfEmpty((-1, -1)).First();

    private static Wait Redraw()
    {
        ModPages.All.Single(p => p.Name == Name).Refresh();
        return Shown();
    }

    internal static IEnumerable<Wait> CashStop()
    {
        var (seller, three) = ReadyForPlan();
        Set(Mod, PlanSwitch, false);
        AddOther(seller, late: 59);
        foreach (var wait in Open(seller)) yield return wait;
        foreach (var wait in Pick(three)) yield return wait;
        Check(Send.interactable, "stopped a cash bid for a core on day 59");
        yield return Reachable(() => Send.GetComponent<UnityEngine.RectTransform>(), "Send"); // The button has just been drawn again.
        Plans().Clear();
        AddOther(seller, late: 60);
        NativeTests.Press(Send.GetComponent<UnityEngine.RectTransform>());
        yield return Redraw();
        Check(!Send.interactable && Text("Notice").Contains("Pay it before bidding with a fee"), "no stop on the core page");
        Check(RosterBuyout.Pending() == null, "the old button sent a bid for a core");
        Set(Mod, CoreTests.Core, false);
        Check(RosterBuyouts.Send(seller, three, 1.5f) == null, "the game's buyout got past the stop");
        Plans().Clear();
        var offer = RosterBuyouts.Send(seller, three, 1.5f) ?? throw new TestFailed("the same cash bid didn't go out after the stop");
        PopupCreator.Instance._offerSendedPopup.gameObject.SetActive(false);

        // The stop also holds back a bid that was out before it.
        var letter = CoreTests.Letter(offer);
        AddOther(seller, late: 60);
        var before = (DataFinances.TransferBudget, seller.TransferBudget);
        CoreTests.Confirm(letter);
        Check(three.All(p => p.TeamId == seller.Id), "a core in cash came although a payment is 60 days late");
        Same(before, (DataFinances.TransferBudget, seller.TransferBudget), "both transfer budgets after the refused sale in cash");
        Check(letter.IsActive && RosterBuyout.HasPending(), "the bid in cash ended, although the late payment can still be made");
        Plans().Clear();
        CoreTests.Confirm(letter);
        Came(offer, three);
    }

    private static IEnumerable<Wait> PlanPage()
    {
        var (seller, three) = ReadyForPlan();
        foreach (var wait in Open(seller)) yield return wait;
        foreach (var wait in Pick(three)) yield return wait;
        foreach (var wait in PutPrice(1.5f)) yield return wait;
        var (total, budget) = (PriceAt(three, 1.5f), DataFinances.TransferBudget);
        Check(!PayList("Pay now").interactable && Part("Worth") == null, "the page starts with a plan");
        Same(GameChance(seller, three, 1.5f), ShownChance(), "the chance in cash");
        Same(Dollars((long)budget - total), Text("After Transfer budget"), "the transfer budget after a cash bid");

        PayList("Pay over").value = 2; // 24 months.
        PayList("Pay now").value = 4; // 40%.
        yield return Wait.Pause(0.2f);
        var first = (int)(total * 40L / 100);
        var monthly = (total - first) / 24;
        Same($"{Dollars(first)} now, then 24 x {Dollars(monthly)}", Text("Payments"), "the payments");
        Same((Dollars((long)budget - first), Dollars(monthly)), (Text("After Transfer budget"), Text("After Payment plans a month")), "the transfer budget and the plans a month with them");
        var (percent, cash) = ShownPlanChance();
        Same((GameChance(seller, three, 1.5f), percent), (cash, ShownPoints()), "the chance in cash, and the points of the one with the plan");
        Check(percent <= cash, $"the plan has a chance of {percent}%, more than the {cash}% in cash");

        DataFinances.TransferBudget = first + monthly - 1;
        yield return Redraw();
        Check(!Send.interactable && Text("Notice").Contains(Dollars(first + monthly)), $"a plan $1 above the budget can be sent, or the page doesn't say what it needs: {Text("Price")}");
        DataFinances.TransferBudget = first + monthly;
        yield return Redraw();
        Check(Send.interactable, "a plan within the budget can't be sent");
        foreach (var wait in SendBid()) yield return wait;
        var offer = RosterBuyout.Pending();
        Same((total, percent), (offer.Price, offer.WillingnessPercent), "the price and the chance in the game's bid");
        Same($"{Dollars(first)} now, then 24 x {Dollars(monthly)}", Text("Payments"), "the payments on the page of the open bid");
        Check(Part("Notice")?.GetComponentInChildren<TMP_Text>().text.Contains(CreatorDataEmails.Emails.RosterBuyoutWindowWarnBudget) != true, "the page of the open bid warns about the whole price");
    }

    private static IEnumerable<Wait> PlanTooLow()
    {
        var (seller, three) = ReadyForPlan();
        foreach (var wait in Open(seller)) yield return wait;
        foreach (var wait in Pick(three)) yield return wait;
        foreach (var wait in PutPrice(1f)) yield return wait;
        PayList("Pay over").value = 3;
        PayList("Pay now").value = 0;
        yield return Wait.Pause(0.2f);
        Check(!Send.interactable, "a plan worth less than the players can be sent");
        var isKnown = three.All(p => MarketValue.Of(p) != null);
        Same(isKnown, Text("Notice").Contains('$'), $"whether the page names their value, which the scout {(isKnown ? "knows" : "doesn't know")}: {Text("Notice")}");
    }

    private static IEnumerable<Wait> PlanPageOff()
    {
        var (seller, three) = ReadyForPlan();
        Set(Mod, PlanSwitch, false);
        foreach (var wait in Open(seller)) yield return wait;
        foreach (var wait in Pick(three)) yield return wait;
        foreach (var name in new[] { "Pay over", "Pay now", "Payments", "Worth", "After Payment plans a month" }) Check(Part(name) == null, $"{name} is on the page although payment plans are off");
        foreach (var wait in SendBid()) yield return wait;
        Same(0, Plans().Count, "plans while they are off");
    }
}
