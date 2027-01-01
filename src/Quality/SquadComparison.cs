using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;

namespace Quality;

/// <param name="Below">What stands under the nick. Null for the plate of the IGL.</param>
internal sealed record ComparedPlayer(DataPlayer Player, string? Below);

/// <summary>Two players side by side, in the panel on the right of the Squad and the Scouting page.</summary>
internal static class SquadComparison
{
    internal const float RowHigh = 28f;
    internal const float FullRating = 1.5f;
    private const float Head = 115f, Pad = 24f, Gap = 9f;
    private const float FullKills = 1.6f, FullDamage = 110f, FullShare = 1f, FullClutches = 0.5f, FullSkill = 20f;

    private static readonly Color Dark = Hex(0x1b1e29), Lighter = Hex(0x212532), Rail = Hex(0x6d717c), Plain = Hex(0xa9afc4);

    /// <param name="Value">Null for what isn't known.</param>
    /// <param name="Ink">Instead of the usual one.</param>
    internal readonly record struct Side(string Text, double? Value, Color? Ink = null);

    /// <param name="Full">Where a bar ends. 0 for a row that isn't judged.</param>
    internal sealed record Line(string Label, Side Left, Side Right, double Full)
    {
        internal bool Counts => Full > 0 && Left.Value != null && Right.Value != null;

        /// <summary>Below 0 if the left one is better, above 0 for the right one. What looks the same is the same.</summary>
        internal int Better => !Counts || Left.Text == Right.Text ? 0 : Right.Value!.Value.CompareTo(Left.Value!.Value);
    }

    /// <param name="title">How far the heading is above the panel.</param>
    internal static void Draw(Transform into, SquadFacts facts, SquadPerson left, SquadPerson right, float x, float y, float width, float title)
    {
        Draw(into, T("Comparison"), LinesOf(facts, left.Player, right.Player), Of(left), Of(right), x, y, width, title);

        static ComparedPlayer Of(SquadPerson person)
        {
            var words = SquadFacts.RolesOf(person.Player).ToList();
            if (person.Group != SquadGroup.Starters) words.Insert(0, person.Group == SquadGroup.Bench ? T("Bench") : T("Academy"));
            return new(person.Player, person.Player.IsIGL ? null : string.Join(", ", words));
        }
    }

    /// <returns>Where the last line ends.</returns>
    internal static float Draw(Transform into, string heading, IReadOnlyList<Line> lines, ComparedPlayer left, ComparedPlayer right, float x, float y, float width, float title)
    {
        TrainingPage.Title(into, heading, x, y - title, width, Verdict(lines, left.Player, right.Player));
        var half = (width - Gap) / 2f;
        DrawHead(into, left, x, y, half, isLeft: true);
        DrawHead(into, right, x + half + Gap, y, half, isLeft: false);
        return DrawLines(into, lines, x, y + Head, width);
    }

    /// <returns>Where the last line ends.</returns>
    internal static float DrawLines(Transform into, IReadOnlyList<Line> lines, float x, float y, float width)
    {
        for (var i = 0; i < lines.Count; i++) DrawLine(into, lines[i], i, x, y + i * RowHigh, width);
        return y + lines.Count * RowHigh;
    }

    /// <summary>What both did in their matches.</summary>
    internal static List<Line> NumbersOf(PlayerLine left, PlayerLine right, bool isReading)
    {
        return new()
        {
            Number(StatNumber.Rating, FullRating), Number(StatNumber.KillsToDeaths, FullKills), Number(StatNumber.Damage, FullDamage), Number(StatNumber.Kast, FullShare),
            Number(StatNumber.OpeningDuels, FullShare), Number(StatNumber.Clutches, FullClutches),
        };

        Line Number(StatNumber number, double full) => new(number.Label, Stat(number, left), Stat(number, right), full);
        Side Stat(StatNumber number, PlayerLine line) => isReading ? new("...", null) : new(number.Text(line), number.Of(line));
    }

