using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace QualityLib;

/// <summary>Changes how clubs, players, staff and sponsors answer the player's offers.</summary>
public static class Negotiations
{
    /// <summary>Open a contract reply with the terms the player or staff member asked for. Nothing is sent.</summary>
    public static bool FillCounterOffers
    {
        get => _fillCounterOffers;
        set
        {
            if (value) Plugin.Need(Mark("contract counter-offers"), typeof(ContractTermsPatch));
            _fillCounterOffers = value;
        }
    }
    private static bool _fillCounterOffers;

    /// <summary>
    /// Return true to have an offer accepted as it stands: transfer and loan bids, personal terms and renewals, and the price asked
    /// when selling. Someone who has only just moved, has already agreed to join another club, or is held by a Major roster still says no.
    /// </summary>
    public static event Func<ContractOffer, bool>? AlwaysAccepted
    {
        add { Plugin.Need(Mark("offers always accepted"), typeof(OfferReplyPatch), typeof(RefusalPatch), typeof(SniperCoverPatch), typeof(ValuePatch), typeof(SaleDayPatch), typeof(NewClubPatch), typeof(SaleDemandPatch)); _alwaysAccepted += value; }
        remove => _alwaysAccepted -= value;
    }
    private static Func<ContractOffer, bool>? _alwaysAccepted;

    /// <summary>Return true to have a sponsor sign whatever the club's rating. The game's limits on how many sponsors, and one of each kind, still apply.</summary>
    public static event Func<DataSponsor, bool>? SponsorAlwaysSigns
    {
        add { Plugin.Need(Mark("sponsors always sign"), typeof(SponsorReplyPatch)); _sponsorAlwaysSigns += value; }
        remove => _sponsorAlwaysSigns -= value;
    }
    private static Func<DataSponsor, bool>? _sponsorAlwaysSigns;

    // Offers can be answered away from the main thread, so each thread keeps its own.
    [ThreadStatic] private static ContractOffer? _accepting;
    [ThreadStatic] private static (int Quote, Il2CppSystem.DateTime Date) _before;

    [ThreadStatic] private static bool _moving;

    internal static bool IsAccepting => _accepting != null || _moving;

    /// <summary>On the day of a sale, the player being sold still has to agree to the new club.</summary>
    internal static Action? BeginMove(ContractOffer offer)
    {
        _moving = Ask.Any(_alwaysAccepted, offer);
        return _moving ? CoverPrice(offer) : null;
    }

    internal static void EndMove(Action? restore)
    {
        _moving = false;
        restore?.Invoke();
    }

    /// <summary>The price asked while a sale is being accepted, or 0.</summary>
    internal static int AskingPrice => _accepting is { } offer && DataTeam.IsOwnedByUser(offer.TeamOutput) ? offer.TransferPrice : 0;

    /// <summary>The game always takes an offer that meets the other side's latest quote, so make the offer its own quote.</summary>
    internal static Action? Begin(ContractOffer offer)
    {
        _accepting = null;
        if (!Ask.Any(_alwaysAccepted, offer)) return null;
        _before = (offer.CounterOffer, offer.CounterOfferDate);
        offer.Points = 100; // Points add up over the talks: 5 is a yes, -5 is a no.
        offer.CounterOffer = offer.TransferPrice;
        offer.CounterOfferDate = offer.CreateDate;
        _accepting = offer;
        return CoverPrice(offer);
    }

    // The buyer must be able to pay both when answering and on sale day. Take back any unspent advance each time.
    private static Action? CoverPrice(ContractOffer offer)
    {
        var buyer = string.IsNullOrEmpty(offer.TeamInput) ? null : DataTeams.Get(offer.TeamInput);
        if (buyer == null || DataTeam.IsOwnedByUser(buyer) || buyer.TransferBudget >= offer.TransferPrice) return null;
        var before = buyer.TransferBudget;
        var price = offer.TransferPrice;
        buyer.TransferBudget = price;
        return () => { if (buyer.TransferBudget == price) buyer.TransferBudget = before; };
    }

    internal static void End(Action? restore)
    {
        var offer = _accepting;
        _accepting = null;
        restore?.Invoke();
        if (offer == null || offer.CounterOffer != offer.TransferPrice) return; // The game has made a quote of its own since.
        offer.CounterOffer = _before.Quote;
        offer.CounterOfferDate = _before.Date;
    }

    internal static bool SignsAnyway(DataSponsor sponsor) => Ask.Any(_sponsorAlwaysSigns, sponsor);
}

/// <summary>InitByOffer passes the previous salary to SetupWindow. After a transfer the quote is a fee instead.</summary>
[HarmonyPatch(typeof(ContractOfferPopup), nameof(ContractOfferPopup.SetupWindow))]
internal static class ContractTermsPatch
{
    private static void Prefix(ContractOfferPopup __instance, DataUser user, ref int wage, TypeContract type, ref int duration, bool isEmail, bool isAfterTransfer)
    {
        if (!Negotiations.FillCounterOffers || !isEmail || isAfterTransfer) return;
        try
        {
            if (__instance._offer is not { } offer) return;
            var demand = offer.PlayerDemandResolved || offer.PlayerDemandValue <= 0 ? PlayerDemand.None : offer.PendingPlayerDemand;
            var quote = demand == PlayerDemand.MinimumWage ? offer.PlayerDemandValue : offer.CounterOffer;
            if (type != TypeContract.LOAN)
            {
                if (demand == PlayerDemand.ContractLength) duration = offer.PlayerDemandValue;
                else if (quote > 0)
                {
                    var minimum = user?.TryCast<DataPlayer>() is { } player ? NegotiationEngine.GetMinAcceptableContractMonths(player) : 3;
                    duration = Math.Max(duration, minimum);
                }
            }
            if (quote > 0) wage = quote;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not fill in a contract counter-offer: {e}"); }
    }
}

/// <summary>The three places where the other side answers the player.</summary>
[HarmonyPatch]
internal static class OfferReplyPatch
{
    private static IEnumerable<MethodBase> TargetMethods() => new[]
    {
        nameof(OfferResponseEngine.CreateSigningTransferEmail),
        nameof(OfferResponseEngine.CreateSigningContractEmail),
        nameof(OfferResponseEngine.CreateAIResponseToUserCounterEmail),
    }.Select(name => AccessTools.Method(typeof(OfferResponseEngine), name));

