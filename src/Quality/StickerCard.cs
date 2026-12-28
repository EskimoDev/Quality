using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;
using static Quality.ReportParts;

namespace Quality;

/// <summary>
/// The card in the email about the money from a club's stickers at a Major: the whole sum at the top, then every sticker on a step that is higher
/// the more it brings in, and the matches that sold them. The email about older stickers that sell again has nothing but its letter, so it has
/// no card.
/// </summary>
internal static class StickerCard
{
    private const float Above = 14f, Below = 14f, Head = 36f, Room = Wide - 2f * Margin;

    /// <summary>As large as in the game's own view, however much the card is scaled.</summary>
    private const float StickerSize = 150f;

    /// <param name="Paid">What this email is about, or null if the club's books don't say.</param>
    /// <param name="Own">A view of the game's with nothing in it. It keeps the pictures of the stickers loaded and has the font for the autographs.</param>
    private sealed record Sale(StickerMoneyContent Content, EmailsDatabase Texts, DataTournament? Tournament, DataTeam? Club, MvpCard.Theme Theme, StickerMonth? Paid, EmailStickerMoneyView Own,
        float Scale)
    {
        internal StickerPayout Payout => Content.Payout;
    }

    /// <param name="Nick">Who signed it. Null for the club's own.</param>
    /// <param name="Note">Below the money.</param>
    private sealed record Sticker(StickerRarity Rarity, string? Nick, string Name, Action? Open, int Amount, string Note);

    // Never make a list of the game's StickerZoomItem or StickerPlayer here. They are structs that hold texts. A mod gets those as classes, so a
    // list of them ends up with the wrong memory in it, and the whole game closes when something reads it.
    internal static void Draw(Panel panel, ReportEmail email, StickerMoneyContent content)
    {
        if (content.Payout is not { } payout || CreatorDataEmails.Emails is not { } texts) return;
        var tournament = string.IsNullOrEmpty(payout.TournamentId) ? null : DataTournaments.Get(payout.TournamentId);
        var club = string.IsNullOrEmpty(payout.TeamId) ? null : DataTeams.Get(payout.TeamId);
        // Only Majors have stickers.
        var theme = MvpCard.ThemeOf(tournament?.Tier ?? TournamentType.Major);
        email.Frame = theme.Edge;
        DrawCard(panel, (root, scale) =>
        {
            var style = Label(root, "", Least, White);
            style.Visible = false;
            var own = EmailStickerMoneyView.Create(Fill(root, Color.clear, 0f, 0f, 0f, 0f).Rect, Tmp(style));
            var s = new Sale(content, texts, tournament, club, theme, PaymentOf(content), own, scale);
            DrawTop(root, s);
            var y = Hero;

            var shares = payout.Stickers.Snapshot().Where(share => share != null).ToList();
            var ofClub = shares.Find(share => share.IsTeamSticker) is { } clubs ? StickersOf(s, clubs) : new List<Sticker>();
            var signed = AutographsOf(s, shares.Where(share => !share.IsTeamSticker).ToList());
            var clicks = ClicksOf(email, ofClub.Count + signed.Count);
            if (ofClub.Count > 0) y += DrawStickers(root, s, texts.StickerMoneyTeamSticker, ofClub, clicks, 0, y, withClub: true);
            if (signed.Count > 0) y += DrawStickers(root, s, texts.StickerMoneyAutograph, signed, clicks, ofClub.Count, y);
            return y + DrawMatches(root, s, y);
        });
    }

    /// <summary>
    /// What a click on each sticker does in the game's own view of this email, which is hidden behind the card: it shows the sticker large. The
    /// game made these itself, with all stickers in the order they have here. Empty if its view has fewer, and then a click does nothing.
    /// </summary>
    private static IReadOnlyList<Il2CppSystem.Action?> ClicksOf(ReportEmail email, int count)
    {
        var theirs = email.GameView == null ? new List<StickerView>() : email.GameView.GetComponentsInChildren<StickerView>(true).ToList();
        // Those of the email before this one can still be there, ahead of the new ones.
        return theirs.Count < count ? Array.Empty<Il2CppSystem.Action?>() : theirs.Skip(theirs.Count - count).Select(view => (Il2CppSystem.Action?)view.Clicked).ToList();
    }

