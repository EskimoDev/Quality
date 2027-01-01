using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using static Quality.CardParts;
using static Quality.TrainingPage;

namespace Quality;

/// <summary>
/// A page for an offer from or to another club: the player, the talks with your answer, and what the deal changes. The answer goes through the
/// game's own form, and the page itself changes nothing. While the player types, only the sums that depend on it are drawn again.
/// </summary>
internal sealed class DealPage
{
    // The game's page is 1617 by 980.
    private const float Top = 8f, High = 964f, LeftWide = 358f, Middle = 380f, MiddleWide = 562f, Beside = 964f, BesideWide = 653f, Pad = DealSides.Pad, Room = MiddleWide - 2f * Pad;

    /// <summary>A part of the page that is drawn again alone.</summary>
    private sealed class Area
    {
        private readonly RectTransform _into;
        private readonly Rect _at;
        private readonly Action<RectTransform> _draw;
        private NativePart? _part;

        internal RectTransform Into => _into;

        internal Area(RectTransform into, float x, float y, float width, float height, Action<RectTransform> draw)
        {
            (_into, _at, _draw) = (into, new Rect(x, y, width, height), draw);
            Draw();
        }

        internal void Draw()
        {
            _part?.Remove();
            _part = Fill(_into, Color.clear, _at.x, _at.y, _at.width, _at.height);
            _draw(_part.Rect);
        }
    }

    /// <summary>"Offers on their own page". The contract page goes by it too while QP Contracts is off.</summary>
    internal static ConfigEntry<bool> Switch { get; private set; } = null!;

    private readonly ConfigEntry<bool> _on;
    private readonly ModPage _page;
    private Deal? _deal;
    private Area? _sums, _cards, _hint, _changes, _budget;
    private NativeControl<int>? _dates;
    private List<DateTime> _days = new();
    private TMP_InputField? _fee, _months;
    private bool _isTyping;
    private float _cardHigh; // Both cards. During one offer they only grow, so that nothing below jumps back while the player types.
    private bool _isTight; // With a payment plan the two cards are beside each other, which leaves the room for the plan.
    private (OfferWindow.Card Scout, OfferWindow.Card Cfo, string Warning) _seen;

    internal DealPage(ConfigFile file)
    {
        Switch = _on = file.Bind("Contracts", "OfferPage", true, "Opens transfer offers, and contract offers to players, on a page of their own instead of in the game's window. With QP Contracts on, contract offers always do.");
        _page = ModPages.Add(Plugin.Id, "offer", TitleOf, Draw);
        (_page.Canvas, _page.Work) = (new Vector2(1617f, 980f), Follow);
        OfferPages.Use(_page, () => _on.Value);
        OfferCard.Register(_on);
        GameEvents.Signed += _ => Deal.Forget();
        GameEvents.CareerOpened += () => { _deal = null; Deal.Forget(); };
    }

    internal void AddRow() => ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Contracts"))
        .Toggle(T("Offers on their own page"), _on, T("Transfer emails and the button on a player's page open a page with the player, the talks and what the deal changes. The email compares the sum with the market value. Turn it off to get the game's own window and email back.")
            + " " + T("Contract offers to players open on a page too. With QP Contracts on they always do."));

    private static string TitleOf(ModPage page) => page.Player is not { } player ? T("Transfer offer")
        : DataTeam.IsOwnedByUser(player.TeamId ?? "") ? T($"Transfer offer for {player.Nick}") : T($"Your offer for {player.Nick}");

    private void Draw(ModPage page, Panel panel)
    {
        (_sums, _cards, _hint, _changes, _budget, _dates, _fee, _months) = (null, null, null, null, null, null, null, null);
        if (page.Player is not { } player || OfferPages.For(page) is not { } form)
        {
            _deal = null;
            panel.Note(T("There is no open offer here now."));
            return;
        }
        if (_deal?.Form != form) (_deal, _cardHigh, _isTyping) = (new Deal(player, form), 0f, false);
        var deal = _deal;
        PaymentPlans.Begin(deal);
        panel.Box(980f, box =>
        {
            DealSides.DrawPlayer(Column(box, 0f, LeftWide), deal, LeftWide);
            DrawTalks(Column(box, Middle, MiddleWide), deal);
            var side = Column(box, Beside, BesideWide);
            var ahead = DealSides.LookAhead(deal);
            const float wide = BesideWide - 2f * Pad;
            Title(side, T("What changes"), Pad, 10f, wide, ahead.Agreed.Any ? T("with the deals already agreed") : "");
            var high = 0f;
            _changes = new(side, Pad, 50f, wide, 1f, into => high = DealSides.DrawChanges(into, ahead, wide));
            _budget = new(side, Pad, 50f, wide, 1f, into => DealSides.DrawBudget(into, ahead, wide));
            var inside = Fill(side, Color.clear, Pad, 0f, wide, 1f).Rect;
            var end = DealSides.DrawOthers(inside, deal, 50f + high + 20f, wide);
            DealSides.DrawClub(inside, deal, end + 20f, wide);
        });
        if (_isTyping && _fee is { } input && input != null)
        {
            // The page was drawn again in the middle of a number.
            input.onFocusSelectAll = false;
            input.ActivateInputField();
            input.MoveTextEnd(false);
        }
    }

