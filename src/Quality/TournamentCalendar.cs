using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;

namespace Quality;

/// <summary>The tab Calendar of the Tournaments page: a month with two named lines a day, ours in yellow. It only knows this year, like the rest of the page.</summary>
internal sealed class TournamentCalendar
{
    private const float DayWide = TournamentStage.Wide / 7f, GridTop = 110f, GridHigh = 822f, LineTop = 28f, LineHigh = 36f, LineStep = 40f;
    private const int Lanes = 2;

    /// <summary>A tournament or a national event.</summary>
    private sealed record Line(string Name, DateTime First, DateTime Last, bool IsOurs, int Rank, YearEvent? Event, CupListed? National);

    private Transform? _box;
    private TournamentFacts? _facts;
    private NativePart? _month;
    private Action<YearEvent>? _pick;
    private DateTime? _shown; // The first of the month. Null is today's.
    private List<Line> _lines = new();
    private readonly Dictionary<DateTime, bool> _matches = new(); // Our match days, and whether the main team plays.

    internal void Show(DateTime day) => _shown = FirstOf(day);

    internal void Draw(Transform box, TournamentFacts facts, Action<YearEvent> pick)
    {
        (_box, _facts, _pick, _month) = (box, facts, pick, null);
        _lines = facts.ForCalendar().Select(e => new Line(e.Name, e.Start, e.End, e.IsWithUs, TierRank(e.Tier), e, null))
            .Concat(CupLists.Between(new(facts.Today.Year, 1, 1), new(facts.Today.Year + 1, 1, 31)).Select(c => new Line(c.Name, c.First, c.Last, false, 0, null, c)))
            .OrderBy(l => l.IsOurs ? 0 : 1).ThenBy(l => l.Rank).ThenBy(l => l.First).ToList();
        _matches.Clear();
        foreach (var team in new[] { facts.Academy, facts.Main }) // The main team last, so that its days win.
        {
            if (team == null) continue;
            var isMain = team.Id == facts.Main?.Id;
            foreach (var match in TeamPage.ComingFor(team).Where(m => m.Series != null)) _matches[match.Date.Date] = isMain;
            foreach (var one in facts.Events.Where(e => e.Team?.Id == team.Id && e.Part is OurPart.Playing or OurPart.Out))
                foreach (var match in TournamentFacts.Road(one)) _matches[match.Date.Date] = isMain;
        }
        DrawMonth();

        // National events come first, as there are at most four a year.
        static int TierRank(TournamentType tier) => tier switch
        {
            TournamentType.Major => 1, TournamentType.T1 => 2, TournamentType.T2 => 3, TournamentType.T3 => 4, _ => 5,
        };
    }

    private static DateTime FirstOf(DateTime day) => new(day.Year, day.Month, 1);

