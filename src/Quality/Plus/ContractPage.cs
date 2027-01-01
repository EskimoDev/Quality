using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using static Quality.CardParts;
using static Quality.TrainingPage;

namespace Quality;

/// <summary>
/// The page for a contract offer to a player: the player, the offer with its terms, and what it changes. The offer goes through the game's own
/// window, and the page itself changes nothing. While the player types, only what depends on it is drawn again. With QP Contracts off the page has
/// only what the game has, and what QP Personality adds to the game's window.
/// </summary>
internal sealed partial class ContractPage
{
    // The game's page is 1617 by 980.
    private const float Top = 8f, High = 964f, LeftWide = 358f, Middle = 380f, MiddleWide = 562f, Beside = 964f, BesideWide = 653f;
    private const float Pad = DealSides.Pad, Room = MiddleWide - 2f * Pad, SideRoom = BesideWide - 2f * Pad;
    private const float Row = 31f, Field = 34f, Step = 42f, Names = 190f, FieldWide = 140f, Card = 92f;

    /// <summary>What is drawn again by itself, on top of the rest of its column.</summary>
    internal sealed class Redrawn
    {
        private readonly RectTransform _into;
        private readonly Action<RectTransform> _draw;
        private NativePart? _part;

        internal Redrawn(RectTransform into, Action<RectTransform> draw)
        {
            (_into, _draw) = (into, draw);
            Draw();
        }

        internal void Draw()
        {
            _part?.Remove();
            _part = Fill(_into, Color.clear, 0f, 0f, 1f, 1f); // Too small to be in the way of the fields.
            _draw(_part.Rect);
        }
    }

    private readonly ModPage _page;
    private readonly List<Redrawn> _redrawn = new();
    private ContractForm? _form;
    private RivalBids.Contest? _improving;
    private bool _fill;
    private DataPlayer _player = null!;
    private PlusContracts.Terms _terms = new();
    private (OfferWindow.Card Scout, OfferWindow.Card Lawyer) _seen;
    private bool _isPlus; // Whether it was drawn with QP Contracts.
    private bool _withCharacter;

    // Asked for new openings only. The tutorial's first offer points at the game's own Send.
    private static bool IsUsed => PlusContracts.IsActive || DealPage.Switch.Value && !GlobalValues.IsTutorial;

    internal ContractPage()
    {
        _page = ModPages.Add(Plugin.Id, "contract", page => page.Player is { } player ? T($"Contract offer for {player.Nick}") : T("Contract offer"), Draw);
        (_page.Canvas, _page.Work) = (new Vector2(1617f, 980f), Follow);
        ContractPages.Use(_page, () => IsUsed);
        foreach (var part in PlusTerms.All.Select(t => t.Switch).Append(PlusPlaces.Switch).Append(PlusStars.Switch).Append(PlusClauses.Switch).Append(PlusLoans.Switch).Append(PersonCharacter.Enabled).Append(PersonCharacter.NewOnly).Append(PersonSettings.Firm).Append(DealPage.Switch)) part.SettingChanged += (_, _) => _page.Refresh();
        GameEvents.CareerOpened += () => _form = null;
    }

    private void Draw(ModPage page, Panel panel)
    {
        _redrawn.Clear();
        // The window holds what was filled in with or without QP Contracts, so after a switch it is opened afresh.
        if (_isPlus != PlusContracts.IsActive) _form?.Dispose();
        if (page.Player is not { } player || ContractPages.For(page) is not { } form)
        {
            _form = null;
            panel.Note(T("There is no open contract offer here now."));
            return;
        }
        if (_form != form || _isPlus != PlusContracts.IsActive)
        {
            (_form, _player, _isPlus) = (form, player, PlusContracts.IsActive);
            _improving = RivalBids.Editing(player);
            _fill = _improving != null;
            OpenTalks(form);
            if (_improving?.Answer.Terms.Reference is > 0 and var first) _reference = first;
            // An answer keeps the terms of the last offer, and a renewal starts with those in use.
            _terms = (_improving?.Answer.Terms ?? (form.Offer != null ? PlusContracts.OpenTerms(form.Offer.Offer) : IsMine ? PlusContracts.For(player) : null))?.Copy() ?? new();
            // Without a promise from before, the page starts with the place they expect.
            if (_terms.Promise.Place is not (PlusPlace.Starter or PlusPlace.Rotation))
                _terms.Promise = new(PlusCharacter.Expects(player) == PlusPlace.Starter ? PlusPlace.Starter : PlusPlace.Rotation);
        }
        else if (_withCharacter != PersonCharacter.Has(player.Id)) OpenTalks(form);
        panel.Box(980f, box =>
        {
            DrawPlayer(Column(box, 0f, LeftWide), form);
            DrawOffer(Column(box, Middle, MiddleWide), form);
            var side = Column(box, Beside, BesideWide);
            _redrawn.Add(new(side, into => DrawChanges(into, form)));
        });
    }

