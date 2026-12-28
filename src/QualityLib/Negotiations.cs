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

    /// <summary>Whether a transfer bid meets a binding price. Only the club's price and core sale roll change. The player and freezes still decide.</summary>
    public static event Func<ContractOffer, bool>? MeetsPrice
    {
        add { Plugin.Need(Mark("binding transfer prices"), typeof(BindingPricePatch), typeof(CoreSalePatch)); _meetsPrice += value; }
        remove => _meetsPrice -= value;
    }
    private static Func<ContractOffer, bool>? _meetsPrice;

    /// <summary>After the game has agreed a bid that met a binding price. Can run on the day thread.</summary>
    public static event Action<ContractOffer>? PriceAgreed;
    public static bool CanBindPrice => Plugin.IsAttached(typeof(BindingPricePatch)) && Plugin.IsAttached(typeof(CoreSalePatch));

    internal static Action? BindPrice(ContractOffer offer)
    {
        if (IsAccepting || !CanBindPrice || !Ask.Any(_meetsPrice, offer)) return null;
        var before = (offer.CounterOffer, offer.CounterOfferDate);
        Quote(offer, GlobalValues.CurrentDate.Date);
        return () =>
        {
            RestoreQuote(offer, before);
            if (offer._isActiveNegolations && offer.Points >= 5) PriceAgreed?.Invoke(offer);
        };
    }

    /// <summary>
    /// Return what a transfer or loan bid counts as while the other club answers it, and what the bid before it counted as, or 0. Return null to leave
    /// the bid as it is. The price in the offer is put back when the answer is written. It is asked while they answer, which can be on the game's day
    /// thread, so only decide. The first answer counts. Everything that runs during the answer sees these numbers in the offer, also
    /// <see cref="MeetsPrice"/>, <see cref="AlwaysAccepted"/> and <c>Offers.BidAnswered</c>.
    /// </summary>
    public static event Func<ContractOffer, (int Now, int Before)?>? CountsAs
    {
        add { Plugin.Need(Mark("bids that count as another sum"), typeof(CountedBidPatch)); _countsAs += value; }
        remove => _countsAs -= value;
    }
    private static Func<ContractOffer, (int Now, int Before)?>? _countsAs;

    /// <summary>True if the game could be changed for <see cref="CountsAs"/>. Check after subscribing.</summary>
    public static bool CanCountAs => Plugin.IsAttached(typeof(CountedBidPatch));

    /// <summary>Puts the other sums into the offer. Returns what puts the real ones back, or null if nothing was changed.</summary>
    internal static Action? Count(ContractOffer offer)
    {
        if (_countsAs == null || offer == null) return null;
        if (Ask.First<Func<ContractOffer, (int Now, int Before)?>, (int Now, int Before)?>(_countsAs, ask => ask(offer), null) is not { Now: > 0 } sums) return null;
        var (price, before) = (offer.TransferPrice, offer.PrevTransferPrice);
        var earlier = Math.Max(0, sums.Before);
        (offer.TransferPrice, offer.PrevTransferPrice) = (sums.Now, earlier);
        return () =>
        {
            // Whoever wrote another number in the meantime meant it.
            if (offer.TransferPrice == sums.Now) offer.TransferPrice = price;
            if (offer.PrevTransferPrice == earlier) offer.PrevTransferPrice = before;
        };
    }

    /// <summary>Return true to have a sponsor sign whatever the club's rating.The game's limits on how many sponsors, and one of each kind, still apply.</summary>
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
        Quote(offer, offer.CreateDate);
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
        if (offer != null) RestoreQuote(offer, _before);
    }

    private static void Quote(ContractOffer offer, Il2CppSystem.DateTime date) =>
        (offer.CounterOffer, offer.CounterOfferDate) = (offer.TransferPrice, date);

    private static void RestoreQuote(ContractOffer offer, (int Quote, Il2CppSystem.DateTime Date) before)
    {
        if (offer.CounterOffer != offer.TransferPrice) return; // The game has made a quote of its own since.
        (offer.CounterOffer, offer.CounterOfferDate) = before;
    }

    internal static bool SignsAnyway(DataSponsor sponsor) => Ask.Any(_sponsorAlwaysSigns, sponsor);

    /// <summary>
    /// Return the share a player asks less for this contract offer, because of something your mod gives with it. 0.1 is 10%. It counts in the first
    /// answer, in the wage the player names and in the letter. Below 0 they ask more: -0.25 is 25% more. This can run on the game's day thread. The
    /// first answer other than 0 counts.
    /// </summary>
    public static event Func<ContractOffer, double>? AsksLess
    {
        add { Plugin.Need(Mark("extra terms in contract talks"), typeof(AskedWagePatch), typeof(NamedWagePatch)); _asksLess += value; }
        remove => _asksLess -= value;
    }
    private static Func<ContractOffer, double>? _asksLess;

    /// <summary>
    /// A contract with your club is agreed and waits for its first day. Only update your own records here: this can run on the game's day thread.
    /// </summary>
    public static event Action<ContractOffer>? ContractAgreed
    {
        add { Plugin.Need(Mark("extra terms in contract talks"), typeof(ContractAgreedPatch)); _contractAgreed += value; }
        remove => _contractAgreed -= value;
    }
    private static Action<ContractOffer>? _contractAgreed;

    /// <summary>True if the game could be changed for both <see cref="AsksLess"/> and <see cref="ContractAgreed"/>. Check after subscribing.</summary>
    public static bool CanAddTerms => Plugin.IsAttached(typeof(AskedWagePatch)) && Plugin.IsAttached(typeof(NamedWagePatch)) && Plugin.IsAttached(typeof(ContractAgreedPatch));

    /// <summary>After the game fills its own visible contract window, on the next frame. Excludes a window behind a mod page.</summary>
    public static event Action<ContractOfferPopup>? WindowOpened
    {
        add { Plugin.Need(Mark("extra terms in contract talks"), typeof(ContractTermsPatch)); _opened += value; }
        remove => _opened -= value;
    }
    private static Action<ContractOfferPopup>? _opened;

    public static bool CanWatchWindow => Plugin.IsAttached(typeof(ContractTermsPatch)) && Plugin.IsAttached(typeof(WindowSendPatch));

    /// <summary>Before Send in that window. The first callback returned gets the new offer if Send succeeds.</summary>
    public static event Func<ContractOfferPopup, Action<ContractOffer>?>? Sending
    {
        add { Plugin.Need(Mark("extra terms in contract talks"), typeof(WindowSendPatch)); _sending += value; }
        remove => _sending -= value;
    }
    private static Func<ContractOfferPopup, Action<ContractOffer>?>? _sending;

    internal static void Filled(ContractOfferPopup popup)
    {
        if (_opened == null) return;
        GameEvents.NextFrame("opening contract talks", () =>
        {
            if (popup != null && popup.gameObject.activeInHierarchy && ContractForm.Current == null) _opened?.Invoke(popup);
        });
    }

    internal static Action<ContractOffer>? BeforeSend(ContractOfferPopup popup) =>
        ContractForm.Current == null ? Ask.First<Func<ContractOfferPopup, Action<ContractOffer>?>, Action<ContractOffer>?>(_sending, ask => ask(popup), null) : null;

    /// <summary>Exact monthly wage for scoring a contract, including all terms. First positive answer wins.
    /// Return 0 to use the game's wage and AsksLess. On replies AsksLess still scales the earlier quote.</summary>
    public static event Func<ContractOffer, int>? AskedWage
    {
        add { Plugin.Need(Mark("extra terms in contract talks"), typeof(AskedWagePatch)); _askedWage += value; }
        remove => _askedWage -= value;
    }
    private static Func<ContractOffer, int>? _askedWage;

    internal static float Multiplier(ContractOffer offer, float usual)
    {
        var wage = Ask.First(_askedWage, ask => Math.Max(0, ask(offer)), 0);
        if (wage > 0 && offer.User?.ComputeWage(offer.TeamInput, false) is > 0 and var basis) return (float)wage / basis;
        return usual * (float)(1d - LessFor(offer));
    }

    internal static double LessFor(ContractOffer offer) => Math.Clamp(Ask.First(_asksLess, ask => ask(offer), 0d), -0.9d, 0.9d);

    /// <summary>
    /// Return true to have a player turn down this contract offer from your club, whatever the wage. They answer with the game's normal refusal, which
    /// ends the talks. It is asked while they answer, which can be on the game's day thread, so only decide. <see cref="AlwaysAccepted"/> wins.
    /// </summary>
    public static event Func<ContractOffer, bool>? Refuses
    {
        add { Plugin.Need(Mark("players who turn down a contract"), typeof(AnsweringPatch), typeof(OwnRefusalPatch)); _refuses += value; }
        remove => _refuses -= value;
    }
    private static Func<ContractOffer, bool>? _refuses;

    /// <summary>True if the game could be changed for <see cref="Refuses"/>. Check after subscribing.</summary>
    public static bool CanRefuse => Plugin.IsAttached(typeof(AnsweringPatch)) && Plugin.IsAttached(typeof(OwnRefusalPatch));

    /// <summary>The contract offer a player is answering on this thread.</summary>
    [ThreadStatic] internal static ContractOffer? Answering;

    internal static bool IsRefused(ContractOffer offer) => !IsAccepting && DataTeam.IsOwnedByUser(offer.TeamInput) && Ask.Any(_refuses, offer);

    /// <summary>
    /// Return a sentence your scout adds to the advice in the window for a bid, or null. It comes first, and also on a page from
    /// <see cref="OfferPages"/>. It gets the kind of deal chosen there. Nothing is added without a scout. The first answer counts.
    /// </summary>
    public static event Func<DataPlayer, TypeContract, string?>? ScoutAdds
    {
        add { Plugin.Need(Mark("the scout's advice before a bid"), typeof(ScoutAdvicePatch)); _scoutAdds += value; }
        remove => _scoutAdds -= value;
    }
    private static Func<DataPlayer, TypeContract, string?>? _scoutAdds;

    internal static string? AdviceOn(DataPlayer player, TypeContract type) => Ask.First<Func<DataPlayer, TypeContract, string?>, string?>(_scoutAdds, ask => ask(player, type), null);

    internal static void Agreed(ContractOffer offer)
    {
        if (_contractAgreed != null && DataTeam.IsOwnedByUser(offer.TeamInput) && DataOffers.ContractTransfers.Contains(offer)) _contractAgreed(offer);
    }

    /// <summary>What someone insists on in the answer to a contract offer, and the wage they named, or 0.</summary>
    internal static (PlayerDemand Demand, int Quote) DemandIn(ContractOffer offer)
    {
        var demand = offer.PlayerDemandResolved || offer.PlayerDemandValue <= 0 ? PlayerDemand.None : offer.PendingPlayerDemand;
        return (demand, demand == PlayerDemand.MinimumWage ? offer.PlayerDemandValue : (int)Math.Round(offer.CounterOffer * (1d - LessFor(offer))));
    }
}

