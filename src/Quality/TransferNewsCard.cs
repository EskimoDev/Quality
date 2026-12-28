using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Quality.CardParts;
using static Quality.ReportParts;

namespace Quality;

/// <summary>
/// The card in the game's transfer news: the most expensive deal at the top, all deals in numbers, the next two, a caster's comment, the clubs
/// that spent and earned most, and then the other deals in rows. Below an article about the first deal it starts with the numbers, and that deal
/// is a row.
/// </summary>
internal static class TransferNewsCard
{
    /// <summary>As in the game: a list of up to 14 is shown whole, and a longer one starts with 12.</summary>
    private const int Most = 14, Cut = 12;

    private const int FormMaps = 5;
    private const string Arrow = "»", None = "–";

    /// <param name="Podium">The three most expensive deals. Empty if nobody paid anything.</param>
    /// <param name="Others">The rest, the paid ones first.</param>
    /// <param name="Own">A view of the game's with nothing in it, for what only its own functions can do.</param>
    private sealed record Digest(ReportEmail Email, EmailsDatabase Texts, TransferNewsDigest Numbers, IReadOnlyList<ContractOffer> Podium, IReadOnlyList<ContractOffer> Others, EmailTransferNewsView Own, float Scale)
    {
        internal ContractOffer First => Podium.Count > 0 ? Podium[0] : Others[0];
    }

    internal static void Draw(Panel panel, ReportEmail email, TransferNewsContent content)
    {
        var offers = new Il2CppSystem.Collections.Generic.List<ContractOffer>();
        foreach (var offer in content.OffersData.Snapshot()) if (offer != null) offers.Add(offer);
        if (offers.Count == 0 || CreatorDataEmails.Emails is not { } texts) return;
        var numbers = TransferNewsDigest.Build(offers.Cast<Il2CppSystem.Collections.Generic.IEnumerable<ContractOffer>>());
        var (podium, others) = (numbers.Podium.Snapshot(), numbers.Others.Snapshot());
        if (podium.Count + others.Count == 0) return;
        email.Frame = Neutral.Edge;
        DrawCard(panel, (root, scale) =>
        {
            var style = Label(root, "", Least, White);
            style.Visible = false;
            var own = EmailTransferNewsView.Create(Fill(root, Color.clear, 0f, 0f, 0f, 0f).Rect, Tmp(style));
            var d = new Digest(email, texts, numbers, podium, others, own, scale);

            var y = email.IsBelowCard ? DrawTitle(root, d) : DrawTop(root, d);
            if (podium.Count + others.Count > 1) y += DrawTotals(root, d, y);
            if (!email.IsBelowCard && podium.Count > 1) y += DrawNext(root, d, y);
            y += DrawCaster(root, d, y);
            if (podium.Count + others.Count > 1) y += DrawClubs(root, d, y);
            if (email.IsBelowCard)
            {
                if (podium.Count > 0) y += DrawDeals(root, d, texts.TransferNewsTopDeals, podium, y, withForm: true);
                if (others.Count > 0) y += DrawDeals(root, d, podium.Count > 0 ? texts.TransferNewsOtherDeals : texts.TransferNewsAllDeals, others, y);
            }
            else if ((podium.Count > 0 ? others : others.Skip(1).ToList()) is { Count: > 0 } rest) y += DrawDeals(root, d, texts.TransferNewsOtherDeals, rest, y);
            return y;
        });
    }

    // The facts of a deal

    private static string NameOf(DataUser? person) => person == null ? None : LinkFormatter.DisplayName(person) is { Length: > 0 } name ? name : person.Nick ?? None;
    private static Action? Open(DataUser? person) => person == null ? null : () => ComingUp.OpenPerson(person);
    private static string Money(long amount) => EmailTransferNewsView.Money(amount);
    private static bool IsLoan(ContractOffer deal) => TransferNewsDigest.KindOf(deal) == TransferNewsDigest.DealKind.Loan;
    private static bool IsPaid(ContractOffer deal) => TransferNewsDigest.KindOf(deal) == TransferNewsDigest.DealKind.Transfer;
    private static string KindOf(Digest d, ContractOffer deal) => EmailTransferNewsView.KindLabel(TransferNewsDigest.KindOf(deal), d.Texts);