    private static RectTransform Column(RectTransform box, float x, float width)
    {
        NativeUi.Panel(box).Place(x, Top, width, High);
        return Fill(box, Color.clear, x, Top, width, High).Rect;
    }

    /// <summary>Runs every frame while the page is open. The game fills in its cards a moment later, and some of them only after a text is loaded.</summary>
    private bool Follow()
    {
        if (_deal is not { } deal || !deal.Form.IsOpen)
        {
            if (OfferPages.For(_page) != null) _page.Refresh();
            return true;
        }
        _isTyping = _fee != null && _fee.isFocused;
        PaymentPlans.Settle(deal); // The field takes nothing in its first frame, nor while a question of the game's is open.
        if (Time.frameCount % 5 != 0 || !deal.Form.Ready) return true;
        var now = (deal.Form.Scout, deal.Form.Cfo, deal.Form.Warning);
        if (now == _seen || Input.GetMouseButton(0) || Input.GetMouseButtonUp(0)) return true; // A button that is drawn again while it is pressed loses the click.
        if (_cards != null && !_isTight && CardHeight(_cards.Into, deal) > _cardHigh)
        {
            // What follows them has to move. Months that are being typed would be lost, so that waits until the field is left.
            if (_months == null || !_months.isFocused) _page.Refresh();
            return true;
        }
        _seen = now;
        _sums?.Draw(); // The scout's estimate is in there too.
        _cards?.Draw();
        _hint?.Draw();
        return true;
    }

    // The talks

