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

/// <summary>The ranking of the countries, every World Cup so far with its MVP, and how you did as a national manager.</summary>
internal static class CupRanking
{
    private const int Listed = 40;

    internal static void Draw(Transform into, CupBook book)
    {
        // Before an event it is the ranking that the draw goes by.
        var next = WorldCup.Current;
        Head(into, T("International ranking"), next == null ? T("As of today") : next.IsMasters ? T($"Before the {next.Year} Nations Masters") : T($"Before the {next.Year} World Cup"));
        DrawTable(PanelAt(into, 0f, 76f, 996f, 832f), book, next?.Lock ?? WorldCup.Today);
        DrawPast(PanelAt(into, 1020f, 76f, 520f, 500f, T("Past winners")), book);
        DrawRecord(PanelAt(into, 1020f, 592f, 520f, 316f, T("Your record as national manager")), book);
    }

    private static void DrawTable(Transform into, CupBook book, DateTime on)
    {
        var masters = HasMasters(book);
        const float row = 43f;
        ColumnAt(into, T("Pos."), 18f, 64f, 52f);
        ColumnAt(into, T("Country"), 104f, 360f, 52f);
        var points = masters ? 430f : 516f;
        ColumnAt(into, T("Points"), points, 108f, 52f, true);
        // Where each country came last time: from the left, how wide, and in which event.
        var columns = masters ? new[] { (At: 560f, Wide: 190f, Last: Last(CupEvent.WorldCup)), (At: 766f, Wide: 196f, Last: Last(CupEvent.Masters)) }
            : new[] { (At: 712f, Wide: 250f, Last: Last(CupEvent.WorldCup)) };
        ColumnAt(into, T("Last World Cup"), columns[0].At, columns[0].Wide, 52f);
        if (masters) ColumnAt(into, T("Last Masters"), columns[1].At, columns[1].Wide, 52f);
        CupEdition? Last(CupEvent ev) => book.History.FindLast(h => h.Event == ev && h.End == CupEnd.Finished);
        // Points first, as for the seeds. Before the first event nobody has any, and only the strength of today counts.
        var ranked = Ranked(book, on).Take(Listed).ToList();
        if (ranked.Count == 0) Lines(into, T("No country can field five players."), 19f, Soft, 104f, 60f, 600f, 50f);
        var list = CupRoad.ListIn(into, 996f, 56f, 768f, ranked.Count * row);
        for (var i = 0; i < ranked.Count; i++)
        {
            var (team, has) = ranked[i];
            var line = RowAt(list, i, i * row, 976f, row, () => ShowSquad(team.Country));
            line.name = "Cup rank";
            OneLine(line, $"{i + 1}", 19f, Soft, 18f, 0f, 54f, row);
            CountryAt(line, team, 104f, 0f, points - 116f, row, team.Country == WorldCup.Current?.Coach);
            OneLine(line, $"{has}", 19f, White, points, 0f, 108f, row, TextAlignmentOptions.Midline);
            foreach (var (at, wide, last) in columns)
                PlaceAt(line, last, team.Country, at, wide);
        }
    }

    internal static List<(CupTeam Team, int Points)> Ranked(CupBook book, DateTime on) =>
        Countries(WorldCup.Current?.Keep ?? "", WorldCup.Current?.Event ?? CupEvent.WorldCup)
            .Select(t => (Team: t, Points: book.Points(t.Country, on))).Where(t => t.Points > 0 || HasFive(t.Team))
            .OrderByDescending(t => t.Points).ThenByDescending(t => t.Team.Strength).ToList();

    internal static void PlaceAt(Transform line, CupEdition? last, string country, float at, float wide)
    {
        var place = last == null ? 0 : Reached(last, country);
        OneLine(line, place == 0 ? "-" : NameOfPlace(place), 18f, place == 9 ? Good : place == 0 ? Soft : White, at, 0f, wide, 43f, least: Least);
    }

    /// <summary>The last day of the event a country played on, 9 for the champions, or 0 if it wasn't there.</summary>
    private static int Reached(CupEdition cup, string country) => cup.Champion == country ? 9
        : cup.Results.Where(m => m.Has(country)).Select(m => Math.Max(4, m.Day)).DefaultIfEmpty(0).Max();

    private static string NameOfPlace(int place) => place switch
    {
        9 => T("Winners"), 8 => T("Runners-up"), 7 => T("Semi-finals"), 6 => T("Quarter-finals"), _ => T("Group stage")
    };

