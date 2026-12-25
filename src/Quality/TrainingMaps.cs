using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;
using static Quality.TrainingPage;

namespace Quality;

/// <summary>The tab Maps of the Training page: every map with what practice does to it, what a level is worth, and the picks and bans.</summary>
internal sealed class TrainingMaps : ITrainingTab
{
    private const float TitleTop = 44f, BoardTop = 86f, BoardHigh = 610f, Head = 42f, Group = 28f, Usual = 60f, LowTop = 702f, FootTop = 940f;
    private const float CompareTop = 228f, AutoTop = 466f, ChoicesTop = 670f, Heading = 36f, Pad = 14f;
    private const int Week = 7, Month = 30;

    /// <summary>One map in the table. Its cells are drawn again only if <see cref="Look"/> changes.</summary>
    private sealed class Line
    {
        internal MapType Map;
        internal RowTable Grid = null!;
        internal RectTransform Row = null!;
        internal int At;
        internal float Height;
        internal NativePart? Cells;
        internal (bool Today, bool Ticked, bool Ban, string Choice, string State, bool CanChange) Look;
    }

    private readonly TrainingPage _page;
    private readonly List<Line> _lines = new();
    private RectTransform _into = null!;
    private NativePart? _title, _board, _brings, _scale, _who, _compare, _auto, _choices;
    private MapType? _chosen;

    // What the clicks on this tab can change. Levels only change with a new day, and then the page is drawn anew.
    private bool _isAuto, _canChange;
    private MapRule _rule;
    private List<MapType> _today = new(), _ticked = new();

    internal TrainingMaps(TrainingPage page) => _page = page;

    public string Count
    {
        get
        {
            Read();
            var today = _today.Count;
            if (!_canChange || today == 0) return "";
            return _isAuto && _rule == MapRule.Selected ? T(_ticked.Count, $"1 map selected, {today} practised today", $"{_ticked.Count} maps selected, {today} practised today") : T(today, "1 map practised today", $"{today} maps practised today");
        }
    }

    private void Read()
    {
        (_isAuto, _rule, _canChange) = (TrainingAuto.MapsAreAuto, TrainingAuto.RuleForMaps, MapPractice.CanChange);
        // With fewer than five players nothing is handed to the game, so it goes on with what it has.
        _today = _canChange ? TrainingAuto.NextMaps() : MapPractice.Practised.ToList();
        _ticked = _canChange && _isAuto && _rule == MapRule.Selected ? TrainingAuto.SelectedMaps : _today;
    }

    public void Draw(RectTransform into)
    {
        _into = into;
        (_title, _board, _brings, _scale, _who, _compare, _auto, _choices) = (null, null, null, null, null, null, null, null);
        Read();
        var all = MapPractice.All;
        if (_chosen is not { } chosen || !all.Contains(chosen)) _chosen = _today.Count > 0 ? _today[^1] : all.Count > 0 ? all[0] : null;
        DrawTitle();
        DrawBoard();
        DrawBrings();
        DrawScale();
        DrawChosen();
        DrawCompare();
        DrawAuto();
        DrawChoices();
        Lines(into, T("In a match: win chance against an equal team, compared with a map at your average. Practice also goes on while the team is away."), 14f, Hex(0x8d939d), Pad, FootTop, Wide - 2f * Pad, High - FootTop);
    }

    /// <summary>An empty place for one part of the tab, in front of which the old one is removed.</summary>
    private RectTransform Fresh(ref NativePart? part, string name)
    {
        part?.Remove();
        part = Fill(_into, Color.clear, 0f, 0f, Right + RightWide, High);
        part.Rect.name = name;
        return part.Rect;
    }

    // Clicks

    private void Choose(MapType map)
    {
        if (_chosen == map) return;
        _chosen = map;
        Mark();
        DrawChosen();
        DrawCompare();
    }