    [HarmonyPriority(Priority.First)] // Before any mod that answers the offer itself.
    private static void Prefix(ContractOffer contractOffer, out Action? __state)
    {
        __state = null;
        try { __state = Negotiations.Begin(contractOffer); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not have an offer accepted: {e}"); }
    }

    private static void Finalizer(Action? __state)
    {
        try { Negotiations.End(__state); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not finish an offer: {e}"); }
    }
}

/// <summary>Outright refusals that the talks never get past. Switched off only while an accepted offer is being answered.</summary>
[HarmonyPatch]
internal static class RefusalPatch
{
    private static IEnumerable<MethodBase> TargetMethods() => new (Type, string)[]
    {
        (typeof(AiMarketRules), nameof(AiMarketRules.PostSuccessRosterFrozen)),
        (typeof(AiMarketRules), nameof(AiMarketRules.PostSuccessBlocksArrival)),
        (typeof(StandingsCore), nameof(StandingsCore.InCoreFreeze)),
        (typeof(StandingsCore), nameof(StandingsCore.SingleDealBreaksCore)),
        (typeof(StandingsCore), nameof(StandingsCore.IsTop32)),
        (typeof(StaffLoyalty), nameof(StaffLoyalty.ClubRefusesToPart)),
        (typeof(SellingTeamWillingnessCalculator), nameof(SellingTeamWillingnessCalculator.WouldLeaveSquadBelowFloor)),
        (typeof(WillingnessCalculator), nameof(WillingnessCalculator.RefusesAcademyOutright)),
        (typeof(PlayerPersonalWillingnessCalculator), nameof(PlayerPersonalWillingnessCalculator.FreeAgentRefusesBuyer)),
        (typeof(DataStaff), nameof(DataStaff.ResistsLowPrestigeSigning)),
    }.Select(m => (MethodBase)AccessTools.Method(m.Item1, m.Item2));

    [HarmonyPriority(Priority.Last)]
    private static void Postfix(ref bool __result)
    {
        if (Negotiations.IsAccepting) __result = false;
    }
}

/// <summary>A price far above someone's value is refused before the talks start, so their value counts as high enough for that one answer.</summary>
[HarmonyPatch]
internal static class ValuePatch
{
    private static IEnumerable<MethodBase> TargetMethods() => new MethodBase[]
    {
        AccessTools.Method(typeof(SellingTeamWillingnessCalculator), nameof(SellingTeamWillingnessCalculator.GetEffectiveMarketRate)),
        AccessTools.Method(typeof(StaffLoyalty), nameof(StaffLoyalty.BuyoutCost)),
        AccessTools.Method(typeof(DataPlayer), nameof(DataPlayer.GetLoanFee)),
    };

    [HarmonyPriority(Priority.Last)]
    private static void Postfix(ref int __result)
    {
        var price = Negotiations.AskingPrice;
        if (price > 0) __result = Math.Max(__result, price);
    }
}

[HarmonyPatch(typeof(MarketBook), nameof(MarketBook.MayLoseRiflerCover), typeof(DataTeam), typeof(DataPlayer))]
internal static class SniperCoverPatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(ref MarketVerdict __result)
    {
        if (Negotiations.IsAccepting) __result = MarketVerdict.Allowed;
    }
}

[HarmonyPatch(typeof(ContractEngine), nameof(ContractEngine.ProcessDueSellerSideTransfer))]
internal static class SaleDayPatch
{
    private static void Prefix(ContractOffer transferOffer, out Action? __state)
    {
        __state = null;
        try { __state = Negotiations.BeginMove(transferOffer); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not have a sale accepted: {e}"); }
    }

    private static void Finalizer(Action? __state)
    {
        try { Negotiations.EndMove(__state); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not finish a sale: {e}"); }
    }
}

[HarmonyPatch(typeof(PlayerPersonalWillingnessCalculator), nameof(PlayerPersonalWillingnessCalculator.EvaluateBuyerRefusal),
    new[] { typeof(DataPlayer), typeof(DataTeam), typeof(float), typeof(float), typeof(bool), typeof(bool) },
    new[] { ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Ref, ArgumentType.Ref })]
internal static class NewClubPatch
{
    private static void Postfix(ref bool failsCaliber, ref bool refusesStepDown)
    {
        if (Negotiations.IsAccepting) failsCaliber = refusesStepDown = false;
    }
}

[HarmonyPatch(typeof(PlayerPersonalWillingnessCalculator), nameof(PlayerPersonalWillingnessCalculator.ShouldTriggerDemands))]
internal static class SaleDemandPatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(ref bool __result)
    {
        if (Negotiations.IsAccepting) __result = false;
    }
}

[HarmonyPatch(typeof(SponsorsEventEngine), nameof(SponsorsEventEngine.UnavailableSponsor))]
internal static class SponsorReplyPatch
{
    private static bool Prefix(SponsorsEventEngine __instance, DataSponsor sponsor)
    {
        try
        {
            if (!Negotiations.SignsAnyway(sponsor)) return true;
            __instance.ContractSponsor(sponsor);
            return false;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not sign a sponsor: {e}"); return true; }
    }
}