    internal static RectTransform Column(RectTransform box, float x, float width)
    {
        NativeUi.Panel(box).Place(x, Top, width, High);
        return Fill(box, Color.clear, x, Top, width, High).Rect;
    }

    /// <summary>Runs every frame while the page is open. The game fills in its cards a moment later.</summary>
    private bool Follow()
    {
        if (_form is not { IsOpen: true } form || _isPlus != PlusContracts.IsActive)
        {
            if (_form != null || ContractPages.For(_page) != null) _page.Refresh();
            return true;
        }
        if (_fill && _improving is { } bid && form.Ready)
        {
            _fill = false;
            form.Academy = false;
            form.Wage = bid.Us.Wage.ToString();
            form.Months = bid.Us.Months.ToString();
            _page.Refresh();
            return true;
        }
        if (Time.frameCount % 5 != 0 || !form.Ready || Input.GetMouseButton(0) || Input.GetMouseButtonUp(0)) return true; // A button that is drawn again while it is pressed loses the click.
        if (_withCharacter != PersonCharacter.Has(_player.Id))
        {
            _page.Refresh();
            return true;
        }
        if ((form.Scout, form.Lawyer) != _seen) Redraw();
        return true;
    }

    private void Redraw()
    {
        if (_form is { } form) _seen = (form.Scout, form.Lawyer);
        foreach (var part in _redrawn) part.Draw();
    }

    // The player

    private bool IsMine => DataTeam.IsOwnedByUser(_player.TeamId ?? "");

    private void DrawPlayer(RectTransform into, ContractForm form)
    {
        const float room = LeftWide - 2f * Pad;
        DrawPhoto(into, _player, LeftWide / 2f, 296f, 284f, 1f);
        DealSides.Short(into, _player.Nick, 28f, White, Pad, 304f, room, 38f, bold: true);
        Lines(into, DealSides.About(_player), 16f, Ink, Pad, 342f, room, 40f);
        var y = 386f;
        if (form.Retiring is { Length: > 0 } retiring)
        {
            Lines(into, retiring, 15f, Mid, Pad, y, room, 36f);
            y += 38f;
        }
        var club = string.IsNullOrEmpty(_player.TeamId) ? null : DataTeams.Get(_player.TeamId);
        var link = Fact(into, T("Club"), club?.Name ?? T("Free agent"), Pad, ref y, room);
        if (club != null) AsLink(link, () => GamePages.OpenTeam(club));
        if (club != null && _player.Contract is { IsContract: true } contract)
        {
            Fact(into, T("Contract to"), T($"{LoanWatch.DateOf(contract.EndDate):d MMM yyyy}"), Pad, ref y, room);
            var months = Math.Max(0, ContractHelper.GetContractMonthsRemaining(_player));
            Fact(into, T("Time left"), T(months, "1 month", $"{months} months"), Pad, ref y, room);
            Fact(into, T("Wage"), IsMine || MarketValue.Of(_player) != null ? T($"${_player.Salary:N0} a month") : T("not known to you"), Pad, ref y, room);
        }
        if (IsMine && _player.MentalStatus is { } mood) Fact(into, T("Morale"), StopSkip.NameOf(mood.CurrentStatus), Pad, ref y, room);
        Fact(into, T("Market value"), MarketValue.TextOf(_player), Pad, ref y, room);
        if (Seasons.Of(_player.Id).FirstOrDefault(s => s.All.Maps > 0) is { } season)
            Fact(into, T($"EMTV rating {season.Year}"), T($"{season.All.Rating:0.00}"), Pad, ref y, room);
    }

    /// <summary>A label with its value at the other end and a thin line below.</summary>
    internal static NativeText Fact(Transform into, string label, string value, float x, ref float y, float width, Color? color = null)
    {
        OneLine(into, label, 15f, Muted, x, y, width * 0.52f, Row, least: Least);
        var text = OneLine(into, value, 16f, color ?? White, x + width * 0.52f, y, width * 0.48f, Row, TextAlignmentOptions.MidlineRight, least: Least);
        Fill(into, Line, x, y + Row - 1f, width, 1f);
        y += Row;
        return text;
    }

    // The offer

