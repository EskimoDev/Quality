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

/// <summary>Two tabs of International: the ranking of the countries, and every event so far with how you did as a national manager.</summary>
internal static class CupRanking
{
    private const int Listed = CupEdition.Ranked;

    // Ranking

    internal static void DrawTable(Transform into, CupBook book)
    {
        const float row = 43f, first = 592f;
        ColumnAt(into, T("Pos."), 18f, 64f, 52f);
        ColumnAt(into, T("Country"), 104f, 280f, 52f);
        ColumnAt(into, T("Points"), 390f, 108f, 52f, true);
        // Who would be in the next edition of each event. All of it before the rows, because it takes every player of the game.
        var next = EventsOf(book).Where(WorldCup.IsOn).Select(ev => CupNext.Of(book, ev)).ToList();
        var step = (PageWide - 30f - first) / next.Count;
        for (var i = 0; i < next.Count; i++) ColumnAt(into, T($"{ShortName(next[i].Event)} {next[i].Year}"), first + i * step, step - 12f, 52f);
        var places = next.Select(n => n.Teams.Select((t, i) => (t.Country, Place: i + 1)).ToDictionary(t => t.Country, t => t.Place)).ToList();

        // Points first, as for the seeds. Before the first event nobody has any, and only the strength of today counts.
        var ranked = Ranked(book).Take(Listed).ToList();
        if (ranked.Count == 0) Lines(into, T("No country can field five players."), 19f, Soft, 104f, 60f, 600f, 50f);
        var isWide = next.Exists(n => n.IsWide); // Only then a place says anything about a qualifier.
        var masters = next.FindIndex(n => n.Free > 0);
        // Below the last country the ranking brings into the Masters are the places for the winners of the small cups.
        var free = masters < 0 ? -1 : ranked.FindLastIndex(r => places[masters].ContainsKey(r.Team.Country) && !IsCupWinner(r.Team.Country));
        bool IsCupWinner(string country) => book.History.Exists(h => h.IsSmall && h.Year == next[masters].Year && h.End == CupEnd.Finished && h.Champion == country);

        var bands = isWide ? (ranked.Count > CupEdition.Invitees ? 1 : 0) + (ranked.Count > CupEdition.Places ? 1 : 0) : 0;
        var list = CupRoad.ListIn(into, PageWide, 56f, 768f, (ranked.Count + bands + (free >= 0 ? 1 : 0)) * row);
        var y = 0f;
        for (var i = 0; i < ranked.Count; i++)
        {
            if (isWide && i is CupEdition.Invitees or CupEdition.Places)
                Band(i == CupEdition.Invitees ? T("Qualifier, two chances") : T("Qualifier, two wins needed"), 18f, 700f, "Cup band");
            var (team, has) = ranked[i];
            var line = RowAt(list, i, y, PageWide - 20f, row, () => CupPage.Open(WorldCup.Current?.Event ?? CupEvent.WorldCup, null, CupTab.Squad, team.Country));
            y += row;
            line.name = "Cup rank";
            OneLine(line, $"{i + 1}", 19f, Soft, 18f, 0f, 54f, row);
            CountryAt(line, team, 104f, 0f, 276f, row, team.Country == WorldCup.Coach);
            OneLine(line, $"{has}", 19f, White, 390f, 0f, 108f, row, TextAlignmentOptions.Midline);
            for (var j = 0; j < next.Count; j++)
            {
                var place = places[j].GetValueOrDefault(team.Country);
                var words = place == 0 ? "-" : next[j].IsWide && place > CupEdition.Invitees ? T("Qualifier") : T("Invited");
                OneLine(line, words, 18f, place == 0 ? Soft : White, first + j * step, 0f, step - 12f, row, least: Least);
            }
            if (i == free) Band(CupPanels.Free(next[masters].Free), first + masters * step, step - 12f, "Cup free places");
        }

        void Band(string words, float x, float width, string name)
        {
            OneLine(list, words, 17f, Orange, x, y, width, row, least: Least).Rect.name = name;
            y += row;
        }
    }