    /// <summary>How long the loan or the new contract lasts, or "".</summary>
    private static string TermOf(Digest d, ContractOffer deal) =>
        IsLoan(deal) ? string.Format(d.Texts.TransferNewsLoanUntil, deal.GetLoanEndDateText()) : EmailTransferNewsView.ContractUntil(deal, d.Texts) ?? "";

    /// <summary>The flag with age and role, and then the term.</summary>
    private static IEnumerable<Fact> FactsOf(Digest d, ContractOffer deal)
    {
        if (deal.User is { } person)
        {
            Func<Transform, NativePart>? flag = string.IsNullOrEmpty(person.Country) ? null : into => NativeUi.Flag(into, person.Country);
            yield return new(EmailTransferNewsView.PersonMeta(person, d.Texts) ?? "", flag);
        }
        if (TermOf(d, deal) is { Length: > 0 } term) yield return new(term);
    }

    /// <summary>
    /// Why the player can't move yet, or "". The game works that out with a Nullable, which is empty most of the time and then can't be read. So
    /// its own function writes the text, and only that is taken from it.
    /// </summary>
    private static string LockOf(Digest d, ContractOffer deal)
    {
        var box = Fill(d.Own.transform, Color.clear, 0f, 0f, 0f, 0f);
        try
        {
            d.Own.LockBadge(box.Rect, deal);
            return box.Rect.GetComponentsInChildren<TMP_Text>(true).FirstOrDefault()?.text ?? "";
        }
        finally { box.Remove(); }
    }

    /// <summary>The last maps, oldest first, and what the game says about them.</summary>
    private static (string Text, IReadOnlyList<(string Value, float Impact, Color Ink)> Maps) FormOf(Digest d, ContractOffer deal)
    {
        var maps = deal.User is { } person ? TransferNewsForm.LastMaps(person, FormMaps).Snapshot() : new List<TransferNewsForm.MapForm>();
        if (maps.Count == 0) return ("", Array.Empty<(string, float, Color)>());
        maps.Reverse();
        return (string.Format(d.Texts.TransferNewsLastMaps, $"{maps.Sum(m => m.Kills)}", $"{maps.Sum(m => m.Deaths)}"),
            maps.Select(m => (Averages.Two(m.Impact), m.Impact, m.Result switch { ResultType.Win => MvpCard.Green, ResultType.Loss => MvpCard.Red, _ => White })).ToList());
    }

    /// <summary>A club's logo, name and world rank, or a dash without a club.</summary>
    private static void DrawClub(Transform root, string? teamId, float x, float y, float width, float height, float logo, float size)
    {
        if (string.IsNullOrEmpty(teamId) || DataTeams.Get(teamId) is not { } team)
        {
            Write(root, None, size, Soft, x, y, width, height);
            return;
        }
        NativeUi.Logo(root, team, true).PlaceInMiddle(x, y + (height - logo) / 2f, logo, logo);
        var left = x + logo + 8f;
        var rank = team.PrevRank > 0 ? Label(root, $"#{team.PrevRank}", Mathf.Max(Least, size * 0.7f), Soft) : null;
        var end = WriteClub(root, teamId, null, size, left, y, x + width - left - (rank == null ? 0f : WidthOf(rank) + 6f), height);
        if (rank == null) return;
        Tmp(rank).alignment = TextAlignmentOptions.MidlineLeft;
        rank.Place(end + 6f, y, WidthOf(rank), height);
    }

    /// <summary>From one club to the other, beside each other.</summary>
    private static void DrawMove(Transform root, ContractOffer deal, float x, float y, float width, float height, float logo, float size)
    {
        const float arrow = 34f;
        var side = (width - arrow) / 2f;
        DrawClub(root, deal.TeamOutput, x, y, side, height, logo, size);
        Write(root, Arrow, size + 2f, Soft, x + side + 6f, y, arrow - 12f, height, TextAlignmentOptions.Midline);
        DrawClub(root, MemberContract.ResolveDestinationTeamId(deal), x + side + arrow, y, side, height, logo, size);
    }

    /// <summary>The last maps in one line. Returns where it ends.</summary>
    private static float DrawForm(Transform root, Digest d, ContractOffer deal, float x, float y, float width, float height)
    {
        const float each = 42f;
        var (text, maps) = FormOf(d, deal);
        if (maps.Count == 0) return x;
        var words = Write(root, text, 14f, Soft, x, y, width - each * maps.Count - 8f, height);
        var left = x + Mathf.Min(width - each * maps.Count, WidthOf(words) + 8f);
        for (var i = 0; i < maps.Count; i++) Write(root, maps[i].Value, 15f, maps[i].Ink, left + each * i, y, each - 4f, height, TextAlignmentOptions.Midline, bold: true);
        return left + each * maps.Count;
    }

