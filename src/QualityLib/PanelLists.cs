using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>What the player did with a <see cref="Panel.LongTable"/>. Keep it in a field, so that it stays when the panel is drawn again.</summary>
public sealed class LongTable
{
    /// <summary>What it is sorted by.</summary>
    public Sorting Sorting { get; set; } = new();

    /// <summary>The open page, counted from 1.</summary>
    public int Page { get; set; } = 1;

    /// <summary>What is in the search box.</summary>
    public string Find { get; set; } = "";

    /// <summary>The row that is chosen, for rows without <see cref="LongRow.Marked"/>. Setting it only moves the light, also while the table is on screen.</summary>
    public LongRow? Marked
    {
        get => _marked;
        set { _marked = value; Light?.Invoke(); }
    }
    private LongRow? _marked;
    internal Action? Light;

    // Kept for when the same rows are drawn again, as this takes a while for thousands.
    private List<(LongRow Row, Cell[] Cells)> _numbered = new();
    private List<bool> _right = new();
    private List<LongRow>? _sorted;
    private (int Column, bool Down) _sortedBy;

    /// <summary>These rows in order. Rows that are equal stay in the order they were given.</summary>
    internal List<LongRow> Sorted(IReadOnlyList<LongRow> rows, Column[] columns)
    {
        if (!_right.SequenceEqual(columns.Select(c => c.Right)) || !_numbered.Select(r => r.Row).SequenceEqual<LongRow>(rows, ReferenceEqualityComparer.Instance))
        {
            _right = columns.Select(c => c.Right).ToList();
            _numbered = rows.Select(row => (row, Panel.SortedRows.Numbered(row.Cells, columns))).ToList();
            _sorted = null;
        }
        var by = (Sorting.Column, Sorting.Down);
        if (_sorted != null && _sortedBy == by) return _sorted;
        _sortedBy = by;
        return _sorted = _numbered.OrderBy(r => r.Cells[by.Column], Comparer<Cell>.Create((a, b) => Panel.SortedRows.Compare(a, b, by.Down))).Select(r => r.Row).ToList();
    }
}

/// <summary>One row of a <see cref="Panel.LongTable"/>.</summary>
/// <param name="Name">What the search looks in.</param>
/// <param name="Own">Marks it the way the game marks your own team.</param>
/// <param name="Marked">Lights it up the way the game marks the row that is chosen.</param>
/// <param name="OnClick">Runs when the player clicks the row.</param>
public sealed record LongRow(Cell[] Cells, string Name, bool Own = false, bool Marked = false, Action? OnClick = null);

/// <summary>One line of <see cref="Panel.Versus"/>, to compare two people or teams.</summary>
/// <param name="Low">The number at which a bar is empty. For numbers where low is best, such as deaths, give the highest one here.</param>
/// <param name="High">The number at which a bar is full.</param>
/// <param name="LeftText">How the number on the left is written.</param>
public readonly record struct VersusBar(string Label, double Left, double Right, double Low, double High, string LeftText, string RightText);

public sealed partial class Panel
{
    /// <summary>The game's dropdowns beside each other on one line, each with a small label above it. Draw the page again when one changes.</summary>
    /// <param name="lists">The label, what there is to choose, the chosen one counted from 0, and what gets the number of the player's pick. Without any label, there is no room for them.</param>
    public Panel Dropdowns(params (string Label, IReadOnlyList<string> Choices, int Current, Action<int> Pick)[] lists)
    {
        if (lists.Length == 0) return this;
        var top = lists.All(l => l.Label == "") ? 0f : 22f;
        var width = Math.Min(260f, (_width - Gap * (lists.Length - 1)) / lists.Length);
        for (var i = 0; i < lists.Length; i++)
        {
            var (label, choices, current, pick) = lists[i];
            var x = i * (width + Gap);
            if (label != "") Ui.Place(OneLine(Ui.Text(_box, label, 14f, Look.Soft)).rectTransform, x, Height, width, top);
            NativeUi.Dropdown(_box, choices, current, at => { pick(at); Update(); }).Place(x, Height + top, width, RowHeight);
        }
        Advance(top + RowHeight, Gap);
        return this;
    }

    /// <summary>Parts beside each other like in a <see cref="Card"/>, but without a frame around them.</summary>
    /// <param name="columns">How wide each is compared with the others, and what fills it.</param>
    public Panel Columns(params (float Width, Action<Panel> Draw)[] columns) => Columns(columns, out _);