/// <summary>
/// The wage named in an answer is worth that much only together with the terms of that offer. So the game keeps it without them, and gets it with them
/// only while it answers. Then it is right for any later offer, also after the mod with the terms was switched off or removed.
/// </summary>
[HarmonyPatch(typeof(OfferResponseEngine), nameof(OfferResponseEngine.CreateSigningContractEmail))]
internal static class NamedWagePatch
{
    [HarmonyPriority(Priority.First + 1)] // Around OfferReplyPatch, which puts back the wage it found.
    private static void Prefix(ContractOffer contractOffer, out double __state)
    {
        __state = 0d;
        try
        {
            var less = Negotiations.LessFor(contractOffer);
            if (less == 0d) return;
            contractOffer.CounterOffer = (int)Math.Round(contractOffer.CounterOffer * (1d - less));
            __state = less; // Kept, as the terms leave the offer once it is agreed.
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not count the terms in the wage named before: {e}"); }
    }

    [HarmonyPriority(Priority.Last)]
    private static void Finalizer(ContractOffer contractOffer, double __state)
    {
        try { if (__state != 0d) contractOffer.CounterOffer = (int)Math.Round(contractOffer.CounterOffer / (1d - __state)); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not keep the named wage without the terms: {e}"); }
    }
}

/// <summary>
/// CreateSigningContractEmail multiplies the player's wage by this before it scores the offer, names a wage and writes the letter. Nothing else in
/// the game asks with an offer. The others give the months.
/// </summary>
[HarmonyPatch(typeof(NegotiationEngine), nameof(NegotiationEngine.GetDurationWageMult), typeof(ContractOffer))]
internal static class AskedWagePatch
{
    private static void Postfix(ContractOffer offer, ref float __result)
    {
        try { if (offer != null) __result = Negotiations.Multiplier(offer, __result); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not count the terms of a contract offer: {e}"); }
    }
}

/// <summary>The AI market asks FreeAgentRefusesBuyer too, so note whose answer it is about.</summary>
[HarmonyPatch(typeof(OfferResponseEngine), nameof(OfferResponseEngine.CreateSigningContractEmail))]
internal static class AnsweringPatch
{
    private static void Prefix(ContractOffer contractOffer) => Negotiations.Answering = contractOffer;
    private static void Finalizer() => Negotiations.Answering = null;
}

/// <summary>
/// The game asks this about every player after it has scored the offer and counted a wage that is enough as a yes. With 5 points below zero it then
/// writes its normal refusal and closes the talks.
/// </summary>
[HarmonyPatch(typeof(PlayerPersonalWillingnessCalculator), nameof(PlayerPersonalWillingnessCalculator.FreeAgentRefusesBuyer))]
internal static class OwnRefusalPatch
{
    private static void Postfix()
    {
        try { if (Negotiations.Answering is { } offer && Negotiations.IsRefused(offer)) offer.Points = -5; }
        catch (Exception e) { Plugin.Logger.LogError($"Could not have a player turn down a contract: {e}"); }
    }
}

/// <summary>Fills in both cards of the window for a bid, each time something in it changes.</summary>
[HarmonyPatch(typeof(TransferOfferPopup), nameof(TransferOfferPopup.InitRecommendation))]
internal static class ScoutAdvicePatch
{
    private static void Postfix(TransferOfferPopup __instance)
    {
        try
        {
            if (__instance._isListingMode || __instance._isUserSeller || __instance._user?.TryCast<DataPlayer>() is not { } player) return;
            if (DataStaffs.GetMyStaffByRole(StaffRole.Scout) == null || Negotiations.AdviceOn(player, __instance._typeContract) is not { Length: > 0 } words) return;
            if (__instance._scoutRecomendation?._recomendationText is not { } advice) return;
            // The game hides the line when it has nothing to say.
            advice.text = advice.gameObject.activeSelf && !string.IsNullOrEmpty(advice.text) ? $"{words} {advice.text}" : words;
            advice.gameObject.SetActive(true);
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not add to the scout's advice: {e}"); }
    }
}

/// <summary>Every agreed deal goes through here, and the game can still refuse to book it.</summary>
[HarmonyPatch(typeof(ContractEngine), nameof(ContractEngine.AddToTransfer))]
internal static class ContractAgreedPatch
{
    private static void Postfix(ContractOffer offer)
    {
        try { if (offer != null) Negotiations.Agreed(offer); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not note an agreed contract: {e}"); }
    }
}

[HarmonyPatch(typeof(ContractOfferPopup), nameof(ContractOfferPopup.CreateOffer))]
internal static class WindowSendPatch
{
    private static void Prefix(ContractOfferPopup __instance, out Action? __state)
    {
        __state = null;
        try
        {
            if (Negotiations.BeforeSend(__instance) is not { } take) return;
            var id = __instance._user.Id;
            var before = DataOffers.ContractOffers.Snapshot().Select(o => o.Id).ToHashSet();
            __state = () =>
            {
                var sent = DataOffers.ContractOffers.Snapshot().LastOrDefault(o => o.UserId == id && !before.Contains(o.Id));
                if (sent != null) take(sent);
            };
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not read a contract before Send: {e}"); }
    }

    private static void Postfix(Action? __state)
    {
        if (__state != null) Ui.Safely("reading a sent contract", __state);
    }
}

/// <summary>InitByOffer passes the previous salary to SetupWindow. After a transfer the quote is a fee instead.</summary>
[HarmonyPatch(typeof(ContractOfferPopup), nameof(ContractOfferPopup.SetupWindow))]
internal static class ContractTermsPatch
{
    private static void Postfix(ContractOfferPopup __instance) => Ui.Safely("noting a contract window", () => Negotiations.Filled(__instance));

    private static void Prefix(ContractOfferPopup __instance, DataUser user, ref int wage, TypeContract type, ref int duration, bool isEmail, bool isAfterTransfer)
    {
        if (!Negotiations.FillCounterOffers || !isEmail || isAfterTransfer) return;
        try
        {
            if (__instance._offer is not { } offer) return;
            var (demand, quote) = Negotiations.DemandIn(offer);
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

/// <summary>
/// Around every other patch of this method. The ones inside make the offer its own quote and compare the two afterwards, so all of them must see the
/// same price. The finalizer also runs after an error.
/// </summary>
[HarmonyPatch(typeof(OfferResponseEngine), nameof(OfferResponseEngine.CreateSigningTransferEmail))]
internal static class CountedBidPatch
{
    [HarmonyPriority(Priority.First + 1)]
    private static void Prefix(ContractOffer contractOffer, out Action? __state)
    {
        __state = null;
        try { __state = Negotiations.Count(contractOffer); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not count a bid as another sum: {e}"); }
    }

    [HarmonyPriority(Priority.Last)]
    private static void Finalizer(Action? __state)
    {
        try { __state?.Invoke(); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not put back the price of a bid: {e}"); }
    }
}

[HarmonyPatch(typeof(OfferResponseEngine), nameof(OfferResponseEngine.CreateSigningTransferEmail))]
internal static class BindingPricePatch
{
    [ThreadStatic] internal static bool Binding;

    private static void Prefix(ContractOffer contractOffer, out Action? __state)
    {
        __state = null;
        try { __state = Negotiations.BindPrice(contractOffer); Binding = __state != null; }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check a binding price: {e}"); }
    }

    private static void Finalizer(Action? __state)
    {
        Binding = false;
        try { __state?.Invoke(); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not finish a binding bid: {e}"); }
    }
}

// RollCoreResistance is inlined. After the freezes the game still compares a roll from 0 to 99 with 100 times SaleChance.
[HarmonyPatch(typeof(StandingsCore), nameof(StandingsCore.SaleChance))]
internal static class CoreSalePatch
{
    private static void Postfix(ref float __result)
    {
        if (BindingPricePatch.Binding) __result = 1f;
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