    private void DrawTalks(RectTransform into, Deal deal)
    {
        _seen = (deal.Form.Scout, deal.Form.Cfo, deal.Form.Warning);
        var steps = deal.Steps();
        var last = steps.LastOrDefault(s => s.Day != null)?.Day;
        Title(into, deal.IsSelling ? T("The offer") : deal.Offer != null ? T("Their answer") : T("New offer"), Pad, 10f, Room, deal.Offer != null && last is { } day ? T($"{day:d MMMM yyyy}") : "");

        const float club = 248f;
        var (buyer, seller) = deal.IsSelling ? (deal.Other, deal.Mine) : (deal.Mine, deal.Other);
        DrawTeam(into, buyer, isBuyer: true, Pad, club);
        Write(into, ">", 26f, Muted, Pad + club, 52f, Room - 2f * club, 52f, TextAlignmentOptions.Midline);
        DrawTeam(into, seller, isBuyer: false, Pad + Room - club, club);

        _sums = new(into, Pad, 118f, Room, 154f, area => DrawSums(area, deal));

        Title(into, T("Offers so far"), Pad, 280f, Room);
        if (steps.Count == 0) Lines(into, T("None yet. This is the first one."), 15f, Muted, Pad, 318f, Room, 28f);
        var y = 318f;
        _isTight = PaymentPlans.IsShown(deal) || ClubPlans.OpenFor(deal) != null;
        foreach (var step in steps.TakeLast(_isTight ? 2 : 3)) // Your last bid and their answer. The plan needs the room below.
        {
            const float date = 104f, name = 190f, until = 130f, row = 28f;
            OneLine(into, step.Day is { } on ? T($"{on:d MMM yyyy}") : "", 14f, Muted, Pad, y, date, row, least: Least);
            var by = DealSides.Short(into, step.By?.Name ?? "", 16f, LinkBlue, Pad + date, y, name, row);
            if (step.By is { } team) AsLink(by, () => GamePages.OpenTeam(team));
            if (step.Until is { } end) OneLine(into, T($"until {end:d MMMM}"), 14f, Muted, Pad + date + name, y, until, row, least: Least);
            else if (step.Months > 0 && PaymentPlans.IsOn) OneLine(into, T($"Over {step.Months} months"), 14f, Muted, Pad + date + name, y, until, row, least: Least).Rect.name = "Bid plan";
            OneLine(into, Deal.Money(step.Sum), 16f, White, Pad + Room - 100f, y, 100f, row, TextAlignmentOptions.MidlineRight, bold: true, least: Least);
            y += row;
        }

        y = Math.Max(y, 346f) + 12f; // At least one line.
        _cardHigh = Mathf.Max(_cardHigh, CardHeight(into, deal));
        var tall = _cardHigh;
        _cards = new(into, Pad, y, Room, 1f, area =>
        {
            if (_isTight)
            {
                DrawSmallCard(area, StaffRole.Scout, deal.Form.Scout, 0f);
                DrawSmallCard(area, StaffRole.CFO, deal.Form.Cfo, SmallWide + 10f);
                return;
            }
            DrawCard(area, StaffRole.Scout, deal.Form.Scout, 0f, tall);
            DrawCard(area, StaffRole.CFO, deal.Form.Cfo, tall + 10f, tall);
        });

        // With a plan, at most: 386 here, 118 for the cards, 12, 38 for the title, 120 for two lines of fields and 232 for the plan. That is 906, and the glow of the buttons starts there.
        y += (_isTight ? SmallHigh : 2f * tall + 10f) + 12f;
        Title(into, deal.Offer == null ? T("Your offer") : T("Your answer"), Pad, y, Room);
        y = DrawAnswer(into, deal, y + 38f);
        _hint = new(into, Pad, y, Room, 1f, area => DrawHint(area, deal));

        const float button = (Room - 12f) / 2f, buttons = 914f, height = 40f;
        SmallButton(into, T("Send"), Send, ButtonColor.Green, Pad + Room - button, buttons, height, 17f, button);
        if (!deal.Form.CanDecline) return;
        var notice = deal.Offer != null && PersonCharacter.BringsNotice(deal.Offer.Offer);
        SmallButton(into, notice ? T("Decline: 4 weeks to fix it") : T("Decline"), Decline, ButtonColor.Grey, Pad, buttons, height, 17f, button);
        if (deal.IsSelling && deal.Other is { } bidder) OneLine(into, T($"If you decline, {bidder.Name} won't deal with you for a while."), 14f, Mid, Pad, buttons - 30f, Room, 24f, least: Least);
    }

    private static void DrawTeam(RectTransform into, DataTeam? team, bool isBuyer, float x, float width)
    {
        if (team == null) return;
        const float logo = 48f, y = 52f;
        NativeUi.Logo(into, team, open: true).PlaceInMiddle(x, y + 2f, logo, logo);
        AsLink(Lines(into, team.Name, 17f, LinkBlue, x + logo + 10f, y, width - logo - 10f, 38f), () => GamePages.OpenTeam(team));
        var place = TeamPage.PlaceOf(team);
        var about = place == 0 ? isBuyer ? T("Buyer") : T("Seller") : isBuyer ? T($"Buyer, ranked #{place}") : T($"Seller, ranked #{place}");
        OneLine(into, about, 14f, Muted, x + logo + 10f, y + 38f, width - logo - 10f, 20f, least: Least);
    }

