using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using QualityLib;

namespace Quality;

/// <summary>
/// The other direction of <see cref="PaymentPlans"/>: a club buys your player, pays a part when they move and owes you the rest. ClubPlanMail.cs draws it,
/// the numbers are in <see cref="ClubPlanRules"/>, and the list is <see cref="PlusContracts.TheirPlans"/>.
/// </summary>
internal static partial class ClubPlans
{
    internal static readonly string Name = Mark("Clubs offer payment plans");
    internal static readonly string Help = Mark("A club that can't pay for your player at once can offer a part now and the rest over 1 or 2 years, on the 25th of each month. A plan is always worth more than its cash bid. You decide about each one, and automatic answers never take a plan. If you switch this off, plans you agreed to go on.");
    internal static ConfigEntry<bool> Switch { get; private set; } = null!;
    /// <summary>For new offers. What is agreed goes on without it.</summary>
    internal static bool IsOn => _attached && !_behind && Switch.Value && PaymentPlans.IsOn;

    /// <summary>One plan as the file keeps it.</summary>
    internal sealed class Plan : PlanRules.Debt
    {
        /// <summary>The id of the bid, which the deal keeps. The receipts carry it.</summary>
        public string Offer { get; set; } = "";
        /// <summary>The club that pays.</summary>
        public string Debtor { get; set; } = "";
        /// <summary>The club that is paid. It is yours, but you could change clubs.</summary>
        public string Creditor { get; set; } = "";
        public int Total { get; set; }
        /// <summary>The part when the player moves.</summary>
        public int First { get; set; }
        public int Short { get; set; } // What the buyer no longer had on the day of the move.
        /// <summary>What it counts for as cash.</summary>
        public int Worth { get; set; }
        /// <summary>The bid in cash beside it.</summary>
        public int Cash { get; set; }
        public PaymentPlans.PlanState State { get; set; }
        public DateTime? Started { get; set; }
        /// <summary>The number of receipts so far.</summary>
        public int Booked { get; set; }
        /// <summary>What still has to come out of the fee the club got for the player.</summary>
        public int Sale { get; set; }
        /// <summary>The letter with the first payment day went out.</summary>
        public bool Told { get; set; }

        internal string PlayerId => Players[0].Id;
        internal int Last => ClubPlanRules.Last(Total, First, Months);
        internal int RegularPayments => Last == Monthly ? Months : Months - 1;

        internal bool Valid => !string.IsNullOrEmpty(Offer) && !string.IsNullOrEmpty(Debtor) && !string.IsNullOrEmpty(Creditor) && Enum.IsDefined(State)
            && Players is { Count: 1 } && Players[0] is { Value: > 0 } player && !string.IsNullOrEmpty(player.Id)
            && First > 0 && First < Total && ClubPlanRules.Lengths.Contains(Months) && Monthly > 0 && Monthly == PlanRules.Monthly(Total, First, Months)
            && Worth > 0 && Worth <= Total && Cash > 0 && Booked >= 0 && Sale >= 0
            && Short >= 0 && Short <= First && Left >= 0 && Left <= Total - First && Late != null && Late.Count <= Months + (Short > 0 ? 1 : 0)
            && Late.TrueForAll(part => part is { Sum: > 0, Days: >= 0, Fee: >= 0 })
            && (State != PaymentPlans.PlanState.Running || Started != null && Seen != null && (Next != null || Left == 0));
    }

    private const string Receipt = "[QP:owed:"; // In the game's books for good.

    private static bool _attached;
    private static bool _paying;
    private static bool _behind; // The game couldn't be compared when the career was opened, as a day was being worked out. Or its entry is damaged.
    private static bool _damaged; // The entry can't be read. The plans rest until the career is opened again, and neither copy of them is written.
    private static PlanRules.Choice? _asked; // For the bid the game is writing right now, in answer to your price. Only inside PlusContracts.Run.

    private static DateTime Today => LoanWatch.DateOf(GlobalValues.CurrentDate);
    private static List<Plan> Plans => PlusContracts.TheirPlans;

    internal static void Load(ConfigFile file) =>
        Switch = file.Bind("Quality Plus", "ClubPaymentPlans", false, "Let other clubs offer to pay for your players in parts.");

