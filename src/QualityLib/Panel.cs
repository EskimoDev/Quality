using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QualityLib;

public enum Tone { Normal, Soft, Good, Bad }

/// <summary>One place in a table row: a text, a team's logo or a player's picture. A plain string works too.</summary>
public readonly record struct Cell(string Text, Tone Tone = Tone.Normal)
{
    internal string? Id { get; init; }
    internal ImageLoaderType Picture { get; init; }

    public static implicit operator Cell(string text) => new(text);
    public static Cell Team(string id) => new("") { Id = id, Picture = ImageLoaderType.TEAM };
    public static Cell Player(string id) => new("") { Id = id, Picture = ImageLoaderType.PLAYER };

    /// <summary>A rating with two decimals, green from 1.05 and red below 0.95.</summary>
    public static Cell Rating(double rating) => new(rating.ToString("0.00"), RatingTone(rating));

    internal static Tone RatingTone(double rating) => rating >= 1.05 ? Tone.Good : rating < 0.95 ? Tone.Bad : Tone.Normal;
}

/// <summary>A column of a table. Numbers read best to the right. Give one column no width and it gets the space that is left.</summary>
public readonly record struct Column(string Title, float Width = 0f, bool Right = false);

/// <summary>Draws tables, numbers and graphs from top to bottom, in the game's look. You get one to fill whenever it has to be drawn.</summary>
public sealed class Panel
{
    private const float RowHeight = 40f, Gap = 10f;

    private readonly RectTransform _box;
    private readonly float _width;
    private Column[] _columns = Array.Empty<Column>();
    private int _rows;

    internal Panel(RectTransform box, float width) => (_box, _width) = (box, width);

    // Space between sections doesn't count towards the padding inside a Home frame.
    private float _trailingGap;
    internal float ContentHeight { get; private set; }
    internal float Height => ContentHeight + _trailingGap;

    private void Advance(float height, float gap = 0f)
    {
        ContentHeight = Height + height;
        _trailingGap = gap;
    }

    /// <summary>A line of text that wraps.</summary>
    public Panel Note(string text)
    {
        var note = Ui.Text(_box, text, 16f, Look.Soft, TextAlignmentOptions.TopLeft);
        note.textWrappingMode = TextWrappingModes.Normal;
        var height = note.GetPreferredValues(text, _width - 20f, 0f).y;
        Ui.Place(note.rectTransform, 10f, Height + 6f, _width - 20f, height);
        Advance(height + 12f);
        return this;
    }

    /// <summary>A few important numbers next to each other, each with what it is below it.</summary>
    public Panel Numbers(params (Cell Value, string Label)[] numbers)
    {
        const float height = 66f;
        var width = (_width - Gap * (numbers.Length - 1)) / numbers.Length;
        for (var i = 0; i < numbers.Length; i++)
        {
            var box = Ui.Layer(_box, "Number", Look.Box(6), Look.Tile);
            Ui.Place(box, i * (width + Gap), Height, width, height);
            var value = Ui.Text(box, numbers[i].Value.Text, 24f, Color(numbers[i].Value.Tone), TextAlignmentOptions.Center);
            value.fontStyle = FontStyles.Bold;
            Ui.Place(value.rectTransform, 0f, 8f, width, 30f);
            Ui.Place(Ui.Text(box, numbers[i].Label, 14f, Look.Soft, TextAlignmentOptions.Center).rectTransform, 0f, 38f, width, 20f);
        }
        Advance(height, Gap);
        return this;
    }

    /// <summary>Starts a table. If any column has a title, they are shown above it.</summary>
    public Panel Table(params Column[] columns)
    {
        var free = _width - 20f - columns.Sum(c => c.Width);
        _columns = columns.Select(c => c.Width > 0f ? c : c with { Width = free }).ToArray();
        _rows = 0;
        if (columns.All(c => c.Title == "")) return this;
        Draw(columns.Select(c => new Cell(c.Title, Tone.Soft)).ToArray(), null, 14f, 26f);
        return this;
    }

    /// <summary>Adds a row to the table.</summary>
    /// <param name="own">Marks it the way the game marks your own team.</param>
    /// <param name="onClick">Runs when the player clicks the row.</param>
    public Panel Row(Cell[] cells, bool own = false, Action? onClick = null)
    {
        if (cells.Length != _columns.Length) throw new ArgumentException($"The table has {_columns.Length} columns, but the row has {cells.Length} cells.", nameof(cells));
        var row = Ui.Empty(_box, "Row");
        Ui.Place(row, 0f, Height, _width, RowHeight);
        var fill = row.gameObject.AddComponent<Image>();
        fill.color = _rows++ % 2 == 0 ? Look.Row : new Color(0f, 0f, 0f, 0f);
        if (own)
        {
            Ui.Layer(row, "Own", Look.OwnShape ?? Look.FadeRight, Look.Own);
            cells = cells.Select(cell => cell.Tone == Tone.Soft ? cell with { Tone = Tone.Normal } : cell).ToArray();
        }
        if (onClick != null) row.gameObject.AddComponent<Button>().onClick.AddListener((UnityEngine.Events.UnityAction)(() => Ui.Safely("a row", onClick)));
        Draw(cells, row, 18f, RowHeight);
        return this;
    }