    private static void DrawLock(Transform root, string text, float x, float y, float width, float height) =>
        Write(root, text, 14f, EmailTransferNewsView.LockColor, x, y, width, height);

    // The top

    private static string DayOf(Digest d) => string.Format(d.Texts.TransferNewsEyebrow, DateExtensions.ToLocalizedString(d.Email.Email.Date, EmailTransferNewsView.DayFormat()));

    private static float DrawTop(Transform root, Digest d)
    {
        var (deal, person) = (d.First, d.First.User);
        var stage = DrawHero(root, Neutral, null, isForPeople: true);
        if (person != null) DrawPhoto(stage, person, Middle, Hero - Edge, 300f, d.Scale);

        Write(stage, d.Texts.TransferNewsTitle, 20f, White, Left, 14f, LeftWidth, 26f, bold: true);
        Write(stage, DayOf(d), 15f, White, Left, 41f, LeftWidth, 20f);
        var words = Label(stage, d.Texts.TransferNewsSubtitle, 14f, Soft);
        words.Place(Left, 63f, LeftWidth, Shrink(words, LeftWidth, 38f));

        var isPaid = IsPaid(deal);
        if (isPaid) Write(stage, d.Texts.TransferNewsRecord, 17f, White, Left, 116f, LeftWidth, 22f, bold: true);
        Write(stage, isPaid ? Money(deal.TransferPrice) : KindOf(d, deal), 72f, White, Left, 136f, LeftWidth, 80f, bold: true, spacing: -4f);
        WriteName(stage, NameOf(person), null, Open(person), 42f, Left, 216f, LeftWidth, 50f, isTitle: true);
        Flow(stage, FactsOf(d, deal), Left, 267f, LeftWidth, 15f);

        DrawProof(stage, d, deal);
        return Hero;
    }

    /// <summary>The right side: both clubs, the last maps as bars and why the player can't move yet.</summary>
    private static void DrawProof(Transform stage, Digest d, ContractOffer deal)
    {
        const float from = 46f, arrow = 26f, to = 70f, gap = 14f, bar = 36f, chart = 24f + 20f + bar, note = 40f;
        var ((text, maps), held) = (FormOf(d, deal), LockOf(d, deal));
        var height = from + arrow + to + (maps.Count > 0 ? gap + chart : 0f) + (held != "" ? gap + note : 0f);
        var y = (Hero - Edge - height) / 2f;

        DrawClub(stage, deal.TeamOutput, Right, y, RightWidth, from, 40f, 20f);
        y += from;
        Write(stage, Arrow, 24f, Soft, Right, y, 64f, arrow, TextAlignmentOptions.Midline, bold: true);
        y += arrow;
        DrawClub(stage, MemberContract.ResolveDestinationTeamId(deal), Right, y, RightWidth, to, 64f, 30f);
        y += to;

        if (maps.Count > 0)
        {
            const float column = 56f, thick = 34f;
            y += gap;
            Write(stage, text, 15f, Hex(0xe2e6ed), Right, y, RightWidth, 22f);
            var line = y + chart;
            for (var i = 0; i < maps.Count; i++)
            {
                // An impact of 2 or more fills the height.
                var (left, tall) = (Right + column * i, bar * Mathf.Clamp(maps[i].Impact / 2f, 0.06f, 1f));
                Fill(stage, maps[i].Ink, left + (column - thick) / 2f, line - tall, thick, tall);
                Write(stage, maps[i].Value, 15f, White, left, line - tall - 20f, column, 20f, TextAlignmentOptions.Midline, bold: true);
            }
            Fill(stage, Neutral.Edge, Right, line, column * maps.Count, 2f);
            y += chart;
        }
        if (held == "") return;
        y += gap;
        Fill(stage, Hex(0x0b1018), Right, y, RightWidth, note);
        Fill(stage, EmailTransferNewsView.LockColor, Right, y, Edge, note);
        var words = Label(stage, held, 15f, White);
        var high = Shrink(words, RightWidth - 28f, note - 4f);
        words.Place(Right + 14f, y + (note - high) / 2f, RightWidth - 28f, high);
    }