    private void DrawOffer(RectTransform into, ContractForm form)
    {
        Title(into, form.Offer != null && !form.IsAfterTransfer ? T("Their answer") : T("The contract"), Pad, 10f, Room);
        var y = 52f;
        var asks = y; // Drawn below, as it changes with the terms.
        if (Reference > 0 || form.NamedWage != null || Wants(form) != null) y += Row; // Also the wage to lead the academy team.
        if (form.NamedMonths is { } least) Fact(into, T($"{_player.Nick} wants at least"), T($"{least} months"), Pad, ref y, Room);
        if (form.Offer is { } offer)
        {
            if (form.IsAfterTransfer)
            {
                var plan = PaymentPlans.PlanOf(offer.Offer);
                Fact(into, form.IsLoan ? T("Loan fee") : T("Agreed fee"), Deal.Money(plan?.Total ?? offer.Price), Pad, ref y, Room).Rect.name = "Agreed fee";
                if (plan != null) Fact(into, T("Payments"), PaymentPlans.Words(plan.First, plan.Months, plan.Monthly), Pad, ref y, Room).Rect.name = "Payments";
            }
            else Fact(into, T("Your last offer"), T($"${offer.Wage:N0} a month"), Pad, ref y, Room);
        }
        if ((_improving?.Until ?? PlusClauses.Decision(_player)) is { } decision) Fact(into, T("Decision"), T($"{decision:d MMMM yyyy}"), Pad, ref y, Room);
        else Fact(into, T("Starts"), T($"{form.StartDate:d MMMM yyyy}"), Pad, ref y, Room);
        y += 8f;

        Input(T("Wage per month"), "", "Contract wage", form.Wage, true, ref y, sum => form.Wage = sum);
        if (form.CanSetLength)
        {
            Input(T("Length in months"), "", "Contract months", form.Months, false, ref y, months => form.Months = months);
            OneLine(into, T($"{form.MinMonths} to {form.MaxMonths}"), 14f, Muted, Pad + Names + FieldWide + 30f, y - Step, Room - Names - FieldWide - 30f, Field, least: Least);
        }
        else Fact(into, T("Loan"), T($"{form.Months} months"), Pad, ref y, Room);
        if (form.CanChooseDestination && _improving == null)
        {
            OneLine(into, T("Joins"), 15f, Muted, Pad, y, Names, Field, least: Least);
            SmallList(into, new[] { T("Main team"), T("Academy") }, form.Academy ? 1 : 0, i => { form.Academy = i == 1; Redraw(); }, Pad + Names, y, FieldWide + 14f, Field).Rect.name = "Contract destination";
            y += Step;
        }

        var rows = new List<(PlusTerm Term, float Y)>();
        var terms = On(form);
        var hasPlace = HasPlace(form);
        if (terms.Count > 0 || hasPlace || HasClause(form) || HasOption(form))
        {
            Title(into, T("Terms"), Pad, y, Room);
            y += 40f;
        }
        if (HasOption(form))
        {
            OneLine(into, T("Option to buy"), 15f, Muted, Pad, y, Names - 16f, Field, least: Least).Tooltip(T(PlusLoans.Help));
            SmallList(into, new[] { T("No"), T("Yes") }, _terms.Option.Agreed ? 1 : 0, i => { _terms.Option = PlusLoans.At(_terms.Option, i == 1); Redraw(); },
                Pad + Names, y, FieldWide + 14f, Field).Rect.name = "Term option";
            y += Step;
        }
        var promise = y;
        if (hasPlace)
        {
            OneLine(into, T("Promised place"), 15f, Muted, Pad, y, Names - 16f, Field, least: Least).Tooltip(T(PlusPlaces.Help));
            var places = new[] { PlusPlace.Starter, PlusPlace.Rotation };
            // At the academy without a choice there is only one place.
            if (!form.CanChooseDestination && TeamFor(form).IsAcademy) OneLine(into, PlusPlaces.NameOf(PlusPlace.Academy), 16f, White, Pad + Names, y, FieldWide + 14f, Field, least: Least);
            else SmallList(into, places.Select(PlusPlaces.NameOf).ToArray(), Array.IndexOf(places, _terms.Promise.Place), i => ChoosePlace(form, places[i]),
                Pad + Names, y, FieldWide + 14f, Field).Rect.name = "Term place";
            y += Step + 18f + (Reference > 0 ? 20f : 0f);
        }
        foreach (var term in terms)
        {
            rows.Add((term, y));
            var amount = term.In(_terms).Amount;
            Input(T(term.Name), T(term.Help), $"Term {term.Id}", amount > 0 ? $"{amount}" : "", true, ref y, sum => term.Put(_terms, new(Deal.ReadSum(sum) ?? 0)));
            y += 18f; // For the line below the field.
        }

        if (HasClause(form))
        {
            var amount = _terms.Clause.Amount;
            Input(T("Release clause"), T(PlusClauses.Help), "Term clause", amount > 0 ? $"{amount}" : "", true, ref y, sum => _terms.Clause = new(Deal.ReadSum(sum) ?? 0));
            OneLine(into, MarketValue.Of(_player) is > 0 and var value ? T($"${StaticEngine.FormatNumber(value)} to ${StaticEngine.FormatNumber(PlusClauses.Most(value))}") : T("1 to 4 times value"),
                14f, Muted, Pad + Names + FieldWide + 30f, y - Step, Room - Names - FieldWide - 30f, Field, least: Least);
        }
        var cards = y + 4f;
        _seen = (form.Scout, form.Lawyer);
        _redrawn.Add(new(into, area =>
        {
            var first = asks;
            if (Wants(form) is { } wants) Fact(area, T($"{_player.Nick} asks"), T($"${wants:N0} a month"), Pad, ref first, Room);
            if (hasPlace)
            {
                DrawDate(area, form, promise + Field + 20f);
                var starters = PlusContracts.Starters(_player.Id);
                var left = PlusNumbers.MostStarters - starters;
                OneLine(area, TeamFor(form).IsAcademy ? T("No maps are promised at the academy.")
                        : PlusCharacter.MayPromiseStarter(starters) ? T(left, $"1 of {PlusNumbers.MostStarters} promised starts is left.", $"{left} of {PlusNumbers.MostStarters} promised starts are left.")
                        : HasStart(form) ? T("They already have a promised starting place.") : NoStarter(starters),
                    14f, Muted, Pad + Names, promise + Field, Room - Names, 20f, least: Least);
            }
            foreach (var (term, at) in rows)
            {
                var most = term.Most(Asked(form));
                const float x = Pad + Names + FieldWide + 30f;
                OneLine(area, most > 0 ? T($"up to ${most:N0}") : T("type a wage first"), 14f, Muted, x, at, Pad + Room - x, Field, least: Least);
                OneLine(area, term.About(term.In(_terms).Amount), 14f, Muted, Pad + Names, at + Field, Room - Names, 20f, least: Least);
            }
            DrawCard(area, StaffRole.Scout, form.Scout, cards);
            if (_improving == null && form.Lawyer is var lawyer && (lawyer.Summary + lawyer.Advice + lawyer.NoStaff).Length > 0) DrawCard(area, StaffRole.Lawyer, lawyer, cards + Card + 8f);
            if (Problem(form) is { Length: > 0 } problem) Lines(area, problem, 15f, Mid, Pad, 868f, Room, 42f);
        }));

        const float button = (Room - 12f) / 2f, buttons = 914f, height = 40f;
        SmallButton(into, T("Send"), Send, ButtonColor.Green, Pad + Room - button, buttons, height, 17f, button);
        if (form.CanDecline) SmallButton(into, T("Decline"), () => { if (_form == form) form.Decline(); }, ButtonColor.Grey, Pad, buttons, height, 17f, button);

        // A label and a field for a number. Each key counts.
        void Input(string label, string help, string name, string value, bool isMoney, ref float at, Action<string> set)
        {
            var words = OneLine(into, label, 15f, Muted, Pad, at, Names - 16f, Field, least: Least);
            if (help != "") words.Tooltip(help);
            if (isMoney) Write(into, "$", 18f, Muted, Pad + Names, at, 14f, Field);
            var field = NativeUi.TextBox(into, isMoney ? Deal.Grouped(value) : value, _ => { }).Place(Pad + Names + 14f, at, FieldWide, Field);
            field.Rect.name = name;
            var input = field.Rect.GetComponent<TMP_InputField>();
            (input.contentType, input.characterLimit) = (TMP_InputField.ContentType.IntegerNumber, isMoney ? 9 : 2);
            input.characterValidation = TMP_InputField.CharacterValidation.Digit; // No minus.
            // The separators are only there while nobody types.
            if (isMoney)
            {
                input.onSelect.AddListener((UnityAction<string>)(Action<string>)(_ => input.SetTextWithoutNotify(Digits(input.text))));
                input.onEndEdit.AddListener((UnityAction<string>)(Action<string>)(_ => input.SetTextWithoutNotify(Deal.Grouped(input.text))));
            }
            input.onValueChanged.AddListener((UnityAction<string>)(Action<string>)(text =>
            {
                try
                {
                    if (_form != form || !form.Ready) return;
                    set(Digits(text));
                    Redraw();
                }
                catch (Exception e) { Plugin.Logger.LogError($"Could not use a number for a contract: {e}"); }
            }));
            at += Step;
        }
    }

