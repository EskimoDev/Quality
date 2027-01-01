using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Quality.CardParts;

namespace Quality;

/// <summary>
/// The page behind Negotiate in the roster letter: who goes and for how much. Nothing is settled before Send. The buyer's reply is
/// <see cref="RosterSale.Ask"/>.
/// </summary>
internal static class RosterSalePage
{
    private const float Wide = 1617f, Hero = 330f, Cards = 390f, Tall = 446f, Buttons = 864f, Gap = 20f;
    private const int Steps = 20;
    private static readonly Color Grey = Hex(0x9da1ad), Pale = Hex(0xdbe8fb), Go = Hex(0x4be06a), Stay = Hex(0xffd23d);

    private static ModPage _page = null!;
    private static string _for = ""; // The letter the choice below is for.
    private static readonly HashSet<string> _kept = new();
    private static int _step; // Of the slider, from their offer to the highest price.

    internal static void Attach()
    {
        _page = ModPages.Add(Plugin.Id, "roster-sale", _ => T("Sell your academy team"), (_, panel) => Draw(panel));
        _page.Canvas = new Vector2(Wide, 980f);
        GameEvents.CareerOpened += () => _for = "";
    }

    internal static void Refresh() => _page.Refresh();

    internal static bool Open()
    {
        if (Current() is not { } letter || DataTeams.Get(letter.Buyer) is not { } club) return false;
        _page.Refresh();
        _page.Open(club);
        return true;
    }

    /// <summary>The open letter. A new one starts with nobody kept and their price.</summary>
    private static RosterSaleData.Letter? Current()
    {
        if (!RosterSale.IsOn || RosterSale.Book.Open is not { } letter) return null;
        if (_for == letter.Key) return letter;
        (_for, _step) = (letter.Key, 0);
        _kept.Clear();
        return letter;
    }

    private static bool CanAsk(RosterSaleData.Letter letter) => !letter.Answered && !letter.Asked && RosterSaleData.Day <= letter.Deadline;

    private static bool IsKept(RosterSaleData.Letter letter, RosterSaleData.Seat seat) => letter.Asked ? seat.Kept : _kept.Contains(seat.Id);

    /// <summary>Those who want to go first, the best in front.</summary>
    private static List<(RosterSaleData.Seat Seat, DataPlayer Player)> Seats(RosterSaleData.Letter letter) =>
        letter.Players.Select(seat => (Seat: seat, Player: DataPlayers.Get(seat.Id))).Where(p => p.Player != null)
            .OrderByDescending(p => p.Seat.Yes).ThenByDescending(p => p.Player.Rating).ToList();

    private static int PriceAt(RosterSale.Terms terms)
    {
        if (_step <= 0) return terms.Offer;
        if (_step >= Steps) return terms.Top;
        var more = (terms.Top - terms.Offer) * (double)_step / Steps;
        if (terms.Top - terms.Offer >= Steps * 1000) more = Math.Round(more / 1000d) * 1000d;
        return Math.Min(terms.Top, terms.Offer + (int)more);
    }

    private static bool Toggle(string id)
    {
        if (Current() is not { } letter || !CanAsk(letter)) return false;
        if (!_kept.Remove(id))
        {
            if (!RosterSaleRules.Enough(RosterSale.TermsOf(letter, _kept).Count - 1)) return false;
            _kept.Add(id);
        }
        _page.Refresh();
        return true;
    }

    private static void Send()
    {
        if (Current() is not { } letter) return;
        RosterSale.Ask(letter.Key, PriceAt(RosterSale.TermsOf(letter, _kept)), _kept);
        _page.Refresh(); // Also if it is refused, as the reason is new then.
    }

    // For the test tools

    /// <summary>Keeps one of those who still go, counted from 1.</summary>
    internal static bool Keep(int number)
    {
        if (Current() is not { } letter) return false;
        var going = Seats(letter).Where(p => p.Seat.Yes && !IsKept(letter, p.Seat)).ToList();
        return number >= 1 && number <= going.Count && Toggle(going[number - 1].Seat.Id);
    }

