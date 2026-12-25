using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>Settings for a table in a fixed order, see <see cref="NativeUi.Table(Transform, float, Column[], TableOptions)"/>.</summary>
public sealed record TableOptions
{
    /// <summary>How high each row is.</summary>
    public float RowHeight { get; init; } = 42f;

    /// <summary>The column the rows are in order of, counted from 0. It gets the game's line below its title.</summary>
    public int? SortedBy { get; init; }

    /// <summary>Puts the game's box with its corners behind the rows, as high as this many of them, also while there are fewer.</summary>
    public int FramedRows { get; init; }

    /// <summary>How high the strip with the titles is.</summary>
    public float TitleHeight { get; init; } = 40f;
}

/// <summary>A table made with <see cref="NativeUi.Table(Transform, float, Column[], Sorting)"/>.</summary>
public sealed class NativeTable : NativePart
{
    private const float Side = 10f;

    private readonly Column[] _columns;
    private readonly Panel.SortedRows? _sorted;
    private readonly List<RectTransform> _rows = new();
    private readonly NativePart?[] _titles;
    private readonly float _width, _rowHeight, TitleHeight;
    private int? _marked;

    internal NativeTable(Transform into, float width, Column[] columns, Sorting? sorting, TableOptions? options = null) : base(Ui.Empty(into, "Table"), true)
    {
        if (sorting != null && (sorting.Column < 0 || sorting.Column >= columns.Length)) throw new ArgumentException($"The table has {columns.Length} columns, so it can't be sorted by column {sorting.Column}.", nameof(sorting));
        options ??= new();
        (_width, _rowHeight, TitleHeight) = (width, options.RowHeight, options.TitleHeight);
        _columns = Panel.Spread(columns, width);
        _titles = new NativePart?[columns.Length];
        if (sorting != null) _sorted = new(sorting, _columns, Stripe);
        if (options.FramedRows > 0) NativeUi.Panel(Rect).Place(0f, TitleHeight, width, options.FramedRows * _rowHeight);

        var strip = Ui.Layer(Rect, "Titles", null!, new Color(0f, 0f, 0f, 0.4f));
        Ui.Place(strip, 0f, 0f, width, TitleHeight);
        Action mark = () => { };
        var x = Side;
        for (var i = 0; i < _columns.Length; x += _columns[i++].Width)
        {
            var (index, column) = (i, _columns[i]);
            if (column.Title == "") continue;
            var title = Title(strip);
            var words = title.GetComponent<TMP_Text>();
            (words.text, words.alignment) = (column.Title, Alignment(column));
            if (column.FitText)
            {
                (words.overflowMode, words.textWrappingMode) = (TextOverflowModes.Ellipsis, TextWrappingModes.NoWrap);
                Fitted(words);
            }
            Ui.Place(title, x, 0f, column.Width, TitleHeight);
            _titles[i] = new NativePart(title, true);
            var (up, down) = (Native.Inside(title, "Up"), Native.Inside(title, "Down"));
            foreach (var line in new[] { up, down })
            {
                line.gameObject.SetActive(false);
                var end = line == up ? 1f : 0f;
                (line.anchorMin, line.anchorMax) = (new Vector2(column.Right ? 0.5f : 0f, end), new Vector2(column.Right ? 0.5f : 0f, end));
                line.anchoredPosition = new Vector2(column.Right ? 0f : line.sizeDelta.x / 2f, 0f);
            }
            if (sorting == null)
            {
                title.GetComponent<Button>().enabled = false;
                down.gameObject.SetActive(options.SortedBy == i);
                continue;
            }
            title.GetComponent<Button>().onClick.AddListener((UnityAction)(() => Ui.Safely("sorting a table", () =>
            {
                sorting.Pick(index, column.Right);
                _sorted!.Sort();
                mark();
            })));
            mark += () =>
            {
                up.gameObject.SetActive(sorting.Column == index && !sorting.Down);
                down.gameObject.SetActive(sorting.Column == index && sorting.Down);
            };
        }
        mark();
        Native.Size(Rect, width, Height);
    }

    /// <summary>How tall the table is with the rows it has now.</summary>
    public float Height => TitleHeight + _rows.Count * _rowHeight;

    /// <summary>The rows in the order they were added, to put things of your own in.</summary>
    public IReadOnlyList<RectTransform> Rows => _rows;

    /// <summary>The title of a column, for a tooltip or a picture beside it, or null if it has none. It is exactly above its cells.</summary>
    public NativePart? Title(int column) => _titles[column];

