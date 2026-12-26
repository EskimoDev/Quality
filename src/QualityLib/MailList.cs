using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>A list that scrolls and only has the parts the player can see, plus a little. Its email rows are used again.</summary>
internal sealed class MailList
{
    /// <param name="Draw">Fills a part that isn't an email. Gets the width too.</param>
    internal sealed record Entry(float Height, MailItem? Item = null, Action<RectTransform, float>? Draw = null);

    private const float Extra = 120f;

    private readonly Transform _into;
    private readonly bool _isWide;
    private readonly List<(float Y, Entry Entry)> _entries = new();
    private readonly Dictionary<int, RectTransform> _parts = new();
    private readonly Dictionary<int, MailRow> _rows = new();
    private readonly List<MailRow> _spare = new();
    private NativeScroll? _scroll;
    private Vector2 _size;
    private float _drawnAt;
    private GameObject? _focus;

    internal MailList(Transform into, bool isWide) => (_into, _isWide) = (into, isWide);

    /// <summary>How many rows there are, whether they show an email now or not.</summary>
    internal int Built => _rows.Count + _spare.Count;

    /// <summary>Every email in it, also those far down.</summary>
    internal IEnumerable<MailItem> Items => _entries.Where(e => e.Entry.Item != null).Select(e => e.Entry.Item!);

    internal IEnumerable<MailRow> Rows => _rows.OrderBy(r => r.Key).Select(r => r.Value);

    private float At
    {
        get => _scroll!.Content.anchoredPosition.y;
        set => _scroll!.Content.anchoredPosition = new Vector2(_scroll.Content.anchoredPosition.x, Mathf.Clamp(value, 0f, Mathf.Max(0f, _scroll.ContentHeight - _size.y)));
    }

    /// <summary>The bar at the right takes 20 of the width.</summary>
    internal void Place(float x, float y, float width, float height)
    {
        var size = new Vector2(width, height);
        if (_scroll == null || size != _size)
        {
            var at = _scroll == null ? 0f : At;
            _scroll?.Remove();
            _rows.Clear();
            _spare.Clear();
            _parts.Clear();
            (_size, _scroll) = (size, NativeUi.Scroll(_into, width, height, height));
            _scroll.ContentHeight = height + at; // Until it is filled, so that it stays where it was.
            At = at;
        }
        _scroll.Place(x, y);
    }

    internal void Show(IEnumerable<Entry> entries, bool keepsPlace)
    {
        foreach (var i in _rows.Keys.OrderBy(i => i).ToList()) Free(i);
        foreach (var part in _parts.Values) Ui.Remove(part);
        _parts.Clear();
        _entries.Clear();
        var y = 0f;
        foreach (var entry in entries)
        {
            _entries.Add((y, entry));
            y += entry.Height;
        }
        var at = keepsPlace ? At : 0f;
        _scroll!.ContentHeight = Mathf.Max(y, _size.y);
        At = at;
        Draw();
    }

    /// <summary>Shows again what is read, open or gone.</summary>
    internal void Refresh()
    {
        foreach (var row in _rows.Values) row.Refresh();
    }

    internal void Reveal(DataEmail email)
    {
        var at = _entries.FindIndex(e => e.Entry.Item?.Email.Pointer == email.Pointer);
        if (at < 0) return;
        Reveal(_entries[at].Y, _entries[at].Entry.Height);
        Draw();
    }

    private void Reveal(float y, float height)
    {
        if (y < At) At = y;
        else if (y + height > At + _size.y) At = y + height - _size.y;
    }

    /// <summary>For the arrow keys, which need something to start from.</summary>
    internal void Focus()
    {
        if (_rows.Where(r => _entries[r.Key].Y >= At - 1f).OrderBy(r => r.Key).Select(r => r.Value).FirstOrDefault() is { } row) EventSystem.current.SetSelectedGameObject(row.Rect.gameObject);
    }

    internal void Tick()
    {
        if (_scroll == null) return;
        var events = EventSystem.current;
        var focus = events == null ? null : events.currentSelectedGameObject;
        if (focus != _focus)
        {
            _focus = focus;
            // Only after a key. A click is on something the player sees already.
            if (focus != null && !Input.GetMouseButton(0) && !Input.GetMouseButtonUp(0))
                foreach (var (i, row) in _rows)
                    if (row.Rect.gameObject == focus) { Reveal(_entries[i].Y, _entries[i].Entry.Height); break; }
        }
        if (Mathf.Abs(At - _drawnAt) > 1f) Draw();
    }

    private void Draw()
    {
        _drawnAt = At;
        var (from, to) = (_drawnAt - Extra, _drawnAt + _size.y + Extra);
        bool IsNear(int i) => _entries[i].Y + _entries[i].Entry.Height > from && _entries[i].Y < to;
        foreach (var i in _rows.Keys.Where(i => !IsNear(i)).ToList()) Free(i);
        foreach (var i in _parts.Keys.Where(i => !IsNear(i)).ToList())
        {
            Ui.Remove(_parts[i]);
            _parts.Remove(i);
        }
        var content = _scroll!.Content;
        var width = content.sizeDelta.x;
        for (var i = 0; i < _entries.Count; i++)
        {
            var (y, entry) = _entries[i];
            if (!IsNear(i) || _rows.ContainsKey(i) || _parts.ContainsKey(i)) continue;
            if (entry.Item is { } item)
            {
                var row = _rows[i] = Spare(item) ?? new MailRow(content, width, _isWide);
                var height = entry.Height - MailRow.Gap;
                Ui.Place(row.Rect, 0f, y, width, height);
                row.Rect.gameObject.SetActive(true);
                row.Show(item, height);
            }
            else if (entry.Draw != null)
            {
                var part = _parts[i] = Ui.Empty(content, "Part");
                Ui.Place(part, 0f, y, width, entry.Height);
                entry.Draw(part, width);
            }
        }
    }

