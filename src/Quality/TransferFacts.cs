using System;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using static Quality.LoanWatch;

namespace Quality;

/// <summary>One transfer. The same negotiation can also be in the mail and the list of agreed moves.</summary>
internal sealed class TransferDeal
{
    internal readonly DataUser Person;
    internal readonly DataTeam? From, To;
    internal readonly ContractOffer? Offer;
    internal readonly PendingOffer? Reply;
    internal readonly bool Selling, Academy, Agreed, Terms, Loan, Listed, Lent;
    internal readonly DateTime? Day, Until, ListedOn, Asked;
    internal readonly int? Fee;

    internal TransferDeal(ContractOffer offer, bool agreed, bool terms, PendingOffer? reply, string? academy)
    {
        (Offer, Agreed, Terms, Reply, Person) = (offer, agreed, terms, reply, offer.User);
        Selling = DataTeam.IsOwnedByUser(offer.TeamOutput ?? "");
        From = Club(offer.TeamOutput);
        To = Club(MemberContract.ResolveDestinationTeamId(offer));
        Academy = academy != null && (Selling ? offer.TeamOutput == academy || !agreed && Person.TeamId == academy : To?.Id == academy || offer.ToAcademy);
        Loan = offer.TypeContract == TypeContract.LOAN;
        Fee = Asking ? offer.CounterOffer : Selling || !offer._isActiveNegolations ? offer.TransferPrice : PaymentPlans.OfferedIn(offer);
        if (agreed)
        {
            if (offer.TransferDate.Year > 1) Day = DateOf(offer.TransferDate);
            if (Loan && Day != null) Until = DateOf(offer.GetLoanEndDate());
        }
        else if (Asking && offer.CounterOfferDate.Year > 1) Day = DateOf(offer.CounterOfferDate).AddDays(Deal.DaysAPriceStands);
        else if (reply == null && offer.CheckDate.Year > 1) Day = DateOf(offer.CheckDate);
    }

    internal TransferDeal(DataUser person, bool academy, DateTime? end, bool listed = false, bool lent = false)
    {
        (Person, Academy, Day, Selling) = (person, academy, end, true);
        From = Club(person.TeamId);
        Listed = listed;
        Lent = lent;
        if (listed)
        {
            Loan = DataOffers.IsPricelistLoanListing(person.Id);
            Fee = TransferListMemberRow.GetDisplayPrice(person);
            if (DataOffers.PricelistAddedDates.TryGetValue(person.Id, out var since) && since.Year > 1) ListedOn = DateOf(since);
            if (DataOffers.PricelistLastSuitorDate.TryGetValue(person.Id, out var last) && last.Year > 1) Asked = DateOf(last);
        }
        else if (person.Contract.TypeContract == TypeContract.LOAN)
        {
            Loan = true;
            Until = end;
            To = Club(person.Contract.LoanParentTeamId);
        }
    }

    private static DataTeam? Club(string? id) => string.IsNullOrEmpty(id) ? null : DataTeams.Get(id);
    internal string Id => Offer?.Id ?? $"End {Person.Id}";
    internal string Name => LinkFormatter.DisplayName(Person);
    internal DataPlayer? Player => Person.TryCast<DataPlayer>();
    internal string Role => Player is { } p ? PlayerCareer.RoleOf(p) : new Contracts.Ending(Person, Academy, 0).Role;
    internal DataTeam? Other => Selling ? To : From;
    internal string ClubName => Other?.Name ?? T("No club");
    internal bool Finished => Agreed && !Offer!._isActiveNegolations;
    private bool Asking => !Terms && !Selling && Reply?.Kind == OfferKind.Haggling && Offer!.CounterOffer > 0;
    internal string Amount => Fee is > 0 and var fee ? Deal.Money(fee) : "-";
    internal string Date => Day is { } day ? T($"{day:d MMM yyyy}") : "-";
    /// <summary>Talks with one's own player about a new contract. Both clubs are the same then.</summary>
    internal bool Renewal => Offer is { } offer && MemberContract.DealMovesNobody(offer);
    internal string Move => Renewal ? T("Renewal") : Loan ? Selling ? T("Loan out") : T("Loan in")
        : Finished ? Selling ? T("Left") : T("Joined") : Selling ? T("Leaves") : T("Joins");