    /// <summary>After a tick or another rule. Levels, picks and bans are still the same.</summary>
    /// <param name="clicked">The map whose tick box was clicked. The box shows the click already, which may not be what came of it.</param>
    private void PracticeChanged(MapType? clicked = null)
    {
        Read();
        DrawTitle();
        foreach (var line in _lines) Renew(line, line.Map == clicked);
        DrawScale();
        DrawChosen();
        DrawAuto();
        _page.DrawCount();
    }

    private void Toggle(MapType map)
    {
        _page.Change(() => TrainingAuto.ToggleMap(map));
        PracticeChanged(map);
    }

    private void Pick(Action change)
    {
        change();
        PracticeChanged(); // A ban also ends the practice of that map.
        DrawCompare();
        DrawChoices();
    }

    // The table

    private void DrawTitle() => _page.DrawMapsTitle(Fresh(ref _title, "MapsTitle"), TitleTop, Wide, withGain: false, () => PracticeChanged());

    private void DrawBoard()
    {
        var into = Fresh(ref _board, "MapsBoard");
        _lines.Clear();
        var maps = MapPractice.All.OrderByDescending(MapPractice.LevelOf).ThenBy(m => (int)m).ToList();
        var (pool, others) = (maps.Where(MapPractice.IsInPool).ToList(), maps.Where(m => !MapPractice.IsInPool(m)).ToList());
        if (maps.Count == 0) return;
        var strip = others.Count > 0 ? Group : 0f;
        var row = Mathf.Min(Usual, (BoardHigh - Head - strip) / maps.Count);

        var grid = Table(BoardTop, Head, pool);
        var since = MapPractice.MonthAgo is { } day ? T($"since {day:d MMM}") : "";
        Column(0, T("Practise"));
        Column(1, T("Map"), centred: false);
        Column(3, T("Level"), centred: false);
        Column(4, T("Last month"), since);
        Column(5, T("In a month"), T("left alone"));
        Column(6, T("In a month"), T("practised"));
        Column(7, T("In a match"), T("today"));
        if (others.Count > 0)
        {
            var top = BoardTop + Head + pool.Count * row;
            Table(top, Group, others);
            OneLine(into, T("Not in the pool").ToUpperInvariant(), 14f, Hex(0xdcdfe4), Pad, top, 500f, Group, least: Least);
        }
        Mark();

        RowTable Table(float y, float head, List<MapType> shown)
        {
            var table = new RowTable(into, 0f, y, Wide, head, row, shown.Count, ("", 100f, true), ("", 190f, false), ("", 96f, false), ("", 0f, false), ("", 112f, true), ("", 104f, true), ("", 112f, true), ("", 116f, true));
            for (var i = 0; i < shown.Count; i++)
            {
                var map = shown[i];
                var line = new Line { Map = map, Grid = table, At = i, Height = row, Row = table.Table.EmptyRow(() => Choose(map)) };
                line.Row.name = $"MapRow {map}";
                _lines.Add(line);
                Renew(line, true);
            }
            return table;
        }

        void Column(int at, string title, string below = "", bool centred = true)
        {
            var (x, width, align) = (grid.X(at), grid.Width(at), centred ? TextAlignmentOptions.Midline : TextAlignmentOptions.MidlineLeft);
            OneLine(into, title.ToUpperInvariant(), 14f, Hex(0xdcdfe4), x, BoardTop + (below == "" ? 0f : 3f), width - 4f, below == "" ? Head : 20f, align, least: Least);
            if (below != "") OneLine(into, below, 14f, Small, x, BoardTop + 20f, width - 4f, 18f, align, least: Least);
        }
    }

    /// <summary>Lights up the row of the chosen map.</summary>
    private void Mark()
    {
        foreach (var grid in _lines.Select(l => l.Grid).Distinct().ToList())
        {
            var line = _lines.Find(l => l.Grid == grid && l.Map == _chosen);
            grid.Table.Marked = line?.At;
        }
    }

    private string StateOf(MapType map)
    {
        if (MapPractice.IsBan(map)) return "";
        if (_today.Contains(map)) return _isAuto ? T("today") : T("practised");
        return _ticked.Contains(map) ? T("waits") : _isAuto && _rule == MapRule.MyPicks && TrainingAuto.Rests(map) ? T("rests") : "";
    }

