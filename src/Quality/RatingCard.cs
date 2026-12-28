using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;
using static Quality.ReportParts;

namespace Quality;

/// <summary>
/// The card in the news that the game rates clubs in a new way: the user's club before and after at the top, then what a place in the world
/// ranking was worth and is worth now, first for groups of places and then place by place.
/// </summary>
internal static class RatingCard
{
    private const float Above = 14f, Below = 14f, Head = 40f, Room = Wide - 2f * Margin;

    /// <summary>The highest rating a club can have.</summary>
    private const float Highest = 20f;

    /// <summary>The old rules, the new ones, and the new ones for the user's club.</summary>
    private static readonly Color Before = Hex(0x3a4757), Now = Hex(0x8c9fb4), Ours = White;

    private static string Text(string key) => GameText("ClubRatingRecalc_" + key);
    private static string Rating(float rating) => ClubRatingRecalcContent.Format(rating);

    internal static void Draw(Panel panel, ReportEmail email, ClubRatingRecalcContent content)
    {
        email.Frame = Neutral.Edge;
        DrawCard(panel, (root, _) =>
        {
            DrawTop(root, content);
            var y = Hero;
            y += DrawBands(root, content, y);
            return y + DrawCurve(root, content, y);
        });
    }

    // The top

    private static void DrawTop(Transform root, ClubRatingRecalcContent c)
    {
        var stage = DrawHero(root, Neutral, string.IsNullOrEmpty(c.TeamId) ? null : DataTeams.Get(c.TeamId));
        var title = Label(stage, Text("Eyebrow"), 20f, White, true);
        title.Place(Left, 14f, LeftWidth, Shrink(title, LeftWidth, 75f));

        var change = c.Unchanged ? 0f : c.Delta;
        var words = c.Unchanged ? Text("Unchanged") : (change < 0f ? "−" : "+") + Rating(Mathf.Abs(change));
        DrawAnswer(stage, Text("After"), Rating(c.After), 92f, InkOf(change, 0), words);
        WriteClub(stage, c.TeamId, c.TeamName, 44f, Left, 244f, LeftWidth, 54f, isTitle: true);

        const float lead = 92f, line = 40f, bar = 14f, gap = 18f;
        var hasPlace = c.Place > 0;
        var y = (Hero - Edge - (hasPlace ? lead + gap : 0f) - (c.Unchanged ? 1 : 2) * (line + bar + gap) + gap) / 2f;
        if (hasPlace)
        {
            Write(stage, $"#{c.Place}", 64f, White, Right, y, RightWidth, 68f, bold: true, spacing: -4f);
            Write(stage, Text("Place"), 18f, Hex(0xe2e6ed), Right + 2f, y + 68f, RightWidth - 2f, 22f);
            y += lead + gap;
        }
        if (!c.Unchanged) DrawSide(Text("Before"), c.Before, Now);
        DrawSide(Text("After"), c.After, c.Unchanged ? Now : InkOf(change, 0));

        void DrawSide(string label, float rating, Color ink)
        {
            var value = Label(stage, Rating(rating), 32f, White, true, -2f);
            var wide = WidthOf(value);
            Tmp(value).alignment = TextAlignmentOptions.MidlineRight;
            value.Place(Right + RightWidth - wide, y, wide, line);
            Write(stage, label, 18f, Hex(0xe2e6ed), Right, y, RightWidth - wide - 12f, line);
            y += line;
            DrawShare(stage, rating / Highest, ink, Right, y, RightWidth, bar);
            y += bar + gap;
        }
    }

    // What both charts share

    /// <summary>The ground of a chart with its title and what the two colours mean.</summary>
    private static void DrawHead(Transform root, string title, float y, float height)
    {
        Fill(root, Ground, 0f, y, Wide, height);
        DrawEdge(root, Neutral, y);
        const float square = 14f, near = 8f, gap = 26f, tall = 25f;
        var right = Wide - Margin;
        foreach (var (text, ink) in new[] { (Text("NewRules"), Now), (Text("OldRules"), Before) })
        {
            var words = Label(root, text, 15f, Pale);
            var wide = Mathf.Min(WidthOf(words), 260f);
            var high = Shrink(words, wide, 36f);
            right -= wide;
            words.Place(right, y + Above + (tall - high) / 2f, wide, high);
            right -= near + square;
            Fill(root, ink, right, y + Above + (tall - square) / 2f, square, square);
            right -= gap;
        }
        Write(root, title, 20f, White, Margin, y + Above, right - Margin, tall, bold: true);
    }

    private static bool Has(ClubRatingBand band, int place) => place >= band.FromPlace && (band.ToPlace <= 0 || place <= band.ToPlace);

    // Groups of places

