using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Quality.CardParts;
using static Quality.TrainingPage;

namespace Quality;

/// <summary>The tab Overview of the Training page: what to change and why, everything automatic, and the maps in one row.</summary>
internal sealed class TrainingOverview : ITrainingTab
{
    private const int PerPage = 9;
    private const float RowHeight = 51f, FootTop = 559f, AutoTop = 336f, MapsTop = 614f;

    private readonly TrainingPage _page;
    private RectTransform _into = null!;
    private NativePart? _list, _foot, _reason, _auto, _maps;
    private RowTable _grid = null!;
    private List<Advice> _shown = new();
    private int _open = 1; // The page of the list.
    private Advice? _chosen;

    internal TrainingOverview(TrainingPage page) => _page = page;

    public string Count => ToApply.Count is var count && count > 0 ? T(count, "1 recommendation", $"{count} recommendations") : "";

    private List<Advice> ToApply => _page.Recommended.Where(a => a.CanApply).ToList();

    public void Draw(RectTransform into)
    {
        _into = into;
        (_list, _foot, _reason, _auto, _maps) = (null, null, null, null, null);
        Keep(null);
        DrawList();
        DrawFoot();
        DrawReason();
        DrawAuto();
        DrawMaps();
    }

    /// <summary>An empty place for one part of the tab, in front of which the old one is removed.</summary>
    private RectTransform Fresh(ref NativePart? part, string name)
    {
        part?.Remove();
        part = Fill(_into, Color.clear, 0f, 0f, Right + RightWide, High);
        part.Rect.name = name;
        return part.Rect;
    }

    /// <summary>Finds the chosen row again after the list has changed. If it's gone, the one that moved up is chosen.</summary>
    /// <param name="at">Where it was.</param>
    private void Keep(int? at)
    {
        var all = _page.Recommended;
        var same = _chosen == null ? null : all.Find(a => a.Trainer == _chosen.Trainer && a.Player?.Id == _chosen.Player?.Id);
        _chosen = same ?? (all.Count == 0 ? null : all[Math.Clamp(at ?? 0, 0, all.Count - 1)]);
    }

    /// <summary>After APPLY, a cross or UNDO: the list and the reason. What is automatic and the maps stay as they are.</summary>
    private void Changed(Action change)
    {
        var at = _chosen == null ? 0 : _page.Recommended.IndexOf(_chosen);
        change();
        _page.Forget();
        Keep(at);
        DrawList();
        DrawFoot();
        DrawReason();
        _page.DrawCount();
    }

    // The recommendations

    private void DrawList()
    {
        var into = Fresh(ref _list, "TrainingList");
        var all = _page.Recommended;
        var pages = Math.Max(1, (all.Count + PerPage - 1) / PerPage);
        _open = Math.Clamp(_open, 1, pages);
        _shown = all.Skip((_open - 1) * PerPage).Take(PerPage).ToList();
        _grid = new(into, 0f, Top, Wide, 40f, RowHeight, PerPage, ("", 56f, true), (T("Player"), 138f, false), (T("Recommendation"), 0f, false), (T("Now"), 108f, true), (T("After"), 108f, true), ("", 128f, true), ("", 44f, true));
        foreach (var advice in _shown) DrawRow(_grid.Table.EmptyRow(() => Choose(advice)), advice);
        if (all.All(a => !a.CanApply))
            Write(into, TrainingAdvice.WhyNothing(), 18f, Ink, 0f, Top + 40f + _shown.Count * RowHeight, Wide, _shown.Count < PerPage ? (PerPage - _shown.Count) * RowHeight : 0f, TextAlignmentOptions.Midline).Visible = _shown.Count < PerPage;
        if (pages > 1) NativeUi.PageNumbers(into, pages, _open, to => { _open = to; DrawList(); }).Place(400f, -3f);
        Mark();
    }

