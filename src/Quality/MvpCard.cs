using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;

namespace Quality;

/// <summary>
/// The card in the email about the MVP of a tournament: who it is at the top, and below that every match and map on the way through the
/// tournament. All sizes are for a card 1042 wide, which is then scaled to the email.
/// </summary>
internal static class MvpCard
{
    private const float Wide = 1042f, Hero = 328f, Side = 20f;

    /// <param name="Art">The picture at the top.</param>
    /// <param name="Mark">The large rating and the stars.</param>
    internal sealed record Theme(string Art, Color Ink, Color Edge, Color Wash, Color Mark, HonourKind? Trophy);

    // White marks for a Major, as red also means lost.
    private static readonly Theme Major = new("mvp-major.jpg", Hex(0xff5f57), Hex(0xd2363c), Hex(0x3a1b20), White, HonourKind.Major);
    private static readonly Theme Tier1 = new("mvp-tier1.jpg", Hex(0xffce63), Hex(0xdba341), Hex(0x3b3022), Hex(0xffce63), HonourKind.Tier1);
    private static readonly Theme Tier2 = new("mvp-tier2.jpg", Hex(0xe4eaf1), Hex(0xa7b2bf), Hex(0x2b323b), Hex(0xe4eaf1), HonourKind.Tier2);
    private static readonly Theme Lower = new("mvp-lower.jpg", Hex(0x8496a9), Hex(0x4f6072), Hex(0x1d242d), Hex(0x8496a9), null);

    private static readonly Color Green = Hex(0x3be589), Red = Hex(0xff8575), Block = Hex(0x0d131c), Pale = Hex(0xd5deea);

    internal static Theme ThemeOf(TournamentType tier) => tier switch { TournamentType.Major => Major, TournamentType.T1 => Tier1, TournamentType.T2 => Tier2, _ => Lower };

    /// <summary>The few letters on a tournament's logo.</summary>
    internal static string ShortTier(TournamentType tier)
    {
        var number = tier switch { TournamentType.T1 => 1, TournamentType.T2 => 2, TournamentType.T3 => 3, _ => 4 };
        return tier == TournamentType.Major ? T("M") : T($"T{number}");
    }

    internal static void Draw(Panel panel, EmailCard card, MvpRun run)
    {
        var theme = ThemeOf(run.Tier);
        card.Frame = theme.Edge;
        panel.Box(box =>
        {
            var scale = box.sizeDelta.x / Wide;
            var root = Fill(box, Color.clear, 0f, 0f, Wide, 0f).Rect;
            root.localScale = new Vector3(scale, scale, 1f);
            DrawHero(root, run, theme, scale);
            return (Hero + (run.Maps > 0 ? DrawRoad(root, run, theme) : 0f)) * scale;
        });
    }

    private static void DrawHero(Transform root, MvpRun run, Theme theme, float scale)
    {
        const float edge = 3f, x = 24f, width = 294f, logo = 58f, badge = 55f;
        var stage = Fill(root, Color.clear, 0f, 0f, Wide, Hero).Rect;
        DrawArt(stage, theme.Art, Wide, Hero);
        var player = DataPlayers.Get(run.Player);
        if (player != null) DrawPhoto(stage, player, 500f, Hero - edge, 300f, scale);
        Fill(stage, theme.Edge, 0f, Hero - edge, Wide, edge);

        var left = x;
        if (run.Logo != "")
        {
            NativeUi.Picture(stage, Cell.TournamentLogo(run.Logo)).PlaceInMiddle(x, 14f, logo, logo);
            var tier = Label(stage, ShortTier(run.Tier), Least, Hex(0x141926), true);
            var wide = Mathf.Max(21f, WidthOf(tier) + 8f);
            Fill(stage, theme.Ink, x + logo + 4f - wide, 56f, wide, 18f);
            tier.Place(x + logo + 4f - wide, 56f, wide, 18f).Rect.SetAsLastSibling();
            Tmp(tier).alignment = TextAlignmentOptions.Midline;
            left += logo + 12f;
        }
        var name = Label(stage, run.Name, 20f, White, true);
        var tall = Shrink(name, x + width - left, 52f);
        var top = 14f + Mathf.Max(0f, (logo - tall - 18f) / 2f);
        name.Place(left, top, x + width - left, tall);
        Write(stage, $"{PlayerStatisticsTab.TierName(run.Tier)} · {run.Year}", 14f, Soft, left, top + tall, x + width - left, 18f);

        var word = Write(stage, T("MVP"), 92f, theme.Ink, x, 78f, width - badge - 14f, 87f, bold: true, spacing: -4f);
        NativeUi.Picture(stage, Cell.Honour(new Honour(HonourKind.Mvp, run.Year, 1, "", ""))).Place(x + WidthOf(word) + 14f, 98f, badge, badge);
        Write(stage, run.Nick, 68f, White, x, 165f, width, 70f, bold: true, spacing: -4f);
        var y = 241f;
        if (player != null) y += Flow(stage, Person(player, run.Year).Take(1), x, y, width, 18f) + 5f;
        Flow(stage, Club(run.Team).Select(f => f with { Short = DataTeams.Get(run.Team)?.Nick }), x, y, width, 18f);

        DrawProof(stage, run, theme);
    }