    private void Renew(Line line, bool force)
    {
        var map = line.Map;
        var (isBan, isFirst) = (MapPractice.IsBan(map), MapPractice.FirstPick == map);
        var choice = isBan ? T("Ban") : isFirst ? T("1st pick") : MapPractice.IsPick(map) ? T("Pick") : "";
        var look = (_today.Contains(map), _ticked.Contains(map), isBan, choice, StateOf(map), _canChange);
        if (!force && look == line.Look) return;
        line.Look = look;
        line.Cells?.Remove();
        line.Cells = Fill(line.Row, Color.clear, 0f, 0f, Wide, line.Height);
        line.Cells.Rect.name = "Cells";
        DrawCells(line, line.Cells.Rect);
    }

    private void DrawCells(Line line, Transform into)
    {
        var (map, grid, height, look) = (line.Map, line.Grid, line.Height, line.Look);
        var inPool = MapPractice.IsInPool(map);
        if (look.Ban) Cell(0, "-", Off);
        else
        {
            const float words = 16f, gap = 3f;
            var top = (height - TickSide - (look.State == "" ? 0f : words + gap)) / 2f;
            var tick = NativeUi.Tick(into, look.Ticked, _ => Toggle(map), TickSide).Place(grid.X(0) + (grid.Width(0) - TickSide) / 2f, top);
            if (!look.CanChange) tick.Enabled = false;
            if (look.State != "") OneLine(into, look.State, 14f, look.Today ? Ink : Small, grid.X(0), top + TickSide + gap, grid.Width(0), words, TextAlignmentOptions.Midline, least: Least).Rect.name = "State";
        }

        NativeUi.MapPicture(into, map, look.Today, 171f, height - 6f).Place(grid.X(1), 3f);
        OneLine(into, look.Choice, 14f, look.Ban ? Bad : Good, grid.X(2), 0f, grid.Width(2) - 8f, height, least: Least).Rect.name = "Choice";

        var (level, average) = (MapPractice.LevelOf(map), MapPractice.Average);
        const float number = 38f, thick = 4f;
        Write(into, T($"{level:0}"), 18f, White, grid.X(3), 0f, number, height).Rect.name = "Level";
        var (left, wide, middle) = (grid.X(3) + number, grid.Width(3) - number - 26f, (height - thick) / 2f);
        Fill(into, Hex(0x50555f), left, middle, wide, thick);
        Fill(into, inPool ? Good : Hex(0x8a8f99), left, middle, wide * Part(level), thick);
        Fill(into, White, left + wide * Part(average), middle - 4f, 2f, 12f);

        if (MapPractice.LevelAMonthAgo(map) is { } before)
        {
            var change = level - before;
            Cell(4, T($"{change:+0;-0;0}"), change >= 0.5 ? Good : change <= -0.5 ? Bad : Small);
        }
        else Cell(4, "-", Off);
        Cell(5, T($"{MapPractice.LevelAfter(map, Month, false):0}"), Ink);
        if (look.Ban) Cell(6, "-", Off);
        else if (MapPractice.DaysToHighest(map) is { } days && days <= Month) Cell(6, T($"{MapPractice.Highest:0}"), Ink, days == 0 ? "" : T(days, "after 1 day", $"after {days} days"));
        else Cell(6, T($"{MapPractice.LevelAfter(map, Month, true):0}"), Ink);
        if (inPool) Cell(7, Percent(MapPractice.WorthInMatch(map)), InkOfWorth(MapPractice.WorthInMatch(map)));
        else Cell(7, T("not played"), Off);

        void Cell(int column, string text, Color ink, string below = "")
        {
            const float upper = 22f, lower = 18f;
            var y = below == "" ? 0f : (height - upper - lower) / 2f;
            OneLine(into, text, 16f, ink, grid.X(column), y, grid.Width(column), below == "" ? height : upper, TextAlignmentOptions.Midline, least: Least).Rect.name = $"Cell {column}";
            if (below != "") OneLine(into, below, 14f, Small, grid.X(column), y + upper, grid.Width(column), lower, TextAlignmentOptions.Midline, least: Least);
        }

        static float Part(double level) => Mathf.Clamp01((float)(level / MapPractice.Highest));
    }

