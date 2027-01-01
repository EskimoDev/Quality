using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;

namespace Quality;

/// <summary>Both directions use the game's own offers. Nobody pays until the game moves the player.</summary>
internal static partial class PlusClauses
{
    private static bool _attached, _restoring;
    private static string? _stop;

    internal static void Attach()
    {
        // The weekly search for a buyer below bids the same way, so it stays out too.
        Offers.ClosedToBids += player => !_restoring && (Current(player)?.Bid != null || PersonCharacter.IsPromisedElsewhere(player.Id));
        Offers.BidReceived += TheirBid;
        Negotiations.MeetsPrice += MeetsPrice;
        Negotiations.PriceAgreed += offer => PlusContracts.Run(() =>
        {
            if (IsOn && DataTeam.IsOwnedByUser(offer.TeamInput))
                PlusContracts.Uses.Add(new(GlobalValues.TeamId, PlusContracts.ClubOf(offer.TeamOutput), offer.UserId, Today));
        });
        _attached = Negotiations.CanBindPrice && Offers.CanWatchBids;

        MarketValue.Beside += player => Price(player) is { } price ? $"{T("Release clause")}\n{T($"${StaticEngine.FormatNumber(price)}")}" : null;
        GameEvents.CareerOpened += () => _stop = null;
        Switch.SettingChanged += (_, _) =>
        {
            if (!Switch.Value) PlusContracts.RestBids();
            GamePages.Refresh();
        };
        DayAdvance.After(Plugin.Id, () => { if (IsOn) PlusContracts.Run(DayDone); });
        DayAdvance.Before(Plugin.Id, day =>
        {
            // Renewals sent together from the squad page don't use ContractPage.Send.
            if (IsOn) PlusContracts.Run(HoldRenewals);
            var id = _stop;
            _stop = null;
            if (id == null || !IsOn || !Skips.IsSkipping || DataPlayers.Get(id) is not { } player) return;
            day.Stop();
            Messages.Show(T($"Skip stopped. A club met {player.Nick}'s release clause. You have 7 days to offer a new contract."), 20f,
                T("Open page"), () => AgreedPage.Show(player));
        });
    }

    private static bool MeetsPrice(ContractOffer offer) =>
        IsOn && offer.TypeContract == TypeContract.FULLTIME && DataTeam.IsOwnedByUser(offer.TeamInput)
        && offer.User?.TryCast<DataPlayer>() is { } player && player.TeamId == offer.TeamOutput && !DataTeam.IsOwnedByUser(player.TeamId)
        && Ready(player, GlobalValues.TeamId) is { } terms && offer.TransferPrice >= terms.Clause.Amount
        && PaymentPlans.PlanOf(offer) == null; // A clause is paid at once. With a plan the offer holds what the plan is worth now, not what is paid.

    // Both the weekly search and the game's own bids end here, after the game has written the email.
    private static void TheirBid(PendingOffer pending)
    {
        if (_restoring || !IsOn || !pending.Email.IsActive) return;
        PlusContracts.Run(() =>
        {
            var offer = pending.Offer;
            // In a reply TransferPrice is what we asked for.
            var price = offer.CounterOffer > 0 ? offer.CounterOffer : pending.Price;
            if (pending.To is not { } buyer || pending.Person.TryCast<DataPlayer>() is not { } player || player.TeamId != offer.TeamOutput
                || Ready(player, buyer.Id) is not { } terms || price < terms.Clause.Amount || WhyNotBuy(buyer, player, price) != null) return;
            var place = PlusCharacter.PlaceAt(player, buyer);
            var wage = Math.Max(offer.Salary, player.ComputeWage(buyer.Id, false));
            var bid = new Bid(offer.Id, buyer.Id, price, wage, offer.DurationMonth, place, Today.AddDays(PlusNumbers.AnswerDays));
            if (!bid.Valid || !PlusContracts.Once(terms, "bid-" + offer.Id)) return;
            var body = T($"{Emails.Link(buyer)} met the release clause for {Emails.Link(player)} with a bid of ${price:N0}. You cannot decline the fee.")
                + "\n\n" + T($"Offer a new contract on the player's page before {bid.Until:d MMMM yyyy}. Without an offer they go.") + " " + (PlusCharacter.Asks(player) is { Roots: not 0 } ? T($"The other club offers ${bid.Wage:N0} a month ({PlusPlaces.NameOf(bid.Place)}).") : Match(bid));
            // Close the club talks before the inbox or an automatic answer gets a turn. Leave the normal letter and its player link.
            ContractEngine.Instance.DeactivatedOffer(offer);
            if (offer._isActiveNegolations) return;
            DataEmailBuilder.WithBodyBeforeContent(pending.Email, body);
            DataEmails.Deactivate(pending.Email);
            terms.Bid = bid;
            PlusContracts.Uses.Add(new(buyer.Id, PlusContracts.ClubOf(player.TeamId), player.Id, Today));
            _stop = player.Id;
        });
    }

