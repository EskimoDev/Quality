using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;

namespace Quality;

/// <summary>One page of the people who were found, with the columns of the open tab. A click on a title sorts, and the next one turns the order round.</summary>
internal sealed class ScoutingTable
{
    internal const int MostRows = 18;

    private const float Wide = SquadTable.Wide, RowHigh = 32f, Pad = 12f, Gap = 8f;
    private const float NameLeft = 104f, End = 939f, StarsWide = 64f;

    private static readonly Color Dark = Hex(0x1b1e29), Lighter = Hex(0x212532), Olive = Hex(0x6a6021), Star = Hex(0xffd02f);

    private readonly ScoutingFacts _facts;
    private readonly float _roleLeft, _clubLeft, _starsLeft;
    private readonly List<(ScoutingColumn Column, float X, float Width)> _columns = new();
    private readonly List<(string Id, NativePart Mark)> _marks = new();

    /// <summary>Everything the table is made of.</summary>
    internal NativePart Part { get; }

    /// <summary>How many of the people found fit below our own ones, whose group has a title of its own.</summary>
    internal static int RoomBelow(int ours) => ours == 0 ? MostRows : MostRows - ours - 2;

    /// <param name="ours">Our own players for a comparison, as a group above the others. Usually nobody.</param>
    internal ScoutingTable(Transform into, ScoutingFacts facts, IReadOnlyList<ScoutingPerson> people, IReadOnlyList<ScoutingColumn> columns, bool staff, (ScoutingColumn By, bool Down) order, float y,
        Action<ScoutingColumn> sort, Action<ScoutingPerson> pick, IReadOnlyList<ScoutingPerson> ours, string oursName)
    {
        _facts = facts;
        Part = Fill(into, Color.clear, 0f, y, Wide, TableHead.High + MostRows * RowHigh);
        Part.Rect.name = "ScoutingTable";
        // Staff have full names in place of nicks, and fewer columns.
        (_roleLeft, _clubLeft, _starsLeft) = staff ? (302f, 412f, 566f) : (212f, 336f, 484f);
        var left = _starsLeft + 76f;
        var figures = columns.ToList();
        if (figures.Remove(ScoutingColumn.Potential))
        {
            _columns.Add((ScoutingColumn.Potential, left, StarsWide + Gap));
            left += 80f;
        }
        // One column alone doesn't get all the room, or its numbers would stand far from the rest.
        var each = (End - left) / Mathf.Max(2f, figures.Sum(Weight));
        foreach (var column in figures)
        {
            var width = Weight(column) * each;
            _columns.Add((column, left + Gap, width - Gap));
            left += width;
        }

        var titles = new List<TableTitle>
        {
            Title(ScoutingColumn.Role, _roleLeft, _clubLeft - _roleLeft - Gap), Title(ScoutingColumn.Club, _clubLeft, _starsLeft - _clubLeft - Gap),
            Title(ScoutingColumn.Skill, _starsLeft, StarsWide + 4f),
        };
        titles.AddRange(_columns.Select(c => Title(c.Column, c.X, c.Width, c.Column != ScoutingColumn.Potential)));
        // The name of the group is also the title of the first column.
        TableHead.Draw(Part.Rect, 0f, Wide, ours.Count > 0 ? oursName : staff ? T("Staff") : T("Players"), titles, () => sort(ScoutingColumn.Nick));
        var top = TableHead.High;
        if (ours.Count > 0)
        {
            for (var i = 0; i < ours.Count; i++) DrawRow(ours[i], top + i * RowHigh, i % 2 == 1, pick);
            top += ours.Count * RowHigh;
            TableHead.Draw(Part.Rect, top, Wide, T("Found"), Array.Empty<TableTitle>());
            top += TableHead.High;
        }
        if (people.Count == 0) OneLine(Part.Rect, T("Nobody fits"), 15f, SquadFacts.Grey, Pad, top, Wide - 2f * Pad, RowHigh, least: Least);
        for (var i = 0; i < people.Count; i++) DrawRow(people[i], top + i * RowHigh, i % 2 == 1, pick);

        TableTitle Title(ScoutingColumn column, float x, float width, bool isRight = false) =>
            new(ScoutingFacts.NameOf(column, staff), x, width, isRight, () => sort(column), order.By == column ? order.Down : null) { Name = $"Title {column}" };
    }

