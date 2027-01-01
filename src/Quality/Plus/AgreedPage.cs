using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;
using UnityEngine;
using Plan = Quality.PaymentPlans.Plan;
using static Quality.CardParts;
using static Quality.TrainingPage;

namespace Quality;

/// <summary>
/// What needs attention, what is due, everyone with terms, one of them in full, and the plans still running even after someone leaves.
/// </summary>
internal static class AgreedPage
{
    private const float Below = 232f; // Where the right column goes on under the player.
    private const float Head = 38f, Pad = 10f, Row = 40f, Gap = 8f, NoticeHigh = 34f;
    private const float TableTop = 44f, Titles = 40f, TableRow = 60f, MoneyHigh = 62f;
    private const int MostCards = 3, MostDates = 5;

    /// <summary>Something about a player that can't wait long.</summary>
    /// <param name="Until">The day it is decided, or null if there is none.</param>
    /// <param name="Run">What the button does, or null if there is nothing to do here.</param>
    private sealed record Notice(string Text, string Badge, bool IsUrgent, DateTime? Until, string Caption = "", Action? Run = null);

    /// <param name="Asked">The option to buy another club asks for in an open bid.</param>
    private sealed record Member(DataPlayer Player, PlusContracts.Terms Terms, PlusContracts.LoanOption? Asked, List<Notice> Notices)
    {
        internal bool IsBorrowed => ContractEngine.IsOnLoan(Player);
        internal bool IsAcademy => DataTeams.Get(Player.TeamId) is { IsAcademy: true };
    }

    private static readonly string Name = $"{Plugin.Id}.agreed".ToLowerInvariant();
    private static ModPage _page = null!;
    private static string? _chosen; // Id of the player on the right. Null for the first one.
    private static float _scrolled;

    private static DateTime Today => LoanWatch.DateOf(GlobalValues.CurrentDate);
    private static string Day(DateTime day) => T($"{day:d MMM yyyy}");

    /// <summary>Whether Squad offers this page.</summary>
    internal static bool HasButton => PlusContracts.IsActive;

    internal static void Attach(ConfigFile file)
    {
        _page = ModPages.Add(Plugin.Id, "agreed", _ => T("Agreed terms"), Draw);
        _page.Canvas = new Vector2(Right + RightWide, High);
        file.SettingChanged += (_, changed) => { if (changed.ChangedSetting.Definition.Section == "Quality Plus") _page.Refresh(); };
        GameEvents.CareerOpened += () => (_chosen, _scrolled) = (null, 0f);
        PageButtons.Add(Plugin.Id, "squad", T("Agreed terms"), () => Show(null), () => HasButton && !SquadPage.IsShown && ContractWindow.IsOwnTeam());
        PersonMenu.Add(Plugin.Id, T("Agreed terms"), person => Show(person), person => GamePages.IsOpen && HasSomething(person));
    }

    /// <summary>Whether the page has something about this person.</summary>
    internal static bool HasSomething(DataUser person) => DataTeam.IsOwnedByUser(person.TeamId)
        && (PlusContracts.For(person) is { } terms && HasAny(terms) || Running().Exists(plan => ForPlayer(plan, person.Id)) || CoreOf(person.Id) != null);

    /// <summary>Opens the page, with this player on the right. Back leads to where the player was.</summary>
    internal static void Show(DataUser? person)
    {
        (_chosen, _scrolled) = (person?.Id, 0f);
        if (GamePages.Current != Name) _page.Open();
        _page.Refresh();
    }

    /// <summary>Whether there is something to show. Terms can also be only a higher wage for no clause.</summary>
    private static bool HasAny(PlusContracts.Terms terms) =>
        terms.Signing.Amount > 0 || terms.Title.Amount > 0 || terms.Clause.Amount > 0 || terms.Promise.Place != PlusPlace.None || terms.Option.Agreed;

    // What there is

    internal static List<Plan> Running()
    {
        var plans = new List<Plan>();
        PlusContracts.Run(() => plans.AddRange(PlusContracts.Plans.Where(p => p.State == PaymentPlans.PlanState.Running && !PlanRules.IsOver(p))));
        return plans;
    }

    internal static bool ForPlayer(Plan plan, string id) => plan.Players.Exists(p => p.Id == id && !p.Settled);

    /// <summary>The bought core this player came in, while they can't be sold, or null.</summary>
    internal static CoreBuyouts.Core? CoreOf(string id)
    {
        CoreBuyouts.Core? core = null;
        PlusContracts.Run(() => core = PlusContracts.Cores.Find(c => c.IsWithin(CoreNumbers.KeptDays) && c.Players.ContainsKey(id)));
        return core;
    }