    internal string State
    {
        get
        {
            if (Offer == null) return Loan ? T("Loan ends") : T("Contract ends");
            if (Agreed)
            {
                if (!Finished && Offer.IsPendingContractNegotiation) return T("Needs terms");
                return Until is { } end ? T($"{Date}, until {end:d MMM yyyy}") : Date;
            }
            if (Reply == null)
            {
                var what = Terms ? T("Wage talks") : Selling ? T("You countered") : T("You bid");
                return Day is { } day && day >= Home.Today.Date ? T($"{what}, reply {day:d MMM}") : what;
            }
            if (Asking) return Day is { } until ? T($"They ask, until {until:d MMM}") : T("They ask");
            return Reply.Kind switch
            {
                OfferKind.BidForYours => T("They bid"),
                OfferKind.TermsAgreed => T("Terms agreed"),
                OfferKind.BidAgreed => T("Bid accepted"),
                _ => Terms ? T("Wage talks") : T("Counteroffer"),
            };
        }
    }

    // Only for rows on screen. These are the same tests as in TransferRow.Init.
    internal string Hold()
    {
        if (!Agreed || Finished || Offer is not { } offer) return "";
        var talks = TransferRow.ShowsNegotiationLabel(offer, Selling, true);
        if (Known(() => TransferRow.HeldByTournamentUntil(offer)) is { } end && TransferRow.ShouldShowTournamentLock(offer, new(end), true, talks))
            return T($"Locked until the tournament ends on {DateOf(end):d MMM yyyy}");
        if (Known(() => DataTournaments.MajorSquadFreezeMajorStart) is { } major && From != null && TransferRow.ShouldShowMajorFreezeLock(offer, true, talks, false, new(major),
                MarketBook.MayLeaveBeforeMajor(From, offer) == MarketVerdict.PreMajorFreeze))
            return T($"Squad frozen for the Major on {DateOf(major):d MMM yyyy}");
        return TransferRow.ShouldShowCoreHoldLock(offer, true, talks, false) ? T("Locked to keep the core together") : "";
    }

    /// <summary>
    /// A day of the game, or null. The engine hands over the day itself in place of a Nullable, so its HasValue and Value read the wrong bytes.
    /// Without a day it hands over nothing at all, and the interop fails on that.
    /// </summary>
    private static Il2CppSystem.DateTime? Known(Func<Il2CppSystem.Nullable<Il2CppSystem.DateTime>> read)
    {
        const long kind = 0x3FFFFFFFFFFFFFFF; // The two highest bits aren't part of the time.
        try { return new(Marshal.ReadInt64(IL2CPP.il2cpp_object_unbox(read().Pointer)) & kind); }
        catch (NullReferenceException) { return null; }
    }

    internal void Profile()
    {
        if (Player is { } player) GamePages.OpenPlayer(player);
        else if (Person.TryCast<DataStaff>() is { } staff) GamePages.OpenStaff(staff);
    }

    // Open the form, never press Confirm. For agreed terms Confirm can actually sign the player.
    internal void Open()
    {
        if (Reply?.Email is not { IsActive: true } email) return;
        if (email.Content.Actions?.GetConfirmState() is { Visible: true, Interactable: true } && !Agreed)
        {
            if (email.Content.TryCast<TransferOfferContent>() is { } bid)
            {
                if (Reply.Kind == OfferKind.BidAgreed) PopupCreator.Instance.ShowOfferAfterTransfer(bid);
                else PopupCreator.Instance.ShowOfferForEditTransfer(bid);
                return;
            }
            if (Reply.Kind == OfferKind.Haggling && email.Content.TryCast<ContractOfferContent>() is { } terms)
            {
                PopupCreator.Instance.EditContractOffer(terms);
                return;
            }
        }
        Emails.Open(email);
    }
}