    /// <summary>The ranking that the next draw goes by, or the one of today if no event is on or prepared.</summary>
    private static List<(CupTeam Team, int Points)> Ranked(CupBook book)
    {
        var now = WorldCup.Current;
        // The players of an event that is open, with the squad the coach chose. Otherwise those of the CSWC, which its column needs too.
        var ev = now is { Open: true } ? now.Event : CupEvent.WorldCup;
        return book.Ranking(Countries(Now(ev)?.Keep ?? "", ev), now?.Lock ?? WorldCup.Today, now == null);
    }

    // History

    internal static void DrawHistory(Transform into, CupBook book)
    {
        DrawPast(PanelAt(into, 0f, 76f, 996f, 832f), book);
        var facts = 4 + (HasMasters(book) ? 1 : 0) + (HasSmall(book) ? 1 : 0);
        var high = 52f + facts * 47f;
        DrawRecord(PanelAt(into, 1020f, 76f, 520f, high, T("Your record as national manager")), book);
        DrawCoached(PanelAt(into, 1020f, 92f + high, 520f, 816f - high, T("Events you coached")), book, 816f - high);
    }

    /// <summary>The last day of the event a country played on, 9 for the champions, 4 for the groups, 1 for the qualifier, or 0 if it wasn't there.</summary>
    private static int Reached(CupEdition cup, string country) => cup.Champion == country ? 9
        : cup.Results.Where(m => m.Has(country)).Select(m => CupEdition.IsQualifier(m.Day) ? 1 : Math.Max(4, m.Day)).DefaultIfEmpty(0).Max();

    private static string NameOfPlace(int place) => place switch
    {
        9 => T("Winners"), 8 => T("Runners-up"), 7 => T("Semi-finals"), 6 => T("Quarter-finals"), 5 => T("Round of 16"), 1 => T("Qualifier"), _ => T("Group stage")
    };

    private static void DrawPast(Transform into, CupBook book)
    {
        const float row = 49f;
        var past = Enumerable.Reverse(book.History).ToList();
        if (past.Count == 0)
        {
            Lines(into, T("Nothing has been played yet."), 19f, Soft, 24f, 20f, 900f, 50f).Rect.name = "Cup nothing yet";
            return;
        }
        ColumnAt(into, T("Year"), 18f, 80f, 52f);
        ColumnAt(into, T("Event"), 104f, 196f, 52f);
        ColumnAt(into, T("Winner"), 312f, 200f, 52f);
        ColumnAt(into, T("Runner-up"), 522f, 200f, 52f);
        ColumnAt(into, T("MVP"), 732f, 150f, 52f);
        ColumnAt(into, T("Rating"), 886f, 84f, 52f, true);
        var list = CupRoad.ListIn(into, 996f, 56f, 768f, past.Count * row);
        for (var i = 0; i < past.Count; i++)
        {
            var cup = past[i];
            var line = RowAt(list, i, i * row, 976f, row, () => OpenCup(cup));
            line.name = "Cup past";
            OneLine(line, $"{cup.Year}", 18f, Soft, 18f, 0f, 80f, row);
            OneLine(line, ShortName(cup.Event), 18f, White, 104f, 0f, 196f, row, least: Least);
            if (cup.End != CupEnd.Finished)
            {
                OneLine(line, T("Not played"), 18f, Soft, 312f, 0f, 200f, row, least: Least);
                continue;
            }
            Country(cup.Champion, 312f);
            if (cup.Results.Find(m => m.Day == 8) is { } final) Country(final.Loser, 522f);
            if (cup.Mvp == "") continue;
            OneLine(line, NickOf(cup.Mvp), 18f, White, 732f, 0f, 150f, row, least: Least);
            if (cup.Players.Find(p => p.Id == cup.Mvp && p.Country == cup.Champion) is { } figures)
                OneLine(line, T($"{figures.Rating:0.00}"), 18f, White, 886f, 0f, 84f, row, TextAlignmentOptions.Midline);

            void Country(string country, float x)
            {
                if (cup.Field.Find(t => t.Country == country) is { } team) CountryAt(line, team, x, 0f, 200f, row, cup.Coach == country, 18f);
            }
        }
    }