    private static string Percent(double worth) => T($"{worth:+0.0;-0.0;0.0}%");
    private static Color InkOfWorth(double worth) => worth >= 0.05 ? Good : worth <= -0.05 ? Bad : Small;

    // Below the table

    private void DrawBrings()
    {
        const float width = 470f, row = 47f, number = 90f, face = 43f, name = 56f;
        var into = Fresh(ref _brings, "MapsGain");
        Title(into, T("What a day of practice brings"), 0f, LowTop, width);
        var box = NativeUi.Panel(into).Place(0f, LowTop + Heading, width, 4f * row).Rect;
        var gain = MapPractice.Gain;
        Fill(box, Dim, 1f, 0f, width - 2f, row);
        Fill(box, Dim, 1f, 2f * row, width - 2f, row);

        if (GlobalValues.DataTeam is { } team)
        {
            NativeUi.Logo(box, team).PlaceInMiddle(10f, 6f, 35f, 35f);
            Row(0, team.Name, "", gain.Team);
        }
        Staff(1, StaffRole.Coach, T("Coach"), AttributeType.Tactic, gain.Coach);
        Staff(2, StaffRole.Analyst, T("Analyst"), AttributeType.Insight, gain.Analyst);
        Fill(box, new Color(1f, 1f, 1f, 0.09f), 1f, 3f * row, width - 2f, 1f);
        OneLine(box, T("Each practised map, before its loss"), 16f, Ink, Pad, 3f * row, width - number - Pad, row, least: Least);
        Number(3, gain.Total);

        void Staff(int at, StaffRole role, string job, AttributeType skill, double brings)
        {
            if (DataStaffs.GetMyStaffByRole(role) is not { } person) { Row(at, job, T("nobody"), null); return; }
            NativeUi.Face(box, person, face, width - number - 10f).Place(10f, (at + 1) * row - face);
            if (Training.AbsenceOf(person) is { } absence) Row(at, FullName(person), About(absence), null);
            else Row(at, FullName(person), $"{NameOf(skill)} {person.Attributes.GetValue(skill):0}", brings);
        }

        void Row(int at, string who, string below, double? brings)
        {
            var room = width - number - name;
            var words = OneLine(box, who, 16f, Ink, name, at * row, below == "" ? room : room * 0.62f, row, least: Least);
            var used = Mathf.Min(WidthOf(words), below == "" ? room : room * 0.62f) + 8f;
            if (below != "") OneLine(box, below, 14f, Small, name + used, at * row, room - used, row, least: Least);
            Number(at, brings);
        }

        void Number(int at, double? brings) => OneLine(box, brings is { } value ? T($"{value:+0.00;-0.00;0.00}") : "-", 16f, brings is { } some ? InkOfChange(some) : Off, width - number, at * row, number, row, TextAlignmentOptions.Midline, least: Least).Rect.name = $"Gain {at}";
    }