    private static List<Member> Members(List<Plan> plans)
    {
        var asked = PlusLoans.Asked().Where(a => DataTeam.IsOwnedByUser(a.Player.TeamId)).ToList();
        var found = new List<Member>();
        foreach (var (person, terms) in PlusContracts.InUse())
            if (HasAny(terms) && DataTeam.IsOwnedByUser(person.TeamId) && person.TryCast<DataPlayer>() is { } player)
                found.Add(new(player, terms, asked.Find(a => a.Player.Id == player.Id).Option, new()));
        foreach (var (player, _, option) in asked)
            if (found.All(m => m.Player.Id != player.Id)) found.Add(new(player, new(), option, new()));
        foreach (var part in plans.SelectMany(plan => plan.Players))
            if (!part.Settled && found.All(m => m.Player.Id != part.Id) && DataPlayers.Get(part.Id) is { Retired: false, Contract: { IsContract: true } } player
                && DataTeam.IsOwnedByUser(player.TeamId)) found.Add(new(player, new(), null, new()));
        var cored = new List<string>();
        PlusContracts.Run(() => cored.AddRange(PlusContracts.Cores.Where(c => c.IsWithin(CoreNumbers.KeptDays)).SelectMany(c => c.Players.Keys)));
        foreach (var id in cored)
            if (found.All(m => m.Player.Id != id) && DataPlayers.Get(id) is { Retired: false, Contract: { IsContract: true } } player
                && DataTeam.IsOwnedByUser(player.TeamId)) found.Add(new(player, new(), null, new()));
        foreach (var member in found)
        {
            foreach (var plan in plans.Where(p => ForPlayer(p, member.Player.Id)))
                if (plan.Late.FirstOrDefault() is { } late)
                {
                    var text = T($"<b>Late payment</b> of {Deal.Money(PlanRules.Owed(plan) - plan.Left)}.");
                    if (late.Days < PlanRules.FeeDays) text += " " + T($"{PlanRules.FeePercent}% more from {Day(FeeDay(late))}.");
                    member.Notices.Add(new(text, T("Late"), true, Today));
                }
            member.Notices.AddRange(NoticesOf(member.Player, member.Terms));
            foreach (var (_, bid, _) in asked.Where(a => a.Player.Id == member.Player.Id))
                member.Notices.Add(new(T($"{bid.To?.Name ?? T("Another club")} asks for an <b>option to buy</b>."), T("Loan bid"), false, Today, T("Open email"), () => OpenEmail(bid.Email)));
            var inOrder = member.Notices.OrderBy(n => !n.IsUrgent).ThenBy(n => n.Until ?? DateTime.MaxValue).ToList();
            member.Notices.Clear();
            member.Notices.AddRange(inOrder);
        }
        var (starters, bench, academy) = Squad();
        var order = starters.Concat(bench).Concat(academy).Select(p => p.Id).ToList();
        return found.OrderBy(m => order.IndexOf(m.Player.Id) is >= 0 and var at ? at : int.MaxValue).ToList();
    }

    private static IEnumerable<Notice> NoticesOf(DataPlayer player, PlusContracts.Terms terms)
    {
        if (PersonCharacter.First(player) is { } matter)
            yield return new(matter.What, T("Agreed terms"), true, matter.Date, T("Open email"), matter.Open);
        else if (PlusPlaces.WarningEnds(terms) is { } end)
        {
            var maps = PlusPlaces.MapsOf(player);
            var missing = PlusPlaces.MapsFor(terms.Promise.Place, maps.Of) - maps.Played;
            var text = missing > 0 ? T(missing, "<b>1 map</b> short of the promise.", $"<b>{missing} maps</b> short of the promise.") : T($"Warned about the <b>promised place</b>. Decision on {Day(end)}.");
            yield return PlusPlaces.CanSettle(player) ? new(text, T("Warned"), true, end, T("Settle it"), () => PlusPlaces.AskToSettle(player, _page.Refresh)) : new(text, T("Warned"), true, end);
        }
        if (PlusClauses.BidFor(player) is { } bid)
        {
            var text = T($"<b>{DataTeams.Get(bid.Buyer)?.Name ?? T("Another club")}</b> met the clause. Decision on {Day(bid.Until)}.");
            yield return PlusClauses.LetterFor(bid) is { } letter ? new(text, T("Bid"), true, bid.Until, T("Open email"), () => OpenEmail(letter)) : new(text, T("Bid"), true, bid.Until);
        }
        if (PlusLoans.HasLetter(player) && PlusLoans.Open(player) is var (option, last) && !option.Option.Buys)
            yield return new(T($"The <b>option to buy</b> ends on {Day(last)}."), T("Option"), false, last, T("Buy"), () => PlusLoans.AskToBuy(player, _page.Refresh));
        if (PlusClauses.IsLow(player)) yield return new(T("The clause is below the <b>market value</b>."), T("Clause low"), false, null);
    }