    /// <summary>The large sum with the difference to the market value, and what else it is measured against.</summary>
    private static void DrawSums(RectTransform into, Deal deal)
    {
        const float large = 84f, small = 62f, gap = 8f;
        Fill(into, Dim, 0f, 0f, Room, large);
        var (club, sum) = (deal.Other?.Name ?? "", deal.Price ?? deal.Fee);
        var label = deal.Offer != null && PaymentPlans.IsChosen(deal) ? T($"{club} ask, in cash") : deal.Offer != null ? Deal.LabelOf(club, deal.IsSelling, deal.IsLoan) : deal.IsLoan ? T("Your offer, loan fee") : T("Your offer");
        OneLine(into, label, 15f, Muted, 14f, 6f, Room - 28f, 24f, least: Least);
        OneLine(into, sum is { } fee ? Deal.Money(fee) : "-", 36f, White, 14f, 30f, 222f, 48f, bold: true);
        OneLine(into, Deal.Compare(sum, deal.Value, deal.IsLoan), 16f, Ink, 240f, 30f, Room - 254f, 48f, TextAlignmentOptions.MidlineRight, least: Least);

        var tiles = new List<(string Label, string Value)>();
        if (!deal.IsLoan) tiles.Add((T("Market value"), deal.Value is { } value ? Deal.Money(value) : "?"));
        if (Deal.EstimateIn(deal.Form.Scout.Summary) is { Length: > 0 } estimate) tiles.Add((T("Scout's estimate"), estimate));
        if (deal.IsSelling && Deal.PaidFor(deal.Player) is { } paid) tiles.Add((T($"You paid in {paid.Day.Year}"), Deal.Money(paid.Fee)));
        if (!deal.IsSelling && deal.Offer is { } answer) tiles.Add((T("Your last offer"), Deal.Money(PaymentPlans.OfferedIn(answer.Offer))));
        for (var i = 0; i < tiles.Count; i++)
        {
            var width = (Room - gap * (tiles.Count - 1)) / tiles.Count;
            var x = i * (width + gap);
            Fill(into, Dim, x, large + gap, width, small);
            OneLine(into, tiles[i].Label, 14f, Muted, x + 10f, large + gap + 5f, width - 20f, 22f, least: Least);
            OneLine(into, tiles[i].Value, 20f, White, x + 10f, large + gap + 28f, width - 20f, 28f, bold: true, least: Least);
        }
    }

    private const float Face = 50f, CardPad = 8f, NameHigh = 24f, CardWords = Room - Face - 3f * CardPad - 4f;

    /// <summary>How high both cards have to be for the one that says more.</summary>
    private static float CardHeight(RectTransform into, Deal deal)
    {
        return Mathf.Max(Of(deal.Form.Scout), Of(deal.Form.Cfo)) + 2f * CardPad;

        float Of(OfferWindow.Card card) => card.NoStaff != "" ? Face : Mathf.Max(Face, NameHigh + SummaryHeight(into, card) + AdviceHeight(into, card));
    }

    private static float SummaryHeight(RectTransform into, OfferWindow.Card card) => Needed(into, card.Summary, 15f, true, CardWords, 42f);
    private static float AdviceHeight(RectTransform into, OfferWindow.Card card) => Needed(into, card.Advice, 14f, false, CardWords, 38f);

    /// <summary>The height a text takes, up to the most there is for it.</summary>
    private static float Needed(RectTransform into, string text, float size, bool bold, float width, float most)
    {
        if (text == "") return 0f;
        var part = Label(into, text, size, White, bold);
        var high = Mathf.Min(most, HeightOf(part, width) + 1f);
        part.Remove();
        return high;
    }

    /// <summary>What the game's own card in its window says.</summary>
    private static void DrawCard(RectTransform into, StaffRole role, OfferWindow.Card card, float y, float height)
    {
        Fill(into, Dim, 0f, y, Room, height);
        if (DataStaffs.GetMyStaffByRole(role) is not { } person || card.NoStaff != "")
        {
            const float find = 160f;
            var none = card.NoStaff != "" ? card.NoStaff : role == StaffRole.Scout ? T("You have no scout.") : T("You have no CFO.");
            Lines(into, none, 15f, Ink, CardPad + 4f, y + CardPad, Room - find - 3f * CardPad - 4f, height - 2f * CardPad);
            SmallButton(into, card.Search != "" ? card.Search : T("Find one"), () => GamePages.FindStaff(role), ButtonColor.Cyan, Room - find - CardPad, y + (height - 32f) / 2f, 32f, 14f, find);
            return;
        }
        const float x = Face + 2f * CardPad + 4f, title = 160f;
        NativeUi.Face(into, person, Face).Place(CardPad, y + (height - Face) / 2f);
        y += CardPad;
        DealSides.Short(into, FullName(person), 16f, White, x, y, CardWords - title, NameHigh, bold: true);
        OneLine(into, role == StaffRole.Scout ? T("Scout") : T("CFO"), 14f, Muted, x + CardWords - title, y, title, NameHigh, TextAlignmentOptions.MidlineRight, least: Least);
        var (summary, advice) = (SummaryHeight(into, card), AdviceHeight(into, card));
        if (summary > 0f) Lines(into, $"<b>{card.Summary}</b>", 15f, White, x, y + NameHigh, CardWords, summary);
        if (advice > 0f) Lines(into, card.Advice, 14f, Muted, x, y + NameHigh + summary, CardWords, advice);
    }