    /// <summary>The same, for when a click in one of them, such as on a row, only changes another one.</summary>
    /// <param name="again">Draws one of them again, counted from 0, and leaves the others alone. False if it is higher now than there is room for. Then
    /// draw the whole page again.</param>
    public Panel Columns((float Width, Action<Panel> Draw)[] columns, out Func<int, bool> again) => Beside(Ui.Empty(_box, "Columns"), 0f, 24f, columns, out again);

    /// <summary>A part that scrolls by itself, for a long list beside other things. It starts at the top each time the panel is drawn.</summary>
    public Panel Scroll(float height, Action<Panel> draw)
    {
        var content = Ui.Scroll(_box, 0f, Height, _width, height);
        var panel = new Panel(content, content.sizeDelta.x, Update);
        draw(panel);
        Ui.SetHeight(content, Math.Max(height, panel.ContentHeight));
        _updates.Add(panel.Refresh);
        Advance(height, Gap);
        return this;
    }

    /// <summary>
    /// A table whose titles stay where they are while its rows scroll, for a place with a fixed height such as a panel on an arranged Home.
    /// If everything fits, it is a <see cref="Table"/> without a scroll bar. Otherwise a row is drawn when the player scrolls to it.
    /// </summary>
    /// <param name="room">How high it can be, with its titles.</param>
    /// <param name="draw">Gets the number of the row, counted from 0, and draws exactly one <see cref="Row"/> on the panel it gets.</param>
    /// <param name="note">A text below the last row, which scrolls with the rows.</param>
    public Panel ScrollingTable(float room, Column[] columns, int count, Action<Panel, int> draw, string note = "") => ScrollingTable(room, columns, count, draw, note, i => i * RowHeight);

    /// <param name="top">Where a row starts, for a table with a <see cref="TallRow"/>. The number after the last row gives the height of all.</param>
    internal Panel ScrollingTable(float room, Column[] columns, int count, Action<Panel, int> draw, string note, Func<int, float> top)
    {
        var titles = columns.All(c => c.Title == "") ? 0f : TitleHeight;
        if (titles + top(count) + (note == "" ? 0f : HeightOf(note)) <= room)
        {
            Table(columns);
            for (var i = 0; i < count; i++) draw(this, i);
            return note == "" ? this : Note(note);
        }

        var view = room - titles;
        var content = Ui.Scroll(_box, 0f, Height + titles, _width, view);
        var width = content.sizeDelta.x;
        Table(columns.Append(new Column("", _width - width)).ToArray()); // The rows are narrower, and the titles have to be above them.
        var rows = new Panel(content, width, Update);
        rows.Start(columns);
        var below = new Panel(content, width) { ContentHeight = top(count) };
        if (note != "") below.Note(note);
        Ui.SetHeight(content, below.ContentHeight);
        DrawWhenSeen(content, view, count, top, i => draw(rows, i));
        Advance(view, Gap);
        return this;
    }

    private float HeightOf(string note)
    {
        var box = Ui.Empty(_box, "Measure");
        var height = new Panel(box, _width).Note(note).ContentHeight;
        UnityEngine.Object.DestroyImmediate(box.gameObject);
        return height;
    }

    /// <summary>Something in a list that is still below what the player has seen of it.</summary>
    private sealed record Unseen(RectTransform Content, float View, int Count, Func<int, float> Top, Action<int> Draw)
    {
        private int _next;

        /// <returns>Whether everything is there now.</returns>
        internal bool Fill()
        {
            var end = Content.anchoredPosition.y + View + RowHeight; // One row ahead, as a list moves before this is asked again.
            while (_next < Count && Top(_next) < end) Draw(_next++);
            return _next >= Count;
        }
    }

    private static readonly List<Unseen> Lists = new();

    /// <summary>Draws the parts of a list that can be seen now, and each of the others once the player scrolls to it.</summary>
    /// <param name="content">What moves in the <see cref="ScrollRect"/>.</param>
    /// <param name="top">Where a part starts, from the top of the content. They are in order.</param>
    internal static void DrawWhenSeen(RectTransform content, float view, int count, Func<int, float> top, Action<int> draw)
    {
        var list = new Unseen(content, view, count, top, draw);
        if (!list.Fill()) Lists.Add(list);
    }