    private void DrawRow(RectTransform row, Advice advice)
    {
        row.name = "TrainingAdvice";
        const float side = 43f;
        DataUser? person = advice.Player != null ? advice.Player : advice.Trainer is { } job ? DataStaffs.GetMyStaffByRole(job) : null;
        if (person != null)
        {
            NativeUi.Face(row, person, side, 56f + 138f - 16f).Place(_grid.X(0) + 2f, RowHeight - side - 1f);
            var name = advice.Player?.Nick ?? FullName(person);
            var role = advice.Player is { } player ? (IsAcademy(player) ? T($"Academy, {RoleOf(player)}") : RoleOf(player)) : NameOf(advice.Trainer!.Value);
            Who(row, name, role, _grid.X(1), _grid.Width(1) - 6f, RowHeight);
        }
        Lines(row, Sentence(advice), 16f, Ink, _grid.X(2), 3f, _grid.Width(2) - 14f, RowHeight - 6f).Rect.name = "Sentence";
        var cross = Cross(row, () => _page.Once(() => Changed(() => TrainingAdvice.WaveAway(advice))), _grid.X(6), 0f, _grid.Width(6), RowHeight);
        cross.Tooltip(T("Leaves it out until something changes."));
        if (!advice.CanApply)
        {
            foreach (var column in new[] { 3, 4 }) Write(row, "-", 16f, Off, _grid.X(column), 0f, _grid.Width(column), RowHeight, TextAlignmentOptions.Midline);
            Write(row, T("nothing to do"), 16f, Off, _grid.X(5), 0f, _grid.Width(5), RowHeight, TextAlignmentOptions.Midline);
            return;
        }
        var below = advice.About.Count > 1 ? T(advice.About.Count, "1 skill", $"{advice.About.Count} skills") : advice.Protects ? NameOf(advice.About[0]) : "";
        Month(row, advice.Now, _grid.X(3), 0f, _grid.Width(3), RowHeight, below);
        Month(row, advice.After, _grid.X(4), 0f, _grid.Width(4), RowHeight, below);
        // The chosen row's button is cyan. There are two of them, so that a click on a row only has to show the other one.
        var width = _grid.Width(5) - 20f;
        foreach (var color in new[] { ButtonColor.Grey, ButtonColor.Cyan })
            SmallButton(row, T("Apply"), () => _page.Once(() => Changed(() => TrainingAdvice.Apply(advice))), color, _grid.X(5) + 10f, (RowHeight - 30f) / 2f, width: width).Rect.name = $"Apply {color}";
    }

    /// <summary>A name with something small below it.</summary>
    internal static void Who(Transform into, string name, string below, float x, float width, float height, float? least = null)
    {
        const float line = 22f, apart = 9f;
        var middle = (height - line) / 2f;
        OneLine(into, name, 16f, Ink, x, middle - apart, width, line, least: least ?? Least);
        OneLine(into, below, 14f, Small, x, middle + apart, width, line, least: Least);
    }

    private static bool IsAcademy(DataPlayer player) => GlobalValues.DataTeam is { } team && team.GetAllPlayers().Snapshot().All(p => p?.Id != player.Id);

    private void Choose(Advice advice)
    {
        if (ReferenceEquals(advice, _chosen)) return;
        _chosen = advice;
        Mark();
        DrawReason();
    }

    /// <summary>Lights up the chosen row and its button.</summary>
    private void Mark()
    {
        var at = _chosen == null ? -1 : _shown.IndexOf(_chosen);
        _grid.Table.Marked = at >= 0 ? at : null;
        for (var i = 0; i < _shown.Count; i++)
        {
            if (_grid.Table.Rows[i].Find("Apply Grey") is { } grey && grey != null) grey.gameObject.SetActive(i != at);
            if (_grid.Table.Rows[i].Find("Apply Cyan") is { } cyan && cyan != null) cyan.gameObject.SetActive(i == at);
        }
    }