    // What is in the email

    private static string Money(int amount) => EmailStickerMoneyView.Money(amount);
    private static string Viewers(long count) => ViewersFormat.Abbreviate(count);
    private static string Share(int part, int whole) => whole > 0 ? Averages.Percent((double)part / whole) : "–";

    /// <summary>The email shares its list of payments with the club, which adds one every month. So the last one isn't always the one meant here.</summary>
    private static StickerMonth? PaymentOf(StickerMoneyContent content)
    {
        var months = content.Payout.History.Snapshot().Where(m => m != null).ToList();
        return content.Reason switch
        {
            StickerLetterReason.Launch => months.Find(m => !m.FinalSale), StickerLetterReason.FinalSale => months.FindLast(m => m.FinalSale), _ => null,
        };
    }

    /// <summary>The club's sticker in its four kinds.</summary>
    private static List<Sticker> StickersOf(Sale s, StickerShare share)
    {
        var texts = s.Texts;
        return new[]
        {
            (Rarity: StickerRarity.Paper, Name: texts.StickerPaper, Amount: share.Paper), (Rarity: StickerRarity.Glitter, Name: texts.StickerGlitter, Amount: share.Glitter),
            (Rarity: StickerRarity.Holo, Name: texts.StickerHolo, Amount: share.Holo), (Rarity: StickerRarity.Gold, Name: texts.StickerGold, Amount: share.Gold),
        }.Select(kind => new Sticker(kind.Rarity, null, kind.Name, null, kind.Amount, Share(kind.Amount, share.Amount))).ToList();
    }

    /// <summary>One for each player who was there. The more people know a player, the more it sells.</summary>
    private static List<Sticker> AutographsOf(Sale s, IReadOnlyList<StickerShare> shares)
    {
        var all = shares.Sum(share => share.Amount);
        return shares.Select(share =>
        {
            var player = string.IsNullOrEmpty(share.PlayerId) ? null : DataPlayers.Get(share.PlayerId);
            var nick = share.Nick is { Length: > 0 } known ? known : player?.Nick ?? "";
            return new Sticker(StickerRarity.Paper, nick, nick, player == null ? null : () => GamePages.OpenPlayer(player), share.Amount, $"{Share(share.Amount, all)} · {T($"PR {share.PrRating}")}");
        }).ToList();
    }

    // The top