    private void Draw(Cell[] cells, RectTransform? row, float size, float height)
    {
        var (x, y) = (10f, row == null ? Height : 0f);
        for (var i = 0; i < cells.Length; i++)
        {
            var (cell, width) = (cells[i], _columns[i].Width);
            if (cell.Id != null)
            {
                var picture = Ui.Empty(row ?? _box, "Picture");
                var side = Math.Min(height - 8f, width - 4f);
                Ui.Place(picture, x, y + (height - side) / 2f, side, side);
                if (cell.Picture == ImageLoaderType.PLAYER)
                {
                    // Photos show people down to the waist. Only the face is readable at this size.
                    picture.gameObject.AddComponent<RectMask2D>();
                    var photo = Ui.Empty(picture, "Photo");
                    Ui.Place(photo, -side * 0.6f, 0f, side * 2.2f, side * 2.2f);
                    picture = photo;
                }
                var image = picture.gameObject.AddComponent<Image>();
                (image.preserveAspect, image.raycastTarget) = (true, false);
                picture.gameObject.AddComponent<ImageLoader>().Init(cell.Id, cell.Picture, false);
            }
            else
            {
                var text = Ui.Text(row ?? _box, cell.Text, size, Color(cell.Tone), _columns[i].Right ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft);
                text.overflowMode = TextOverflowModes.Ellipsis;
                text.textWrappingMode = TextWrappingModes.NoWrap;
                Ui.Place(text.rectTransform, x, y, width - (_columns[i].Right ? 0f : 6f), height);
            }
            x += width;
        }
        Advance(height);
    }

    /// <summary>A bar for each thing, filled from the left, such as the maps a team wins.</summary>
    /// <param name="bars">What it is, how full it is from 0 to 1, and the text at the end.</param>
    public Panel Bars(IEnumerable<(string Label, double Share, string Text)> bars)
    {
        const float height = 26f, step = 32f;
        foreach (var (label, share, text) in bars)
        {
            var bar = Ui.Layer(_box, "Bar", Look.Box(4), Look.Row);
            Ui.Place(bar, 0f, Height, _width, height);
            Ui.Place(Ui.Layer(bar, "Full", Look.Box(4), Look.Bar), 0f, 0f, _width * (float)Math.Clamp(share, 0, 1), height);
            Ui.Fill(Ui.Text(bar, label, 16f, Look.Text).rectTransform, 10f, 0f);
            Ui.Fill(Ui.Text(bar, text, 15f, Look.Text, TextAlignmentOptions.MidlineRight).rectTransform, 10f, 0f);
            Advance(height, step - height);
        }
        _trailingGap += 4f;
        return this;
    }

    /// <summary>A line through numbers over time.</summary>
    /// <param name="points">From oldest to newest. An empty label is left out below the graph.</param>
    /// <param name="format">How a number is written at the side.</param>
    /// <param name="lowIsBest">For places, where 1 belongs at the top.</param>
    public Panel Graph(IReadOnlyList<(string Label, double Value)> points, Func<double, string>? format = null, bool lowIsBest = false, float height = 60f)
    {
        if (points.Count < 2) return Note("The graph starts once there are two results.");
        const float side = 44f, foot = 20f, pad = 10f;
        var (low, high) = (points.Min(p => p.Value), points.Max(p => p.Value));
        if (high - low < 1e-9) (low, high) = (low - 1, high + 1);
        var (width, tall) = (_width - side - pad, height - pad);
        Vector2 At(int i)
        {
            var share = (float)((points[i].Value - low) / (high - low));
            return new Vector2(side + pad + width * i / (points.Count - 1) - pad, pad + tall * (lowIsBest ? share : 1f - share));
        }

        var area = Ui.Empty(_box, "Graph");
        Ui.Place(area, 0f, Height, _width, height + foot + pad);
        foreach (var (value, y) in new[] { (lowIsBest ? low : high, pad), (lowIsBest ? high : low, pad + tall) })
        {
            Ui.Rule(area, side, y, width);
            Ui.Place(Ui.Text(area, (format ?? (v => v.ToString("0")))(value), 13f, Look.Soft).rectTransform, 0f, y - 10f, side, 20f);
        }
        for (var i = 0; i < points.Count; i++)
        {
            var at = At(i);
            if (points[i].Label != "") Ui.Place(Ui.Text(area, points[i].Label, 13f, Look.Soft, TextAlignmentOptions.Center).rectTransform, at.x - 30f, pad + tall + 4f, 60f, foot);
            if (i == 0) continue;
            var (from, line) = (At(i - 1), Ui.Layer(area, "Line", Look.SoftLine, Look.Graph));
            Ui.Place(line, from.x, from.y, Vector2.Distance(from, at) + 1f, 3f);
            line.pivot = new Vector2(0f, 0.5f);
            line.localEulerAngles = new Vector3(0f, 0f, Mathf.Atan2(from.y - at.y, at.x - from.x) * Mathf.Rad2Deg);
        }
        var last = At(points.Count - 1);
        Ui.Place(Ui.Layer(area, "Now", Look.Rounded(4), Look.Text), last.x - 3f, last.y - 3f, 6f, 6f);
        Advance(height + foot + pad);
        return this;
    }

    /// <summary>Leaves some space.</summary>
    public Panel Space(float height = Gap) { Advance(height); return this; }

    internal static Color Color(Tone tone) => tone switch { Tone.Good => Look.Accent, Tone.Bad => Look.Bad, Tone.Soft => Look.Soft, _ => Look.Text };
}