    private void DrawMonth()
    {
        _month?.Remove();
        _month = Fill(_box!, Color.clear, 0f, 0f, 0f, 0f);
        var into = _month.Rect;
        into.name = "TournamentCalendar";
        var today = _facts!.Today;
        var (begin, end) = (new DateTime(today.Year, 1, 1), new DateTime(today.Year, 12, 1));
        if (_lines.Exists(l => l.Last >= end.AddMonths(1) && l.National != null)) end = end.AddMonths(1); // The national event in January.
        var month = _shown ?? FirstOf(today);
        if (month < begin) month = begin;
        if (month > end) month = end;

        const float middle = TournamentStage.Wide / 2f, arrow = 34f, title = 240f;
        var back = TrainingPage.SmallButton(into, "<", () => Move(month.AddMonths(-1)), ButtonColor.Grey, middle - title / 2f - arrow, 48f, 30f, 15f, arrow);
        (back.Rect.name, back.Enabled) = ("Month back", month > begin);
        OneLine(into, T($"{month:MMMM yyyy}"), 20f, White, middle - title / 2f, 46f, title, 34f, TextAlignmentOptions.Midline, bold: true, least: 15f);
        var next = TrainingPage.SmallButton(into, ">", () => Move(month.AddMonths(1)), ButtonColor.Grey, middle + title / 2f, 48f, 30f, 15f, arrow);
        (next.Rect.name, next.Enabled) = ("Month next", month < end);
        if (TournamentsPage.HasEarlierYears(today))
        {
            const float years = 170f;
            var earlier = TrainingPage.SmallButton(into, T("Earlier years"), TournamentsPage.OpenEarlierYears, ButtonColor.Grey, TournamentStage.Wide - years, 48f, 30f, 15f, years);
            earlier.Rect.name = "Earlier years";
            earlier.Tooltip(T("Shows the game's own page until you open another one."));
        }
        if (month != FirstOf(today))
            OneLine(into, T("Back to today"), 15f, SquadFacts.Light, middle + title / 2f + arrow + 20f, 46f, 160f, 34f, least: Least).Clickable(() => Move(null));

        var first = month.AddDays(-(((int)month.DayOfWeek + 6) % 7)); // The weeks begin on Monday.
        var weeks = ((month.AddMonths(1) - first).Days + 6) / 7;
        var high = Mathf.Min(164f, GridHigh / weeks);
        for (var day = 0; day < 7; day++) OneLine(into, T($"{first.AddDays(day):dddd}"), 14f, SquadFacts.Grey, day * DayWide + 10f, 86f, DayWide - 20f, 22f, least: Least);
        for (var week = 0; week < weeks; week++) DrawWeek(into, first.AddDays(7 * week), month, GridTop + week * high, high);

        void Move(DateTime? to)
        {
            _shown = to;
            DrawMonth();
        }
    }

    private void DrawWeek(Transform into, DateTime monday, DateTime month, float y, float high)
    {
        for (var day = 0; day < 7; day++) DrawDay(into, monday.AddDays(day), month, day * DayWide, y, high);

        var taken = new bool[Lanes, 7];
        var hidden = new int[7];
        var sunday = monday.AddDays(6);
        foreach (var line in _lines.Where(l => l.First <= sunday && l.Last >= monday))
        {
            var (from, to) = (Math.Max(0, (line.First - monday).Days), Math.Min(6, (line.Last - monday).Days));
            var (lane, start, days) = LongestFree(from, to);
            for (var day = from; day <= to; day++)
            {
                if (day < start || day >= start + days) hidden[day]++;
                else taken[lane, day] = true;
            }
            if (days > 0) DrawLine(into, line, start, start + days - 1, y + LineTop + lane * LineStep, start == from && line.First >= monday, start + days - 1 == to && line.Last <= sunday);
        }

        // Where a line has the most days in a row. It can be only a part of them, as a free place beside a "+1" looks wrong.
        (int Lane, int Start, int Days) LongestFree(int from, int to)
        {
            var best = (Lane: 0, Start: from, Days: 0);
            for (var lane = 0; lane < Lanes; lane++)
            {
                var days = 0;
                for (var day = from; day <= to; day++)
                {
                    days = taken[lane, day] ? 0 : days + 1;
                    if (days > best.Days) best = (lane, day - days + 1, days);
                }
            }
            return best;
        }

        for (var day = 0; day < 7; day++)
        {
            if (hidden[day] == 0) continue;
            var date = monday.AddDays(day);
            var more = OneLine(into, $"+{hidden[day]}", 14f, SquadFacts.Light, day * DayWide + 10f, y + LineTop + Lanes * LineStep - 2f, 60f, 22f, bold: true, least: Least);
            more.Clickable(() => OpenDay(date));
            more.Rect.name = $"More {date:yyyyMMdd}";
        }
    }

