using System;
using System.Collections.Generic;
using System.Globalization;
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

    /// <summary>What a <see cref="Panel.SortedTable"/> sorts this cell by, for a text such as "$1,200". Plain numbers in a column to the right don't need it.</summary>
    public double? Number { get; init; }

    public static implicit operator Cell(string text) => new(text);
    public static Cell Team(string id) => new("") { Id = id, Picture = ImageLoaderType.TEAM };
    public static Cell Player(string id) => new("") { Id = id, Picture = ImageLoaderType.PLAYER };

    /// <summary>A rating with two decimals, green from 1.05 and red below 0.95.</summary>
    public static Cell Rating(double rating) => new(rating.ToString("0.00"), RatingTone(rating)) { Number = rating };

    internal static Tone RatingTone(double rating) => rating >= 1.05 ? Tone.Good : rating < 0.95 ? Tone.Bad : Tone.Normal;
}

/// <summary>A column of a table. Numbers read best to the right. Give one column no width and it gets the space that is left.</summary>
public readonly record struct Column(string Title, float Width = 0f, bool Right = false)
{
    /// <summary>Lets long text use a smaller font before it is shortened.</summary>
    public bool FitText { get; init; }
}

/// <summary>How the player sorted a <see cref="Panel.SortedTable"/>. Keep it in a field, so that it stays when the panel is drawn again.</summary>
public sealed class Sorting
{
    /// <param name="column">The column to start with, counted from 0.</param>
    /// <param name="down">Start with the highest at the top.</param>
    public Sorting(int column = 0, bool down = false) => (Column, Down) = (column, down);

    public int Column { get; private set; }
    public bool Down { get; private set; }

    // Numbers start with the highest and names with A. Another click turns it around.
    internal void Pick(int column, bool down) => (Column, Down) = (column, column == Column ? !Down : down);
}

/// <summary>Draws tables, numbers and graphs from top to bottom, in the game's look. You get one to fill whenever it has to be drawn.</summary>
public sealed class Panel
{
    private const float RowHeight = 40f, TitleHeight = 26f, Gap = 10f;

    private readonly RectTransform _box;
    private readonly float _width;
    private readonly Action? _changed;
    private readonly List<Action> _updates = new();
    private Column[] _columns = Array.Empty<Column>();
    private int _rows;
    private SortedRows? _sorted;

    internal Panel(RectTransform box, float width, Action? changed = null) => (_box, _width, _changed) = (box, width, changed);

    internal void Refresh()
    {
        foreach (var update in _updates) Ui.Safely("a panel row", update);
    }

    /// <summary>Places a set of buttons on one line.</summary>
    public Panel Buttons(params (string Caption, Action Run)[] buttons)
    {
        if (buttons.Length == 0) return this;
        var width = (_width - Gap * (buttons.Length - 1)) / buttons.Length;
        for (var i = 0; i < buttons.Length; i++)
        {
            var (caption, run) = buttons[i];
            var (rect, _) = Ui.Button(_box, caption, caption, Ui.Kind.Field, () => { run(); Update(); });
            Ui.Place(rect, i * (width + Gap), Height, width, RowHeight);
        }
        Advance(RowHeight, Gap);
        return this;
    }

