using System;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Quality.CardParts;
using static Quality.TrainingPage;

namespace Quality;

internal static partial class RivalBids
{
    private static string? _stop;

    private static void AttachMail()
    {
        EmailCards.Register(Plugin.Id, Key, Draw);
        EmailCards.RegisterQuestion(Plugin.Id, Key, card => Question(card.Data) != null);
        DayAdvance.Before(Plugin.Id, day =>
        {
            var id = _stop;
            _stop = null;
            if (id == null || !Skips.IsSkipping || Question(id) is not { } bid) return;
            day.Stop();
            Messages.Show(T("Skip stopped. Another club has made a contract offer."), 20f, T("Open letter"),
                () => { if (Letter(bid) is { } letter) Emails.Open(letter); });
        });
    }

    private static Contest? Question(string id)
    {
        lock (PlusContracts.Gate) return PlusContracts.IsActive && Switch.Value && _book.Live is { Final: false, Letter: > 0 } bid
            && bid.Id == id && Today < bid.Until ? bid : null;
    }

    internal static Contest? Editing(DataPlayer player) =>
        _book.Live is { } bid && bid.Player == player.Id ? Question(bid.Id) : null;

    private static string Subject(DataPlayer player) => T($"Two offers for {player.Nick}");

    private static DataEmail? Letter(Contest bid) => DataPlayers.Get(bid.Player) is { } player
        ? DataEmails.Emails.Snapshot().LastOrDefault(e => e != null && e.Date.Ticks == bid.Letter && e.Subject == Subject(player)) : null;

    private static string Decision(Contest bid, DataPlayer player) => T($"{player.Nick} has two offers and decides on {bid.Until:d MMMM}.");

    private static void Invite(Contest bid, DataPlayer player, DataTeam rival)
    {
        var body = Decision(bid, player) + " " + T("You can improve yours once.") + "\n\n"
            + T($"{Emails.Link(rival)} offer ${bid.Them.Wage:N0} a month for {bid.Them.Months} months, a signing bonus of ${bid.Them.Bonus:N0} and a place in the team ({PlusPlaces.NameOf(bid.Them.Place)}).");
        bid.Letter = EmailCards.Send(Plugin.Id, Key, bid.Id, Subject(player), body, EmailAuthorFactory.Create(player)).Date.Ticks;
        Record();
        _stop = bid.Id;
    }

    private static void Result(Contest bid, bool resumed, Reason? reason)
    {
        _stop = null;
        EmailCards.QueueRefresh();
        var player = DataPlayers.Get(bid.Player);
        var who = player == null ? T("The player") : Emails.Link(player);
        var rival = DataTeams.Get(bid.Rival);
        var club = rival == null ? T("the other club") : Emails.Link(rival);
        var body = reason == null ? T("The other bid is closed.") + " " + (resumed ? T("Your contract offer is back in ordinary talks.") : T("Your contract offer has ended."))
            : (resumed ? T($"{who} turned down {club} and will carry on talking to you.") : T($"{who} chose {club}. Your offer has ended.")) + " " + (reason switch
            {
                Reason.Pay => T("The wage and signing bonus made the difference."),
                Reason.Place => T("The chance to start made the difference."),
                Reason.Rank => T("The club's world ranking made the difference."),
                Reason.Friends => T("A friend at the club made the difference."),
                Reason.Length => T("The longer contract made the difference."),
                _ => T("The offers were level. Yours came first.")
            });
        Emails.Send(player == null ? T("The other bid is closed.") : T($"The decision on {player.Nick}"), body);
    }

    private static void Leave(string id)
    {
        PlusContracts.Run(() =>
        {
            if (Question(id) is not { } bid) return;
            bid.Final = true;
            Record();
        });
        EmailCards.Refresh();
    }

    internal static bool Improve(Contest bid, DataPlayer player, int wage, int months, PlusContracts.Terms terms)
    {
        lock (PlusContracts.Gate)
        {
            if (Editing(player) != bid || Original(bid) is not { } sent) return false;
            var answer = new PlusClauses.Renewal(bid.Id, wage, months, terms);
            var us = OurOffer(player, answer);
            // Without a promise the likely place stays the one in the letter, whoever has joined since.
            if (terms.Promise.Place == PlusPlace.None && bid.Answer.Terms.Promise.Place == PlusPlace.None) us = us with { Place = bid.Us.Place };
            if (terms.Academy || months is < 3 or > 60 || wage > 2L * DataFinances.WageBudget || wage < bid.Us.Wage
                || us.Bonus < bid.Us.Bonus || us.Place < bid.Us.Place || us.Pay < bid.Us.Pay
                || terms.Title.Amount < bid.Answer.Terms.Title.Amount || months < bid.Us.Months
                || bid.Answer.Terms.Clause.Amount is > 0 and var clause && (terms.Clause.Amount == 0 || terms.Clause.Amount > clause))
            {
                Messages.Show(T("Keep the offer at least as good. Check the wage, bonuses, place and length."));
                return false;
            }
            // Same first round, fee, start date and reply date. Sending a new talk would lose the agreed transfer.
            sent.Salary = wage;
            sent.DurationMonth = months;
            PlusContracts.KeepOffer(sent, terms, sent.Id);
            _book.Live = bid with { Answer = answer, Us = us, Final = true };
            Record();
            EmailCards.QueueRefresh();
            return true;
        }
    }