    private void DrawDay(Transform into, DateTime day, DateTime month, float x, float y, float high)
    {
        var (isToday, isIn) = (day == _facts!.Today, day.Month == month.Month);
        Fill(into, isToday ? Hex(0x3a3226, 0.95f) : Hex(0x1b1e29, isIn ? 0.92f : 0.45f), x, y, DayWide - 3f, high - 3f).Rect.name = $"Day {day:yyyyMMdd}";
        OneLine(into, $"{day.Day}", 15f, isToday ? SquadFacts.Orange : isIn ? White : SquadFacts.Grey, x + 10f, y + 3f, 30f, 22f, bold: true, least: Least);
        const float left = 44f;
        if (_matches.TryGetValue(day, out var isMain))
        {
            Fill(into, TournamentStage.Ours, x, y, DayWide - 3f, 3f);
            Note(isMain ? T("Our match") : T("Academy match"), TournamentStage.Ours);
            return;
        }
        var opens = _lines.Where(l => l.Event is { IsOpenToUs: true } e && e.Opens == day).ToList();
        if (opens.Count > 0) Note(opens.Count == 1 ? T($"{opens[0].Name} opens") : T(opens.Count, "1 registration opens", $"{opens.Count} registrations open"), SquadFacts.Light);

        void Note(string text, Color ink) => OneLine(into, text, 13f, ink, x + left, y + 3f, DayWide - left - 12f, 22f, TextAlignmentOptions.MidlineRight, least: Least);
    }

    private void DrawLine(Transform into, Line line, int from, int to, float y, bool begins, bool ends)
    {
        var left = from * DayWide + (begins ? 5f : 0f);
        var width = (to + 1) * DayWide - 3f - (ends ? 5f : 0f) - left;
        var isOver = line.Last < _facts!.Today;
        var part = Fill(into, GroundOf(line, isOver ? 0.5f : 0.95f), left, y, width, LineHigh).Clickable(() => Open(line)).Tooltip(T($"{line.Name}, {TournamentStage.Dates(line.First, line.Last)}"));
        var on = part.Rect;
        on.name = $"Line {line.Event?.Id ?? "national"}";
        LightUp(part, Fill(on, Color.white, 0f, 0f, width, LineHigh));
        if (begins) Fill(on, line.IsOurs ? TournamentStage.Ours : SquadFacts.Light, 0f, 0f, 3f, LineHigh);
        if (line.Event is { } shown) TournamentStage.DrawLogo(on, shown, 9f, 4f, 28f, 28f);
        else if (line.National is { } cup) TournamentPosters.DrawNationalLogo(on, cup, 9f, 4f, 28f, 28f);
        var room = width - 52f;
        if (ends)
        {
            const float final = 44f;
            OneLine(on, T("Final"), 13f, SquadFacts.Light, width - final - 8f, 0f, final, LineHigh, TextAlignmentOptions.MidlineRight, least: Least);
            room -= final + 6f;
        }
        OneLine(on, line.Name, 15f, line.IsOurs ? TournamentStage.Ours : isOver ? SquadFacts.Light : White, 44f, 0f, room, LineHigh, bold: true, least: Least);
    }

    private static Color GroundOf(Line line, float alpha) => Hex(line switch
    {
        { IsOurs: true } => 0x4d4718, { National: { } } => 0x1c4a55, { Event: { Tier: TournamentType.Major } } => 0x5a2029, { Event: { Tier: TournamentType.T1 } } => 0x4a3920, _ => 0x2f3848,
    }, alpha);

    private void Open(Line line)
    {
        if (line.National is { } cup) cup.Open();
        else if (line.Event is { } shown) _pick?.Invoke(shown);
    }

    /// <summary>Everything on a day that has more than its two lines.</summary>
    private void OpenDay(DateTime day) => TournamentsPage.OpenList(T($"{day:d MMMM}"), _lines.Where(l => l.First <= day && l.Last >= day)
        .Select(l => (l.Name, l.Event is { } e ? TournamentStage.TierOf(e.Tier) : T("National teams"), TournamentStage.Dates(l.First, l.Last), (Action)(() => Open(l)))));
}
