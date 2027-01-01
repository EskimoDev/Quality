using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace QualityLib;

public enum OfferKind
{
    /// <summary>Another club wants one of your people. You can accept, decline or name your price.</summary>
    BidForYours,
    /// <summary>Someone has agreed to the terms you offered. You can accept or decline.</summary>
    TermsAgreed,
    /// <summary>A club has agreed to your bid, so you can now offer terms. You can only decline by rule.</summary>
    BidAgreed,
    /// <summary>A club or a person wants something else than you offered. You can only decline by rule.</summary>
    Haggling,
}

/// <summary>Your answer to an offer.</summary>
public readonly record struct OfferReply
{
    internal enum Kinds { Leave, Accept, Decline, Ask }

    internal Kinds Kind { get; private init; }
    internal int Price { get; private init; }

    /// <summary>Leave the offer for the player.</summary>
    public static OfferReply Leave => default;
    /// <summary>Close the deal as it stands.</summary>
    public static OfferReply Accept => new() { Kind = Kinds.Accept };
    public static OfferReply Decline => new() { Kind = Kinds.Decline };
    /// <summary>Ask a bidder for this price instead. The club answers in the days that follow.</summary>
    public static OfferReply Ask(int price) => price > 0 ? new() { Kind = Kinds.Ask, Price = price } : throw new ArgumentOutOfRangeException(nameof(price), "Ask for more than nothing.");
}

/// <summary>An offer in the inbox that is waiting for the player.</summary>
public sealed class PendingOffer
{
    private PendingOffer(DataEmail email, ContractOffer offer, OfferKind kind) => (Email, Offer, Kind) = (email, offer, kind);

    public DataEmail Email { get; }
    public ContractOffer Offer { get; }
    public OfferKind Kind { get; }

    /// <summary>The player or staff member it is about.</summary>
    public DataUser Person => Offer.User;
    /// <summary>The club that wants them, or yours if you are the one signing.</summary>
    public DataTeam? To => Team(Offer.TeamInput);
    /// <summary>The club they are at, or null if they have none.</summary>
    public DataTeam? From => Team(Offer.TeamOutput);
    /// <summary>The fee for a transfer or loan.</summary>
    public int Price => Offer.TransferPrice;
    /// <summary>The monthly wage, when it is about terms.</summary>
    public int Wage => Offer.Salary;
    public bool IsLoan => Offer.TypeContract == TypeContract.LOAN;

    /// <summary>Whether a rule may close the deal. The game opens a window for the other kinds.</summary>
    public bool CanAccept => Kind is OfferKind.BidForYours or OfferKind.TermsAgreed;

    private static DataTeam? Team(string? id) => string.IsNullOrEmpty(id) ? null : DataTeams.Get(id);

    internal static PendingOffer? In(DataEmail? email)
    {
        if (email is not { IsActive: true, Content: not null }) return null;
        const int yes = 5; // The score at which the other side agrees.
        if (email.Content.TryCast<TransferOfferContent>()?.ContractData is { } bid)
            return new(email, bid, DataTeam.IsOwnedByUser(bid.TeamOutput) ? OfferKind.BidForYours : bid.Points >= yes ? OfferKind.BidAgreed : OfferKind.Haggling);
        if (email.Content.TryCast<ContractOfferContent>()?.ContractData is { } terms)
            return new(email, terms, terms.Points >= yes && terms._isActiveNegolations ? OfferKind.TermsAgreed : OfferKind.Haggling);
        return null;
    }
}

/// <summary>
/// Answers transfer bids and contract talks when the player presses Continue or skip, without the pages and windows the buttons open.
/// Rules are asked often, so they must only decide, never change anything. To change what the other side says, use Negotiations instead.
/// </summary>
public static class Offers
{
    private static readonly Rules<Func<PendingOffer, OfferReply>> Registered = new("offer", Mark("transfers and contracts"));