    private static string Best(IEnumerable<CupEdition> mine) => mine.OrderByDescending(h => Reached(h, h.Coach)).ThenBy(h => h.Event).FirstOrDefault() is { } best
        ? T($"{NameOfPlace(Reached(best, best.Coach))}, {ShortName(best.Event)} {best.Year}") : "-";

    private static void DrawRecord(Transform into, CupBook book)
    {
        const float row = 47f;
        var mine = book.History.Where(h => h.End == CupEnd.Finished && h.Coach != "").ToList();
        var matches = mine.SelectMany(h => h.Results.Where(m => m.Has(h.Coach)).Select(m => m.Winner == h.Coach)).ToList();
        var at = 0;
        Fact(T("CSWCs coached"), $"{mine.Count(h => h.Event == CupEvent.WorldCup)}");
        if (HasMasters(book)) Fact(T("Nations Masters coached"), $"{mine.Count(h => h.IsMasters)}");
        if (HasSmall(book)) Fact(T("January and May Cups coached"), $"{mine.Count(h => h.IsSmall)}");
        Fact(T("Best result"), Best(mine));
        Fact(T("Matches won and lost"), $"{matches.Count(won => won)} – {matches.Count(won => !won)}");
        Fact(T("Targets met"), T($"{mine.Count(h => h.Met)} of {mine.Count}"));

        void Fact(string label, string value)
        {
            var line = RowAt(into, at, 44f + at * row, 520f, row);
            at++;
            line.name = "Cup record";
            OneLine(line, label, 18f, Soft, 24f, 0f, 226f, row, least: Least);
            OneLine(line, value, 18f, White, 254f, 0f, 246f, row, TextAlignmentOptions.MidlineRight, least: Least);
        }
    }

    private static void DrawCoached(Transform into, CupBook book, float height)
    {
        const float row = 43f;
        var mine = book.History.Where(h => h.End == CupEnd.Finished && h.Coach != "").ToList();
        if (WorldCup.Current is { Open: false, End: CupEnd.Playing, Coach.Length: > 0 } now) mine.Add(now);
        mine.Reverse();
        if (mine.Count == 0)
        {
            Lines(into, T("You haven't coached a country yet."), 18f, Soft, 24f, 50f, 470f, 50f);
            return;
        }
        // Below the title of the panel.
        OneLine(into, T("Year"), 17f, Soft, 24f, 44f, 56f, 40f, least: Least);
        OneLine(into, T("Country"), 17f, Soft, 84f, 44f, 150f, 40f, least: Least);
        OneLine(into, T("Event"), 17f, Soft, 242f, 44f, 128f, 40f, least: Least);
        OneLine(into, T("Result"), 17f, Soft, 376f, 44f, 114f, 40f, TextAlignmentOptions.MidlineRight, least: Least);
        var list = CupRoad.ListIn(into, 520f, 84f, height - 94f, mine.Count * row);
        for (var i = 0; i < mine.Count; i++)
        {
            var cup = mine[i];
            var line = RowAt(list, i, i * row, 500f, row, () => OpenCup(cup));
            line.name = "Cup coached";
            OneLine(line, $"{cup.Year}", 17f, Soft, 24f, 0f, 56f, row);
            if (cup.Field.Find(t => t.Country == cup.Coach) is { } team) CountryAt(line, team, 84f, 0f, 150f, row, cup.Coach == WorldCup.Coach, 17f);
            OneLine(line, ShortName(cup.Event), 17f, White, 242f, 0f, 128f, row, least: Least);
            OneLine(line, cup.End == CupEnd.Playing ? T("Playing now") : NameOfPlace(Reached(cup, cup.Coach)), 17f, White, 376f, 0f, 114f, row, TextAlignmentOptions.MidlineRight, least: Least);
        }
    }
}
