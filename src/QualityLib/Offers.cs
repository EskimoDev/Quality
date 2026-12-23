using System;
using System.Collections.Generic;
using System.Linq;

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