    /// <summary>Return true to block new bids, including loans, while a sale is being settled.</summary>
    public static event Func<DataPlayer, bool>? ClosedToBids
    {
        add { WatchBids(); _closed += value; }
        remove => _closed -= value;
    }
    private static Func<DataPlayer, bool>? _closed;

    /// <summary>Give a reason to refuse an otherwise allowed bid with a fee in the transfer window, or null. Only decide.</summary>
    public static event Func<DataUser, string?>? WhyNoFee
    {
        add { Plugin.Need(Mark("bids with a fee"), typeof(FeeBlockPatch), typeof(FeeReasonPatch)); _whyNoFee += value; }
        remove => _whyNoFee -= value;
    }
    private static Func<DataUser, string?>? _whyNoFee;
    public static bool CanStopFees => Plugin.IsAttached(typeof(FeeBlockPatch)) && Plugin.IsAttached(typeof(FeeReasonPatch));
    internal static string? FeeReason(DataUser user) => Ask.First(_whyNoFee, ask => ask(user), "");

    /// <summary>A full-time bid before automatic replies. In a reply to your price the bid is Offer.CounterOffer. May run on the game's day thread.</summary>
    public static event Action<PendingOffer>? BidReceived
    {
        add { WatchBids(); _received += value; }
        remove => _received -= value;
    }
    private static Action<PendingOffer>? _received;

    /// <summary>A new loan bid for one of your players, before automatic replies. May run on the game's day thread.</summary>
    public static event Action<PendingOffer>? LoanBidReceived
    {
        add { WatchBids(); _loanReceived += value; }
        remove => _loanReceived -= value;
    }
    private static Action<PendingOffer>? _loanReceived;

    /// <summary>A club has answered your bid, for a transfer or a loan, and its email is in the inbox. After a refusal the offer is no longer active. May run on the game's day thread.</summary>
    public static event Action<PendingOffer>? BidAnswered
    {
        add { Plugin.Need(Mark("answers to your bids"), typeof(BidAnsweredPatch)); _answered += value; }
        remove => _answered -= value;
    }
    private static Action<PendingOffer>? _answered;
    public static bool CanWatchAnswers => Plugin.IsAttached(typeof(BidAnsweredPatch));

    internal static void Answered(ContractOffer offer)
    {
        if (_answered != null && Pending.FirstOrDefault(o => o.Kind is OfferKind.BidAgreed or OfferKind.Haggling && o.Offer.Id == offer.Id) is { } answer) _answered(answer);
    }

    /// <summary>
    /// A club is about to answer the price you asked for one of your people. Return true if you have answered in its place, and the game then does nothing
    /// with the offer. The first true counts. May run on the game's day thread. <c>Negotiations.AlwaysAccepted</c> wins.
    /// </summary>
    public static event Func<ContractOffer, bool>? AnsweringPrice
    {
        add { Plugin.Need(Mark("answers to the price you ask"), typeof(PriceAnswerPatch)); _answersPrice += value; }
        remove => _answersPrice -= value;
    }
    private static Func<ContractOffer, bool>? _answersPrice;

    /// <summary>True if the game could be changed for <see cref="AnsweringPrice"/>. Check after subscribing.</summary>
    public static bool CanAnswerPrice => Plugin.IsAttached(typeof(PriceAnswerPatch));
    internal static bool AnswersPrice(ContractOffer offer) => Ask.Any(_answersPrice, offer);

    /// <summary>Return true to keep a computer club from buying with a fee, from you or from another club. Only decide: it is asked often, also on the game's day thread.</summary>
    public static event Func<DataTeam, bool>? MayNotBuy
    {
        add { Plugin.Need(Mark("clubs that can't buy"), typeof(StoppedBuyerPatch), typeof(IncomingBidPatch)); _mayNotBuy += value; }
        remove => _mayNotBuy -= value;
    }
    private static Func<DataTeam, bool>? _mayNotBuy;
    internal static bool IsStopped(DataTeam buyer) => Ask.Any(_mayNotBuy, buyer);

    /// <summary>True while rules answer the inbox, so nothing that is sent now comes from the player.</summary>
    internal static bool IsSettling { get; private set; }