    private static string Digits(string text) => string.Concat(text.Where(char.IsDigit));

    /// <summary>The terms that can be offered now. The game settles a loan's wage without the talks they would change.</summary>
    private static List<PlusTerm> On(ContractForm form) => CanAdd(form) ? PlusTerms.All.Where(t => t.IsOn).ToList() : new();
    private static bool CanAdd(ContractForm form) => PlusContracts.IsActive && !form.IsLoan && Negotiations.CanAddTerms;
    private static bool HasPlace(ContractForm form) => PlusPlaces.IsOn && CanAdd(form);
    private static bool HasClause(ContractForm form) => PlusClauses.IsOn && CanAdd(form);
    /// <summary>Whether the owner has named a price to buy the player after this loan.</summary>
    private bool HasOption(ContractForm form) => form.IsLoan && PlusLoans.IsOn && _terms.Option.Asked > 0;
    private int OptionFee(ContractForm form) => HasOption(form) && _terms.Option.Agreed ? _terms.Option.Fee : 0;

    /// <summary>What the game's own card in its window says.</summary>
    private static void DrawCard(RectTransform into, StaffRole role, OfferWindow.Card card, float y)
    {
        const float face = 70f, pad = 8f, x = Pad + face + 2f * pad, words = Room - face - 3f * pad, find = 160f;
        Fill(into, Dim, Pad, y, Room, Card);
        if (DataStaffs.GetMyStaffByRole(role) is not { } person || card.NoStaff != "")
        {
            Lines(into, card.NoStaff != "" ? card.NoStaff : T("Nobody has this job."), 15f, Ink, Pad + pad, y + pad, Room - find - 3f * pad, Card - 2f * pad);
            SmallButton(into, card.Search != "" ? card.Search : T("Find one"), () => GamePages.FindStaff(role), ButtonColor.Cyan, Pad + Room - find - pad, y + (Card - 32f) / 2f, 32f, 14f, find);
            return;
        }
        NativeUi.Face(into, person, face).Place(Pad + pad, y + (Card - face) / 2f);
        DealSides.Short(into, FullName(person), 16f, White, x, y + 4f, words - 90f, 22f, bold: true);
        OneLine(into, role == StaffRole.Scout ? T("Scout") : T("Lawyer"), 14f, Muted, x + words - 90f, y + 4f, 90f, 22f, TextAlignmentOptions.MidlineRight, least: Least);
        Lines(into, card.Advice == "" ? card.Summary : $"<b>{card.Summary}</b>\n{card.Advice}", 15f, White, x, y + 26f, words, Card - 30f);
    }