    /// <summary>Sends the highest price, or their own with "same" in front.</summary>
    /// <param name="how">The reply: yes, half or no. Anything else leaves it to chance.</param>
    internal static bool Ask(string how)
    {
        if (Current() is not { } letter) return false;
        var same = how.StartsWith("same ", StringComparison.Ordinal);
        _step = same ? 0 : Steps;
        var terms = RosterSale.TermsOf(letter, _kept);
        var price = PriceAt(terms);
        int? roll = (same ? how[5..] : how) switch { "yes" => 0, "half" => terms.Chance(price), "no" => 99, _ => null };
        return RosterSale.Ask(letter.Key, price, _kept, roll);
    }

    /// <summary>Their offer, the highest price, the chance for both, and how many go.</summary>
    internal static string TermsText()
    {
        if (Current() is not { } letter) return "none";
        var terms = RosterSale.TermsOf(letter, _kept);
        return $"{terms.Offer} {terms.Top} {terms.Chance(terms.Offer)} {terms.Chance(terms.Top)} {terms.Count}";
    }

    // The page

    private static void Draw(Panel panel)
    {
        if (Current() is not { } letter || DataTeams.Get(letter.Buyer) is not { } club || GlobalValues.DataTeam is not { } mine)
        {
            panel.Note(RosterSale.Closed is { Length: > 0 } closed ? closed : T("There is no offer for your academy at the moment."));
            return;
        }
        var seats = Seats(letter);
        var going = seats.Where(p => p.Seat.Yes && !IsKept(letter, p.Seat)).ToList();
        var terms = RosterSale.TermsOf(letter, letter.Asked ? Array.Empty<string>() : _kept);
        panel.Box(980f, box =>
        {
            var root = Fill(box, Color.clear, 0f, 0f, Wide, 980f).Rect;
            var stage = Poster(root, club, letter, seats.Count);
            var buttons = Fill(root, Color.clear, 0f, Buttons, Wide, 60f).Rect;
            DrawFacts(stage, buttons, club, letter, terms, going.Count);

            var spare = CanAsk(letter) && going.Count > RosterSaleRules.Least;
            TrainingPage.Title(root, T("Who goes"), 0f, 345f, Wide, !CanAsk(letter) ? "" : spare ? T("At least three have to go. Click a player to keep them.")
                : _kept.Count > 0 ? T("At least three have to go. Click a player you keep to let them go.") : T("At least three have to go, so you can't keep anyone."));
            var shares = RosterSaleRules.Split(letter.Asked ? letter.Price : terms.Offer, going.Select(p => p.Seat.Value).ToArray());
            var width = (Wide - Gap * (Math.Max(5, seats.Count) - 1)) / Math.Max(5, seats.Count);
            for (var i = 0; i < seats.Count; i++)
            {
                var (seat, player) = seats[i];
                var at = going.FindIndex(p => p.Seat.Id == seat.Id);
                var canClick = CanAsk(letter) && seat.Yes && (at < 0 || spare);
                DrawCard(root, at >= 0 ? club : mine, player, i * (width + Gap), width, seat.Yes, letter.Academy, at < 0 ? null : shares[at], canClick);
            }
        });
    }

    private static (Color Dark, Color Tint) Colours(DataTeam club)
    {
        var tint = RosterSaleMail.TintOf(club);
        if (0.3f * tint.r + 0.59f * tint.g + 0.11f * tint.b < 0.12f) tint = Color.Lerp(tint, Hex(0x4a5a78), 0.7f); // A black club would be a black box.
        return (Color.Lerp(Hex(0x000000), tint, 0.22f), tint);
    }

    private static string ShortName(DataTeam club) => (string.IsNullOrWhiteSpace(club.Nick) ? club.Name : club.Nick).ToUpperInvariant();

    private static RectTransform Poster(RectTransform root, DataTeam club, RosterSaleData.Letter letter, int wanted)
    {
        var (dark, tint) = Colours(club);
        var stage = Fill(root, dark, 0f, 0f, Wide, Hero).Rect;
        stage.gameObject.AddComponent<RectMask2D>();
        RosterSaleMail.Paint(stage, RosterSaleMail.Fade("Roster light", 128, 2, (x, _) => x), tint, 0f, 0f, Wide, Hero);
        Logo(stage, club, (40f, 44f, 190f), (-90f, -130f, 600f));
        RosterSaleMail.Word(stage, ShortName(club), Color.Lerp(tint, White, 0.3f) with { a = 0.8f }, 1000f, 89f, 597f);
        Write(stage, wanted == 5 ? T("THEY WANT YOUR FIVE") : T("THEY WANT YOUR PLAYERS"), 18f, Hex(0xf7a02d), 270f, 34f, 690f, 28f, bold: true, spacing: 25f);
        RosterSaleMail.Strong(stage, club.Name.ToUpperInvariant(), 60f, White, 268f, 64f, 700f, 64f);
        var place = AnalystEventEngine.WorldPlace(club);
        Write(stage, letter.Academy ? T($"#{place} in the world, they need a new academy team") : T($"#{place} in the world, they need a new main team"), 19f, Pale, 271f, 134f, 700f, 28f);
        var leave = new DateTime((letter.Answered ? letter.Leave : RosterSaleData.Day + 1) * TimeSpan.TicksPerDay);
        Write(stage, T($"The money goes to your academy's budget on {leave:d MMMM} at the earliest."), 17f, Pale, 271f, 286f, 700f, 26f);
        return stage;
    }