    private static string Match(Bid bid) => T($"The other club offers ${bid.Wage:N0} a month ({PlusPlaces.NameOf(bid.Place)}). Match the wage and place to keep the player.");

    /// <summary>The email a bid came with, or null if the player deleted it.</summary>
    internal static DataEmail? LetterFor(Bid bid) => DataEmails.Emails.Snapshot().LastOrDefault(e =>
        e?.Content?.TryCast<TransferOfferContent>() is { } content && (content._contractId == bid.Id || content.ContractData?.Id == bid.Id));

    internal static string? Advice(DataPlayer player) => Current(player)?.Bid is { } bid ? Match(bid) : null;

    internal static void Sent(ContractOffer sent, PlusContracts.Terms terms, string? last) => PlusContracts.Run(() =>
    {
        // Send has already checked the wage, length, destination and the game's restrictions. Keep only the latest answer.
        if (IsOn && sent.TypeContract == TypeContract.FULLTIME && DataPlayers.Get(sent.UserId) is { } player && DataTeam.IsOwnedByUser(player.TeamId)
            && Current(player)?.Bid is { } bid && Today < bid.Until)
        {
            if (Hold(sent, terms.Copy()) is not { } answer) { PlusContracts.Offered(sent, terms, last); return; }
            bid.Answer = answer;
            Messages.Show(T($"{player.Nick} will compare the two offers on {bid.Until:d MMMM yyyy}."));
        }
        else
        {
            PlusContracts.Offered(sent, terms, last);
            if (last == null) RivalBids.Sent(sent, terms);
        }
    });

    internal static Renewal? Hold(ContractOffer sent, PlusContracts.Terms terms)
    {
        ContractEngine.Instance.DeactivatedOffer(sent);
        return sent._isActiveNegolations ? null : new(sent.Id, sent.Salary, sent.DurationMonth, terms);
    }

    private static void HoldRenewals()
    {
        if (DataOffers.ContractOffers.Count == 0) return;
        foreach (var (person, terms) in PlusContracts.InUse())
        {
            if (terms.Bid == null) continue;
            var sent = DataOffers.ContractOffers.Snapshot().LastOrDefault(o => o.UserId == person.Id && o._isActiveNegolations
                && o.TypeContract == TypeContract.FULLTIME && o.TransferPrice == 0 && MemberContract.ResolveDestinationTeamId(o) == person.TeamId);
            if (sent != null) Sent(sent, PlusContracts.OpenTerms(sent) ?? new() { Academy = sent.ToAcademy }, null);
        }
    }

    private static void DayDone()
    {
        PlusContracts.Uses.RemoveAll(u => u.Day.AddMonths(PlusNumbers.RetryMonths) <= Today);
        foreach (var (person, terms) in PlusContracts.InUse())
        {
            if (!Has(terms) || person.TryCast<DataPlayer>() is not { } player || !DataTeam.IsOwnedByUser(player.TeamId)) continue;
            if (terms.Bid is { } bid)
            {
                if (Today >= bid.Until) Decide(player, terms, bid);
            }
            else if (Today.DayOfWeek == DayOfWeek.Monday && terms.UsableFrom <= Today) LookForBuyer(player, terms.Clause.Amount);
        }
        if (Today.DayOfWeek == DayOfWeek.Monday) UseEachOthers();
    }

