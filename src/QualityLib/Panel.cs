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
    internal bool IsLogoKey { get; init; }
    internal Sprite? Sprite { get; init; }
    internal bool IsPortrait { get; init; }
    internal bool HasPicture => Id != null || Sprite != null;
    /// <summary>The top 20 place to write on the plain medal, or 0.</summary>
    internal int Medal { get; init; }

    /// <summary>What a <see cref="Panel.SortedTable"/> sorts this cell by, for a text such as "$1,200". Plain numbers in a column to the right don't need it.</summary>
    public double? Number { get; init; }

    /// <summary>A smaller second line, such as the full name under a nick. Only in a <see cref="NativeTable"/>.</summary>
    public string? Below { get; init; }

    /// <summary>A colour of your own for the text, in place of the one from <see cref="Tone"/>. Only in a <see cref="NativeTable"/>.</summary>
    public Color? Ink { get; init; }

    public static implicit operator Cell(string text) => new(text);
    public static Cell Team(string id) => new("") { Id = id, Picture = ImageLoaderType.TEAM };
    public static Cell Player(string id) => new("") { Id = id, Picture = ImageLoaderType.PLAYER };

    /// <summary>
    /// The same, for one of your five in a panel from <see cref="HomePanels.AddInsteadOfOrganization"/>. While that takes the place of the
    /// game's portraits, it also has the colour of a portrait's ring beside it, and the game's menu on a right-click.
    /// </summary>
    public static Cell Portrait(string id) => Player(id) with { IsPortrait = true };

    /// <summary>A country's flag, by the name in <c>DataUser.Country</c>.</summary>
    public static Cell Flag(string country) => new("") { Id = country, Picture = ImageLoaderType.FLAG };

    /// <summary>A tournament's logo by its key, as in <see cref="Honour.LogoKey"/>. Unlike its id, that works for past years without opening them.</summary>
    public static Cell TournamentLogo(string logoKey) => new("") { Id = logoKey, Picture = ImageLoaderType.TOURNAMENT, IsLogoKey = true };

    /// <summary>The game's badge for a top 20 place or an MVP award, or the tournament's logo for a title.</summary>
    public static Cell Honour(Honour honour) =>
        Honours.Badge(honour.Kind, honour.Place) is { } badge ? new("") { Sprite = badge, Medal = honour.Kind == HonourKind.Top20 && honour.Place > 3 ? honour.Place : 0 }
        : honour.LogoKey != "" ? TournamentLogo(honour.LogoKey)
        : new(honour.Kind == HonourKind.Top20 ? $"#{honour.Place}" : "");

    /// <summary>A picture from inside your mod's DLL, as for <see cref="NativeUi.Picture(Transform, System.Reflection.Assembly, string)"/>.</summary>
    /// <param name="from">Your mod, as in <c>typeof(Plugin).Assembly</c>.</param>
    /// <param name="name">Its <c>LogicalName</c> in your project file.</param>
    public static Cell Embedded(System.Reflection.Assembly from, string name) => new("") { Sprite = NativeUi.Load(from, name) };

    /// <summary>A rating with two decimals, green from 1.05 and red below 0.95.</summary>
    public static Cell Rating(double rating) => new(rating.ToString("0.00", Translations.Culture), RatingTone(rating)) { Number = rating };

    internal static Tone RatingTone(double rating) => rating >= 1.05 ? Tone.Good : rating < 0.95 ? Tone.Bad : Tone.Normal;
}

/// <summary>A column of a table. Numbers read best to the right. Give one column no width and it gets the space that is left.</summary>
public readonly record struct Column(string Title, float Width = 0f, bool Right = false)
{
    /// <summary>Lets long text use a smaller font before it is shortened.</summary>
    public bool FitText { get; init; }
}

/// <summary>One point of a graph in a <see cref="Panel"/>, for a long history. An empty label is left out below the graph.</summary>
public readonly partial record struct GraphPoint(string Label, double Value)
{
    /// <summary>Shown while the mouse is over the point, on as many lines as you like. Without it, that is the label and the number.</summary>
    public string? Tip { get; init; }

    /// <summary>Draws a line from top to bottom here, for example at each new year.</summary>
    public bool Mark { get; init; }

    /// <summary>Makes the line paler up to the next point, for numbers that are less exact.</summary>
    public bool Faint { get; init; }
}

/// <summary>A bar that shows how someone compares with the rest, for <see cref="Panel.StatBars"/>.</summary>
/// <param name="Average">Where the mark is.</param>
/// <param name="Low">The number at the left end. For numbers where low is best, such as deaths, give the highest one here.</param>
/// <param name="High">The number at the right end.</param>
/// <param name="Text">How the number is written.</param>
public readonly record struct StatBar(string Label, double Value, double Average, double Low, double High, string Text)
{
    /// <summary>A short text below the bar, such as "average 0.68". Only shown when there is more than one column.</summary>
    public string Compared { get; init; } = "";

    /// <summary>Clearly better or worse than the average, seen over the whole bar, or neither.</summary>
    internal Tone Tone => (Share(Value) - Share(Average)) switch { > 0.05 => Tone.Good, < -0.05 => Tone.Bad, _ => Tone.Normal };

    internal double Share(double value) => Math.Abs(High - Low) < 1e-9 ? 0.5 : Math.Clamp((value - Low) / (High - Low), 0, 1);
}

/// <summary>One row of <see cref="Panel.Results"/>, seen from one team.</summary>
/// <param name="RivalId">The id of the other team.</param>
/// <param name="Event">The tournament, or nothing if you don't know it.</param>
public sealed record MatchResult(DateTime Date, string RivalId, int Score, int RivalScore, string Event = "")
{
    /// <summary>A player's rating in the match.</summary>
    public double? Rating { get; init; }

    /// <summary>What a player did in the match. Adds a column for kills and deaths and one for damage per round.</summary>
    public PlayerStats? Stats { get; init; }