    /// <summary>The logo, and once more large and faint behind everything.</summary>
    private static void Logo(RectTransform stage, DataTeam club, (float X, float Y, float Side) small, (float X, float Y, float Side) large)
    {
        if (string.IsNullOrEmpty(club.LogoKey)) return;
        var logo = NativeUi.Logo(stage, club).Place(small.X, small.Y, small.Side, small.Side);
        if (logo.Rect.GetComponent<Image>().sprite is { } sprite) Icon(stage, sprite, large.X, large.Y, large.Side, large.Side).color = new Color(1f, 1f, 1f, 0.03f);
        logo.Rect.SetAsLastSibling();
    }

    /// <summary>The three facts and the buttons. While the price can still change, they follow the slider.</summary>
    private static void DrawFacts(RectTransform stage, RectTransform buttons, DataTeam club, RosterSaleData.Letter letter, RosterSale.Terms terms, int going)
    {
        void Fact(RectTransform into, float x, float width, string label, string value, Color color)
        {
            Write(into, label, 16f, Hex(0xbcd0ee), x, 190f, width, 24f);
            RosterSaleMail.Strong(into, value, 32f, color, x, 214f, width, 40f);
        }

        if (!CanAsk(letter))
        {
            Fact(stage, 270f, 215f, letter.Asked ? T("Their first offer") : OfferFor(going), Deal.Money(letter.Asked ? RosterSale.FirstOffer(letter) : letter.Price), White);
            Fact(stage, 500f, 215f, T("They pay"), Deal.Money(letter.Price), White);
            Fact(stage, 730f, 250f, T("Their answer"), letter.Answered ? T("Agreed") : T("Last offer"), Go);
            var x = 0f;
            if (!letter.Answered && RosterSaleData.Day <= letter.Deadline)
            {
                Button(buttons, T("Accept"), () => RosterSale.Answer(letter.Key, true), ButtonColor.Green, 0f, 200f, "Take roster");
                Button(buttons, T("Decline"), () => RosterSale.Answer(letter.Key, false), ButtonColor.Red, 214f, 160f, "Refuse roster");
                x = 388f;
            }
            ViewClub(x);
            Note(buttons, x + 184f, letter.Answered ? T("You agreed on this sale. The players leave once neither team is in a tournament.") : After(going), Grey);
            return;
        }

        Fact(stage, 270f, 215f, OfferFor(going), Deal.Money(terms.Offer), White);
        var parts = new List<ContractPage.Redrawn>();
        if (terms.Top > terms.Offer) NativeUi.Slider(stage, _step, 0f, Steps, value =>
        {
            if (Mathf.RoundToInt(value) == _step) return;
            _step = Mathf.RoundToInt(value);
            foreach (var part in parts) part.Draw();
        }, whole: true).Place(500f, 260f, 200f, 20f).Rect.name = "Roster price";
        parts.Add(new(stage, area =>
        {
            var price = PriceAt(terms);
            var chance = terms.Chance(price);
            var same = IsTheirs(price);
            Fact(area, 500f, 215f, T("You ask"), Deal.Money(price), White);
            Fact(area, 730f, 250f, T("Their answer"), same ? T("Their own offer") : T(RosterSaleRules.ChanceWords(chance)), chance >= 40 ? Go : Stay);
        }));
        parts.Add(new(buttons, area =>
        {
            var price = PriceAt(terms);
            var send = Button(area, IsTheirs(price) ? T("Accept") : T("Send"), Send, IsTheirs(price) ? ButtonColor.Green : ButtonColor.Cyan, 0f, 200f, "Send roster");
            var isShort = price > terms.Budget;
            send.Enabled = !isShort;
            Note(area, 398f, isShort ? T("The buyer does not have the money.") : IsTheirs(price) ? After(going)
                : T("You can ask once. They agree, meet you halfway or walk away.") + " " + After(going), isShort ? Stay : Grey);
        }));
        ViewClub(214f);

        bool IsTheirs(int price) => _kept.Count == 0 && price == terms.Offer;
        void ViewClub(float x) => Button(buttons, T("View club"), () => GamePages.OpenTeam(club), ButtonColor.Cyan, x, 160f, "View roster club");
    }

