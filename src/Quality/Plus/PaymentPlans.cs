using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>
/// Paying a part of a transfer fee now and the rest month by month. PlanBids.cs has the way to it for a core, PlanDeals.cs for one player. The rules are in <see cref="PlanRules"/>,
/// and the list is in <see cref="PlusContracts.Plans"/>.
/// </summary>
internal static partial class PaymentPlans
{
    /// <summary>The bid is out, the deal is agreed, or the player is here and the payments run. A plan that is paid leaves the list.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    internal enum PlanState { Open, Agreed, Running }

    /// <summary>One plan as the file keeps it: what the rules work with, and which deal it belongs to.</summary>
    internal sealed class Plan : PlanRules.Debt
    {
        /// <summary>The id of the bid, later of the deal. It stays once the plan runs, as the receipts carry it.</summary>
        public string Offer { get; set; } = "";
        /// <summary>The club, also if its academy sold the player.</summary>
        public string Seller { get; set; } = "";
        /// <summary>One bid for several players.</summary>
        public bool IsCore { get; set; }
        /// <summary>The whole price.</summary>
        public int Total { get; set; }
        /// <summary>The part up front.</summary>
        public int First { get; set; }
        /// <summary>What it counts for as cash. Fixed when the bid goes out.</summary>
        public int Worth { get; set; }
        /// <summary>The same for the bid before, or 0. It can be above <see cref="Total"/> if that bid was higher.</summary>
        public int LastWorth { get; set; }
        public PlanState State { get; set; }
        public DateTime? Started { get; set; }
        /// <summary>The number of receipts so far.</summary>
        public int Booked { get; set; }
        /// <summary>By player id, the fee received or, after a part has been paid, what remains of the player's share of it.</summary>
        public Dictionary<string, int> Sales { get; set; } = new();

        internal bool Valid => !string.IsNullOrEmpty(Offer) && !string.IsNullOrEmpty(Seller) && Enum.IsDefined(State) && HasPlayers && HasSums && HasDebt
            && Booked >= 0 && Sales != null && Sales.All(sale => sale.Value > 0 && Players.Exists(p => p.Id == sale.Key));

        private bool HasPlayers => Players is { Count: 1 or >= 3 and <= 5 } && IsCore == Players.Count > 1
            && Players.TrueForAll(p => p is { Value: > 0 } && !string.IsNullOrEmpty(p.Id)) && Players.Select(p => p.Id).Distinct().Count() == Players.Count;

        private bool HasSums => First > 0 && First < Total && PlanRules.Lengths.Contains(Months)
            && Monthly > 0 && Monthly == PlanRules.Monthly(Total, First, Months) && Worth >= 0 && Worth <= Total && LastWorth >= 0;

        // With only late payments left, no 25th is to come.
        private bool HasDebt => Left >= 0 && Left <= Total - First
            && Late != null && Late.Count <= Months && Late.TrueForAll(part => part is { Sum: > 0, Days: >= 0, Fee: >= 0 })
            && (State != PlanState.Running || Started != null && Seen != null && (Next != null || Left == 0));
    }

    private const string Receipt = "[QP:plan:", MonthlyKind = "m", PayOffKind = "o", SaleKind = "s"; // In the game's books for good.
    private const string SaleNote = "[QP:sale:";

    private static bool _behind; // The books couldn't be compared when the career was opened, as a day was being worked out.
    private static bool _payingOff; // FinanceOperation can call back before the booking is visible.

    private static DateTime Today => LoanWatch.DateOf(GlobalValues.CurrentDate);

    internal static void Attach()
    {
        DayAdvance.After(Plugin.Id, () => PlusContracts.Run(Look));
        GameEvents.ContractStarted += signing => PlusContracts.Run(() => Sold(signing));
        Offers.WhyNoFee += _ => FeeStop();
        RosterBuyouts.WhyNot += (_, players) => CoreStop(players);
        AttachBids();
        AttachDeals();
    }

    // The switch is about new plans. A running plan can still stop a cash bid.
    private static string? FeeStop()
    {
        lock (PlusContracts.Gate)
            return PlusContracts.IsActive && PlusContracts.Plans.Exists(PlanRules.IsStopped)
                ? T($"A payment is at least {PlanRules.StopDays} days late. Pay it before bidding with a fee.") : null;
    }