    private static void WatchBids() => Plugin.Need(Mark("incoming transfer bids"), typeof(IncomingBidPatch), typeof(CounterBidPatch));
    public static bool CanWatchBids => Plugin.IsAttached(typeof(IncomingBidPatch)) && Plugin.IsAttached(typeof(CounterBidPatch));
    internal static bool Closed(DataPlayer player) => Ask.Any(_closed, player);

    internal static void Received(ContractOffer offer)
    {
        var tell = offer.TypeContract == TypeContract.LOAN ? _loanReceived : _received;
        if (tell != null && Pending.FirstOrDefault(o => o.Kind == OfferKind.BidForYours && o.Offer.Id == offer.Id) is { } bid) tell(bid);
    }

    /// <summary>Adds a rule. The first rule that does not return Leave decides.</summary>
    public static void Register(string modId, Func<PendingOffer, OfferReply> rule) => Registered.Add(modId, rule);

    /// <summary>Every offer still waiting for an answer.</summary>
    public static IEnumerable<PendingOffer> Pending => DataEmails.Emails.Snapshot().Select(PendingOffer.In).Where(o => o != null)!;

    internal static bool HasReply(DataEmail email) => PendingOffer.In(email) is { } offer && Decide(offer).Reply.Kind != OfferReply.Kinds.Leave;

    /// <summary>An answer the offer doesn't allow counts as none, so the player gets to decide.</summary>
    private static (OfferReply Reply, string Mod) Decide(PendingOffer offer)
    {
        var (reply, mod) = Registered.First(rule => rule(offer), OfferReply.Leave);
        var allowed = reply.Kind switch
        {
            OfferReply.Kinds.Accept => offer.CanAccept,
            OfferReply.Kinds.Ask => offer.Kind == OfferKind.BidForYours,
            _ => true,
        };
        return (allowed ? reply : OfferReply.Leave, mod);
    }

    internal static void Settle()
    {
        IsSettling = true;
        try { SettleAll(); }
        finally { IsSettling = false; }
    }

    private static void SettleAll()
    {
        foreach (var email in DataEmails.Emails.Snapshot())
        {
            // Read again each time: closing one deal can end others.
            if (PendingOffer.In(email) is not { } offer) continue;
            var (reply, mod) = Decide(offer);
            switch (reply.Kind)
            {
                case OfferReply.Kinds.Leave: continue;
                case OfferReply.Kinds.Decline: email.Content.Actions.Cancel(); break;
                case OfferReply.Kinds.Accept:
                    ContractEngine.Instance.AddToTransfer(offer.Offer);
                    DataEmails.Deactivate(email);
                    break;
                case OfferReply.Kinds.Ask:
                    DataEmails.Deactivate(email);
                    ContractEngine.Instance.SendUserCounterTransferOfferAsSeller(offer.Offer, reply.Price, offer.Offer.TransferDate, offer.Offer.TypeContract, offer.IsLoan ? offer.Offer.GetLoanDurationMonths() : 0);
                    break;
            }
            var name = Skips.NameOf(offer.Person);
            var deal = offer.Kind == OfferKind.BidForYours ? T($"${offer.Price:N0} for {name}") : T($"deal with {name}");
            Skips.Note(mod, reply.Kind switch { OfferReply.Kinds.Ask => T($"Asked ${reply.Price:N0}: {deal}"), OfferReply.Kinds.Accept => T($"Accepted: {deal}"), _ => T($"Declined: {deal}") });
        }
    }
}

// CreateOffer skips this check for a seller. For a buyer it asks for the words immediately after the check.
[HarmonyPatch(typeof(TransferOfferPopup), nameof(TransferOfferPopup.ResolveSendBlock))]
internal static class FeeBlockPatch
{
    internal const TransferOfferPopup.SendBlock Budget = (TransferOfferPopup.SendBlock)9;
    [ThreadStatic] internal static string? Reason;