    /// <summary>The right side: the rating, the trophy, more numbers and the MVP awards.</summary>
    private static void DrawProof(Transform stage, MvpRun run, Theme theme)
    {
        const float x = 694f, width = 328f, lead = 135f, numbers = 64f, trophy = 108f, pad = 14f;
        var won = run.Won ? theme.Trophy : null;
        var first = run.Earlier == 0;
        // Without a list of earlier awards the shorter column is in the middle.
        var gap = first ? 14f : 8f;
        var awards = first ? 40f : 85f;
        var above = (run.Maps > 0 || won != null ? lead + gap : 0f) + (run.Maps > 0 ? numbers + gap : 0f);
        var y = first ? 14f + (296f - above - awards) / 2f : 14f;

        if (won is { } kind) DrawTrophy(stage, new Honour(kind, run.Year, 1, run.Name, run.Logo), x + width - trophy, y, trophy, lead);
        if (run.Maps > 0)
        {
            Write(stage, Averages.Two(run.Rating), 96f, theme.Mark, x + 10f, y + 9f, width - trophy - 14f, 94f, bold: true, spacing: -4f);
            Write(stage, T("EMTV rating"), 18f, Hex(0xe2e6ed), x + 14f, y + 103f, width - trophy - 18f, 22f);
            y += lead + gap;
            Fill(stage, Hex(0x060a12, 0.65f), x, y, width, numbers);
            foreach (var line in new[] { y, y + numbers - 1f }) Fill(stage, Line, x, line, width, 1f);
            DrawNumbers(stage, new[]
            {
                (Averages.Two(run.KillsToDeaths), T("K/D")), (Averages.Whole(run.Damage), T("ADR")), (Averages.Percent(run.Kast), T("KAST")), ($"{run.Maps}", T("Maps")),
            }, White, x, y + 6f, width, 28f, 14f);
            y += numbers + gap;
        }
        else if (won != null) y += lead + gap;

        var back = Fill(stage, Hex(0x090d15, 0.74f), x, y, width, awards);
        var side = Fill(stage, theme.Edge, x, y, 3f, awards);
        Write(stage, first ? T("First MVP award") : T(run.Earlier + 1, "1 MVP award", $"{run.Earlier + 1} MVP awards"), 19f, theme.Ink, x + pad, y + 8f, width - 2f * pad, 24f, bold: true);
        if (run.Before.Count == 0) return;
        var more = run.Earlier - run.Before.Count;
        var names = string.Join(", ", run.Before) + (more > 0 ? " " + T($"and {more} more") : "");
        var before = Label(stage, T($"Before: {names}"), 15f, White);
        var tall = Shrink(before, width - 2f * pad, 42f);
        before.Place(x + pad, y + 35f, width - 2f * pad, tall);
        awards = Mathf.Max(awards, 35f + tall + 8f);
        back.Place(x, y, width, awards);
        side.Place(x, y, 3f, awards);
    }

    // The way through the tournament

    private const float Road = 29f, Left = 48f, Versus = 240f, Right = Wide - Side;

    // Where each column of a map starts, and its width.
    private static readonly (float X, float Width) Map = (305f, 118f), Rounds = (431f, 62f), Kills = (501f, 84f), Difference = (593f, 48f), Bar = (649f, 198f), Rating = (855f, 56f), Marks = (919f, 96f);