    /// <summary>Runs in every frame. A list ends with the page it is on.</summary>
    internal static void DrawSeen()
    {
        for (var i = Lists.Count - 1; i >= 0; i--)
        {
            var list = Lists[i];
            var isDone = true; // Also if it fails, or it would fail again in every frame.
            if (list.Content != null) Ui.Safely("the rest of a list", () => isDone = list.Fill());
            if (isDone) Lists.RemoveAt(i);
        }
    }

    /// <summary>
    /// A table for thousands of rows. The player can sort and search all of them, and only one page is drawn. Sorting works as in a
    /// <see cref="SortedTable"/>.
    /// </summary>
    /// <param name="state">Keep it in a field.</param>
    /// <param name="count">A text above the table, such as how many there are.</param>
    /// <param name="search">Adds the game's search box, which looks in the names of the rows.</param>
    public Panel LongTable(LongTable state, IReadOnlyList<Column> columns, IReadOnlyList<LongRow> rows, int perPage = 20, string count = "", bool search = false)
    {
        const float box = 240f, numbersHeight = 50f;
        CheckSorting(state.Sorting, columns.Count);
        if (rows.FirstOrDefault(r => r.Cells.Length != columns.Count) is { } wrong) throw new ArgumentException($"The table has {columns.Count} columns, but a row has {wrong.Cells.Length} cells.", nameof(rows));
        perPage = Math.Max(1, perPage);
        Start(columns.ToArray());
        var spread = _columns;
        List<LongRow> found = new();
        List<(LongRow Row, RectTransform Line)> drawn = new();
        RectTransform lines = null!;
        NativePages? numbers = null;
        if (search || count != "")
        {
            var room = search ? _width - box - Gap : _width;
            if (count != "") Ui.Place(OneLine(Ui.Text(_box, count, 14f, Look.Soft, TextAlignmentOptions.MidlineRight)).rectTransform, 0f, Height, room, RowHeight);
            if (search) NativeUi.SearchBox(_box, Typed, T("Search")).Place(_width - box, Height + 2f, box, 35f).Value = state.Find;
            Advance(RowHeight, 6f);
        }
        SortedTitles(state.Sorting, () => Fill(from: 1));

        // As high as a full page, so that the page numbers stay in their place.
        lines = Ui.Empty(_box, "Rows");
        var high = Math.Min(perPage, rows.Count) * RowHeight;
        Ui.Place(lines, 0f, Height, _width, high);
        Advance(high, Gap);
        if (rows.Count > perPage)
        {
            numbers = NativeUi.PageNumbers(_box, 1, 1, page => { state.Page = page; Draw(); }).Place((_width - 460f) / 2f, Height);
            Advance(numbersHeight, Gap);
        }
        state.Light = Light;
        Fill(state.Page);
        return this;

        void Typed(string text)
        {
            if (text == state.Find) return;
            state.Find = text;
            Fill(from: 1);
        }

        void Fill(int from)
        {
            var text = search ? state.Find.Trim() : "";
            found = state.Sorted(rows, spread).Where(r => r.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)).ToList();
            var pages = Math.Max(1, (found.Count + perPage - 1) / perPage);
            state.Page = Math.Clamp(from, 1, pages);
            if (numbers != null)
            {
                numbers.Visible = pages > 1;
                (numbers.Pages, numbers.Page) = (pages, state.Page);
            }
            Draw();
        }

        void Draw()
        {
            ModPages.Clear(lines);
            var page = new Panel(lines, _width, Update);
            page.Start(spread);
            drawn.Clear();
            foreach (var row in found.Skip((state.Page - 1) * perPage).Take(perPage))
            {
                page.Row(row.Cells, row.Own, row.OnClick);
                drawn.Add((row, lines.GetChild(lines.childCount - 1).GetComponent<RectTransform>()));
            }
            Light();
        }