    private void Update()
    {
        if (_changed != null) _changed();
        else Refresh();
    }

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
        Start(columns);
        if (columns.All(c => c.Title == "")) return this;
        Draw(columns.Select(c => new Cell(c.Title, Tone.Soft)).ToArray(), null, 14f, TitleHeight);
        return this;
    }

    private void Start(Column[] columns)
    {
        var free = (_width - 20f - columns.Where(c => c.Width > 0f).Sum(c => c.Width)) / Math.Max(1, columns.Count(c => c.Width <= 0f));
        _columns = columns.Select(c => c.Width > 0f ? c : c with { Width = free }).ToArray();
        (_rows, _sorted) = (0, null);
    }

    /// <summary>
    /// Starts a table the player sorts with a click on a title. Add the rows in any order. Cells without a number, such as "-", stay below
    /// the ones that have one.
    /// </summary>
    /// <param name="sorting">What it is sorted by. Keep it in a field.</param>
    public Panel SortedTable(Sorting sorting, params Column[] columns)
    {
        if (sorting.Column < 0 || sorting.Column >= columns.Length) throw new ArgumentException($"The table has {columns.Length} columns, so it can't be sorted by column {sorting.Column}.", nameof(sorting));
        Start(columns);
        var rows = _sorted = new SortedRows(sorting, _columns);
        Action mark = () => { };
        var x = 10f;
        for (var i = 0; i < _columns.Length; x += _columns[i++].Width)
        {
            var (index, column) = (i, _columns[i]);
            if (column.Title == "") continue;
            var box = Ui.Box(_box, $"Sort {column.Title}", UnityEngine.Color.clear);
            Ui.Place(box, x, Height, column.Width, TitleHeight);
            var title = Ui.Text(box, column.Title, 14f, Look.Text, column.Right ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft);
            title.overflowMode = TextOverflowModes.Ellipsis;
            title.textWrappingMode = TextWrappingModes.NoWrap;
            if (column.FitText) FitText(title, 14f);
            Ui.Fill(title.rectTransform, 0f);

            // On the free side of the title, turned to point up or down.
            var end = Math.Min(column.Width, title.GetPreferredValues(column.Title, column.Width, 0f).x) + 9f;
            var arrow = Ui.Text(box, ">", 14f, Look.Text, TextAlignmentOptions.Center).rectTransform;
            Ui.Place(arrow, 0f, 0f, 14f, 14f);
            arrow.pivot = new Vector2(0.5f, 0.5f);
            arrow.anchoredPosition = new Vector2(column.Right ? column.Width - end : end, -TitleHeight / 2f);

            var button = box.gameObject.AddComponent<Button>();
            button.onClick.AddListener((UnityEngine.Events.UnityAction)(() => Ui.Safely("sorting a table", () =>
            {
                sorting.Pick(index, column.Right);
                rows.Sort();
                mark();
            })));
            mark += () =>
            {
                var here = sorting.Column == index;
                Light(button, title, here ? Look.Text : Look.Soft);
                arrow.gameObject.SetActive(here);
                arrow.localEulerAngles = new Vector3(0f, 0f, sorting.Down ? -90f : 90f);
            };
        }
        mark();
        if (columns.Any(c => c.Title != "")) Advance(TitleHeight);
        return this;
    }

    /// <summary>The rows of a sorted table. They are drawn once, and a click only moves them.</summary>
    private sealed class SortedRows
    {
        private sealed record Line(RectTransform Row, Image Fill, Func<Cell[]> Read)
        {
            internal Cell[] Cells { get; set; } = Array.Empty<Cell>();
        }

        private readonly Sorting _by;
        private readonly Column[] _columns;
        private readonly List<Line> _added = new();
        private readonly List<float> _places = new();
        private List<Line> _shown = new();

        internal SortedRows(Sorting by, Column[] columns) => (_by, _columns) = (by, columns);

        internal void Add(RectTransform row, Image fill, Func<Cell[]> cells)
        {
            var line = new Line(row, fill, cells) { Cells = Numbered(cells()) };
            _added.Add(line);
            _places.Add(row.anchoredPosition.y);
            var at = _shown.FindLastIndex(other => Compare(other, line) <= 0) + 1;
            _shown.Insert(at, line);
            Place(at);
        }

        private Cell[] Numbered(Cell[] cells) => cells.Select((cell, i) =>
            cell.Number == null && _columns[i].Right && double.TryParse(cell.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out var number) ? cell with { Number = number } : cell).ToArray();

        internal void Sort()
        {
            foreach (var line in _added) line.Cells = Numbered(line.Read()); // A check row's texts may have changed.
            _shown = _added.OrderBy(line => line, Comparer<Line>.Create(Compare)).ToList(); // Rows that are equal stay in the order they were added.
            Place(0);
        }

        private void Place(int from)
        {
            for (var i = from; i < _shown.Count; i++)
            {
                _shown[i].Row.anchoredPosition = new Vector2(0f, _places[i]);
                _shown[i].Fill.color = Stripe(i);
            }
        }

        private int Compare(Line one, Line other)
        {
            var (a, b) = (one.Cells[_by.Column], other.Cells[_by.Column]);
            if (a.Number.HasValue != b.Number.HasValue) return a.Number.HasValue ? -1 : 1;
            var order = a.Number is { } x && b.Number is { } y ? x.CompareTo(y) : string.Compare(a.Text, b.Text, StringComparison.CurrentCultureIgnoreCase);
            return _by.Down ? -order : order;
        }
    }

    private static Color Stripe(int row) => row % 2 == 0 ? Look.Row : new Color(0f, 0f, 0f, 0f);

    /// <summary>Gives a text or picture one colour, and its own while the mouse is over the area.</summary>
    private static void Light(Selectable area, Graphic target, Color normal)
    {
        var navigation = area.navigation;
        navigation.mode = Navigation.Mode.None; // Otherwise it stays selected after a click.
        area.navigation = navigation;
        area.targetGraphic = target;
        var colors = area.colors;
        colors.normalColor = colors.selectedColor = normal;
        colors.highlightedColor = colors.pressedColor = UnityEngine.Color.white;
        colors.fadeDuration = 0f;
        area.colors = colors;
    }

    /// <summary>Adds a row to the table.</summary>
    /// <param name="own">Marks it the way the game marks your own team.</param>
    /// <param name="onClick">Runs when the player clicks the row.</param>
    public Panel Row(Cell[] cells, bool own = false, Action? onClick = null)
    {
        if (cells.Length != _columns.Length) throw new ArgumentException($"The table has {_columns.Length} columns, but the row has {cells.Length} cells.", nameof(cells));
        var values = cells;
        var row = RowBox(own, onClick, () => values);
        if (own) cells = cells.Select(cell => cell.Tone == Tone.Soft ? cell with { Tone = Tone.Normal } : cell).ToArray();
        Draw(cells, row, 18f, RowHeight);
        return this;
    }

    /// <summary>A row with a check box in its first column. Supply text cells for the remaining columns.</summary>
    /// <remarks>The text and check mark are read again after each change without rebuilding the panel.</remarks>
    public Panel CheckRow(Func<Cell[]> cells, Func<bool> selected, Action<bool> select, bool enabled = true)
    {
        var first = cells();
        if (first.Length + 1 != _columns.Length) throw new ArgumentException("Leave the first column for the check box.", nameof(cells));
        var row = RowBox(false, null, () => cells().Prepend(new Cell("")).ToArray());
        var labels = new List<TextMeshProUGUI>();
        Draw(first, row, 18f, RowHeight, labels, start: 1);
        var (check, mark) = Ui.Button(row, "Check", "✓", Ui.Kind.Field, () => { select(!selected()); Update(); });
        check.GetComponent<Button>().interactable = enabled;
        Ui.Place(check, 10f, 5f, 30f, 30f);
        Ui.Fill(mark.rectTransform, 0f);
        _updates.Add(DrawValues);
        DrawValues();
        return this;

        void DrawValues()
        {
            mark.text = enabled && selected() ? "✓" : "";
            mark.color = Look.Accent;
            var values = cells();
            for (var i = 0; i < labels.Count; i++)
            {
                labels[i].text = values[i].Text;
                labels[i].color = enabled ? Color(values[i].Tone) : Look.Soft;
            }
        }
    }

    /// <param name="cells">One for every column, read again when the table is sorted.</param>
    private RectTransform RowBox(bool own, Action? onClick, Func<Cell[]> cells)
    {
        var row = Ui.Empty(_box, "Row");
        Ui.Place(row, 0f, Height, _width, RowHeight);
        var fill = row.gameObject.AddComponent<Image>();
        fill.color = Stripe(_rows++);
        _sorted?.Add(row, fill, cells);
        if (own) Ui.Layer(row, "Own", Look.OwnShape ?? Look.FadeRight, Look.Own);
        if (onClick != null) row.gameObject.AddComponent<Button>().onClick.AddListener((UnityEngine.Events.UnityAction)(() => Ui.Safely("a row", onClick)));
        return row;
    }

    private void Draw(Cell[] cells, RectTransform? row, float size, float height, List<TextMeshProUGUI>? labels = null, int start = 0)
    {
        var (x, y) = (10f, row == null ? Height : 0f);
        if (start > 0) x += _columns[0].Width;
        for (var i = 0; i < cells.Length; i++)
        {
            var column = _columns[i + start];
            var (cell, width) = (cells[i], column.Width);
            if (cell.Id != null && labels == null)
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
                var text = Ui.Text(row ?? _box, cell.Text, size, Color(cell.Tone), column.Right ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft);
                text.overflowMode = TextOverflowModes.Ellipsis;
                text.textWrappingMode = TextWrappingModes.NoWrap;
                if (column.FitText) FitText(text, size);
                Ui.Place(text.rectTransform, x, y, width - (column.Right ? 0f : 6f), height);
                labels?.Add(text);
            }
            x += width;
        }
        Advance(height);
    }

    private static void FitText(TMP_Text text, float size)
    {
        text.fontSizeMin = size - 4f;
        text.fontSizeMax = size;
        text.enableAutoSizing = true;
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

    /// <summary>A line through numbers over time. The number of a point is shown while the mouse is over it.</summary>
    /// <param name="points">From oldest to newest. An empty label is left out below the graph.</param>
    /// <param name="format">How a number is written at the side.</param>
    /// <param name="lowIsBest">For places, where 1 belongs at the top.</param>
    /// <param name="others">Other teams to compare with, in their own colours and with their logos on the right. Their lines end at the same point, and may start later.</param>
    /// <param name="team">The id of the team the graph itself is about, for its logo beside the others.</param>
    public Panel Graph(IReadOnlyList<(string Label, double Value)> points, Func<double, string>? format = null, bool lowIsBest = false, float height = 60f, IEnumerable<(string Team, IReadOnlyList<double> Values)>? others = null, string? team = null)
    {
        if (points.Count < 2) return Note("The graph starts once there are two results.");
        const float side = 44f, foot = 20f, pad = 10f;
        var write = format ?? (v => v.ToString("0"));
        var lines = (others ?? Array.Empty<(string, IReadOnlyList<double>)>()).Where(o => o.Values.Count > 0).Select(o => (o.Team, Values: o.Values.Skip(Math.Max(0, o.Values.Count - points.Count)).ToList())).ToList();
        var all = lines.SelectMany(line => line.Values).Concat(points.Select(p => p.Value)).ToList();
        var (low, high) = (all.Min(), all.Max());
        if (high - low < 1e-9) (low, high) = (low - 1, high + 1);
        const float logo = 20f;
        var (width, tall) = (_width - side - pad - (lines.Count > 0 ? logo + 4f : 0f), height - pad);
        Vector2 At(int i, double value)
        {
            var share = (float)((value - low) / (high - low));
            return new Vector2(side + width * i / (points.Count - 1), pad + tall * (lowIsBest ? share : 1f - share));
        }

        var area = Ui.Empty(_box, "Graph");
        Ui.Place(area, 0f, Height, _width, height + foot + pad);
        foreach (var (value, y) in new[] { (lowIsBest ? low : high, pad), (lowIsBest ? high : low, pad + tall) })
        {
            Ui.Rule(area, side, y, width);
            Ui.Place(Ui.Text(area, write(value), 13f, Look.Soft).rectTransform, 0f, y - 10f, side, 20f);
        }
        foreach (var line in lines) Line(line.Values, TeamColor(line.Team), 2f);
        Line(points.Select(p => p.Value).ToList(), Look.Graph, 3f);
        for (var i = 0; i < points.Count; i++)
            if (points[i].Label != "") Ui.Place(Ui.Text(area, points[i].Label, 13f, Look.Soft, TextAlignmentOptions.Center).rectTransform, At(i, low).x - 30f, pad + tall + 4f, 60f, foot);
        var last = At(points.Count - 1, points[^1].Value);
        Ui.Place(Ui.Layer(area, "Now", Look.Rounded(4), Look.Text), last.x - 3f, last.y - 3f, 6f, 6f);
        if (lines.Count > 0)
        {
            var ends = lines.Select(l => (l.Team, At(points.Count - 1, l.Values[^1]).y)).ToList();
            if (team != null) ends.Add((team, last.y));
            ends = ends.OrderBy(e => e.y).ToList();
            // Teams can be level. Their logos then go below each other, and all move up if that runs off the bottom.
            var at = new float[ends.Count];
            for (var i = 0; i < at.Length; i++) at[i] = Math.Max(ends[i].y, i == 0 ? 0f : at[i - 1] + logo);
            for (var (i, most) = (at.Length - 1, pad + tall); i >= 0; i--, most -= logo) at[i] = Math.Min(at[i], most);
            for (var i = 0; i < at.Length; i++)
            {
                var picture = Ui.Empty(area, "Logo");
                Ui.Place(picture, side + width + 8f, at[i] - logo / 2f + 1f, logo - 2f, logo - 2f);
                var image = picture.gameObject.AddComponent<Image>();
                (image.preserveAspect, image.raycastTarget) = (true, false);
                picture.gameObject.AddComponent<ImageLoader>().Init(ends[i].Team, ImageLoaderType.TEAM, false);
            }
        }

        var step = width / (points.Count - 1);
        for (var i = 0; i < points.Count && step >= 8f; i++) // Closer together, nobody could point at one.
        {
            var (at, value) = (At(i, points[i].Value), write(points[i].Value));
            var dot = Ui.Layer(area, "Point", Look.Rounded(4), Look.Text);
            Ui.Place(dot, at.x - 4f, at.y - 4f, 8f, 8f);
            var tip = Ui.Layer(area, "Value", Look.Box(4), Look.Field);
            var text = Ui.Text(tip, points[i].Label == "" ? value : $"{points[i].Label}: {value}", 14f, Look.Text, TextAlignmentOptions.Center);
            text.textWrappingMode = TextWrappingModes.NoWrap;
            var wide = Math.Min(_width, text.GetPreferredValues(text.text, _width, 0f).x + 16f);
            Ui.Place(tip, Mathf.Clamp(at.x - wide / 2f, 0f, _width - wide), at.y < 30f ? at.y + 8f : at.y - 30f, wide, 22f);
            Ui.Fill(text.rectTransform, 0f);
            text.ForceMeshUpdate(false, false); // Letters from another font are parts of their own, and have to exist before the text is hidden.

            var (from, to) = (Math.Max(0f, at.x - step / 2f), Math.Min(_width, at.x + step / 2f));
            var reach = Ui.Empty(area, "Reach");
            Ui.Place(reach, from, 0f, to - from, height + foot);
            ShowUnderMouse(reach, dot.GetComponent<Image>(), tip.GetComponent<Image>(), text);
        }
        Advance(height + foot + pad);
        return this;

        // Many clubs are black or dark blue, which nobody could see here.
        static Color TeamColor(string id)
        {
            var hex = DataTeams.Get(id)?.HexColor;
            if (string.IsNullOrEmpty(hex) || !ColorUtility.TryParseHtmlString(hex.StartsWith("#") ? hex : "#" + hex, out var color)) return Look.Soft with { a = 0.6f };
            UnityEngine.Color.RGBToHSV(color, out var hue, out var strength, out var light);
            return UnityEngine.Color.HSVToRGB(hue, Math.Min(strength, 0.75f), Math.Max(light, 0.75f)) with { a = 0.75f };
        }

        void Line(IReadOnlyList<double> values, Color color, float thick)
        {
            for (var i = 1; i < values.Count; i++)
            {
                var skip = points.Count - values.Count;
                var (from, to) = (At(skip + i - 1, values[i - 1]), At(skip + i, values[i]));
                var line = Ui.Layer(area, "Line", Look.SoftLine, color);
                Ui.Place(line, from.x, from.y, Vector2.Distance(from, to) + 1f, thick);
                line.pivot = new Vector2(0f, 0.5f);
                line.localEulerAngles = new Vector3(0f, 0f, Mathf.Atan2(from.y - to.y, to.x - from.x) * Mathf.Rad2Deg);
            }
        }
    }

    /// <summary>For mods built with 0.11.2 or older.</summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public Panel Graph(IReadOnlyList<(string Label, double Value)> points, Func<double, string>? format, bool lowIsBest, float height) => Graph(points, format, lowIsBest, height, null, null);

    /// <summary>
    /// Hides these until the mouse is over the area. An area can light only one thing, but the mouse also enters every area around the one it
    /// is over, so there is one for each, inside each other.
    /// </summary>
    private static void ShowUnderMouse(RectTransform area, params Graphic[] shown)
    {
        foreach (var graphic in shown)
        {
            var inner = Ui.Empty(area, "Hover");
            Ui.Fill(inner, 0f);
            Light(inner.gameObject.AddComponent<Selectable>(), graphic, UnityEngine.Color.clear);
            area = inner;
        }
        area.gameObject.AddComponent<Image>().color = UnityEngine.Color.clear; // Clear, but it catches the mouse.
    }

    /// <summary>Upright bars next to each other, such as the prize money of each month. The number is above the bar and the label below. Negative numbers hang down in red.</summary>
    /// <param name="bars">From left to right. About twelve fit on a page of the menu and six on Home.</param>
    /// <param name="format">How a number is written.</param>
    /// <param name="height">From the top of the highest bar to the bottom of the lowest.</param>
    public Panel BarChart(IReadOnlyList<(string Label, double Value)> bars, Func<double, string>? format = null, float height = 100f)
    {
        if (bars.Count == 0) return this;
        const float line = 20f;
        var (low, high) = (Math.Min(0, bars.Min(b => b.Value)), Math.Max(0, bars.Max(b => b.Value)));
        if (high - low < 1e-9) high = 1;
        var scale = height / (high - low);
        var (zero, foot) = (line + (float)(high * scale), line + height + (low < 0 ? line : 0f));
        var step = _width / bars.Count;
        var wide = Math.Min(60f, step * 0.6f);

        var area = Ui.Empty(_box, "BarChart");
        Ui.Place(area, 0f, Height, _width, foot + line);
        for (var i = 0; i < bars.Count; i++)
        {
            var (label, value) = bars[i];
            var tall = Math.Max(1f, (float)(Math.Abs(value) * scale));
            var bar = Ui.Layer(area, "Bar", Look.Box(4), value < 0 ? Look.Bad with { a = 0.7f } : Look.Bar);
            Ui.Place(bar, i * step + (step - wide) / 2f, value < 0 ? zero : zero - tall, wide, tall);
            Write((format ?? (v => v.ToString("0")))(value), Look.Text, value < 0 ? zero + tall : zero - tall - line);
            Write(label, Look.Soft, foot);

            void Write(string what, Color color, float y)
            {
                var text = Ui.Text(area, what, 14f, color, TextAlignmentOptions.Center);
                text.overflowMode = TextOverflowModes.Ellipsis;
                text.textWrappingMode = TextWrappingModes.NoWrap;
                Ui.Place(text.rectTransform, i * step, y, step, line);
            }
        }
        Ui.Rule(area, 0f, zero, _width);
        Advance(foot + line, Gap);
        return this;
    }

    /// <summary>A button in the middle. If it changes what the panel shows, draw that again yourself, for example with <see cref="ModMenu.Refresh"/>.</summary>
    public Panel Button(string caption, Action onClick)
    {
        const float height = 40f;
        var (button, text) = Ui.Button(_box, caption, caption, Ui.Kind.Main, () => { onClick(); Update(); });
        var width = Math.Min(_width, Math.Max(160f, text.GetPreferredValues(text.text, _width, 0f).x + 40f));
        Ui.Place(button, (_width - width) / 2f, Height + Gap, width, height);
        Advance(Gap + height, Gap);
        return this;
    }

    /// <summary>Leaves some space.</summary>
    public Panel Space(float height = Gap) { Advance(height); return this; }

    internal static Color Color(Tone tone) => tone switch { Tone.Good => Look.Accent, Tone.Bad => Look.Bad, Tone.Soft => Look.Soft, _ => Look.Text };
}