    internal static void OpenEmail(DataEmail email) => Emails.Open(email);

    // The page

    private static void Draw(ModPage page, Panel panel)
    {
        if (!PlusContracts.IsActive)
        {
            panel.Note(PlusContracts.Status is { Length: > 0 } status ? status
                : QualityPlus.IsOnlyOffHere ? T("Quality Plus is off in this career. What was agreed rests until you switch it on.")
                : T("QP Contracts is off. What was agreed rests until you switch it on again."));
            return;
        }
        if (GlobalValues.DataTeam == null) return; // The career is closing.
        var plans = Running();
        var members = Members(plans);
        if (members.Count == 0 && plans.Count == 0)
        {
            panel.Note(T("Nobody at your club has extra terms. You can agree on them on the page for a contract offer."));
            return;
        }
        panel.Box(High, box =>
        {
            var cards = members.Where(m => m.Notices.Count > 0).OrderBy(m => !m.Notices[0].IsUrgent).ThenBy(m => m.Notices[0].Until ?? DateTime.MaxValue).Take(MostCards).ToList();
            var chosen = members.Find(m => m.Player.Id == _chosen) ?? cards.FirstOrDefault() ?? members.FirstOrDefault();
            DrawLeft(box, members, cards, chosen, plans);
            if (chosen != null) DrawChosen(box, chosen, plans.Where(p => ForPlayer(p, chosen.Player.Id)).ToList());
        });
    }

    private static void Choose(DataPlayer player)
    {
        _chosen = player.Id;
        _page.Refresh();
    }

    private static void DrawLeft(RectTransform box, List<Member> members, List<Member> cards, Member? chosen, List<Plan> plans)
    {
        const float card = 274f, squad = 460f;
        var scale = cards.Count == MostCards ? 0.8f : 1f; // Leaves room for what is due.
        if (cards.Count > 0) NativeUi.Heading(box, T("Needs attention")).Place(0f, 0f);
        for (var i = 0; i < cards.Count; i++)
        {
            var member = cards[i];
            var (first, place) = (member.Notices[0], member.Terms.Promise.Place);
            (string, ButtonColor)? promised = place != PlusPlace.None && PlusPlaces.IsOn ? (PlusPlaces.NameOf(place), ButtonColor.Green) : null;
            NativeUi.PlayerCard(box, member.Player, () => Choose(member.Player), promised, (first.Badge, first.IsUrgent ? ButtonColor.Red : ButtonColor.Yellow))
                .Place(i * card * scale, TableTop).Rect.localScale = new Vector3(scale, scale, 1f);
        }

        var due = cards.Count > 0 ? cards.Count * card * scale + 20f : 0f;
        var y = Section(box, T("Coming up"), due, 0f, Wide - due, 130f, ComingRows(members, plans));
        if (cards.Count > 0) y = squad;

        var rows = members.Where(m => cards.All(c => c.Player.Id != m.Player.Id)).ToList();
        var resting = Resting(members);
        var bottom = plans.Count == 0 ? High : High - TableTop - Titles - TableRow * plans.Count - MoneyHigh - 2f * Gap;
        if (rows.Count > 0 && chosen != null)
        {
            TrainingPage.Title(box, T("Squad"), 0f, y, Wide, resting);
            DrawTable(box, rows, chosen, y + TableTop, bottom);
            y += TableTop + Titles + rows.Count * TableRow;
        }
        else if (resting != "")
        {
            OneLine(box, resting, 15f, Muted, 0f, y, Wide, 36f, least: Least);
            y += Row;
        }
        if (plans.Count > 0) DrawPlans(box, plans, members, chosen, Math.Min(y, bottom) + Gap);
    }

    // For Squad

