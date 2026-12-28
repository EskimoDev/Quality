using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>
/// Buying a core with a payment plan. The game's bid always holds the whole price. Only while it carries out the sale does it hold the part up front, so
/// the game itself checks, books and passes on that part. Whatever is unclear before the sale stops it, as the game would take the whole price.
/// </summary>
internal static partial class PaymentPlans
{
    internal static readonly string Name = Mark("Payment plans");
    internal static readonly string Help = Mark("Pay a part of a transfer fee now and the rest over 1 to 3 years. Clubs like cash better, so a plan has to be worth more. Payments leave the transfer budget on the 25th. What you pay now is taken when the player arrives, without another check of the budget, as the game does for every transfer.");

    /// <summary>What the player picks: percent up front, and the length.</summary>
    internal readonly record struct Choice(int Percent, int Months);

    /// <summary>What a choice comes to.</summary>
    /// <param name="Value">What the players are worth together.</param>
    internal sealed record Sums(int Total, int First, int Months, int Monthly, int Share, int Worth, long Value)
    {
        /// <summary>The cash price that counts as much, in times the players' value. The chance comes from it as for any other bid.</summary>
        internal float Times => (float)((double)Worth / Value);
    }

    /// <summary>How you stand, asked once for a page as it goes through the game's books.</summary>
    /// <param name="Plans">Without the one of a bid for a core, as a new bid replaces it.</param>
    /// <param name="IsKnown">Your club is in the top 100.</param>
    internal sealed record Standing(IReadOnlyList<PlanRules.Debt> Plans, bool IsKnown, bool WasLate, int? Income, long Wages)
    {
        internal long Monthly => Plans.Sum(plan => (long)plan.Monthly);
    }

    /// <summary>The sale that is being carried out, with each player's part of the whole price.</summary>
    private sealed record Sale(string Offer, Dictionary<string, int> Fees);

    private static Sums? _sending; // The plan for the bid that is just going out.
    private static Sale? _sale;
    private static bool _endLater;

    internal static ConfigEntry<bool> Switch { get; private set; } = null!;
    internal static bool IsOn => Switch.Value && PlusContracts.IsActive;
    private static bool IsOnForCores => IsOn && CoreBuyouts.IsOn;

    internal static void Load(ConfigFile file) =>
        Switch = file.Bind("Quality Plus", "PaymentPlans", false, "Pay a part of a transfer fee now and the rest month by month.");

    private static void AttachBids()
    {
        RosterBuyouts.PaysNow += DueNow;
        GameEvents.ContractStarted += SetFee;
        GameEvents.CareerOpened += () =>
        {
            (_sending, _sale, _endLater) = (null, null, false);
            if (!RosterBuyouts.CanWatch) EndBid(); // After a game update nothing would hold the rest of the price back.
        };
        DayAdvance.After(Plugin.Id, () => { if (_endLater) EndBid(); });
    }

    private static bool IsBid(Plan plan) => plan is { IsCore: true, State: PlanState.Open };

    // Before the bid. Nothing here changes anything.

    /// <summary>Null if there are no plans for a core now.</summary>
    internal static Standing? Stand() => IsOnForCores ? StandWithout(IsBid) : null;

    /// <summary>What all plans but the one of a bid for a core cost a month. Also with the switch off, as they are still paid then.</summary>
    internal static long MonthlyNow()
    {
        var sum = 0L;
        PlusContracts.Run(() => sum = PlusContracts.Plans.Where(plan => !IsBid(plan)).Sum(plan => (long)plan.Monthly));
        return sum;
    }

    /// <param name="isReplaced">Whether the next bid takes the place of this plan.</param>
    private static Standing? StandWithout(Func<Plan, bool> isReplaced)
    {
        Standing? now = null;
        PlusContracts.Run(() => now = new(PlusContracts.Plans.Where(plan => !isReplaced(plan)).ToList<PlanRules.Debt>(),
            TeamPage.PlaceOf(GlobalValues.DataTeam) is > 0 and <= PlanRules.KnownPlace, PlusContracts.PlanLateUntil > Today, Income(), Wages()));
        return now;
    }