/// <summary>Read on opening Transfers. Keep the history separate from live offers and from the next contract ends.</summary>
internal sealed class TransferFacts
{
    internal readonly List<TransferDeal> Open = new(), History = new(), Next = new();
    internal readonly long Budget, Promised, WageBudget, Wages, Spent, Earned;
    internal readonly DataTeam Team = GlobalValues.DataTeam;

    internal TransferFacts(long? promised = null)
    {
        var academy = Team.GetAcademyTeam();
        var seen = new HashSet<string>();
        var signed = new HashSet<string>();
        // World transfers has already read the agreed moves in batches. Only the money is needed here.
        if (promised.HasValue) Promised = promised.Value;
        else
        {
            var replies = Offers.Pending.DistinctBy(p => p.Offer.Id).ToDictionary(p => p.Offer.Id);
            foreach (var offer in DataOffers.ContractTransfers.Snapshot())
            {
                if (!Mine(offer) || offer.User == null) continue;
                if (offer._isActiveNegolations) signed.Add(offer.UserId);
                if (MemberContract.DealMovesNobody(offer) || offer.Departure != DepartureReason.None) continue;
                var row = new TransferDeal(offer, true, false, replies.GetValueOrDefault(offer.Id), academy?.Id);
                seen.Add(row.Id);
                History.Add(row);
                if (!row.Finished)
                {
                    Next.Add(row);
                    if (!row.Selling) Promised += Math.Max(0, offer.TransferPrice);
                    if (row.Reply != null) Open.Add(row);
                }
            }
            foreach (var reply in replies.Values) Add(reply.Offer, reply.Email.Content.TryCast<ContractOfferContent>() != null, reply);
            foreach (var offer in DataOffers.ContractOffers.Snapshot()) Add(offer, true, null);
            foreach (var offer in DataOffers.TransferOffers.Snapshot()) Add(offer, false, null);
        }

        var today = Home.Today.Date;
        var since = today.AddMonths(-12);
        foreach (var team in new[] { Team, academy })
        {
            if (team == null) continue;
            Wages += SkipDeals.Wages(team);
            if (!promised.HasValue)
                foreach (var person in team.GetAllMembers().Snapshot())
                    if (person.Contract is { IsContract: true } contract && !signed.Contains(person.Id) && DateOf(contract.EndDate) >= today && DateOf(contract.EndDate) <= today.AddYears(1))
                        Next.Add(new(person, team.Id != Team.Id, DateOf(contract.EndDate)));
            if (DataFinances.LedgerOfUserSquad(team) is not { } ledger) continue;
            Budget += ledger.TransferBudget;
            WageBudget += ledger.WageBudget;
            foreach (var entry in ledger.Transactions.Snapshot())
            {
                if (entry.TypeTransaction is not (FinanceType.TRANSFER or FinanceType.LOAN)) continue; // Money for the academy isn't a transfer: the club pays it to itself.
                var date = DateOf(entry.Date);
                if (date <= since || date > today) continue;
                if (entry.Amount < 0) Spent -= entry.Amount;
                else Earned += entry.Amount;
            }
        }

        static bool Mine(ContractOffer offer) => DataTeam.IsOwnedByUser(offer.TeamInput ?? "") || DataTeam.IsOwnedByUser(offer.TeamOutput ?? "");
        void Add(ContractOffer offer, bool terms, PendingOffer? reply)
        {
            if (reply == null && (!offer._isActiveNegolations || terms && !DataTeam.IsOwnedByUser(offer.TeamInput ?? ""))) return;
            if (!Mine(offer) || !seen.Add(offer.Id) || offer.User == null) return;
            if (reply == null && MemberContract.DealMovesNobody(offer)) return;
            Open.Add(new(offer, false, terms, reply, academy?.Id));
        }
    }
}
