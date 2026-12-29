using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>One bar in a row of <see cref="Panel.Timeline(IReadOnlyList{TimelineRow}, DateTime, DateTime)"/>.</summary>
public readonly record struct TimelineBar(DateTime Start, DateTime End)
{
    /// <summary>Lets the bar fade in, for a start that isn't known.</summary>
    public bool OpenStart { get; init; }

    /// <summary>Lets the bar fade out, for an end that isn't known.</summary>
    public bool OpenEnd { get; init; }

    /// <summary>Makes the bar paler, for dates that are less exact.</summary>
    public bool Faint { get; init; }

    /// <summary>The times in which the bar is only a thin line in the middle of its row, such as on the bench. Each stays wide enough to be seen.</summary>
    public IReadOnlyList<(DateTime Start, DateTime End)>? Thin { get; init; }

    public Tone Tone { get; init; }

    /// <summary>Draws the bar in a second colour, for time of another kind, such as in another team. A <see cref="Tone"/> goes before it.</summary>
    public bool Other { get; init; }

    /// <summary>Shown while the mouse is over the bar, on as many lines as you like.</summary>
    public string? Tip { get; init; }
}

/// <summary>What the looks of the bars in a timeline of a <see cref="Panel"/> mean. Only looks that are drawn are listed, and an empty text leaves one out.</summary>
/// <param name="Full">A bar without anything special.</param>
/// <param name="Thin">See <see cref="TimelineBar.Thin"/>.</param>
/// <param name="Faint">See <see cref="TimelineBar.Faint"/>.</param>
public sealed record TimelineLegend(string Full = "", string Thin = "", string Faint = "")
{
    /// <summary>See <see cref="TimelineBar.Other"/>.</summary>
    public string Other { get; init; } = "";
}

/// <summary>One row of <see cref="Panel.Timeline(IReadOnlyList{TimelineRow}, DateTime, DateTime)"/>: a picture, a name and any number of bars.</summary>
/// <param name="Picture">Such as <see cref="Cell.Player"/>. An empty text leaves it out.</param>
public sealed record TimelineRow(Cell Picture, string Name, IReadOnlyList<TimelineBar> Bars)
{
    /// <summary>Runs when the player clicks the row.</summary>
    public Action? OnClick { get; init; }
}

public sealed partial class Panel
{
    /// <summary>Bars over time, one row for each person or thing, with a line at each new year. Draws nothing without rows.</summary>
    /// <param name="rows">From top to bottom. About twenty fit on a page.</param>
    /// <param name="from">The day at the left end. Bars from before it are cut off there.</param>
    /// <param name="to">The day at the right end.</param>
    public Panel Timeline(IReadOnlyList<TimelineRow> rows, DateTime from, DateTime to) => Timeline(rows, from, to, null);