    /// <summary>Where each map of the pool is, compared with the average. The line shows as much as the levels need.</summary>
    private void DrawScale()
    {
        const float x = 497f, width = Wide - x, height = 188f, start = 26f, length = 500f, line = 92f, thick = 4f;
        var into = Fresh(ref _scale, "MapsScale");
        Title(into, T("What counts in a match"), x, LowTop, width - 200f);
        DrawAverage(into, Wide, LowTop);
        var box = NativeUi.Panel(into).Place(x, LowTop + Heading, width, height).Rect;
        Lines(box, T("Not the level, but its distance to your own average."), 15f, Ink, Pad, 6f, width - 2f * Pad, 38f);

        var pool = MapPractice.Pool.OrderBy(MapPractice.LevelOf).ThenBy(m => (int)m).ToList();
        var average = MapPractice.Average;
        var (worst, best) = (average - MapPractice.MostBelow, average + MapPractice.MostAbove);
        var low = Math.Max(0, Math.Floor((pool.Select(MapPractice.LevelOf).Append(worst).Min() - 3) / 10) * 10);
        var high = Math.Min(MapPractice.Highest, Math.Ceiling((pool.Select(MapPractice.LevelOf).Append(best).Max() + 3) / 10) * 10);
        float At(double level) => start + length * Mathf.Clamp01((float)((level - low) / (high - low)));

        Fill(box, Hex(0x50555f), start, line, length, thick);
        Fill(box, Good, At(worst), line, At(best) - At(worst), thick);
        foreach (var map in pool) Fill(box, _today.Contains(map) ? Hex(0xffe11a) : Hex(0xc3c7ce), At(MapPractice.LevelOf(map)) - 2f, line - 5f, 4f, 14f).Rect.name = $"Dot {map}";
        Fill(box, White, At(average) - 1f, line - 8f, 2f, 20f);

        // Every second name goes above the line, so that maps at nearly the same level have room.
        Names(pool.Where((_, i) => i % 2 == 1).ToList(), 62f);
        Names(pool.Where((_, i) => i % 2 == 0).ToList(), 107f);
        const float half = (width - 2f * Pad) / 2f - 6f;
        OneLine(box, T($"{MapPractice.MostBelow:0} below or worse: {InColour(-MapPractice.MostBelow * MapPractice.WorthOfLevel)}"), 15f, Ink, Pad, 148f, half, 28f, least: Least);
        OneLine(box, T($"{MapPractice.MostAbove:0} above or better: {InColour(MapPractice.MostAbove * MapPractice.WorthOfLevel)}"), 15f, Ink, width - Pad - half, 148f, half, 28f, TextAlignmentOptions.MidlineRight, least: Least);

        void Names(List<MapType> maps, float y)
        {
            const float gap = 10f, edge = 8f;
            if (maps.Count == 0) return;
            var words = maps.Select(m => Label(box, $"{m}", 14f, Hex(0xdfe2e6))).ToList();
            var wide = words.Select(w => WidthOf(w)).ToList();
            var left = maps.Select((m, i) => At(MapPractice.LevelOf(m)) - wide[i] / 2f).ToList();
            // Names that touch move apart, each by half. The ends stay in the box.
            for (var round = 0; round < 40; round++)
                for (var i = 1; i < left.Count; i++)
                    if (left[i - 1] + wide[i - 1] + gap - left[i] is var over && over > 0.1f) (left[i - 1], left[i]) = (left[i - 1] - over / 2f, left[i] + over / 2f);
            for (var i = 0; i < left.Count; i++) left[i] = Mathf.Max(left[i], i == 0 ? edge : left[i - 1] + wide[i - 1] + gap);
            for (var i = left.Count - 1; i >= 0; i--) left[i] = Mathf.Min(left[i], (i == left.Count - 1 ? width - edge : left[i + 1] - gap) - wide[i]);
            for (var i = 0; i < words.Count; i++)
            {
                Tmp(words[i]).textWrappingMode = TextWrappingModes.NoWrap;
                words[i].Place(left[i], y, wide[i], 20f);
            }
        }
    }

    private static string InColour(double worth) => $"{Tag(InkOfWorth(worth))}{Percent(worth)}</color>";

    // The chosen map

