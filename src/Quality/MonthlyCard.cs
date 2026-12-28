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
/// The card in the analyst's report about a month: wins and losses at the top, every match as a bar, the player of the month, the maps as
/// steps, and then each match and player in a row.
/// </summary>
internal static class MonthlyCard
{
    /// <summary>From here on a picture of the form says more than the rows with the matches do.</summary>
    private const int EnoughForForm = 3;

    /// <param name="Matches">Oldest first, as in the email.</param>
    /// <param name="Players">Best first. The first is the player of the month.</param>
    /// <param name="Team">Null once the game has forgotten the club.</param>
    private sealed record Report(MonthlyReportContent Content, EmailsDatabase Texts, DataTeam? Team, IReadOnlyList<MonthlyReportMatch> Matches, IReadOnlyList<MonthlyReportPlayer> Players, float Scale)
    {
        internal IEnumerable<MonthlyReportMap> Maps => Matches.SelectMany(m => MapsOf(m));
    }

    private static List<MonthlyReportMap> MapsOf(MonthlyReportMatch match) => match.Maps.Snapshot().Where(m => m != null).ToList();

    internal static void Draw(Panel panel, ReportEmail email, MonthlyReportContent content)
    {
        var matches = content.Matches.Snapshot().Where(m => m != null).ToList();
        if (matches.Count == 0 || CreatorDataEmails.Emails is not { } texts) return;
        var team = string.IsNullOrEmpty(content.TeamId) ? null : DataTeams.Get(content.TeamId);
        var players = content.PlayersByKD().Snapshot();
        (email.Frame, email.IsBelowLetter) = (Neutral.Edge, true); // "Here is our summary:".
        DrawCard(panel, (root, scale) =>
        {
            var report = new Report(content, texts, team, matches, players, scale);
            DrawTop(root, report);
            var y = Hero;
            if (matches.Count >= EnoughForForm) y += DrawForm(root, report, y);
            if (players.Count > 0) y += DrawBest(root, report, players[0], y);
            if (report.Maps.Any()) y += DrawMapTable(root, report, y);
            y += DrawMatches(root, report, y);
            if (players.Count > 0) y += DrawSquad(root, report, y);
            return y;
        });
    }

    // The top

    private static void DrawTop(Transform root, Report r)
    {
        var stage = DrawHero(root, Neutral, r.Team);
        var month = T($"{new DateTime(r.Content.Year, Math.Clamp(r.Content.Month, 1, 12), 1):MMMM yyyy}");
        // As the game writes it: whether a man or a woman reports, then the month.
        var heading = GenderTextResolver.Resolve(r.Texts.MonthlyReportEyebrow, EmailMonthlyReportView.AnalystIsMale(r.Content)).Replace("{0}", month);
        var title = Label(stage, heading, 20f, White, true);
        var tall = Shrink(title, LeftWidth, 75f);
        title.Place(Left, 14f, LeftWidth, tall);

        var (wins, losses) = (r.Matches.Count(m => m.Won), r.Matches.Count(m => !m.Won));
        DrawAnswer(stage, r.Texts.MonthlyReportRecord, $"{wins}–{losses}", 92f, InkOf(wins, losses), T(r.Matches.Count, "in 1 match", $"in {r.Matches.Count} matches"));
        WriteClub(stage, r.Content.TeamId, r.Team?.Nick, 44f, Left, 244f, LeftWidth, 54f, isTitle: true);

        const float lead = 92f, bar = 10f, gap = 14f;
        var rate = (double)wins / r.Matches.Count;
        var ink = rate < 0.5 ? MvpCard.Red : MvpCard.Green;
        var y = (Hero - Edge - lead - bar - NumberBar - 2f * gap) / 2f;
        Write(stage, Averages.Percent(rate), 64f, White, Right, y, RightWidth, 68f, bold: true, spacing: -4f);
        Write(stage, r.Texts.MonthlyReportWinRate, 18f, Hex(0xe2e6ed), Right + 2f, y + 68f, RightWidth - 2f, 22f);
        y += lead + gap;
        DrawShare(stage, rate, ink, Right, y, RightWidth, bar);
        y += bar + gap;

        var maps = r.Maps.ToList();
        var (won, lost) = (maps.Count(m => m.Result == ResultType.Win), maps.Count(m => m.Result == ResultType.Loss));
        var numbers = new List<(string, string)>
        {
            ($"{won}–{lost}", r.Texts.MonthlyReportMaps), (MvpCard.Signed(maps.Sum(m => m.OwnScore - m.OpponentScore)), r.Texts.MonthlyReportRoundDiff),
        };
        if (r.Players.Count > 0) numbers.Add((Averages.Two(r.Content.TeamKD), r.Texts.MonthlyReportTeamKd));
        DrawNumberBar(stage, numbers, InkOf(won, lost), Right, y, RightWidth);
    }

