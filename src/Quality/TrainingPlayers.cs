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

/// <summary>
/// The tab Players of the Training page: the squad on the left, every skill of the player who is open in the middle, and their goal, the
/// suggested plan and what training brought on the right. A tick changes the plan at once, and only the parts it changes are drawn again.
/// </summary>
internal sealed class TrainingPlayers : ITrainingTab
{
    private const float SquadWide = 320f, SkillsLeft = 340f, SkillsWide = 710f, RowHeight = 47f;
    private const int MostRows = 12, RowsWithPages = 11, Weeks = 13;

    private readonly TrainingPage _page;
    private RectTransform _into = null!;
    private NativePart? _squad, _skills, _who, _goal, _plan, _brought, _auto;
    private readonly Dictionary<StaffRole, NativePart> _tables = new();
    private readonly List<(DataPlayer Player, NativeTable Table, int Row, RectTransform Line)> _rows = new();
    private readonly Dictionary<string, NativePart> _states = new(); // The part of a row that a tick can change.
    private (List<DataPlayer> Starters, List<DataPlayer> Bench, List<DataPlayer> Academy) _all;
    private DataPlayer? _player;
    private int _open; // The page of the squad, from 0.
    private int _suggested; // Which of a player's suggestions is shown.

    internal TrainingPlayers(TrainingPage page) => _page = page;

    private IEnumerable<DataPlayer> Everyone => _all.Starters.Concat(_all.Bench).Concat(_all.Academy);

    public string Count => Everyone.Count() is var count && count > 0 ? T(count, "1 player", $"{count} players") : "";

    public void Draw(RectTransform into)
    {
        _into = into;
        (_squad, _skills, _who, _goal, _plan, _brought, _auto) = (null, null, null, null, null, null, null);
        _tables.Clear();
        _all = Squad();
        var everyone = Everyone.ToList();
        _player = everyone.Find(p => p.Id == _page.Player) ?? everyone.FirstOrDefault();
        if (_player == null)
        {
            Write(into, T("You have no players yet."), 18f, Ink, 10f, 60f, Wide - 20f, 24f);
            return;
        }
        _page.Choose(_player);
        if (everyone.Count > MostRows) _open = everyone.IndexOf(_player) / RowsWithPages;
        DrawSquad();
        DrawAuto();
        DrawPlayer();
    }

    private RectTransform Fresh(ref NativePart? part, string name)
    {
        part?.Remove();
        part = Fill(_into, Color.clear, 0f, 0f, Right + RightWide, High);
        part.Rect.name = name;
        return part.Rect;
    }

    private void Choose(DataPlayer player)
    {
        if (player.Id == _player!.Id) return;
        (_player, _suggested) = (player, 0);
        _page.Choose(player);
        Mark();
        DrawPlayer();
    }

    private void DrawPlayer()
    {
        DrawSkills();
        DrawWho();
        DrawGoal();
        DrawPlan();
        DrawBrought();
    }

    // The squad

    private void DrawSquad()
    {
        var into = Fresh(ref _squad, "TrainingSquad");
        _rows.Clear();
        _states.Clear();
        var everyone = Everyone.ToList();
        var paged = everyone.Count > MostRows;
        var pages = paged ? (everyone.Count + RowsWithPages - 1) / RowsWithPages : 1;
        _open = Math.Clamp(_open, 0, pages - 1);
        var shown = (paged ? everyone.Skip(_open * RowsWithPages).Take(RowsWithPages) : everyone).Select(p => p.Id).ToHashSet();
        var y = Top;
        foreach (var (name, players) in new[] { (T("Starters"), _all.Starters), (T("Bench"), _all.Bench), (T("Academy"), _all.Academy) })
        {
            var here = players.Where(p => shown.Contains(p.Id)).ToList();
            if (here.Count == 0) continue;
            var first = y == Top;
            var grid = new RowTable(into, 0f, y, SquadWide, first ? 36f : 32f, RowHeight, here.Count, (name, 178f, false), (first ? T("Skills") : "", 78f, true), (first ? T("Tips") : "", 44f, true));
            foreach (var player in here)
            {
                var row = grid.Table.EmptyRow(() => Choose(player));
                row.name = $"Squad {player.Id}";
                NativeUi.Face(row, player, 40f, 170f).Place(3f, RowHeight - 41f);
                _rows.Add((player, grid.Table, grid.Table.Rows.Count - 1, row));
                DrawState(player, row);
            }
            y += (first ? 36f : 32f) + here.Count * RowHeight;
        }
        if (paged)
        {
            SmallButton(into, "<", () => Turn(-1), ButtonColor.Grey, 90f, y + 4f, width: 36f).Enabled = _open > 0;
            Write(into, T($"{_open + 1} of {pages}"), 15f, Ink, 130f, y + 4f, 60f, 30f, TextAlignmentOptions.Midline);
            SmallButton(into, ">", () => Turn(1), ButtonColor.Grey, 194f, y + 4f, width: 36f).Enabled = _open < pages - 1;
        }
        Mark();
    }