    internal static void Attach()
    {
        GameEvents.CareerOpened += () => (_note, _damaged) = (null, false);
        Offers.BidReceived += pending => PlusContracts.Run(() => TheirBid(pending));
        Offers.AnsweringPrice += offer =>
        {
            var answered = false;
            PlusContracts.Run(() => answered = OfferInstead(offer));
            return answered;
        };
        Offers.MayNotBuy += IsStopped;
        GameEvents.ContractStarted += signing => PlusContracts.Run(() => Began(signing)); // After PaymentPlans, which compares the fee with the books.
        DayAdvance.After(Plugin.Id, () => PlusContracts.Run(Look));
        try
        {
            var method = AccessTools.Method(typeof(OfferLifecycle), nameof(OfferLifecycle.CompleteAiBuyerSellerSideTransfer));
            if (!OtherMods.HasReplaced(method, "QP Contracts"))
            {
                new Harmony(Plugin.Id).Patch(method, prefix: new HarmonyMethod(typeof(ClubPlans), nameof(BeforeMove)));
                _attached = Offers.CanWatchBids && Offers.CanAnswerPrice;
            }
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not watch the first payment of a club. {e}"); }
        foreach (var setting in new[] { Switch, PaymentPlans.Switch }) setting.SettingChanged += (_, _) => { if (!setting.Value) TakeBack(); };
        AttachPages();
    }

    // The offer

    /// <summary>A new bid. In a reply to your price CounterOffer is set, and then the game's own figure stands.</summary>
    private static void TheirBid(PendingOffer pending)
    {
        var asked = _asked;
        _asked = null;
        if (_behind) return;
        if (Plans.RemoveAll(plan => plan.State == PaymentPlans.PlanState.Open && plan.Offer == pending.Offer.Id) > 0) Record();
        if (asked != null) Add(pending, asked);
        else if (IsOn && pending.To is { } buyer && pending.Price > buyer.TransferBudget * ClubPlanRules.BigShare && System.Random.Shared.Next(ClubPlanRules.OneIn) == 0) Propose(pending);
    }

    /// <summary>Adds a plan to a bid in cash if the club can have one. False if it can't.</summary>
    internal static bool Propose(PendingOffer pending)
    {
        var offer = pending.Offer;
        if (!IsOn || pending.Kind != OfferKind.BidForYours || pending.IsLoan || !pending.Email.IsActive || !offer._isActiveNegolations || offer.CounterOffer > 0
            || pending.To is not { } buyer || pending.Person.TryCast<DataPlayer>() is not { } player) return false;
        var ask = (int)Math.Ceiling(pending.Price * ClubPlanRules.Better);
        if (Measure(buyer, player, offer, ask, pending.Price, ClubPlanRules.Rounds - 1) is not { } choice) return false;
        Add(pending, choice);
        return true;
    }

    /// <summary>
    /// You asked for more than the club can pay at once, and it would give that if it had the money. The bid is made again with a plan, in the place of
    /// the game's refusal. True if that was done.
    /// </summary>
    private static bool OfferInstead(ContractOffer offer)
    {
        if (!IsOn || offer is not { TypeContract: TypeContract.FULLTIME, RoundNumber: >= 1 and < ClubPlanRules.Rounds, Points: > ClubPlanRules.LeastPoints }
            || !DataTeam.IsOwnedByUser(offer.TeamOutput) || DataTeams.Get(offer.TeamInput) is not { } buyer
            || offer.User?.TryCast<DataPlayer>() is not { } player || player.TeamId != offer.TeamOutput) return false;
        var most = (int)(buyer.TransferBudget * ClubPlanRules.CashShare);
        var cash = Math.Min(most, offer.CounterOffer > 0 ? offer.CounterOffer : offer.PrevTransferPrice); // Its last bid.
        if (offer.TransferPrice <= most || cash <= 0 || AiMarketRules.PostSuccessBlocksArrival(buyer)
            || Measure(buyer, player, offer, offer.TransferPrice, cash, offer.RoundNumber) is not { } choice) return false;

        var made = false;
        ContractEngine.Instance.DeactivatedOffer(offer); // Or the game refuses a second bid for the same player.
        try
        {
            _asked = choice;
            var day = LoanWatch.DateOf(offer.TransferDate) > Today.AddDays(7) ? offer.TransferDate : default;
            ContractEngine.Instance.CreateAIOfferToUserPlayer(buyer, player, cash, offer.DurationMonth, TypeContract.FULLTIME, 0, day, offer.BuyerUrgency, offer.Salary);
            made = _asked == null;
            if (made && Offers.Pending.LastOrDefault(o => o.Kind == OfferKind.BidForYours && o.Offer.UserId == player.Id && o.Offer.TeamInput == buyer.Id) is { Offer: { } bid })
                (bid.RoundNumber, bid.MaxRejectedPrice, bid.ListedPriceAtOffer) = (offer.RoundNumber, offer.MaxRejectedPrice, offer.ListedPriceAtOffer); // The talks go on where they were.
        }
        finally
        {
            _asked = null;
            if (!made) offer.IsActiveNegolations = true; // The game then answers as usual.
        }
        return made;
    }

    private static PlanRules.Choice? Measure(DataTeam buyer, DataPlayer player, ContractOffer offer, int ask, int cash, int round)
    {
        if (buyer.IsAcademy || buyer.IsDisbanded || DataTeam.IsOwnedByUser(buyer) || Plans.Count >= ClubPlanRules.MostClubs
            || Plans.Exists(plan => plan.Debtor == buyer.Id || plan.PlayerId == player.Id)
            || PlusClauses.Price(player) <= ask || CoreBuyouts.IsKept(player)) return null; // A clause is paid at once.
        return ClubPlanRules.Best(ask, MostFor(player, offer, round), cash, TeamPage.PlaceOf(buyer) is >= 1 and <= PlanRules.KnownPlace,
            (long)(buyer.TransferBudget * ClubPlanRules.CashShare), GiftOf(buyer));
    }

    /// <summary>The highest price the game would let this club agree to in this round, without its budget. As CreateAIResponseToUserCounterEmail works it out.</summary>
    private static int MostFor(DataPlayer player, ContractOffer offer, int round)
    {
        double rate = SellingTeamWillingnessCalculator.GetEffectiveMarketRate(player, DataTeams.Get(offer.TeamOutput)), named = offer.ListedPriceAtOffer;
        double more = round * BuyerUrgencyHelper.GetWalkupPerRound(offer.BuyerUrgency);
        if (named <= rate) return (int)Math.Min((more + 1d) * rate, rate * BuyerUrgencyHelper.GetMarketCapMultiplier(offer.BuyerUrgency));
        var price = Math.Min(named, Math.Round(rate * 2.5));
        return (int)Math.Min(Math.Max((more + 0.8) * price, (more + 1d) * rate), price);
    }

    /// <summary>What the game gives a club in a month: its two grants a year and half of its sponsor money go to transfers.</summary>
    private static long GiftOf(DataTeam club) => AiEconomyPasses.AnnualBudgetGrant((int)Math.Round(club.Rating)) / 6
        + AiEconomyPasses.ComputeMonthlySponsorIncome(club, DataTeams.ErsShare(club.Id)) / 2;

    private static void Add(PendingOffer pending, PlanRules.Choice choice)
    {
        var player = pending.Person.Cast<DataPlayer>();
        var plan = new Plan
        {
            Offer = pending.Offer.Id, Debtor = pending.To!.Id, Creditor = GlobalValues.TeamId, Players = { new() { Id = player.Id, Value = Math.Max(1, player.TransferCost) } },
            Total = choice.Total, First = choice.First, Months = choice.Months, Monthly = choice.Monthly, Left = choice.Total - choice.First, Worth = choice.Worth, Cash = pending.Price,
        };
        if (!plan.Valid) throw new InvalidOperationException($"A club's payment plan makes no sense: {choice}, {plan.Cash} in cash.");
        Plans.Add(plan);
        Record();
        DataEmailBuilder.WithBodyBeforeContent(pending.Email, pending.Email.BodyBeforeContent + Words(plan));
    }

    // Says enough without the card.
    private static string Words(Plan plan, bool old = false)
    {
        var times = old ? plan.Months : plan.RegularPayments;
        var amount = Deal.Money(plan.Monthly);
        if (times < plan.Months) amount += " + " + Deal.Money(plan.Last);
        return "\n\n" + T($"They can also pay {Deal.Money(plan.Total)} in parts: {Deal.Money(plan.First)} when the player moves, then {times} x {amount} on the 25th of each month.");
    }

    // Your answer

    /// <summary>The plan that is offered with this bid, or null. It changes nothing.</summary>
    internal static Plan? OpenFor(string? offer)
    {
        lock (PlusContracts.Gate) return IsOn ? Plans.Find(plan => plan.State == PaymentPlans.PlanState.Open && plan.Offer == offer) : null;
    }

    /// <summary>The bid with its letter, as long as you can answer it.</summary>
    private static PendingOffer? LetterOf(Plan plan) => Offers.Pending.FirstOrDefault(o =>
        o.Kind == OfferKind.BidForYours && o.Offer.Id == plan.Offer && o.Offer._isActiveNegolations && o.Offer.CounterOffer <= 0);

    /// <summary>The deal then holds the part up front, which is what the game books when the player moves.</summary>
    internal static void Accept(string offer) => Reply(offer, true, (plan, letter) =>
    {
        var (deal, price) = (letter.Offer, letter.Offer.TransferPrice);
        if (letter.To is not { } club || club.TransferBudget < plan.First)
        {
            Messages.Show(T("The club can't pay the first part any more."));
            return;
        }
        (deal.TransferPrice, plan.State) = (plan.First, PaymentPlans.PlanState.Agreed);
        try { ContractEngine.Instance.AddToTransfer(deal); }
        finally
        {
            if (!DataOffers.ContractTransfers.Contains(deal)) (deal.TransferPrice, plan.State) = (price, PaymentPlans.PlanState.Open);
            Record();
        }
        if (plan.State != PaymentPlans.PlanState.Open) { DataEmails.Deactivate(letter.Email); return; }
        Messages.Show(T("The game doesn't allow this move now."));
    });

    internal static void Decline(string offer) => Reply(offer, true, (plan, letter) =>
    {
        letter.Email.Content.Actions.Cancel();
        Plans.Remove(plan);
        Record();
    });

    /// <summary>The bid in cash stays as it was.</summary>
    internal static void AskCash(string offer) => Reply(offer, false, (plan, letter) => Withdraw(plan, letter));

    private static void Withdraw(Plan plan, PendingOffer? letter)
    {
        Plans.Remove(plan);
        Record();
        if (letter != null) DataEmailBuilder.WithBodyBeforeContent(letter.Email, letter.Email.BodyBeforeContent.Replace(Words(plan), "").Replace(Words(plan, old: true), ""));
    }

    /// <param name="closes">Whether the answer ends the bid, so that its page has nothing left to show.</param>
    private static void Reply(string offer, bool closes, Action<Plan, PendingOffer> answer)
    {
        DataEmail? email = null;
        PlusContracts.Run(() =>
        {
            if (CalendarController.Instance?.IsDayInProgress != false || CalendarController.IsDayBeingComputed || OpenFor(offer) is not { } plan) return;
            if (LetterOf(plan) is not { } letter) { Withdraw(plan, null); return; }
            email = letter.Email;
            answer(plan, letter);
        });
        if (email != null && (closes || GamePages.Current == "inbox")) Emails.Open(email); // Its text has changed too.
        else GamePages.Refresh();
    }

    /// <summary>With the option off, the bids stay without their plans.</summary>
    private static void TakeBack()
    {
        PlusContracts.Run(() =>
        {
            if (!_behind)
                foreach (var plan in Plans.Where(plan => plan.State == PaymentPlans.PlanState.Open).ToList()) Withdraw(plan, LetterOf(plan));
        });
        EmailCards.QueueRefresh();
        GamePages.Refresh();
    }

    // The deal

    private static int Available(DataTeam buyer, BudgetLedger ledger) =>
        (int)Math.Max(0, Math.Min((long)int.MaxValue - ledger.TransferBudget, buyer.TransferBudget));

    // The game subtracts the price from the buyer without checking its budget again.
    private static void BeforeMove(ContractOffer __0)
    {
        try
        {
            lock (PlusContracts.Gate)
                if (!_behind && PlusContracts.IsActive && Plans.Find(p => p.State == PaymentPlans.PlanState.Agreed && p.Offer == __0.Id) is { } plan
                    && __0.TransferPrice == plan.First && DataTeams.Get(plan.Debtor) is { } buyer)
                {
                    var ledger = DataFinances.LedgerOfUserSquad(DataTeams.Get(__0.TeamOutput));
                    __0.TransferPrice = Math.Min(plan.First, Available(buyer, ledger));
                }
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check the first payment of a club. {e}"); }
    }

    /// <summary>The game has booked the fee, and has yet to write the letter and the news about the move.</summary>
    private static void Began(Signing signing)
    {
        if (_behind || signing.IsLoan || signing.IsLoanReturn || signing.IsRenewal || !Plans.Exists(plan => plan.PlayerId == signing.Person.Id)) return;
        var deal = signing.Contract;
        if (Plans.Find(plan => plan.State == PaymentPlans.PlanState.Agreed && plan.Offer == deal.Id) is { } begun) Start(begun, deal, Today);
        // If you buy them back with a plan of your own, the club only has the part up front.
        else NoteSale(signing.Person.Id, signing.From?.Id, signing.To?.Id, PaidNow(deal));
        Record();
    }

    private static int PaidNow(ContractOffer deal) => PlusContracts.Plans.Find(plan => plan.Offer == deal.Id)?.First ?? deal.TransferPrice;

    private static void Start(Plan plan, ContractOffer deal, DateTime day)
    {
        if (deal.TransferPrice < plan.First)
        {
            plan.Short = plan.First - deal.TransferPrice;
            plan.Late.Add(new() { Sum = plan.Short });
            PlusContracts.ClubsPaid[plan.Debtor] = false;
        }
        deal.TransferPrice = plan.Total; // For the history and the news.
        (plan.State, plan.Started, plan.Seen, plan.Next) = (PaymentPlans.PlanState.Running, day, Today, PlanRules.NextDue(Today));
    }

    /// <summary>The club sold the player on. What it owes comes out of that fee, once.</summary>
    private static void NoteSale(string player, string? from, string? to, int fee)
    {
        if (fee <= 0 || Plans.Find(plan => plan.State == PaymentPlans.PlanState.Running && !plan.Players[0].Settled && plan.PlayerId == player) is not { } plan
            || PlusContracts.ClubOf(from) != plan.Debtor || PlusContracts.ClubOf(to) == plan.Debtor) return;
        (plan.Players[0].Settled, plan.Sale) = (true, (int)Math.Min(fee, PlanRules.Owed(plan)));
    }

    /// <summary>
    /// Compares the plans that wait with the game: a deal that was agreed or began while nobody was looking, and bids and deals that are gone. Not during
    /// a day, as someone can be between two clubs then.
    /// </summary>
    private static void Follow()
    {
        var deals = DataOffers.ContractTransfers.Snapshot();
        foreach (var plan in Plans.Where(plan => plan.State != PaymentPlans.PlanState.Running).ToList())
        {
            if (plan.State == PaymentPlans.PlanState.Open)
            {
                var letter = LetterOf(plan);
                if (letter == null || !IsOn) Withdraw(plan, letter);
            }
            else if (DataPlayers.Get(plan.PlayerId)?.Contract?.History.Snapshot().Find(deal => deal.Id == plan.Offer) is { } begun)
                Start(plan, begun, LoanWatch.DateOf(begun.TransferDate));
            else if (!deals.Exists(deal => deal._isActiveNegolations && deal.Id == plan.Offer)) Plans.Remove(plan);
        }
        // Clubs pay each other when they agree, one or two weeks before the player moves.
        foreach (var deal in deals)
            if (deal is { _isActiveNegolations: true, TypeContract: TypeContract.FULLTIME } && !DataTeam.IsOwnedByUser(deal.TeamInput) && !DataTeam.IsOwnedByUser(deal.TeamOutput))
                NoteSale(deal.UserId, deal.TeamOutput, deal.TeamInput, deal.TransferPrice);
    }

    // The payments

    internal static void Open()
    {
        _behind = _damaged || _paying || CalendarController.IsDayBeingComputed; // The other thread may be booking right now.
        if (_behind) return;
        try { Recover(); }
        catch (Exception e)
        {
            _behind = _damaged = true;
            Plugin.Logger.LogError($"The payment plans of other clubs are damaged. They rest and stay as they are. {e}");
            Messages.Show(T("The payment plans of other clubs in this career are damaged. They are resting and their data is unchanged. The rest of Quality Plus stays on."), 15f, null, null, true);
            return;
        }
        if (Plans.Count == 0) return;
        Follow();
        // A resale can already have left the list of deals while Quality was off.
        foreach (var plan in Plans.Where(p => p.State == PaymentPlans.PlanState.Running && !p.Players[0].Settled))
        {
            if (DataPlayers.Get(plan.PlayerId)?.Contract?.History.Snapshot() is not { } history) continue;
            var at = history.FindIndex(deal => deal.Id == plan.Offer);
            if (at < 0) continue;
            foreach (var deal in history.Skip(at + 1).Where(d => d.TypeContract == TypeContract.FULLTIME))
                NoteSale(deal.UserId, deal.TeamOutput, deal.TeamInput, PaidNow(deal));
        }
        Record();
    }

    /// <summary>After each day, also each day of a skip.</summary>
    private static void Look()
    {
        if (_paying || CalendarController.IsDayBeingComputed) return;
        if (_behind) Open();
        else if (Plans.Count > 0) Follow();
        else return;
        if (_behind) return;
        foreach (var plan in Plans.Where(plan => plan.State == PaymentPlans.PlanState.Running && plan.Creditor == GlobalValues.TeamId).ToList())
        {
            if (DataTeams.Get(plan.Debtor) is not { IsDisbanded: false } club)
            {
                Plans.Remove(plan);
                Emails.Send(T($"The payments for {NickOf(plan)} have ended"), T($"The club that owed you {Deal.Money(PlanRules.Owed(plan))} for {LinkOf(plan)} no longer exists. Nothing more will be paid."));
                continue;
            }
            if (plan is { Told: false, Next: { } next })
            {
                plan.Told = true;
                var body = T($"{Emails.Link(club)} paid {Deal.Money(plan.First - plan.Short)} for {LinkOf(plan)}. The first of {plan.Months} payments of {Deal.Money(plan.Monthly)} is due on {next:d MMMM yyyy}.");
                if (plan.Short > 0) body += " " + T($"They couldn't pay {Deal.Money(plan.Short)} of the first part when the player moved. They try again every day.");
                Emails.Send(T($"Payment plan for {NickOf(plan)}"), body);
            }
            var part = Math.Min(plan.Sale, Available(club, DataFinances.Club));
            var isPaying = part == 0 || Pay(plan, club, part, sale: true);
            foreach (var todo in PlanRules.Step(plan, Today, Available(club, DataFinances.Club)))
            {
                if (todo.Kind == PlanRules.TodoKind.Missed)
                {
                    PlusContracts.ClubsPaid[plan.Debtor] = false;
                    if (plan.Late.FirstOrDefault(late => late.Days > 0) == null) TellLate(plan, club, todo); // One letter until it has caught up.
                }
                else if (todo.Kind == PlanRules.TodoKind.Pay && isPaying) isPaying = Pay(plan, club, todo.Sum);
            }
            if (plan.Sale > 0) plan.Sale = (int)Math.Min(plan.Sale, PlanRules.Owed(plan));
            if (!PlanRules.IsOver(plan)) continue;
            Plans.Remove(plan);
            Emails.Send(T($"{club.Name} has paid for {NickOf(plan)}"), T($"{Emails.Link(club)} made the last payment for {LinkOf(plan)}. You got {Deal.Money(plan.Total)} in all."));
        }
        Record();
        GameParts.Refresh();
    }

    private static void TellLate(Plan plan, DataTeam club, PlanRules.Todo todo) => Emails.Send(T($"{club.Name} is late with a payment"),
        T($"{Emails.Link(club)} couldn't pay the {Deal.Money(todo.Sum)} for {LinkOf(plan)} that was due today. They try again every day. From {todo.Day!.Value:d MMMM yyyy} they owe you {PlanRules.FeePercent}% more for it. After {PlanRules.StopDays} days they can't buy players until they have paid."));

    private static string NickOf(Plan plan) => DataPlayers.Get(plan.PlayerId)?.Nick ?? T("Former player");
    private static string LinkOf(Plan plan) => DataPlayers.Get(plan.PlayerId) is { } player ? Emails.Link(player) : T("Former player");

    /// <summary>
    /// Reserve the buyer's money before FinanceOperation calls back. It changes the ledger before adding the transaction.
    /// An exception can come on either side of that booking, so let the receipt decide both budgets.
    /// </summary>
    private static bool Pay(Plan plan, DataTeam club, int sum, bool sale = false)
    {
        var ledger = DataFinances.Club;
        if (_paying || CalendarController.IsDayBeingComputed || sum <= 0 || sum > Available(club, ledger) || sum > PlanRules.Owed(plan)) return false;
        var tag = Tag(plan, sum);
        if (!PlusContracts.IsBooked(tag))
        {
            Record(plan, sum, sale); // Even a save from a callback inside FinanceOperation can check this receipt.
            var (mine, theirs) = (ledger.TransferBudget, club.TransferBudget);
            _paying = true;
            try
            {
                club.TransferBudget = theirs - sum;
                FinancesEventEngine.Instance.FinanceOperation(sum, FinanceType.TRANSFER, $"{T($"Transfer payment for {NickOf(plan)}")} {tag}", ledger);
            }
            catch (Exception e) { Plugin.Logger.LogError($"Error booking a club's payment. {tag} {e}"); }
            finally { _paying = false; }
            if (!PlusContracts.IsBooked(tag))
            {
                (ledger.TransferBudget, club.TransferBudget) = (mine, theirs);
                Plugin.Logger.LogError($"A club's payment was not booked. It is tried again tomorrow. {tag}");
                return false;
            }
        }
        Apply(plan, sum, sale);
        return true;
    }

    private static string Tag(Plan plan, int sum) => $"{Receipt}{plan.Offer}:{plan.Booked + 1}:{PlanRules.Owed(plan) - sum}:{sum}]";

    private static void Apply(Plan plan, int sum, bool sale)
    {
        PlanRules.Lump(plan, sum);
        if (sale) plan.Sale -= sum;
        else PlusContracts.ClubsPaid.TryAdd(plan.Debtor, true);
        plan.Booked++;
    }

    // The two budgets and the deals are saved together. Keep the plans there too, including days without a payment.
    // One zero entry per career. Never call FinanceOperation for it or change the text of a real booking.
    private const string Note = "<size=0>[QP:clubs:1:";
    private static DataTransaction? _note;
    private sealed record Copy(List<Plan> Plans, Dictionary<string, bool> Paid, string? Paying, int Sum, bool Sale);

    private static void Record(Plan? paying = null, int sum = 0, bool sale = false)
    {
        if (_note == null && Plans.Count == 0) return;
        ContractNote.Write(ref _note, Note, T(PaymentPlans.Name), new Copy(Plans, PlusContracts.ClubsPaid, paying?.Offer, sum, sale));
    }

    // A newer file can have lost a paid-off plan just as an older one can lack a bid. Never merge the two.
    private static void Recover()
    {
        var copy = ContractNote.Read<Copy>(out _note, Note);
        // Everything is checked before the lists change, so a damaged entry never gets into the file.
        if (copy != null) PlusContracts.CheckClubPlans(copy.Paid != null ? copy.Plans : throw new InvalidOperationException("Incomplete payment records of clubs."));
        Plans.Clear();
        PlusContracts.ClubsPaid.Clear();
        if (copy == null) return; // Before the first bid.
        Plans.AddRange(copy.Plans);
        foreach (var (club, paid) in copy.Paid) PlusContracts.ClubsPaid.Add(club, paid);
        if (copy.Paying != null && Plans.Find(p => p.Offer == copy.Paying) is { } plan && PlusContracts.IsBooked(Tag(plan, copy.Sum)))
        {
            Apply(plan, copy.Sum, copy.Sale);
            if (PlanRules.IsOver(plan)) Plans.Remove(plan);
            Record();
        }
    }

    /// <summary>What clubs owe stays with the club you leave, and ends for you. Its books go too, and the entry in them.</summary>
    internal static void ChangeClub()
    {
        Plans.Clear();
        PlusContracts.ClubsPaid.Clear();
        (_note, _damaged, _behind) = (null, false, false);
    }

    /// <summary>Whether a club is so late that it can't buy anyone. Asked often, also on the game's day thread.</summary>
    internal static bool IsStopped(DataTeam club)
    {
        lock (PlusContracts.Gate)
            return !_behind && PlusContracts.IsActive && Plans.Exists(plan => plan.State == PaymentPlans.PlanState.Running && PlanRules.IsStopped(plan) && plan.Debtor == PlusContracts.ClubOf(club.Id));
    }

    /// <summary>For the question before the payments are switched off: what clubs owe you, or null.</summary>
    internal static string? SwitchOff()
    {
        lock (PlusContracts.Gate)
            return !_damaged && Plans.Where(plan => plan.State == PaymentPlans.PlanState.Running).Sum(plan => PlanRules.Owed(plan)) is > 0 and var owed
                ? T($"Other clubs owe you {Deal.Money(owed)}.") : null;
    }
}