    private void DrawChosen()
    {
        const float x = Right + 201f, width = RightWide - 201f, side = 170f, button = 78f;
        var into = Fresh(ref _who, "MapsChosen");
        if (_chosen is not { } map) return;
        var (inPool, isBan, level) = (MapPractice.IsInPool(map), MapPractice.IsBan(map), MapPractice.LevelOf(map));
        NativeUi.MapPicture(into, map, _today.Contains(map), side, side).Place(Right + 4f, Top);

        var name = OneLine(into, $"{map}", 23f, White, x, 48f, 200f, 32f, bold: true, least: 15f);
        var used = Mathf.Min(200f, WidthOf(name)) + 10f;
        OneLine(into, T($"level {level:0}"), 19f, Hex(0xb8bdc5), x + used, 48f, width - used, 32f, least: Least);
        Fact(inPool ? T("In the map pool") : T("Not in the map pool"), 80f);
        Fact(isBan ? T("Banned, so it isn't practised")
            : _today.Contains(map) ? _isAuto ? T("Practised today by Auto") : T("Practised every day")
            : _ticked.Contains(map) ? T("Selected, but waits today")
            : _isAuto && _rule == MapRule.MyPicks && TrainingAuto.Rests(map) ? T("Rests, far enough above your average") : T("Not practised"), 106f);
        var apart = (int)Math.Round(level - MapPractice.Average);
        Fact(apart == 0 ? T("At your average") : apart < 0 ? T(-apart, "1 below your average", $"{-apart} below your average") : T(apart, "1 above your average", $"{apart} above your average"), 132f);

        if (!inPool) return; // The game takes no picks and bans there.
        var isFirst = MapPractice.FirstPick == map;
        DrawChoice(into, isFirst ? T("1st pick") : T("Pick"), "MapPick", isFirst || MapPractice.IsPick(map), false, Right + 200f, 186f, button, button, 30f, 14f, _canChange ? () => Pick(() => MapPractice.TogglePick(map)) : null);
        DrawChoice(into, T("Ban"), "MapBan", isBan, true, Right + 200f + button + 10f, 186f, button, button, 30f, 14f, _canChange ? () => Pick(() => MapPractice.ToggleBan(map)) : null);

        void Fact(string text, float y) => OneLine(into, text, 16f, Hex(0xc3c7ce), x, y, width, 26f, least: Least);
    }

    private void DrawCompare()
    {
        const float head = 34f, row = 40f, number = 130f, name = RightWide - 2f * number;
        var into = Fresh(ref _compare, "MapsCompare");
        Title(into, T("With and without practice"), Right, CompareTop, RightWide);
        var box = NativeUi.Panel(into).Place(Right, CompareTop + Heading, RightWide, head + 4f * row).Rect;
        if (_chosen is not { } map) return;
        DrawTitles(box, head, ($"{map}", Pad, name - Pad, false), (T("Left alone"), name, number, true), (T("Practised"), name + number, number, true));
        var isBan = MapPractice.IsBan(map);

        var (alone, practised) = (MapPractice.ChangePerDay(map, false), MapPractice.ChangePerDay(map, true));
        Row(0, T("Change a day"), T($"{alone:+0.00;-0.00;0.00}"), InkOfChange(alone), T($"{practised:+0.00;-0.00;0.00}"), InkOfChange(practised));
        Levels(1, T("Level in a week"), Week);
        Levels(2, T("Level in a month"), Month);

        var full = MapPractice.Average + MapPractice.MostAbove;
        if (!MapPractice.IsInPool(map)) Row(3, T("Counts in a match"), T("not played"), Off, T("not played"), Off);
        else if (full > MapPractice.Highest) Row(3, T("Counts in full"), "-", Off, "-", Off);
        else
        {
            var days = DaysTo(map, full);
            Row(3, T($"Counts in full, from level {full:0}"), days == 0 ? T("already") : "-", days == 0 ? Ink : Off,
                days == 0 ? T("already") : days is { } some ? T(some, "after 1 day", $"after {some} days") : T("never"), Ink);
        }

        void Levels(int at, string what, int days) => Row(at, what, T($"{MapPractice.LevelAfter(map, days, false):0}"), Ink, T($"{MapPractice.LevelAfter(map, days, true):0}"), Ink);

        void Row(int at, string what, string left, Color leftInk, string right, Color rightInk)
        {
            var y = head + at * row;
            if (at % 2 == 0) Fill(box, Dim, 1f, y, RightWide - 2f, row);
            OneLine(box, what, 16f, Ink, Pad, y, name - Pad, row, least: Least);
            OneLine(box, left, 16f, leftInk, name, y, number - 6f, row, TextAlignmentOptions.Midline, least: Least);
            OneLine(box, isBan ? "-" : right, 16f, isBan ? Off : rightInk, name + number, y, number - 6f, row, TextAlignmentOptions.Midline, least: Least);
        }
    }

