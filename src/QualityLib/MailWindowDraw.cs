using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.UI;

namespace QualityLib;

// What the page shows. Clicks only change the fields below, and the next frame draws, so nothing disappears during its own click.
internal static partial class MailWindow
{
    private sealed record Tab(string Name, MailGroup? Group = null, bool? Incoming = null, bool IsOverview = false);
    private sealed record Section(string Title, IReadOnlyList<MailItem> Items);

    internal const int NewsRibbon = 0;
    private const float ReaderLeft = 533f, ReaderTop = 67f, PageHeight = 983f, DaysWide = 325f, NarrowWide = 508f;

    internal static readonly Color RowColor = Look.C(0x0C1018, 0.5f), Selected = Look.C(0x07090D), ReadColor = Look.C(0xC9CDD4);
    private static readonly Color CardColor = Look.C(0x0C1018, 0.6f), CellColor = Look.C(0x0C1018, 0.36f), MonthColor = Look.C(0x0C1018, 0.3f), BarColor = Look.C(0x0C1018, 0.8f), Link = Look.C(0x4DB4F0);

    // Where the player is.
    private static int _tab;
    private static DateTime? _start; // The newest day shown. Null is the first there is.
    private static bool _isMonth, _reading;

    // The emails in the order they were in when the first one was opened, so that nothing jumps while reading.
    private static List<Section> _sections = new();
    private static IReadOnlyList<MailItem> _order = Array.Empty<MailItem>();
    private static int _at;
    private static bool _wasActive;
    private static HashSet<IntPtr> _there = new();

    private static RectTransform? _top, _overview, _parts, _beside;
    private static RectTransform? _bar, _previous, _next;
    private static NativeScroll? _days;
    private static MailList? _list, _narrow;
    private static List<Section>? _listed; // What is in the narrow list.
    private static int? _drawn;
    private static string? _view, _searched;
    private static float _width, _height, _readerBottom;
    private static EmailRow? _probe;
    private static Image? _readIcon, _deleteIcon; // The game's own, on the buttons that are hidden now.
    private static TextMeshProUGUI? _ruler;
    private static readonly Dictionary<string, bool> Long = new(); // Which subjects need two lines in the narrow list. Measuring takes a while.

    // For tests.
    internal static int Draws { get; private set; }
    internal static Action? BeforeDraw;
    internal static int TabCount => Tabs.Length;
    internal static MailList? Shown => _reading ? _narrow : _list;
    internal static DataEmail? OpenEmail => IsReading ? _order[_at].Email : null;
    internal static IReadOnlyList<MailItem> Order => _order;

    // The only place that knows which tabs there are.
    private static Tab[] Tabs => _groupTabs
        ? new Tab[]
        {
            new(T("All"), IsOverview: true), new(T("To answer"), MailGroup.ToAnswer), new(T("Matches"), MailGroup.Matches), new(T("My team"), MailGroup.MyTeam), new(T("Club & money"), MailGroup.ClubAndMoney),
            new(T("Transfer news"), MailGroup.TransferNews), new(T("Awards & rankings"), MailGroup.AwardsAndRankings), new(T("Sent"), Incoming: false),
        }
        : new Tab[] { new(T("All"), IsOverview: true), new(T("Inbox"), Incoming: true, IsOverview: true), new(T("Outbox"), Incoming: false) };

    private static bool IsSearching => _window != null && !_window._quickSearch.IsEmpty;

    private static void DropParts()
    {
        (_top, _overview, _parts, _beside, _bar, _previous, _next) = (null, null, null, null, null, null, null);
        (_days, _list, _narrow, _listed, _drawn, _width) = (null, null, null, null, null, 0f);
        (_readIcon, _deleteIcon, _ruler) = (null, null, null);
        Long.Clear();
        if (_probe != null) UnityEngine.Object.Destroy(_probe.gameObject);
        _probe = null;
    }

    internal static void PickTab(int tab) => (_tab, _start, _isMonth, _reading, _dirty) = (tab, null, false, false, true);
    private static void PickDay(DateTime day, bool isMonth = false) => (_start, _isMonth, _dirty) = (day, isMonth, true);
    internal static void Back() => (_reading, _dirty) = (false, true);
    internal static bool IsOpen(MailItem item) => _reading && _order.Count > _at && _order[_at].Email.Pointer == item.Email.Pointer;
    internal static bool IsThere(MailItem item) => _there.Contains(item.Email.Pointer);

    /// <summary>Opens an email in the game's reader, which marks it read as a click on the game's row does.</summary>
    internal static void Open(DataEmail email)
    {
        _there = There();
        if (!_there.Contains(email.Pointer)) { _dirty = true; return; }
        var at = _reading ? IndexOf(email) : -1;
        if (at < 0)
        {
            var tab = Tabs[_tab];
            var page = PageOf(tab);
            SetOrder(Sections(page, tab, tab.IsOverview && !IsSearching));
            at = IndexOf(email);
        }
        if (at < 0)
        {
            // Something else opened it, and it isn't in the tab or below the day the player is on.
            (_tab, _start, _isMonth) = (0, new DateTime(email.Date.Ticks).Date, false);
            SetOrder(Sections(new MailPage(highlights: _highlights), Tabs[0], true));
            at = IndexOf(email);
        }
        if (at < 0) return;
        (_at, _reading, _wasActive, _searched) = (at, true, email.IsActive, _window!._quickSearch.Text);
        DataEmails.MarkAsRead(email);
        _window._emailView.Init(email);
        _dirty = true;
    }

    private static int IndexOf(DataEmail email)
    {
        for (var i = 0; i < _order.Count; i++) if (_order[i].Email.Pointer == email.Pointer) return i;
        return -1;
    }

    private static void SetOrder(List<Section> sections) => (_sections, _order) = (sections, sections.SelectMany(s => s.Items).ToArray());

    internal static void Move(bool forward)
    {
        _there = There();
        if (Neighbour(forward) is { } at) Open(_order[at].Email);
    }

    private static HashSet<IntPtr> There() => DataEmails.Emails.Snapshot().Where(e => e != null).Select(e => e.Pointer).ToHashSet();

