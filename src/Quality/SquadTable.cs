using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;

namespace Quality;

/// <summary>The bench and the academy below the cards, or the whole club, with the chosen figures. A click on a title sorts each group.</summary>
internal sealed class SquadTable
{
    internal const float Wide = 951f, High = 336f;
    internal const int MostFigures = 4;

    private const float RowHigh = 32f, Pad = 12f;
    private const float NameLeft = 104f, RoleLeft = 184f, StatusLeft = 316f, MoodLeft = 466f, StarsLeft = 564f, FiguresLeft = 632f, End = 935f;

    private static readonly Color Dark = Hex(0x1b1e29), Light = Hex(0x212532), Olive = Hex(0x6a6021);

    private readonly SquadFacts _facts;
    private readonly IReadOnlyList<SquadFigure> _figures;
    private readonly List<(string Id, NativePart Mark)> _marks = new();

    /// <summary>Everything the table is made of.</summary>
    internal NativePart Part { get; }

    /// <param name="figures">The columns on the right, up to <see cref="MostFigures"/>.</param>
    /// <param name="whole">Whether the starters are in it too.</param>
    /// <param name="sorted">The figure the rows are in order of, or null for the game's own order.</param>
    /// <param name="sort">Gets the figure whose title was clicked.</param>
    internal SquadTable(Transform into, SquadFacts facts, IReadOnlyList<SquadFigure> figures, bool whole, (SquadFigure Figure, bool Down)? sorted, float x, float y,
        Action<SquadFigure> sort, Action<DataPlayer> pick)
    {
        (_facts, _figures) = (facts, figures);
        Part = Fill(into, Color.clear, x, y, Wide, High);
        Part.Rect.name = "SquadTable";
        var groups = new List<(string Name, List<DataPlayer> Players, DataTeam? Opens)> { (T("Bench"), Sorted(SquadGroup.Bench, sorted), null) };
        if (whole) groups.Insert(0, (T("Starters"), Sorted(SquadGroup.Starters, sorted), null));
        if (facts.Academy is { } academy) groups.Add((T("Academy"), Sorted(SquadGroup.Academy, sorted), academy));
        // The first head stays when the rows are scrolled, so that the titles can always be read.
        const float head = TableHead.High;
        TableHead.Draw(Part.Rect, 0f, Wide, groups[0].Name, Titles(sorted, sort));
        var needed = groups.Sum(g => head + Math.Max(1, g.Players.Count) * RowHigh) - head;
        var (rows, width) = ((Transform)Part.Rect, Wide);
        var at = head;
        if (needed > High - head)
        {
            rows = NativeUi.Scroll(Part.Rect, Wide, High - head, needed).Place(0f, head).Content;
            (at, width) = (0f, Wide - 20f); // The bar needs the rest.
        }
        for (var group = 0; group < groups.Count; group++)
        {
            var (name, players, opens) = groups[group];
            if (group > 0)
            {
                TableHead.Draw(rows, at, width, name, Array.Empty<TableTitle>(), opens == null ? null : () => GamePages.OpenTeam(opens));
                at += head;
            }
            if (players.Count == 0) OneLine(rows, T("Nobody"), 15f, SquadFacts.Grey, Pad, at, width - 2f * Pad, RowHigh, least: Least);
            for (var i = 0; i < players.Count; i++) DrawRow(rows, players[i], at + i * RowHigh, width, i % 2 == 1, pick);
            at += Math.Max(1, players.Count) * RowHigh;
        }
    }

    /// <summary>Only moves the light, so that nothing is drawn again.</summary>
    internal void Mark(IReadOnlyCollection<string> ids)
    {
        foreach (var (player, mark) in _marks) mark.Visible = ids.Contains(player);
    }

    /// <summary>What isn't known comes last, whichever way the rows go.</summary>
    private List<DataPlayer> Sorted(SquadGroup group, (SquadFigure Figure, bool Down)? sorted)
    {
        var players = _facts.In(group).Select(p => p.Player);
        if (sorted is not { } by) return players.ToList();
        double? Order(DataPlayer player) => _facts.Value(player, by.Figure).Order;
        var known = players.OrderBy(p => Order(p) == null);
        return (by.Down ? known.ThenByDescending(p => Order(p)) : known.ThenBy(p => Order(p))).ToList();
    }