    private void Turn(int by)
    {
        _open += by;
        DrawSquad();
    }

    private void Mark()
    {
        foreach (var table in _rows.Select(r => r.Table).Distinct()) table.Marked = null;
        foreach (var row in _rows.Where(r => r.Player.Id == _player!.Id)) row.Table.Marked = row.Row;
    }

    /// <summary>The name with the lock, how the skills are doing, and how many recommendations there are.</summary>
    private void DrawState(DataPlayer player, RectTransform row)
    {
        if (_states.TryGetValue(player.Id, out var old)) old.Remove();
        var part = _states[player.Id] = Fill(row, Color.clear, 0f, 0f, SquadWide, RowHeight);
        part.Rect.name = "State";
        const float x = 50f, name = 134f, state = 188f, tips = 266f;
        var isLocked = TrainingAdvice.IsLocked(player);
        TrainingOverview.Who(part.Rect, player.Nick, RoleOf(player), x, isLocked ? name - 22f : name, RowHeight);
        if (isLocked)
        {
            var words = Label(part.Rect, player.Nick, 16f, Color.clear);
            var wide = Mathf.Min(name - 22f, WidthOf(words));
            words.Remove();
            NativeUi.Lock(part.Rect).Place(x + wide + 7f, 6f);
        }
        var (text, ink) = StateOf(player);
        OneLine(part.Rect, text, 16f, ink, state, 0f, 78f, RowHeight, TextAlignmentOptions.Midline, least: Least);
        var count = _page.Recommended.Count(a => a.CanApply && a.Player?.Id == player.Id);
        if (count > 0) Write(part.Rect, $"{count}", 16f, Hex(0xbf942c), tips, 0f, 44f, RowHeight, TextAlignmentOptions.Midline);
    }

    private static (string Text, Color Ink) StateOf(DataPlayer player) => Training.AbsenceOf(player) is { } absence
        ? (absence.Reason switch { AbsenceReason.Injured => T("injured"), AbsenceReason.Sick => T("ill"), AbsenceReason.Morale => T("low morale"), _ => T("away") }, Bad)
        : TrainingAdvice.TrendOf(player) switch { Trend.Growing => (T("growing"), Good), Trend.Falling => (T("declining"), Bad), _ => (T("holding"), Ink) };

    private void DrawStates(params DataPlayer[] players)
    {
        foreach (var (player, _, _, line) in _rows.ToList())
            if (players.Length == 0 || players.Any(p => p.Id == player.Id)) DrawState(player, line);
    }

    // Automatic training, the same settings as on the Overview