    /// <summary>What is agreed at the club in short: the dates first, the nearest on top, and then what stands for each player.</summary>
    internal static List<(string Label, string Value)> InShort()
    {
        if (!PlusContracts.IsActive) return new();
        var plans = Running();
        var members = Members(plans);
        var dates = Dates(members, plans);
        if (NextPayment(plans) is { } payment) dates.Add(payment);
        var rows = dates.OrderBy(d => d.Day).Select(d => (d.Label, Day(d.Day))).ToList();
        foreach (var member in members)
        {
            var (player, terms) = (member.Player, member.Terms);
            // The first row of each part says what was agreed.
            var standing = BonusRows(player, terms, plans.Where(p => ForPlayer(p, player.Id)).ToList())
                .Concat(PlusClauses.IsOn ? ClauseRows(player, terms).Take(1) : NoRows).Concat(PlusPlaces.IsOn ? PlaceRows(player, terms).Take(1) : NoRows).Concat(OptionRows(member).Take(1));
            rows.AddRange(standing.Select(row => (T($"{player.Nick}: {row.Item1}"), row.Item2)));
        }
        return rows;
    }

    /// <summary>What is agreed with one player, without the contract itself.</summary>
    internal static List<(string Label, string Value)> TermsOf(DataPlayer player)
    {
        if (!PlusContracts.IsActive) return new();
        var plans = Running();
        if (Members(plans).Find(m => m.Player.Id == player.Id) is not { } member) return new();
        plans = plans.Where(p => ForPlayer(p, player.Id)).ToList();
        return BonusRows(player, member.Terms, plans)
            .Concat(PlusClauses.IsOn ? ClauseRows(player, member.Terms) : NoRows).Concat(PlusPlaces.IsOn ? PlaceRows(player, member.Terms) : NoRows)
            .Concat(OptionRows(member)).Concat(plans.SelectMany(plan => PlanRows(plan))).ToList();
    }

    private static List<(string, string)> NoRows => new();

    private static (DateTime Day, string Label)? NextPayment(List<Plan> plans)
    {
        if (plans.Count == 0 || plans.Min(plan => plan.Next) is not { } next) return null;
        var sum = plans.Where(p => p.Next == next).Sum(p => (long)PlanRules.Due(p.Left, p.Monthly, p.Months));
        return (next, T($"Payments, {Deal.Money(sum)}"));
    }

    /// <summary>The days on which something is decided or gets more expensive, in no order.</summary>
    private static List<(DateTime Day, string Label)> Dates(List<Member> members, List<Plan> plans)
    {
        var dates = new List<(DateTime Day, string Label)>();
        foreach (var (player, terms, _, _) in members)
        {
            if (PlusPlaces.WarningEnds(terms) is { } end) dates.Add((end, T($"Maps for {player.Nick}")));
            if (PlusClauses.Decision(player) is { } decision) dates.Add((decision, T($"Bid for {player.Nick}")));
            if (PlusLoans.Open(player) is var (_, last)) dates.Add((last, T($"Option on {player.Nick}")));
        }
        foreach (var plan in plans)
            if (plan.Late.Find(part => part.Days < PlanRules.FeeDays) is { } late)
                dates.Add((FeeDay(late), T($"Late fee for {Who(plan)}")));
        return dates;
    }

    private static List<(string Label, string Value)> ComingRows(List<Member> members, List<Plan> plans)
    {
        var dates = Dates(members, plans);
        var coming = dates.OrderBy(d => d.Day).Take(MostDates).ToList();
        if (NextPayment(plans) is { } payment) coming.Add(payment);
        var rows = coming.OrderBy(d => d.Day).Select(d => (d.Label, Value: Day(d.Day))).ToList();
        if (dates.Count > MostDates) rows.Add((T(dates.Count - MostDates, "and 1 more date", $"and {dates.Count - MostDates} more dates"), ""));
        // The next tournament that pays anyone a bonus.
        foreach (var (tournament, _, _) in Home.NotStarted().Where(t => t.Own).OrderBy(t => t.Start))
        {
            // Only one of your teams can win it, so with both in it the higher sum counts.
            var sum = Math.Max(tournament.IsParticipant ? SumFor(tournament, false) : 0L, tournament.IsAcademyParticipant ? SumFor(tournament, true) : 0L);
            if (sum <= 0) continue;
            rows.Add((T($"Title bonuses, {tournament.Name}"), Deal.Money(sum)));
            break;
        }
        rows.Add((T("Operating budget"), Deal.Money(DataFinances.Club.OperationalBudget)));
        return rows;

        static long SumFor(DataTournament tournament, bool academy) => PlusTerms.BonusesFor(tournament, academy).Sum(b => (long)b.Sum);
    }

    /// <summary>One line about the terms that rest because their part is off, or nothing.</summary>
    private static string Resting(List<Member> members)
    {
        var parts = new List<string>();
        if (!PlusPlaces.IsOn && members.Exists(m => m.Terms.Promise.Place != PlusPlace.None)) parts.Add(T(PlusPlaces.Name));
        if (!PlusClauses.IsOn && members.Exists(m => m.Terms.Clause.Amount > 0)) parts.Add(T(PlusClauses.Name));
        return parts.Count == 0 ? "" : T($"Switched off and resting: {string.Join(", ", parts)}");
    }