    /// <summary>Where a figure stands. They share the right side of the table.</summary>
    private static (float X, float Width) PlaceOf(int figure, int count)
    {
        const float gap = 8f, all = End - FiguresLeft;
        return (FiguresLeft + figure * all / count + gap, all / count - gap);
    }

    /// <summary>The titles stand beside the name of the first group, and the others only have their name.</summary>
    private List<TableTitle> Titles((SquadFigure Figure, bool Down)? sorted, Action<SquadFigure> sort)
    {
        const float gap = 6f;
        var titles = new List<TableTitle>
        {
            new(T("Role"), RoleLeft, StatusLeft - RoleLeft - gap), new(T("Status"), StatusLeft, MoodLeft - StatusLeft - gap), new(T("Mood"), MoodLeft, StarsLeft - MoodLeft - gap),
            new(T("Skill"), StarsLeft, FiguresLeft - StarsLeft - gap),
        };
        for (var i = 0; i < _figures.Count; i++)
        {
            var (figure, (x, width)) = (_figures[i], PlaceOf(i, _figures.Count));
            titles.Add(new(SquadFacts.NameOf(figure), x, width, IsRight: true, () => sort(figure), sorted is { } by && by.Figure == figure ? by.Down : null)
            {
                Name = $"Title {figure}", HasTooltip = _figures.Count == MostFigures,
            });
        }
        return titles;
    }

    private void DrawRow(Transform into, DataPlayer player, float y, float width, bool isLight, Action<DataPlayer> pick)
    {
        var row = Fill(into, isLight ? Light : Dark, 0f, y, width, RowHigh);
        row.Rect.name = $"Row {player.Id}";
        LightUp(row.Clickable(() => pick(player)), Fill(row.Rect, Color.white, 0f, 0f, width, RowHigh));
        var mark = NativeUi.Fade(row.Rect, Olive).Place(0f, 0f, width, RowHigh);
        mark.Visible = false;
        _marks.Add((player.Id, mark));

        NativeUi.Face(row.Rect, player, RowHigh, RoleLeft - 20f).Place(14f, 0f); // A right-click also works on the name.
        if (!string.IsNullOrEmpty(player.Country)) NativeUi.Flag(row.Rect, player.Country).PlaceInMiddle(62f, 7f, 28f, 18f);
        Words(player.Nick ?? "", White, NameLeft, RoleLeft, bold: true);
        Words(string.Join(", ", SquadFacts.RolesOf(player)), SquadFacts.Grey, RoleLeft, StatusLeft);
        var (status, statusInk) = SquadFacts.StatusOf(player);
        var health = Words(status, statusInk, StatusLeft, MoodLeft);
        if (player.PhysicalStatus != null) Narrow(health).Clickable(() => SquadFacts.OpenStatus(player));
        var (mood, moodInk) = SquadFacts.MoodOf(player);
        var feeling = Words(mood, moodInk, MoodLeft, StarsLeft);
        if (player.MentalStatus != null) Narrow(feeling).Clickable(() => SquadFacts.OpenMood(player));
        SquadCards.DrawSkill(row.Rect, _facts, player, StarsLeft, 8f);
        for (var i = 0; i < _figures.Count; i++)
        {
            var ((x, room), value) = (PlaceOf(i, _figures.Count), _facts.Value(player, _figures[i]));
            OneLine(row.Rect, value.Text, 15f, value.Ink, x, 0f, room, RowHigh, TextAlignmentOptions.MidlineRight, least: Least);
        }

        // Only the letters open the history. Beside them, a click goes to the row.
        static NativeText Narrow(NativeText words)
        {
            var size = words.Rect.sizeDelta;
            words.Rect.sizeDelta = new Vector2(Mathf.Min(size.x, WidthOf(words)), size.y);
            return words;
        }
        NativeText Words(string text, Color ink, float x, float next, bool bold = false) => OneLine(row.Rect, text, 15f, ink, x, 0f, next - x - 6f, RowHigh, bold: bold, least: Least);
    }
}
