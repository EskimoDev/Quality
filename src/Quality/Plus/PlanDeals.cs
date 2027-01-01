using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using UnityEngine;
using static Quality.CardParts;
using static Quality.TrainingPage;

namespace Quality;

/// <summary>
/// Buying one player with a payment plan. The game's bid holds only the part up front, so the game itself checks, books and passes on that part. While
/// the club answers, the bid counts as what the plan is worth. On the player's first day the whole price goes into the same offer, for the history, the
/// letter and the news, and the payments begin. If this mod is gone by then, the player has come for the part up front.
/// </summary>
internal static partial class PaymentPlans
{
    /// <summary>What is chosen on the page for an offer, until it is sent.</summary>
    private sealed class Draft
    {
        internal OfferWindow Form = null!;
        internal Standing Standing = null!;
        internal int Percent = 50, Months; // 0 months is all at once.
        internal string Total = ""; // The digits in the field. The game's own field holds another sum while a plan is chosen.
        internal string? Put; // What this put into the game's field, or null while the field is the player's.
        internal Sums? Sending; // Set just before Send, and kept while the game asks a question.
        internal (Way Way, int Total, Choice Choice)? Picked; // The marked card, and the plan before it. The cards stay the ones for that plan.
    }

    /// <summary>What a club that wants more would take.</summary>
    private enum Way { Cash, MoreNow, Shorter, HigherTotal }

    private sealed record Card(Way Way, int Total, int Percent, int Months, int First, int Monthly, int Worth);

    private static Draft? _draft;
    private static bool _canDeal;
    private static readonly List<string> _arrived = new(); // Offers of the plans that began during the day. Only inside PlusContracts.Run.

    private static bool IsOnForDeals => _canDeal && IsOn;

    private static void AttachDeals()
    {
        Negotiations.CountsAs += CountsAs;
        Negotiations.ContractAgreed += deal => PlusContracts.Run(() => DealAgreed(deal));
        Offers.BidAnswered += answer => PlusContracts.Run(() => Answered(answer));
        OfferPages.Sent += DealSent;
        GameEvents.ContractStarted += signing => PlusContracts.Run(() => DealStarted(signing));
        GameEvents.CareerOpened += () =>
        {
            _draft = null;
            _arrived.Clear();
        };
        Switch.SettingChanged += (_, _) => GamePages.Refresh();
        _canDeal = Negotiations.CanCountAs && OfferPages.CanWatchSent;
    }

    // Which offer a plan belongs to

    private static bool IsWaiting(Plan plan) => plan is { IsCore: false, State: not PlanState.Running };
    private static bool IsOpenFor(Plan plan, string player) => plan is { IsCore: false, State: PlanState.Open } && plan.Players[0].Id == player;

    /// <summary>
    /// Once the club has agreed, each offer in the contract talks has an id of its own, and the game drops the bid. All of them carry its fee. Don't ask this
    /// about a bid: one in cash can have the same price.
    /// </summary>
    private static bool IsTalk(Plan plan, ContractOffer offer) => IsTransfer(plan, offer, plan.First);

    internal static Plan? InTalks(ContractOffer offer) => PlusContracts.Plans.Find(plan => IsTalk(plan, offer));

    private static bool IsTransfer(Plan plan, ContractOffer offer, int price) => IsOpenFor(plan, offer.UserId) && offer.TypeContract == TypeContract.FULLTIME
        && offer.TransferPrice == price && DataTeam.IsOwnedByUser(offer.TeamInput) && PlusContracts.ClubOf(offer.TeamOutput) == plan.Seller;

    /// <summary>The plan of a bid or an agreed deal that hasn't begun, or null. Not for the offers in the contract talks.</summary>
    internal static Plan? PlanOf(ContractOffer offer)
    {
        Plan? found = null;
        PlusContracts.Run(() => found = PlusContracts.Plans.Find(plan => IsWaiting(plan) && plan.Offer == offer.Id));
        return found;
    }

    /// <summary>What you offered with a bid: the whole price, also with a plan.</summary>
    internal static int OfferedIn(ContractOffer offer) => PlanOf(offer)?.Total ?? offer.TransferPrice;