    private static void DrawTable(RectTransform box, List<Member> members, Member chosen, float y, float bottom)
    {
        const float last = 210f;
        var height = Titles + members.Count * TableRow;
        NativeScroll? scroll = null;
        var (into, width) = (box, Wide);
        if (height > bottom - y)
        {
            scroll = NativeUi.Scroll(box, Wide, bottom - y, height).Place(0f, y);
            (into, width) = (scroll.Content, Wide - 20f); // The bar needs the rest.
        }
        var table = NativeUi.Table(into, width, new Column[]
        {
            new("", 70f), new(T("Player")) { FitText = true }, new(T("Promised place"), last, Right: true) { FitText = true }, new(T("Release clause"), last, Right: true) { FitText = true }, new(T("Contract until"), last, Right: true) { FitText = true },
        }, new TableOptions { TitleHeight = Titles, RowHeight = TableRow, FramedRows = members.Count }).Place(0f, scroll == null ? y : 0f);
        foreach (var member in members)
        {
            var (player, terms) = (member.Player, member.Terms);
            var role = RoleOf(player);
            var place = terms.Promise.Place;
            var maps = PlusPlaces.MapsOf(player);
            table.Row(new Cell[]
            {
                Cell.Player(player.Id), new(player.Nick) { Below = member.IsBorrowed ? T($"{role}, on loan") : member.IsAcademy ? T($"{role}, academy") : role },
                place == PlusPlace.None ? new Cell("-") : new Cell(PlusPlaces.NameOf(place)) { Below = !PlusPlaces.IsOn ? T("resting") : PlusPlaces.ShareOf(place) > 0 ? T($"{maps.Played} of {maps.Of} maps") : null },
                terms.Clause.Amount == 0 ? new Cell("-") : new Cell(Deal.Money(terms.Clause.Amount)) { Below = PlusClauses.IsOn ? T($"value {ValueOf(player)}") : T("resting") },
                Day(LoanWatch.DateOf(player.Contract.EndDate)),
            }, marked: player.Id == chosen.Player.Id, onClick: () =>
            {
                if (scroll != null) _scrolled = scroll.Content.anchoredPosition.y;
                Choose(player);
            });
        }
        if (scroll != null) scroll.Content.anchoredPosition = new Vector2(scroll.Content.anchoredPosition.x, _scrolled);
    }

    private static string ValueOf(DataPlayer player) => MarketValue.Of(player) is { } value ? Deal.Money(value) : MarketValue.TextOf(player);

    // Running plans belong to the club, even after the last player has left.

    private static string Who(Plan plan)
    {
        var names = plan.Players.Select(p => DataPlayers.Get(p.Id)?.Nick).Where(n => !string.IsNullOrEmpty(n));
        return string.Join(", ", names) is { Length: > 0 } who ? who : T("Former player");
    }

    private static string Club(Plan plan) => DataTeams.Get(plan.Seller)?.Name ?? T("Former club");
    private static DateTime FeeDay(PlanRules.LatePart late) => Today.AddDays(PlanRules.FeeDays - late.Days);
    private static string LastPayment(Plan plan) => plan.Next is { } next && plan.Left > 0
        ? Day(next.AddMonths(PlanRules.Count(plan.Left, plan.Monthly, plan.Months) - 1)) : T("Due now");

