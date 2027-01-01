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

/// <summary>The tab Events of International: a panel for each event that is on or was played, with its dates, rules, countries and last winner.</summary>
internal static class CupPanels
{
    private const float Top = 76f, High = 398f, Row = 48f, Facts = 140f;

    internal static void Draw(Transform into, CupBook book)
    {
        var events = Listed(book);
        const float half = 762f, right = PageWide - half, low = PageHigh - High, full = PageHigh - Top;
        for (var i = 0; i < events.Count; i++)
        {
            // Four fill the page. With fewer, the first ones are larger and name their countries.
            var (x, y, width, height) = events.Count switch
            {
                1 => (0f, Top, PageWide, full),
                2 => (i * right, Top, half, full),
                3 => i == 0 ? (0f, Top, half, full) : (right, i == 1 ? Top : low, half, High),
                _ => (i % 2 * right, i < 2 ? Top : low, half, High)
            };
            Panel(into, book, events[i], x, y, width, height);
        }
    }

    /// <summary>The edition to show of each event: the one that is on or comes next, but the last champions for as long as another event is next.</summary>
    internal static List<CupListed> Listed(CupBook book)
    {
        var next = Next(book);
        var last = book.History.FindLast(h => h.End == CupEnd.Finished);
        return EventsOf(book).Select(ev =>
        {
            if (Now(ev) is { } now) return CupLists.Listed(now);
            if (last != null && last.Event == ev && ev != next.Event) return CupLists.Listed(last);
            if (WorldCup.IsOn(ev)) return CupLists.Coming(ev);
            // Switched off, but it was played.
            return CupLists.Listed(book.History.FindLast(h => h.Event == ev && h.End == CupEnd.Finished) ?? book.History.FindLast(h => h.Event == ev)!);
        }).ToList();
    }

    /// <summary>The event that is on, or else the one that comes first.</summary>
    internal static CupListed Next(CupBook book) =>
        EventsOf(book).Where(WorldCup.IsOn).Select(ev => Now(ev) is { } now ? CupLists.Listed(now) : CupLists.Coming(ev)).OrderBy(e => e.First).First();

    internal static void Panel(Transform into, CupBook book, CupListed one, float x, float y, float width, float height)
    {
        var (ev, cup, today) = (one.Event, one.Cup, WorldCup.Today);
        var next = cup is { Open: false } ? null : CupNext.Of(book, ev);
        var wide = next?.IsWide ?? cup!.IsWide;
        var cancelled = cup is { End: not (CupEnd.Playing or CupEnd.Finished) };
        var size = CupEdition.SizeOf(ev);
        var panel = PanelAt(into, x, y, width, height);
        panel.name = "International event";

        CupLists.Logo(Fill(panel, Color.clear, 22f, 22f, 130f, 100f).Rect, ev);
        OneLine(panel, one.Name, 28f, White, 174f, 32f, width - 366f, 48f, bold: true, least: Least);
        OneLine(panel, size == 4 ? T("4 countries   /   Every year") : size == 8 ? T("8 countries   /   Every year")
            : wide ? T("32 countries   /   Every two years") : T("16 countries   /   Every two years"), 18f, Soft, 174f, 76f, width - 366f, 36f, least: Least);
        var (over, on) = (one.IsOver(today), one.IsOn(today));
        var end = width - 172f;
        Fill(panel, Line, end, 16f, 152f, 2f);
        Tmp(OneLine(panel, cancelled ? T("Not played") : over ? T("Finished") : on ? T("Running") : T("Upcoming"), 17f, over ? Orange : on ? Good : Soft,
            end, 18f, 152f, 38f, TextAlignmentOptions.Midline, least: Least)).fontStyle |= FontStyles.UpperCase;
        Fill(panel, Line, end, 56f, 152f, 2f);
        NativeUi.Button(panel, T("Details"), () => CupPage.Open(ev, one.Year, CupTab.Overview, null), ButtonColor.Cyan)
            .Place(end + 4f, 74f, 144f).Rect.name = $"International {ev}";

        var tall = height > High;
        var at = 0;
        var date = cup?.Lock ?? next!.On;
        Say(Fact(T("Dates")), cancelled ? T("Not played") : !one.HasDates ? T($"Late November or early December {one.Year}, set on 1 November")
            : cup is { Open: false } ? T($"{CupNext.Days(ev, one.Year, cup)}, squads locked on {date:d MMMM}") : T($"{CupNext.Days(ev, one.Year, cup)}, squads lock on {date:d MMMM}"));
        Say(Fact(T("Format")), size == 8 ? T("Quarter-finals to final, best of three")
            : size == 4 ? cup is { OneDay: true } ? T("Semi-finals on one map, final best of three") : T("Semi-finals and final, best of three")
            : wide ? T("Qualifier and eight groups on one map, then best of three") : T("Four groups on one map, then best of three"));
        Say(Fact(T("Who gets in")), CupNext.Rule(book, ev, one.Year, cup, wide));
        if (!tall) Who(Fact(Label()));
        var winner = Fact(T("Last winner"));
        winner.name = "International last winner";
        var last = book.History.FindLast(h => h.Event == ev && h.End == CupEnd.Finished);
        if (last?.Field.Find(t => t.Country == last.Champion) is { } champion)
        {
            CountryAt(winner, champion, 174f, 0f, 300f, Row, champion.Country == WorldCup.Coach, 18f);
            OneLine(winner, $"{last.Year}", 18f, Soft, 490f, 0f, 90f, Row);
        }
        else OneLine(winner, T("Nobody yet"), 18f, Soft, 174f, 0f, width - 194f, Row, least: Least);
        if (!tall || cancelled) return;
        // The countries with their names, in what is left of the panel.
        var teams = Teams();
        OneLine(panel, Label(), 18f, Soft, 22f, Facts + at * Row, 400f, Row, least: Least);
        Names(panel, teams, next?.Free ?? 0, Facts + (at + 1) * Row, width, height - Facts - (at + 1) * Row - 12f,
            team => CupPage.Open(ev, one.Year, CupTab.Squad, team.Country));

        string Label() => next != null ? wide ? T("With a place today") : T("In as of today") : cup!.End == CupEnd.Playing ? T("Still in") : T("Who was in");

        List<CupTeam> Teams() => next?.Placed ?? (cup!.End == CupEnd.Playing ? StillIn(cup) : cancelled ? new() : cup.Entrants().OrderBy(t => t.Seed).ToList());

        RectTransform Fact(string label)
        {
            var line = RowAt(panel, at, Facts + at * Row, width, Row);
            at++;
            OneLine(line, label, 18f, Soft, 22f, 0f, 144f, Row, least: Least);
            return line;
        }

        void Say(RectTransform line, string words) => OneLine(line, words, 18f, White, 174f, 0f, width - 194f, Row, least: Least);

        void Who(RectTransform line)
        {
            line.name = "International who";
            var teams = Teams();
            if (teams.Count is 0 or > 16)
            {
                Say(line, teams.Count == 0 ? "-" : T($"{teams.Count} countries"));
                return;
            }
            var step = Mathf.Min(50f, (width - 194f) / teams.Count);
            var side = Mathf.Min(32f, step - 5f);
            for (var i = 0; i < teams.Count; i++)
            {
                // As high as the flags beside a name, see FlagAt.
                var flag = NativeUi.Flag(line, FlagOf(teams[i])).Place(174f + i * step, (Row - side) / 2f + 5f, side, side);
                flag.Rect.name = "International flag";
                flag.Tooltip(NameOf(teams[i].Country));
            }
            var from = 174f + teams.Count * step + 4f;
            if (next is { Free: > 0 }) OneLine(line, Free(next.Free), 17f, Orange, from, 0f, width - 20f - from, Row, least: Least);
        }
    }

