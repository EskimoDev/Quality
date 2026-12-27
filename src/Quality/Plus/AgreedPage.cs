using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;
using UnityEngine;
using static Quality.CardParts;
using static Quality.TrainingPage;

namespace Quality;

/// <summary>
/// The page with everything that is agreed with your players: what needs attention, what is due, everyone with terms, and one of them in full. It
/// only shows what the other parts of QP Contracts know, and its one button opens what is there already.
/// </summary>
internal static class AgreedPage
{
    private const float Below = 232f; // Where the right column goes on under the player.
    private const float Head = 38f, Pad = 10f, Row = 40f, Gap = 8f, NoticeHigh = 34f;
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

    internal static void Attach(ConfigFile file)
    {
        _page = ModPages.Add(Plugin.Id, "agreed", _ => T("Agreed terms"), Draw);
        _page.Canvas = new Vector2(Right + RightWide, High);
        file.SettingChanged += (_, changed) => { if (changed.ChangedSetting.Definition.Section == "Quality Plus") _page.Refresh(); };
        GameEvents.CareerOpened += () => (_chosen, _scrolled) = (null, 0f);
        PageButtons.Add(Plugin.Id, "squad", T("Agreed terms"), () => Show(null), () => PlusContracts.IsActive && ContractWindow.IsOwnTeam());
        PersonMenu.Add(Plugin.Id, T("Agreed terms"), person => Show(person), person => GamePages.IsOpen && DataTeam.IsOwnedByUser(person.TeamId) && PlusContracts.For(person) is { } terms && HasAny(terms));
    }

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