    /// <summary>Null if the price is too small to be split.</summary>
    internal static Sums? Measure(Standing standing, int total, long value, Choice choice)
    {
        var first = PlanRules.First(total, choice.Percent);
        var monthly = PlanRules.Monthly(total, first, choice.Months);
        if (value <= 0 || first <= 0 || monthly <= 0) return null;
        var share = PlanRules.Share(choice.Months, standing.IsKnown, standing.WasLate);
        return new(total, first, choice.Months, monthly, share, PlanRules.Worth(total, first, share), value);
    }

    /// <summary>What these players are worth together, as the game counts it for a roster buyout.</summary>
    internal static long ValueOf(IReadOnlyList<DataPlayer> players) => RosterBuyouts.Quote(players, RosterBuyoutWillingness.MinMultiplier).Price;

    internal static string TooSmall => T("The price is too small for a payment plan.");

    /// <summary>Why there can't be this plan, or null.</summary>
    /// <param name="quote">What the deal adds to the monthly wages, and the severance.</param>
    internal static string? WhyNot(Standing standing, Sums sums, IReadOnlyList<DataPlayer> players, RosterBuyoutQuote.Estimate quote) =>
        // Without the sum if the scout can't judge one of them.
        WhyNot(standing, sums, true, sums.Value, players.All(p => MarketValue.Of(p) != null), quote.WageDelta, quote.Severance + CoreBuyouts.Bonuses(players));

    /// <param name="value">Null if the player may not know it. Then nothing is said about it, and the club simply refuses.</param>
    /// <param name="names">Whether the value may be named.</param>
    /// <param name="wages">What the deal adds to the monthly wages.</param>
    /// <param name="others">See <see cref="MostNow"/>.</param>
    private static string? WhyNot(Standing standing, Sums sums, bool isCore, long? value, bool names, long wages, long others)
    {
        var income = standing.Income ?? 0;
        return PlanRules.WhyNot(new(standing.Plans, isCore, sums.Total, sums.First, sums.Months, sums.Share, value, standing.Income, standing.Wages + wages, MostNow(others))) switch
        {
            PlanRules.Reason.None => null,
            PlanRules.Reason.Late14 => PayFirst,
            PlanRules.Reason.TooMany => T($"You can have {PlanRules.MostPlans} plans at once."),
            PlanRules.Reason.NoIncome => T("Plans need one full month of income first."),
            PlanRules.Reason.BelowValue => names
                ? T($"The club wants a plan that is worth at least the market value, {Deal.Money(sums.Value)}.")
                : T("This plan is worth too little to them. Offer more, pay more now, or pay over fewer months."),
            PlanRules.Reason.Limit => T($"You can pay at most {Deal.Money(PlanRules.Limit(income, standing.Wages + wages))} a month for plans. This makes {Deal.Money(standing.Monthly + sums.Monthly)}."),
            PlanRules.Reason.Budget => Short(sums.First, sums.Monthly, others),
            _ => isCore ? TooSmall : T($"Plans start at {Deal.Money(PlanRules.LeastTotal)}."),
        };
    }

    private static string PayFirst => T("Pay what is late first.");

    /// <summary>What the first part and the first payment can use. The part up front must not bring all five budgets together below zero, as in <see cref="Available"/>.</summary>
    /// <param name="others">What the same click takes from the operating budget: the game's severance and our moving bonuses.</param>
    private static long MostNow(long others) => Math.Min(DataFinances.TransferBudget, Together(DataFinances.Club) - others);

    private static string Short(int first, int monthly, long others) => (long)first + monthly > DataFinances.TransferBudget
        ? T($"The transfer budget needs {Deal.Money((long)first + monthly)} for what you pay now and the first payment.")
        : T($"What you pay now and the first payment need {Deal.Money((long)first + monthly)}, and all five budgets together have only {Deal.Money(Math.Max(0L, MostNow(others)))} for them.");

