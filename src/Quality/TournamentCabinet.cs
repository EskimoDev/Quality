using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;

namespace Quality;

/// <summary>The tab Winners of the Tournaments page: a trophy on a shelf for each big tournament, ours lit and the others dark, and who won the picked one.</summary>
internal sealed class TournamentCabinet
{
    private const float Top = 48f, Wide = 951f, High = 805f, SideLeft = 1000f, SideWide = TournamentStage.Wide - SideLeft;
    private static readonly Color Row = Hex(0x1b1e29), OtherRow = Hex(0x212532), Dim = Hex(0xb4b8c3), Mark = Hex(0x6a6021);
    private const float Unlit = 0.16f; // In linear light, so it looks like less than half.

    private sealed record Cup(YearEvent Event, TournamentChampion? Last, bool IsOurs);

    private readonly Dictionary<string, NativePart> _marks = new(); // Behind the names, by tournament. Only the picked one shows.
    private Transform? _box;
    private TournamentFacts? _facts;
    private NativePart? _side;
    private Action? _onPick;
    private List<Cup> _cups = new();
    private string? _picked; // A name, as the winners of all years go by it.
    private bool _isSecond; // Tier 2 is shown.

    /// <summary>The tournament the buttons belong to.</summary>
    internal YearEvent? Picked => _cups.Find(c => c.Event.Name == _picked)?.Event;

    /// <param name="onPick">Runs after another one was picked.</param>
    /// <param name="refresh">Draws the whole page again.</param>
    internal void Draw(Transform box, TournamentFacts facts, Action onPick, Action refresh)
    {
        (_box, _facts, _onPick, _side) = (box, facts, onPick, null);
        _marks.Clear();
        _cups = facts.Events.Where(e => IsShown(e.Tier)).GroupBy(e => e.Name).Select(g => g.LastOrDefault(e => e.IsOver) ?? g.First()).Select(e =>
        {
            var last = facts.LastChampion(e);
            return new Cup(e, last, last?.Team != null && last.Team.Id == facts.Main?.Id);
        }).ToList();
        if (Picked == null) _picked = (_cups.Find(c => c.IsOurs) ?? _cups.FirstOrDefault())?.Event.Name;

        const float list = 200f;
        TrainingPage.SmallList(box, new[] { T("Majors and tier 1"), T("Tier 2") }, _isSecond ? 1 : 0, to =>
        {
            _isSecond = to == 1;
            refresh();
        }, Wide - list, 2f, list, 30f);
        if (_cups.Count == 0)
        {
            OneLine(box, T("No such tournaments this year."), 18f, SquadFacts.Light, 0f, 80f, Wide, 30f, least: Least);
            return;
        }
        var ours = _cups.Count(c => c.IsOurs);
        OneLine(box, T($"{ours} of {_cups.Count} are ours"), 15f, ours > 0 ? TournamentStage.Ours : SquadFacts.Grey, Wide - list - 220f, 0f, 200f, 34f, TextAlignmentOptions.MidlineRight, least: Least);
        DrawShelves(box);
        DrawSide();
    }

    private bool IsShown(TournamentType tier) => _isSecond ? tier == TournamentType.T2 : tier is TournamentType.Major or TournamentType.T1;

    // The shelves

    private void DrawShelves(Transform box)
    {
        var shelves = new List<(Cup[] Cups, bool IsMajor, int Places)>();
        foreach (var tier in _cups.GroupBy(c => c.Event.Tier == TournamentType.Major).OrderByDescending(g => g.Key))
        {
            var places = tier.Key ? Mathf.Clamp(tier.Count(), 2, 3) : 5;
            shelves.AddRange(tier.Chunk(places).Select(cups => (cups, tier.Key, places)));
        }
        var need = shelves.Sum(s => HighOf(s.IsMajor));
        Transform into = need > High ? ScrollWithHandle(box, Wide, High, need).Place(0f, Top).Content : Fill(box, Color.clear, 0f, Top, Wide, High).Rect;
        var y = 0f;
        foreach (var (cups, isMajor, places) in shelves)
        {
            var high = HighOf(isMajor);
            var shelf = Fill(into, Color.clear, 0f, y, Wide, high).Rect;
            DrawArt(shelf, isMajor ? "career-step-major.jpg" : _isSecond ? "career-step-tier2.jpg" : "career-step-tier1.jpg", Wide, high);
            Fill(shelf, TournamentStage.Shade(0.62f), 0f, 0f, Wide, high);
            var board = isMajor ? 213f : 143f;
            for (var i = 0; i < cups.Length; i++) DrawCup(shelf, cups[i], i * Wide / places, Wide / places, high, board, isMajor);
            Fill(shelf, new Color(1f, 1f, 1f, 0.2f), 0f, board, Wide, 2f);
            Fill(shelf, new Color(0f, 0f, 0f, 0.45f), 0f, board + 2f, Wide, 5f);
            y += high;
        }

        static float HighOf(bool isMajor) => isMajor ? 289f : 258f;
    }