    /// <summary>Returns the height.</summary>
    private static float DrawRoad(Transform root, MvpRun run, Theme theme)
    {
        var back = Fill(root, Dark, 0f, Hero, Wide, 0f);
        var line = Fill(root, theme.Edge, Road - 1f, 0f, 2f, 0f);

        var y = Hero + 15f;
        var title = Label(root, run.Won ? T("Road to the title") : T("Road through the tournament"), 20f, White, true);
        Tmp(title).alignment = TextAlignmentOptions.MidlineLeft;
        title.Place(Side, y, WidthOf(title), 25f);
        var key = Label(root, T("MVP of the map or match"), 14f, Soft);
        Tmp(key).alignment = TextAlignmentOptions.MidlineLeft;
        var from = Right - WidthOf(key);
        key.Place(from, y, WidthOf(key), 25f);
        Star(root, theme.Mark, from - 22f, y + 5f, 15f);
        var totals = string.Join(" · ", T(run.Matches.Count, "1 match", $"{run.Matches.Count} matches"), T(run.Kills, "1 kill", $"{run.Kills} kills"), T(run.Deaths, "1 death", $"{run.Deaths} deaths"), Signed(run.Kills - run.Deaths));
        var after = Side + WidthOf(title) + 16f;
        Write(root, Regex.Replace(totals, @"[+−]?\d+", "<b><color=#ffffff>$0</color></b>"), 15f, Soft, after, y, from - 38f - after, 25f);

        y += 33f;
        Write(root, T("Map"), Least, Soft, Map.X, y, Map.Width, 18f);
        foreach (var (text, (x, width)) in new[] { (T("Rounds"), Rounds), (T("Kills–deaths"), Kills), ("+/−", Difference), (Averages.Two(1), (AtRating(1) - 30f, 60f)) })
            Write(root, text, Least, Soft, x, y, width, 18f, TextAlignmentOptions.Midline);
        Write(root, T("EMTV rating"), Least, Soft, Rating.X, y, Marks.X + Marks.Width - Rating.X, 18f);
        y += 21f;

        var maps = run.Matches.SelectMany(m => m.Maps).ToList();
        var best = maps.Count > 1 ? maps.Last(m => m.Rating == maps.Max(o => o.Rating)) : null;
        var (start, end) = (0f, 0f);
        for (var i = 0; i < run.Matches.Count; i++)
        {
            var match = run.Matches[i];
            var isFinal = match.Stage is TypeMatch.FINAL or TypeMatch.UB_GRAND_FINAL;
            if (i > 0) y += isFinal ? 10f : 6f;
            var height = DrawMatch(root, match, theme, best, y, isFinal, isFinal && run.Won);
            end = y + height / 2f;
            if (i == 0) start = end;
            y += height;
        }
        line.Place(Road - 1f, start, 2f, end - start);
        y += Side;
        back.Place(0f, Hero, Wide, y - Hero);
        return y - Hero;
    }

    /// <param name="isTitle">The final they won.</param>
    private static float DrawMatch(Transform root, MvpMatch match, Theme theme, MvpMap? best, float y, bool isFinal, bool isTitle)
    {
        var row = isFinal ? 36f : 29f;
        var height = Mathf.Max(isFinal ? 74f : 58f, match.Maps.Count * row + 2f);
        var (won, middle) = (match.Won > match.Lost, y + height / 2f);
        if (isFinal) Fill(root, Block, Left, y, Right - Left, height);
        else
        {
            // Solid colours, as the game mixes see-through ones in linear light, which makes them brighter than they were designed.
            Fill(root, Hex(0x23282f), Left, y, Right - Left, height); // The outline.
            Fill(root, Block, Left + 1f, y + 1f, Right - Left - 2f, height - 2f);
            Fill(root, Hex(0x171c25), Left + 1f, y + 1f, Versus - 1f, height - 2f);
            Fill(root, Hex(0x262c35), Left + Versus, y + 1f, 1f, height - 2f);
        }
        if (isTitle)
        {
            DrawArt(Fill(root, Color.clear, Left, y, Right - Left, height).Rect, "mvp-final-light.png", Right - Left, height).color = theme.Wash with { a = 0.75f };
            Star(root, theme.Ink, Road - 12f, middle - 12f, 24f);
        }
        else
        {
            Diamond(root, theme.Ink, Road, middle, won ? 10f : 12f);
            if (!won) Diamond(root, Dark, Road, middle, 8f);
        }

        DrawVersus(root, match, theme, y, height, isFinal);
        for (var i = 0; i < match.Maps.Count; i++)
        {
            var top = middle - match.Maps.Count * row / 2f + i * row;
            DrawMap(root, match.Maps[i], theme, top, row, isFinal, ReferenceEquals(match.Maps[i], best));
            if (i > 0) Fill(root, Hex(0x1d232c), Left + Versus + 1f, top, Right - Left - Versus - 2f, 1f);
        }
        return height;
    }