    /// <summary>Such as "$600,000 now, then 24 x $75,000".</summary>
    internal static string Words(int first, int months, int monthly) => T($"{Deal.Money(first)} now, then {months} x {Deal.Money(monthly)}");

    // The bid

    internal static void Send(DataTeam seller, IReadOnlyList<DataPlayer> players, float multiplier, Choice choice)
    {
        // With another bid out nothing is sent, and that one must not be mistaken for ours below.
        if (RosterBuyout.HasPending() || Stand() is not { } standing) return;
        var quote = RosterBuyouts.Quote(players, multiplier);
        if (Measure(standing, quote.Price, ValueOf(players), choice) is not { } sums || WhyNot(standing, sums, players, quote) != null) return;
        var percent = CoreBuyouts.ChanceFor(seller, players, sums.Times);
        try
        {
            _sending = sums;
            RosterBuyouts.Send(seller, players, multiplier, percent);
        }
        finally
        {
            _sending = null;
            // Without its plan this would be a bid for the whole price at once.
            if (RosterBuyout.Pending() is { } offer && !HasPlan(offer) && RosterBuyout.Withdraw(offer))
            {
                PlusContracts.Run(() => PlusContracts.Cores.RemoveAll(core => core.Bought == null && core.Offer == offer.Id));
                Messages.Show(T("The payment plan could not be saved, so your bid has ended. Nothing is paid."), 12f);
            }
        }
    }

    private static bool HasPlan(RosterBuyoutOffer offer)
    {
        try { return PlusContracts.BidPlan(offer.Id) != null; }
        catch { return true; } // It has one that can't be read.
    }

    /// <summary>A bid for a core went out, and the players were asked. Call it inside <see cref="PlusContracts.Run"/>.</summary>
    internal static void BidSent(RosterBuyoutOffer offer, IReadOnlyList<DataPlayer> players)
    {
        PlusContracts.Plans.RemoveAll(IsBid); // The game has one bid at a time.
        if (_sending is not { } sums) return;
        var plan = new Plan
        {
            Offer = offer.Id, Seller = PlusContracts.ClubOf(offer.SellerTeamId), IsCore = true, State = PlanState.Open,
            Players = players.Select(p => new PlanRules.Player { Id = p.Id, Value = Math.Max(1, p.TransferCost) }).ToList(),
            Total = offer.Price, First = sums.First, Months = sums.Months, Monthly = sums.Monthly, Worth = sums.Worth, Left = offer.Price - sums.First,
        };
        // Send ends a bid that has no plan now.
        if (offer.Price == sums.Total && players.Count == offer.PlayerIds.Count && plan.Valid) PlusContracts.Plans.Add(plan);
        else Plugin.Logger.LogError($"The payment plan doesn't fit the game's bid of {offer.Price} for {offer.PlayerIds.Count} players.");
    }

    /// <summary>The plan of a bid that is out, for a page. Null for a cash bid, and for a plan that can't be read.</summary>
    internal static Plan? OfBid(RosterBuyoutOffer offer)
    {
        try { return PlusContracts.BidPlan(offer.Id); }
        catch { return null; } // Objection says so.
    }

    // The sale