    private static List<Line> LinesOf(SquadFacts facts, DataPlayer left, DataPlayer right)
    {
        var lines = NumbersOf(facts.InPeriod(left), facts.InPeriod(right), facts.IsReading);
        var (one, other) = (facts.InPeriod(left).Stats.Maps, facts.InPeriod(right).Stats.Maps);
        // Someone who came during the period can have more maps than the team.
        lines.Add(new(SquadFacts.NameOf(SquadFigure.Maps), Maps(one), Maps(other), Math.Max(1, Math.Max(facts.TeamMaps, Math.Max(one, other)))));
        lines.Add(new(T("Skill"), Skill(left), Skill(right), FullSkill));
        lines.Add(new(T("Age"), Age(left), Age(right), 0));
        lines.Add(new(SquadFacts.NameOf(SquadFigure.Wage), Wage(left), Wage(right), 0));
        return lines;

        Side Maps(int count) => facts.IsReading ? new("...", null) : new($"{count}", count);
        Side Skill(DataPlayer player) => facts.IsHidden(player) ? new("?", null) : new(T($"{player.Rating:0.0}"), player.Rating);
        Side Wage(DataPlayer player)
        {
            var wage = facts.Value(player, SquadFigure.Wage);
            return new(wage.Text, wage.Order);
        }
        static Side Age(DataPlayer player) => player.BirthDate.Year > 1 ? new($"{player.Age}", player.Age) : new("-", null);
    }

    /// <summary>Such as "tavrik is better in 6 of 8".</summary>
    private static string Verdict(IReadOnlyList<Line> lines, DataPlayer left, DataPlayer right)
    {
        var (of, one, other) = (lines.Count(l => l.Counts), lines.Count(l => l.Better < 0), lines.Count(l => l.Better > 0));
        if (of == 0) return "";
        return one == other ? T("Both are equal") : T($"<b>{(one > other ? left : right).Nick}</b> is better in <b>{Math.Max(one, other)} of {of}</b>");
    }

    private static void DrawHead(Transform into, ComparedPlayer person, float x, float y, float width, bool isLeft)
    {
        const float photo = 252f, stands = 207f, room = 118f, dark = 180f; // The dark ground fades out behind the end of the words, not under them.
        var (player, below) = person;
        var tile = Fill(into, Color.clear, x, y, width, Head);
        SquadCards.DrawBust(tile.Rect, player, 0f, 0f, width, Head, isLeft ? stands : width - stands, photo, 8f);
        NativeUi.Fade(tile.Rect, new Color(0.04f, 0.05f, 0.07f, 0.85f), solidLeft: isLeft).Place(isLeft ? 0f : width - dark, 0f, dark, Head);
        var (left, align) = isLeft ? (Pad, TextAlignmentOptions.MidlineLeft) : (width - Pad - room, TextAlignmentOptions.MidlineRight);
        OneLine(tile.Rect, player.Nick ?? "", 19f, White, left, 24f, room, 28f, align, bold: true, least: Least);
        if (below == null) SquadCards.DrawPlate(tile.Rect, isLeft ? Pad : width - Pad - SquadCards.PlateWide, 58f);
        else OneLine(tile.Rect, below, 15f, SquadFacts.Ink, left, 58f, room, 26f, align, least: Least);
    }

    private static void DrawLine(Transform into, Line line, int at, float x, float y, float width)
    {
        const float value = 54f, bar = 150f, thick = 6f;
        var row = Fill(into, at % 2 == 0 ? Dark : Lighter, x, y, width, RowHigh).Rect;
        // Without a bar a number has more room, as a wage needs.
        var room = line.Full > 0 ? value : value + bar / 2f;
        OneLine(row, line.Left.Text, 15f, InkOf(line.Left, line.Better < 0), Pad, 0f, room, RowHigh, TextAlignmentOptions.Left, bold: true, least: Least);
        OneLine(row, line.Right.Text, 15f, InkOf(line.Right, line.Better > 0), width - Pad - room, 0f, room, RowHigh, TextAlignmentOptions.Right, bold: true, least: Least);
        const float edge = Pad + value + bar;
        OneLine(row, line.Label, 15f, SquadFacts.Grey, edge + 6f, 0f, width - 2f * edge - 12f, RowHigh, TextAlignmentOptions.Center, least: Least);
        DrawBar(line.Left, line.Better < 0, isLeft: true);
        DrawBar(line.Right, line.Better > 0, isLeft: false);

        static Color InkOf(Side side, bool isBetter) => side.Ink ?? (side.Value == null ? SquadFacts.Grey : isBetter ? SquadFacts.Green : SquadFacts.Ink);

        // Both grow from the middle.
        void DrawBar(Side side, bool isBetter, bool isLeft)
        {
            if (line.Full <= 0 || side.Value is not { } known) return;
            var (from, top) = (isLeft ? edge - bar : width - edge, (RowHigh - thick) / 2f);
            var filled = bar * Mathf.Clamp01((float)(known / line.Full));
            Fill(row, Rail, from, top, bar, thick);
            Fill(row, isBetter ? SquadFacts.Green : Plain, isLeft ? from + bar - filled : from, top, filled, thick);
        }
    }
}