    private void DrawFoot()
    {
        var into = Fresh(ref _foot, "TrainingFoot");
        var ready = ToApply;
        var auto = TrainingAuto.Trainers.Where(t => t.On.Value && t.Rule.Value == TrainerRule.BestForRole && TrainingAuto.NoteOf(t.Role).Ran == null && ready.Any(a => a.Trainer == t.Role)).Select(t => t.Role).ToList();
        var note = auto.Count switch
        {
            0 => "",
            1 => auto[0] switch { StaffRole.Coach => T("Auto applies the coach's from tomorrow"), StaffRole.Psychologist => T("Auto applies the psychologist's from tomorrow"), _ => T("Auto applies the physiotherapist's from tomorrow") },
            _ => T("Auto applies those of the ticked trainers from tomorrow"),
        };
        var right = Wide;
        var unlocked = ready.Count(a => !TrainingAdvice.IsLocked(a.Player!));
        if (unlocked > 0)
        {
            var all = SmallButton(into, T($"Apply all {unlocked}"), () => _page.Once(() => Changed(() => TrainingAdvice.ApplyAll())), ButtonColor.Green, 0f, FootTop, 40f, 16f);
            all.Rect.name = "ApplyAll";
            var wide = Mathf.Max(140f, all.Rect.sizeDelta.x - (all.IsNative ? 16f : 0f));
            all.Place(right - wide, FootTop, wide, 40f);
            if (unlocked < ready.Count) all.Tooltip(T("Players you have locked keep their plans."));
            right -= wide + 30f;
        }
        if (TrainingAdvice.LastApplied is var (day, plans))
        {
            var undo = SmallButton(into, T("Undo"), () => _page.Once(() => Changed(() => TrainingAdvice.Undo())), ButtonColor.Grey, 0f, FootTop + 5f);
            undo.Rect.name = "Undo";
            var wide = Mathf.Max(66f, undo.Rect.sizeDelta.x - (undo.IsNative ? 16f : 0f));
            undo.Place(right - wide, FootTop + 5f, wide, 30f);
            right -= wide + 14f;
            var text = OneLine(into, T(plans, $"Last applied on {day:d MMM}: 1 plan", $"Last applied on {day:d MMM}: {plans} plans"), 15f, Muted, right - 260f, FootTop, 260f, 40f, TextAlignmentOptions.MidlineRight, least: Least);
            right -= Mathf.Min(260f, WidthOf(text)) + 14f;
        }
        var room = right;
        OneLine(into, T("Change in a month without days off, after decay"), 15f, Muted, 0f, note == "" ? FootTop + 10f : FootTop, room, 20f, least: Least);
        if (note != "") OneLine(into, note, 15f, Ink, 0f, FootTop + 20f, room, 20f, least: Least);
    }

    // The reason

    private void DrawReason()
    {
        const float top = 228f, height = 104f, head = 32f, row = 36f;
        var into = Fresh(ref _reason, "TrainingReason");
        var player = _chosen?.Player;
        if (_chosen is { Player: null, Trainer: { } job } away && DataStaffs.GetMyStaffByRole(job) is { } staff)
        {
            DrawWho(into, staff, NameOf(job), T($"{KindOf(job)} plans"), away.Absence is { } absence ? About(absence) : "", T("More info"), () => GamePages.OpenStaff(staff));
            Say(Sentence(away));
            return;
        }
        if (player == null)
        {
            var (starters, bench, academy) = Squad();
            player = starters.Concat(bench).Concat(academy).FirstOrDefault();
            if (player == null) return;
        }
        var someone = player;
        var role = _chosen?.Trainer ?? StaffRole.Coach;
        var trainer = DataStaffs.GetMyStaffByRole(role);
        DrawWho(into, someone, RoleOf(someone), T($"Goal: {NameOf(TrainingAdvice.GoalOf(someone))}"), $"{NameOf(role)}: {(trainer == null ? T("nobody") : FullName(trainer))}", T("All skills"), () => _page.Open(Tab.Players, someone));
        if (_chosen == null) Say(TrainingAdvice.WhyNothing());
        else if (!_chosen.CanApply) Say(Sentence(_chosen));
        else
        {
            var box = NativeUi.Panel(into).Place(Right, top, RightWide, height).Rect;
            box.name = "TrainingWhy";
            DrawSwap(box, T("Why"), _chosen, RightWide, head, height - head, row);
        }

        void Say(string text)
        {
            var box = NativeUi.Panel(into).Place(Right, top, RightWide, height).Rect;
            Lines(box, text, 16f, Ink, 14f, 6f, RightWide - 28f, height - 12f);
        }
    }