    /// <summary>The top below an article, which already shows the first deal.</summary>
    private static float DrawTitle(Transform root, Digest d)
    {
        const float height = 74f, day = 300f;
        Fill(root, Ground, 0f, 0f, Wide, height);
        Write(root, d.Texts.TransferNewsTitle, 24f, White, Margin, 10f, Wide - 2f * Margin - day, 32f, bold: true);
        Write(root, d.Texts.TransferNewsSubtitle, 15f, Soft, Margin, 42f, Wide - 2f * Margin - day, 22f);
        Write(root, DayOf(d), 15f, White, Wide - Margin - day, 10f, day, 32f, TextAlignmentOptions.MidlineRight);
        return height;
    }

    // All deals together

    private static float DrawTotals(Transform root, Digest d, float y)
    {
        Fill(root, Neutral.Wash, 0f, y, Wide, Band);
        Fill(root, Neutral.Edge, 0f, y, Wide, 1f);
        var n = d.Numbers;
        var figures = new List<(string, string, Color)>
        {
            ($"{d.Podium.Count + d.Others.Count}", d.Texts.TransferNewsAllDeals, White), ($"{n.PaidCount}", d.Texts.TransferNewsPaid, White),
            ($"{n.FreeCount}", d.Texts.TransferNewsFree, White), ($"{n.LoanCount}", d.Texts.TransferNewsLoans, White),
        };
        if (n.BiggestFee > 0) figures.Add((Money(n.BiggestFee), d.Texts.TransferNewsBiggestFee, White));
        var room = DrawFigures(root, figures, Neutral.Wash, Wide - Margin, y + 14f) - Margin;
        Write(root, Money(n.TotalFees), 40f, White, Margin, y + 10f, room, 46f, bold: true, spacing: -3f);
        Write(root, d.Texts.TransferNewsTotalFees, 14f, Pale, Margin, y + 57f, room, 20f);
        return Band;
    }

    // The next two

    private static float DrawNext(Transform root, Digest d, float y)
    {
        const float picture = 140f, pad = 16f, under = 26f;
        var next = d.Podium.Skip(1).Select(deal => (Deal: deal, Lock: LockOf(d, deal))).ToList();
        var each = Wide / next.Count;
        // The facts can need two lines, so they are drawn once to see how high everything gets.
        var facts = next.Max(n =>
        {
            var probe = Fill(root, Color.clear, 0f, 0f, 0f, 0f);
            var tall = Flow(probe.Rect, FactsOf(d, n.Deal), 0f, 0f, each - picture - 2f * pad, 14f);
            probe.Remove();
            return tall;
        });
        var height = Mathf.Max(160f, 45f + facts + 55f + (next.Any(n => n.Lock != "") ? under : 0f) + 10f);
        Fill(root, Ground, 0f, y, Wide, height);
        Fill(root, Neutral.Edge, 0f, y, Wide, Edge);
        for (var i = 0; i < next.Count; i++)
        {
            var (deal, held) = next[i];
            var (left, room) = (each * i + picture + pad, each - picture - 2f * pad);
            DrawFace(root, Neutral, deal.User, d.Scale, each * i, y + Edge, picture, height - Edge, 0.64f, 180f);
            if (i > 0) Fill(root, Rule, each * i, y + Edge, 1f, height - Edge);

            var fee = Label(root, Money(deal.TransferPrice), 24f, White, true, -2f);
            var wide = WidthOf(fee);
            fee.Place(left + room - wide, y + 12f, wide, 32f);
            Tmp(fee).alignment = TextAlignmentOptions.MidlineRight;
            WriteName(root, NameOf(deal.User), null, Open(deal.User), 24f, left, y + 12f, room - wide - 12f, 32f, isTitle: true);
            var at = y + 45f;
            at += Flow(root, FactsOf(d, deal), left, at, room, 14f);
            DrawMove(root, deal, left, at, room, 30f, 24f, 16f);
            DrawForm(root, d, deal, left, at + 31f, room, 24f);
            if (held != "") DrawLock(root, held, left, at + 55f, room, under);
        }
        return height;
    }

    // The caster