    /// <summary>The five columns of Contracts just fit in English: "Months", a price in the millions and "wants out".</summary>
    private static float Weight(ScoutingColumn column) => column switch
    {
        ScoutingColumn.Age => 0.5f, ScoutingColumn.Rating => 0.95f, ScoutingColumn.Until => 1.1f, ScoutingColumn.MonthsLeft => 0.88f, ScoutingColumn.Price => 1.35f, ScoutingColumn.Situation => 1.2f,
        ScoutingColumn.Maps => 0.6f, ScoutingColumn.KillsPerDeath => 0.6f, ScoutingColumn.Damage or ScoutingColumn.Opening => 0.85f, ScoutingColumn.Kast => 0.65f, _ => 1f,
    };

    /// <summary>Only moves the light, so that nothing is drawn again.</summary>
    internal void Mark(IReadOnlyCollection<string> ids)
    {
        foreach (var (person, mark) in _marks) mark.Visible = ids.Contains(person);
    }

    private void DrawRow(ScoutingPerson person, float y, bool isLight, Action<ScoutingPerson> pick)
    {
        var row = Fill(Part.Rect, isLight ? Lighter : Dark, 0f, y, Wide, RowHigh);
        row.Rect.name = $"Row {person.Id}";
        LightUp(row.Clickable(() => pick(person)), Fill(row.Rect, Color.white, 0f, 0f, Wide, RowHigh));
        var mark = NativeUi.Fade(row.Rect, Olive).Place(0f, 0f, Wide, RowHigh);
        mark.Visible = false;
        _marks.Add((person.Id, mark));
        // With this the game opens its own menu on a right-click anywhere on the row, and knows whom a question mark is about.
        var native = row.Rect.gameObject.AddComponent<ScoutingRow>();
        native._user = person.Person;

        NativeUi.Face(row.Rect, person.Person, RowHigh, RowHigh).Place(14f, 0f);
        if (person.Country.Length > 0) NativeUi.Flag(row.Rect, person.Country).PlaceInMiddle(62f, 7f, 28f, 18f);
        var starred = person.IsStarred;
        var nick = Words(person.Nick, White, NameLeft, _roleLeft - Gap - (starred ? 20f : 0f), bold: true);
        if (starred)
            OneLine(row.Rect, "★", 16f, Star, NameLeft + nick.Rect.sizeDelta.x + 4f, 0f, 18f, RowHigh).Clickable(() => Run(person, ScoutingStep.Star)).Rect.name = "Star";
        Words(ScoutingFacts.RoleOf(person, isShort: true), SquadFacts.Grey, _roleLeft, _clubLeft - Gap);
        if (person.TeamId is { } id && DataTeams.Get(id) is { } team)
        {
            NativeUi.Logo(row.Rect, team).PlaceInMiddle(_clubLeft, 3f, 26f, 26f);
            Words(person.Team ?? "", SquadFacts.Light, _clubLeft + 32f, _starsLeft - Gap).Clickable(() => Run(person, ScoutingStep.Team));
        }
        else Words(T("Free agent"), SquadFacts.Grey, _clubLeft + 32f, _starsLeft - Gap);
        NativeUi.Stars(row.Rect, person.RatingStars).Place(_starsLeft, 8f, StarsWide, 16f);
        foreach (var (column, x, width) in _columns)
        {
            if (column == ScoutingColumn.Potential)
            {
                NativeUi.Stars(row.Rect, person.PotentialStars ?? 0f).Place(x, 8f, StarsWide, 16f);
                continue;
            }
            var value = _facts.Value(person, column);
            var label = OneLine(row.Rect, value.Text, 15f, value.Ink, x, 0f, width, RowHigh, TextAlignmentOptions.Right, least: Least);
            // The game says there why the scout can't judge them.
            if (column is ScoutingColumn.Wage or ScoutingColumn.Price && person.IsHidden) label.Clickable(() => native.ShowNoDataPopup());
        }

        // Only as wide as its letters, so that a click beside them goes to the row.
        NativeText Words(string text, Color ink, float x, float end, bool bold = false)
        {
            var words = OneLine(row.Rect, text, 15f, ink, x, 0f, end - x, RowHigh, TextAlignmentOptions.Left, bold: bold, least: Least);
            words.Rect.sizeDelta = new Vector2(Mathf.Min(end - x, WidthOf(words)), words.Rect.sizeDelta.y);
            return words;
        }
    }

    private static void Run(ScoutingPerson person, ScoutingStep step) => ScoutingActions.For(person.Person).FirstOrDefault(a => a.Step == step)?.Run();
}