    // From the bid to the first day. The handlers can run on the game's day thread.

    /// <summary>Also with the switch off, as that is only about new plans.</summary>
    private static (int Now, int Before)? CountsAs(ContractOffer offer) => PlanOf(offer) is { State: PlanState.Open } plan ? (plan.Worth, plan.LastWorth) : null;

    /// <summary>A bid went out from its page. It gets its plan, or takes the plan of the bid before with it.</summary>
    private static void DealSent(OfferWindow form, ContractOffer offer)
    {
        if (form.Offer?.Kind == OfferKind.BidForYours) return;
        var sums = _draft?.Form == form ? _draft.Sending : null;
        _draft = null;
        var isDone = sums == null;
        PlusContracts.Run(() =>
        {
            var last = PlusContracts.Plans.Find(plan => IsOpenFor(plan, offer.UserId));
            if (last != null) PlusContracts.Plans.Remove(last);
            var before = offer.PrevTransferPrice;
            if (sums == null)
            {
                // The game noted the part up front as the last price, so any sum in cash would look like a big step up.
                if (last != null && before == last.First) offer.PrevTransferPrice = last.Worth;
                return;
            }
            var plan = new Plan
            {
                Offer = offer.Id, Seller = PlusContracts.ClubOf(offer.TeamOutput), State = PlanState.Open,
                Players = new() { new() { Id = offer.UserId, Value = Math.Max(1, DataPlayers.Get(offer.UserId)?.TransferCost ?? 0) } },
                Total = sums.Total, First = sums.First, Months = sums.Months, Monthly = sums.Monthly, Worth = sums.Worth, Left = sums.Total - sums.First,
                LastWorth = before <= 0 ? 0 : last?.Worth ?? before,
            };
            isDone = offer.TransferPrice == sums.First && offer.TypeContract == TypeContract.FULLTIME && plan.Valid;
            if (isDone) PlusContracts.Plans.Add(plan);
            else Plugin.Logger.LogError($"The payment plan of {sums.Total} doesn't fit the game's bid of {offer.TransferPrice}.");
        });
        if (isDone) return;
        // Without its plan this would be a bid of the part up front.
        ContractEngine.Instance.DeactivatedOffer(offer);
        Messages.Show(T("The payment plan could not be saved, so your bid has ended. Nothing is paid."), 12f);
    }

    /// <summary>The game's letter names the part up front as your offer. While it is written the offer holds what the plan is worth.</summary>
    private static void Answered(PendingOffer pending)
    {
        if (!pending.Offer._isActiveNegolations || PlanOf(pending.Offer) is not { } plan) return;
        var words = T($"You offered {Deal.Money(plan.Total)} with a payment plan: {Words(plan.First, plan.Months, plan.Monthly)}.");
        if (pending.Kind == OfferKind.Haggling) words += " " + T("The price they name is for cash.");
        DataEmailBuilder.WithBodyBeforeContent(pending.Email, $"{pending.Email.BodyBeforeContent}\n\n{words}");
    }

    private static void DealAgreed(ContractOffer deal)
    {
        if (PlusContracts.Plans.Find(plan => IsOpenFor(plan, deal.UserId)) is not { } plan) return;
        if (IsTalk(plan, deal)) (plan.Offer, plan.State) = (deal.Id, PlanState.Agreed);
        else
        {
            PlusContracts.Plans.Remove(plan);
            Plugin.Logger.LogWarning($"A deal of {deal.TransferPrice} was agreed, not one of {plan.First} with a payment plan. The plan is dropped.");
        }
    }

    /// <summary>The game has paid the part up front, and has yet to write the letter and the news about the arrival.</summary>
    private static void DealStarted(Signing signing)
    {
        if (signing.IsLoan || PlusContracts.ClubOf(signing.To?.Id) != GlobalValues.TeamId
            || PlusContracts.Plans.Find(plan => IsWaiting(plan) && Began(plan, signing.Contract)) is not { } plan) return;
        Start(plan, signing.Contract, Today);
        _arrived.Add(plan.Offer);
    }