    private const float SmallWide = (Room - 10f) / 2f, SmallHigh = 118f;

    /// <summary>The same card in half the width, always as high. The words have room for four lines below the face and the name.</summary>
    private static void DrawSmallCard(RectTransform into, StaffRole role, OfferWindow.Card card, float x)
    {
        const float pad = 8f, face = 34f, top = 6f, words = top + face + 2f, width = SmallWide - 2f * pad, height = SmallHigh - words - 4f;
        Fill(into, Dim, x, 0f, SmallWide, SmallHigh);
        x += pad;
        if (DataStaffs.GetMyStaffByRole(role) is not { } person || card.NoStaff != "")
        {
            const float find = 160f, button = 32f;
            Text(card.NoStaff != "" ? card.NoStaff : role == StaffRole.Scout ? T("You have no scout.") : T("You have no CFO."), Ink, top, SmallHigh - button - pad - top - 4f);
            SmallButton(into, card.Search != "" ? card.Search : T("Find one"), () => GamePages.FindStaff(role), ButtonColor.Cyan, x, SmallHigh - button - pad, button, 14f, find);
            return;
        }
        NativeUi.Face(into, person, face).Place(x, top);
        DealSides.Short(into, FullName(person), 15f, White, x + face + pad, top, width - face - pad, 18f, bold: true);
        OneLine(into, role == StaffRole.Scout ? T("Scout") : T("CFO"), 14f, Muted, x + face + pad, top + 18f, width - face - pad, 16f, least: Least);
        var said = card.Summary == "" ? card.Advice : card.Advice == "" ? $"<b>{card.Summary}</b>" : $"<b>{card.Summary}</b>\n{Tag(Muted)}{card.Advice}</color>";
        if (said != "") Text(said, White, words, height);

        // What still doesn't fit ends in dots, and is in the tooltip.
        void Text(string text, Color color, float y, float high)
        {
            var part = Lines(into, text, 14f, color, x, y, width, high);
            if (HeightOf(part, width) <= high) return;
            Tmp(part).overflowMode = TextOverflowModes.Ellipsis;
            part.Tooltip(text);
        }
    }

    // Your answer

    /// <summary>
    /// The fields one after the other, four in a line. More can follow the last one without moving the others. With a payment plan its two fields have
    /// the second line to themselves.
    /// </summary>
    /// <returns>Where they end.</returns>
    private float DrawAnswer(RectTransform into, Deal deal, float y)
    {
        const float gap = 10f, each = 60f, label = 20f;
        var form = deal.Form;
        var fields = new List<(string Label, Action<RectTransform, float> Draw)>
        {
            (deal.IsLoan ? T("Loan fee") : T("Fee"), (box, width) => DrawFee(box, deal, width)),
            (T("Transfer date"), (box, width) => DrawDate(box, deal, width)),
            (T("Contract type"), (box, width) =>
            {
                var types = new[] { TypeContract.FULLTIME, TypeContract.LOAN }.Where(form.Allows).ToList();
                if (types.Count < 2) OneLine(box, NameOf(form.Type), 17f, White, 0f, 0f, width, 34f);
                else SmallList(box, types.Select(t => NameOf(t)).ToList(), types.IndexOf(form.Type), i => Set(() => form.Type = types[i]), 0f, 0f, width, 34f).Rect.name = "Offer type";
            }),
        };
        if (deal.IsLoan) fields.Add((T($"Months, {form.MinLoanMonths} to {form.MaxLoanMonths}"), (box, width) =>
        {
            if (!form.CanSetLength) { OneLine(box, form.LoanMonths, 17f, White, 0f, 0f, width, 34f); return; }
            NativeControl<string>? field = null;
            field = NativeUi.TextBox(box, form.LoanMonths, months => SetMonths(deal, field!, months)).Place(0f, 0f, width, 34f);
            field.Rect.name = "Offer months";
            _months = field.Rect.GetComponent<TMP_InputField>();
        }));
        if (form.CanChooseDestination && PaymentPlans.IsChosen(deal)) fields.Add((T("Joins"), (box, width) =>
            OneLine(box, T("Main team"), 17f, White, 0f, 0f, width, 34f, least: Least).Tooltip(T("A payment plan is only for players of the main team."))));
        else if (form.CanChooseDestination) fields.Add((T("Joins"), (box, width) =>
            SmallList(box, new[] { T("Main team"), T("Academy") }, form.Academy ? 1 : 0, i => Set(() => form.Academy = i == 1), 0f, 0f, width, 34f).Rect.name = "Offer destination"));

        PlusClauses.AddRow(deal, fields);
        PlusLoans.AddRows(deal, fields);
        var widths = new[] { 120f, 150f, 112f, 114f }; // With the gaps as wide as the column.
        // There is no third line then. "Joins" is fixed to the main team, so it gives way to a release clause.
        if (_isTight && fields.Count > widths.Length) fields.RemoveAt(widths.Length - 1);
        var plan = _isTight ? fields.Count : int.MaxValue; // The first field of the plan.
        PaymentPlans.AddRows(deal, fields);
        var x = Pad;
        for (var i = 0; i < fields.Count; i++)
        {
            if (i == plan || i > 0 && i < plan && i % widths.Length == 0) (x, y) = (Pad, y + each);
            var width = i >= plan ? (Room - gap) / 2f : widths[i % widths.Length];
            if (i < plan && i == fields.Count - 1) width = Mathf.Clamp(Pad + Room - x, width, 180f); // The words are longer in other languages.
            OneLine(into, fields[i].Label, 14f, Muted, x, y, width, label, least: Least);
            fields[i].Draw(Fill(into, Color.clear, x, y + label, width, 34f).Rect, width);
            x += width + gap;
        }
        return y + each;
    }