    /// <summary>Runs when the player clicks the row.</summary>
    public Action? OnClick { get; init; }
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
public sealed partial class Panel
{
    internal const float RowHeight = 40f;
    private const float TitleHeight = 26f, Gap = 10f;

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
            var (rect, text) = Ui.Button(_box, caption, caption, Ui.Kind.Side, () => { run(); Update(); });
            Ui.Shrink(text);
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
        Draw(columns.Select(c => new Cell(c.Title, Look.IsGame ? Tone.Normal : Tone.Soft)).ToArray(), Titles(), 14f, TitleHeight);
        return this;
    }

    /// <summary>What the titles of a table are on. The game has a dark strip there.</summary>
    private RectTransform Titles()
    {
        var strip = Ui.Layer(_box, "Titles", null!, Look.IsGame ? Look.Input : UnityEngine.Color.clear);
        Ui.Place(strip, 0f, Height, _width, TitleHeight);
        return strip;
    }

    private void Start(Column[] columns)
    {
        _columns = Spread(columns, _width);
        (_rows, _sorted) = (0, null);
    }

    /// <summary>Gives the columns without a width the space that is left.</summary>
    internal static Column[] Spread(Column[] columns, float width)
    {
        var free = (width - 20f - columns.Where(c => c.Width > 0f).Sum(c => c.Width)) / Math.Max(1, columns.Count(c => c.Width <= 0f));
        return columns.Select(c => c.Width > 0f ? c : c with { Width = free }).ToArray();
    }

    /// <summary>
    /// Starts a table the player sorts with a click on a title. Add the rows in any order. Cells without a number, such as "-", stay below
    /// the ones that have one.
    /// </summary>
    /// <param name="sorting">What it is sorted by. Keep it in a field.</param>
    public Panel SortedTable(Sorting sorting, params Column[] columns)
    {
        CheckSorting(sorting, columns.Length);
        Start(columns);
        var rows = _sorted = new SortedRows(sorting, _columns);
        SortedTitles(sorting, rows.Sort);
        return this;
    }

    private static void CheckSorting(Sorting sorting, int columns)
    {
        if (sorting.Column < 0 || sorting.Column >= columns) throw new ArgumentException($"The table has {columns} columns, so it can't be sorted by column {sorting.Column}.", nameof(sorting));
    }