    private static bool Began(Plan plan, ContractOffer deal) => plan.State == PlanState.Agreed ? deal.Id == plan.Offer : IsTalk(plan, deal);

    /// <summary>
    /// The plan had begun, but an error or a crash lost that. The deal holds the whole price already, as one in cash would, so the books have to show that
    /// only the part up front was paid.
    /// </summary>
    private static bool HadBegun(Plan plan, ContractOffer deal) => IsTransfer(plan, deal, plan.Total) && IsFirstBooked(plan, LoanWatch.DateOf(deal.TransferDate));

    private static void Start(Plan plan, ContractOffer deal, DateTime day)
    {
        FullPrice(plan, deal);
        (plan.Offer, plan.State, plan.Started, plan.Seen, plan.Next, plan.Left) = (deal.Id, PlanState.Running, day, Today, PlanRules.NextDue(Today), plan.Total - plan.First);
    }

    private static void FullPrice(Plan plan, ContractOffer deal)
    {
        if (deal.TransferPrice == plan.First) deal.TransferPrice = plan.Total;
        else if (deal.TransferPrice != plan.Total) Plugin.Logger.LogError($"A transfer for {plan.Total} with a payment plan is in the history with {deal.TransferPrice}.");
    }

    /// <summary>
    /// Compares the plans that wait with the game: a deal that was agreed or began while nobody was looking, and bids and deals that are gone. Not during
    /// a day, as someone can be between two clubs then.
    /// </summary>
    private static void FollowDeals()
    {
        var waiting = PlusContracts.Plans.Where(IsWaiting).ToList();
        if (waiting.Count == 0) return;
        var (bids, talks, deals) = (DataOffers.TransferOffers.Snapshot(), DataOffers.ContractOffers.Snapshot(), DataOffers.ContractTransfers.Snapshot());
        foreach (var plan in waiting)
        {
            var id = plan.Players[0].Id;
            if (ArrivalFor(plan) is { } begun)
            {
                Start(plan, begun, LoanWatch.DateOf(begun.TransferDate));
                continue;
            }
            if (plan.State == PlanState.Open && deals.Find(deal => deal._isActiveNegolations && IsTalk(plan, deal)) is { } agreed) (plan.Offer, plan.State) = (agreed.Id, PlanState.Agreed);
            var isAlive = plan.State == PlanState.Agreed ? deals.Exists(deal => deal._isActiveNegolations && deal.Id == plan.Offer)
                : bids.Exists(bid => bid._isActiveNegolations && bid.Id == plan.Offer) || talks.Exists(talk => talk._isActiveNegolations && IsTalk(plan, talk));
            // A newer bid from the game's own window has no plan.
            if (!isAlive || plan.State == PlanState.Open && bids.Exists(bid => bid._isActiveNegolations && bid.UserId == id && bid.Id != plan.Offer && DataTeam.IsOwnedByUser(bid.TeamInput)))
                PlusContracts.Plans.Remove(plan);
        }
    }

    /// <summary>
    /// The deal the player came with, or null. The one of an open bid has no id we know. You may have bought them from the same club before, for the same
    /// sum, so nothing from before their last move to that club counts.
    /// </summary>
    private static ContractOffer? ArrivalFor(Plan plan)
    {
        var history = DataPlayers.Get(plan.Players[0].Id)?.Contract?.History.Snapshot() ?? new();
        for (var i = history.Count - 1; i >= 0; i--)
        {
            if (history[i] is not { } deal) continue;
            if (Began(plan, deal) || HadBegun(plan, deal)) return deal;
            if (plan.State == PlanState.Open && deal.TypeContract == TypeContract.FULLTIME && deal.Departure == DepartureReason.None && PlusContracts.ClubOf(deal.TeamInput) == plan.Seller) return null;
        }
        return null;
    }