    private static void DrawPlans(RectTransform box, List<Plan> plans, List<Member> members, Member? chosen, float y)
    {
        const float button = 140f;
        var ledger = DataFinances.Club;
        var available = PaymentPlans.Available(ledger);
        var monthly = plans.Where(p => p.Left > 0).Sum(p => (long)p.Monthly);
        TrainingPage.Title(box, T(PaymentPlans.Name), 0f, y, Wide, T($"{Deal.Money(monthly)} a month"));
        var table = NativeUi.Table(box, Wide, new Column[]
        {
            new(T("Player")) { FitText = true }, new(T("Club"), 150f) { FitText = true },
            new(T("Each month"), 145f, Right: true) { FitText = true }, new(T("Still owed"), 145f, Right: true) { FitText = true },
            new(T("Last payment"), 150f, Right: true) { FitText = true }, new(T("State"), 115f, Right: true) { FitText = true }, new("", button),
        }, new TableOptions { TitleHeight = Titles, RowHeight = TableRow, FramedRows = plans.Count }).Place(0f, y + TableTop);
        foreach (var plan in plans)
        {
            var member = members.Find(m => ForPlayer(plan, m.Player.Id));
            var who = Who(plan);
            var sum = PlanRules.PayOff(plan);
            var owed = PlanRules.Owed(plan);
            var late = owed - plan.Left;
            table.Row(new Cell[]
            {
                new(who) { Below = plan.IsCore ? T("Core") : null }, Club(plan), Deal.Money(plan.Monthly),
                Deal.Money(owed), LastPayment(plan),
                late > 0 ? new Cell(T("Late"), Tone.Bad) { Below = Deal.Money(late) } : new Cell(T("On time")), "",
            }, marked: chosen != null && ForPlayer(plan, chosen.Player.Id), onClick: member == null ? null : () => Choose(member.Player));
            var pay = SmallButton(table.Rows[^1], T("Pay off"), () => AskToPayOff(plan, sum), ButtonColor.Cyan,
                Wide - Pad - button + Gap, (TableRow - NoticeHigh) / 2f, NoticeHigh, width: button - Gap);
            pay.Enabled = available >= sum;
            pay.Tooltip(T($"Pay off for {who}: {Deal.Money(sum)}. Available: {Deal.Money(available)}."));
        }
        // The money for the payments, in boxes like those on the page for an offer.
        var money = new[] { (T("Transfer budget"), (long)ledger.TransferBudget), (T("Unallocated"), (long)ledger.UnlocatedBudget), (T("Available"), (long)available) };
        const float wide = (Wide - 2f * Gap) / 3f;
        y += TableTop + table.Height + Gap;
        for (var i = 0; i < money.Length; i++)
        {
            var ((label, sum), x) = (money[i], i * (wide + Gap));
            Fill(box, Dim, x, y, wide, MoneyHigh);
            OneLine(box, label, 14f, Muted, x + Pad, y + 5f, wide - 2f * Pad, 22f, least: Least);
            OneLine(box, Deal.Money(sum), 20f, White, x + Pad, y + 28f, wide - 2f * Pad, 28f, bold: true, least: Least);
        }
    }

    private static void AskToPayOff(Plan plan, int sum)
    {
        if (CalendarController.Instance?.IsDayInProgress != false || CalendarController.IsDayBeingComputed) return;
        var saving = PlanRules.Owed(plan) - sum;
        ModMenu.Open(ModMenu.Window(Plugin.Id, T("Payment plan")).Choices(380f)
            .Note(T($"{Who(plan)} from {Club(plan)}"))
            .Note(T($"Pay {Deal.Money(sum)} now and the plan is over. You save {Deal.Money(saving)}."))
            .WindowAction(T("Pay off"), () =>
            {
                ModMenu.Close();
                if (!PaymentPlans.PayOff(plan, sum)) Messages.Show(T("The plan could not be paid off."));
                _page.Refresh();
            }, () => PlusContracts.IsActive && CalendarController.Instance?.IsDayInProgress == false
                && !CalendarController.IsDayBeingComputed && PaymentPlans.Available(DataFinances.Club) >= sum)
            .LastButton(T("Cancel"), () => ModMenu.Close()));
    }

    private static List<(string, string)> PlanRows(Plan plan)
    {
        var owed = PlanRules.Owed(plan);
        var rows = new List<(string, string)>
        {
            (T("Bought from"), Club(plan)), (T("Total price"), Deal.Money(plan.Total)),
            (T("Paid towards price"), Deal.Money(plan.Total - plan.Left - plan.Late.Sum(p => (long)p.Sum))),
            (T("Still owed"), Deal.Money(owed)),
        };
        if (plan.Late.Count > 0)
        {
            var late = owed - plan.Left;
            var available = PaymentPlans.Available(DataFinances.Club);
            rows.Add((T("Late"), Deal.Money(late)));
            if (available < late) rows.Add((T("Short by"), Deal.Money(late - available)));
        }
        if (plan.Next is { } next) rows.Add((T($"Due on {Day(next)}"), Deal.Money(PlanRules.Due(plan.Left, plan.Monthly, plan.Months))));
        rows.Add((T("Last payment"), LastPayment(plan)));
        rows.Add((T("Pay off now"), Deal.Money(PlanRules.PayOff(plan))));
        return rows;
    }

    // The chosen player