    private static void Draw(Panel panel, EmailCard card)
    {
        if (_book.Live is not { } bid || bid.Id != card.Data || !PlusContracts.IsActive || DataPlayers.Get(bid.Player) is not { } player
            || DataTeams.Get(bid.Rival) is not { } rival) return;
        card.Frame = Color.clear;
        OfferLetter(panel, card, (root, scale) =>
        {
            const float wide = OfferWidth, hero = OfferBanner;
            var stage = Fill(root, Hex(0x0b0c0e), 0f, 0f, wide, hero).Rect;
            stage.gameObject.AddComponent<RectMask2D>();
            Side(GlobalValues.DataTeam, bid.Us, false);
            Side(rival, bid.Them, true);
            DrawPhoto(stage, player, wide / 2, hero + 84f, hero + 84f, scale, open: false);
            SquadCards.Draw(stage, SquadCards.Soft("Rival shade", 2, 64, (_, y) => y * y), Hex(0x090b0e, .9f), 0f, 156f, wide, 156f);

            var open = Question(bid.Id) != null;
            Write(root, Decision(bid, player) + " " + (open ? T("You can improve yours once.") : T("Your offer stands.")), 18f, White, 40f, 328f, 1014f, 30f, bold: true);
            Row(370f, T("a month"), Deal.Money(bid.Us.Wage), Deal.Money(bid.Them.Wage), bid.Us.Wage.CompareTo(bid.Them.Wage));
            Row(424f, T("signing bonus"), Bonus(bid.Us), Bonus(bid.Them), bid.Us.Bonus.CompareTo(bid.Them.Bonus));
            Row(478f, T("promised place"), PlusPlaces.NameOf(bid.Us.Place), PlusPlaces.NameOf(bid.Them.Place), bid.Us.Place.CompareTo(bid.Them.Place));
            if (bid.Us.Months != bid.Them.Months || bid.Us.Bonus + bid.Them.Bonus > 0)
                Write(root, T($"Your term is {bid.Us.Months} months. Theirs is {bid.Them.Months} months."), 15f, Soft, 40f, 528f, 1014f, 26f);
            if (open)
            {
                NativeUi.Button(root, T("Improve offer"), () => { if (Question(bid.Id) != null) PopupCreator.Instance.ShowOffer(player); }, ButtonColor.Blue)
                    .Place(40f, OfferButtons, 192f, 44f).Rect.name = "Improve offer";
                NativeUi.Button(root, T("Leave it"), () => Leave(bid.Id), ButtonColor.Blue).Place(252f, OfferButtons, 192f, 44f).Rect.name = "Leave it";
            }

            static string Bonus(Offer offer) => offer.Bonus == 0 ? T("None") : Deal.Money(offer.Bonus);

            void Row(float y, string label, string us, string them, int better)
            {
                Write(root, us, 33f, better > 0 ? Hex(0x3fd46a) : White, 40f, y, 350f, 46f, bold: true);
                Write(root, label, 18f, Soft, 394f, y, 306f, 46f, TextAlignmentOptions.Midline);
                Write(root, them, 33f, better < 0 ? Hex(0x3fd46a) : White, 704f, y, 350f, 46f, TextAlignmentOptions.MidlineRight, bold: true);
            }

            void Side(DataTeam team, Offer offer, bool right)
            {
                var x = right ? 654f : 40f;
                var align = right ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft;
                var ink = SquadCards.ColorOf(team.HexColor) ?? Hex(right ? 0xc0f527 : 0xf1d622);
                Color.RGBToHSV(ink, out var hue, out var saturation, out _);
                ink = Color.HSVToRGB(hue, saturation, 1f);
                var half = Fill(stage, Color.Lerp(Hex(0x0b0c0e), ink, .24f), right ? wide / 2 : 0f, 0f, wide / 2, hero).Rect;
                half.gameObject.AddComponent<RectMask2D>();
                if (!string.IsNullOrEmpty(team.LogoKey))
                {
                    var logo = NativeUi.Logo(half, team).Place(right ? 399f : 40f, 24f, 108f, 108f);
                    if (logo.Rect.GetComponent<Image>().sprite is { } sprite) Icon(half, sprite, -12f, -129f, 570f, 570f).color = ink with { a = .12f };
                    logo.Rect.SetAsLastSibling();
                }
                Write(root, right ? T("THEIR OFFER") : T("YOUR OFFER"), 18f, ink.grayscale < .55f ? Color.Lerp(ink, White, .5f) : ink, x, 170f, 400f, 28f, align, bold: true, spacing: 26f);
                Write(root, TournamentStage.ShortOf(team).ToUpperInvariant(), 48f, White, x, 197f, 400f, 54f, align, bold: true);
                Write(root, offer.Rank > 0 ? T($"#{offer.Rank} in the world") : T("Unranked"), 18f, White, x, 254f, 400f, 30f, align);
            }
        });
    }
}