    /// <summary>The row that showed this email before, as its picture takes the longest. Otherwise the one from furthest down.</summary>
    private MailRow? Spare(MailItem item)
    {
        if (_spare.Count == 0) return null;
        var at = _spare.FindIndex(r => r.Item?.Email.Pointer == item.Email.Pointer);
        if (at < 0) at = _spare.Count - 1;
        var row = _spare[at];
        _spare.RemoveAt(at);
        return row;
    }

    private void Free(int i)
    {
        var row = _rows[i];
        _rows.Remove(i);
        var events = EventSystem.current;
        if (events != null && events.currentSelectedGameObject == row.Rect.gameObject) events.SetSelectedGameObject(null); // It will show another email.
        row.Rect.gameObject.SetActive(false);
        _spare.Add(row);
    }
}

/// <summary>One email in a list, with the sender beside the subject or, in the narrow list, below it.</summary>
internal sealed class MailRow
{
    /// <summary>Tall is for a subject of two lines in the narrow list. The wide one has room for both.</summary>
    internal const float Height = 48f, Tall = 68f, Gap = 2f;

    /// <summary>What the narrow list needs beside the subject.</summary>
    internal const float NarrowSides = 85f;

    private readonly bool _isWide;
    private readonly Image _back, _dot;
    private readonly TextMeshProUGUI _subject, _sender, _fact;
    private RectTransform? _picture;
    private (IntPtr Email, DateTime Today, string Language) _shown;

    internal RectTransform Rect { get; }
    internal MailItem? Item { get; private set; }

    /// <summary>For tests: the picture is made again only for another email.</summary>
    internal RectTransform? Picture => _picture;

    internal MailRow(Transform into, float width, bool isWide)
    {
        _isWide = isWide;
        Rect = MailWindow.Click(into, "Mail row", MailWindow.RowColor, () => MailWindow.Open(Item!.Email));
        _back = Rect.GetComponent<Image>();
        _dot = MailWindow.Dot(Rect, 10f, 17f);
        if (isWide)
        {
            _subject = MailWindow.Write(Rect, "", 16f, Color.white, 92f, 0f, width - 654f, Height);
            _sender = MailWindow.Write(Rect, "", 15f, Look.Soft, width - 552f, 0f, 212f, Height);
            _fact = MailWindow.Write(Rect, "", 15f, Look.Soft, width - 330f, 0f, 310f, Height, right: true);
            Ui.Shrink(_fact);
        }
        else
        {
            _subject = MailWindow.Write(Rect, "", 16f, Color.white, 71f, 3f, width - NarrowSides, 23f);
            _sender = MailWindow.Write(Rect, "", 14f, Look.Soft, 71f, 25f, width - 225f, 19f);
            _fact = MailWindow.Write(Rect, "", 14f, Look.Soft, width - 154f, 25f, 140f, 19f, right: true);
        }
        MailWindow.Wrap(_subject);
    }

    internal void Show(MailItem item, float height)
    {
        Item = item;
        Refresh();
        var email = item.Email;
        var shown = (email.Pointer, MailWindow.Today, Translations.Language);
        if (_shown == shown) return;
        _shown = shown;
        Rect.name = $"Mail {email.Pointer}";
        _subject.text = MailWindow.Plain(email);
        _sender.text = email.Author.Name;
        _fact.text = MailWindow.Fact(email, _isWide) is { Length: > 0 } fact ? fact : _isWide ? "" : MailWindow.ShortDay(item.Day);
        if (!_isWide)
        {
            _subject.rectTransform.sizeDelta = new Vector2(_subject.rectTransform.sizeDelta.x, height - 25f);
            foreach (var part in new[] { _sender, _fact }) part.rectTransform.anchoredPosition = new Vector2(part.rectTransform.anchoredPosition.x, 23f - height);
            _dot.rectTransform.anchoredPosition = new Vector2(10f, (14f - height) / 2f);
        }
        Ui.Remove(_picture);
        _picture = Ui.Empty(Rect, "Picture");
        Ui.Place(_picture, 0f, 0f, 80f, height);
        var kind = MailWindow.RibbonOf(email);
        if (kind == MailWindow.NewsRibbon) MailWindow.Sender(_picture, email, _isWide ? 32f : 28f, 10f, _isWide ? 42f : 38f, 28f);
        else MailWindow.Ribbon(_picture, kind, _isWide ? 39f : 31f, 28f, height);
    }

    internal void Refresh()
    {
        var (isRead, isOpen, isGone) = (Item!.Email.IsRead, MailWindow.IsOpen(Item), !MailWindow.IsThere(Item));
        _back.color = isOpen ? MailWindow.Selected : MailWindow.RowColor;
        MailWindow.SetDot(_dot, isRead);
        (_subject.fontStyle, _subject.color) = isRead ? (FontStyles.Normal, MailWindow.ReadColor) : (FontStyles.Bold, Color.white);
        if (isGone) _subject.color = Look.Soft with { a = 0.4f };
        Rect.GetComponent<Button>().interactable = !isGone;
    }
}