    // The form

    /// <summary>The month as bars on a line: the maps won go up and the maps lost go down. Returns the height.</summary>
    private static float DrawForm(Transform root, Report r, float y)
    {
        const float above = 14f, head = 30f, score = 22f, unit = 17f, crest = 28f, below = 12f;
        var series = r.Matches.Select(m => SeriesOf(m)).ToList();
        // Only as high as the longest series needs.
        var (most, least) = (Math.Clamp(series.Max(s => s.Won), 1, 3), Math.Clamp(series.Max(s => s.Lost), 1, 3));
        var height = above + head + score + (most + least) * unit + 6f + crest + below;
        Fill(root, Ground, 0f, y, Wide, height);
        Write(root, r.Texts.MonthlyReportForm, 20f, White, Margin, y + above, Wide - 2f * Margin, 25f, bold: true);
        var column = (Wide - 2f * Margin) / r.Matches.Count;
        var line = y + above + head + score + most * unit;
        for (var i = 0; i < r.Matches.Count; i++)
        {
            var match = r.Matches[i];
            var (won, lost) = series[i];
            var (x, thick) = (Margin + column * i, column < 60f ? column - 6f : Mathf.Min(column * 0.72f, 120f));
            var left = x + (column - thick) / 2f;
            var (up, down) = (unit * Math.Min(won, most), unit * Math.Min(lost, least));
            // Only the side that decided the match is in colour.
            if (up > 0f) Fill(root, match.Won ? MvpCard.Green : Hex(0x4f6072), left, line - up, thick, up);
            if (down > 0f) Fill(root, match.Won ? Hex(0x4f6072) : MvpCard.Red, left, line, thick, down);
            WriteResult(root, $"{match.OwnScore}:{match.OpponentScore}", match.MatchId, match.Won ? MvpCard.Green : MvpCard.Red, column < 40f ? Least : 16f, x, line - up - score, column, score);
            var side = Mathf.Min(crest, column - 4f);
            if (TeamOf(match) is { } team) NativeUi.Logo(root, team, true).PlaceInMiddle(x + (column - side) / 2f, y + height - below - crest + (crest - side) / 2f, side, side);
        }
        Fill(root, Neutral.Edge, Margin, line - 1f, column * r.Matches.Count, 2f);
        return height;
    }

    /// <summary>Maps won and lost, also where the score of a single map counts its rounds.</summary>
    private static (int Won, int Lost) SeriesOf(MonthlyReportMatch match)
    {
        var maps = MapsOf(match);
        return maps.Count > 0 ? (maps.Count(m => m.Result == ResultType.Win), maps.Count(m => m.Result == ResultType.Loss)) : (match.Won ? 1 : 0, match.Won ? 0 : 1);
    }

    private static DataTeam? TeamOf(MonthlyReportMatch match) => string.IsNullOrEmpty(match.OpponentTeamId) ? null : DataTeams.Get(match.OpponentTeamId);

    // The player of the month

    private static float DrawBest(Transform root, Report r, MonthlyReportPlayer best, float y)
    {
        var player = string.IsNullOrEmpty(best.PlayerId) ? null : DataPlayers.Get(best.PlayerId);
        DrawPlayer(root, Neutral, r.Scale, y, r.Texts.MonthlyReportPlayerOfMonth, player, best.Nick, r.Content.TeamId, () => DrawFigures(root, new[]
        {
            (Averages.Two(best.KD), r.Texts.StatRowKD, InkOf(best.KD, 1)), (Averages.Whole(best.ADR), r.Texts.StatRowADR, White),
            ($"{best.Kills}–{best.Deaths}–{best.Assists}", T("Kills–deaths–assists"), White), ($"{best.Maps}", r.Texts.StatRowMaps, White),
        }, Neutral.Wash, Wide - Margin, y + 38f, 32f, 14f, 32f));
        return Strip;
    }

    // The maps