    private static string NameOf(TypeContract type) => type == TypeContract.LOAN ? T("Loan") : T("Full time");

    private void DrawFee(RectTransform box, Deal deal, float width)
    {
        Write(box, "$", 18f, Muted, 0f, 0f, 16f, 34f);
        var field = NativeUi.TextBox(box, _isTyping ? deal.FeeText : Deal.Grouped(deal.FeeText), _ => { }).Place(14f, 0f, width - 14f, 34f); // Each key counts, see below.
        field.Rect.name = "Offer fee";
        var input = field.Rect.GetComponent<TMP_InputField>();
        (input.contentType, input.characterLimit) = (TMP_InputField.ContentType.IntegerNumber, 10);
        input.characterValidation = TMP_InputField.CharacterValidation.Digit; // No minus.
        // The separators are only there while nobody types.
        input.onSelect.AddListener((UnityAction<string>)(Action<string>)(_ => input.SetTextWithoutNotify(deal.FeeText)));
        input.onEndEdit.AddListener((UnityAction<string>)(Action<string>)(_ => input.SetTextWithoutNotify(Deal.Grouped(input.text))));
        input.onValueChanged.AddListener((UnityAction<string>)(Action<string>)(fee =>
        {
            try { Typed(deal, fee); }
            catch (Exception e) { Plugin.Logger.LogError($"Could not use the fee: {e}"); }
        }));
        _fee = input;
    }

    private void Typed(Deal deal, string fee)
    {
        if (!deal.Form.Ready) return;
        var digits = string.Concat(fee.Where(char.IsDigit));
        if (!PaymentPlans.Typed(deal, digits)) deal.Form.Fee = digits;
        FollowDate(deal);
        _sums?.Draw();
        _budget?.Draw();
        _hint?.Draw();
    }

    /// <summary>Every day the game allows, in a list.</summary>
    private void DrawDate(RectTransform box, Deal deal, float width)
    {
        var (from, to) = (deal.Form.MinDate.Date, deal.Form.MaxDate.Date);
        _days = Enumerable.Range(0, Math.Max(0, (to - from).Days + 1)).Select(d => from.AddDays(d)).ToList();
        foreach (var day in new[] { deal.Form.Date.Date, deal.Day }) if (!_days.Contains(day)) _days.Add(day);
        _days.Sort();
        _dates = SmallList(box, _days.Select(d => T($"{d:d MMM yyyy}")).ToList(), _days.IndexOf(deal.Date), i => Moved(deal, _days[i]), 0f, 0f, width, 34f);
        _dates.Rect.name = "Offer date";
        if (deal.Accepts) _dates.Enabled = false;
    }

    private void Moved(Deal deal, DateTime day)
    {
        deal.Form.Date = day;
        ShowDate(deal);
        _hint?.Draw();
    }