    /// <summary>The first thing that keeps this club from buying, or null.</summary>
    internal static NoSale? WhyNotBuy(DataTeam buyer, DataPlayer player, int fee)
    {
        if (DataTeam.IsOwnedByUser(buyer) || buyer.IsAcademy) return NoSale.Now;
        if (fee > buyer.TransferBudget * PlusNumbers.BudgetShare || ClubPlans.IsStopped(buyer)) return NoSale.Money;
        if (AiMarketRules.CommittedSquadSize(buyer, 1) > AiMarketRules.MaxFullSquadSize) return NoSale.Squad;
        if (string.IsNullOrEmpty(player.TeamId)) return AiMarketRules.MayAiSignFreeAgent(player, buyer) ? null : NoSale.Now;
        var seller = DataTeams.Get(player.TeamId);
        var may = seller != null && MarketBook.MayAiMarketTouch(buyer) == MarketVerdict.Allowed
            && MarketBook.MayAcquire(player) == MarketVerdict.Allowed && MarketBook.MayBuyBack(buyer, player) == MarketVerdict.Allowed
            && MarketBook.MayJoinAcademy(player, buyer) == MarketVerdict.Allowed && MarketBook.MayJoinByGender(player, buyer) == MarketVerdict.Allowed
            && MarketBook.MayAddAfterTitle(buyer) == MarketVerdict.Allowed && MarketBook.MayLoseAfterTitle(seller) == MarketVerdict.Allowed
            && MarketBook.MayLeaveBeforeMajor(seller, null) == MarketVerdict.Allowed && MarketBook.MayTakeCoreManBeforeBigEvent(seller, player) == MarketVerdict.Allowed
            && MarketBook.MayLoseRiflerCover(seller, player) == MarketVerdict.Allowed;
        return may ? null : NoSale.Now;
    }

    internal static bool ClubsTrade => !ContractEngine.AITransfersDisabled && MarketBook.MayAiClubsTrade() == MarketVerdict.Allowed;

    internal static List<DataTeam> Clubs() => DataTeams.List.Cast<Il2CppSystem.Collections.Generic.List<DataTeam>>().Snapshot();

    /// <summary>Whether any club may come for this player today, at a price that isn't foolish.</summary>
    internal static bool MayGo(DataPlayer player, int price) =>
        price <= player.TransferCost * PlusNumbers.MondayLimit && Available(player) && !DataOffers.HasActiveNegotiations(player)
        && MarketBook.MayDealWhilePlaying(player.TeamId) == MarketVerdict.Allowed && MarketBook.MayAiBidThisMonth(player) == MarketVerdict.Allowed
        && MarketBook.MayAiApproachManagersManYet(player) == MarketVerdict.Allowed && MarketBook.MayAiMarketTouch(DataTeams.Get(player.TeamId)) == MarketVerdict.Allowed;

    /// <summary>Whether this club can and wants to pay the price on a Monday, and is good enough for the player.</summary>
    internal static bool Wants(DataTeam buyer, DataPlayer player, int price) =>
        CanUse(buyer.Id, player) && WhyNotBuy(buyer, player, price) == null && !DataOffers.IsTeamInAISigningCooldown(buyer.Id)
        && MarketBook.MayDealWhilePlaying(buyer.Id) == MarketVerdict.Allowed && AiMarketTiers.IsSameRoleUpgrade(buyer, player)
        && MarketBook.MayApproachAfterMove(player, buyer) == MarketVerdict.Allowed
        && CaliberGate.BuyerMeetsPlayerCaliber(buyer, player) && buyer.ERS >= PlayerPersonalWillingnessCalculator.GetStepDownErsFloor(player, PlusNumbers.BuyerShare)
        && !DataOffers.BanTeams.Snapshot().Any(b => b.EntityId == buyer.Id && LoanWatch.DateOf(b.DateEnd) > Today);

    private static void LookForBuyer(DataPlayer player, int price)
    {
        if (!ClubsTrade || !MayGo(player, price)) return;
        foreach (var buyer in Clubs().Where(t => t.TransferBudget * PlusNumbers.BudgetShare >= price).OrderByDescending(t => t.ERS))
        {
            if (!Wants(buyer, player, price)) continue;
            ContractEngine.Instance.CreateAIOfferToUserPlayer(buyer, player, price, TransferMarketMath.GetAIContractDuration(player),
                TypeContract.FULLTIME, 0, default, BuyerUrgency.Medium, player.ComputeWage(buyer.Id, false));
            if (Current(player)?.Bid != null)
            {
                AiMarketRules.MarkPlayerMonthlyOffer(player);
                AiMarketRules.RecordAITeamSigningCooldown(buyer);
            }
            break;
        }
    }