    private static float DrawMapTable(Transform root, Report r, float y)
    {
        var groups = r.Maps.GroupBy(m => m.Map).ToDictionary(g => g.Key, g => g.ToList());
        var steps = groups.Select(g =>
        {
            int Count(ResultType result) => g.Value.Count(m => m.Result == result);
            var step = new MapStep(g.Key, true, Count(ResultType.Win), Count(ResultType.Loss), Count(ResultType.Tie), White, Array.Empty<(string, Color)>());
            return step with { Ink = step.Rate < 0.5 ? MvpCard.Red : MvpCard.Green };
        }).OrderByDescending(s => s.Rate).ThenByDescending(s => s.Played).ThenBy(s => s.Map).ToList();
        return DrawMaps(root, Neutral, r.Texts.MonthlyReportMaps, "", steps, y, (rows, from, column) => rows.Add(r.Texts.MonthlyReportRoundDiff, (top, height) =>
        {
            for (var i = 0; i < steps.Count; i++)
            {
                var difference = groups[steps[i].Map].Sum(m => m.OwnScore - m.OpponentScore);
                Write(root, MvpCard.Signed(difference), 16f, InkOf(difference, 0), from + column * i + 3f, top, column - 6f, height, TextAlignmentOptions.Midline, bold: true);
            }
        }));
    }

    // The matches

    private static float DrawMatches(Transform root, Report r, float y)
    {
        const float above = 14f, head = 34f, row = 46f, below = 10f, icon = 28f, flag = 24f, result = 70f;
        const float date = Margin, logo = date + 74f, country = logo + icon + 14f, crest = country + flag + 9f, name = crest + icon + 10f, maps = name + 214f, end = Wide - Margin - result - 10f;
        var height = above + head + row * r.Matches.Count + below;
        Fill(root, Ground, 0f, y, Wide, height);
        DrawEdge(root, Neutral, y);
        Write(root, r.Texts.MonthlyReportMatches, 20f, White, Margin, y + above, Wide - 2f * Margin, 25f, bold: true);
        for (var i = 0; i < r.Matches.Count; i++)
        {
            var (match, top) = (r.Matches[i], y + above + head + row * i);
            if (i > 0) Fill(root, Rule, Margin, top, Wide - 2f * Margin, Thin);
            Write(root, T($"{new DateTime(match.Date.Ticks):d MMM}"), 15f, Soft, date, top, logo - date - 8f, row);
            if (!string.IsNullOrEmpty(match.TournamentLogoKey))
            {
                var picture = NativeUi.Picture(root, Cell.TournamentLogo(match.TournamentLogoKey));
                picture.PlaceInMiddle(logo, top + (row - icon) / 2f, icon, icon);
                if (!string.IsNullOrEmpty(match.TournamentName)) picture.Tooltip(match.TournamentName);
                if (!string.IsNullOrEmpty(match.TournamentId) && DataTournaments.Get(match.TournamentId) is { } tournament) picture.Clickable(() => GamePages.OpenTournament(tournament));
            }
            var team = TeamOf(match);
            if (team?.Country is { Length: > 0 } from) NativeUi.Flag(root, from).PlaceInMiddle(country, top + (row - flag) / 2f, flag, flag);
            if (team != null) NativeUi.Logo(root, team, true).PlaceInMiddle(crest, top + (row - icon) / 2f, icon, icon);
            WriteClub(root, match.OpponentTeamId, match.OpponentName, 17f, name, top, maps - name - 10f, row);
            DrawScores(root, MapsOf(match), maps, top, end - maps, row);
            WriteResult(root, $"{match.OwnScore}:{match.OpponentScore}", match.MatchId, match.Won ? MvpCard.Green : MvpCard.Red, 25f, Wide - Margin - result, top, result, row);
        }
        return height;
    }

    /// <summary>Each map of a match with its rounds.</summary>
    private static void DrawScores(Transform root, IReadOnlyList<MonthlyReportMap> maps, float x, float y, float width, float height)
    {
        var each = width / Math.Max(5, maps.Count);
        for (var i = 0; i < maps.Count; i++)
        {
            var (map, left) = (maps[i], x + each * i);
            Write(root, $"{map.Map}", 14f, Soft, left, y + 4f, each - 6f, 18f);
            Write(root, $"{map.OwnScore}:{map.OpponentScore}", 16f, map.Result == ResultType.Win ? White : Hex(0x98a5b6), left, y + 22f, each - 6f, 20f, bold: true);
        }
    }