    /// <summary>
    /// Accepting keeps the day in their bid. The game says nothing about it, so the day can only be changed together with the fee. Theirs is only
    /// shown and never goes into the form, which would move it if it is too soon.
    /// </summary>
    private void FollowDate(Deal deal)
    {
        if (_dates is not { } dates || dates.Enabled != deal.Accepts) return;
        dates.Enabled = !deal.Accepts;
        ShowDate(deal);
    }

    /// <summary>The day that counts now, as the game took it.</summary>
    private void ShowDate(Deal deal)
    {
        if (_dates is { } dates && _days.IndexOf(deal.Date) is >= 0 and var at) dates.Value = at;
        _changes?.Draw();
        _budget?.Draw(); // It lies on top.
    }

    /// <summary>Changes something that other fields depend on.</summary>
    private void Set(Action change)
    {
        change();
        if (_deal is { } deal) PaymentPlans.Settle(deal); // There are no plans for a loan, so the typed sum goes back into the game's field.
        _page.Refresh();
    }

    /// <summary>Takes over how long a loan is. A press on Send ends the typing, so the page can't be drawn again here: the button would be gone before the mouse is let go.</summary>
    private void SetMonths(Deal deal, NativeControl<string> field, string months)
    {
        deal.Form.LoanMonths = months;
        field.Value = deal.Form.LoanMonths; // The game keeps it in its limits.
        FollowDate(deal);
        _changes?.Draw();
        _budget?.Draw(); // It lies on top.
        _hint?.Draw();
    }

    private void DrawHint(RectTransform into, Deal deal)
    {
        if (PaymentPlans.DealStop(deal) is { } why)
        {
            Lines(into, why, 15f, Mid, 0f, 0f, Room, 42f).Rect.name = "Why not";
            return;
        }
        if (PaymentPlans.IsShown(deal))
        {
            PaymentPlans.DrawHint(into, deal, Room, deal.Form.Warning);
            return;
        }
        if (ClubPlans.OpenFor(deal) is { } plan) into = Fill(into, Color.clear, 0f, ClubPlans.DrawOnPage(into, plan, Room), Room, 1f).Rect;
        var hint = Hint(deal);
        var canFill = !deal.IsSelling && deal.Price is > 0 && deal.Fee != deal.Price;
        var y = Needed(into, hint, 15f, false, Room, 42f);
        if (y > 0f) Lines(into, hint, 15f, Ink, 0f, 0f, Room, y);
        if (canFill)
        {
            AsLink(OneLine(into, T("Fill in their price"), 15f, LinkBlue, 0f, y, 220f, 24f, least: Least), () => { if (_fee != null) _fee.text = Deal.Grouped($"{deal.Price}"); });
            y += 24f;
        }
        if (deal.Form.Warning is { Length: > 0 } warning) Lines(into, warning, 14f, Mid, 0f, y, Room, 34f);
    }

    private static string Hint(Deal deal)
    {
        if (deal.Accepts) return T("Send with the fee unchanged to accept.") + "\n" + T("Change the fee to make a counter-offer.");
        if (deal.Fee is not { } fee) return T("Type a fee.");
        if (deal.IsLoan && deal.LoanEnd == null) return T($"Type how long the loan is, from {deal.Form.MinLoanMonths} to {deal.Form.MaxLoanMonths} months.");
        if (deal.Offer == null) return T("The club answers by email.");
        if (deal.Price is not { } price) return "";
        var apart = Math.Abs((long)fee - price);
        if (deal.IsSelling) return fee == price ? T("Send makes a counter-offer.") : fee > price ? T($"${apart:N0} above their offer. Send makes a counter-offer.") : T($"${apart:N0} below their offer. Send makes a counter-offer.");
        var toPrice = fee == price ? T("This is their price.") : fee < price ? T($"${apart:N0} below their price.") : T($"${apart:N0} above their price.");
        var last = (long)fee - PaymentPlans.OfferedIn(deal.Offer.Offer);
        return toPrice + " " + (last == 0 ? T("The same as your last offer.") : last > 0 ? T($"${last:N0} above your last offer.") : T($"${-last:N0} below your last offer."));
    }

    /// <summary>The game checks everything itself. If it refuses, its own message is over the page and the page stays.</summary>
    private void Send()
    {
        if (_deal is not { } deal || !deal.Form.Ready) return;
        if (PaymentPlans.DealStop(deal) != null) { _hint?.Draw(); return; }
        if (PaymentPlans.Prepare(deal)) deal.Form.Send();
    }

    private void Decline() => _deal?.Form.Decline();
}