    internal static string? CoreStop(IReadOnlyList<DataPlayer> players) =>
        FeeStop() is { } why && players.Any(p => p.TransferCost > 0) ? why : null;

    /// <summary>An option to buy costs a fee too, also with a free loan.</summary>
    internal static string? DealStop(Deal deal) => !deal.IsSelling && (deal.Fee > 0 || PlusLoans.WantsOption(deal)) ? FeeStop() : null;

    /// <summary>What is still owed on plans that run, also while they rest. It changes nothing.</summary>
    internal static long OwedNow()
    {
        lock (PlusContracts.Gate)
            return GameEvents.IsCareerOpen ? PlusContracts.Plans.Where(plan => plan.State == PlanState.Running).Sum(plan => PlanRules.Owed(plan)) : 0L;
    }

    /// <summary>The players of a bid for a core that is out with a plan and could be confirmed if Quality Plus were used here, or null. It changes nothing.</summary>
    internal static string? CoreAtRisk()
    {
        // With one of these off, the bid can't be confirmed either way.
        if (!GameEvents.IsCareerOpen || !Switch.Value || !CoreBuyouts.Switch.Value) return null;
        lock (PlusContracts.Gate)
            // The file can still have the plan of a bid the game has ended.
            return PlusContracts.Plans.Find(plan => IsBid(plan) && DataOffers.GetRosterBuyout(plan.Offer) != null) is { } bid ? NamesOf(bid, player => player.Nick) : null;
    }

    /// <summary>Also when another switch has already paused the plans. Reading them mustn't start or settle any deal.</summary>
    /// <param name="setting">The switch that goes off, or null for a no in the open career.</param>
    internal static string? SwitchOff(ConfigEntry<bool>? setting)
    {
        var (onlyNew, here) = (setting == Switch, setting == null);
        lock (PlusContracts.Gate)
        {
            var lines = new List<string>();
            var core = false;
            foreach (var plan in PlusContracts.Plans)
            {
                if (plan.State == PlanState.Running && PlanRules.IsOver(plan)) continue;
                var who = NamesOf(plan, player => player.Nick);
                var owed = Deal.Money(PlanRules.Owed(plan));
                lines.Add(plan.State switch
                {
                    PlanState.Running => T($"{owed} is still owed for {who}."),
                    PlanState.Agreed => T($"You agreed to pay {Deal.Money(plan.First)} for {who} on arrival and {owed} later."),
                    _ => T($"Your bid for {who} includes {Deal.Money(plan.First)} up front and {owed} later."),
                });
                core |= IsBid(plan);
            }
            if (!onlyNew && ClubPlans.SwitchOff() is { } theirs) lines.Add(theirs);
            if (lines.Count == 0) return null;
            lines.Add(onlyNew && PlusContracts.IsActive
                ? T("Running plans and bids for one player continue. You can't make new plans.")
                : here || onlyNew && QualityPlus.IsOnlyOffHere ? T("Payments wait until you use Quality Plus in this career again.")
                : T("Payments wait until Quality Plus and QP Contracts are both on."));
            if (core) lines.Add(here ? T("Until then you can't confirm the core bid.") : T("You can only confirm the core bid with Payment plans on."));
            return string.Join("\n", lines);
        }
    }

    // Sales. On the day thread only note money that reached the main team.

    private static void Sold(Signing signing)
    {
        if (PlusContracts.Plans.Count == 0 || signing.IsLoanReturn || signing.IsRenewal
            || signing.Contract is not { TypeContract: TypeContract.FULLTIME, TransferPrice: > 0 and var fee } deal
            || !DataTeam.IsOwnedByUser(deal.TeamOutput) || signing.To == null || DataTeam.IsOwnedByUser(signing.To)) return;

        // CompleteAiBuyerSellerSideTransfer books the fee before NewContract. The player's link distinguishes equal fees on the same day.
        var id = signing.Person.Id;
        if (Selling(id) is not { } plan) return;
        var link = Emails.Link(signing.Person);
        if (link.Length > 0 && DataFinances.Club.Transactions.Snapshot().Any(t => t.TypeTransaction == FinanceType.TRANSFER && t.TypeBudget == BudgetType.TRANSFER
            && t.Amount == fee && LoanWatch.DateOf(t.Date) == Today && t.Description?.EndsWith(link, StringComparison.Ordinal) == true))
            NoteSale(plan, id, fee);
    }