    // The squad

    // Where each number is, its width, and the line of K/D 1.00.
    private const float First = 330f, Number = 76f, Bars = First + 4f * Number + 10f, BarWidth = 190f, Ratio = Bars + BarWidth + 6f;

    private static float DrawSquad(Transform root, Report r, float y)
    {
        const float above = 14f, head = 30f, row = 34f, below = 14f, flag = 24f, name = Margin + flag + 10f;
        var ground = Fill(root, Ground, 0f, y, Wide, 0f);
        DrawEdge(root, Neutral, y);
        Write(root, r.Texts.MonthlyReportSquad, 20f, White, Margin, y + above, Wide - 2f * Margin, 25f, bold: true);

        // The headings stand on the line below them, as some need two lines.
        var headings = new[]
        {
            (Text: r.Texts.MonthlyReportPlayer, X: name, Width: First - name - 10f, Align: TextAlignmentOptions.BottomLeft), Heading(r.Texts.StatRowMaps, First), Heading(r.Texts.StatRowKills, First + Number),
            Heading(r.Texts.StatRowDeaths, First + 2f * Number), Heading(r.Texts.StatRowAssists, First + 3f * Number), Heading(r.Texts.StatRowKD, Ratio), Heading(r.Texts.StatRowADR, Ratio + Number),
            Heading(Averages.Two(1), At(1) - Number / 2f),
        }.Select(h =>
        {
            var words = Label(root, h.Text, 14f, Soft);
            var tall = Shrink(words, h.Width, 38f);
            Tmp(words).alignment = h.Align;
            return (Words: words, h.X, h.Width, Tall: tall);
        }).ToList();
        var labels = Mathf.Max(20f, headings.Max(h => h.Tall)) + 6f;
        var top = y + above + head + labels;
        foreach (var (words, x, width, tall) in headings) words.Place(x, top - 5f - tall, width, tall);
        var height = above + head + labels + row * r.Players.Count + below;
        ground.Place(0f, y, Wide, height);

        foreach (var player in r.Players)
        {
            Fill(root, Rule, Margin, top, Wide - 2f * Margin, Thin);
            var known = string.IsNullOrEmpty(player.PlayerId) ? null : DataPlayers.Get(player.PlayerId);
            if (known?.Country is { Length: > 0 } country) NativeUi.Flag(root, country).PlaceInMiddle(Margin, top + (row - flag) / 2f, flag, flag);
            var nick = known?.Nick ?? player.Nick ?? "";
            if (nick != "") WriteName(root, nick, null, known == null ? null : () => GamePages.OpenPlayer(known), 17f, name, top, First - name - 10f, row);
            var numbers = new[] { player.Maps, player.Kills, player.Deaths, player.Assists };
            for (var i = 0; i < numbers.Length; i++) Middle($"{numbers[i]}", First + Number * i, Number, top, row, 16f, Pale, false);

            const float thick = 10f;
            var (ratio, one, end) = ((double)player.KD, At(1), At(player.KD));
            Fill(root, ratio >= 1.1 ? MvpCard.Green : ratio < 0.95 ? MvpCard.Red : Hex(0x8c9aab), Mathf.Min(one, end), top + (row - thick) / 2f, Mathf.Abs(end - one), thick);
            Fill(root, Hex(0x6e7177), one, top + 1f, 1f, row - 1f);
            Middle(Averages.Two(ratio), Ratio, Number, top, row, 18f, ratio >= 1.1 ? MvpCard.Green : ratio < 0.95 ? MvpCard.Red : White, true);
            Middle(Averages.Whole(player.ADR), Ratio + Number, Number, top, row, 16f, White, true);
            top += row;
        }
        return height;

        static (string Text, float X, float Width, TextAlignmentOptions Align) Heading(string? text, float x) => (text ?? "", x + 2f, Number - 4f, TextAlignmentOptions.Bottom);

        void Middle(string text, float x, float width, float at, float tall, float size, Color ink, bool bold) =>
            Write(root, text, size, ink, x + 3f, at, width - 6f, tall, TextAlignmentOptions.Midline, bold);

        // The bar goes from 0.50 to 1.50.
        static float At(double ratio) => Bars + BarWidth * (float)(Math.Clamp(ratio, 0.5, 1.5) - 0.5);
    }
}