    // Everything automatic

    private void DrawAuto()
    {
        const float titles = 30f, row = 37f, group = 24f, locked = 32f, face = 34f;
        const float x1 = 48f, tick = 50f, how = 162f, last = 108f, name = RightWide - x1 - tick - how - last;
        var into = Fresh(ref _auto, "TrainingAuto");
        var on = TrainingAuto.Trainers.Count(t => t.On.Value) + (TrainingAuto.MapsAreAuto ? 1 : 0);
        Title(into, T("Automatic training"), Right, AutoTop, RightWide, T($"runs on every day that passes, {on} of {TrainingAuto.Trainers.Count + 1} on"));
        var box = NativeUi.Panel(into).Place(Right, AutoTop + 36f, RightWide, titles + 4f * row + group + locked).Rect;
        DrawTitles(box, titles, (T("Players"), 14f, 160f, false), (T("Auto"), x1 + name, tick, true), (T("How"), x1 + name + tick, how, true), (T("Last change"), x1 + name + tick + how, last, true));

        var y = titles;
        foreach (var auto in TrainingAuto.Trainers)
        {
            var trainer = DataStaffs.GetMyStaffByRole(auto.Role);
            var line = Row(y, $"Auto {auto.Role}");
            if (trainer != null) NativeUi.Face(line, trainer, face, x1 + name - 14f).Place(7f, row - face);
            Who(line, NameOf(auto.Role), T($"{KindOf(auto.Role)}, all players"), x1 + 6f, name - 10f, row);
            var box1 = NativeUi.Tick(line, auto.On.Value, v => _page.Once(() => Set(() => _page.SetOn(auto, v)), DrawAuto), TickSide).Place(x1 + name + (tick - TickSide) / 2f, (row - TickSide) / 2f);
            if (trainer == null)
            {
                box1.Enabled = false;
                SmallButton(line, T("Search"), () => GamePages.FindStaff(auto.Role), ButtonColor.Cyan, x1 + name + tick + 21f, 4f, 28f, width: 120f);
            }
            else Fade(SmallList(line, TrainerRules, (int)auto.Rule.Value, rule => Set(() => _page.SetRule(auto, rule)), x1 + name + tick + 3f, 3f, how - 8f, 31f).Tooltip(EffectOf(auto.Rule.Value)), !auto.On.Value);
            Last(line, LastChange(auto));
            y += row;
        }

        Fill(box, Strip, 1f, y, RightWide - 2f, group);
        OneLine(box, T("Maps").ToUpperInvariant(), 14f, Hex(0xdcdfe4), 14f, y, 200f, group, least: Least);
        y += group;
        var maps = Row(y, "Auto Maps");
        NativeUi.Logo(maps, GlobalValues.DataTeam).PlaceInMiddle(9f, 3f, 31f, 31f);
        Who(maps, T("Map practice"), T("Main team"), x1 + 6f, name - 10f, row);
        var (canChange, isAuto) = (MapPractice.CanChange, TrainingAuto.MapsAreAuto);
        var mapsTick = NativeUi.Tick(maps, isAuto, v => { _page.SetMaps(v); MapsChanged(); }, TickSide).Place(x1 + name + (tick - TickSide) / 2f, (row - TickSide) / 2f);
        var mapsRule = SmallList(maps, MapRules, (int)TrainingAuto.RuleForMaps, rule => { _page.SetMaps(rule); MapsChanged(); }, x1 + name + tick + 3f, 3f, how - 8f, 31f);
        if (canChange) Fade(mapsRule, !isAuto);
        else (mapsTick.Enabled, mapsRule.Enabled) = (false, false);
        // The game chose the maps itself before anyone ticked this. Then there is nothing that starts tomorrow.
        Last(maps, LastChange(isAuto && !MapPractice.IsAuto, TrainingAuto.MapsNote, maps: true));
        y += row;

        NativeUi.Lock(box).Place(17f, y + (locked - 16f) / 2f);
        DrawLocked(box, y, locked, x1 + 6f);

        RectTransform Row(float at, string what)
        {
            var part = Fill(box, Dim, 1f, at, RightWide - 2f, row - 1f);
            part.Rect.name = what;
            return part.Rect;
        }

        void Last(Transform line, (string Text, Color Ink) change) => Lines(line, change.Text, 15f, change.Ink, x1 + name + tick + how - 2f, 0f, last - 4f, row);

        // All of it inside Changed, or every plan would be worked out twice.
        void Set(Action change) => Changed(() => { change(); DrawAuto(); });
    }