    /// <summary>The titles of the table that was started, with an arrow at the one it is sorted by.</summary>
    /// <param name="sort">Runs after a click on a title.</param>
    private void SortedTitles(Sorting sorting, Action sort)
    {
        var columns = _columns;
        Action mark = () => { };
        var x = 10f;
        var strip = columns.Any(c => c.Title != "") ? Titles() : _box;
        for (var i = 0; i < columns.Length; x += columns[i++].Width)
        {
            var (index, column) = (i, columns[i]);
            if (column.Title == "") continue;
            var box = Ui.Box(strip, $"Sort {column.Title}", UnityEngine.Color.clear);
            Ui.Place(box, x, 0f, column.Width, TitleHeight);
            var title = Ui.Text(box, column.Title, 14f, Look.Text, column.Right ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft);
            title.overflowMode = TextOverflowModes.Ellipsis;
            title.textWrappingMode = TextWrappingModes.NoWrap;
            Ui.Shrink(title);
            if (column.FitText) FitText(title, 14f);
            Ui.Fill(title.rectTransform, 0f);
            // A title on the right gets smaller sooner, so the arrow never reaches into the column before it.
            var room = column.Right ? column.Width - 14f : column.Width;
            if (column.Right) title.rectTransform.offsetMin = new Vector2(14f, 0f);

            // On the free side of the title, turned to point up or down.
            var end = Math.Min(room, title.GetPreferredValues(column.Title, column.Width, 0f).x) + 9f;
            var arrow = Ui.Text(box, ">", 14f, Look.Text, TextAlignmentOptions.Center).rectTransform;
            Ui.Place(arrow, 0f, 0f, 14f, 14f);
            arrow.pivot = new Vector2(0.5f, 0.5f);
            arrow.anchoredPosition = new Vector2(column.Right ? column.Width - end : end, -TitleHeight / 2f);

            var button = box.gameObject.AddComponent<Button>();
            button.onClick.AddListener((UnityEngine.Events.UnityAction)(() => Ui.Safely("sorting a table", () =>
            {
                sorting.Pick(index, column.Right);
                sort();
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
    }

    /// <summary>The rows of a sorted table. They are drawn once, and a click only moves them.</summary>
    internal sealed class SortedRows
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

        private readonly Func<int, Color> _stripe;

        internal SortedRows(Sorting by, Column[] columns, Func<int, Color>? stripe = null) => (_by, _columns, _stripe) = (by, columns, stripe ?? Stripe);

        internal void Add(RectTransform row, Image fill, Func<Cell[]> cells)
        {
            var line = new Line(row, fill, cells) { Cells = Numbered(cells(), _columns) };
            _added.Add(line);
            _places.Add(row.anchoredPosition.y);
            var at = _shown.FindLastIndex(other => Compare(other, line) <= 0) + 1;
            _shown.Insert(at, line);
            Place(at);
        }

        internal static Cell[] Numbered(Cell[] cells, Column[] columns) => cells.Select((cell, i) =>
            cell.Number == null && columns[i].Right && double.TryParse(cell.Text, NumberStyles.Number, Translations.Culture, out var number) ? cell with { Number = number } : cell).ToArray();

        internal void Clear()
        {
            _added.Clear();
            _places.Clear();
            _shown.Clear();
        }

        internal void Sort()
        {
            foreach (var line in _added) line.Cells = Numbered(line.Read(), _columns); // A check row's texts may have changed.
            _shown = _added.OrderBy(line => line, Comparer<Line>.Create(Compare)).ToList(); // Rows that are equal stay in the order they were added.
            Place(0);
        }

        private void Place(int from)
        {
            for (var i = from; i < _shown.Count; i++)
            {
                _shown[i].Row.anchoredPosition = new Vector2(0f, _places[i]);
                _shown[i].Fill.color = _stripe(i);
            }
        }

        private int Compare(Line one, Line other) => Compare(one.Cells[_by.Column], other.Cells[_by.Column], _by.Down);

        internal static int Compare(Cell a, Cell b, bool down)
        {
            if (a.Number.HasValue != b.Number.HasValue) return a.Number.HasValue ? -1 : 1;
            var order = a.Number is { } x && b.Number is { } y ? x.CompareTo(y) : string.Compare(a.Text, b.Text, ignoreCase: true, Translations.Culture);
            return down ? -order : order;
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

    /// <summary>A row with room for more below it. What is drawn there can reach up behind the row, and is cut off at the edges.</summary>
    /// <param name="height">With the row.</param>
    /// <param name="draw">Gets all of the room, and the row at the top of it.</param>
    internal Panel TallRow(Cell[] cells, bool own, Action onClick, float height, Action<RectTransform, RectTransform> draw)
    {
        var box = RowBox(own, null, () => cells);
        box.name = "TallRow";
        Ui.SetHeight(box, height);
        box.gameObject.AddComponent<RectMask2D>();
        new Panel(box, _width) { _columns = _columns }.Row(cells, onClick: onClick);
        var row = box.GetChild(box.childCount - 1).GetComponent<RectTransform>();
        row.GetComponent<Image>().color = UnityEngine.Color.clear;
        draw(box, row);
        row.SetAsLastSibling();
        Advance(height);
        return this;
    }

    /// <summary>
    /// Many rows of a table that starts above what the player sees, such as in a <see cref="Scroll"/>. The first ones are there at once, and the
    /// rest come a few in every frame. The room for all of them is there from the start. In a <see cref="SortedTable"/> all come at once.
    /// </summary>
    /// <param name="draw">Gets the number of the row, counted from 0, and draws exactly one <see cref="Row"/> on the panel it gets.</param>
    public Panel Rows(int count, Action<Panel, int> draw)
    {
        const int first = 15;
        var now = _sorted == null ? Math.Min(count, first) : count;
        for (var i = 0; i < now; i++) draw(this, i);
        if (now >= count) return this;
        var rest = new Panel(_box, _width, _changed) { _columns = _columns, _rows = _rows, ContentHeight = Height };
        Waiting.Add((rest, now, count, draw));
        _updates.Add(rest.Refresh);
        _rows += count - now;
        Advance((count - now) * RowHeight);
        return this;
    }

    private static readonly List<(Panel On, int Next, int Count, Action<Panel, int> Draw)> Waiting = new();

    /// <summary>Draws a few of the rows that are left. They end with the page they are on.</summary>
    internal static void DrawWaiting()
    {
        const int each = 4;
        for (var at = Waiting.Count - 1; at >= 0; at--)
        {
            var (on, next, count, draw) = Waiting[at];
            Waiting.RemoveAt(at); // For good if one fails.
            if (on._box == null) continue;
            var end = Math.Min(count, next + each);
            for (var i = next; i < end; i++) draw(on, i);
            if (end < count) Waiting.Add((on, end, count, draw));
        }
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
        var check = NativeUi.Toggle(row, "", enabled && selected(), on => { select(on); Update(); }).Place(2f, 0f, 40f, RowHeight);
        check.Rect.name = "Check";
        check.Enabled = enabled;
        if (Look.IsGame) check.Rect.GetComponentInChildren<Toggle>(true).image.color = UnityEngine.Color.white with { a = 0.16f }; // The game's dark box can't be seen on a dark row.
        _updates.Add(DrawValues);
        DrawValues();
        return this;

        void DrawValues()
        {
            check.Value = enabled && selected();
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
            if (cell.HasPicture && labels == null)
            {
                var side = Math.Min(height - 8f, width - 4f);
                Picture(row ?? _box, cell, x, y + (height - side) / 2f, side);
                if (cell.IsPortrait && HomePanels.RingOf(cell.Id!) is { } ring) Ui.Place(Ui.Layer(row ?? _box, "State", null!, ring), x - 6f, y + (height - side) / 2f, 3f, side);
            }
            else
            {
                var text = Ui.Text(row ?? _box, cell.Text, size, Color(cell.Tone), column.Right ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft);
                text.overflowMode = TextOverflowModes.Ellipsis;
                text.textWrappingMode = TextWrappingModes.NoWrap;
                Ui.Shrink(text);
                if (column.FitText) FitText(text, size);
                Ui.Place(text.rectTransform, x, y, width - (column.Right ? 0f : 6f), height);
                labels?.Add(text);
            }
            x += width;
        }
        Advance(height);
    }

    internal static void FitText(TMP_Text text, float size)
    {
        text.fontSizeMin = size - 4f;
        text.fontSizeMax = size;
        text.enableAutoSizing = true;
    }

    /// <summary>A logo, flag, badge or photo in a square.</summary>
    /// <param name="whole">Shows all of a player's photo. Otherwise only the face, as nothing else is readable in a row.</param>
    public static void Picture(Transform parent, Cell cell, float x, float y, float side, bool whole = false)
    {
        var picture = Ui.Empty(parent, "Picture");
        Ui.Place(picture, x, y, side, side);
        if (cell.Picture == ImageLoaderType.PLAYER && cell.Id != null && !whole)
        {
            // Photos show people down to the waist.
            picture.gameObject.AddComponent<RectMask2D>();
            var photo = Ui.Empty(picture, "Photo");
            Ui.Place(photo, -side * 0.6f, 0f, side * 2.2f, side * 2.2f);
            picture = photo;
        }
        var image = picture.gameObject.AddComponent<Image>();
        // The game's menu on a right-click needs a picture that catches the mouse. A left click still goes to the row.
        Show(image, cell);
        image.raycastTarget = cell.IsPortrait && HomePanels.IsInPlace;
    }

    internal static void Show(Image image, Cell cell)
    {
        (image.preserveAspect, image.raycastTarget) = (true, false);
        if (cell.Sprite != null)
        {
            image.sprite = cell.Sprite;
            if (cell.Medal > 0) Honours.Number(image, cell.Medal);
            return;
        }
        var loader = image.gameObject.AddComponent<ImageLoader>();
        if (cell.IsLogoKey) loader.InitTournamentByLogoKey(cell.Id);
        else loader.Init(cell.Id, cell.Picture, false);
    }

    /// <summary>The top of a page about one player or team: a large picture, a name, and a few facts beside each other.</summary>
    /// <param name="picture">Such as <see cref="Cell.Player"/>.</param>
    /// <param name="facts">What it is, and the fact. A picture can have a text next to it: <c>Cell.Team(team.Id) with { Text = team.Name }</c>.</param>
    public Panel Profile(Cell picture, string name, params (string Label, Cell Value)[] facts) => Profile(picture, name, facts.Length, facts);

    /// <summary>A profile with up to the given number of facts on each line.</summary>
    public Panel Profile(Cell picture, string name, int factsPerRow, params (string Label, Cell Value)[] facts)
    {
        const float side = 130f, pad = 20f, icon = 26f, row = 57f;
        var columns = Math.Max(1, Math.Min(factsPerRow, facts.Length));
        var height = side + Gap + row * Math.Max(0, (facts.Length - 1) / columns);
        var box = Ui.Layer(_box, "Profile", Look.Box(6), Look.Tile);
        Ui.Place(box, 0f, Height, _width, height);
        Picture(box, picture, Gap, Gap / 2f, side, whole: true);
        var left = side + Gap + pad;
        var title = Ui.Text(box, name, 28f, Look.Text);
        title.fontStyle = FontStyles.Bold;
        Ui.Place(title.rectTransform, left, 16f, _width - left - pad, 36f);
        var step = (_width - left - pad) / columns;
        var gutter = Math.Min(pad, step / 8f);
        for (var i = 0; i < facts.Length; i++)
        {
            var (label, value) = facts[i];
            var (x, y) = (left + i % columns * step, i / columns * row);
            var caption = Ui.Text(box, label, 14f, Look.Soft);
            caption.overflowMode = TextOverflowModes.Ellipsis;
            caption.textWrappingMode = TextWrappingModes.Normal;
            FitText(caption, 14f);
            Ui.Place(caption.rectTransform, x, y + 59f, step - gutter, 29f);
            var from = value.HasPicture ? icon + 8f : 0f;
            if (value.HasPicture) Picture(box, value, x, y + 90f, icon);
            var text = Ui.Text(box, value.Text, 18f, Color(value.Tone));
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            FitText(text, 18f);
            Ui.Place(text.rectTransform, x + from, y + 88f, step - gutter - from, 30f);
        }
        Advance(height, Gap);
        return this;
    }

    /// <summary>What someone has won, on one line: a picture, how often, and what it is. Draws nothing if there is nothing to show.</summary>
    /// <param name="trophies">About six fit on a page.</param>
    /// <param name="onClick">What a click on one does, with its number from 0, or null.</param>
    public Panel Trophies(IReadOnlyList<(Cell Picture, int Count, string Label)> trophies, Action<int>? onClick = null)
    {
        if (trophies.Count == 0) return this;
        const float height = 66f, side = 46f;
        var width = Math.Min(260f, (_width - Gap * (trophies.Count - 1)) / trophies.Count);
        var narrow = trophies.Count > 6; // A label then has two lines, so that none is cut off.
        for (var i = 0; i < trophies.Count; i++)
        {
            var (picture, count, label) = trophies[i];
            var box = Ui.Layer(_box, "Trophy", Look.Box(6), Look.Tile);
            Ui.Place(box, i * (width + Gap), Height, width, height);
            if (onClick != null)
            {
                var at = i;
                box.GetComponent<Image>().raycastTarget = true;
                box.gameObject.AddComponent<Button>().onClick.AddListener((UnityEngine.Events.UnityAction)(() => Ui.Safely("a trophy", () => onClick(at))));
            }
            if (picture.HasPicture) Picture(box, picture, Gap, (height - side) / 2f, side);
            else Ui.Place(Ui.Text(box, picture.Text, 20f, Look.Text, TextAlignmentOptions.Center).rectTransform, Gap, 0f, side, height);
            var left = side + Gap * 2f;
            var number = Ui.Text(box, $"{count}", 24f, Look.Text);
            number.fontStyle = FontStyles.Bold;
            Ui.Place(number.rectTransform, left, narrow ? 1f : 6f, width - left, narrow ? 28f : 30f);
            var text = Ui.Text(box, label, 14f, Look.Soft);
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.textWrappingMode = narrow ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            if (narrow) FitText(text, 14f);
            else Ui.Shrink(text);
            Ui.Place(text.rectTransform, left, narrow ? 29f : 36f, width - left - 6f, narrow ? 36f : 20f);
        }
        Advance(height, Gap);
        return this;
    }

    /// <summary>People beside each other, each with a large photo, such as a team's line-up.</summary>
    /// <param name="people">Picture, name, a text of one or two lines below it, and what a click does, or null. About five fit on a page.</param>
    public Panel Photos(IReadOnlyList<(Cell Picture, string Name, string Text, Action? OnClick)> people)
    {
        if (people.Count == 0) return this;
        const float side = 130f, height = 212f;
        var width = Math.Min(260f, (_width - Gap * (people.Count - 1)) / people.Count);
        for (var i = 0; i < people.Count; i++)
        {
            var (picture, name, about, onClick) = people[i];
            var box = Ui.Layer(_box, "Person", Look.Box(6), Look.Tile);
            Ui.Place(box, i * (width + Gap), Height, width, height);
            if (onClick != null)
            {
                box.GetComponent<Image>().raycastTarget = true;
                box.gameObject.AddComponent<Button>().onClick.AddListener((UnityEngine.Events.UnityAction)(() => Ui.Safely("a photo", onClick)));
            }
            var photo = Math.Min(side, width);
            Picture(box, picture, (width - photo) / 2f, Gap / 2f + side - photo, photo, whole: true);
            Write(name, 20f, Look.Text, side + 10f, 26f).fontStyle = FontStyles.Bold;
            Write(about, 14f, Look.Soft, side + 36f, 40f);

            TextMeshProUGUI Write(string what, float size, Color color, float y, float tall)
            {
                var text = Ui.Text(box, what, size, color, TextAlignmentOptions.Top);
                text.overflowMode = TextOverflowModes.Ellipsis;
                text.textWrappingMode = TextWrappingModes.NoWrap;
                Ui.Shrink(text);
                Ui.Place(text.rectTransform, 6f, y, width - 12f, tall);
                return text;
            }
        }
        Advance(height, Gap);
        return this;
    }

    /// <summary>The game's own dropdown, for a list too long for <see cref="Tabs"/>. Draw the page again when it changes.</summary>
    /// <param name="current">The chosen one, counted from 0.</param>
    /// <param name="pick">Gets the number of the one the player picked.</param>
    public Panel Dropdown(IReadOnlyList<string> choices, int current, Action<int> pick)
    {
        NativeUi.Dropdown(_box, choices, current, at => { pick(at); Update(); }).Place(0f, Height, 280f, RowHeight);
        Advance(RowHeight, Gap);
        return this;
    }

    /// <summary>Parts beside each other in one frame, such as a card about a player. It gets as high as the highest of them.</summary>
    /// <param name="columns">How wide each is compared with the others, and what fills it.</param>
    public Panel Card(params (float Width, Action<Panel> Draw)[] columns)
    {
        const float pad = 14f;
        return Beside(Ui.Layer(_box, "Card", Look.Box(6), Look.Tile), pad, pad, columns, out _);
    }

    /// <param name="pad">Around all of them.</param>
    /// <param name="between">From one to the next.</param>
    /// <param name="again">Draws one of them again, and says whether it still fits.</param>
    private Panel Beside(RectTransform frame, float pad, float between, (float Width, Action<Panel> Draw)[] columns, out Func<int, bool> again)
    {
        var (free, all) = (_width - pad * 2f - between * (columns.Length - 1), columns.Sum(c => c.Width));
        var (x, height) = (pad, 0f);
        var (boxes, panels) = (new RectTransform[columns.Length], new Panel[columns.Length]);
        for (var i = 0; i < columns.Length; i++)
        {
            var (at, width) = (i, free * columns[i].Width / all);
            boxes[i] = Ui.Empty(frame, "Column");
            Fill(i, x, width);
            _updates.Add(() => panels[at].Refresh());
            height = Math.Max(height, panels[i].ContentHeight);
            x += width + between;
        }
        Ui.Place(frame, 0f, Height, _width, height + pad * 2f);
        Advance(height + pad * 2f, Gap);
        again = at =>
        {
            if (boxes[at] == null) return true; // Gone with the page.
            ModPages.Clear(boxes[at]);
            Fill(at, boxes[at].anchoredPosition.x, panels[at]._width);
            return panels[at].ContentHeight <= height + 0.5f;
        };
        return this;

        void Fill(int at, float left, float width)
        {
            var panel = panels[at] = new Panel(boxes[at], width, Update);
            columns[at].Draw(panel);
            Ui.Place(boxes[at], left, pad, width, panel.ContentHeight);
        }
    }

    /// <summary>Tabs on one line. Keep the number of the open one in a field, and draw the page again when it changes.</summary>
    /// <param name="current">The open one, counted from 0.</param>
    /// <param name="pick">Gets the number of the one the player clicked.</param>
    public Panel Tabs(IReadOnlyList<string> names, int current, Action<int> pick)
    {
        NativeUi.Tabs(_box, names, current, at => { pick(at); Update(); }, again: true).Place(0f, Height);
        Ui.Rule(_box, 0f, Height + RowHeight, _width);
        Advance(RowHeight + 1f, Gap);
        return this;
    }

    /// <summary>Finished matches of one team or player, with the score green for a win. The tournament and the rating only have a column if a match has one.</summary>
    /// <param name="results">In the order to show them.</param>
    public Panel Results(IReadOnlyList<MatchResult> results)
    {
        var (events, numbers, ratings) = (results.Any(r => r.Event != ""), results.Any(r => r.Stats != null), results.Any(r => r.Rating != null));
        var columns = new List<Column> { new(T("Date"), 130f), new("", 44f), new(T("Opponent")) };
        if (events) columns.Add(new(T("Tournament")));
        if (numbers) columns.AddRange(new Column[] { new(T("K-D"), 80f, Right: true), new(T("ADR"), 60f, Right: true) });
        if (ratings) columns.Add(new(T("Rating"), 90f, Right: true));
        columns.Add(new(T("Score"), 90f, Right: true));
        Table(columns.ToArray());
        foreach (var result in results)
        {
            var cells = new List<Cell> { new(T($"{result.Date:d MMM yyyy}"), Tone.Soft), Cell.Team(result.RivalId), DataTeams.Get(result.RivalId)?.Name ?? "" };
            if (events) cells.Add(new(result.Event, Tone.Soft));
            if (numbers) cells.AddRange(result.Stats is { } stats ? new Cell[] { $"{stats.Kills}-{stats.Deaths}", T($"{stats.DamagePerRound:0}") } : new Cell[] { new("-", Tone.Soft), new("-", Tone.Soft) });
            if (ratings) cells.Add(result.Rating is { } rating ? Cell.Rating(rating) : new("-", Tone.Soft));
            cells.Add(new($"{result.Score}-{result.RivalScore}", result.Score > result.RivalScore ? Tone.Good : result.Score < result.RivalScore ? Tone.Bad : Tone.Normal));
            Row(cells.ToArray(), onClick: result.OnClick);
        }
        return this;
    }

    /// <summary>A bar for each thing, filled from the left, such as the maps a team wins.</summary>
    /// <param name="bars">What it is, how full it is from 0 to 1, and the text at the end.</param>
    public Panel Bars(IEnumerable<(string Label, double Share, string Text)> bars)
    {
        foreach (var (label, share, text) in bars) Bar(label, share, text);
        _trailingGap += 4f;
        return this;
    }

    /// <summary>Numbers with a thin line that has a mark at the average, to compare someone with the rest. Green is better than most, red is worse.</summary>
    /// <param name="columns">With more than one, each number gets a box of its own. About three fit on a page.</param>
    public Panel StatBars(IEnumerable<StatBar> bars, int columns = 1) => DrawStatBars(bars, columns, false);

    /// <summary>The same in one column.</summary>
    /// <param name="thick">Larger words and thicker lines, for where there is room.</param>
    public Panel StatBars(IEnumerable<StatBar> bars, bool thick) => DrawStatBars(bars, 1, thick);

    private Panel DrawStatBars(IEnumerable<StatBar> bars, int columns, bool thick)
    {
        const float pad = 14f;
        var (thin, mark, above) = thick ? (10f, 3f, 4f) : (5f, 2f, 3f);
        var all = bars.ToList();
        var boxed = columns > 1;
        var (width, height, gap) = boxed ? ((_width - Gap * (columns - 1)) / columns, 88f, Gap) : thick ? (_width, 42f, 3f) : (_width, 34f, 8f);
        for (var i = 0; i < all.Count; i++)
        {
            var (bar, at) = (all[i], i % columns);
            var box = boxed ? Ui.Layer(_box, "Bar", Look.Box(6), Look.Tile) : Ui.Empty(_box, "Bar");
            Ui.Place(box, at * (width + gap), Height, width, height);
            var (left, inner) = boxed ? (pad, width - pad * 2f) : (0f, width);
            var label = Ui.Text(box, bar.Label, thick ? 16f : boxed ? 15f : 14f, Look.Soft);
            if (boxed)
            {
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.overflowMode = TextOverflowModes.Ellipsis;
                Ui.Shrink(label);
            }
            else label.textWrappingMode = TextWrappingModes.Normal;
            var value = Ui.Text(box, bar.Text, boxed ? 26f : thick ? 19f : 16f, Color(bar.Tone), TextAlignmentOptions.MidlineRight);
            value.fontStyle = FontStyles.Bold;
            var valueWidth = boxed ? inner * 0.4f : Mathf.Ceil(value.GetPreferredValues(bar.Text).x) + 6f;
            var labelWidth = boxed ? inner * 0.72f : inner - valueWidth;
            var line = boxed ? 24f : Mathf.Max(24f, Mathf.Ceil(label.GetPreferredValues(bar.Label, labelWidth, 0f).y));
            Ui.Place(label.rectTransform, left, boxed ? 14f : 0f, labelWidth, line);
            Ui.Place(value.rectTransform, left + inner - valueWidth, boxed ? 10f : 0f, valueWidth, boxed ? 32f : line);
            if (!boxed) Ui.SetHeight(box, height + line - 24f);

            var track = Ui.Layer(box, "Track", null!, Look.Rule);
            Ui.Place(track, left, boxed ? 50f : line + (thick ? 4f : 2f), inner, thin);
            Ui.Place(Ui.Layer(track, "Full", null!, bar.Tone == Tone.Normal ? Look.Amber : Color(bar.Tone)), 0f, 0f, inner * (float)bar.Share(bar.Value), thin);
            Ui.Place(Ui.Layer(track, "Average", null!, Look.Text), (inner - mark) * (float)bar.Share(bar.Average), -above, mark, thin + 2f * above);
            if (boxed && bar.Compared != "") Ui.Place(Ui.Text(box, bar.Compared, 13f, Look.Soft).rectTransform, left, 61f, inner, 18f);
            if (at == columns - 1 || i == all.Count - 1) Advance(height + line - 24f, gap);
        }
        _trailingGap += 4f;
        return this;
    }

    /// <summary>The same numbers with the name, the line and the number beside each other, for a box about 500 wide.</summary>
    /// <param name="height">Of each row.</param>
    public Panel StatLines(IEnumerable<StatBar> bars, float height = 39f)
    {
        const float name = 170f, number = 70f, thin = 4f, mark = 2f, above = 4f;
        var inner = _width - name - number;
        foreach (var bar in bars)
        {
            var row = Ui.Empty(_box, "Bar");
            Ui.Place(row, 0f, Height, _width, height);
            var label = Ui.Text(row, bar.Label, 16f, Look.Soft);
            var value = Ui.Text(row, bar.Text, 16f, Look.Text, TextAlignmentOptions.MidlineRight);
            value.fontStyle = FontStyles.Bold;
            foreach (var text in new[] { label, value })
            {
                (text.textWrappingMode, text.overflowMode) = (TextWrappingModes.NoWrap, TextOverflowModes.Ellipsis);
                FitText(text, 16f);
            }
            Ui.Place(label.rectTransform, 0f, 0f, name - 8f, height);
            Ui.Place(value.rectTransform, name + inner + 8f, 0f, number - 8f, height);
            var track = Ui.Layer(row, "Track", null!, Look.Rule with { a = 0.25f });
            Ui.Place(track, name, (height - thin) / 2f, inner, thin);
            Ui.Place(Ui.Layer(track, "Full", null!, bar.Tone == Tone.Normal ? Look.Amber : Color(bar.Tone)), 0f, 0f, inner * (float)bar.Share(bar.Value), thin);
            Ui.Place(Ui.Layer(track, "Average", null!, Look.Text), (inner - mark) * (float)bar.Share(bar.Average), -above, mark, thin + 2f * above);
            Advance(height);
        }
        return this;
    }

    private void Bar(string label, double share, string text)
    {
        const float height = 26f, step = 32f;
        var bar = Ui.Layer(_box, "Bar", Look.Box(4), Look.Row);
        Ui.Place(bar, 0f, Height, _width, height);
        Ui.Place(Ui.Layer(bar, "Full", Look.Box(4), Look.Bar), 0f, 0f, _width * (float)Math.Clamp(share, 0, 1), height);
        Ui.Fill(Ui.Text(bar, label, 16f, Look.Text).rectTransform, 10f, 0f);
        Ui.Fill(Ui.Text(bar, text, 15f, Look.Text, TextAlignmentOptions.MidlineRight).rectTransform, 10f, 0f);
        Advance(height, step - height);
    }

    /// <summary>A line through numbers over time. The number of a point is shown while the mouse is over it.</summary>
    /// <param name="points">From oldest to newest. An empty label is left out below the graph.</param>
    /// <param name="format">How a number is written at the side.</param>
    /// <param name="lowIsBest">For places, where 1 belongs at the top.</param>
    /// <param name="others">Other teams to compare with, in their own colours and with their logos on the right. Their lines end at the same point, and may start later.</param>
    /// <param name="team">The id of the team the graph itself is about, for its logo beside the others.</param>
    public Panel Graph(IReadOnlyList<(string Label, double Value)> points, Func<double, string>? format = null, bool lowIsBest = false, float height = 60f, IEnumerable<(string Team, IReadOnlyList<double> Values)>? others = null, string? team = null) =>
        Graph(points.Select(p => new GraphPoint(p.Label, p.Value)).ToList(), format, lowIsBest, height, others, team);

    /// <summary>The same with more to each point: a text of your own under the mouse, a mark such as a new year, and a paler line.</summary>
    public Panel Graph(IReadOnlyList<GraphPoint> points, Func<double, string>? format = null, bool lowIsBest = false, float height = 60f, IEnumerable<(string Team, IReadOnlyList<double> Values)>? others = null, string? team = null)
    {
        if (points.Count < 2) return Note(T("The graph starts once there are two results."));
        const float side = 44f, foot = 20f, pad = 10f;
        var write = format ?? (v => v.ToString("0"));
        var lines = (others ?? Array.Empty<(string, IReadOnlyList<double>)>()).Where(o => o.Values.Count > 0).Select(o => (o.Team, Values: o.Values.Skip(Math.Max(0, o.Values.Count - points.Count)).ToList())).ToList();
        var all = lines.SelectMany(line => line.Values).Concat(points.Select(p => p.Value)).ToList();
        var (low, high) = (all.Min(), all.Max());
        if (high - low < 1e-9) (low, high) = (low - 1, high + 1);
        const float logo = 18f, lead = 26f; // Each logo with its margin, and the room for the thin lines to them.
        var (width, tall) = (_width - side - (lines.Count > 0 ? lead + logo : pad), height - pad);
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
        var ends = new HashSet<string> { write(low), write(high) };
        foreach (var value in Between(low, high, tall, all.All(v => v == Math.Round(v))))
        {
            if (!ends.Add(write(value))) continue; // The format leaves out what makes them different.
            var y = At(0, value).y;
            Ui.Place(Ui.Layer(area, "Step", null!, Look.Soft with { a = 0.1f }), side, y, width, 1f);
            Ui.Place(Ui.Text(area, write(value), 13f, Look.Soft with { a = Look.Soft.a * 0.75f }).rectTransform, 0f, y - 10f, side, 20f);
        }
        for (var i = 0; i < points.Count; i++)
            if (points[i].Mark) Ui.Place(Ui.Layer(area, "Mark", null!, Look.Soft with { a = 0.3f }), At(i, low).x, pad, 1f, tall);
        foreach (var line in lines)
        {
            var color = TeamColor(line.Team);
            Line(line.Values, _ => color, 2f);
        }
        Line(points.Select(p => p.Value).ToList(), i => points[i].Faint ? Look.Graph with { a = 0.4f } : Look.Graph, 3f);
        for (var i = 0; i < points.Count; i++)
            if (points[i].Label != "") Ui.Place(Ui.Text(area, points[i].Label, 13f, Look.Soft, TextAlignmentOptions.Center).rectTransform, At(i, low).x - 30f, pad + tall + 4f, 60f, foot);
        var last = At(points.Count - 1, points[^1].Value);
        Ui.Place(Ui.Layer(area, "Now", Look.Rounded(4), Look.Text), last.x - 3f, last.y - 3f, 6f, 6f);
        if (lines.Count > 0)
        {
            var sides = lines.Select(l => (l.Team, At(points.Count - 1, l.Values[^1]).y, Color: TeamColor(l.Team))).ToList();
            if (team != null) sides.Add((team, last.y, Look.Graph));
            sides = sides.OrderBy(e => e.y).ToList();
            // Half a logo can hang below the graph, next to the labels, so that the last one is level with its line as well.
            List<float> Beside(float size) => Spread(sides.Select(e => e.y), size, height + size / 2f);
            var size = Math.Min(logo, height / sides.Count); // Smaller if there are too many for a low graph.
            var at = Beside(size);
            // Many teams close together need long lines to their logos. Smaller logos stay nearer to where they belong.
            if (sides.Select((e, i) => Mathf.Abs(e.y - at[i])).Max() > logo) at = Beside(size = Math.Min(size, 15f));
            // All lines first, so that none crosses a logo. Faint, or they would look like a part of the graph where every team drops.
            for (var i = 0; i < at.Count; i++) Stroke("Lead", new Vector2(last.x, sides[i].y), new Vector2(last.x + lead + logo / 2f, at[i]), sides[i].Color with { a = 0.55f }, 1.2f);
            for (var i = 0; i < at.Count; i++)
            {
                var picture = Ui.Empty(area, "Logo");
                Ui.Place(picture, last.x + lead + (logo - size) / 2f + 1f, at[i] - size / 2f + 1f, size - 2f, size - 2f);
                var image = picture.gameObject.AddComponent<Image>();
                (image.preserveAspect, image.raycastTarget) = (true, false);
                picture.gameObject.AddComponent<ImageLoader>().Init(sides[i].Team, ImageLoaderType.TEAM, false);
            }
        }

        var step = width / (points.Count - 1);
        for (var i = 0; i < points.Count; i++)
        {
            if (step < (points[i].Tip == null ? 8f : 4f)) continue; // Closer together, nobody could point at one. A long history gets a little more room.
            var (at, value) = (At(i, points[i].Value), write(points[i].Value));
            var dot = Ui.Layer(area, "Point", Look.Rounded(4), Look.Text);
            Ui.Place(dot, at.x - 4f, at.y - 4f, 8f, 8f);
            var tip = Ui.Layer(area, "Value", Look.Box(4), Look.Field);
            var text = Ui.Text(tip, points[i].Tip ?? (points[i].Label == "" ? value : $"{points[i].Label}: {value}"), 14f, Look.Text, TextAlignmentOptions.Center);
            text.textWrappingMode = TextWrappingModes.NoWrap;
            var size = text.GetPreferredValues(text.text, _width, 0f);
            var (wide, deep) = (Math.Min(_width, size.x + 16f), text.text.Contains('\n') ? size.y + 12f : 22f);
            Ui.Place(tip, Mathf.Clamp(at.x - wide / 2f, 0f, _width - wide), at.y < deep + 8f ? at.y + 8f : at.y - deep - 8f, wide, deep);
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

        void Line(IReadOnlyList<double> values, Func<int, Color> color, float thick)
        {
            for (var i = 1; i < values.Count; i++)
            {
                var skip = points.Count - values.Count;
                Stroke("Line", At(skip + i - 1, values[i - 1]), At(skip + i, values[i]), color(i - 1), thick);
            }
        }

        void Stroke(string name, Vector2 from, Vector2 to, Color color, float thick)
        {
            var line = Ui.Layer(area, name, Look.SoftLine, color);
            Ui.Place(line, from.x, from.y, Vector2.Distance(from, to) + 1f, thick);
            line.pivot = new Vector2(0f, 0.5f);
            line.localEulerAngles = new Vector3(0f, 0f, Mathf.Atan2(from.y - to.y, to.x - from.x) * Mathf.Rad2Deg);
        }
    }

    /// <summary>Round numbers for the scale of a graph, such as 10, 20 and 30, that have room between the lowest and the highest.</summary>
    /// <param name="whole">Nothing between whole numbers, such as places.</param>
    private static IEnumerable<double> Between(double low, double high, float tall, bool whole)
    {
        const float apart = 38f, room = 20f; // From one to the next, and to the numbers at the ends.
        var least = (high - low) * apart / tall;
        if (whole) least = Math.Max(least, 1);
        var power = Math.Pow(10, Math.Floor(Math.Log10(least)));
        var step = new[] { 1, 2, 5, 10 }.Select(n => n * power).First(s => s >= least * 0.999);
        for (var n = Math.Ceiling(low / step); n * step < high; n++)
            if (Math.Min(n * step - low, high - n * step) * tall / (high - low) >= room) yield return n * step;
    }

    /// <summary>The middles of boxes below each other, each group of close ones centred on where they belong. They keep their order and stay between 0 and the height.</summary>
    /// <param name="wanted">Where each belongs, from top to bottom.</param>
    private static List<float> Spread(IEnumerable<float> wanted, float size, float height)
    {
        var groups = new List<(int Count, float Sum)>();
        foreach (var y in wanted)
        {
            groups.Add((1, y));
            while (groups.Count > 1 && Top(groups[^1]) < Top(groups[^2]) + groups[^2].Count * size)
            {
                var (above, below) = (groups[^2], groups[^1]);
                groups.RemoveAt(groups.Count - 1);
                groups[^1] = (above.Count + below.Count, above.Sum + below.Sum);
            }
        }
        return groups.SelectMany(g => Enumerable.Range(0, g.Count).Select(i => Top(g) + (i + 0.5f) * size)).ToList();

        float Top((int Count, float Sum) group) => Math.Max(0f, Math.Min(group.Sum / group.Count - group.Count * size / 2f, height - group.Count * size));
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
                Ui.Shrink(text);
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
        Ui.Shrink(text);
        var width = Math.Min(_width, Math.Max(160f, text.GetPreferredValues(text.text, _width, 0f).x + 40f));
        Ui.Place(button, (_width - width) / 2f, Height + Gap, width, height);
        Advance(Gap + height, Gap);
        return this;
    }

    /// <summary>A place to put things of your own, such as the parts in <see cref="NativeUi"/>.</summary>
    /// <param name="draw">Gets the empty space, as wide as the panel. Its size is in <c>sizeDelta</c>.</param>
    public Panel Box(float height, Action<RectTransform> draw)
    {
        var box = Ui.Empty(_box, "Box");
        Ui.Place(box, 0f, Height, _width, height);
        Advance(height, Gap);
        draw(box);
        return this;
    }

    /// <summary>A custom row that returns its height once it has measured the text at the available width.</summary>
    public Panel Box(Func<RectTransform, float> draw)
    {
        var box = Ui.Empty(_box, "Box");
        Ui.Place(box, 0f, Height, _width, 0f);
        var height = draw(box);
        Ui.SetHeight(box, height);
        Advance(height, Gap);
        return this;
    }

    /// <summary>Draws a panel in a box of known width and returns the height its contents need.</summary>
    public static float DrawIn(RectTransform box, Action<Panel> draw)
    {
        var panel = new Panel(box, box.rect.width);
        draw(panel);
        return panel.ContentHeight;
    }

    /// <summary>Leaves some space.</summary>
    public Panel Space(float height = Gap) { Advance(height); return this; }

    internal static Color Color(Tone tone) => tone switch { Tone.Good => Look.Accent, Tone.Bad => Look.Bad, Tone.Soft => Look.Soft, _ => Look.Text };
}