    // A player can come back on a new plan while the old club is still owed money.
    private static Plan? Selling(string id) => PlusContracts.Plans.LastOrDefault(plan =>
        plan.State == PlanState.Running && plan.Players.Exists(p => p.Id == id && !p.Settled));

    /// <summary>The borrower signed the player in place, so that looked like a renewal. Only now has the price been booked, inside PlusContracts.Run.</summary>
    internal static void SoldAfterLoan(string id, int price)
    {
        if (Selling(id) is { } plan) NoteSale(plan, id, price);
    }

    private static void NoteSale(Plan plan, string id, int fee)
    {
        // A dictionary can reuse a removed player's slot ahead of a sale that still waits.
        if (plan.Sales.Count > 0) plan.Sales = new(plan.Sales);
        plan.Sales.TryAdd(id, fee);
    }

    /// <summary>In order of sale. Finish one share before measuring the next, even when it takes another day.</summary>
    private static void SettleSales(Plan plan)
    {
        if (plan.Sales.Count == 0 || plan.Seen?.Date >= Today || CalendarController.IsDayBeingComputed) return;
        foreach (var (id, fee) in plan.Sales.ToList())
        {
            var index = plan.Players.FindIndex(p => p.Id == id);
            if (index < 0) continue;
            var due = Math.Min(fee, PlanRules.SoldShare(plan, id));
            if (due == 0) // Already settled, or rounded down to nothing.
            {
                plan.Players[index].Settled = true;
                plan.Sales.Remove(id);
                continue;
            }
            var sum = (int)Math.Min(due, Available(DataFinances.Club));
            if (sum == 0) return;
            var who = DataPlayers.Get(id)?.Nick ?? T("Former player");
            if (!Pay(plan, sum, SaleKind, T($"Transfer payment for {who}"), (index, due - sum)) || sum < due) return;
        }
    }

    // From day to day

    /// <summary>After each day, also each day of a skip.</summary>
    private static void Look()
    {
        _sale = null; // Of a sale the game refused. Also without any plan left.
        if (PlusContracts.Plans.Count == 0) return;
        Repair();
        TellArrived();
        if (_behind) Recover();
        var running = PlusContracts.Plans.Where(plan => plan.State == PlanState.Running).ToList();
        foreach (var plan in running) SettleSales(plan);
        foreach (var plan in running)
        {
            var isPaying = plan.Sales.Count == 0; // After a booking that failed the rest waits too.
            foreach (var todo in PlanRules.Step(plan, Today, Available(DataFinances.Club)))
            {
                if (todo.Kind != PlanRules.TodoKind.Pay) Tell(plan, todo);
                else if (isPaying) isPaying = Pay(plan, todo.Sum, MonthlyKind, T($"Transfer payment for {NamesOf(plan, player => player.Nick)}"));
            }
        }
        PlusContracts.Plans.RemoveAll(plan => plan.State == PlanState.Running && PlanRules.IsOver(plan));
    }

    /// <summary>Each of these comes once for a payment.</summary>
    private static void Tell(Plan plan, PlanRules.Todo todo)
    {
        var (who, link) = (NamesOf(plan, player => player.Nick), NamesOf(plan, player => Emails.Link(player)));
        switch (todo.Kind)
        {
            case PlanRules.TodoKind.Missed:
                Emails.Send(T($"A payment for {who} is late"),
                    T($"{Deal.Money(todo.Sum)} for {link} was due today, and {Deal.Money(todo.Missing)} is missing. Nothing was taken. It is tried again every day. From {todo.Day!.Value:d MMMM yyyy} it costs {PlanRules.FeePercent}% more."));
                break;
            case PlanRules.TodoKind.Fee:
                PlusContracts.PlanLateUntil = todo.Day;
                Emails.Send(T($"Late payment for {who}"),
                    T($"The payment for {link} now costs {Deal.Money(todo.Sum)} more. You can't agree new plans until it is paid. For {PlanRules.LateMonths} months clubs count your plans for less."));
                break;
            case PlanRules.TodoKind.Stopped:
                Emails.Send(T("No more transfer fees for now"),
                    T($"A payment for {link} is {PlanRules.StopDays} days late. You can't bid with a fee until it is paid."));
                break;
        }
    }