    /// <summary>The same with a line below the bars that says what their looks mean.</summary>
    public Panel Timeline(IReadOnlyList<TimelineRow> rows, DateTime from, DateTime to, TimelineLegend? legend)
    {
        if (rows.Count == 0) return this;
        const float head = 26f, line = 36f, side = 28f, left = 210f, thick = 16f, slim = 4f, least = 4f, paler = 0.45f;
        if (from >= to) from = to.AddDays(-1);
        var width = _width - left - Gap;
        var tall = head + line * rows.Count;
        float At(DateTime day) => left + width * (float)Math.Clamp((day - from).TotalDays / (to - from).TotalDays, 0, 1);

        var area = Ui.Empty(_box, "Timeline");
        Ui.Place(area, 0f, Height, _width, tall);
        DrawYears();

        // The texts under the mouse come last, so that they are above every row.
        var tips = new List<(RectTransform Reach, string Tip, float Middle, float Top)>();
        var (hasFull, hasThin, hasFaint, hasOther) = (false, false, false, false);
        for (var i = 0; i < rows.Count; i++) DrawRow(rows[i], i);
        var bottom = tall;
        DrawLegend();
        foreach (var tip in tips) DrawTip(tip.Reach, tip.Tip, tip.Middle, tip.Top);
        Advance(bottom, Gap);
        return this;

        void DrawYears()
        {
            var last = float.MinValue;
            for (var year = new DateTime(from.Year, 1, 1); year <= to; year = year.AddYears(1))
            {
                if (year < from) continue;
                var x = At(year);
                Ui.Place(Ui.Layer(area, "Mark", null!, Look.Soft with { a = 0.3f }), x, head, 1f, tall - head);
                if (last == float.MinValue && x > left + 100f) Write(T($"{from:MMM yyyy}"), left, TextAlignmentOptions.MidlineLeft);
                if (x - last < 44f) continue; // Every year still has its line.
                Write($"{year:yyyy}", x - 40f, TextAlignmentOptions.Center);
                last = x;
            }
            if (last == float.MinValue) Write(T($"{from:MMM yyyy}"), left, TextAlignmentOptions.MidlineLeft);
            if (last < left + width - 80f) Write(to.Date == new DateTime(GlobalValues.CurrentDate.Ticks).Date ? T("Today") : T($"{to:MMM yyyy}"), left + width - 80f, TextAlignmentOptions.MidlineRight);
        }

        void Write(string what, float x, TextAlignmentOptions align) => Ui.Place(Ui.Text(area, what, 13f, Look.Soft, align).rectTransform, x, 0f, 80f, head);

        void DrawRow(TimelineRow data, int index)
        {
            var top = head + index * line;
            var row = Ui.Box(area, "TimelineRow", Stripe(index));
            Ui.Place(row, 0f, top, _width, line);
            if (data.OnClick is { } onClick) row.gameObject.AddComponent<Button>().onClick.AddListener((UnityEngine.Events.UnityAction)(() => Ui.Safely("a timeline row", onClick)));
            if (data.Picture.HasPicture) Picture(row, data.Picture, 10f, (line - side) / 2f, side);
            var name = Ui.Text(row, data.Name, 16f, Look.Text);
            name.overflowMode = TextOverflowModes.Ellipsis;
            name.textWrappingMode = TextWrappingModes.NoWrap;
            Ui.Shrink(name);
            var x = data.Picture.HasPicture ? 18f + side : 10f;
            Ui.Place(name.rectTransform, x, 0f, left - x - 8f, line);

            foreach (var bar in data.Bars)
            {
                if (bar.End < from || bar.Start > to) continue;
                // Where the time scale cuts a bar off, its real start or end is somewhere else.
                var (openStart, openEnd) = (bar.OpenStart && bar.Start >= from, bar.OpenEnd && bar.End <= to);
                var (start, end) = (At(bar.Start), At(bar.End));
                var wide = Math.Max(end - start, openStart || openEnd ? 20f : least);
                // A short bar grows to the side that isn't known.
                if (openStart && !openEnd) start = end - wide;
                start = Mathf.Clamp(start, left, left + width - wide);

                var stay = Ui.Empty(row, bar.Other ? "Other bar" : "Bar");
                Ui.Place(stay, start, (line - thick) / 2f, wide, thick);
                var color = bar.Tone != Tone.Normal ? Color(bar.Tone) : bar.Other ? Look.OtherBar : Look.Bar;
                if (bar.Faint) color.a *= paler;
                var pieces = Pieces(bar, start, wide);
                for (var i = 0; i < pieces.Count; i++)
                {
                    var (at, size, thin) = pieces[i];
                    var (opens, closes) = (openStart && i == 0, openEnd && i == pieces.Count - 1);
                    var (y, high) = thin ? ((thick - slim) / 2f, slim) : (0f, thick);
                    var fade = Math.Min(24f, opens && closes ? size / 2f : size);
                    var (before, after) = (opens ? fade : 0f, closes ? fade : 0f);
                    if (opens)
                    {
                        var part = Ui.Layer(stay, "Open start", Look.FadeRight, color);
                        Ui.Place(part, at + fade, y, fade, high);
                        part.localScale = new Vector3(-1f, 1f, 1f); // Turned around, so that it is gone on the left.
                    }
                    var shape = openStart || openEnd || pieces.Count > 1 || thin ? null! : Look.Box(4);
                    if (size - before - after > 0f) Ui.Place(Ui.Layer(stay, thin ? "Thin" : "Full", shape, color), at + before, y, size - before - after, high);
                    if (closes) Ui.Place(Ui.Layer(stay, "Open end", Look.FadeRight, color), at + size - fade, y, fade, high);
                    hasThin |= thin && !bar.Other;
                    hasFull |= !thin && !bar.Faint && !bar.Other;
                }
                hasFaint |= bar.Faint;
                hasOther |= bar.Other;

                if (string.IsNullOrEmpty(bar.Tip)) continue;
                var reach = Ui.Empty(row, "Reach"); // Inside the row, so that a click on it still reaches the row.
                Ui.Place(reach, start, 0f, wide, line);
                tips.Add((reach, bar.Tip, start + wide / 2f, top));
            }
        }

        // Where the bar is thick and where it is thin, from left to right and counted from its own left end.
        List<(float At, float Wide, bool Thin)> Pieces(TimelineBar bar, float start, float wide)
        {
            var (day, last) = (bar.Start > from ? bar.Start : from, bar.End < to ? bar.End : to);
            var parts = new List<(DateTime End, bool Thin)>();
            foreach (var (begin, end) in (bar.Thin ?? Array.Empty<(DateTime Start, DateTime End)>()).OrderBy(t => t.Start))
            {
                if (begin > last || end < day || end == day && day < last) continue;
                if (begin > day) parts.Add((begin, false));
                day = end < last ? end : last;
                parts.Add((day, true));
            }
            if (day < last || parts.Count == 0) parts.Add((last, false));

            // A short piece takes a little from the ones next to it.
            var room = Math.Min(least, wide / parts.Count);
            var ends = new float[parts.Count];
            for (var i = 0; i < ends.Length; i++) ends[i] = Math.Max(At(parts[i].End) - start, (i == 0 ? 0f : ends[i - 1]) + room);
            ends[^1] = wide;
            for (var i = ends.Length - 2; i >= 0; i--) ends[i] = Math.Min(ends[i], ends[i + 1] - room);
            return parts.Select((part, i) => (i == 0 ? 0f : ends[i - 1], ends[i] - (i == 0 ? 0f : ends[i - 1]), part.Thin)).ToList();
        }

        void DrawLegend()
        {
            const float foot = 28f, sample = 28f;
            if (legend == null) return;
            var x = left;
            foreach (var (shown, label, thin, faint, other) in new[] { (hasFull, legend.Full, false, false, false), (hasThin, legend.Thin, true, false, false),
                (hasFaint, legend.Faint, false, true, false), (hasOther, legend.Other, false, false, true) })
            {
                if (!shown || label == "") continue;
                var high = thin ? slim : thick;
                var color = other ? Look.OtherBar : Look.Bar;
                if (faint) color.a *= paler;
                Ui.Place(Ui.Layer(area, "Sample", thin ? null! : Look.Box(4), color), x, tall + (foot - high) / 2f, sample, high);
                var text = Ui.Text(area, label, 14f, Look.Soft);
                text.textWrappingMode = TextWrappingModes.NoWrap;
                var wide = text.GetPreferredValues(label, _width, 0f).x + 2f;
                Ui.Place(text.rectTransform, x + sample + 8f, tall, wide, foot);
                x += sample + 8f + wide + 24f;
                bottom = tall + foot;
            }
        }

        void DrawTip(RectTransform reach, string words, float middle, float top)
        {
            var tip = Ui.Layer(area, "Value", Look.Box(4), Look.Field);
            var text = Ui.Text(tip, words, 14f, Look.Text, TextAlignmentOptions.Center);
            text.textWrappingMode = TextWrappingModes.NoWrap;
            var size = text.GetPreferredValues(words, _width, 0f);
            var (wide, deep) = (Math.Min(_width, size.x + 16f), size.y + 12f);
            var y = top >= deep ? top - deep : Math.Min(top + line, Math.Max(0f, bottom - deep));
            Ui.Place(tip, Mathf.Clamp(middle - wide / 2f, 0f, _width - wide), y, wide, deep);
            Ui.Fill(text.rectTransform, 0f);
            text.ForceMeshUpdate(false, false); // As in the graph: all letters have to exist before the text is hidden.
            ShowUnderMouse(reach, tip.GetComponent<Image>(), text);
        }
    }
}