    /// <summary>The next email down the page, or up. From one that needs an answer, the others that still do come first.</summary>
    private static int? Neighbour(bool forward)
    {
        bool Waits(int i) => _order[i].Group == MailGroup.ToAnswer && IsThere(_order[i]) && MailPage.NeedsAnswer(_order[i].Email);
        if (forward && _order[_at].Group == MailGroup.ToAnswer)
        {
            for (var i = _at + 1; i < _order.Count; i++) if (Waits(i)) return i;
            if (!MailPage.NeedsAnswer(_order[_at].Email))
                for (var i = 0; i < _at; i++) if (Waits(i)) return i;
        }
        for (var i = _at + (forward ? 1 : -1); i >= 0 && i < _order.Count; i += forward ? 1 : -1)
            if (IsThere(_order[i]) && !(forward && _order[i].Group == MailGroup.ToAnswer && !MailPage.NeedsAnswer(_order[i].Email))) return i;
        return null;
    }

    // ---- What is on the page ----

    private static int Recent => Emails.AreWaiting || EmailCards.Unanswered().Count > 0 ? 4 : 6; // Days before the months begin. There is more room without the answers.

    private static MailPage PageOf(Tab tab) => new(tab.Group, tab.Incoming, _window, Recent, _highlights);

    private static IEnumerable<MailPeriod> From(MailPage page) => page.Days.Where(d => _start == null || d.Start <= _start);

    /// <summary>All the emails in the order of the page, from the top down to the oldest.</summary>
    private static List<Section> Sections(MailPage page, Tab tab, bool isOverview)
    {
        var sections = new List<Section>();
        void Add(string title, IEnumerable<MailItem> items)
        {
            if (items.ToArray() is { Length: > 0 } all) sections.Add(new(title, all));
        }
        Add(T("To answer"), page.Waiting);
        Add(T("Good to know"), page.GoodToKnow);
        if (tab.Group == MailGroup.ToAnswer) return sections;
        var isFirst = isOverview && !_isMonth;
        foreach (var day in From(page))
        {
            if (isFirst)
            {
                Add(T("Your club"), day.Rows.Where(i => !i.WorldNews));
                Add(T("World news"), day.Rows.Where(i => i.WorldNews));
            }
            else Add(DayName(day.Start), isOverview ? ClubFirst(day) : day.Rows);
            isFirst = false;
        }
        return sections;
    }

    private static IEnumerable<MailItem> ClubFirst(MailPeriod day) => day.Rows.OrderBy(i => i.WorldNews);

    private static int Signature()
    {
        var hash = new HashCode();
        foreach (var email in DataEmails.Emails.Snapshot())
        {
            if (email == null) continue;
            hash.Add(email.Pointer);
            hash.Add((email.IsRead ? 1 : 0) + (email.IsActive ? 2 : 0));
        }
        foreach (var email in EmailCards.Unanswered()) hash.Add(email.Pointer);
        hash.Add((_tab, _start, _isMonth, _reading, _reading ? _at : 0));
        hash.Add((_groupTabs, _highlights, _window!._quickSearch.Text, Translations.Language, Look.Style));
        hash.Add(Today);
        return hash.ToHashCode();
    }

    // ---- Drawing ----