    /// <summary>Before the first day the game's offer holds the part up front, and afterwards the whole price. Another number is left alone.</summary>
    private static void RepairDeals()
    {
        foreach (var plan in PlusContracts.Plans.Where(plan => !plan.IsCore))
        {
            if (plan.State == PlanState.Running)
            {
                if (DataPlayers.Get(plan.Players[0].Id)?.Contract?.History.Snapshot().Find(deal => deal?.Id == plan.Offer) is { } begun) FullPrice(plan, begun);
                continue;
            }
            var offers = plan.State == PlanState.Open ? DataOffers.TransferOffers : DataOffers.ContractTransfers;
            if (offers.Snapshot().Find(offer => offer.Id == plan.Offer) is not { } waiting || waiting.TransferPrice == plan.First) continue;
            // An answer that was cut off.
            if (waiting.TransferPrice == plan.Worth || waiting.TransferPrice == plan.Total) waiting.TransferPrice = plan.First;
            else Plugin.Logger.LogError($"A bid of {plan.First} now with a payment plan holds a price of {waiting.TransferPrice}.");
        }
    }

    /// <summary>After the day, for each plan that began during it.</summary>
    private static void TellArrived()
    {
        foreach (var offer in _arrived)
            if (PlusContracts.Plans.Find(plan => plan.Offer == offer) is { State: PlanState.Running } plan) TellBegun(plan);
        _arrived.Clear();
    }

    /// <summary>Only names the part up front as paid if it is in the books.</summary>
    private static void TellBegun(Plan plan)
    {
        if (IsFirstBooked(plan, plan.Started!.Value))
        {
            Messages.Show(T($"You paid {Deal.Money(plan.First)} now. The first of {plan.Months} payments of {Deal.Money(plan.Monthly)} is due on {plan.Next!.Value:d MMMM yyyy}."), 12f);
            return;
        }
        Plugin.Logger.LogError($"A payment plan has begun, but its part up front of {plan.First} isn't in the game's books.");
        Messages.Show(T($"Your payment plan has begun. The first of {plan.Months} payments of {Deal.Money(plan.Monthly)} is due on {plan.Next!.Value:d MMMM yyyy}."), 12f);
    }

    // The page for an offer. With the switch off none of this does anything.

    private static bool Allows(Deal deal) => !deal.IsSelling && !deal.IsLoan && IsOnForDeals && !deal.Form.Academy;

    /// <summary>The draft if a plan is chosen for this bid.</summary>
    private static Draft? Chosen(Deal deal) => _draft is { Months: > 0 } draft && draft.Form == deal.Form && Allows(deal) ? draft : null;

    private static Sums? SumsOf(Deal deal, Draft draft) =>
        Deal.ReadSum(draft.Total) is > 0 and var total ? Measure(draft.Standing, total, Math.Max(1, deal.Value ?? 1), new(draft.Percent, draft.Months)) : null;

    internal static bool IsChosen(Deal deal) => Chosen(deal) != null;

    /// <summary>Whether the page shows the box and the cards. After a pick of cash they stay until a field is changed.</summary>
    internal static bool IsShown(Deal deal) => IsChosen(deal) || _draft is { Picked: not null } draft && draft.Form == deal.Form && Allows(deal);

    /// <summary>What stands in the field for the fee if that is the total of a plan, or null.</summary>
    internal static string? TotalIn(Deal deal) => Chosen(deal)?.Total;

    /// <summary>What is paid on the first day, or null for a bid in cash.</summary>
    internal static int? FirstOf(Deal deal) => Chosen(deal) is { } draft ? SumsOf(deal, draft)?.First : null;

    /// <summary>Each time the page is drawn. A reply starts with the plan of the last bid.</summary>
    internal static void Begin(Deal deal)
    {
        if (!Allows(deal) || StandWithout(plan => IsOpenFor(plan, deal.Player.Id)) is not { } standing) return;
        if (_draft?.Form != deal.Form)
        {
            _draft = new() { Form = deal.Form };
            if (deal.Offer != null && PlanOf(deal.Offer.Offer) is { } last)
                (_draft.Months, _draft.Percent, _draft.Total) = (last.Months, (int)Math.Round(100d * last.First / last.Total), $"{last.Total}");
        }
        _draft!.Standing = standing;
    }