        void Light()
        {
            if (lines == null) return; // Gone with the page.
            foreach (var (row, line) in drawn)
            {
                var (marked, light) = (row.Marked || ReferenceEquals(row, state.Marked), line.Find("Highlight"));
                if (marked && light == null) NativeTable.Highlight(line);
                else if (!marked && light != null) UnityEngine.Object.DestroyImmediate(light.gameObject);
            }
        }
    }

    /// <summary>
    /// Two people or teams next to each other, with a line for each number. The better one is green. Two that are written the same are equal.
    /// </summary>
    public Panel Versus(IReadOnlyList<VersusBar> bars)
    {
        const float height = 40f, number = 76f, thin = 6f, pad = 14f;
        var middle = Math.Min(200f, _width * 0.28f);
        var room = (_width - middle) / 2f - number - pad * 2f;
        for (var i = 0; i < bars.Count; i++)
        {
            var bar = bars[i];
            var line = Ui.Layer(_box, "Versus", null!, Stripe(i));
            Ui.Place(line, 0f, Height, _width, height);
            Ui.Place(OneLine(Ui.Text(line, bar.Label, 15f, Look.Soft, TextAlignmentOptions.Center)).rectTransform, (_width - middle) / 2f, 0f, middle, height);
            // With the lowest number as the high end, less is better.
            var ahead = bar.LeftText == bar.RightText ? 0 : (bar.Left - bar.Right) * (bar.High - bar.Low);
            var scale = new StatBar("", 0, 0, bar.Low, bar.High, "");
            Side(bar.LeftText, (float)scale.Share(bar.Left), ahead > 0, left: true);
            Side(bar.RightText, (float)scale.Share(bar.Right), ahead < 0, left: false);
            Advance(height);

            // The numbers are beside the label, so that both can be read at once, and the bars grow away from them.
            void Side(string text, float share, bool better, bool left)
            {
                var value = OneLine(Ui.Text(line, text, 20f, better ? Look.Accent : Look.Text, TextAlignmentOptions.Center));
                value.fontStyle = FontStyles.Bold;
                Ui.Place(value.rectTransform, left ? pad + room + pad / 2f : _width - pad * 1.5f - room - number, 0f, number, height);
                var track = Ui.Layer(line, "Track", null!, Look.Rule);
                Ui.Place(track, left ? pad : _width - pad - room, (height - thin) / 2f, room, thin);
                Ui.Place(Ui.Layer(track, "Full", null!, better ? Look.Accent : Look.Soft), left ? room * (1f - share) : 0f, 0f, room * share, thin);
            }
        }
        _trailingGap += Gap;
        return this;
    }

    /// <summary>People or teams who stand out, a few on each line: the picture, what for, the name and the number.</summary>
    /// <param name="tiles">With what a click on one does, or null.</param>
    public Panel Tiles(IReadOnlyList<(Cell Picture, string Label, string Name, string Value, Action? OnClick)> tiles, int perLine = 4)
    {
        const float height = 70f, side = 54f, pad = 8f, number = 84f;
        var width = (_width - Gap * (perLine - 1)) / perLine;
        for (var i = 0; i < tiles.Count; i++)
        {
            var (picture, label, name, value, onClick) = tiles[i];
            var box = Ui.Layer(_box, "Tile", Look.Box(6), Look.Tile);
            Ui.Place(box, i % perLine * (width + Gap), Height, width, height);
            if (onClick != null)
            {
                box.GetComponent<Image>().raycastTarget = true;
                box.gameObject.AddComponent<Button>().onClick.AddListener((UnityEngine.Events.UnityAction)(() => Ui.Safely("a tile", onClick)));
            }
            Picture(box, picture, pad, pad, side);
            var (left, room) = (pad * 2f + side, width - side - number - pad * 3f);
            Ui.Place(OneLine(Ui.Text(box, label, 14f, Look.Soft)).rectTransform, left, 10f, room, 20f);
            var who = OneLine(Ui.Text(box, name, 18f, Look.Text));
            who.fontStyle = FontStyles.Bold;
            Ui.Place(who.rectTransform, left, 32f, room, 26f);
            var figure = OneLine(Ui.Text(box, value, 24f, Look.Accent, TextAlignmentOptions.MidlineRight));
            figure.fontStyle = FontStyles.Bold;
            Ui.Place(figure.rectTransform, width - number - pad - 4f, 0f, number, height);
            if (i % perLine == perLine - 1 || i == tiles.Count - 1) Advance(height, Gap);
        }
        return this;
    }

    /// <summary>A text that is shortened where it has no room.</summary>
    private static TextMeshProUGUI OneLine(TextMeshProUGUI text)
    {
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        Ui.Shrink(text);
        return text;
    }
}