    /// <summary>A comment on the day by one of the game's casters, who is always the same for the same email. Nothing if the game has no words for it.</summary>
    private static float DrawCaster(Transform root, Digest d, float y)
    {
        const float icon = 48f, pad = 14f, x = Margin + icon + 16f, head = 20f;
        var seed = TransferNewsCasterLine.BuildSeed(d.Email.Email.Date, d.Podium.Count > 0 ? d.Podium[0].Id : null);
        var club = MemberContract.ResolveDestinationTeamId(d.First) is { Length: > 0 } id ? DataTeams.Get(id)?.Nick : null;
        var phrase = TransferNewsCasterLine.Format(TransferNewsCasterLine.GetTone(d.Numbers), seed, NameOf(d.First.User), club ?? "", Money(d.First.TransferPrice));
        if (string.IsNullOrEmpty(phrase)) return 0f;

        var ground = Fill(root, Neutral.Wash, 0f, y, Wide, 0f);
        var line = Fill(root, Neutral.Ink, 0f, y, Edge, 0f);
        var label = Write(root, d.Texts.TransferNewsCasterLabel, 14f, Soft, x, y + pad, 500f, head);
        var words = Label(root, phrase, 18f, White);
        var tall = HeightOf(words, Wide - Margin - x);
        words.Place(x, y + pad + head + 2f, Wide - Margin - x, tall);
        var height = Mathf.Max(icon, head + 2f + tall) + 2f * pad;
        ground.Place(0f, y, Wide, height);
        line.Place(0f, y, Edge, height);

        // The game loads the picture and the name in the background and turns both on when they are there.
        var registry = EmailTransferNewsView.CasterRegistry();
        var caster = registry == null || registry.casters == null ? -1 : TransferNewsCasterLine.PickCaster(seed, registry.casters.Length);
        if (caster < 0) return height;
        var picture = Fill(root, White, Margin, y + (height - icon) / 2f, icon, icon).Rect.GetComponent<Image>();
        (picture.preserveAspect, picture.enabled) = (true, false);
        var from = x + WidthOf(label) + 10f;
        var name = Label(root, "", 15f, White, true).Place(from, y + pad, Wide - Margin - from, head);
        (Tmp(name).alignment, Tmp(name).textWrappingMode) = (TextAlignmentOptions.MidlineLeft, TextWrappingModes.NoWrap);
        name.Visible = false;
        d.Own.LoadCasterAndShow(registry, caster, picture, Tmp(name));
        return height;
    }

    // The clubs that spent and earned most

    private static float DrawClubs(Transform root, Digest d, float y)
    {
        const float head = 42f;
        var n = d.Numbers;
        var clubs = new List<(string Label, string Id, long Amount, string Deals, Color Ink)>();
        if (!string.IsNullOrEmpty(n.TopSpenderId)) clubs.Add((d.Texts.TransferNewsTopSpender, n.TopSpenderId, n.TopSpenderAmount, string.Format(d.Texts.TransferNewsBuys, $"{n.TopSpenderDeals}"), MvpCard.Red));
        if (!string.IsNullOrEmpty(n.TopEarnerId)) clubs.Add((d.Texts.TransferNewsTopEarner, n.TopEarnerId, n.TopEarnerAmount, string.Format(d.Texts.TransferNewsSales, $"{n.TopEarnerDeals}"), MvpCard.Green));
        if (clubs.Count == 0) return 0f;

        Fill(root, Ground, 0f, y, Wide, head);
        Fill(root, Neutral.Edge, 0f, y, Wide, Edge);
        Write(root, d.Texts.TransferNewsClubsOfDay, 20f, White, Margin, y + 10f, Wide - 2f * Margin, 25f, bold: true);
        Fill(root, Neutral.Wash, 0f, y + head, Wide, Band);
        const float logo = 56f, half = Wide / 2f;
        for (var i = 0; i < clubs.Count; i++)
        {
            var (label, id, amount, deals, ink) = clubs[i];
            var (left, top) = (half * i + Margin, y + head);
            if (i > 0) Fill(root, Color.Lerp(Neutral.Wash, White, 0.22f), half, top + 14f, 1f, Band - 28f);
            if (DataTeams.Get(id) is { } team) NativeUi.Logo(root, team, true).PlaceInMiddle(left, top + (Band - logo) / 2f, logo, logo);
            var x = left + logo + 14f;
            var room = DrawFigures(root, new[] { (Money(amount), deals, ink) }, Neutral.Wash, half * (i + 1) - Margin, top + 14f, 26f, gap: 14f) - x;
            Write(root, label, 14f, Pale, x, top + 15f, room, 20f);
            WriteClub(root, id, None, 24f, x, top + 36f, room, 34f);
        }
        return head + Band;
    }