    private static void TellSale(Plan plan, int index, int sum)
    {
        try
        {
            var player = DataPlayers.Get(plan.Players[index].Id);
            var who = player?.Nick ?? T("Former player");
            var link = player == null ? who : Emails.Link(player);
            var body = DataTeams.Get(plan.Seller) is { IsDisbanded: false } club
                ? T($"{Deal.Money(sum)} of the fee for {link} went to {Emails.Link(club)} for your payment plan.")
                : T($"{Deal.Money(sum)} of the fee for {link} went towards your payment plan.");
            Emails.Send(PlanRules.IsOver(plan) ? T($"Paid off: {who}") : T($"Payment from the sale of {who}"), body);
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not send the letter about a sale: {e}"); }
    }

    private static void TellPaidOff(Plan plan, int sum)
    {
        try
        {
            var who = NamesOf(plan, player => player.Nick);
            var link = NamesOf(plan, player => Emails.Link(player));
            Emails.Send(T($"Paid off: {who}"), T($"You paid {Deal.Money(sum)} for {link}. Your payment plan is over."));
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not send the letter about a paid plan: {e}"); }
    }

    /// <summary>Everyone the plan is for, or the club if the game no longer knows them.</summary>
    private static string NamesOf(Plan plan, Func<DataPlayer, string> name)
    {
        var players = plan.Players.Select(player => DataPlayers.Get(player.Id)).Where(player => player != null).ToList();
        return players.Count > 0 ? string.Join(", ", players.Select(name)) : DataTeams.Get(plan.Seller)?.Name ?? T("Former player");
    }

    // Paying

    /// <summary>Only the very plan and price the player saw in the question. A second click can no longer find it.</summary>
    internal static bool PayOff(Plan plan, int quoted)
    {
        var paid = false;
        PlusContracts.Run(() =>
        {
            if (_payingOff || CalendarController.Instance?.IsDayInProgress != false || CalendarController.IsDayBeingComputed) return;
            if (_behind) Recover();
            if (!PlusContracts.Plans.Contains(plan) || plan.State != PlanState.Running || quoted <= 0 || quoted != PlanRules.PayOff(plan)) return;
            try
            {
                _payingOff = true;
                paid = Pay(plan, quoted, PayOffKind, T($"Transfer payment for {NamesOf(plan, player => player.Nick)}"));
                if (paid) PlusContracts.Plans.Remove(plan);
            }
            finally { _payingOff = false; }
        });
        return paid;
    }

    /// <summary>What payments can use. A budget below zero counts as empty, but no payment may bring all five together below zero, as the game then starts a bankruptcy.</summary>
    internal static long Available(BudgetLedger ledger) =>
        Math.Min((long)Math.Max(0, ledger.TransferBudget) + Math.Max(0, ledger.UnlocatedBudget), Math.Max(0L, Together(ledger)));

    /// <summary>All five budgets, as the game adds them up for a bankruptcy, without the wage that an agreed change of IGL takes tonight.</summary>
    private static long Together(BudgetLedger ledger) =>
        (long)ledger.TransferBudget + ledger.UnlocatedBudget + ledger.WageBudget + ledger.MarketingBudget + ledger.OperationalBudget - PersonCharacter.FeeTonight();

    /// <summary>
    /// One booking, and only then the change of the plan. False if nothing was paid, and then nothing has changed. Only on the main thread. The game
    /// calls a day in progress until it has also been saved, which is after <see cref="Look"/>, so only its own work on the day counts here.
    /// </summary>
    private static bool Pay(Plan plan, int sum, string kind, string text, (int Index, int Remainder)? sale = null)
    {
        var ledger = DataFinances.Club;
        if (CalendarController.IsDayBeingComputed || Available(ledger) < sum) return false;

        var number = plan.Booked + 1;
        var tag = $"{StartOf(plan)}{number}:{kind}:{sum}]";
        var wasBooked = PlusContracts.IsBooked(tag);
        // The list of players never changes order. Keep the usual receipt at the end for IsBooked.
        if (sale is { } note) text += $" {SaleNote}{note.Index}:{note.Remainder}]";
        if (!wasBooked && !Book(ledger, sum, text, tag)) return false;
        Apply(plan, number, kind, sum, sale);
        if (!wasBooked) // A receipt already in the books came with its credit and letter.
        {
            Credit(plan.Seller, sum);
            if (sale is { } sold) TellSale(plan, sold.Index, sum);
            else if (PlanRules.IsOver(plan)) TellPaidOff(plan, sum);
        }
        return true;
    }

    /// <summary>Moves what the transfer budget lacks and books the payment. If it isn't in the books afterwards, both pots are as before.</summary>
    private static bool Book(BudgetLedger ledger, int sum, string text, string tag)
    {
        var (transfer, unallocated) = (ledger.TransferBudget, ledger.UnlocatedBudget);
        Exception? error = null;
        try
        {
            var missing = sum - Math.Max(0, transfer);
            if (missing > 0) (ledger.TransferBudget, ledger.UnlocatedBudget) = (transfer + missing, unallocated - missing);
            FinancesEventEngine.Instance.FinanceOperation(-sum, FinanceType.TRANSFER, $"{text} {tag}", ledger);
        }
        catch (Exception e) { error = e; } // It can come from another mod after the booking, so only the books tell whether it worked.

        var isBooked = PlusContracts.IsBooked(tag);
        if (!isBooked) (ledger.TransferBudget, ledger.UnlocatedBudget) = (transfer, unallocated);
        if (!isBooked || error != null)
            Plugin.Logger.LogError($"{(isBooked ? "A payment was booked, with an error." : "A payment could not be booked. It is tried again tomorrow.")} {tag} {error}");
        return isBooked;
    }

    /// <summary>What a booking means for the plan. A monthly payment is always all that is left of the oldest one, with its fee. Returns that payment.</summary>
    private static PlanRules.LatePart? Apply(Plan plan, int number, string kind, int sum, (int Index, int Remainder)? sale = null)
    {
        if (kind == SaleKind)
        {
            PlanRules.Lump(plan, sum);
            if (sale is { } sold)
            {
                var player = plan.Players[sold.Index];
                player.Settled = sold.Remainder == 0;
                if (player.Settled) plan.Sales.Remove(player.Id);
                else plan.Sales[player.Id] = sold.Remainder;
            }
            plan.Booked = number;
            return null;
        }
        if (kind == PayOffKind)
        {
            // A newer receipt can include fees or a smaller discount than the old file shows.
            var enough = sum >= PlanRules.PayOff(plan);
            PlanRules.Lump(plan, sum);
            if (enough) (plan.Left, plan.Next) = (0, null); // The rest was the discount.
            plan.Booked = number;
            return null;
        }
        if (kind != MonthlyKind) throw new InvalidOperationException($"Unknown kind of payment: {kind}");
        if (plan.Late.Count == 0 && plan.Left > 0) // Only from Recover, when the file is from before that day.
        {
            var after = plan.Next?.AddMonths(1);
            PlanRules.ComeDue(plan);
            // A sale had paid the rest of this payment, and Lump took that off what wasn't due yet. It must not come off twice.
            var part = plan.Late[0];
            if (sum < part.Sum)
            {
                plan.Left += part.Sum - sum;
                part.Sum = sum;
                plan.Next ??= after; // It wasn't the last one after all.
            }
        }
        var paid = plan.Late.FirstOrDefault();
        if (paid != null) plan.Late.RemoveAt(0);
        plan.Booked = number;
        return paid;
    }

    /// <summary>The seller's side, as the game does it for a transfer. A club that has closed gets nothing.</summary>
    private static void Credit(string seller, int sum)
    {
        if (DataTeams.Get(seller) is { IsDisbanded: false })
            ContractEngine.CreditSellerOfUserPurchase(new ContractOffer { TransferPrice = sum, TeamOutput = seller });
    }

    // Receipts

    /// <summary>How each receipt of this plan starts. Its number, kind and sum follow.</summary>
    private static string StartOf(Plan plan) => $"{Receipt}{plan.Offer}:";

    /// <summary>
    /// The game writes its file before ours, so after a crash its books can be ahead of the plans. Those payments are made up for in the plan without
    /// booking them again. The seller's money is in the game's file too.
    /// </summary>
    internal static void Recover()
    {
        _behind = CalendarController.IsDayBeingComputed; // The other thread may be booking right now.
        var plans = PlusContracts.Plans.Where(plan => plan.State == PlanState.Running).ToList();
        if (_behind || plans.Count == 0) return;
        var receipts = DataFinances.Club.Transactions.Snapshot().Select(booking => (Text: booking.Description ?? "", Day: LoanWatch.DateOf(booking.Date)))
            .Where(booking => booking.Text.Contains(Receipt, StringComparison.Ordinal)).ToList();
        foreach (var plan in plans)
        {
            var (start, known) = (StartOf(plan), plan.Booked);
            foreach (var (number, kind, sum, day, text) in receipts.SelectMany(booking => ReadReceipt(booking.Text, booking.Day, start)).OrderBy(receipt => receipt.Number))
            {
                if (number <= plan.Booked) continue;
                var sale = kind == SaleKind ? ReadSale(plan, text) : null;
                if (Apply(plan, number, kind, sum, sale) is not { Fee: 0 } paid || sum <= paid.Sum) continue;
                // It was paid with a fee this file knows nothing of. Counted from the payment, as the day of the fee is lost.
                var until = day.AddMonths(PlanRules.LateMonths);
                if (PlusContracts.PlanLateUntil is not { } already || already < until) PlusContracts.PlanLateUntil = until;
            }
            if (plan.Booked > known) Plugin.Logger.LogInfo($"A payment plan was {plan.Booked - known} payments behind the game's books and has caught up.");
            if (PlanRules.IsOver(plan)) PlusContracts.Plans.Remove(plan);
        }
    }

    /// <summary>The receipt, or nothing if it belongs to another plan.</summary>
    private static IEnumerable<(int Number, string Kind, int Sum, DateTime Day, string Text)> ReadReceipt(string text, DateTime day, string start)
    {
        var at = text.LastIndexOf(start, StringComparison.Ordinal);
        if (at >= 0 && text[(at + start.Length)..].Split(':') is { Length: 3 } parts && int.TryParse(parts[0], out var number)
            && int.TryParse(parts[2].TrimEnd(']'), out var sum) && sum > 0)
            yield return (number, parts[1], sum, day, text[..at]);
    }

    /// <summary>Even if the file predates the sale, the books say whose share it was and how much still waits.</summary>
    private static (int Index, int Remainder)? ReadSale(Plan plan, string text)
    {
        var at = text.LastIndexOf(SaleNote, StringComparison.Ordinal);
        if (at >= 0 && text[(at + SaleNote.Length)..].TrimEnd(' ', ']').Split(':') is { Length: 2 } parts
            && int.TryParse(parts[0], out var index) && index >= 0 && index < plan.Players.Count
            && int.TryParse(parts[1], out var rest) && rest >= 0) return (index, rest);

        // A bare receipt still pays its sum. Only settle a player we can identify.
        if (!plan.IsCore) return (0, 0);
        if (plan.Sales.Count == 1 && plan.Players.FindIndex(p => plan.Sales.ContainsKey(p.Id)) is >= 0 and var only) return (only, 0);
        Plugin.Logger.LogWarning($"No player recorded for a sale on payment plan {plan.Offer}.");
        return null;
    }

    // What a new plan is measured by

    /// <summary>The regular income of a month: sponsors, the monthly bonus and sticker money. Null without a full month. The career starts with its first booking.</summary>
    internal static int? Income()
    {
        var bookings = DataFinances.Club.Transactions.Snapshot();
        if (bookings.Count == 0) return null;
        var regular = bookings.Where(booking => booking.TypeTransaction is FinanceType.SPONSOR or FinanceType.YEAR_ORGANIZATION_BONUS or FinanceType.STICKERS
            && !Finances.IsAdvance(booking) && !Finances.IsAudience(booking)); // Neither comes every month.
        return PlanRules.Income(regular.Select(booking => (LoanWatch.DateOf(booking.Date), booking.Amount)), bookings.Min(booking => LoanWatch.DateOf(booking.Date)), Today);
    }

    /// <summary>The wages of a month, without anyone who has yet to come.</summary>
    internal static long Wages() => SkipDeals.Wages(GlobalValues.DataTeam);
}