    private void DrawCup(Transform shelf, Cup cup, float x, float width, float high, float board, bool isMajor)
    {
        var place = Fill(shelf, Color.clear, x, 0f, width, high).Clickable(() => Pick(cup.Event)); // First, so that the whole place catches the mouse.
        var on = place.Rect;
        on.name = $"Cup {cup.Event.Id}";
        LightUp(place, Fill(on, Color.white, 0f, 0f, width, high));
        var mark = Fill(on, Color.clear, 0f, board + 7f, width, high - board - 7f);
        NativeUi.Fade(mark.Rect, Mark, solidLeft: false).Place(0f, 0f, width / 2f, high - board - 7f);
        NativeUi.Fade(mark.Rect, Mark).Place(width / 2f, 0f, width / 2f, high - board - 7f);
        mark.Visible = cup.Event.Name == _picked;
        _marks[cup.Event.Name] = mark;

        var (logo, trophy, gap) = isMajor ? (150f, 150f, 20f) : (76f, 88f, 6f);
        var tall = trophy * 1.25f; // As the picture.
        var left = (width - logo - gap - trophy) / 2f;
        var stand = Fill(on, Color.clear, 0f, 0f, width, board).Rect;
        TournamentStage.DrawLogo(stand, cup.Event, left, board - (tall + logo) / 2f, logo, logo);
        DrawTrophy(stand, new Honour(TournamentPosters.CupOf(cup.Event.Tier) ?? HonourKind.Tier2, 0, 1, "", isMajor ? cup.Event.LogoKey : ""), left + logo + gap, board - tall + 2f, trophy, tall);
        if (!cup.IsOurs) stand.gameObject.AddComponent<CanvasGroup>().alpha = Unlit;

        const float pad = 8f, club = 22f;
        var y = board + 14f;
        var name = Label(on, cup.Event.Name, isMajor ? 19f : 15f, cup.IsOurs ? White : Dim, bold: true);
        Tmp(name).alignment = TextAlignmentOptions.Top;
        var nameHigh = Shrink(name, width - 2f * pad, isMajor ? 28f : 42f);
        name.Place(pad, y, width - 2f * pad, nameHigh);
        y += nameHigh + 4f;
        if (cup.Last is not { Team: { } team } last)
        {
            OneLine(on, T("No champion yet"), 14f, SquadFacts.Grey, pad, y, width - 2f * pad, 26f, TextAlignmentOptions.Midline, least: Least);
            return;
        }
        var room = width - 2f * pad - club - 6f;
        var words = OneLine(on, T($"{TournamentStage.ShortOf(team)}, {last.Year}"), 15f, cup.IsOurs ? TournamentStage.Ours : Dim, 0f, y, room, 26f, bold: cup.IsOurs, least: Least);
        var wide = Mathf.Min(room, WidthOf(words));
        var from = (width - wide - club - 6f) / 2f;
        NativeUi.Logo(on, team).PlaceInMiddle(from, y + 2f, club, club);
        words.Place(from + club + 6f, y, wide, 26f);
    }

    private void Pick(YearEvent picked)
    {
        if (_picked == picked.Name) return;
        _picked = picked.Name;
        foreach (var (name, mark) in _marks) mark.Visible = name == _picked;
        DrawSide();
        _onPick?.Invoke();
    }

    // The picked one

    /// <summary>Draws the panel at the right, again once the MVPs are known.</summary>
    internal void DrawSide()
    {
        _side?.Remove();
        _side = null;
        if (_box == null || _facts is not { } facts || Picked is not { } picked) return;
        _side = Fill(_box, Color.clear, SideLeft, 0f, SideWide, Top + High);
        var into = _side.Rect;
        into.name = "TournamentWinners";
        OneLine(into, picked.Name, 20f, White, 0f, 0f, SideWide, 34f, bold: true, least: 15f);
        TournamentStage.DrawChampion(Fill(into, Color.clear, 0f, Top, SideWide, TournamentStage.High).Rect, facts, picked, 0f, SideWide);
        DrawYears(into, facts, picked, Top + TournamentStage.High);

        const float line = 42f;
        var y = Top + TournamentStage.High + 3f * YearHigh;
        Fill(into, OtherRow, 0f, y, SideWide, line);
        OneLine(into, picked.IsOver ? T("Held this year") : _cups.Exists(c => c.Event == picked && c.IsOurs) ? T("We defend it") : T("This year"), 15f, SquadFacts.Light, 24f, y, 170f, line, least: Least);
        OneLine(into, TournamentStage.DatesAndPlace(picked), 15f, White, 200f, y, SideWide - 224f, line, TextAlignmentOptions.MidlineRight, bold: true, least: Least);
        DrawNext(into, facts, y + line);
    }