    /// <summary>The names of those who are locked, from the right. A click opens the player.</summary>
    private void DrawLocked(Transform box, float y, float height, float x)
    {
        const float end = RightWide - 14f, gap = 12f;
        var (starters, bench, academy) = Squad();
        var players = starters.Concat(bench).Concat(academy).Where(TrainingAdvice.IsLocked).ToList();
        var words = OneLine(box, T("Locked, left alone by automatic training"), 15f, Ink, x, y, 330f, height, least: Least);
        var (start, right) = (x + Mathf.Min(330f, WidthOf(words)) + gap, end);
        if (players.Count == 0) { Write(box, "-", 15f, Off, end - 30f, y, 30f, height, TextAlignmentOptions.MidlineRight); return; }
        const float more = 34f;
        for (var i = 0; i < players.Count; i++)
        {
            var player = players[i];
            var name = Label(box, player.Nick, 15f, White, bold: true);
            var wide = WidthOf(name);
            var isLast = i == players.Count - 1;
            if (i > 0 && right - wide - (isLast ? 0f : more) < start)
            {
                name.Remove();
                Write(box, $"+{players.Count - i}", 15f, Muted, right - more, y, more, height, TextAlignmentOptions.MidlineRight).Tooltip(string.Join(", ", players.Skip(i).Select(p => p.Nick)));
                return;
            }
            Tmp(name).alignment = TextAlignmentOptions.MidlineLeft;
            name.Place(right - wide, y, wide, height).Clickable(() => _page.Open(Tab.Players, player));
            right -= wide + gap;
        }
    }

    // The maps

    private void MapsChanged()
    {
        DrawAuto();
        DrawMaps();
    }

    private void DrawMaps()
    {
        const float gap = 10f, whole = Right + RightWide;
        var into = Fresh(ref _maps, "TrainingMaps");
        _page.DrawMapsTitle(into, MapsTop, whole, withGain: true, MapsChanged);

        var (average, canChange) = (MapPractice.Average, MapPractice.CanChange);
        var maps = MapPractice.All.OrderBy(m => $"{m}", StringComparer.Ordinal).ToList();
        if (maps.Count == 0) return;
        var width = (whole - gap * (maps.Count - 1)) / maps.Count;
        // With fewer than five players nothing is handed to the game, so it goes on with what it has.
        var next = canChange ? TrainingAuto.NextMaps() : MapPractice.Practised.ToList();
        var ticked = canChange && TrainingAuto.MapsAreAuto && TrainingAuto.RuleForMaps == MapRule.Selected ? TrainingAuto.SelectedMaps : next;
        for (var i = 0; i < maps.Count; i++) DrawMap(into, maps[i], i * (width + gap), width, average, next.Contains(maps[i]), ticked.Contains(maps[i]), canChange);
    }