    private static void DrawTop(Transform root, Sale s)
    {
        var (payout, texts) = (s.Payout, s.Texts);
        var stage = DrawHero(root, s.Theme, s.Club);
        DrawEvent(stage, s);
        DrawAnswer(stage, texts.StickerMoneyLifetime, Money(payout.Amount), 92f, White, "");
        WriteClub(stage, payout.TeamId, null, 44f, Left, 244f, LeftWidth, 54f, isTitle: true);

        const float lead = 92f, bar = 12f, row = 28f, gap = 14f;
        var numbers = new List<(string, string)>();
        if (payout.TotalViewers > 0) numbers.Add((Viewers(payout.TotalViewers),texts.StickerMoneyColViewers));
        if (payout.Matches.Snapshot().Count is > 0 and var count) numbers.Add(($"{count}", T("Matches")));
        var isOver = s.Paid is { FinalSale: true };
        var height = (s.Paid != null ? lead + gap + bar + gap : 0f) + (isOver ? row + gap : 0f) + (numbers.Count > 0 ? NumberBar : -gap);
        var y = (Hero - Edge - height) / 2f;
        if (s.Paid is { } paid)
        {
            Write(stage, Money(paid.Amount), 64f, MvpCard.Green, Right, y, RightWidth, 68f, bold: true, spacing: -4f);
            var share = Label(stage, Share(paid.Amount, payout.Amount), 18f, White, true);
            var wide = WidthOf(share);
            share.Place(Right + RightWidth - wide, y + 68f, wide, 22f);
            Write(stage, isOver ? T("From the final sale") : T("In the first month"), 18f, Hex(0xe2e6ed), Right + 2f, y + 68f, RightWidth - wide - 14f, 22f);
            y += lead + gap;
            DrawShare(stage, payout.Amount > 0 ? (double)paid.Amount / payout.Amount : 0, MvpCard.Green, Right, y, RightWidth, bar);
            y += bar + gap;
        }
        if (isOver)
        {
            var earned = Label(stage, Money(payout.Earned), 22f, White, true);
            var wide = WidthOf(earned);
            Tmp(earned).alignment = TextAlignmentOptions.MidlineRight;
            earned.Place(Right + RightWidth - wide, y, wide, row);
            Write(stage, T("Earned in total"), 18f, Hex(0xe2e6ed), Right + 2f, y, RightWidth - wide - 14f, row);
            y += row + gap;
        }
        if (numbers.Count > 0) DrawNumberBar(stage, numbers, White, Right, y, RightWidth);
    }

    /// <summary>Which Major it was, how far the club got and when the stickers came out.</summary>
    private static void DrawEvent(Transform stage, Sale s)
    {
        const float logo = 58f;
        var left = Left;
        if (s.Tournament is { LogoKey.Length: > 0 } known)
        {
            NativeUi.Picture(stage, Cell.TournamentLogo(known.LogoKey)).PlaceInMiddle(Left, 14f, logo, logo);
            DrawTierTag(stage, s.Theme, known.Tier, Left + logo + 4f, 56f);
            left += logo + 12f;
        }
        var room = Left + LeftWidth - left;
        var name = Label(stage, s.Payout.TournamentName is { Length: > 0 } given ? given : s.Tournament?.Name ?? "", 20f, s.Tournament != null ? LinkBlue : White, true);
        var tall = Shrink(name, room, 50f);
        name.Place(left, 12f, Mathf.Min(WidthOf(name), room), tall);
        if (s.Tournament is { } tournament) AsLink(name, () => GamePages.OpenTournament(tournament));
        // The game has no translated word for the qualification here.
        var facts = new List<string>();
        if (s.Payout.StageReached > ViewershipStage.Qualification) facts.Add(OrganizationStickersSection.StageName(s.Payout.StageReached, s.Texts));
        if (s.Payout.PaidDate.Ticks > 0) facts.Add(T($"{new DateTime(s.Payout.PaidDate.Ticks):d MMM yyyy}"));
        Write(stage, string.Join(" · ", facts), 14f, Soft, left, 12f + tall, room, 18f);
    }

    // The stickers