    /// <summary>The row that is chosen, as a place in <see cref="Rows"/>, or null. Setting it only moves the light, and nothing is drawn again.</summary>
    public int? Marked
    {
        get => _marked;
        set
        {
            Light(_marked, false);
            Light(_marked = value, true);

            void Light(int? row, bool on)
            {
                if (row is { } at && at >= 0 && at < _rows.Count) _rows[at].Find("Highlight").gameObject.SetActive(on);
            }
        }
    }

    /// <summary>Adds a row.</summary>
    /// <param name="marked">Lights it up the way the game marks the row that is chosen.</param>
    /// <param name="onClick">Runs when the player clicks the row.</param>
    public NativeTable Row(Cell[] cells, bool marked = false, Action? onClick = null)
    {
        if (cells.Length != _columns.Length) throw new ArgumentException($"The table has {_columns.Length} columns, but the row has {cells.Length} cells.", nameof(cells));
        var (row, fill) = NewRow(marked, onClick);
        var first = Native.Inside(row, "Words").GetComponent<TMP_Text>();
        var texts = new Queue<TMP_Text>(new[] { first });
        var x = Side;
        for (var i = 0; i < cells.Length; x += _columns[i++].Width)
        {
            var (cell, column) = (cells[i], _columns[i]);
            var side = _rowHeight - 8f;
            if (cell.HasPicture) { Panel.Picture(row, cell, x + (column.Right ? (column.Width - side) / 2f : 0f), 4f, side); continue; }
            var color = cell.Ink ?? (cell.Tone == Tone.Normal ? new Color(1f, 1f, 1f, marked ? 1f : 0.75f) : Panel.Color(cell.Tone));
            if (string.IsNullOrEmpty(cell.Below)) { Write(cell.Text, color, 0f, _rowHeight); continue; }
            // Each box is higher than its line, or the game's font would leave the words out.
            const float line = 24f, apart = 8.5f;
            var middle = (_rowHeight - line) / 2f;
            Write(cell.Text, color, middle - apart, line, 16f);
            Write(cell.Below, Look.Soft, middle + apart, line, 14f);

            void Write(string what, Color ink, float y, float height, float? size = null)
            {
                var text = texts.Count > 0 ? texts.Dequeue() : UnityEngine.Object.Instantiate(first.gameObject, row, false).GetComponent<TMP_Text>();
                (text.text, text.alignment, text.color) = (what, Alignment(column), ink);
                if (size is { } points)
                {
                    text.enableAutoSizing = false;
                    text.fontSize = points;
                    Ui.Shrink(text);
                }
                if (column.FitText) Fitted(text);
                Ui.Place(text.rectTransform, x, y, column.Width - (column.Right ? 0f : 6f), height);
            }
        }
        if (texts.Count > 0) first.gameObject.SetActive(false);
        _sorted?.Add(row, fill, () => cells);
        _rows.Add(row);
        Fit();
        return this;
    }

    /// <summary>
    /// Adds a row without words and returns it, for parts of your own such as buttons and tick boxes. Only in a table with a fixed order. The
    /// first column starts 10 from the left.
    /// </summary>
    /// <param name="onClick">Runs when the player clicks the row, but not one of your buttons in it.</param>
    public RectTransform EmptyRow(Action? onClick = null)
    {
        if (_sorted != null) throw new InvalidOperationException("A table the player can sort needs cells in every row.");
        var (row, _) = NewRow(false, onClick);
        Native.Inside(row, "Words").gameObject.SetActive(false);
        _rows.Add(row);
        Fit();
        return row;
    }

    private (RectTransform Row, Image Fill) NewRow(bool marked, Action? onClick)
    {
        var row = Native.Take("TableRow", Rect, Model, Prepare) ?? Drawn();
        Ui.Place(row, 0f, Height, _width, _rowHeight);
        var fill = row.GetComponent<Image>();
        fill.color = Stripe(_rows.Count);
        var light = row.Find("Highlight").GetComponent<RectTransform>();
        Ui.Fill(light, 0f);
        light.gameObject.SetActive(marked);
        if (marked) _marked = _rows.Count;
        var button = row.GetComponent<Button>();
        if (onClick != null) button.onClick.AddListener((UnityAction)(() => Ui.Safely("a row", onClick)));
        else button.enabled = false;
        return (row, fill);
    }