    private static List<Member> Members()
    {
        var asked = PlusLoans.Asked().Where(a => DataTeam.IsOwnedByUser(a.Player.TeamId)).ToList();
        var found = new List<Member>();
        foreach (var (person, terms) in PlusContracts.InUse())
            if (HasAny(terms) && DataTeam.IsOwnedByUser(person.TeamId) && person.TryCast<DataPlayer>() is { } player)
                found.Add(new(player, terms, asked.Find(a => a.Player.Id == player.Id).Option, new()));
        foreach (var (player, _, option) in asked)
            if (found.All(m => m.Player.Id != player.Id)) found.Add(new(player, new(), option, new()));
        foreach (var member in found)
        {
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

    /// <summary>Opens an email as a click on its row does, on the new Mail page and on the game's own.</summary>
    internal static void OpenEmail(DataEmail email)
    {
        if (CalendarController.Instance is { IsDayInProgress: true }) return; // The day may be adding emails right now.
        if (GamePages.Current == "inbox" || GamePages.Open("inbox")) MainWindows._instance._currentWindow?.TryCast<InboxWindow>()?.ClickEmail(email);
    }

    // The page

    private static void Draw(ModPage page, Panel panel)
    {
        if (!PlusContracts.IsActive)
        {
            panel.Note(PlusContracts.Status is { Length: > 0 } status ? status : T("QP Contracts is off. What was agreed rests until you switch it on again."));
            return;
        }
        if (GlobalValues.DataTeam == null) return; // The career is closing.
        var members = Members();
        if (members.Count == 0)
        {
            panel.Note(T("Nobody at your club has extra terms. You can agree on them on the page for a contract offer."));
            return;
        }
        panel.Box(High, box =>
        {
            var cards = members.Where(m => m.Notices.Count > 0).OrderBy(m => !m.Notices[0].IsUrgent).ThenBy(m => m.Notices[0].Until ?? DateTime.MaxValue).Take(MostCards).ToList();
            var chosen = members.Find(m => m.Player.Id == _chosen) ?? cards.FirstOrDefault() ?? members[0];
            DrawLeft(box, members, cards, chosen);
            DrawChosen(box, chosen);
        });
    }

    private static void Choose(DataPlayer player)
    {
        _chosen = player.Id;
        _page.Refresh();
    }

    private static void DrawLeft(RectTransform box, List<Member> members, List<Member> cards, Member chosen)
    {
        const float card = 274f, top = 44f, squad = 460f;
        var scale = cards.Count == MostCards ? 0.8f : 1f; // Leaves room for what is due.
        if (cards.Count > 0) NativeUi.Heading(box, T("Needs attention")).Place(0f, 0f);
        for (var i = 0; i < cards.Count; i++)
        {
            var member = cards[i];
            var (first, place) = (member.Notices[0], member.Terms.Promise.Place);
            (string, ButtonColor)? promised = place != PlusPlace.None && PlusPlaces.IsOn ? (PlusPlaces.NameOf(place), ButtonColor.Green) : null;
            NativeUi.PlayerCard(box, member.Player, () => Choose(member.Player), promised, (first.Badge, first.IsUrgent ? ButtonColor.Red : ButtonColor.Yellow))
                .Place(i * card * scale, top).Rect.localScale = new Vector3(scale, scale, 1f);
        }

        var due = cards.Count > 0 ? cards.Count * card * scale + 20f : 0f;
        var y = Section(box, T("Coming up"), due, 0f, Wide - due, 130f, ComingRows(members));
        if (cards.Count > 0) y = squad;

        var rows = members.Where(m => cards.All(c => c.Player.Id != m.Player.Id)).ToList();
        var resting = Resting(members);
        if (rows.Count > 0)
        {
            TrainingPage.Title(box, T("Squad"), 0f, y, Wide, resting);
            DrawTable(box, rows, chosen, y + top);
        }
        else if (resting != "") OneLine(box, resting, 15f, Muted, 0f, y, Wide, 36f, least: Least);
    }

    private static List<(string Label, string Value)> ComingRows(List<Member> members)
    {
        var dates = new List<(DateTime Day, string Label)>();
        foreach (var (player, terms, _, _) in members)
        {
            if (PlusPlaces.WarningEnds(terms) is { } end) dates.Add((end, T($"Maps for {player.Nick}")));
            if (PlusClauses.Decision(player) is { } decision) dates.Add((decision, T($"Bid for {player.Nick}")));
            if (PlusLoans.Open(player) is var (_, last)) dates.Add((last, T($"Option on {player.Nick}")));
        }
        var rows = dates.OrderBy(d => d.Day).Take(MostDates).Select(d => (d.Label, Value: Day(d.Day))).ToList();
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

    private static void DrawTable(RectTransform box, List<Member> members, Member chosen, float y)
    {
        const float titles = 40f, row = 60f, last = 210f;
        var height = titles + members.Count * row;
        NativeScroll? scroll = null;
        var (into, width) = (box, Wide);
        if (height > High - y)
        {
            scroll = NativeUi.Scroll(box, Wide, High - y, height).Place(0f, y);
            (into, width) = (scroll.Content, Wide - 20f); // The bar needs the rest.
        }
        var table = NativeUi.Table(into, width, new Column[]
        {
            new("", 70f), new(T("Player")) { FitText = true }, new(T("Promised place"), last, Right: true) { FitText = true }, new(T("Release clause"), last, Right: true) { FitText = true }, new(T("Contract until"), last, Right: true) { FitText = true },
        }, new TableOptions { TitleHeight = titles, RowHeight = row, FramedRows = members.Count }).Place(0f, scroll == null ? y : 0f);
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

    // The chosen player

    private static void DrawChosen(RectTransform box, Member member)
    {
        var (player, terms) = (member.Player, member.Terms);
        var about = member.IsAcademy ? T("Academy") : "";
        if (member.IsBorrowed) about = LoanEngine.ResolveLoanParentId(player.Contract) is { Length: > 0 } owner && DataTeams.Get(owner) is { } club ? T($"On loan from {club.Name}") : T("On loan");
        DrawButton(box, member, about);

        var sections = new List<(string Title, List<(string, string)> Rows)>
        {
            (T("Contract"), ContractRows(player, terms)), (T("Release clause"), ClauseRows(player, terms)), (T("Promised place"), PlaceRows(player, terms)), (T("Option to buy"), OptionRows(member)),
        };
        sections.RemoveAll(s => s.Rows.Count == 0);
        // With everything at once it is a little higher than the page, and then all of it gets smaller.
        var height = member.Notices.Count * (NoticeHigh + Pad) + sections.Sum(s => HeightOf(s.Rows.Count));
        var scale = Mathf.Min(1f, (High - Below) / height);
        var width = RightWide / scale;
        var column = Fill(box, Color.clear, Right, Below, width, height).Rect;
        column.localScale = new Vector3(scale, scale, 1f);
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

    private static List<(string, string)> ContractRows(DataPlayer player, PlusContracts.Terms terms)
    {
        var rows = new List<(string, string)> { (T("Contract until"), Day(LoanWatch.DateOf(player.Contract.EndDate))), (T("Wage a month"), Deal.Money(player.Contract.Salary)) };
        if (terms.Signing.Amount > 0) rows.Add((PlusTerms.IsSigningPaid(terms) ? T("Signing bonus, paid") : T("Signing bonus"), Deal.Money(terms.Signing.Amount)));
        if (terms.Title.Amount > 0) rows.Add((T("Title bonus, tier 1 win"), Deal.Money(terms.Title.Amount)));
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
            foreach (var (label, words) in rows) panel.Row(new Cell[] { new(label, Tone.Soft), words });
        });
        return y + HeightOf(rows.Count);
    }
}