    /// <summary>
    /// The game's field holds what the plan is worth, so the scout and the CFO judge what the club will judge. Once no plan is chosen it gets the typed sum
    /// back. Call it often: the field takes nothing while a window of the game is over the page.
    /// </summary>
    internal static void Settle(Deal deal)
    {
        if (_draft is not { } draft || draft.Form != deal.Form || !deal.Form.Ready) return;
        if (Chosen(deal) == null)
        {
            draft.Months = 0;
            if (draft.Picked?.Way != Way.Cash || !Allows(deal)) draft.Picked = null; // Such as after a change to a loan.
            if (draft.Put == null) return;
            (draft.Put, draft.Sending) = (null, null);
            deal.Form.Fee = draft.Total;
            return;
        }
        var worth = SumsOf(deal, draft) is { } sums ? $"{sums.Worth}" : draft.Total;
        if (draft.Put == worth) return;
        (draft.Put, draft.Sending) = (worth, null);
        deal.Form.Fee = worth;
    }

    /// <summary>True if the typed fee is the total of a plan.</summary>
    internal static bool Typed(Deal deal, string digits)
    {
        if (_draft is { } open && open.Form == deal.Form) open.Picked = null;
        if (Chosen(deal) is not { } draft) return false;
        draft.Total = digits;
        Settle(deal);
        return true;
    }

    private static void Change(Deal deal, Action<Draft> change)
    {
        if (_draft is not { } draft || draft.Form != deal.Form) return;
        if (Chosen(deal) == null) draft.Total = string.Concat(deal.Form.Fee.Where(char.IsDigit));
        var wasChosen = draft.Months > 0;
        draft.Picked = null;
        change(draft);
        if (draft.Months == 0 && wasChosen) draft.Put ??= ""; // So that the typed sum goes back into the game's field.
        Settle(deal);
        GamePages.Refresh();
    }

    /// <summary>The rows on the page for an offer.</summary>
    internal static void AddRows(Deal deal, List<(string Label, Action<RectTransform, float> Draw)> fields)
    {
        if (_draft is not { } draft || draft.Form != deal.Form || !Allows(deal)) return;
        var lengths = PlanRules.Lengths.Prepend(0).ToArray();
        fields.Add((T("Pay"), (box, width) => SmallList(box, lengths.Select(n => n == 0 ? T("At once") : T($"Over {n} months")).ToArray(), Math.Max(0, Array.IndexOf(lengths, draft.Months)),
            at => Change(deal, d => d.Months = lengths[at]), 0f, 0f, width, 34f).Tooltip(T(Help)).Rect.name = "Pay over"));
        if (draft.Months == 0) return;
        var parts = Enumerable.Range(0, (PlanRules.MostPercent - PlanRules.LeastPercent) / PlanRules.PercentStep + 1).Select(i => PlanRules.LeastPercent + i * PlanRules.PercentStep).ToArray();
        fields.Add((T("Part now"), (box, width) => SmallList(box, parts.Select(n => T($"{n}% now")).ToArray(), Math.Max(0, Array.IndexOf(parts, draft.Percent)),
            at => Change(deal, d => d.Percent = parts[at]), 0f, 0f, width, 34f).Rect.name = "Pay now"));
    }

    /// <summary>Why this plan can't be sent, or null. An unknown market value is never the reason, as that would give it away.</summary>
    private static string? WhyNot(Deal deal, Draft draft) => SumsOf(deal, draft) is { } sums
        ? WhyNot(draft.Standing, sums, false, deal.Value, true, 0L, 0L)
        : Deal.ReadSum(draft.Total) is > 0 ? T($"Plans start at {Deal.Money(PlanRules.LeastTotal)}.") : T("Type a fee.");

    /// <summary>The plan the cards are for: the one the player made, also after a card was picked.</summary>
    private static (int Total, Choice Choice) OwnOf(Draft draft) =>
        draft.Picked is { } picked ? (picked.Total, picked.Choice) : (Deal.ReadSum(draft.Total) ?? 0, new(draft.Percent, draft.Months));