    /// <summary>The stage, the opponent and the result.</summary>
    private static void DrawVersus(Transform root, MvpMatch match, Theme theme, float y, float height, bool isFinal)
    {
        const float pad = 12f, logo = 28f;
        var (x, right, stageHeight) = (Left + pad, Left + Versus - pad, isFinal ? 22f : 17f);
        var score = Label(root, $"{match.Won}:{match.Lost}", isFinal ? 32f : 23f, match.Won > match.Lost ? Green : match.Won < match.Lost ? Red : White, true);
        var wide = WidthOf(score);
        var team = DataTeams.Get(match.Opponent);
        var name = Label(root, team?.Name ?? "", isFinal ? 20f : 17f, LinkBlue, true);
        var (left, room) = (x + logo + 11f, right - wide - 9f - x - logo - 11f);
        UseShort(name, team?.Nick, room);
        var tall = Shrink(name, room, height - stageHeight - 4f);
        var rowHeight = Mathf.Max(isFinal ? 38f : logo, tall);
        var top = y + (height - stageHeight - rowHeight) / 2f;

        var stage = CreatorDataEmails.Emails?.GetMatchTypeName(match.Stage) ?? "";
        var words = Write(root, isFinal ? stage.ToUpperInvariant() : stage, isFinal ? 17f : 14f, isFinal ? theme.Ink : Soft, x, top, right - x - 22f, stageHeight, bold: isFinal);
        if (match.IsMvp) Star(root, theme.Mark, x + (stage == "" ? 0f : WidthOf(words) + 7f), top + (stageHeight - 15f) / 2f, 15f);

        top += stageHeight;
        if (team != null)
        {
            NativeUi.Logo(root, team).PlaceInMiddle(x, top + (rowHeight - logo) / 2f, logo, logo);
            name.Place(left, top + (rowHeight - tall) / 2f, room, tall);
            AsLink(name, () => GamePages.OpenTeam(team));
        }
        Tmp(score).alignment = TextAlignmentOptions.Midline;
        score.Place(right - wide, top, wide, rowHeight);
        AsLink(score, () => { if (MatchStorage.Get(match.Id) != null) LinkHelper.HandleLink(LinkFormatter.GetMatchLinkId(match.Id)); });
    }

    private static void DrawMap(Transform root, MvpMap map, Theme theme, float y, float height, bool isFinal, bool isBest)
    {
        if (isBest)
        {
            // The light of the final from the other side, so it fades in from the left. It never gets brighter than this dark colour.
            const float wide = Right - Left - Versus - 2f;
            var light = Fill(root, Color.clear, Right - 1f, y, wide, height).Rect;
            light.localScale = new Vector3(-1f, 1f, 1f);
            DrawArt(light, "mvp-final-light.png", wide, height).color = Hex(0x1b2129);
        }
        var size = isFinal ? 17f : 16f;
        Write(root, map.Name, size, White, Map.X, y, Map.Width, height, bold: true);
        Middle($"{map.Won}:{map.Lost}", Rounds, size, map.Won > map.Lost ? White : Hex(0x98a5b6), true);
        Middle($"{map.Kills}–{map.Deaths}", Kills, size, Pale);
        Middle(Signed(map.Kills - map.Deaths), Difference, 15f, Pale);

        var (good, bad, thick) = (map.Rating >= 1.2, map.Rating < 0.95, isFinal ? 12f : 10f);
        var (one, end) = (AtRating(1), AtRating(map.Rating));
        Fill(root, good ? Green : bad ? Red : Hex(0x8c9aab), Mathf.Min(one, end), y + (height - thick) / 2f, Mathf.Abs(end - one), thick);
        Fill(root, Hex(0x6e7177), one, y, 1f, height);
        Write(root, Averages.Two(map.Rating), isFinal ? 23f : 19f, good ? Green : bad ? Red : White, Rating.X, y, Rating.Width, height, bold: true);

        if (map.IsMvp) Star(root, theme.Mark, Marks.X, y + (height - 15f) / 2f, 15f);
        var mark = map.IsMvp ? 22f : 0f;
        if (isBest) Write(root, T("Best map"), Least, theme.Mark, Marks.X + mark, y, Marks.Width - mark, height, bold: true);

        void Middle(string text, (float X, float Width) column, float letters, Color color, bool bold = false) =>
            Write(root, text, letters, color, column.X, y, column.Width, height, TextAlignmentOptions.Midline, bold);
    }

    /// <summary>Where a rating is on the bar, which goes from 0.50 to 2.00.</summary>
    private static float AtRating(double rating) => Bar.X + Bar.Width * ((float)Math.Clamp(rating, 0.5, 2) - 0.5f) / 1.5f;

    private static string Signed(int number) => T($"{number:+0;−0;0}");

    private static void Star(Transform into, Color color, float x, float y, float size) =>
        DrawArt(Fill(into, Color.clear, x, y, size, size).Rect, "mvp-star.png", size, size).color = color;
}