    private static NativeButton Button(RectTransform into, string caption, Action onClick, ButtonColor color, float x, float width, string name)
    {
        var button = TrainingPage.SmallButton(into, caption, onClick, color, x, 0f, 46f, 17f, width);
        button.Rect.name = name;
        return button;
    }

    private static void Note(RectTransform into, float x, string text, Color color) => Write(into, text, 17f, color, x, 0f, Wide - x, 46f);

    private static string OfferFor(int going) => going switch
    {
        3 => T("They offer for three"),
        4 => T("They offer for four"),
        5 => T("They offer for five"),
        _ => T($"They offer for {going}"),
    };

    private static string After(int going)
    {
        var left = RosterSale.Left(going);
        return left == 0 ? T("After the sale your academy has no players and starts again at the bottom of the ranking.")
            : T(left, "After the sale your academy has one player and starts again at the bottom of the ranking.",
                $"After the sale your academy has {left} players and starts again at the bottom of the ranking.");
    }

    /// <param name="club">Where the player will be: the buyer, or your own.</param>
    /// <param name="share">Their part of the price, or null for someone who stays.</param>
    private static void DrawCard(RectTransform root, DataTeam club, DataPlayer player, float x, float width, bool yes, bool academy, int? share, bool canClick)
    {
        var isNarrow = width < 230f;
        var pad = isNarrow ? 12f : 20f;
        var room = width - 2f * pad;
        var (dark, tint) = Colours(club);
        var card = Fill(root, dark, x, Cards, width, Tall);
        var id = player.Id;
        card.Rect.name = $"Roster card {id}";
        if (canClick) card.Clickable(() => Toggle(id));
        card.Rect.gameObject.AddComponent<RectMask2D>();
        RosterSaleMail.Paint(card.Rect, RosterSaleMail.Fade("Roster card", 2, 64, (_, y) => 1f - y / 0.8f), tint, 0f, 0f, width, Tall);
        var logo = isNarrow ? 36f : 52f;
        Logo(card.Rect, club, (14f, 14f, logo), (-30f, -40f, 370f));
        RosterSaleMail.Stand(card.Rect, player, (width / 2f, 346f, 330f, 1f), 1f, Color.Lerp(dark, tint, 0.3f));
        RosterSaleMail.Paint(card.Rect, RosterSaleMail.Fade("Roster card shade", 2, 64, (_, y) => y / 0.45f), Color.Lerp(Hex(0x000000), dark, 0.6f) with { a = 0.96f }, 0f, 190f, width, Tall - 190f);

        var age = T($"{player.Age} years");
        // A narrow card has no room for the age beside the name.
        if (isNarrow) Write(card.Rect, age, 15f, Hex(0xcfd8e6), 14f + logo, 20f, width - 14f - logo - pad, 24f, TextAlignmentOptions.MidlineRight);
        else Write(card.Rect, age, 17f, Hex(0xcfd8e6), width - pad - 80f, 300f, 80f, 26f, TextAlignmentOptions.MidlineRight);
        RosterSaleMail.Strong(card.Rect, player.Nick, 36f, White, pad, 288f, isNarrow ? room : room - 90f, 42f);
        Write(card.Rect, !yes ? T("Wants to stay") : player.IsIGL ? T("Captain") : T("Wants to go"), 17f, yes ? Go : Stay, pad, 336f, room, 24f, bold: true);
        Write(card.Rect, RosterSale.Reason(player, yes, academy), 16f, Hex(0xcfd8e6), pad, 360f, room, 24f);
        Write(card.Rect, share is { } sum ? T($"Goes, {Deal.Money(sum)}") : T("Stays with you"), 20f, White, pad, 398f, room, 28f, bold: true);
        if (canClick) LightUp(card, Fill(card.Rect, Color.white, 0f, 0f, width, Tall));
    }
}