    // The numbers

    private DataTeam TeamFor(ContractForm form)
    {
        // A reply keeps the team of the first offer, wherever the player has moved since.
        var offer = form.Offer?.Offer;
        if (form.CanChooseDestination ? form.Academy : offer?.ToAcademy == true || offer == null && PersonCharacter.IsLeading(_player.Id)) return GlobalValues.DataTeam.GetAcademyTeam() ?? GlobalValues.DataTeam;
        return offer == null && IsMine ? DataTeams.Get(_player.TeamId) : GlobalValues.DataTeam;
    }

    /// <summary>
    /// The terms as they stand on the page, with the share the player gives for each. The page and Send both go by this. What is the same as in the
    /// last offer keeps its share, so that a wage the player named stays enough whatever the ranking has done since.
    /// </summary>
    private PlusContracts.Terms Now(ContractForm form, bool sending = false)
    {
        var (terms, months) = (new PlusContracts.Terms(), MonthsOf(form));
        if (HasOption(form)) terms.Option = _terms.Option;
        if (!CanAdd(form) || months <= 0) return terms;
        var team = TeamFor(form);
        terms.Academy = team.Id != GlobalValues.TeamId;
        var last = LastTerms(form) is { } sent && sent.Academy == terms.Academy && form.Offer!.Offer.DurationMonth == months ? sent : null;
        // Personality keeps the opening wage across changes of length and counter-offers.
        terms.Reference = Reference;
        var asked = terms.Reference > 0 ? terms.Reference : (double)_player.ComputeWage(GlobalValues.TeamId, false) * NegotiationEngine.GetDurationWageMult(months);
        var place = TeamPage.PlaceOf(team);
        foreach (var term in On(form))
            if (term.In(_terms).Amount is > 0 and var sum)
                term.Put(terms, last != null && term.In(last) is var before && before.Amount == sum ? before : new(sum, term.Less(sum, asked, months, place)));
        if (sending) KeepOrdinary(terms, last, months, place);
        if (HasClause(form))
        {
            var sum = _terms.Clause.Amount;
            // Let the game price a hidden clause only when the offer goes out.
            var value = sending ? _player.TransferCost : MarketValue.Of(_player);
            terms.Clause = value == null && sum > 0 ? new(sum) : last != null && last.Clause.Amount == sum ? last.Clause
                : new(sum, PlusCharacter.LessForClause(sum, value ?? 0, PlusCharacter.WantsClause(_player)));
        }
        if (PlusPlaces.IsOn)
        {
            var promised = terms.Academy ? PlusPlace.Academy : _terms.Promise.Place;
            terms.Promise = last?.Promise.Place == promised ? last.Promise : PlusPlaces.Offer(_player, promised);
        }
        return terms;
    }