    private void DrawAuto()
    {
        const float title = 732f, top = 770f, row = 40f, rule = 142f, tick = 44f;
        var into = Fresh(ref _auto, "TrainingAutoSmall");
        Title(into, T("Automatic training"), 0f, title, SquadWide);
        var box = NativeUi.Panel(into).Place(0f, top, SquadWide, 4f * row).Rect;
        var y = 0f;
        foreach (var auto in TrainingAuto.Trainers)
            Row($"Auto {auto.Role}", NameOf(auto.Role), auto.On.Value, NameOf(auto.Rule.Value), TrainerRules, (int)auto.Rule.Value, DataStaffs.GetMyStaffByRole(auto.Role) != null,
                on => _page.Once(() => { _page.SetOn(auto, on); Changed(); }, DrawAuto), to => { _page.SetRule(auto, to); Changed(); }, EffectOf(auto.Rule.Value));
        Row("Auto Maps", T("Maps"), TrainingAuto.MapsAreAuto, NameOf(TrainingAuto.RuleForMaps), MapRules, (int)TrainingAuto.RuleForMaps, MapPractice.CanChange,
            on => { _page.SetMaps(on); DrawAuto(); }, to => { _page.SetMaps(to); DrawAuto(); });

        void Row(string name, string what, bool on, string how, IReadOnlyList<string> rules, int now, bool canChange, Action<bool> set, Action<int> pick, string tip = "")
        {
            var line = Fill(box, y % (2f * row) < 1f ? Dim : Color.clear, 1f, y, SquadWide - 2f, row);
            line.Rect.name = name;
            NativePart box1 = NativeUi.Tick(line.Rect, on, set, TickSide).Place((tick - TickSide) / 2f, (row - TickSide) / 2f);
            OneLine(line.Rect, what, 16f, Ink, tick, 0f, SquadWide - tick - rule - 4f, row, least: Least);
            const float x = SquadWide - rule - 2f;
            OneLine(line.Rect, on ? how : T("Off"), 16f, on ? Good : Off, x, 0f, rule - 8f, row, TextAlignmentOptions.Midline, least: Least);
            y += row;
            if (!canChange) { box1.Enabled = false; return; }
            // The game's own list opens on a click on the words. Its box would be too much in this small place, so it can't be seen.
            var list = SmallList(line.Rect, rules, now, pick, x, 4f, rule - 6f, row - 8f);
            list.Rect.name = "Rule";
            if (tip != "") list.Tooltip(tip);
            var opened = list.Rect.GetComponent<TMP_Dropdown>() is { } box2 && box2 != null ? box2.template : null; // This is what the player sees after the click.
            foreach (var graphic in list.Rect.GetComponentsInChildren<Graphic>(true))
                if (opened == null || !graphic.transform.IsChildOf(opened)) graphic.color = Color.clear;
        }

        void Changed()
        {
            DrawAuto();
            DrawStates();
            DrawPlan();
        }
    }

    // All skills

    private void DrawSkills()
    {
        var into = Fresh(ref _skills, "TrainingSkills");
        _tables.Clear();
        foreach (var role in Training.Roles) DrawTable(role);
        OneLine(into, T("Change in a month without days off, after decay. Ticks count from tomorrow."), 14f, Muted, SkillsLeft + 10f, 940f, SkillsWide - 20f, 26f, least: Least);
    }

    private void DrawTable(StaffRole role)
    {
        const float head = 42f, row = 38f, gap = 17f;
        var player = _player!;
        var y = Top + Training.Roles.TakeWhile(r => r != role).Sum(r => head + Training.SkillsFor(r).Count * row + gap);
        if (_tables.TryGetValue(role, out var old)) old.Remove();
        var part = _tables[role] = Fill(_skills!.Rect, Color.clear, SkillsLeft, y, SkillsWide, head + Training.SkillsFor(role).Count * row);
        part.Rect.name = $"Skills {role}";

        var skills = Training.SkillsFor(role);
        var trainer = DataStaffs.GetMyStaffByRole(role);
        var plan = trainer == null ? new List<AttributeType>() : Training.PlanFor(player, trainer).ToList();
        var grid = new RowTable(part.Rect, 0f, 0f, SkillsWide, head, row, skills.Count, ("", 42f, true), ("", 0f, false), (T("Value"), 92f, true), (T("For the role"), 126f, true), (T("A month"), 100f, true),
            (trainer == null ? "" : T("If ticked"), 128f, true));

        // The title of the first two columns, with the trainer below it.
        var room = 10f + grid.Width(0) + grid.Width(1) - 18f;
        var absence = trainer == null ? null : Training.AbsenceOf(trainer);
        var title = $"<b><color=#ffa62b>{KindOf(role).ToUpperInvariant()}</color></b>" + (trainer == null ? "" : $" <color=#dcdfe4>{T($"{plan.Count} of {Training.PlanSize}")}</color>");
        OneLine(part.Rect, title, 15f, White, 14f, 0f, room, 24f, least: Least).Rect.name = "Kind";
        var who = trainer == null ? T("nobody, trains alone at half speed") : absence == null ? FullName(trainer) : absence.Until is { } until ? T($"{FullName(trainer)}, away until {until:d MMM}") : T($"{FullName(trainer)}, away");
        var below = OneLine(part.Rect, who, 14f, absence != null ? Bad : Small, 14f, 19f, trainer == null ? room - 100f : room, 22f, least: Least);
        below.Rect.name = "Trainer";
        if (trainer == null) SmallButton(part.Rect, T("Search"), () => GamePages.FindStaff(role), ButtonColor.Cyan, room - 84f, 7f, 28f, width: 90f);
        else below.Clickable(() => GamePages.OpenStaff(trainer));

        var share = SharesOf(player);
        foreach (var skill in skills)
        {
            var ticked = plan.Contains(skill);
            var line = grid.Table.EmptyRow(trainer == null ? null : () => Toggle(role, skill));
            line.name = $"Skill {skill}";
            if (ticked) NativeUi.SkillMark(line).Place(0f, 0f, 240f, row - 1f);
            if (trainer != null) NativeUi.Tick(line, ticked, _ => Toggle(role, skill), TickSide).Place(grid.X(0) + 7f, (row - TickSide) / 2f);
            var rank = RatingEngine.GetAttributeRank(player, skill);
            var isKey = rank <= RatingEngine.KeyAttributeRank;
            var left = trainer == null ? 14f : grid.X(1);
            OneLine(line, NameOf(skill), 16f, isKey ? Orange : rank <= RatingEngine.NotableAttributeRank ? Some : Hex(0xe6e8ec), left, 0f, grid.X(1) + grid.Width(1) - left - 6f, row, bold: isKey, least: Least);
            var now = Training.Forecast(player, skill, plan);
            OneLine(line, T($"{now.Value:0.00}"), 16f, InkOf(now.Value), grid.X(2), 0f, grid.Width(2), row, TextAlignmentOptions.Midline);
            Bar(line, share(skill), grid.X(3) + grid.Width(3) / 2f, 0f, row);
            Month(line, now.PerMonth, grid.X(4), 0f, grid.Width(4), row);
            // With three ticks already, this is what it would bring in place of one of them.
            if (trainer != null && !ticked) Month(line, Training.Forecast(player, skill, plan.Take(Training.PlanSize - 1).Append(skill).ToList()).PerMonth, grid.X(5), 0f, grid.Width(5), row, plain: true);
        }
    }