    private static void Draw()
    {
        if (_width == 0f) Locate();
        var search = _window!._quickSearch.Text;
        // The results are more use than the open email, and none of them may be left out for being newer than the chosen day.
        if (search != _searched) (_reading, _start, _isMonth, _searched) = (false, null, false, search);
        var signature = Signature();
        if (signature == _drawn) return;
        BeforeDraw?.Invoke();
        Draws++;
        Ui.Font ??= MainWindows._instance._nameWindow.font;
        var tab = Tabs[_tab];
        var page = PageOf(tab);
        _there = page.All.Select(i => i.Email.Pointer).ToHashSet();
        if (_reading && page.Waiting.Where(i => IndexOf(i.Email) < 0).ToArray() is { Length: > 0 } came)
        {
            // One that needs an answer came while another was open. It has to be in the list too, and the rest stays as it was.
            var open = _order[_at].Email;
            var before = _sections[0].Items[0].Group == MailGroup.ToAnswer ? _sections[0].Items : Array.Empty<MailItem>();
            SetOrder(_sections.Skip(before.Count > 0 ? 1 : 0).Prepend(new(T("To answer"), before.Concat(came).ToArray())).ToList());
            _at = IndexOf(open);
        }

        var events = EventSystem.current;
        var focus = events == null ? null : events.currentSelectedGameObject;
        var focused = focus != null && focus.transform.IsChildOf(_root!) ? focus.name : null;

        ModPages.Clear(_top!);
        DrawTabs(page);
        if (_reading) DrawReading(tab);
        else DrawOverview(page, tab);
        _overview!.gameObject.SetActive(!_reading);
        _beside!.gameObject.SetActive(_reading);
        Show(_reader!, _reading);
        _drawn = signature;

        // The part that was selected may have been made again.
        // A row that is used again for the same email is there, but no longer selected.
        if (focused != null && (events!.currentSelectedGameObject == null || !focus!.activeInHierarchy)
            && _root!.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == focused) is { } same) events!.SetSelectedGameObject(same.gameObject);
    }

    /// <summary>Puts the page where the game's reader says it is, as the design counts from there.</summary>
    private static void Locate()
    {
        Canvas.ForceUpdateCanvases();
        var window = _window!.GetComponent<RectTransform>();
        var view = _window._emailView;
        var parts = new List<Transform> { view.transform, view._emailContainer.transform };
        for (var up = view.transform.parent; up != null && up != window; up = up.parent) parts.Add(up);
        var reader = parts.Select(p => p.TryCast<RectTransform>()).FirstOrDefault(r => r != null && r.rect.width > 900f && r.rect.width < window.rect.width * 0.8f && r.rect.height is > 500f and < 1000f)
            ?? throw new InvalidOperationException("the reader doesn't have the size it had");
        Vector2 corner = window.InverseTransformPoint(reader.TransformPoint(new Vector3(reader.rect.xMin, reader.rect.yMax)));
        var (x, y) = (corner.x - window.rect.xMin - ReaderLeft, window.rect.yMax - corner.y - ReaderTop);
        (_width, _readerBottom) = (ReaderLeft + reader.rect.width, ReaderTop + reader.rect.height);
        var room = window.rect.height - y;
        _height = room is > 700f and < PageHeight ? room : PageHeight;
        Ui.Place(_root!, x, y, _width, _height);

        ModPages.Clear(_root!);
        DropBuilt();
        (_top, _overview, _beside) = (Part("Tabs"), Part("Overview"), Part("Reading"));
        _parts = Ui.Empty(_overview, "Parts");
        Ui.Fill(_parts, 0f);
        (_list, _narrow) = (new(_overview, true), new(_beside, false));
        _ruler = Write(_beside, "", 16f, Color.white, 0f, 0f, 10f, 10f, bold: true);
        _readIcon = IconOf(nameof(InboxWindow.ReadAll));
        _deleteIcon = IconOf(nameof(InboxWindow.DeleteAll)) ?? IconIn(view._deleteBtn);

        // The game's window has no field for these buttons, but they say what they call.
        Image? IconOf(string call) => _window!.GetComponentsInChildren<Button>(true)
            .FirstOrDefault(b => (b.onClick?.m_PersistentCalls?.m_Calls).Snapshot().Any(c => c.m_MethodName == call)) is { } button ? IconIn(button.gameObject) : null;
        static Image? IconIn(GameObject button) => button.GetComponentsInChildren<Image>(true).LastOrDefault(i => i.sprite != null && i.rectTransform.rect.width < 60f);

        RectTransform Part(string name)
        {
            var part = Ui.Empty(_root!, name);
            Ui.Fill(part, 0f);
            return part;
        }
        static void DropBuilt() => (_bar, _previous, _next, _days, _listed) = (null, null, null, null, null);
    }

    private static void DrawTabs(MailPage page)
    {
        var room = 1400f;
        var note = IsSearching ? T($"{page.Days.Sum(d => d.Items.Count)} found") : _groupTabs ? "" : T($"{page.All.Count(i => i.Unread)} unread");
        if (note != "") room = _width - 235f - WidthOf(Write(_top!, note, 16f, Look.Soft, _width - 420f, 14f, 205f, 30f, right: true));
        var tabs = Tabs;
        var names = tabs.Select(tab =>
        {
            var count = tab.IsOverview && tab.Incoming == null ? page.All.Count : tab.Group is { } group ? page.All.Count(i => i.Group == group) : 0;
            if (count == 0 || !_groupTabs) return tab.Name;
            return tab.Group == MailGroup.ToAnswer ? $"{tab.Name} <size=16>{count}</size>" : $"{tab.Name} {Quiet(count)}";
        }).ToArray();
        var strip = NativeUi.Tabs(_top!, names, _tab, i => Guard(() => PickTab(i)), true).Place(0f, 12f);
        // The words changed with each count, but not what a tab is.
        for (var i = 0; i < Math.Min(tabs.Length, strip.Rect.childCount); i++) strip.Rect.GetChild(i).name = $"Tab {tabs[i].Name}";
        var wide = strip.Rect.sizeDelta.x;
        var arrow = Ui.Empty(strip.Rect, "Sent arrow");
        Ui.Place(arrow, wide + 8f, 10f, 16f, 20f);
        if (_window!._emailRowPrefab._redArrow.GetComponentInChildren<Image>(true) is { } source && source != null)
        {
            var image = arrow.gameObject.AddComponent<Image>();
            Ui.CopyImage(source, image);
            (image.preserveAspect, image.raycastTarget) = (true, false);
        }
        var scale = Mathf.Min(1f, room / (wide + 24f)); // Some languages need more than there is before the search box.
        strip.Rect.localScale = new Vector3(scale, scale, 1f);
    }

    private static void DrawOverview(MailPage page, Tab tab)
    {
        var view = $"{_tab} {_start} {_isMonth} {_window!._quickSearch.Text}";
        var keepsPlace = view == _view;
        _view = view;
        var daysAt = keepsPlace && _days is { Exists: true } ? _days.Content.anchoredPosition.y : 0f;
        _days = null;
        ModPages.Clear(_parts!);

        var isOverview = tab.IsOverview && !IsSearching;
        var isToAnswer = tab.Group == MailGroup.ToAnswer;
        var y = ReaderTop;
        if (isOverview && page.Waiting.Count + page.GoodToKnow.Count > 0)
        {
            y = 63f;
            if (page.Waiting.Count > 0) y = DrawAnswers(page.Waiting, y);
            if (page.GoodToKnow.Count > 0) y = DrawGoodToKnow(page.GoodToKnow, y);
        }
        else if (!isToAnswer && page.Waiting.Count > 0) y = DrawAnswerLine(page.Waiting, y);

        var left = page.All.Count == 0 || isToAnswer ? 0f : DaysWide;
        if (left > 0f) DrawDays(page, y, isOverview, daysAt);
        var (wide, high) = (_width - left, _height - y);
        NativeUi.Panel(_parts!).Place(left, y, wide, high);

        var entries = new List<MailList.Entry>();
        var (title, counted, rows, words) = (tab.Name, new List<MailItem>(), new List<MailItem>(), (Read: "", Delete: ""));
        if (IsSearching && !isToAnswer) title = T("Search results");
        if (isToAnswer)
        {
            counted.AddRange(page.Waiting);
            foreach (var day in page.Waiting.GroupBy(i => i.Day)) AddDay(entries, DayName(day.Key), day.ToArray());
        }
        else if (isOverview && Chosen(page) is { } chosen)
        {
            counted.AddRange(chosen.Items);
            rows.AddRange(chosen.Rows);
            title = _isMonth ? MonthName(chosen.Start) : $"{Weekday(chosen.Start)}, {T($"{chosen.Start:d MMMM yyyy}")}";
            words = _isMonth ? (T("Read this month"), T("Delete this month")) : (T("Read this day"), T("Delete this day"));
            if (_isMonth) AddMonth(entries, page, chosen);
            else AddChosenDay(entries, page, chosen, high - 86f);
        }
        else
        {
            // The buttons take what the list below shows, so nothing newer than the chosen day.
            var days = From(page).ToArray();
            counted.AddRange(days.SelectMany(d => d.Items));
            rows.AddRange(days.SelectMany(d => d.Rows));
            words = (T($"Read all {rows.Count(i => i.Unread)}"), T($"Delete all {rows.Count}"));
            foreach (var day in days) if (day.Rows.Count > 0) AddDay(entries, DayName(day.Start), day.Rows);
        }
        if (entries.Count == 0) entries.Add(new(60f, Draw: (into, width) => Write(into, T("Nothing here."), 18f, Look.Soft, 10f, 10f, width - 20f, 40f)));

        DrawHead(left + 20f, y + 10f, wide - 40f, title, counted, rows, words.Read, words.Delete);
        _list!.Place(left + 20f, y + 76f, wide - 20f, high - 86f);
        _list.Show(entries, keepsPlace);
    }

    private static MailPeriod? Chosen(MailPage page)
    {
        if (_isMonth && _start is { } start && page.Months.FirstOrDefault(m => m.Start.Year == start.Year && m.Start.Month == start.Month) is { } month) return month;
        _isMonth = false;
        return From(page).FirstOrDefault() ?? page.Days.LastOrDefault();
    }

    private static void DrawHead(float x, float y, float width, string title, List<MailItem> counted, List<MailItem> rows, string read, string delete)
    {
        var head = Ui.Empty(_parts!, "Head");
        Ui.Place(head, x, y, width, 56f);
        var right = width;
        if (rows.Any(i => i.Email is { IsActive: false })) Button(delete, _deleteIcon, () => MailPage.AskDelete(rows.Select(i => i.Email)));
        if (rows.Any(i => i.Unread)) Button(read, _readIcon, () => MailPage.MarkRead(rows.Select(i => i.Email)));

        var name = Write(head, title, 26f, Color.white, 0f, 8f, 10f, 40f, bold: true);
        var wide = Mathf.Min(right - 20f, WidthOf(name));
        Ui.Place(name.rectTransform, 0f, 8f, wide, 40f);
        var unread = counted.Count(i => i.Unread);
        var count = CountOf(counted.Count) + (unread > 0 ? ", " + T($"{unread} unread") : "");
        if (counted.Count > 0) Write(head, count, 16f, Look.Soft, wide + 14f, 12f, Mathf.Max(0f, right - wide - 34f), 36f);

        void Button(string text, Image? source, Action run)
        {
            const float high = 38f;
            var part = Click(head, text, Color.clear, run);
            var start = 0f;
            if (source != null)
            {
                var icon = Ui.Empty(part, "Icon").gameObject.AddComponent<Image>();
                Ui.CopyImage(source, icon);
                icon.raycastTarget = false;
                // As large as the game has it. Its pictures have room around them, so another size would make them tiny.
                var size = source.rectTransform.rect.size;
                size = size.x > 1f && size.y > 1f ? size * Mathf.Min(1f, high / size.y) : new Vector2(22f, 22f);
                Ui.Place(icon.rectTransform, 0f, (high - size.y) / 2f, size.x, size.y);
                start = size.x + 8f;
            }
            var words = Write(part, text, 17f, Color.white, start, 0f, 10f, high);
            var full = WidthOf(words);
            Ui.Place(words.rectTransform, start, 0f, full, high);
            Ui.Place(part, right - start - full, 9f, start + full, high);
            right -= start + full + 26f;
        }
    }

    private static void AddDay(List<MailList.Entry> entries, string title, IReadOnlyList<MailItem> items)
    {
        if (entries.Count > 0) entries.Add(new(14f));
        entries.Add(new(34f, Draw: (into, width) => DrawLine(into, title, $"{items.Count}", width)));
        entries.AddRange(items.Select(Entry));
    }

    private static MailList.Entry Entry(MailItem item) => new(MailRow.Height + MailRow.Gap, item);
    private static MailList.Entry NarrowEntry(MailItem item) => new((IsLong(item.Email) ? MailRow.Tall : MailRow.Height) + MailRow.Gap, item);

    private static bool IsLong(DataEmail email)
    {
        var subject = email.Subject ?? "";
        if (subject.Length <= 25) return false; // Fits with the widest letters too.
        if (Long.TryGetValue(subject, out var isLong)) return isLong;
        return Long[subject] = _ruler!.GetPreferredValues(Plain(email), 10000f, 0f).x > NarrowWide - 24f - MailRow.NarrowSides;
    }

    private static void AddHeading(List<MailList.Entry> entries, string title, string count, Action? run = null)
    {
        entries.Add(new(38f, Draw: (into, width) =>
        {
            Heading(into, title, count, 0f, 0f);
            if (run == null) return;
            var text = T("Read them in a row");
            var part = Click(into, text, Color.clear, run);
            Ui.Place(part, width - 260f, 0f, 260f, 34f);
            Write(part, text, 15f, Link, 0f, 0f, 260f, 34f, bold: true, right: true);
        }));
    }

    /// <summary>The chosen day with its two parts. Below it the day before, as far as there is room without scrolling.</summary>
    private static void AddChosenDay(List<MailList.Entry> entries, MailPage page, MailPeriod day, float room)
    {
        var (club, news) = (day.Rows.Where(i => !i.WorldNews).ToArray(), day.Rows.Where(i => i.WorldNews).ToArray());
        if (club.Length > 0)
        {
            AddHeading(entries, T("Your club"), day.Above > 0 ? T($"{club.Length} here, {day.Above} above") : $"{club.Length}");
            entries.AddRange(club.Select(Entry));
        }
        if (news.Length > 0)
        {
            if (club.Length > 0) entries.Add(new(12f));
            AddHeading(entries, T("World news"), $"{news.Length}", () => Open((news.FirstOrDefault(i => !i.Email.IsRead) ?? news[0]).Email));
            entries.AddRange(news.Select(Entry));
        }
        if (day.Rows.Count == 0)
            entries.Add(new(50f, Draw: (into, width) => Write(into, day.Items.Count > 0 ? T("All of this day's emails are above.") : T("No emails."), 16f, Look.Soft, 10f, 0f, width - 20f, 48f)));

        var earlier = page.Days.Where(d => d.Start < day.Start && d.Items.Count > 0).Take(2).ToArray();
        if (earlier.Length == 0) return;
        var before = earlier[0];
        var name = (day.Start - before.Start).Days == 1 && day.Start == Today ? T($"Yesterday: {DayName(before.Start)}") : DayName(before.Start);
        var (theirs, others) = (before.Rows.Where(i => !i.WorldNews).ToArray(), before.Rows.Where(i => i.WorldNews).ToArray());
        var needed = entries.Sum(e => e.Height) + 56f + theirs.Length * 50f + (others.Length > 0 ? 72f : 0f);
        entries.Add(new(18f));
        if (before.Rows.Count == 0 || needed + (earlier.Length > 1 ? 88f : 0f) > room)
        {
            entries.Add(Leads(name, before.Items, Counts(before), () => PickDay(before.Start)));
            return;
        }
        AddHeading(entries, name, before.Above > 0 ? T($"{before.Rows.Count} here, {before.Above} above") : $"{before.Rows.Count}");
        entries.AddRange(theirs.Select(Entry));
        if (others.Length > 0)
        {
            var unread = others.Count(i => i.Unread);
            entries.Add(Leads(T("World news"), others, CountOf(others.Length) + (unread > 0 ? ", " + T($"{unread} unread") : ""), () => PickDay(before.Start)));
        }
        if (earlier.Length < 2) return;
        entries.Add(new(18f));
        entries.Add(Leads(DayName(earlier[1].Start), earlier[1].Items, Counts(earlier[1]), () => PickDay(earlier[1].Start)));

        static string Counts(MailPeriod of) => CountOf(of.Items.Count) + (of.Above > 0 ? ", " + T($"{of.Above} above") : "");
    }

    private static void AddMonth(List<MailList.Entry> entries, MailPage page, MailPeriod month)
    {
        // Some days of this month can be in the list of days instead.
        var ids = month.Items.Select(i => i.Day).ToHashSet();
        foreach (var day in page.Days.Where(d => ids.Contains(d.Start) && d.Rows.Count > 0)) AddDay(entries, DayName(day.Start), ClubFirst(day).ToArray());
        if (page.Months.FirstOrDefault(m => m.Start < month.Start) is not { } before) return;
        entries.Add(new(18f));
        entries.Add(Leads(MonthName(before.Start), before.Items, CountOf(before.Items.Count), () => PickDay(before.Items[0].Day, true)));
    }

    /// <summary>One row for several emails that leads to them.</summary>
    private static MailList.Entry Leads(string title, IReadOnlyList<MailItem> items, string count, Action run) => new(72f, Draw: (into, width) =>
    {
        var row = Click(into, title, RowColor, run);
        Ui.Place(row, 0f, 0f, width, 70f);
        Write(row, title, 16f, Color.white, 20f, 12f, width - 320f, 24f, bold: true);
        Write(row, string.Join(" · ", items.Take(4).Select(i => Plain(i.Email))), 15f, Look.Soft, 20f, 36f, width - 320f, 22f);
        Write(row, count, 15f, Look.Soft, width - 290f, 0f, 250f, 70f, right: true);
        Write(row, ">", 20f, Color.white, width - 30f, 0f, 20f, 70f, bold: true);
    });

    // ---- Above the days ----

    private static float DrawAnswers(IReadOnlyList<MailItem> items, float y)
    {
        const float gap = 15f;
        Heading(_parts!, T("To answer"), $"{items.Count}", 0f, y);
        // Those of mods don't hold up the day.
        if (items.All(i => i.Email.IsActive)) Write(_parts!, T("The next day starts once these are answered"), 15f, Look.Soft, _width - 800f, y, 800f, 36f, right: true);
        y += 40f;
        var columns = Math.Min(items.Count, 3);
        var high = items.Count is 2 or 3 ? 140f : 92f;
        var wide = (_width - gap * (columns - 1)) / columns;
        for (var i = 0; i < Math.Min(items.Count, 6); i++)
        {
            var (x, top) = (i % columns * (wide + gap), y + i / columns * (high + 10f));
            if (i == 5 && items.Count > 6)
            {
                var more = Click(_parts!, "More to answer", CardColor, () => PickAnswers(items[5].Email));
                Ui.Place(more, x, top, wide, high);
                Write(more, T($"{items.Count - 5} more to answer"), 18f, Color.white, 30f, 0f, wide - 80f, high, bold: true);
                Write(more, ">", 20f, Color.white, wide - 36f, 0f, 20f, high, bold: true);
            }
            else DrawCard(items[i].Email, x, top, wide, high, items.Count);
        }
        var rows = (Math.Min(items.Count, 6) + columns - 1) / columns;
        return y + rows * high + (rows - 1) * 10f + 14f;
    }

    /// <summary>All that need an answer. Without group tabs, the first one that has no card opens, with the others beside it.</summary>
    private static void PickAnswers(DataEmail first)
    {
        var tab = Array.FindIndex(Tabs, t => t.Group == MailGroup.ToAnswer);
        if (tab >= 0) PickTab(tab);
        else Open(first);
    }

    private static void DrawCard(DataEmail email, float x, float y, float wide, float high, int count)
    {
        var card = Click(_parts!, $"Answer {email.Pointer}", CardColor, () => Open(email));
        Ui.Place(card, x, y, wide, high);
        Ribbon(card, RibbonOf(email), 0f, 30f, high);
        Sender(card, email, 46f, (high - 64f) / 2f, 64f, 64f);
        var isTall = high > 100f;
        var fact = count <= 3 ? Fact(email, true) : "";
        var room = count == 1 && fact != "" ? wide / 2f - 140f : wide - 170f;
        var subject = Write(card, Plain(email), 18f, Color.white, 130f, 0f, room, 26f, bold: true);
        var (top, lines) = WidthOf(subject) > room ? (isTall ? 10f : 6f, 50f) : (isTall ? 20f : 18f, 26f);
        Ui.Place(subject.rectTransform, 130f, top, room, lines);
        Wrap(subject);
        var below = top + lines;
        Write(card, email.Author.Name, 15f, Look.Soft, 130f, below, room, 22f);
        if (isTall && fact != "")
        {
            Ui.Rule(card, 130f, below + 28f, wide - 146f);
            Ui.Shrink(Write(card, fact, 16f, Color.white, 130f, below + 37f, wide - 146f, 24f));
        }
        else if (fact != "") Write(card, fact, 16f, Color.white, wide / 2f, 0f, wide / 2f - 50f, high, right: true);
        SetDot(Dot(card, wide - 26f, 11f), email.IsRead);
    }

    /// <summary>In a tab the answers take one line, but they never go away.</summary>
    private static float DrawAnswerLine(IReadOnlyList<MailItem> items, float y)
    {
        var line = Click(_parts!, "To answer line", BarColor, () => PickAnswers(items[0].Email));
        Ui.Place(line, 0f, y, _width, 42f);
        Write(line, T($"{items.Count} to answer"), 16f, Color.white, 15f, 0f, 400f, 42f, bold: true);
        Write(line, string.Join(", ", items.Take(4).Select(i => Plain(i.Email))), 15f, Look.Soft, 430f, 0f, _width - 470f, 42f, right: true);
        Write(line, ">", 20f, Color.white, _width - 28f, 0f, 20f, 42f, bold: true);
        return y + 54f;
    }

    private static float DrawGoodToKnow(IReadOnlyList<MailItem> items, float y)
    {
        const float gap = 12f, high = 78f;
        Heading(_parts!, T("Good to know"), $"{items.Count}", 0f, y);
        Write(_parts!, T("Unread from the last 7 days"), 15f, Look.Soft, _width - 800f, y, 800f, 36f, right: true);
        y += 38f;
        var wide = (_width - gap * (items.Count - 1)) / items.Count;
        for (var i = 0; i < items.Count; i++)
        {
            var (item, email) = (items[i], items[i].Email);
            var cell = Click(_parts!, $"Know {email.Pointer}", CellColor, () => Open(email));
            Ui.Place(cell, i * (wide + gap), y, wide, high);
            SetDot(Dot(cell, 9f, 32f), email.IsRead);
            Ribbon(cell, RibbonOf(email), 31f, 28f, high);
            Wrap(Write(cell, Plain(email), 16f, Color.white, 71f, 8f, wide - 85f, 42f, bold: true));
            Write(cell, email.Author.Name, 14f, Look.Soft, 71f, 52f, wide - 215f, 20f);
            Write(cell, ShortDay(item.Day), 14f, Look.Soft, wide - 144f, 52f, 130f, 20f, right: true);
        }
        return y + high + 14f;
    }

    // ---- The days on the left ----

    private static void DrawDays(MailPage page, float y, bool isOverview, float at)
    {
        const float wide = DaysWide - 20f;
        var months = page.Months;
        var older = months.SelectMany(m => m.Items).Select(i => i.Day).ToHashSet();
        var days = page.Days.Where(d => !older.Contains(d.Start)).ToArray();
        var first = _isMonth ? null : From(page).FirstOrDefault()?.Start;
        var high = days.Length * 64f + (months.Count > 0 ? 36f + months.Count * 46f : 0f) + 70f;
        _days = NativeUi.Scroll(_parts!, DaysWide, _height - y, Mathf.Max(high, _height - y)).Place(0f, y);
        var into = _days.Content;
        var top = 0f;
        foreach (var day in days)
        {
            var isChosen = first == day.Start;
            var cell = Click(into, $"Day {day.Start:yyyy-MM-dd}", isChosen ? Selected : RowColor, () => PickDay(day.Start));
            Ui.Place(cell, 0f, top, wide, 62f);
            var name = Write(cell, DayName(day.Start), 16f, Color.white, 16f, 8f, 10f, 24f, bold: true);
            var count = Write(cell, isChosen ? CountOf(day.Items.Count) : $"{day.Items.Count}", 15f, Look.Soft, wide - 114f, 8f, 100f, 24f, right: true);
            float Room() => wide - 36f - Mathf.Min(100f, WidthOf(count));
            if (WidthOf(name) > Room()) count.text = $"{day.Items.Count}"; // The name of the day matters more than the word.
            Ui.Place(name.rectTransform, 16f, 8f, Room(), 24f);
            Ui.Shrink(name);
            var parts = new List<string>();
            if (!isOverview) parts.Add(T($"{day.Unread} unread"));
            else
            {
                if (day.Waiting > 0) parts.Add(T($"{day.Waiting} to answer"));
                if (day.Club > 0) parts.Add(T($"{day.Club} club"));
                if (day.News > 0) parts.Add(T($"{day.News} news"));
            }
            Write(cell, string.Join(", ", parts), 14f, Look.Soft, 16f, 33f, wide - 30f, 20f);
            top += 64f;
        }
        if (months.Count > 0)
        {
            var line = Ui.Empty(into, "Older");
            Ui.Place(line, 0f, top, wide, 36f);
            DrawLine(line, T("Older"), "", wide);
            top += 36f;
        }
        foreach (var month in months)
        {
            var isChosen = _isMonth && _start is { } start && (start.Year, start.Month) == (month.Start.Year, month.Start.Month);
            var cell = Click(into, $"Month {month.Start:yyyy-MM}", isChosen ? Selected : MonthColor, () => PickDay(month.Items[0].Day, true));
            Ui.Place(cell, 0f, top, wide, 44f);
            var isRest = days.Any(d => d.Items.Count > 0 && (d.Start.Year, d.Start.Month) == (month.Start.Year, month.Start.Month));
            Write(cell, isRest ? T($"Rest of {month.Start:MMMM}") : MonthName(month.Start), 16f, Color.white, 14f, 0f, wide - 100f, 44f);
            Write(cell, $"{month.Items.Count}", 15f, Look.Soft, wide - 84f, 0f, 50f, 44f, right: true);
            Write(cell, ">", 18f, Color.white, wide - 24f, 0f, 20f, 44f, bold: true);
            top += 46f;
        }
        var note = Write(into, T($"{CountOf(page.All.Count)}, {page.All.Count(i => i.Unread)} unread. The game keeps the latest 500 and deletes the oldest."), 14f, Look.Soft, 16f, top + 8f, wide - 30f, 58f);
        (note.textWrappingMode, note.alignment) = (TextWrappingModes.Normal, TextAlignmentOptions.TopLeft);
        into.anchoredPosition = new Vector2(into.anchoredPosition.x, Mathf.Min(at, Mathf.Max(0f, high - (_height - y))));
    }

    // ---- An open email ----

    /// <summary>Takes the buttons away from an email that was answered. The game only does this while it draws its own list.</summary>
    private static void RefreshAnswered()
    {
        if (!_wasActive || _order[_at].Email.IsActive) return;
        _wasActive = false;
        _window!._emailView.Refresh();
    }

    private static void DrawReading(Tab tab)
    {
        var view = _window!._emailView;
        var item = _order[_at];
        if (IsThere(item)) RefreshAnswered();
        else if (view.GetEmail()?.Pointer == item.Email.Pointer) view.Clear();

        Ui.Remove(_bar);
        _bar = Click(_beside!, "Back to the emails", BarColor, Back);
        Ui.Place(_bar, 0f, ReaderTop, 488f, 46f);
        Write(_bar, "<", 20f, Color.white, 14f, 0f, 20f, 46f, bold: true);
        Write(_bar, tab.IsOverview ? T("Overview") : tab.Name, 16f, Link, 36f, 0f, 220f, 46f, bold: true);
        Write(_bar, DayName(item.Day), 15f, Look.Soft, 256f, 0f, 218f, 46f, right: true);

        _narrow!.Place(0f, ReaderTop + 52f, NarrowWide, _height - ReaderTop - 52f);
        if (_listed != _sections)
        {
            _listed = _sections;
            var entries = new List<MailList.Entry>();
            foreach (var section in _sections)
            {
                if (entries.Count > 0) entries.Add(new(14f));
                AddHeading(entries, section.Title, $"{section.Items.Count}");
                entries.AddRange(section.Items.Select(NarrowEntry));
            }
            _narrow.Show(entries, _beside!.gameObject.activeSelf); // It was on screen already if only a new request came.
        }
        else _narrow.Refresh();
        _narrow.Reveal(item.Email);

        // These stay, so that a key pressed again on one of them goes on to the next email.
        const float gap = 15f, high = 54f;
        var wide = (_width - ReaderLeft - gap) / 2f;
        var y = Mathf.Min(_readerBottom + 10f, _height - high);
        _previous ??= NewStep("Previous email", false, ReaderLeft);
        _next ??= NewStep("Next email", true, ReaderLeft + wide + gap);
        Fill(_previous, Neighbour(false), T("Previous"));
        Fill(_next, Neighbour(true), T("Next"));

        RectTransform NewStep(string name, bool forward, float x)
        {
            var step = Click(_beside!, name, BarColor, () => Move(forward));
            Ui.Place(step, x, y, wide, high);
            Write(step, forward ? ">" : "<", 20f, Color.white, forward ? wide - 32f : 16f, 0f, 20f, high, bold: true);
            var words = Write(step, "", 15f, Look.Soft, 44f, 0f, wide - 88f, high, right: forward);
            words.name = "Words";
            Wrap(words);
            return step;
        }

        void Fill(RectTransform step, int? to, string name)
        {
            var words = Native.Inside(step, "Words").GetComponent<TMP_Text>();
            if (to is not { } at) words.text = name;
            else
            {
                var target = _order[at];
                var isAnswer = target.Group == MailGroup.ToAnswer && MailPage.NeedsAnswer(target.Email);
                var label = isAnswer ? T("Next to answer") : target.Day != item.Day && target.Day < item.Day && item.Group != MailGroup.ToAnswer ? DayName(target.Day) : name;
                words.text = $"{(isAnswer && step != _next ? name : label)}  <b><color=#FFFFFF>{Plain(target.Email)}</color></b>";
            }
            step.GetComponent<Button>().interactable = to != null;
            var group = step.GetComponent<CanvasGroup>();
            if (group == null) group = step.gameObject.AddComponent<CanvasGroup>();
            group.alpha = to != null ? 1f : 0.45f;
        }
    }

    // ---- Small parts ----

    internal static RectTransform Click(Transform into, string name, Color back, Action run)
    {
        var rect = Ui.Box(into, name, back);
        var button = rect.gameObject.AddComponent<Button>();
        button.onClick.AddListener((UnityAction)(() => Guard(run)));
        Ui.Hover(rect);
        // Without a mouse the selected one has to be seen.
        var colors = button.colors;
        colors.selectedColor = colors.highlightedColor;
        colors.disabledColor = colors.normalColor; // Otherwise the light under the mouse stays on, brighter than anything else.
        button.colors = colors;
        return rect;
    }

    internal static TextMeshProUGUI Write(Transform into, string text, float size, Color color, float x, float y, float width, float height, bool bold = false, bool right = false)
    {
        var words = Ui.Text(into, text, size, color, right ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft);
        (words.textWrappingMode, words.overflowMode) = (TextWrappingModes.NoWrap, TextOverflowModes.Ellipsis);
        if (bold) words.fontStyle = FontStyles.Bold;
        Ui.Place(words.rectTransform, x, y, width, height);
        return words;
    }

    /// <summary>Lets words take two lines, if their place is high enough for them.</summary>
    internal static void Wrap(TextMeshProUGUI words)
    {
        (words.textWrappingMode, words.lineSpacing) = (TextWrappingModes.Normal, -10f);
        Ui.Shrink(words);
    }

    /// <summary>The room words need on one line.</summary>
    private static float WidthOf(TMP_Text words) => Mathf.Ceil(words.GetPreferredValues(words.text, 10000f, 0f).x) + 4f;

    /// <summary>A subject without the game's links in it. Names in it can have a _, so that stays.</summary>
    internal static string Plain(DataEmail email) => Regex.Replace(email.Subject ?? "", "<[^>]+>", "");

    private static string Quiet(object count) => $"<size=16><color=#A9B1BE>{count}</color></size>";

    private static void Heading(Transform into, string title, string count, float x, float y) => NativeUi.Heading(into, $"{title} {Quiet(count)}").Place(x, y);

    /// <summary>Words, a thin line, and a number at the end of it.</summary>
    private static void DrawLine(RectTransform into, string title, string count, float width)
    {
        var words = Write(into, title, 15f, Color.white, 2f, 0f, 10f, 30f, bold: true);
        var wide = Mathf.Min(width - 60f, WidthOf(words));
        Ui.Place(words.rectTransform, 2f, 0f, wide, 30f);
        Ui.Rule(into, wide + 14f, 15f, width - wide - 50f);
        Write(into, count, 15f, Look.Soft, width - 44f, 0f, 42f, 30f, right: true);
    }

    /// <summary>The game's own dot, in the colours it has for read and unread.</summary>
    internal static Image Dot(Transform into, float x, float y)
    {
        var rect = Ui.Empty(into, "Dot");
        var image = rect.gameObject.AddComponent<Image>();
        Ui.CopyImage(_window!._emailRowPrefab._unreadSmall, image);
        image.raycastTarget = false;
        Ui.Place(rect, x, y, 14f, 14f);
        return image;
    }

    internal static void SetDot(Image dot, bool isRead) => dot.color = isRead ? Look.C(0x767D89) : Look.C(0xFFE81A);

    /// <summary>
    /// Which of its coloured ribbons the game gives an email. Its own row decides that, for a copy that isn't waiting, as all those that
    /// are get the same one.
    /// </summary>
    internal static int RibbonOf(DataEmail email)
    {
        if (email.Author.ImageType == ImageLoaderType.NEWSLOGO) return NewsRibbon;
        if (_probe == null) _probe = UnityEngine.Object.Instantiate(_window!._emailRowPrefab, Native.Workshop, false);
        _probe.Init(new DataEmail
        {
            Author = email.Author, Content = email.Content, Date = email.Date, IsIncoming = email.IsIncoming, Subject = "", Greetings = "", BodyBeforeContent = "", BodyAfterContent = "", Closing = "",
        }, _window!._emailView);
        for (var i = 1; i < _probe._icons.Length; i++) if (_probe._icons[i].activeSelf) return i;
        return -1;
    }

    /// <summary>The picture of who sent an email, in the middle of its place whatever its shape. Unity keeps a wide one at its pivot, which is the corner otherwise.</summary>
    internal static void Sender(Transform into, DataEmail email, float x, float y, float wide, float high)
    {
        var rect = NativeUi.Sender(into, email).Place(x, y, wide, high).Rect;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = new Vector2(x + wide / 2f, -y - high / 2f);
    }

    /// <summary>
    /// One of the game's ribbons, hanging from the top. It gets smaller as a whole, and what is longer than its place is cut off. Little is
    /// left of it there, as it fades out.
    /// </summary>
    internal static void Ribbon(Transform into, int kind, float x, float wide, float high)
    {
        if (kind < 0) return;
        var place = Ui.Empty(into, "Ribbon");
        Ui.Place(place, x, 0f, wide, high);
        place.gameObject.AddComponent<RectMask2D>();
        var part = Native.Take($"MailRibbon{kind}", place, () => _window!._emailRowPrefab._icons[kind].transform, model =>
        {
            var size = _window!._emailRowPrefab._icons[kind].GetComponent<RectTransform>().rect.size;
            Native.Size(model, size.x > 1f ? size.x : 34f, size.y > 1f ? size.y : 60f);
        });
        if (part == null) return;
        var scale = wide / part.sizeDelta.x;
        part.localScale = new Vector3(scale, scale, 1f);
    }

    /// <summary>What an email is about in a few words, for the kinds that have a number to show.</summary>
    internal static string Fact(DataEmail email, bool isLong)
    {
        switch (email.Content?.GetIl2CppType().Name)
        {
            case nameof(TransferNewsContent):
                var deals = email.Content.Cast<TransferNewsContent>().OffersData.Snapshot().Where(o => o != null).ToList();
                if (deals.Count == 0) return "";
                var (count, biggest) = (T(deals.Count, "1 deal", $"{deals.Count} deals"), deals.Max(o => o.TransferPrice));
                return isLong && biggest > 0 ? T($"{count}, biggest ${biggest:N0}") : count;
            case nameof(TransferOfferContent):
                var price = email.Content.Cast<TransferOfferContent>().ContractData?.TransferPrice ?? 0;
                // After the first round the other club's price is in CounterOffer, as on the card in the email.
                var offer = PendingOffer.In(email);
                if (offer is { Kind: OfferKind.BidForYours or OfferKind.Haggling } && offer.Offer.CounterOffer > 0) price = offer.Offer.CounterOffer;
                return price <= 0 ? "" : isLong && offer?.Kind != OfferKind.Haggling ? T($"${price:N0} offered") : $"${price.ToString("N0", Translations.Culture)}";
            case nameof(TournamentRegistrationContent):
                if (!isLong || email.Content.Cast<TournamentRegistrationContent>().TournamentData is not { } tournament) return "";
                return T($"Starts {new DateTime(tournament.DateStart.Ticks):d MMMM}, prize pool ${tournament.PrizeFund:N0}");
            case nameof(LawsuitEmailContent):
                return isLong && email.Content.Cast<LawsuitEmailContent>().LawsuitData?.FineAmount is { } fine ? T($"A claim of ${fine:N0}") : "";
            default: return "";
        }
    }

    internal static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;
    private static string CountOf(int count) => T(count, "1 email", $"{count} emails");
    private static string Weekday(DateTime day) => day.ToString("dddd", Translations.Culture);
    private static string DayName(DateTime day) => day == Today ? T("Today") : $"{Weekday(day)}, {T($"{day:d MMMM}")}";
    internal static string ShortDay(DateTime day) => day == Today ? T("Today") : T($"{day:d MMMM}");
    private static string MonthName(DateTime month) => T($"{month:MMMM yyyy}");
}