    internal static string Free(int places) => T(places, "One cup winner", "Two cup winners");

    /// <summary>Who hasn't been knocked out of the event that is on.</summary>
    internal static List<CupTeam> StillIn(CupEdition cup)
    {
        IEnumerable<CupTeam> teams = cup.Field;
        if (cup.IsWide && !cup.IsGrouped) teams = teams.Where(t => cup.Status(t) != CupEdition.CupStatus.Out);
        else if (cup.HasGroups)
        {
            var first = cup.IsWide ? 5 : 6;
            teams = cup.IsDone(4) ? cup.Games(first).SelectMany(g => new[] { g.One, g.Two }).ToList() : teams.Where(t => t.Group >= 0);
        }
        return teams.Where(t => !cup.Results.Exists(m => m.Day >= 5 && m.Has(t.Country) && m.Winner != t.Country)).OrderBy(t => t.Seed).ToList();
    }

    /// <summary>Countries with their names, in as many columns as they need.</summary>
    /// <param name="free">Places that wait for the winner of a small cup.</param>
    internal static void Names(Transform into, List<CupTeam> teams, int free, float y, float width, float height, Action<CupTeam> open)
    {
        if (teams.Count == 0) OneLine(into, T("No country can field five players."), 18f, Soft, 22f, y, width - 44f, Row, least: Least);
        var count = teams.Count + (free > 0 ? 1 : 0);
        if (count == 0) return;
        var columns = count > 16 || width > 1000f && count > 4 ? 4 : count > 4 ? 2 : 1;
        var rows = (count + columns - 1) / columns;
        var (each, high) = ((width - 12f) / columns, Mathf.Min(64f, height / rows));
        for (var column = 0; column < columns; column++)
        {
            var part = Fill(into, Color.clear, 6f + column * each, y, each, rows * high).Rect;
            for (var i = 0; i < rows && column * rows + i < count; i++)
            {
                if (column * rows + i == teams.Count)
                {
                    OneLine(part, Free(free), 18f, Orange, 16f, i * high, each - 24f, high, least: Least);
                    break;
                }
                var team = teams[column * rows + i];
                var line = RowAt(part, i, i * high, each, high, () => open(team));
                line.name = "International entrant";
                CountryAt(line, team, 16f, 0f, each - 24f, high, team.Country == WorldCup.Coach, 18f);
            }
        }
    }
}