    private static void Postfix(DataUser user, int fee, ref TransferOfferPopup.SendBlock __result)
    {
        Reason = null; // A real budget refusal must keep its own words.
        if (__result != 0 || fee <= 0 || user == null || !Offers.CanStopFees || !GameEvents.IsCareerOpen) return;
        if (Offers.FeeReason(user) is not { Length: > 0 } why) return;
        Reason = why;
        __result = Budget;
    }
}

[HarmonyPatch(typeof(TransferOfferPopup), nameof(TransferOfferPopup.DescribeSendBlock))]
internal static class FeeReasonPatch
{
    private static void Postfix(TransferOfferPopup.SendBlock block, ref string __result)
    {
        if (block == FeeBlockPatch.Budget && FeeBlockPatch.Reason is { } why) __result = why;
        FeeBlockPatch.Reason = null;
    }
}

[HarmonyPatch(typeof(ContractEngine), nameof(ContractEngine.CreateAIOfferToUserPlayer))]
internal static class IncomingBidPatch
{
    private static bool Prefix(DataTeam buyerTeam, DataPlayer player, int fee, TypeContract type, out int __state)
    {
        __state = -1;
        try
        {
            if (!GameEvents.IsCareerOpen) return true;
            if (Offers.Closed(player) || fee > 0 && Offers.IsStopped(buyerTeam)) return false;
            if (type is TypeContract.FULLTIME or TypeContract.LOAN) __state = DataOffers.TransferOffers.Count;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check competing bids: {e}"); }
        return true;
    }

    private static void Postfix(DataPlayer player, DataTeam buyerTeam, int __state)
    {
        if (__state < 0) return;
        try
        {
            var offers = DataOffers.TransferOffers;
            if (offers.Count > __state && offers[__state] is { _isActiveNegolations: true } bid && bid.UserId == player.Id && bid.TeamInput == buyerTeam.Id)
                Offers.Received(bid);
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not read an incoming bid: {e}"); }
    }
}

/// <summary>Every pass in which a computer club buys asks this before any money moves.</summary>
[HarmonyPatch(typeof(AiMarketRules), nameof(AiMarketRules.SilentAINegotiation))]
internal static class StoppedBuyerPatch
{
    private static void Postfix(DataTeam buyingTeam, DataTeam? sellingTeam, int offerFee, ref bool __result)
    {
        try { if (__result && offerFee > 0 && sellingTeam != null && buyingTeam != null && GameEvents.IsCareerOpen && Offers.IsStopped(buyingTeam)) __result = false; }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check whether a club may buy: {e}"); }
    }
}

/// <summary>After OfferReplyPatch, which knows whether the offer is accepted anyway. The game goes through its offers by number, so a new one may join them here.</summary>
[HarmonyPatch(typeof(OfferResponseEngine), nameof(OfferResponseEngine.CreateAIResponseToUserCounterEmail))]
internal static class PriceAnswerPatch
{
    private static bool Prefix(ContractOffer contractOffer)
    {
        try { return !GameEvents.IsCareerOpen || contractOffer == null || Negotiations.IsAccepting || !Offers.AnswersPrice(contractOffer); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not answer the price you asked: {e}"); return true; }
    }
}

[HarmonyPatch(typeof(OfferResponseEngine), nameof(OfferResponseEngine.CreateSigningTransferEmail))]
internal static class BidAnsweredPatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(ContractOffer contractOffer)
    {
        try { if (GameEvents.IsCareerOpen && contractOffer != null) Offers.Answered(contractOffer); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not read a club's answer: {e}"); }
    }
}

[HarmonyPatch(typeof(OfferResponseEngine), nameof(OfferResponseEngine.CreateAIResponseToUserCounterEmail))]
internal static class CounterBidPatch
{
    private static void Postfix(ContractOffer contractOffer)
    {
        try
        {
            if (GameEvents.IsCareerOpen && !Negotiations.IsAccepting
                && contractOffer is { TypeContract: TypeContract.FULLTIME, _isActiveNegolations: true, CounterOffer: > 0 })
                Offers.Received(contractOffer);
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not read a counter-offer: {e}"); }
    }
}