    private static void DrawChosen(RectTransform box, Member member, List<Plan> plans)
    {
        var (player, terms) = (member.Player, member.Terms);
        var about = member.IsAcademy ? T("Academy") : "";
        if (member.IsBorrowed) about = LoanEngine.ResolveLoanParentId(player.Contract) is { Length: > 0 } owner && DataTeams.Get(owner) is { } club ? T($"On loan from {club.Name}") : T("On loan");
        DrawButton(box, member, about);

        var sections = new List<(string Title, List<(string, string)> Rows)>
        {
            (T("Contract"), ContractRows(player, terms, plans)), (T("Release clause"), ClauseRows(player, terms)), (T("Promised place"), PlaceRows(player, terms)), (T("Option to buy"), OptionRows(member)),
        };
        sections.InsertRange(1, plans.Select(plan => (T("Payment plan"), PlanRows(plan))));
        sections.RemoveAll(s => s.Rows.Count == 0);
        // Keep the usual scale for contracts alone. A plan can add a whole page of its own.
        var height = member.Notices.Count * (NoticeHigh + Pad) + sections.Sum(s => HeightOf(s.Rows.Count));
        RectTransform column;
        float width;
        if (plans.Count > 0 && height > High - Below)
        {
            column = NativeUi.Scroll(box, RightWide, High - Below, height).Place(Right, Below).Content;
            width = RightWide - 20f;
        }
        else
        {
            var scale = Mathf.Min(1f, (High - Below) / height);
            width = RightWide / scale;
            column = Fill(box, Color.clear, Right, Below, width, height).Rect;
            column.localScale = new Vector3(scale, scale, 1f);
        }
        var y = 0f;
        foreach (var notice in member.Notices)
        {
            // Drawn like the lines under Organization on Home.
            var rgb = notice.IsUrgent ? 0xFF3B30 : 0xFFC21A;
            NativeUi.Fade(column, Hex(rgb, 0.3f)).Place(0f, y, width, NoticeHigh);
            Fill(column, Hex(rgb), 0f, y, 2f, NoticeHigh);
            Write(column, "!", 22f, Hex(rgb), 16f, y, 14f, NoticeHigh, bold: true);
            OneLine(column, notice.Text, 16f, White, 40f, y, width - 50f, NoticeHigh, least: Least);
            y += NoticeHigh + Pad;
        }
        foreach (var (title, rows) in sections) y = Section(column, title, 0f, y, width, 190f, rows);
    }

    /// <summary>The player at the top, with the one button that helps most now.</summary>
    private static void DrawButton(RectTransform box, Member member, string about)
    {
        var (player, role) = (member.Player, RoleOf(member.Player));
        if (member.Notices.Find(n => n.Run != null) is { } notice) DrawWho(box, player, "", role, about, notice.Caption, notice.Run);
        else if (PlusLoans.HasLetter(player)) // Without a notice they have said yes already.
            DrawWho(box, player, "", role, about, T("Don't buy"), () =>
            {
                PlusLoans.Choose(player, false);
                _page.Refresh();
            });
        else if (member.IsBorrowed) DrawWho(box, player, "", role, about, "", null);
        else if (DrawWho(box, player, "", role, about, T("New contract"), () =>
        {
            if (ContractWindow.WhyNot(player, alone: true) is { } now) Messages.Show(now);
            else PopupCreator.Instance.ShowOffer(player);
        }) is { } button && !GamePages.IsCovered() && ContractWindow.WhyNot(player, alone: true) is { } reason)
        {
            button.Enabled = false;
            button.Tooltip(reason);
        }
    }

    /// <param name="plans">The running payment plans for this player.</param>
    private static List<(string, string)> ContractRows(DataPlayer player, PlusContracts.Terms terms, List<Plan> plans)
    {
        var rows = new List<(string, string)> { (T("Contract until"), Day(LoanWatch.DateOf(player.Contract.EndDate))), (T("Wage a month"), Deal.Money(player.Contract.Salary)) };
        rows.AddRange(BonusRows(player, terms, plans));
        return rows;
    }

    /// <summary>What was agreed with the contract besides the wage.</summary>
    private static List<(string, string)> BonusRows(DataPlayer player, PlusContracts.Terms terms, List<Plan> plans)
    {
        var rows = new List<(string, string)>();
        if (terms.Signing.Amount > 0) rows.Add((PlusTerms.IsSigningPaid(terms) ? T("Signing bonus, paid") : T("Signing bonus"), Deal.Money(terms.Signing.Amount)));
        if (terms.Title.Amount > 0) rows.Add((T("Title bonus, tier 1 win"), Deal.Money(terms.Title.Amount)));
        if (CoreOf(player.Id) is { Bought: { } bought } core)
        {
            // A core's plan names the club itself, under "Bought from".
            if (!plans.Exists(plan => plan.IsCore)) rows.Add((T("Came in a core from"), DataTeams.Get(core.Seller)?.Name ?? T("Former club")));
            rows.Add((T("Can't be sold until"), Day(bought.AddDays(CoreNumbers.KeptDays))));
        }
        return rows;
    }

