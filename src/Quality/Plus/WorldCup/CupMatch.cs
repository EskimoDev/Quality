using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;
using static Quality.CupPage;
using static Quality.TrainingPage;

namespace Quality;

/// <summary>The window of one World Cup match that was played: the score of each map and the figures of both fives.</summary>
internal static class CupMatch
{
    private const float Inside = 1120f;
    private static NativeWindow? _open;

    internal static void Open(CupEdition cup, CupSeries match)
    {
        if (cup.Field.Find(t => t.Country == match.One) is not { } one || cup.Field.Find(t => t.Country == match.Two) is not { } two) return;
        _open?.Close();
        _open = NativeUi.Window(T($"{CupOverview.StageOf(cup, match)}, {cup.DateOf(match.Day):d MMMM yyyy}"), Inside + 60f, match.TechnicalLoss ? 840f : 800f);
        var into = _open.Content;
        Side(one, 0f);
        Side(two, 700f);
        OneLine(into, CupOverview.ScoreOf(match), 30f, White, 430f, 0f, 260f, 56f, TextAlignmentOptions.Midline, bold: true, least: Least).Rect.name = "Cup score";
        if (match.TechnicalLoss)
            Lines(into, T($"{CupPage.NameOf(match.Loser)} left the match and lost the whole series with a technical loss."), 19f, Soft, 0f, match.Maps.Count == 0 ? 80f : 704f, Inside, 40f);
        if (match.Maps.Count == 0)
        {
            if (match.IsWalkover) Lines(into, T("No map was played. A country that can't field five players loses, and if neither can, the higher seed goes through."), 19f, Soft, 0f, 80f, Inside, 60f);
            return;
        }

        var wide = Inside / match.Maps.Count;
        for (var i = 0; i < match.Maps.Count; i++)
        {
            var map = match.Maps[i];
            OneLine(into, $"{NameOf(map)}  {map.A} – {map.B}", 19f, White, i * wide, 60f, wide, 30f, TextAlignmentOptions.Midline, bold: true, least: Least);
            if (map.Mvp != "") OneLine(into, T($"MVP: {NickOf(map.Mvp)}"), 16f, Soft, i * wide, 88f, wide, 26f, TextAlignmentOptions.Midline, least: Least);
        }

        // Only the World Cup that is on has the figures of each map. Afterwards there is one line for each player.
        var hasMaps = match.Maps.All(m => m.Players.Count > 0);
        var chosen = 0; // All maps, then each of them.
        var figures = new ContractPage.Redrawn(into, area =>
        {
            var from = !hasMaps ? cup.Players : (chosen == 0 ? match.Maps : new List<CupMap> { match.Maps[chosen - 1] }).SelectMany(m => m.Players);
            // Over a whole event a country can have used its substitutes, so only those who played this match are listed.
            if (!hasMaps) from = from.Where(p => HasPlayed(p.Country == one.Country ? one : two, p.Id));
            var all = from.GroupBy(p => (p.Id, p.Country)).Select(g => CupFigures.Total(g.ToList())).ToList();
            var maps = hasMaps ? chosen == 0 ? match.Maps.Count : 1 : 0;
            DrawFigures(area, one, all, 168f, maps);
            DrawFigures(area, two, all, 440f, maps);
        });
        if (!hasMaps)
            Lines(into, cup.IsSmall ? T($"These figures are for the whole {EventName(cup.Event)}. Those of single maps are only kept until it is over.")
                : cup.IsMasters ? T("These figures are for the whole Nations Masters. Those of single maps are only kept until it is over.")
                : T("These figures are for the whole CSWC. Those of single maps are only kept until it is over."), 17f, Soft, 0f, 120f, Inside, 40f).Rect.name = "Cup whole";
        else if (match.Maps.Count > 1)
            NativeUi.Tabs(into, match.Maps.Select(NameOf).Prepend(T("All maps")).ToList(), 0, at =>
            {
                chosen = at;
                figures.Draw();
            }).Place(0f, 120f);

        bool HasPlayed(CupTeam team, string id) => match.PlayedFor(team.Country) is { Count: > 0 } played ? played.Contains(id) : team.Five.Any(p => p.Id == id);

        void Side(CupTeam team, float x) => CountryAt(into, team, x, 0f, 420f, 56f, team.Country == cup.Coach, 26f);
    }

    private static string NameOf(CupMap map) => $"{(MapType)map.Map}";

    /// <param name="maps">How many the figures are from, or 0 for the whole World Cup.</param>
    private static void DrawFigures(Transform into, CupTeam team, List<CupFigures> all, float y, int maps)
    {
        const float row = 44f;
        var grid = new RowTable(into, 0f, y, Inside, 36f, row, 5, (CupPage.NameOf(team.Country), 0f, false), (T("Maps"), 90f, true), (T("K–D"), 130f, true),
            (T("Assists"), 120f, true), (T("ADR"), 110f, true), (T("KAST"), 110f, true), (T("Rating"), 120f, true));
        foreach (var figures in all.Where(p => p.Country == team.Country).OrderByDescending(p => p.Rating).ThenBy(p => p.Id, StringComparer.Ordinal))
        {
            var player = DataPlayers.Get(figures.Id);
            var line = grid.Table.EmptyRow(player == null ? null : () =>
            {
                _open?.Close();
                CupLive.EndPreview();
                GamePages.OpenPlayer(player);
            });
            line.name = "Cup figures";
            if (player != null) NativeUi.Face(line, player, row - 6f).Place(grid.X(0), 3f);
            OneLine(line, NickOf(figures.Id), 18f, White, grid.X(0) + row + 4f, 0f, grid.Width(0) - row - 10f, row, bold: true, least: Least);
            var rounds = Math.Max(1, figures.Rounds);
            Cell(1, $"{(maps > 0 ? maps : figures.Maps)}");
            Cell(2, $"{figures.Kills}–{figures.Deaths}");
            Cell(3, $"{figures.Assists}");
            Cell(4, Averages.Whole((double)figures.Damage / rounds));
            Cell(5, Averages.Percent((double)figures.KastRounds / rounds));
            Cell(6, Averages.Two(figures.Rating));

            void Cell(int column, string text) => OneLine(line, text, 18f, White, grid.X(column), 0f, grid.Width(column), row, TextAlignmentOptions.Midline, least: Least);
        }
    }
}