    /// <summary>Takes every row out, for example to show the next page.</summary>
    public void Clear()
    {
        foreach (var row in _rows) Ui.Remove(row);
        _rows.Clear();
        _marked = null;
        _sorted?.Clear();
        Fit();
    }

    /// <summary>In another language than English the size it can go up to is already set.</summary>
    private static void Fitted(TMP_Text text) => Panel.FitText(text, text.enableAutoSizing ? text.fontSizeMax : text.fontSize);

    private void Fit() => Rect.sizeDelta = new Vector2(_width, Height);

    private static Color Stripe(int row) => new(0f, 0f, 0f, row % 2 == 0 ? 0f : 0.15f);

    private static TextAlignmentOptions Alignment(Column column) => column.Right ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft;

    private static Component? Model()
    {
        var rows = Native.Page<StatisticWindow>()?._teams?._rows;
        return rows is { Count: > 0 } ? rows[0] : null;
    }

    private static void Prepare(RectTransform model)
    {
        var row = model.GetComponent<StatisticTeamRow>();
        var words = row._name.rectTransform;
        words.SetParent(model, false);
        words.name = "Words";
        row._highlight.name = "Highlight";
        Tint(row._highlight);
        for (var i = model.childCount - 1; i >= 0; i--)
            if (model.GetChild(i) is var child && child.name is not ("Words" or "Highlight")) Native.Drop(child);
        foreach (var layout in model.GetComponentsInChildren<LayoutGroup>(true)) UnityEngine.Object.DestroyImmediate(layout);
        foreach (var layout in model.GetComponentsInChildren<LayoutElement>(true)) UnityEngine.Object.DestroyImmediate(layout);
        model.GetComponent<Button>().onClick = new Button.ButtonClickedEvent();
        var text = words.GetComponent<TMP_Text>();
        (text.overflowMode, text.textWrappingMode) = (TextOverflowModes.Ellipsis, TextWrappingModes.NoWrap);
        Ui.Shrink(text);
    }

    // The original may be marked in a colour that means something on its own page.
    private static void Tint(Component highlight)
    {
        foreach (var image in highlight.GetComponentsInChildren<Image>(true)) image.color = new Color(1f, 0.91f, 0f, image.color.a);
    }

    /// <summary>Lights up a row of another table the way the game marks the one that is chosen. Goes behind what is in the row.</summary>
    internal static void Highlight(RectTransform row)
    {
        var light = Native.Take("Highlight", row, () => Model()?.GetComponent<StatisticTeamRow>()._highlight, Tint) ?? Ui.Layer(row, "Highlight", Look.FadeRight, Look.Own);
        Ui.Fill(light, 0f);
        light.SetAsFirstSibling();
    }

    private RectTransform Drawn()
    {
        IsNative = false;
        var row = Ui.Box(Rect, "TableRow", Color.clear);
        Ui.Layer(row, "Highlight", Look.FadeRight, Look.Own);
        var words = Ui.Text(row, "", 16f, Look.Text);
        words.name = "Words";
        (words.overflowMode, words.textWrappingMode) = (TextOverflowModes.Ellipsis, TextWrappingModes.NoWrap);
        Ui.Shrink(words);
        row.gameObject.AddComponent<Button>();
        return row;
    }

    private RectTransform Title(Transform strip)
    {
        var title = Native.Take("TableTitle", strip, () => Native.Page<StatisticWindow>()?._teams?._sortHeaders?.GetComponentsInChildren<StringTableHeader>(true).LastOrDefault(), model =>
        {
            var header = model.GetComponent<StringTableHeader>();
            (header._ascMarker.name, header._descMarker.name) = ("Up", "Down");
            model.GetComponent<Button>().onClick = new Button.ButtonClickedEvent();
            foreach (var layout in model.GetComponents<LayoutElement>()) UnityEngine.Object.DestroyImmediate(layout);
            model.GetComponent<TMP_Text>().textWrappingMode = TextWrappingModes.NoWrap;
        });
        if (title != null) return title;
        IsNative = false;
        var words = Ui.Text(strip, "", 14f, Look.Soft);
        words.raycastTarget = true;
        words.gameObject.AddComponent<Button>();
        foreach (var name in new[] { "Up", "Down" })
        {
            var line = Ui.Layer(words.transform, name, null!, Look.Accent);
            (line.anchorMin, line.anchorMax, line.sizeDelta) = (Vector2.zero, Vector2.zero, new Vector2(50f, 4f));
        }
        return words.rectTransform;
    }
}