    /// <summary>A click on a skill or its tick box. It is saved at once.</summary>
    private void Toggle(StaffRole role, AttributeType skill)
    {
        if (DataStaffs.GetMyStaffByRole(role) is not { } trainer) return;
        var player = _player!;
        var plan = Training.PlanFor(player, trainer).ToList();
        if (!plan.Remove(skill))
        {
            if (plan.Count >= Training.PlanSize)
            {
                DrawTable(role); // The box shows a tick by now.
                if (_tables[role].Rect.Find("Trainer") is { } line && line != null && line.GetComponent<TMP_Text>() is { } words)
                    (words.text, words.color) = (T($"{Training.PlanSize} of {Training.PlanSize}, untick one first"), Orange);
                return;
            }
            plan.Add(skill);
        }
        Training.SetPlan(player, trainer, plan);
        PlanChanged(role);
    }

    /// <summary>Draws what depends on the plan of this player and trainer.</summary>
    private void PlanChanged(StaffRole role)
    {
        _page.Forget(_player!);
        DrawTable(role);
        DrawStates(_player!);
        DrawPlan();
    }

    // Who it is

    private void DrawWho()
    {
        var into = Fresh(ref _who, "TrainingWho");
        var player = _player!;
        var state = Training.AbsenceOf(player) is { Reason: not AbsenceReason.Morale } absence ? $"{About(absence)}, {MoodOf(player)}" : T($"Active, {MoodOf(player)}");
        TrainingPage.DrawWho(into, player, RoleOf(player), state, InWords ? PlaceOf(player) : RoomOf(player), T("More info"), () => GamePages.OpenPlayer(player));
    }

    private static string MoodOf(DataPlayer player) => player.MentalStatus?.CurrentStatus switch
    {
        MentalStatusType.Crushed => T("crushed"), MentalStatusType.Burnout => T("burnt out"), MentalStatusType.Irritated => T("irritated"), MentalStatusType.Depressed => T("depressed"),
        MentalStatusType.Nervous => T("nervous"), MentalStatusType.Focused => T("focused"), MentalStatusType.Happy => T("happy"), MentalStatusType.Motivated => T("motivated"),
        MentalStatusType.Charged => T("charged"), _ => T("calm"),
    };

    private string PlaceOf(DataPlayer player) => _all.Starters.Any(p => p.Id == player.Id) ? T("Starting five") : _all.Bench.Any(p => p.Id == player.Id) ? T("Bench") : T("Academy");