    private const float YearHigh = 62f;

    private static void DrawYears(Transform side, TournamentFacts facts, YearEvent picked, float top)
    {
        const float high = 3f * YearHigh;
        var champions = facts.ChampionsOf(picked.Name);
        var need = champions.Count * YearHigh;
        Fill(side, Row, 0f, top, SideWide, high);
        if (champions.Count == 0)
        {
            OneLine(side, T("Nobody has won it in this career yet."), 15f, SquadFacts.Light, 24f, top, SideWide - 48f, YearHigh, least: Least);
            return;
        }
        Transform into = need > high ? ScrollWithHandle(side, SideWide, high, need).Place(0f, top).Content : Fill(side, Color.clear, 0f, top, SideWide, high).Rect;
        for (var i = 0; i < champions.Count; i++)
        {
            var (champion, y) = (champions[i], i * YearHigh);
            if (i % 2 == 1) Fill(into, OtherRow, 0f, y, SideWide, YearHigh);
            OneLine(into, $"{champion.Year}", 15f, White, 24f, y, 60f, YearHigh, bold: true, least: Least);
            if (champion.Team is { } team)
            {
                NativeUi.Logo(into, team, open: true).PlaceInMiddle(92f, y + 11f, 40f, 40f);
                OneLine(into, team.Name, 16f, team.Id == facts.Main?.Id ? TournamentStage.Ours : White, 148f, y, 220f, YearHigh, bold: true, least: Least).Clickable(() => GamePages.OpenTeam(team));
            }
            if (champion.Mvp is { } mvp) OneLine(into, T($"MVP {mvp.Nick}"), 15f, White, 384f, y, SideWide - 408f, YearHigh, least: Least).Clickable(() => GamePages.OpenPlayer(mvp));
            else if (!TournamentFacts.HasMvps) OneLine(into, T("Loading"), 15f, SquadFacts.Grey, 384f, y, SideWide - 408f, YearHigh, least: Least);
        }
    }

    /// <summary>The next three that our main team can still win and doesn't hold.</summary>
    private void DrawNext(Transform into, TournamentFacts facts, float y)
    {
        const float head = 34f, each = 71f;
        Fill(into, Hex(0x222b38), 0f, y, SideWide, head);
        OneLine(into, T("Next ones to win"), 15f, White, 24f, y, SideWide - 48f, head, bold: true, least: Least);
        y += head;
        var next = facts.Events.Where(e => IsShown(e.Tier) && (IsIn(e) || e is { MainCan: true, State: TournamentState.Upcoming or TournamentState.Registration })
            && !_cups.Exists(c => c.IsOurs && c.Event.Name == e.Name)).OrderBy(e => e.End).Take(3).ToList();
        Fill(into, Row, 0f, y, SideWide, 3f * each);
        if (next.Count == 0) OneLine(into, T("None left this year."), 15f, SquadFacts.Light, 24f, y, SideWide - 48f, each, least: Least);
        for (var i = 0; i < next.Count; i++)
        {
            var one = next[i];
            var row = Fill(into, i % 2 == 0 ? Row : OtherRow, 0f, y + i * each, SideWide, each).Clickable(() => Pick(one));
            LightUp(row, Fill(row.Rect, Color.white, 0f, 0f, SideWide, each));
            TournamentStage.DrawLogo(row.Rect, one, 24f, 8f, 56f, 55f);
            OneLine(row.Rect, one.Name, 16f, White, 100f, 12f, SideWide - 190f, 24f, bold: true, least: Least);
            OneLine(row.Rect, IsIn(one) ? T($"Final on {one.End:d MMMM}, we play") : one.State == TournamentState.Registration ? T($"Final on {one.End:d MMMM}, registration is open")
                : T($"Final on {one.End:d MMMM}, opens {one.Opens:d MMMM}"), 15f, IsIn(one) ? SquadFacts.Orange : SquadFacts.Light, 100f, 36f, SideWide - 190f, 22f, least: Least);
            if (TournamentPosters.CupOf(one.Tier) is { } cup)
                DrawTrophy(row.Rect, new Honour(cup, 0, 1, "", ""), SideWide - 70f, 8f, 44f, 55f).Rect.gameObject.AddComponent<CanvasGroup>().alpha = Unlit;
        }

        bool IsIn(YearEvent e) => e.IsOurs && e.Team?.Id == facts.Main?.Id;
    }
}