    /// <summary>Cash and up to three plans that are worth the price the club has named. None if your own plan is worth it already.</summary>
    private static List<Card> CardsFor(Deal deal, Draft draft)
    {
        var cards = new List<Card>();
        var (total, (percent, months)) = OwnOf(draft);
        if (deal.Price is not (> 0 and var price) || Measure(draft.Standing, total, Math.Max(1, deal.Value ?? 1), new(percent, months)) is not { } own || own.Worth >= price) return cards;
        cards.Add(new(Way.Cash, price, percent, 0, price, 0, price));
        foreach (var plan in PlanRules.Offers(total, percent, months, own.Share, price))
        {
            var way = plan.Kind switch { PlanRules.ChoiceKind.MoreNow => Way.MoreNow, PlanRules.ChoiceKind.Shorter => Way.Shorter, _ => Way.HigherTotal };
            cards.Add(new(way, plan.Total, plan.Percent, plan.Months, plan.First, plan.Monthly, plan.Worth));
        }
        return cards;
    }

    /// <summary>
    /// What all plans take a month now, and with this contract. Null if no plan is running and this contract comes with none. The plan of this contract
    /// is in <see cref="MonthlyNow"/> already, so it is taken out of "now" and never added.
    /// </summary>
    internal static (long Now, long With)? MonthlyWith(ContractOffer? offer, string player, bool isAfterTransfer)
    {
        var own = offer == null ? null : PlanOf(offer);
        var hasRunning = false;
        PlusContracts.Run(() =>
        {
            // An offer in the contract talks has an id of its own.
            own ??= PlusContracts.Plans.Find(plan => isAfterTransfer ? IsWaiting(plan) && plan.Players[0].Id == player : offer != null && IsTalk(plan, offer));
            hasRunning = PlusContracts.Plans.Exists(plan => plan.State == PlanState.Running);
        });
        if (own == null && !hasRunning) return null;
        var all = MonthlyNow();
        return (all - (own?.Monthly ?? 0), all);
    }

    /// <summary>
    /// Your own plan in a box, below it the cards, then what all plans take a month, and why it can't be sent. Each has its place, 232 high together, so
    /// nothing moves while the player types. A new bid has no cards, so there the rest comes right after the box.
    /// </summary>
    /// <param name="warning">The game's own. It is shown while there is no reason.</param>
    internal static void DrawHint(RectTransform into, Deal deal, float width, string warning)
    {
        const float box = 62f, high = 108f, gap = 6f, below = 4f, line = 18f;
        if (!IsShown(deal) || _draft is not { } draft) return;
        var isCash = draft.Months == 0;
        var (sums, why) = isCash ? (null, null) : (SumsOf(deal, draft), WhyNot(deal, draft));
        var cash = isCash ? Deal.ReadSum(draft.Total) : null;

        var tiles = new (string Label, int? Sum, string Name)[]
        {
            (T("Now"), sums?.First ?? cash, "Plan now"), (isCash ? T("Each month") : T($"Each month, {draft.Months} x"), sums?.Monthly, "Plan monthly"),
            (T("Total"), sums?.Total ?? cash, "Plan total"), (T("Worth to them"), sums?.Worth ?? cash, "Plan worth"),
        };
        var each = width / tiles.Length;
        Fill(into, Dim, 0f, 0f, width, box).Tooltip(T("Money that comes later counts less.")).Rect.name = "Plan";
        for (var i = 0; i < tiles.Length; i++)
        {
            OneLine(into, tiles[i].Label, 14f, Muted, i * each + 10f, 5f, each - 14f, 22f, least: Least);
            OneLine(into, tiles[i].Sum is { } sum ? Deal.Money(sum) : "-", 20f, White, i * each + 10f, 28f, each - 14f, 28f, bold: true, least: Least).Rect.name = tiles[i].Name;
        }

        var y = box + gap;
        if (deal.Price is > 0 and var price)
        {
            var cards = CardsFor(deal, draft);
            var wide = (width - gap * (cards.Count - 1)) / Math.Max(1, cards.Count);
            for (var i = 0; i < cards.Count; i++) DrawCard(into, deal, cards[i], draft.Picked?.Way == cards[i].Way, i * (wide + gap), y, wide, high);
            if (cards.Count == 0 && sums != null && why == null)
                OneLine(into, T($"That is at least the {Deal.Money(price)} they want in cash."), 14f, Ink, 0f, y, width, 22f, least: Least).Rect.name = "Enough";
            y += high + below;
        }
        if (why != null)
        {
            Lines(into, why, 14f, Mid, 0f, y, width, 36f).Rect.name = "Why not";
            return;
        }
        if (sums != null)
        {
            var month = draft.Standing.Monthly + sums.Monthly;
            var most = PlanRules.Limit(draft.Standing.Income ?? 0, draft.Standing.Wages);
            OneLine(into, T($"All plans a month with this one: {Deal.Money(month)}. You can pay at most {Deal.Money(most)}."), 14f, Ink, 0f, y, width, line, least: Least).Rect.name = "Plan month";
            y += line;
        }
        if (warning != "") Lines(into, warning, 14f, Mid, 0f, y, width, 34f);
    }