    /// <summary>Only with exact numbers, because the game keeps this secret.</summary>
    private static string RoomOf(DataPlayer player) => TrainingEventEngine.GetCeilingHeadroom(player) switch { <= 0f => T("Fully grown"), < 1f => T("A little room to grow"), _ => T("Much room to grow") };

    // The goal and the lock

    private void DrawGoal()
    {
        const float title = 224f, top = 262f, height = 84f, line = 42f, pad = 14f, gap = 20f;
        var into = Fresh(ref _goal, "TrainingGoal");
        var player = _player!;
        Title(into, T("Goal"), Right, title, RightWide);
        var box = NativeUi.Panel(into).Place(Right, top, RightWide, height).Rect;
        var now = TrainingAdvice.GoalOf(player);
        var goals = Enum.GetValues<TrainingGoal>().Select(g => (Goal: g, Words: Label(box, NameOf(g).ToUpperInvariant(), 15f, g == now ? Good : Hex(0x8d939d), bold: true))).ToList();
        const float room = RightWide - 2f * pad - 3f * gap;
        if (goals.Sum(g => WidthOf(g.Words)) is var wanted && wanted > room)
            foreach (var (_, words) in goals) Tmp(words).fontSize = Mathf.Max(Least, Mathf.Floor(15f * room / wanted));
        var x = pad;
        var each = Mathf.Min(1f, (RightWide - 2f * pad - 3f * 10f) / goals.Sum(g => WidthOf(g.Words)));
        var between = each < 1f ? 10f : Mathf.Min(gap, (RightWide - 2f * pad - goals.Sum(g => WidthOf(g.Words))) / 3f);
        foreach (var (goal, words) in goals)
        {
            var width = WidthOf(words) * each;
            var text = Tmp(words);
            (text.alignment, text.textWrappingMode, text.overflowMode) = (TextAlignmentOptions.MidlineLeft, TextWrappingModes.NoWrap, TextOverflowModes.Ellipsis);
            words.Place(x, 0f, width, line);
            words.Rect.name = $"Goal {goal}";
            words.Tooltip(MeaningOf(goal)).Clickable(() => SetGoal(goal));
            x += width + between;
        }

        Fill(box, new Color(1f, 1f, 1f, 0.09f), pad, line, RightWide - 2f * pad, 1f);
        var isLocked = TrainingAdvice.IsLocked(player);
        NativeUi.Tick(box, isLocked, v => SetLocked(v), TickSide).Place(pad, line + (line - TickSide) / 2f).Rect.name = "Lock player";
        OneLine(box, T("Lock: automatic training leaves this player alone"), 16f, Ink, pad + 34f, line, RightWide - 2f * pad - 34f, line, least: Least).Clickable(() => SetLocked(!TrainingAdvice.IsLocked(player)));
    }

    private static string MeaningOf(TrainingGoal goal) => goal switch
    {
        TrainingGoal.AllRound => T("The skills that count for a player without a role."),
        TrainingGoal.LongCareer => T("Endurance and Productivity first, and then the role."),
        TrainingGoal.Hold => T("Loses as little as possible of what counts for the role."),
        _ => T("The skills whose training adds most to the rating in this role."),
    };

    private void SetGoal(TrainingGoal goal)
    {
        TrainingAdvice.SetGoal(_player!, goal);
        _suggested = 0;
        _page.Forget(_player!);
        DrawGoal();
        DrawStates(_player!);
        DrawPlan();
    }

    private void SetLocked(bool locked)
    {
        TrainingAdvice.SetLocked(_player!, locked);
        DrawGoal();
        DrawStates(_player!);
    }

    // The suggested plan

