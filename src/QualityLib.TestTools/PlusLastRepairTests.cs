using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusOfferTests;
using static QualityLib.TestTools.PlusPlaceTests;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

// Registered with the other repairs to clauses.
internal static partial class PlusClauseTests
{
    /// <summary>Another club can meet the clause from this day on, and not a day before.</summary>
    private static void UsableFrom(DataPlayer player, DataTeam buyer, Il2CppSystem.DateTime first)
    {
        var price = 4 * player.TransferCost;
        buyer.TransferBudget = 2 * price;
        GlobalValues.CurrentDate = first.AddDays(-1);
        Bid(player, buyer, price);
        Check(Waiting(player), "the clause could be used a day early");
        CloseOrdinary(player);
        GlobalValues.CurrentDate = first;
        Bid(player, buyer, price);
        Check(!Waiting(player), "the clause couldn't be used on its first day");
    }

    private static IEnumerable<Wait> KeptWhileOff()
    {
        var player = Ours();
        On(Places);
        var buyer = Buyer();
        Bid(player, buyer);
        foreach (var wait in Answer(player, Math.Max(player.Salary, player.ComputeWage(buyer.Id, false)))) yield return wait;
        Days(7);
        Set(Mod, "QPContracts", false);
        Finish(player);
        Same(GlobalValues.TeamId, player.TeamId, "the club after matching the rival");
        Set(Mod, "QPContracts", true);
        UsableFrom(player, Buyer(buyer.Id), player.Contract.StartDate.AddDays(90));
    }

    private static IEnumerable<Wait> TwoRenewals()
    {
        var player = Ours();
        Clause(player, player.TransferCost, 30);
        var first = GlobalValues.CurrentDate.AddDays(30);
        var clause = Terms(player);
        Renew(null);
        Check(Terms(player) == null, "the contract without a clause still has one");
        Renew(clause);
        UsableFrom(player, Buyer(), first);
        yield break;

        void Renew(object? terms)
        {
            var renewal = PlusOfferTests.Offer(player, player.Salary) ?? throw new TestFailed("no renewal");
            if (terms != null) Ask(Store, "Offered", renewal, terms, null);
            renewal.Points = 100;
            ContractEngine.Instance.AddToTransfer(renewal);
            Finish(player);
        }
    }
}

internal static partial class PlusLoanTests
{
    private const string Contracts = "QPContracts", NoOption = "No option to buy";

    internal static void RegisterRepairs()
    {
        Test("an agreed option with the switch for new ones off", SwitchedOff);
        Test("another club uses its option with the switch off", () => TheyBuy(false));
        Test("an option whose last day passes with QP Contracts off", LastDayOff);
        Test("the fee for an option two days late", () => FeeLate(2));
        Test("the fee for an option three days late", () => FeeLate(3));
        Test("a fee that was paid, with its receipt lost", ReceiptLost);
        Test("a player bought after a loan isn't sold at once", Settles);
        Test("two agreed loans with an option each", BothFees);
        Test("a price to buy that hides the value", HiddenPrice);
    }

    /// <summary>The switch only stops new options. The fee, the letter, the choice and the purchase go on.</summary>
    private static IEnumerable<Wait> SwitchedOff()
    {
        On(Options);
        SkipIf(AiMarketRules.CommittedSquadSize(GlobalValues.DataTeam, 1) > AiMarketRules.MaxFullSquadSize, "the squad has no room for a guest");
        DataFinances.TransferBudget = 100_000;
        var player = Guest();
        Lend(player, DataTeams.Get(player.TeamId), GlobalValues.DataTeam, Price);
        Set(Mod, Options, false);
        player.Contract.EndDate = GlobalValues.CurrentDate.AddDays(20);
        Days(1);
        Same((100_000 - Fee, 1), (DataFinances.TransferBudget, Letters(player)), "the transfer budget and the letters with the switch off");
        Buy(player);
        LastDay(player);
        Check(IsAt(player, GlobalValues.DataTeam), "the player couldn't be bought with the switch off");
        Same(100_000 - Fee - Price, DataFinances.TransferBudget, "the transfer budget after buying");
        yield break;
    }

    private static IEnumerable<Wait> LastDayOff()
    {
        var (player, owner, budget, theirs) = Borrowed();
        Buy(player);
        Set(Mod, Contracts, false);
        LastDay(player);
        Check(IsAt(player, owner), "the player didn't go back");
        Set(Mod, Contracts, true);
        Days(2);
        Check(IsAt(player, owner), "the option came back to life");
        Same((budget, theirs), (DataFinances.TransferBudget, owner.TransferBudget), "both transfer budgets");
        yield break;
    }

    /// <summary>QP Contracts is off when the loan starts, and the first day with it on is this many days later.</summary>
    private static IEnumerable<Wait> FeeLate(int days)
    {
        On(Options);
        SkipIf(AiMarketRules.CommittedSquadSize(GlobalValues.DataTeam, 1) > AiMarketRules.MaxFullSquadSize, "the squad has no room for a guest");
        DataFinances.TransferBudget = 100_000;
        var player = Guest();
        Lend(player, DataTeams.Get(player.TeamId), GlobalValues.DataTeam, Price);
        Set(Mod, Contracts, false);
        Days(days - 1);
        Same(100_000, DataFinances.TransferBudget, "the transfer budget with QP Contracts off");
        Set(Mod, Contracts, true);
        player.Contract.EndDate = GlobalValues.CurrentDate.AddDays(20);
        Days(1);
        var isPaid = days <= 2;
        Same((isPaid ? 100_000 - Fee : 100_000, isPaid ? 0 : 1, isPaid ? 1 : 0), (DataFinances.TransferBudget, Mails(NoOption), Letters(player)),
            "the transfer budget, the letters about the end of the option and those that ask");
        Check(ContractEngine.IsOnLoan(player), "the loan ended with the option");
        yield break;
    }