    /// <summary>Why a bid can't be settled now, or null. A bid in cash only has to wait for a payment that is 60 days late.</summary>
    internal static string? Objection(RosterBuyoutOffer offer)
    {
        try { return PlusContracts.BidPlan(offer.Id) is { } plan ? Objection(offer, plan) : offer.Price > 0 ? FeeStop() : null; }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Could not check the payment plan of a roster buyout: {e}");
            return T("The payment plan of this bid could not be checked. Nobody has moved.");
        }
    }

    private static string? Objection(RosterBuyoutOffer offer, Plan plan)
    {
        if (!Switch.Value) return T("This bid has a payment plan, and payment plans are off. Switch them on to buy.");
        if (QualityPlus.IsOnlyOffHere) return T("This bid has a payment plan, and Quality Plus is off in this career. Switch it on to buy.");
        if (!IsOn) return T("This bid has a payment plan, and Quality Plus or QP Contracts is off. Switch them on to buy.");
        if (!CoreBuyouts.IsOn) return T("This bid has a payment plan. Switch on Buying a core to buy.");
        if (offer.Price != plan.Total || !plan.Players.Select(p => p.Id).ToHashSet().SetEquals(offer.PlayerIds.Snapshot()))
            return T("This isn't the bid the payment plan was made for. Nobody has moved.");
        var isStopped = true; // Unless the check comes to its end.
        PlusContracts.Run(() => isStopped = PlusContracts.Plans.Exists(PlanRules.IsStopped));
        if (isStopped) return PayFirst;
        var players = plan.Players.Select(p => DataPlayers.Get(p.Id)).Where(p => p != null).ToList();
        var others = CoreBuyouts.Severance(players) + CoreBuyouts.Bonuses(players);
        return (long)plan.First + plan.Monthly > MostNow(others) ? Short(plan.First, plan.Monthly, others) : null;
    }

    /// <summary>
    /// The part up front for the game's sale. Everything is checked again, as an error in <see cref="CoreBuyouts"/> would only count as no answer there.
    /// An error here stops the sale.
    /// </summary>
    private static int DueNow(RosterBuyoutOffer offer)
    {
        _sale = null;
        if (PlusContracts.BidPlan(offer.Id) is not { } plan) return 0;
        if (Objection(offer, plan) != null || !CoreBuyouts.HasAgreed(offer.Id)) throw new InvalidOperationException("The payment plan of this bid can't start now.");
        var ids = offer.PlayerIds.Snapshot();
        var fees = Split(plan.Total, ids.Select(id => DataPlayers.Get(id).TransferCost).ToList());
        _sale = new(offer.Id, ids.Zip(fees).ToDictionary(pair => pair.First, pair => pair.Second));
        return plan.First;
    }

    /// <summary>Splits a price by value as the game does, so that the parts add up to it.</summary>
    private static List<int> Split(int total, IReadOnlyList<int> values)
    {
        var (all, soFar, given, fees) = (values.Sum(value => (long)value), 0L, 0, new List<int>());
        for (var i = 0; i < values.Count; i++)
        {
            soFar += values[i];
            var upTo = all > 0 ? (int)Math.Round((decimal)total * soFar / all) : (int)((long)total * (i + 1) / values.Count);
            fees.Add(upTo - given);
            given = upTo;
        }
        return fees;
    }

    /// <summary>During the sale the game gives everyone a part of what is paid now as their fee. Their history should hold a part of the whole price.</summary>
    private static void SetFee(Signing signing)
    {
        if (CalendarController.IsDayBeingComputed) _sale = null; // Our sale never runs then, so this one didn't happen.
        // The game takes the bid off its list before anyone moves. While it is there, this is another contract.
        if (_sale is { } sale && !signing.IsLoan && signing.To?.Id == GlobalValues.TeamId && sale.Fees.TryGetValue(signing.Person.Id, out var fee)
            && DataOffers.GetRosterBuyout(sale.Offer) == null) signing.Contract.TransferPrice = fee;
    }

    /// <summary>Everyone has moved. After an error late in the game's sale nothing was paid, but the rest is owed all the same. Call it inside <see cref="PlusContracts.Run"/>.</summary>
    internal static void Bought(RosterPurchase purchase)
    {
        var sale = _sale;
        _sale = null;
        if (PlusContracts.Plans.Find(p => IsBid(p) && p.Offer == purchase.Offer) is not { } plan) return;
        (plan.State, plan.Started, plan.Seen, plan.Next, plan.Left) = (PlanState.Running, Today, Today, PlanRules.NextDue(Today), plan.Total - plan.First);
        if (sale?.Offer == purchase.Offer)
            foreach (var player in purchase.Players)
                if (sale.Fees.TryGetValue(player.Id, out var fee) && player.Contract.CurrentOffer is { } deal && deal.TransferPrice != fee) deal.TransferPrice = fee;
        TellBegun(plan);
    }

    // Afterwards

    /// <summary>
    /// Plans whose bid the game has ended. A sale that worked has made its plan a running one, unless an error or a crash lost that. Then the plan starts
    /// here, from the day of the sale.
    /// </summary>
    private static void DropBids()
    {
        _sale = null;
        foreach (var plan in PlusContracts.Plans.Where(plan => IsBid(plan) && DataOffers.GetRosterBuyout(plan.Offer) == null).ToList())
        {
            if (SaleDay(plan) is { } day)
            {
                // Seen is that day too, so the first payment can be due today.
                (plan.State, plan.Started, plan.Seen, plan.Next, plan.Left) = (PlanState.Running, day, day, PlanRules.NextDue(day), plan.Total - plan.First);
                Plugin.Logger.LogInfo("A roster buyout with a payment plan was done, but its plan had not begun. It runs now.");
                continue;
            }
            PlusContracts.Plans.Remove(plan);
            if (plan.Players.Exists(p => DataPlayers.Get(p.Id)?.TeamId == GlobalValues.TeamId))
                Plugin.Logger.LogError("A roster buyout with a payment plan ended with only some of its players here, or without its part up front in the books. Its plan is dropped, and nothing more is paid.");
        }
    }

    /// <summary>The day all players of the plan came to your club for its part up front, or null.</summary>
    private static DateTime? SaleDay(Plan plan)
    {
        var players = plan.Players.Select(p => DataPlayers.Get(p.Id)).ToList();
        if (players.Any(p => p?.Contract is not { IsContract: true } || PlusContracts.ClubOf(p.TeamId) != GlobalValues.TeamId)) return null;
        var days = players.Select(p => LoanWatch.DateOf(p.Contract.StartDate)).Distinct().ToList();
        return days.Count == 1 && IsFirstBooked(plan, days[0]) ? days[0] : null;
    }

    /// <summary>Whether the game's books have the part up front on this day. A sale without the plan is in there with the whole price.</summary>
    private static bool IsFirstBooked(Plan plan, DateTime day) => DataFinances.Club.Transactions.Snapshot().Any(booking =>
        booking.TypeTransaction == FinanceType.TRANSFER && booking.Amount == -plan.First && LoanWatch.DateOf(booking.Date) == day);

    /// <summary>
    /// Brings the plans that aren't running yet in line with the game, and its prices with them. Comes before <see cref="Recover"/>, as a deal can have
    /// begun while this was off. A bid for a core has to hold the whole price. Any number that isn't ours is left alone, and then the sale is refused.
    /// </summary>
    internal static void Repair()
    {
        if (CalendarController.IsDayBeingComputed) return;
        DropBids();
        FollowDeals();
        RepairDeals();
        foreach (var plan in PlusContracts.Plans.Where(IsBid))
        {
            if (DataOffers.GetRosterBuyout(plan.Offer) is not { } offer || offer.Price == plan.Total) continue;
            if (offer.Price == plan.First) offer.Price = plan.Total;
            else Plugin.Logger.LogError($"A roster buyout of {plan.Total} with a payment plan holds a price of {offer.Price}.");
        }
    }

    /// <summary>Ends a bid with a plan that can't be kept any more: the plan isn't saved after an error, or the game can't be stopped from taking the whole price.</summary>
    internal static void EndBid()
    {
        try
        {
            if (!GameEvents.IsCareerOpen) return;
            _endLater = CalendarController.IsDayBeingComputed; // The other thread may be working on the bids.
            if (_endLater || RosterBuyout.Pending() is not { } offer || !HasPlan(offer) || !RosterBuyout.Withdraw(offer)) return;
            Messages.Show(T("Your bid with a payment plan has ended, because Quality can't look after the payments now. Nobody moves and nothing is paid."), 15f, null, null, true);
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not end a roster buyout with a payment plan: {e}"); }
    }
}