    private void DrawMap(Transform into, MapType map, float x, float width, double average, bool today, bool ticked, bool canChange)
    {
        const float top = MapsTop + 38f, picture = 152f, pad = 11f;
        var tile = Fill(into, Hex(0x0d1017, 0.5f), x, top, width, 302f).Rect;
        tile.name = $"MapTile {map}";
        var (inPool, isBan, level, isAuto) = (MapPractice.IsInPool(map), MapPractice.IsBan(map), MapPractice.LevelOf(map), TrainingAuto.MapsAreAuto);
        NativeUi.MapPicture(tile, map, today, width, picture);

        var y = picture;
        var left = pad;
        if (!isBan)
        {
            var tick = NativeUi.Tick(tile, ticked, _ => { _page.Change(() => TrainingAuto.ToggleMap(map)); MapsChanged(); }, 18f).Place(pad, y + 12f);
            if (!canChange) tick.Enabled = false;
            left += 26f;
        }
        var percent = Write(tile, T($"{level:0}%"), 22f, White, width - pad - 66f, y, 66f, 42f, TextAlignmentOptions.MidlineRight, bold: true);
        var state = isBan ? T("banned") : !isAuto ? (ticked ? T("practised") : "") : today ? T("today") : ticked ? T("waits") : TrainingAuto.RuleForMaps == MapRule.MyPicks && TrainingAuto.Rests(map) ? T("rests") : "";
        OneLine(tile, state, 14f, today && !isBan ? Ink : Off, left, y, width - pad - WidthOf(percent) - left - 4f, 42f, least: Least);

        y += 46f;
        var line = width - 2f * pad;
        Fill(tile, Hex(0x50555f), pad, y, line, 4f);
        Fill(tile, inPool ? Good : Hex(0x8a8f99), pad, y, line * Mathf.Clamp01((float)level / 100f), 4f);
        Fill(tile, White, pad + line * Mathf.Clamp01((float)average / 100f), y - 4f, 2f, 12f);

        y += 8f;
        var change = MapPractice.ChangePerDay(map, today);
        Fact(T("A day"), T($"{change:+0.00;-0.00;0.00}"), InkOfChange(change));
        var worth = MapPractice.WorthInMatch(map);
        Fact(T("Win chance"), inPool ? T($"{worth:+0.0;-0.0;0.0}%") : "-", !inPool ? Off : worth >= 0.05 ? Good : worth <= -0.05 ? Bad : Small);

        y += 6f;
        if (!inPool) { OneLine(tile, T("not in the pool"), 14f, Off, pad, y, line, 28f, least: Least); return; }
        var isFirst = MapPractice.FirstPick == map;
        var isPick = MapPractice.IsPick(map);
        var used = Choice(isFirst ? T("1st pick") : T("Pick"), $"Pick {map}", isPick || isFirst, false, pad, () => MapPractice.TogglePick(map));
        Choice(T("Ban"), $"Ban {map}", isBan, true, pad + used + 8f, () => MapPractice.ToggleBan(map));

        void Fact(string what, string value, Color ink)
        {
            var number = Write(tile, value, 14f, ink, width - pad - 60f, y, 60f, 28f, TextAlignmentOptions.MidlineRight);
            OneLine(tile, what, 14f, Ink, pad, y, line - WidthOf(number) - 4f, 28f, least: Least);
            y += 28f;
        }

        float Choice(string text, string name, bool isSet, bool bans, float at, Action click) =>
            DrawChoice(tile, text, name, isSet, bans, at, y + 3f, null, (line - 8f) * 0.62f, 22f, Least, canChange ? () => { click(); MapsChanged(); } : null);
    }
}