    /// <summary>Stickers beside each other, each on a step. Returns the height.</summary>
    /// <param name="clicks">What a click does on each sticker of the email.</param>
    /// <param name="first">Where these stickers start among them.</param>
    /// <param name="withClub">Adds the club's name, which opens its page.</param>
    private static float DrawStickers(Transform root, Sale s, string title, IReadOnlyList<Sticker> stickers, IReadOnlyList<Il2CppSystem.Action?> clicks, int first, float y, bool withClub = false)
    {
        const float pad = 4f, low = 94f, more = 56f, near = 4f;
        var ground = Fill(root, Ground, 0f, y, Wide, 0f);
        DrawEdge(root, s.Theme, y);
        var heading = Write(root, title, 20f, White, Margin, y + Above, 440f, 25f, bold: true);
        var after = Margin + WidthOf(heading) + 16f;
        var sum = Write(root, Money(stickers.Sum(sticker => sticker.Amount)), 22f, White, Wide - Margin - 200f, y + Above, 200f, 25f, TextAlignmentOptions.MidlineRight, bold: true);
        if (withClub) WriteClub(root, s.Payout.TeamId, null, 16f, after, y + Above, Wide - Margin - WidthOf(sum) - 20f - after, 25f);

        var size = StickerSize / s.Scale;
        var most = Math.Max(1, (int)(Room / (size + 2f * pad)));
        var inRow = Mathf.CeilToInt((float)stickers.Count / Mathf.CeilToInt((float)stickers.Count / most));
        var column = Mathf.Min(Room / inRow, 250f);
        var highest = Math.Max(1, stickers.Max(sticker => sticker.Amount));
        float Rise(Sticker sticker) => low + more * Mathf.Clamp01((float)sticker.Amount / highest);

        var end = y + Above + Head;
        for (var from = 0; from < stickers.Count; from += inRow)
        {
            var row = stickers.Skip(from).Take(inRow).ToList();
            var start = Margin + (Room - column * row.Count) / 2f;
            var line = end + size + near + row.Max(sticker => Rise(sticker));
            for (var i = 0; i < row.Count; i++)
            {
                var (sticker, left, inside, rise) = (row[i], start + column * i + pad, column - 2f * pad, Rise(row[i]));
                var top = line - rise;
                DrawArt(Fill(root, Color.clear, left, top, inside, rise).Rect, "career-step.jpg", inside, rise);
                Fill(root, s.Theme.Edge, left, top, inside, Edge);
                if (sticker.Open != null) WriteName(root, sticker.Name, null, sticker.Open, 17f, left + 5f, top + 9f, inside - 10f, 23f, centred: true);
                else Write(root, sticker.Name, 17f, Pale, left + 5f, top + 9f, inside - 10f, 23f, TextAlignmentOptions.Midline, bold: true);
                Write(root, Money(sticker.Amount), 27f, White, left + 3f, top + 32f, inside - 6f, 34f, TextAlignmentOptions.Midline, bold: true, spacing: -2f);
                Write(root, sticker.Note, 14f, Soft, left + 3f, top + 67f, inside - 6f, 20f, TextAlignmentOptions.Midline);
                Show(root, s, sticker, clicks.ElementAtOrDefault(first + from + i), left + (inside - size) / 2f, top - near - size, size);
            }
            Fill(root, s.Theme.Edge, start, line, column * row.Count, 2f);
            end = line + Below;
        }
        ground.Place(0f, y, Wide, end - y);
        return end - y;
    }

    /// <summary>The game's own sticker, which shines below the mouse. A click shows it large, as in the game's view.</summary>
    private static void Show(Transform root, Sale s, Sticker sticker, Il2CppSystem.Action? click, float x, float y, float size)
    {
        var view = StickerView.Create(Fill(root, Color.clear, x, y, size, size).Rect, size, false);
        if (sticker.Nick is { } nick) view.ShowAutograph(nick, s.Payout.TeamId, sticker.Rarity, s.Own.Font);
        else view.ShowTeam(s.Payout.TeamId, sticker.Rarity);
        if (click != null) view.Clicked = click;
    }

    // The matches

    // Where each part of a row starts.
    private const float LogoAt = 214f, NameAt = LogoAt + 38f, ScoreAt = 476f, ViewersAt = 566f, BarWidth = 130f, PeakAt = 800f, MoneyAt = 894f;