    private static List<(string, string)> ClauseRows(DataPlayer player, PlusContracts.Terms terms)
    {
        var rows = new List<(string, string)>();
        if (terms.Clause.Amount == 0) return rows;
        rows.Add((T("Release clause"), Deal.Money(terms.Clause.Amount)));
        if (!PlusClauses.IsOn)
        {
            rows.Add((T("Switched off"), T("resting")));
            return rows;
        }
        rows.Add((T("Market value"), ValueOf(player)));
        if (PlusClauses.BidFor(player) is { } bid)
        {
            rows.Add((T("Bid"), Deal.Money(bid.Fee)));
            rows.Add((T("Decision"), Day(bid.Until)));
            var (breaks, ranking) = DealSides.Ranking(player);
            rows.Add((T("World ranking if they go"), breaks ? DealSides.PlaceAfter(ranking) : T("no change")));
        }
        else if (terms.UsableFrom is { } from) rows.Add((from > Today ? T("Usable from") : T("Usable since"), Day(from)));
        return rows;
    }

    private static List<(string, string)> PlaceRows(DataPlayer player, PlusContracts.Terms terms)
    {
        var rows = new List<(string, string)>();
        var place = terms.Promise.Place;
        if (place == PlusPlace.None) return rows;
        rows.Add((T("Promised place"), PlusPlaces.NameOf(place)));
        if (!PlusPlaces.IsOn)
        {
            rows.Add((T("Switched off"), T("resting")));
            return rows;
        }
        if (PlusPlaces.ShareOf(place) is not (> 0 and var share)) return rows;
        var maps = PlusPlaces.MapsOf(player);
        var end = PlusPlaces.WarningEnds(terms);
        rows.Add((end != null ? T("Maps since the warning") : T("Maps, last 8 weeks"), maps.Of == 0 ? T("none yet") : T($"{maps.Played} of {maps.Of}")));
        rows.Add((T("Maps promised"), maps.Of == 0 ? $"{share}%" : T($"{PlusPlaces.MapsFor(place, maps.Of)} of {maps.Of}")));
        if (end is not { } until) return rows;
        rows.Add((T("Time until"), Day(until)));
        if (PlusClauses.Has(terms)) rows.Add((T("Clause if broken"), Deal.Money(PlusPlaces.ClauseIfBroken(terms))));
        return rows;
    }

    private static List<(string, string)> OptionRows(Member member)
    {
        var rows = new List<(string, string)>();
        if (member.Terms.Option is { Agreed: true } option)
        {
            rows.Add((T("Price to buy"), Deal.Money(option.Price)));
            rows.Add((T("Last day"), Day(LoanWatch.DateOf(member.Player.Contract.EndDate))));
            rows.Add((T("Contract if you buy"), T($"{PlusNumbers.OptionMonths} months at ${PlusLoans.WageFor(member.Player.Contract.Salary):N0}")));
            if (option.Buys) rows.Add((T("Your choice"), T("Buy")));
        }
        else if (member.Asked is { } asked)
        {
            rows.Add((T("Price to buy"), Deal.Money(asked.Asked)));
            rows.Add((T("Fee for you"), Deal.Money(asked.Fee)));
        }
        return rows;
    }

    private static float HeightOf(int rows) => Head + rows * Row + 2f * Pad + Gap;

    /// <summary>A heading with a frame of plain rows below it, as on Home. Returns where the next one starts.</summary>
    private static float Section(Transform into, string title, float x, float y, float width, float value, List<(string Label, string Value)> rows)
    {
        NativeUi.Heading(into, title).Place(x, y);
        var frame = NativeUi.Panel(into).Place(x, y + Head, width, rows.Count * Row + 2f * Pad);
        Panel.DrawIn(Fill(frame.Rect, Color.clear, Pad, Pad, width - 2f * Pad, rows.Count * Row).Rect, panel =>
        {
            panel.Table(new Column("") { FitText = true }, new Column("", value, Right: true) { FitText = true });
            // A worse world ranking is in red.
            foreach (var (label, words) in rows) panel.Row(new Cell[] { new(label, Tone.Soft), label == T("World ranking if they go") && words != T("no change") ? new Cell(words, Tone.Bad) : words });
        });
        return y + HeightOf(rows.Count);
    }
}