    /// <summary>The wage the player named, adjusted for the terms the manager can judge.</summary>
    private int? Wants(ContractForm form)
    {
        if (form.Offer == null && PersonCharacter.LeadWageFor(_player) is { } lead) return lead;
        if (!PlusContracts.IsActive) return form.NamedWage;
        if (Reference > 0 && PlusClauses.BidFor(_player) is { } rival) return PlusCharacter.StayWage(_player, rival.Wage, MonthsOf(form));
        if (form.NamedWage is not { } named) return Reference > 0 ? PlusCharacter.Price(_player, Now(form), MonthsOf(form))?.Wage : null;
        return form.Offer!.Offer.CounterOffer is > 0 and var without ? (int)Math.Round(without * (1d - Share(Now(form), MonthsOf(form)))) : named;
    }

    /// <summary>
    /// Without a stated opening wage, use the wage named in the answer, the scout's estimate, the
    /// present wage at your club, or what was typed.
    /// </summary>
    private double Asked(ContractForm form)
    {
        if (Reference > 0) return Reference;
        if (form.NamedWage is { } named) return named / (1d - LessBefore(form)); // The wage named already has the last terms in it.
        if (Deal.EstimateIn(form.Scout.Summary) is { Length: > 0 } estimate && Deal.SizeOf(estimate) is > 0d and var size) return size;
        return IsMine && _player.Salary > 0 ? _player.Salary : Deal.ReadSum(form.Wage) ?? 0;
    }

    private static PlusContracts.Terms? LastTerms(ContractForm form) => form.Offer != null && !form.IsAfterTransfer ? PlusContracts.OpenTerms(form.Offer.Offer) : null;
    private double LessBefore(ContractForm form) => LastTerms(form) is { } terms ? Share(terms, form.Offer!.Offer.DurationMonth) : 0d;

    /// <summary>Whether your last offer or their contract promises a start already. Another one then doesn't raise the number of promises.</summary>
    private bool HasStart(ContractForm form) => LastTerms(form)?.Promise.Place == PlusPlace.Starter || IsMine && PlusContracts.For(_player)?.Promise.Place == PlusPlace.Starter;

    private static string NoStarter(int starters) => T($"Starter isn't possible: {starters} others are promised a start.");

    private static int MonthsOf(ContractForm form) => Deal.ReadSum(form.Months) ?? 0;

    /// <summary>Why the offer can't be sent with these terms, or empty. The game checks the wage and the length itself.</summary>
    private string Problem(ContractForm form)
    {
        if (HasClause(form) && _terms.Clause.Amount is > 0 and var price && MarketValue.Of(_player) is { } value
            && (price < value * PlusNumbers.LeastValue || price > PlusClauses.Most(value)))
            return T("Choose a release clause between 1 and 4 times market value, or leave it blank.");
        if (HasPlace(form) && Now(form).Promise.Place == PlusPlace.Starter && PlusContracts.Starters(_player.Id) is var starters && !PlusCharacter.MayPromiseStarter(starters) && !HasStart(form))
            return NoStarter(starters);
        foreach (var term in On(form))
            if (term.In(_terms).Amount is > 0 and var sum && sum > term.Most(Asked(form)))
                return T($"{T(term.Name)}: ${term.Most(Asked(form)):N0} is the most.");
        if (On(form).Count > 0 && _terms.Signing.Amount is > 0 and var bonus && PlusTerms.HasSigning && bonus > PlusTerms.Budget(_player))
            return T($"The operating budget can't pay a signing bonus of ${bonus:N0}.");
        if (OptionFee(form) is > 0 and var fee && !PlusLoans.CanPayFee(TeamFor(form), _player, form.Offer?.Price ?? 0, fee))
            return T($"The transfer budget can't pay the loan fee and ${fee:N0} for the option to buy.");
        return "";
    }

