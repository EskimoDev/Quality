using System;
using System.Collections.Generic;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;

namespace Quality;

/// <summary>The MVP of a tournament below its final, in the recent results on an arranged Home. A Major, tier 1 and tier 2 each have a look of their own.</summary>
internal static class MvpHome
{
    // Drawn for a list 470 wide. Beside a scroll bar it is a little less, and then the middle moves to the left.
    private const float Wide = 470f, Row = HomeFinal.RowHeight, Left = 10f, Name = 54f, RightSide = 22f, Plain = 24f;

    /// <param name="High">The part below the final's row.</param>
    /// <param name="X">The middle of the player.</param>
    /// <param name="Top">Where the photo starts. It goes on below the lower edge.</param>
    /// <param name="Words">The room for the texts on the left.</param>
    /// <param name="Logo">The large, pale one in the corner.</param>
    private sealed record Look(string Light, Color Tag, float High, float X, float Top, float Photo, float CupX, float Cup, float Words, float Nick, float Number, float Logo);

    private static readonly Look
        Major = new("mvp-home-major.jpg", Hex(0xff0000), 120f, 236f, 8f, 264f, 296f, 72f, 154f, 38f, 40f, 176f),
        Tier1 = new("mvp-home-tier1.jpg", Hex(0xffa200), 100f, 240f, 13f, 224f, 299f, 56f, 164f, 35f, 36f, 160f),
        Tier2 = new("mvp-home-tier2.jpg", Hex(0xa3a3a3), 84f, 270f, 19f, 172f, 328f, 0f, 202f, 32f, 32f, 150f);

    private static readonly Dictionary<string, PlayerStats> Read = new();

    internal static void Register()
    {
        HomePanels.DrawFinal(final => LookOf(final)?.High ?? Plain, Draw);
        GameEvents.CareerOpened += Read.Clear;
    }

    /// <summary>Null for one line of text, as lower tiers have no pictures. The smallest panel only has room for the height of tier 2.</summary>
    private static Look? LookOf(HomeFinal final)
    {
        var look = final.Tournament.Tier switch { TournamentType.Major => Major, TournamentType.T1 => Tier1, TournamentType.T2 => Tier2, _ => null };
        return look == null || final.Size != HomeSize.Small ? look : Tier2 with { Light = look.Light, Tag = look.Tag, Cup = Mathf.Min(look.Cup, 44f) };
    }

    /// <summary>The player's total in the tournament. Home is drawn often, so it is only read once for each final.</summary>
    private static PlayerStats StatsOf(HomeFinal final)
    {
        var of = $"{final.Match.Id} {final.Player.Id}";
        if (Read.TryGetValue(of, out var read)) return read;
        return Read[of] = final.Tournament.PlayersStats is { } players && players.TryGetValue(final.Player.Id, out var part) && part?.Stats is { } total ? PlayerStats.Of(total, final.Player.Id) : default;
    }

    private static void Draw(RectTransform box, HomeFinal final)
    {
        var (theme, stats) = (MvpCard.ThemeOf(final.Tournament.Tier), StatsOf(final));
        // Without rounds there are no numbers at all.
        var numbers = stats.Rounds == 0 ? "" : $"{Strong(Averages.Two((double)stats.Kills / Math.Max(1, stats.Deaths)))} {T("K/D")}   {Strong($"{stats.Maps}")} {T("Maps")}";
        if (LookOf(final) is { } look)
        {
            DrawPicture(box, final, look, theme, stats, numbers);
            return;
        }
        var who = $"<b><color=#{ColorUtility.ToHtmlStringRGB(theme.Ink)}>{T("MVP")}</color></b>  {Strong(final.Player.Nick)}";
        if (stats.Rounds > 0) who += $"   {Strong(Averages.Two(stats.Rating))} {T("Rating")}   {numbers}";
        OneLine(box, who, 15f, Soft, Name, Row - 5f, box.sizeDelta.x - Name - RightSide, Plain, least: Least);
    }

    private static void DrawPicture(RectTransform box, HomeFinal final, Look look, MvpCard.Theme theme, PlayerStats stats, string numbers)
    {
        var (width, high, logo) = (box.sizeDelta.x, Row + look.High, final.Tournament.LogoKey ?? "");
        var aside = Mathf.Min(0f, width - Wide);
        var (x, cup) = (look.X + aside, look.CupX + aside);

        Fill(box, Hex(0x141821), 0f, 0f, width, high);
        DrawArt(Fill(box, Color.clear, x - 164f, 0f, 380f, 190f).Rect, look.Light, 380f, 190f);
        // The game mixes colours in linear light, where a little white on a dark ground is already bright.
        if (logo != "")
            NativeUi.Picture(box, Cell.TournamentLogo(logo)).Place(-48f, high + 54f - look.Logo, look.Logo, look.Logo).Rect.gameObject.AddComponent<CanvasGroup>().alpha = 0.015f;
        Fill(box, Hex(0xffffff, 0.02f), 8f, Row, width - RightSide, 1f);
        DrawPhoto(box, final.Player, x, look.Top + look.Photo, look.Photo, 1f);
        if (theme.Trophy is { } kind && look.Cup > 0f) DrawTrophy(box, new Honour(kind, 0, 1, "", logo), cup, high - look.Cup * 1.25f, look.Cup, look.Cup * 1.25f);

        final.PlaceName(logo != "" ? Name : Left, x - 28f);
        if (logo != "") DrawTag(final.Row, MvpCard.ShortTier(final.Tournament.Tier), look.Tag);

        var (words, line) = (look.Words + aside, look.Nick * 1.18f);
        var y = Row + (look.High - 36f - line) / 2f;
        Write(box, T("MVP"), Least, theme.Ink, Left, y, words, 16f, bold: true, spacing: 23f);
        OneLine(box, final.Player.Nick, look.Nick, White, Left, y + 16f, words, line, bold: true, spacing: -3f, least: 16f);
        if (stats.Rounds == 0) return;
        OneLine(box, numbers, Least, Soft, Left, y + 16f + line, words, 20f, least: Least);
        var from = look.Cup > 0f ? cup + look.Cup + 4f : x + 60f;
        Write(box, T("Rating"), Least, Soft, from, y, width - RightSide - from, 16f, TextAlignmentOptions.MidlineRight);
        Write(box, Averages.Two(stats.Rating), look.Number, White, from, y + 16f, width - RightSide - from, line, TextAlignmentOptions.MidlineRight, bold: true, spacing: -3f);
    }

    /// <summary>The game's own mark for a tier, at the corner of the logo in the row.</summary>
    private static void DrawTag(Transform row, string tier, Color color)
    {
        const float right = 48f, y = 23f, height = 16f;
        var words = Label(row, tier, Least, White, bold: true);
        Tmp(words).alignment = TextAlignmentOptions.Midline;
        var wide = Mathf.Max(16f, WidthOf(words) + 4f);
        Fill(row, color, right - wide, y, wide, height);
        words.Place(right - wide, y, wide, height).Rect.SetAsLastSibling();
    }

    private static string Strong(string text) => $"<b><color=#{ColorUtility.ToHtmlStringRGB(White)}>{text}</color></b>";
}