    /// <summary>One way to give the club what it wants. The picked one is marked like the chosen row of a table.</summary>
    private static void DrawCard(RectTransform into, Deal deal, Card card, bool isPicked, float x, float y, float width, float height)
    {
        const float pad = 8f, row = 16f, button = 30f;
        var room = width - 2f * pad;
        var box = Fill(into, Dim, x, y, width, height).Tooltip(card.Way == Way.Cash ? T("This is their price.") : T($"Worth {Deal.Money(card.Worth)} to them"));
        box.Rect.name = $"Plan {card.Way}";
        if (isPicked)
        {
            NativeUi.Fade(box.Rect, Hex(0xffe800, 0.3f)).Place(0f, 0f, width, height).Rect.name = "Picked";
            Fill(box.Rect, Hex(0xffe800), 0f, 0f, 4f, height);
        }
        var name = card.Way switch { Way.Cash => T("Cash"), Way.MoreNow => T("More now"), Way.Shorter => T("Shorter"), _ => T("Higher total") };
        DealSides.Short(box.Rect, name, 15f, White, pad, 4f, room, 20f, bold: true);
        var lines = card.Way == Way.Cash ? new[] { T($"{Deal.Money(card.First)} now"), T("nothing later") }
            : new[] { T($"{Deal.Money(card.First)} now"), T($"{card.Months} x {Deal.Money(card.Monthly)}"), T($"Total {Deal.Money(card.Total)}") };
        for (var i = 0; i < lines.Length; i++) DealSides.Short(box.Rect, lines[i], 14f, Ink, pad, 22f + i * row, room, row);
        var pick = SmallButton(box.Rect, T("Choose"), () => Pick(deal, card), ButtonColor.Cyan, pad, height - 6f - button, button, 14f, Mathf.Min(room, 160f));
        if (isPicked) pick.Enabled = false;
    }

    private static void Pick(Deal deal, Card card)
    {
        if (_draft is not { } draft || draft.Form != deal.Form) return;
        var (total, choice) = OwnOf(draft);
        Change(deal, d =>
        {
            (d.Total, d.Percent, d.Months) = ($"{card.Total}", card.Percent, card.Months);
            d.Picked = (card.Way, total, choice);
        });
    }

    /// <summary>Just before the game's Send. False if the plan can't go out, and then the page says why. For a bid in cash it changes nothing.</summary>
    internal static bool Prepare(Deal deal)
    {
        Settle(deal);
        if (Chosen(deal) is not { } draft) return true;
        // The budget can have shrunk since the page was drawn.
        if (StandWithout(plan => IsOpenFor(plan, deal.Player.Id)) is { } standing) draft.Standing = standing;
        if (SumsOf(deal, draft) is not { } sums || WhyNot(deal, draft) != null)
        {
            GamePages.Refresh();
            return false;
        }
        (draft.Put, draft.Sending) = ($"{sums.First}", sums);
        deal.Form.Fee = draft.Put;
        if (Deal.ReadSum(deal.Form.Fee) == sums.First) return true;
        Plugin.Logger.LogError($"The game's form didn't take {sums.First} for the part up front.");
        draft.Sending = null;
        return false;
    }
}