    private void Send()
    {
        if (_form is not { Ready: true } form || _isPlus != PlusContracts.IsActive) return;
        if (!PlusContracts.IsActive)
        {
            // The game's own Send. Only what a player said about the length counts, as in the game's window.
            var (length, basis) = (MonthsOf(form), LengthWish(form) != null ? _lengthBasis : null);
            if (form.Send() is { } offer && basis is { } from) PersonCharacter.SentWithLength(offer, length, from);
            return;
        }
        if (Problem(form) is { Length: > 0 } problem)
        {
            Messages.Show(problem);
            return;
        }
        var (terms, before, last) = (Now(form, sending: true), LessBefore(form), form.IsAfterTransfer && !form.IsLoan ? null : form.Offer?.Offer.Id);
        if (_improving is { } bid)
        {
            if (!_fill && RivalBids.Improve(bid, _player, Deal.ReadSum(form.Wage) ?? 0, MonthsOf(form), terms))
            {
                form.Dispose();
                MainWindows._instance.GoBack();
            }
            return;
        }
        if (form.Send(Share(terms, MonthsOf(form)), before) is { } sent)
        {
            if (terms.Reference > 0 && PlusPlaces.ShareOf(terms.Promise.Place) > 0) PersonCharacter.Learn(_player.Id, PersonTrait.Word);
            PlusClauses.Sent(sent, terms, last);
        }
    }

    // What changes