    /// <summary>Every match with its viewers as a bar, and the whole sum below. Nothing in an old email that doesn't have them.</summary>
    private static float DrawMatches(Transform root, Sale s, float y)
    {
        const float row = 44f, labels = 34f, total = 50f, logo = 28f, thick = 12f;
        var (matches, texts) = (s.Payout.Matches.Snapshot().Where(m => m != null).ToList(), s.Texts);
        if (matches.Count == 0) return 0f;
        var height = Above + Head + labels + row * matches.Count + total;
        Fill(root, Ground, 0f, y, Wide, height);
        DrawEdge(root, s.Theme, y);
        Write(root, texts.StickerMoneyMatchesTitle, 20f, White, Margin, y + Above, Room, 25f, bold: true);

        var top = y + Above + Head;
        Title(texts.StickerMoneyColStage, Margin, LogoAt - Margin - 12f, TextAlignmentOptions.MidlineLeft);
        Title(texts.StickerMoneyColOpponent, LogoAt, ScoreAt - LogoAt - 12f, TextAlignmentOptions.MidlineLeft);
        Title(texts.StickerMoneyColScore, ScoreAt, ViewersAt - ScoreAt - 14f, TextAlignmentOptions.Midline);
        Title(texts.StickerMoneyColViewers, ViewersAt, PeakAt - ViewersAt - 12f, TextAlignmentOptions.MidlineLeft);
        Title(texts.StickerMoneyColPeak, PeakAt, MoneyAt - PeakAt - 12f, TextAlignmentOptions.MidlineLeft);
        Title(texts.StickerMoneyColAmount, MoneyAt, Wide - Margin - MoneyAt, TextAlignmentOptions.MidlineRight);
        top += labels;

        var highest = Math.Max(1, matches.Max(m => m.ViewersTotal));
        foreach (var match in matches)
        {
            Fill(root, Rule, Margin, top, Room, Thin);
            Write(root, EmailStickerMoneyView.StageName(match, texts) ?? "", 15f, Pale, Margin, top, LogoAt - Margin - 12f, row);
            if (!string.IsNullOrEmpty(match.OpponentId) && DataTeams.Get(match.OpponentId) is { } opponent) NativeUi.Logo(root, opponent, true).PlaceInMiddle(LogoAt, top + (row - logo) / 2f, logo, logo);
            WriteClub(root, match.OpponentId, match.OpponentName, 17f, NameAt, top, ScoreAt - NameAt - 12f, row);
            WriteResult(root, $"{match.OwnScore}:{match.OpponentScore}", match.MatchId, InkOf(match.OwnScore, match.OpponentScore), 22f, ScoreAt, top, ViewersAt - ScoreAt - 14f, row);
            Fill(root, Steel, ViewersAt, top + (row - thick) / 2f, BarWidth * match.ViewersTotal / highest, thick);
            Write(root, Viewers(match.ViewersTotal), 16f, White, ViewersAt + BarWidth + 10f, top, PeakAt - ViewersAt - BarWidth - 22f, row, bold: true);
            Write(root, Viewers(match.ViewersPeak), 16f, Pale, PeakAt, top, MoneyAt - PeakAt - 12f, row);
            Write(root, Money(match.Amount), 17f, White, MoneyAt, top, Wide - Margin - MoneyAt, row, TextAlignmentOptions.MidlineRight, bold: true);
            top += row;
        }

        Fill(root, s.Theme.Wash, 0f, top, Wide, total);
        Fill(root, s.Theme.Edge, 0f, top, Wide, 2f);
        Write(root, texts.StickerMoneyLifetime, 17f, White, Margin, top, ViewersAt - Margin - 12f, total, bold: true);
        Write(root, Viewers(s.Payout.TotalViewers), 17f, White, ViewersAt + BarWidth + 10f, top, PeakAt - ViewersAt - BarWidth - 22f, total, bold: true);
        Write(root, Money(s.Payout.Amount), 24f, White, MoneyAt - 60f, top, Wide - Margin - MoneyAt + 60f, total, TextAlignmentOptions.MidlineRight, bold: true);
        return height;

        void Title(string text, float x, float width, TextAlignmentOptions align)
        {
            var words = Label(root, text, 14f, Soft);
            var tall = Shrink(words, width, labels);
            Tmp(words).alignment = align;
            words.Place(x, top + (labels - tall) / 2f, width, tall);
        }
    }
}