    /// <summary>What the clubs in each group had on average, and what they have now. The user's group stands out. Returns the height.</summary>
    private static float DrawBands(Transform root, ClubRatingRecalcContent c, float y)
    {
        const float values = 24f, chart = 130f, names = 32f, between = 4f;
        var bands = c.Bands.Snapshot().Where(b => b is { Clubs: > 0 }).ToList();
        if (bands.Count == 0) return 0f;
        const float height = Above + Head + values + chart + names + Below;
        DrawHead(root, Text("BandsTitle"), y, height);

        var column = Room / bands.Count;
        var thick = Mathf.Min((column - 30f) / 2f, 58f);
        var unit = chart / Mathf.Max(1f, bands.Max(b => Mathf.Max(b.AverageBefore, b.AverageAfter)));
        var (top, line) = (y + Above + Head, y + Above + Head + values + chart);
        for (var i = 0; i < bands.Count; i++)
        {
            var (band, left) = (bands[i], Margin + column * i);
            var isOurs = c.Place > 0 && Has(band, c.Place);
            if (isOurs) Fill(root, Neutral.Wash, left + 3f, top - 4f, column - 6f, line - top + names + 4f);
            var middle = left + column / 2f;
            Bar(band.AverageBefore, middle - between / 2f - thick, Before, Soft);
            Bar(band.AverageAfter, middle + between / 2f, isOurs ? Ours : Now, White);
            Write(root, band.Label ?? "", isOurs ? 17f : 15f, isOurs ? White : Pale, left + 4f, line + 4f, column - 8f, names - 6f, TextAlignmentOptions.Midline, bold: isOurs);
        }
        Fill(root, Neutral.Edge, Margin, line, Room, 2f);
        return height;

        void Bar(float rating, float x, Color ink, Color number)
        {
            var tall = rating * unit;
            Fill(root, ink, x, line - tall, thick, tall);
            Write(root, Rating(rating), 16f, number, x, line - tall - values, thick, values - 2f, TextAlignmentOptions.Midline, bold: true);
        }
    }

    // Place by place

    /// <summary>
    /// A wide dark column for the old rules with a narrow light one for the new rules in front, for each place in the email. They are close
    /// together at the top of the ranking and further apart below, as in the game. Returns the height.
    /// </summary>
    private static float DrawCurve(Transform root, ClubRatingRecalcContent c, float y)
    {
        const float marker = 26f, chart = 170f, places = 24f, axis = 22f, numbers = 34f, step = 5f, from = Margin + numbers, room = Room - numbers;
        var points = c.Curve.Snapshot().Where(p => p != null).ToList();
        if (points.Count == 0) return 0f;
        // The email only has every fifth or tenth place, and the user's is often between two of them. These are the rules the game has them from.
        if (c.Place > 0 && c.TotalTeams >= c.Place && points.All(p => p.Place != c.Place))
            points.Add(new ClubRatingCurvePoint { Place = c.Place, Old = TeamRatingDrift.ShareTarget(c.Place, c.TotalTeams), New = TeamRatingDrift.ComputeTarget(c.Place, c.TotalTeams) });
        points = points.OrderBy(p => p.Place).ToList();
        const float height = Above + Head + marker + chart + places + axis + Below;
        DrawHead(root, Text("CurveTitle"), y, height);

        var highest = Mathf.Max(step, Mathf.Ceil(points.Max(p => Mathf.Max(p.Old, p.New)) / step) * step);
        var unit = chart / highest;
        var (top, line) = (y + Above + Head + marker, y + Above + Head + marker + chart);
        for (var rating = step; rating <= highest; rating += step)
        {
            Fill(root, Rule, from, line - rating * unit, room, Thin);
            Write(root, $"{rating:0}", 14f, Soft, Margin, line - rating * unit - 10f, numbers - 8f, 20f, TextAlignmentOptions.MidlineRight);
        }

        var column = Mathf.Min(room / points.Count, 40f);
        var ours = c.Place > 0 ? points.FindIndex(p => p.Place == c.Place) : -1;
        for (var i = 0; i < points.Count; i++)
        {
            var (point, middle) = (points[i], from + column * (i + 0.5f));
            Fill(root, Before, middle - column * 0.4f, line - point.Old * unit, column * 0.8f, point.Old * unit);
            Fill(root, i == ours ? Ours : Now, middle - column * 0.2f, line - point.New * unit, column * 0.4f, point.New * unit);
            Fill(root, Color.clear, middle - column / 2f, top, column, chart).Tooltip($"#{point.Place}: {Rating(point.Old)} → {Rating(point.New)}");
        }
        Fill(root, Neutral.Edge, from, line, column * points.Count, 2f);

        // The user's place comes first, and then as many of the others as have room.
        var taken = new List<(float From, float To)>();
        if (ours >= 0)
        {
            var (point, middle) = (points[ours], from + column * (ours + 0.5f));
            var end = line - Mathf.Max(point.Old, point.New) * unit - 3f;
            Fill(root, Ours, middle - 0.5f, top, 1f, Mathf.Max(0f, end - top));
            Number($"#{point.Place}", 17f, White, ours, top - marker, marker - 2f, true, false);
            Number($"{point.Place}", 14f, White, ours, line + 4f, places - 4f, true, true);
        }
        for (var i = 0; i < points.Count; i++) if (i != ours) Number($"{points[i].Place}", Least, Soft, i, line + 4f, places - 4f, false, true);
        Write(root, Text("PlaceAxis"), 14f, Soft, from, line + 4f + places, column * points.Count, axis - 2f, TextAlignmentOptions.Midline);
        return height;

        void Number(string text, float size, Color ink, int at, float where, float tall, bool bold, bool isInRow)
        {
            var words = Label(root, text, size, ink, bold);
            var wide = WidthOf(words);
            var left = Mathf.Min(from + column * (at + 0.5f) - wide / 2f, Wide - Margin - wide);
            if (isInRow && taken.Any(t => left < t.To + 6f && left + wide > t.From - 6f))
            {
                words.Remove();
                return;
            }
            if (isInRow) taken.Add((left, left + wide));
            Tmp(words).alignment = TextAlignmentOptions.Midline;
            words.Place(left, where, wide, tall);
        }
    }
}