    /// <summary>After how many days of practice a map is at this level. Null if it never gets there.</summary>
    private static int? DaysTo(MapType map, double wanted)
    {
        var (level, gain) = (MapPractice.LevelOf(map), MapPractice.Gain.Total);
        for (var days = 0; days <= 365; days++)
        {
            if (level >= wanted) return days;
            var next = level + gain - MapPractice.LossAt(level);
            if (next <= level) return null;
            level = next;
        }
        return null;
    }

    // What Auto does

    private void DrawAuto()
    {
        const float row = 40f, most = 4f;
        var into = Fresh(ref _auto, "MapsAuto");
        Title(into, _isAuto ? T("What Auto does today") : T("What is practised today"), Right, AutoTop, RightWide, _canChange ? Swapped() : "");
        var box = NativeUi.Panel(into).Place(Right, AutoTop + Heading, RightWide, most * row).Rect;
        var at = 0;
        if (!_canChange)
        {
            OnlyRow(box, T("Your main team needs five players before maps can be practised."));
            return;
        }
        if (!_isAuto)
        {
            foreach (var map in _today) Row(new[] { map }, T("practised every day until you change it"));
            Row(Array.Empty<MapType>(), _today.Count < MapPractice.MostMaps ? T("You can tick up to three maps.") : T("A fourth tick takes the place of the first."));
            return;
        }
        switch (_rule)
        {
            case MapRule.Selected:
                // Those of the pool come first, so their places are counted without the others.
                var inPool = _ticked.Count(MapPractice.IsInPool);
                for (var i = 0; i < _today.Count; i++)
                    Row(new[] { _today[i] }, _ticked.Count == 1 ? T("your only selected map")
                        : !MapPractice.IsInPool(_today[i]) ? T("not in the pool, but a place is free")
                        : i == 0 ? T(inPool, "your only selected map in the pool", $"lowest of your {inPool} selected maps in the pool") : Place(i));
                var waiting = _ticked.Except(_today).ToList();
                if (waiting.Count > 0) Row(waiting, waiting.All(MapPractice.IsInPool) ? T(waiting.Count, "waits until it is among the three lowest", "wait until they are among the three lowest")
                    : T(waiting.Count, "waits, as the lowest maps in the pool go first", "wait, as the lowest maps in the pool go first"));
                break;
            case MapRule.MyPicks:
                var first = MapPractice.Picks.Count == 0 ? MapPractice.FirstPick : null; // Then this one counts as the pick.
                var resting = MapPractice.Pool.Where(TrainingAuto.Rests).ToList();
                var others = 0;
                foreach (var map in _today)
                {
                    if (map == first) Row(new[] { map }, T("your 1st pick"));
                    else if (MapPractice.IsPick(map)) Row(new[] { map }, T("your pick"));
                    else Row(new[] { map }, others++ switch { 0 => T("lowest of the other maps"), 1 => T("second lowest of the other maps"), _ => T("third lowest of the other maps") });
                }
                if (resting.Count > 0) Row(resting, T(resting.Count, "rests, as more practice adds nothing in a match", "rest, as more practice adds nothing in a match"));
                else if (first == null && MapPractice.Picks.Count == 0) Row(Array.Empty<MapType>(), T("You have no picks yet, so the lowest maps have their turn."));
                break;
            default:
                for (var i = 0; i < _today.Count; i++) Row(new[] { _today[i] }, i == 0 ? T("lowest map in the pool") : Place(i));
                Row(Array.Empty<MapType>(), T("Chosen again every day, banned maps last."));
                break;
        }

        static string Place(int i) => i == 1 ? T("second lowest") : T("third lowest");

        void Row(IReadOnlyList<MapType> maps, string why)
        {
            const float usual = 150f, widest = 230f;
            var y = at * row;
            if (at++ % 2 == 0) Fill(box, Dim, 1f, y, RightWide - 2f, row);
            var x = Pad;
            if (maps.Count > 0)
            {
                var names = string.Join(", ", maps);
                var words = OneLine(box, names, 16f, White, Pad, y, widest, row, bold: true, least: Least);
                words.Rect.name = "Practised";
                if (WidthOf(words) > widest) words.Tooltip(names);
                x += Mathf.Max(usual, Mathf.Min(widest, WidthOf(words)) + 12f);
            }
            Lines(box, why, 16f, Ink, x, y, RightWide - x - Pad, row);
        }
    }