    private void DrawPlan()
    {
        const float title = 346f, top = 394f, height = 210f, head = 34f, row = 40f, take = 60f, rest = 36f, pad = 14f;
        var into = Fresh(ref _plan, "TrainingPlan");
        var player = _player!;
        var all = _page.Recommended.Where(a => a.CanApply && a.Player?.Id == player.Id).ToList();
        Title(into, T("Suggested plan"), Right, title + 5f, RightWide, all.Count > 0 ? T(all.Count, "1 change", $"{all.Count} changes") : "");
        var box = NativeUi.Panel(into).Place(Right, top, RightWide, height).Rect;
        if (all.Count == 0)
        {
            var away = _page.Recommended.Find(a => a.Absence != null && a.Player?.Id == player.Id);
            var words = away != null ? Sentence(away) : Training.AbsenceOf(player) is { } absence ? T($"{About(absence)}: every plan rests.") : TrainingAdvice.WhyNothing(player);
            OnlyRow(box, words);
            return;
        }

        _suggested = Math.Clamp(_suggested, 0, all.Count - 1);
        var advice = all[_suggested];
        var role = advice.Trainer!.Value;
        DrawSwap(box, KindOf(role), advice, RightWide, head, 2f * row, row);
        const float y = head + 2f * row;
        var apply = SmallButton(box, T("Apply"), () => Apply(advice), ButtonColor.Cyan, 0f, y + (take - 30f) / 2f);
        apply.Rect.name = "Apply";
        var wide = apply.Rect.sizeDelta.x - (apply.IsNative ? 16f : 0f);
        apply.Place(RightWide - pad - wide, y + (take - 30f) / 2f, wide, 30f);
        Lines(box, Sentence(advice, isOpen: true), 16f, Ink, pad, y + 2f, RightWide - 2f * pad - wide - 16f, take - 4f);

        Fill(box, new Color(1f, 1f, 1f, 0.09f), pad, y + take, RightWide - 2f * pad, 1f);
        if (all.Count > 1)
        {
            var next = all[(_suggested + 1) % all.Count];
            var link = OneLine(box, T($"Show the {InSentence(next.Trainer!.Value)} plan"), 15f, LinkBlue, pad, y + take, RightWide - 2f * pad, rest, least: Least);
            AsLink(link, () => { _suggested = (_suggested + 1) % all.Count; DrawPlan(); });
            return;
        }
        // A plan whose recommendation was waved away isn't called right.
        var others = TrainingAdvice.Working().Where(t => t.Role != role && !TrainingAdvice.IsWaved(player, t.Staff, t.Role)).Select(t => InSentence(t.Role)).ToList();
        if (others.Count == 0) return;
        var right = others.Count == 1 ? T($"{others[0]} plan is right as it is.") : T($"{others[0]} and {others[1]} plans are right as they are.");
        OneLine(box, char.ToUpper(right[0]) + right[1..], 15f, Muted, pad, y + take, RightWide - 2f * pad, rest, least: Least);
    }

    private void Apply(Advice advice) => _page.Once(() =>
    {
        if (TrainingAdvice.Apply(advice)) PlanChanged(advice.Trainer!.Value);
    });

    // What training brought

    private void DrawBrought()
    {
        const float title = 604f, top = 652f, height = 278f, head = 34f, row = 40f, pad = 14f, each = 110f, name = RightWide - 3f * each;
        const int most = 6;
        var into = Fresh(ref _brought, "TrainingBrought");
        var player = _player!;
        var start = TrainingRecord.Start(player, Weeks);
        var isNew = start is not { } known || known.Day >= Home.Today.Date;
        Title(into, T("What training brought"), Right, title + 5f, RightWide, isNew ? "" : T($"since {start!.Value.Day:d MMM yyyy}"));
        var box = NativeUi.Panel(into).Place(Right, top, RightWide, height).Rect;
        if (isNew)
        {
            OnlyRow(box, T("Recorded from today. The first changes show up in a few days."));
            return;
        }
        DrawTitles(box, head, (T("Skill"), pad, name - pad, false), (T("Then"), name, each, true), (T("Today"), name + each, each, true), (T("Change"), name + 2f * each, each, true));
        var rows = start!.Value.Skills.Select(s => (Skill: s.Key, Then: s.Value, Now: (double)player.Attributes.GetValue(s.Key)))
            .OrderByDescending(s => Math.Abs(s.Now - s.Then)).Take(most).OrderByDescending(s => s.Now - s.Then).ToList();
        for (var i = 0; i < rows.Count; i++)
        {
            var ((skill, then, now), y) = (rows[i], head + i * row);
            if (i % 2 == 0) Fill(box, Dim, 1f, y, RightWide - 2f, row);
            OneLine(box, NameOf(skill), 16f, Ink, pad, y, name - pad, row, least: Least);
            OneLine(box, T($"{then:0.00}"), 16f, Ink, name, y, each, row, TextAlignmentOptions.Midline);
            OneLine(box, T($"{now:0.00}"), 16f, Ink, name + each, y, each, row, TextAlignmentOptions.Midline);
            var change = now - then;
            OneLine(box, T($"{change:+0.00;-0.00;0.00}"), 16f, InkOfChange(change), name + 2f * each, y, each, row, TextAlignmentOptions.Midline);
        }
    }
}