    private static void Decide(DataPlayer player, PlusContracts.Terms terms, Bid bid)
    {
        terms.Bid = null;
        if (!PlusContracts.Once(terms, "decision-" + bid.Id)) return;
        var buyer = DataTeams.Get(bid.Buyer);
        var answer = bid.Answer;
        if (Today > bid.Until || buyer == null || !Available(player) || WhyNotBuy(buyer, player, bid.Fee) != null || DataOffers.HasActiveNegotiations(player))
        {
            Cancelled();
            return;
        }
        var stays = answer != null && PlusCharacter.Stays(player, answer, bid);
        if (stays)
        {
            // Keep the game's destination and date when the old offer is still in its history.
            var offer = Original(player, answer!) ?? new ContractOffer(GlobalValues.CurrentDate, answer!.Months, player, player.TeamId, answer.Wage, 0, TypeContract.FULLTIME, 0);
            if (MarketBook.MayBook(offer) != MarketVerdict.Allowed) { Cancelled(); return; }
            PlusContracts.Offered(offer, answer!.Terms, null);
            ContractEngine.Instance.AddToTransfer(offer);
            if (!DataOffers.ContractTransfers.Contains(offer)) { Cancelled(); return; }
            PlusContracts.Once(terms, "kept-" + offer.Id);
        }
        else if (PlusSale.Book(player, buyer, bid.Fee, bid.Wage, bid.Months) is { } sale) PersonCharacter.SoldByClause(player.Id, sale);
        else { Cancelled(); return; }
        Emails.Send(stays ? T($"{player.Nick} is staying") : T($"{player.Nick} is leaving"),
            stays ? T($"{Emails.Link(player)} chose your new contract.") : T($"{Emails.Link(player)} chose {Emails.Link(buyer)}. You get ${bid.Fee:N0} when they move."));

        void Cancelled()
        {
            var body = T($"The move of {Emails.Link(player)} can no longer go ahead. No release fee was paid.");
            if (answer != null) body += " " + (Resume(player, answer) ? T("Your contract offer is back in ordinary talks.") : T("Your contract offer has ended."));
            Emails.Send(T($"The bid for {player.Nick} is closed"), body);
        }
    }

    private static ContractOffer? Original(DataPlayer player, Renewal answer) => DataOffers.ContractOffers.Snapshot()
        .Find(o => o.Id == answer.Id && o.UserId == player.Id && o.TransferPrice == 0 && o.TeamOutput == player.TeamId
            && MemberContract.ResolveDestinationTeamId(o) == player.TeamId);

    private static bool Resume(DataPlayer player, Renewal answer)
    {
        if (DataOffers.HasActiveNegotiations(player) || DataOffers.ReturnIsUserInTransfers(player)) return false;
        var sent = Original(player, answer);
        if (sent == null)
        {
            ContractEngine.Instance.CreateContractOffer(player, TypeContract.FULLTIME, answer.Months, 0, answer.Wage, GlobalValues.CurrentDate.AddDays(1),
                0, 0, 0, 0, answer.Terms.Academy);
            sent = DataOffers.ContractOffers.Snapshot().LastOrDefault(o => o.UserId == player.Id && o._isActiveNegolations);
        }
        if (sent == null) return false;
        ReturnOffer(sent, answer);
        return true;
    }

    internal static void ReturnOffer(ContractOffer sent, Renewal answer)
    {
        sent.IsActiveNegolations = true; // The setter also invalidates the game's list of busy players.
        PlusContracts.KeepOffer(sent, answer.Terms, null);
    }

    // With the switch off, put the unanswered business back in the game's hands. A confirmed move stays in the game.
    internal static void Rest(List<(DataUser Person, PlusContracts.Terms Terms)> bids)
    {
        _stop = null;
        _restoring = true;
        try
        {
            foreach (var (person, terms) in bids)
            {
                if (terms.Bid is not { } bid) continue;
                terms.Bid = null;
                if (person.TryCast<DataPlayer>() is not { } player) continue;
                if (bid.Answer is { } answer) Resume(player, answer);
                else if (!DataOffers.HasActiveNegotiations(player) && !DataOffers.ReturnIsUserInTransfers(player) && DataTeams.Get(bid.Buyer) is { } buyer)
                    ContractEngine.Instance.CreateAIOfferToUserPlayer(buyer, player, bid.Fee, bid.Months, TypeContract.FULLTIME, 0, default, BuyerUrgency.Medium, bid.Wage);
            }
        }
        finally { _restoring = false; }
    }
}