    private void DrawChanges(RectTransform into, ContractForm form)
    {
        const float first = 210f, half = (SideRoom - first) / 2f;
        Title(into, T("What changes"), Pad, 10f, SideRoom);
        var y = 52f;
        Three("", T("Now"), T("With this contract"), Muted);

        var (team, wage, months) = (TeamFor(form), Deal.ReadSum(form.Wage), MonthsOf(form));
        var agreed = SkipDeals.Agreed(team, _player);
        var wages = SkipDeals.Wages(team) + agreed.Wages;
        var paid = _player.TeamId == team.Id ? _player.Contract?.Salary ?? 0 : 0;
        Three(T("Monthly wages"), Deal.Money(wages), wage is { } typed ? Deal.Money(wages - paid + typed) : "-", White);
        if (form.IsAfterTransfer && form.Offer is { } bid && PlusLoans.Budget(team, _player) is { } left)
            Three(T("Transfer budget"), Deal.Money(left), Deal.Money(left - bid.Price - OptionFee(form)), White);
        var on = On(form);
        var (signing, title) = (on.Count > 0 && PlusTerms.HasSigning ? _terms.Signing.Amount : 0, on.Count > 0 && PlusTerms.HasTitle ? _terms.Title.Amount : 0);
        if (PlusContracts.IsActive) // It is there for the signing bonus.
        {
            var budget = PlusTerms.Budget(_player);
            Three(T("Operating budget"), Deal.Money(budget), Deal.Money(budget - signing), White);
        }
        if (PaymentPlans.MonthlyWith(form.Offer?.Offer, _player.Id, form.IsAfterTransfer) is { } plans)
            Three(T("Payment plans a month"), Deal.Money(plans.Now), Deal.Money(plans.With), White);
        y += 10f;
        if (wage is { } each && months > 0)
            Fact(into, signing > 0 ? T($"{months} months of wages and the signing bonus") : T($"{months} months of wages"), Deal.Money((long)each * months + signing), Pad, ref y, SideRoom);
        if (HasOption(form))
        {
            Fact(into, T("Fee for the option"), Deal.Money(OptionFee(form)), Pad, ref y, SideRoom);
            Fact(into, T("Price to buy"), Deal.Money(_terms.Option.Asked), Pad, ref y, SideRoom);
            if (_terms.Option.Agreed)
            {
                Fact(into, T("Contract if you buy"), wage is > 0 and var pay ? T($"{PlusNumbers.OptionMonths} months at ${PlusLoans.WageFor(pay):N0}") : T($"{PlusNumbers.OptionMonths} months"), Pad, ref y, SideRoom);
                Lines(into, T("You pay the fee with the loan fee, from the transfer budget, and never get it back. A letter asks you 30 days before the end of the loan."), 15f, Ink, Pad, y + 2f, SideRoom, 48f);
                y += 50f;
            }
        }
        if (title > 0)
            foreach (var (name, tier) in new[] { (T("If you win a Major"), TournamentType.Major), (T("If you win a tier 1 tournament"), TournamentType.T1), (T("If you win a tier 2 tournament"), TournamentType.T2) })
                Fact(into, name, T($"${PlusTerms.TitleFor(tier, title):N0} each time"), Pad, ref y, SideRoom);

        y += 14f;
        Title(into, T($"What {_player.Nick} says"), Pad, y, SideRoom);
        y += 42f;
        if (Reference > 0) { DrawRequest(into, form, y); return; }
        if (Wants(form) is { } wants) Fact(into, T("Wage"), T($"wants ${wants:N0} a month"), Pad, ref y, SideRoom);
        if (LengthWish(form) is var (close, wish))
        {
            var high = close == null ? 28f : 48f;
            Lines(into, close == null ? wish : close + "\n" + wish, 15f, Ink, Pad, y + 2f, SideRoom, high).Rect.name = "Length wish";
            y += high + 4f;
        }
        var terms = Now(form);
        if (HasPlace(form)) DrawPlace(into, terms, wage ?? 0, months, ref y);
        var hidden = HasClause(form) && _terms.Clause.Amount > 0 && MarketValue.Of(_player) == null;
        if (HasClause(form))
        {
            var less = terms.Clause.Less;
            Fact(into, T("Release clause"), hidden ? T("not known to you") : less < 0 ? T("Wants a clause or a higher wage") : less == 0 ? "-" :
                less >= PlusNumbers.HelpsALot ? T("Helps a lot") : T("Helps a little"), Pad, ref y, SideRoom);
            if (_terms.Clause.Amount > 0)
            {
                Lines(into, T("The fee stays within 1 to 4 times value on signing day. A renewal starts a new 90-day wait only if it beats a rival bid."),
                    15f, Ink, Pad, y, SideRoom, 48f);
                y += 50f;
            }
        }
        if (PlusStars.Words(_player, form.IsLoan ? TypeContract.LOAN : TypeContract.FULLTIME, hidden ? null : terms) is { } doubts && DataStaffs.GetMyStaffByRole(StaffRole.Scout) != null)
        {
            Lines(into, T($"Your scout: \"{doubts}\""), 15f, Mid, Pad, y, SideRoom, 28f);
            y += 32f;
        }
        var place = TeamPage.PlaceOf(team);
        foreach (var term in on)
        {
            var less = term.Less(term.In(_terms).Amount, Asked(form), months, place);
            Fact(into, T(term.Name), less <= 0d ? "-" : less >= PlusNumbers.HelpsALot ? T("Helps a lot") : T("Helps a little"), Pad, ref y, SideRoom);
        }
        y += 8f;
        if (signing > 0)
        {
            Lines(into, T($"The signing bonus stays with {_player.Nick}, even if you sell."), 15f, Ink, Pad, y, SideRoom, 28f);
            y += 28f;
        }
        if (_improving == null) Lines(into, PlusClauses.Advice(_player) ?? T("The answer comes by email, in the next days."), 15f, Muted, Pad, y, SideRoom, 48f);

        // What the player thinks of the place, and what the promise means.
        static void DrawPlace(RectTransform into, PlusContracts.Terms terms, int wage, int months, ref float y)
        {
            var promise = terms.Promise;
            if (promise.Place == PlusPlace.None) return; // No length is typed yet.
            var isRefused = !Cheats.AreOffersAccepted && PlusCharacter.Refuses(promise.Place, promise.Expected);
            Fact(into, T("Promised place"), isRefused ? T("Says no, whatever the wage") : promise.Less > 0d ? T("Helps a lot") : promise.Less < 0d ? T("Wants a much higher wage for it") : T("As expected"), Pad, ref y, SideRoom);
            var words = promise.Expected switch
            {
                PlusPlace.Starter => T("\"I want to play, not watch.\""),
                PlusPlace.Rotation => T("\"I know I would have to earn my place.\""),
                _ => T("\"An academy is fine for me.\""),
            };
            Lines(into, words, 15f, Ink, Pad, y + 2f, SideRoom, 26f);
            y += 30f;
            DrawPromise(into, terms, wage, months, ref y);
        }

        void Three(string label, string now, string then, Color color)
        {
            OneLine(into, label, 15f, Muted, Pad, y, first, Row, least: Least);
            OneLine(into, now, 16f, color, Pad + first, y, half - 8f, Row, TextAlignmentOptions.MidlineRight, least: Least);
            OneLine(into, then, 16f, color, Pad + first + half, y, half, Row, TextAlignmentOptions.MidlineRight, least: Least);
            Fill(into, Line, Pad, y + Row - 1f, SideRoom, 1f);
            y += Row;
        }
    }
}