    /// <summary>As after an error between the payment and the next save of Quality's file. Only the game's books have the payment then.</summary>
    private static IEnumerable<Wait> ReceiptLost()
    {
        var (player, owner, budget, theirs) = Borrowed();
        var book = Ask(Store, "get_Data")!;
        var entries = (System.Collections.IEnumerable)Member(Member(book, "Value"), "Entries");
        foreach (var entry in entries) ((List<string>)Member(entry, "Payments")).Clear();
        Days(4);
        Same((budget, theirs, 0), (DataFinances.TransferBudget, owner.TransferBudget, Mails(NoOption)), "both transfer budgets and the letters about the end of the option");
        Buy(player);
        LastDay(player);
        Check(IsAt(player, GlobalValues.DataTeam), "the option was lost with the receipt");
        yield break;

        static object Member(object of, string name) => HarmonyLib.AccessTools.Property(of.GetType(), name).GetValue(of)!;
    }

    private static IEnumerable<Wait> Settles()
    {
        var (player, _, _, _) = Borrowed();
        Buy(player);
        LastDay(player);
        Check(IsAt(player, GlobalValues.DataTeam), "the player wasn't bought");
        var rival = Experiments.Rivals().First(t => !t.IsAcademy && !t.IsDisbanded);
        Same(MarketVerdict.JustMoved, MarketBook.MayApproachAfterMove(player, rival), "whether another club may bid now");
        Check(!IsOnMarket(), "other clubs can pick the player on the day of the purchase");
        // The same day without what a signing gets, to see that nothing else held the clubs back.
        DataOffers.ClearJoinCooldown(player.Id);
        player.TransferLockUntil = GlobalValues.CurrentDate.AddDays(-1);
        Same(MarketVerdict.Allowed, MarketBook.MayApproachAfterMove(player, rival), "whether another club may bid without the cooldown");
        SkipIf(!IsOnMarket(), "other clubs don't look for players today");
        yield break;

        // Where the game's clubs look for someone to bid for.
        bool IsOnMarket() => AiCandidateSelection.BuildAvailablePlayerPool().Snapshot().Any(p => p.Id == player.Id);
    }

    /// <summary>The fee for the option in a loan that is agreed but hasn't begun is missing from the budget for the next one.</summary>
    private static IEnumerable<Wait> BothFees()
    {
        On(Options);
        SkipIf(AiMarketRules.CommittedSquadSize(GlobalValues.DataTeam, 2) > AiMarketRules.MaxFullSquadSize, "the squad has no room for two guests");
        DataFinances.TransferBudget = 1_000_000;
        var bid = AgreedLoan(1);
        var player = bid.Person.Cast<DataPlayer>();
        DataPlayer guest;
        do guest = Guest();
        while (guest.Id == player.Id);
        var booked = new ContractOffer(GlobalValues.CurrentDate.AddDays(20), 6, guest, GlobalValues.TeamId, Wage, 0, TypeContract.LOAN, 6) { TeamOutput = guest.TeamId };
        DataOffers.ContractTransfers.Add(booked);
        Ask(Store, "Offered", booked, WithOption(Price, Price, true), null);
        Ask(Store, "Agreed", booked);

        var asked = Read<int>(Read<object>(Ask(Store, "OpenTerms", bid.Offer) ?? throw new TestFailed("the club named no price"), "Option"), "Asked");
        var both = bid.Price + (int)Math.Round(asked * 0.1) + Fee;
        DataFinances.TransferBudget = both - 1;
        bid.Email.Content.Actions.Confirm();
        yield return Opened();
        yield return Wait.Pause(0.5f);
        var choice = PlusOfferTests.Page!.GetComponentsInChildren<RectTransform>().FirstOrDefault(r => r.name == "Term option")?.GetComponentInChildren<TMP_Dropdown>() ?? throw new TestFailed("there is no choice of an option");
        Field("Contract wage").text = $"{player.Salary * 2}";
        choice.value = 1;
        yield return Wait.Pause(0.1f);
        PlusOfferTests.Press("Send");
        yield return Wait.Pause(0.3f);
        Check(!IsSent(), "an offer went out though the budget is a dollar short for both options");
        DataFinances.TransferBudget = both;
        PlusOfferTests.Press("Send");
        yield return Left();
        Check(IsSent(), "the offer didn't go out with enough for both options");

        bool IsSent() => DataOffers.ContractOffers.Snapshot().Any(o => o.UserId == player.Id && o._isActiveNegolations);
    }

    private static IEnumerable<Wait> HiddenPrice()
    {
        const string words = "they want a price of $";
        On(Options);
        if (DataStaffs.GetMyStaffByRole(StaffRole.Scout) is { } scout) scout.Attributes.SetValue(AttributeType.Playerability, 0, false, false);
        DataFinances.TransferBudget = 1_000_000;
        var bid = AgreedLoan(1);
        var player = bid.Person.Cast<DataPlayer>();
        Check(MarketValue.Of(player) == null, "the scout still knows the value");
        var body = bid.Email.BodyBeforeContent ?? "";
        var at = body.IndexOf(words, StringComparison.Ordinal);
        Check(at >= 0, "the club didn't name a price");
        var digits = string.Concat(body[(at + words.Length)..].TakeWhile(c => char.IsDigit(c) || c == ',').Where(char.IsDigit));
        Check(int.Parse(digits) >= player.TransferCost, $"the club named {digits}, less than the player's value");
        Check(digits.TrimEnd('0') is "1" or "125" or "15" or "2" or "25" or "3" or "4" or "5" or "6" or "8", $"the price {digits} gives the value away");
        yield break;
    }
}