    /// <summary>What is different from the last day that passed, for example "Mirage for Dust since today".</summary>
    private string Swapped()
    {
        var last = Notes.Kept.Value.Training.MapsPractised;
        if (!_isAuto || TrainingAuto.MapsNote.Ran == null || last.Count == 0) return "";
        var today = _today.Select(m => $"{m}").ToList();
        var (come, leave) = (string.Join(", ", today.Except(last)), string.Join(", ", last.Except(today)));
        return come == "" ? "" : leave == "" ? T($"{come} since today") : T($"{come} for {leave} since today");
    }

    // Picks and bans

    private void DrawChoices()
    {
        const float head = 34f, height = 220f, usual = 46.5f, choice = 120f, worth = 170f, name = RightWide - choice - worth;
        var into = Fresh(ref _choices, "MapsChoices");
        var (freePicks, freeBans) = (Math.Max(0, MapPractice.MostPicks - MapPractice.Picks.Count), Math.Max(0, MapPractice.MostBans - MapPractice.Bans.Count));
        var (picks, bans) = (T(freePicks, "1 pick", $"{freePicks} picks"), T(freeBans, "1 ban", $"{freeBans} bans"));
        Title(into, T("Your picks and bans"), Right, ChoicesTop, RightWide, freePicks + freeBans == 0 ? T("all picks and bans are used") : T($"{picks} and {bans} still free"));
        var box = NativeUi.Panel(into).Place(Right, ChoicesTop + Heading, RightWide, height).Rect;

        MapType? first = MapPractice.FirstPick is { } favourite && !MapPractice.IsBan(favourite) ? favourite : null;
        var playsFirst = first is { } played && MapPractice.IsInPool(played);
        var others = MapPractice.Picks.Where(m => m != first).ToList();
        var banned = MapPractice.Bans;
        var count = (first == null ? 0 : 1) + others.Count + banned.Count + (playsFirst ? 1 : 0);
        if (count == 0)
        {
            OnlyRow(box, T("None yet. Click a map in the table to pick or ban it."));
            return;
        }
        DrawTitles(box, head, (T("Map"), Pad, name - Pad, false), (T("Choice"), name, choice, true), (T("In a match"), name + choice, worth, true));
        var row = Mathf.Min(usual, (height - head) / count);
        var at = 0;
        if (first is { } map)
        {
            var bonus = $"{Tag(Good)}{Percent(MapPractice.WorthOfFirstPick)}</color>";
            Row($"{map}", T("1st pick"), Good, playsFirst ? T($"{bonus} as 1st pick") : T("not played"), playsFirst ? Ink : Off);
        }
        foreach (var pick in others) Row($"{pick}", T("Pick"), Good, T("practice only"), Off);
        foreach (var ban in banned) Row($"{ban}", T("Ban"), Bad, "-", Off);
        if (playsFirst)
        {
            var total = MapPractice.WorthOfFirstPick + MapPractice.WorthInMatch(first!.Value);
            Row(T($"1st pick and practice, {first.Value}"), "", Ink, Percent(total), InkOfWorth(total), bold: false);
        }

        void Row(string what, string set, Color ink, string value, Color valueInk, bool bold = true)
        {
            var y = head + at * row;
            if (at++ % 2 == 0) Fill(box, Dim, 1f, y, RightWide - 2f, row);
            OneLine(box, what, 16f, bold ? White : Ink, Pad, y, (set == "" ? name + choice : name) - Pad, row, bold: bold, least: Least);
            if (set != "") OneLine(box, set, 16f, ink, name, y, choice, row, TextAlignmentOptions.Midline, least: Least);
            OneLine(box, value, 16f, valueInk, name + choice, y, worth - 6f, row, TextAlignmentOptions.Midline, least: Least);
        }
    }
}