    private static void DrawPast(Transform into, CupBook book)
    {
        const float row = 90f;
        var masters = HasMasters(book);
        var past = Enumerable.Reverse(book.History).ToList();
        if (past.Count == 0) Lines(into, masters ? T("Nothing has been played yet.") : T("There hasn't been a World Cup yet."), 18f, Soft, 24f, 50f, 470f, 50f);
        var list = CupRoad.ListIn(into, 520f, 46f, 446f, past.Count * row);
        for (var i = 0; i < past.Count; i++)
        {
            var cup = past[i];
            var line = RowAt(list, i, i * row, 500f, row, () => ShowYear(cup.Event, cup.Year));
            line.name = "Cup past";
            OneLine(line, $"{cup.Year}", 21f, Soft, 24f, 0f, 92f, masters ? 60f : row);
            if (masters) OneLine(line, cup.IsMasters ? T("Masters") : T("World Cup"), 16f, Soft, 24f, 54f, 92f, 28f, least: Least);
            Winner(line, cup);
        }
    }

    internal static void Winner(Transform line, CupEdition cup)
    {
        if (cup.End != CupEnd.Finished || cup.Field.Find(t => t.Country == cup.Champion) is not { } team)
        {
            OneLine(line, T("Not played"), 19f, Soft, 124f, 0f, 360f, 90f, least: Least);
            return;
        }
        CountryAt(line, team, 124f, 6f, 360f, 48f, cup.Coach == cup.Champion, 22f);
        if (cup.Mvp == "") return;
        var figures = cup.Players.Find(p => p.Id == cup.Mvp && p.Country == cup.Champion);
        OneLine(line, figures == null ? T($"MVP: {NickOf(cup.Mvp)}") : T($"MVP: {NickOf(cup.Mvp)}, rating {figures.Rating:0.00}"), 16f, Soft, 124f, 54f, 360f, 28f, least: Least);
    }

    internal static string Best(IEnumerable<CupEdition> mine)
    {
        var best = mine.OrderByDescending(h => Reached(h, h.Coach)).ThenBy(h => h.IsMasters).FirstOrDefault();
        return best == null ? "-" : best.IsMasters ? T($"{NameOfPlace(Reached(best, best.Coach))}, {NameOf(best.Coach)}, Masters {best.Year}")
            : T($"{NameOfPlace(Reached(best, best.Coach))}, {NameOf(best.Coach)} {best.Year}");
    }

    private static void DrawRecord(Transform into, CupBook book)
    {
        var masters = HasMasters(book);
        var row = masters ? 38f : 44f; // One line more with the Masters.
        var mine = book.History.Where(h => h.End == CupEnd.Finished && h.Coach != "").ToList();
        var matches = mine.SelectMany(h => h.Results.Where(m => m.Has(h.Coach)).Select(m => m.Winner == h.Coach)).ToList();
        var at = 0;
        var masterses = mine.Count(h => h.IsMasters);
        if (masters) Fact(T("World Cups / Masters coached"), $"{mine.Count - masterses} / {masterses}");
        else Fact(T("World Cups coached"), $"{mine.Count}");
        Fact(T("Best result"), Best(mine));
        Fact(T("Matches won and lost"), $"{matches.Count(won => won)} – {matches.Count(won => !won)}");
        Fact(T("Targets met"), T($"{mine.Count(h => h.Met)} of {mine.Count}"));
        Fact(T("You coach now"), WorldCup.Current is { Coach: not "" } cup ? NameOf(cup.Coach) : T("No country"));
        Fact(T("Next World Cup"), T($"2–8 January {YearOf(CupEvent.WorldCup)}"));
        if (masters) Fact(T("Next Nations Masters"), Now(CupEvent.Masters) is { } now ? T($"{now.First:d MMMM} to {now.Last:d MMMM yyyy}") : T($"End of {YearOf(CupEvent.Masters)}"));

        void Fact(string label, string value)
        {
            var line = RowAt(into, at, 44f + at * row, 520f, row);
            at++;
            line.name = "Cup record";
            OneLine(line, label, 17f, Soft, 24f, 0f, 200f, row, least: Least);
            OneLine(line, value, 18f, White, 232f, 0f, 268f, row, TextAlignmentOptions.MidlineRight, least: Least);
        }
    }
}