    // Deals in rows

    // Where each part of a row starts.
    private const float Photo = 42f, FlagAt = Margin + Photo + 10f, NameAt = FlagAt + 32f, MoveAt = 306f, KindAt = 716f, PriceAt = 836f;

    /// <param name="withForm">Adds the last maps below each.</param>
    private static float DrawDeals(Transform root, Digest d, string title, IReadOnlyList<ContractOffer> deals, float y, bool withForm = false)
    {
        const float above = 14f, head = 34f, below = 12f;
        var ground = Fill(root, Ground, 0f, y, Wide, 0f);
        Fill(root, Neutral.Edge, 0f, y, Wide, Edge);
        var heading = Write(root, title, 20f, White, Margin, y + above, 600f, 25f, bold: true);
        Write(root, $"{deals.Count}", 16f, Soft, Margin + WidthOf(heading) + 12f, y + above, 60f, 25f);
        var (top, shown) = (y + above + head, RowsOf(d.Email, "deals", deals.Count, Most, Cut));
        for (var i = 0; i < shown; i++)
        {
            if (i > 0) Fill(root, Rule, Margin, top, Wide - 2f * Margin, Thin);
            top += DrawDeal(root, d, deals[i], top, withForm);
        }
        if (shown < deals.Count)
        {
            Fill(root, Rule, Margin, top, Wide - 2f * Margin, Thin);
            DrawShowAll(root, d.Email, "deals", string.Format(d.Texts.TransferNewsShowAll, $"{deals.Count}"), Margin, top, Wide - 2f * Margin);
            top += ShowAll;
        }
        ground.Place(0f, y, Wide, top + below - y);
        return top + below - y;
    }

    private static float DrawDeal(Transform root, Digest d, ContractOffer deal, float y, bool withForm)
    {
        const float row = 52f, under = 24f, flag = 24f, end = Wide - Margin;
        var person = deal.User;
        if (person != null)
        {
            PhotoOf(root, person).PlaceInMiddle(Margin, y + (row - Photo) / 2f, Photo, Photo);
            if (!string.IsNullOrEmpty(person.Country)) NativeUi.Flag(root, person.Country).PlaceInMiddle(FlagAt, y + (row - flag) / 2f, flag, flag);
        }
        WriteName(root, NameOf(person), null, Open(person), 17f, NameAt, y + 5f, MoveAt - NameAt - 12f, 24f);
        if (person != null) Write(root, EmailTransferNewsView.PersonMeta(person, d.Texts) ?? "", 14f, Soft, NameAt, y + 28f, MoveAt - NameAt - 12f, 18f);
        DrawMove(root, deal, MoveAt, y, KindAt - MoveAt - 12f, row, 28f, 16f);
        var kind = Label(root, KindOf(d, deal), 15f, IsPaid(deal) ? White : Soft);
        var high = Shrink(kind, PriceAt - KindAt - 10f, row - 8f);
        kind.Place(KindAt, y + (row - high) / 2f, PriceAt - KindAt - 10f, high);

        var term = Label(root, TermOf(d, deal), 14f, Soft);
        var isPaid = IsPaid(deal);
        var tall = Shrink(term, end - PriceAt, isPaid ? 20f : row - 8f);
        term.Place(PriceAt, isPaid ? y + 29f : y + (row - tall) / 2f, end - PriceAt, tall);
        Tmp(term).alignment = TextAlignmentOptions.MidlineRight;
        if (isPaid) Write(root, Money(deal.TransferPrice), 19f, White, PriceAt, y + 4f, end - PriceAt, 25f, TextAlignmentOptions.MidlineRight, bold: true);

        var at = withForm ? DrawForm(root, d, deal, NameAt, y + row - 2f, 520f, under - 2f) : NameAt;
        var held = LockOf(d, deal);
        if (held != "") DrawLock(root, held, at > NameAt ? at + 16f : NameAt, y + row - 2f, end - at - 16f, under - 2f);
        return at > NameAt || held != "" ? row + under : row;
    }
}
