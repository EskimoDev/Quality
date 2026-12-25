using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>
/// Home with fixed places, see <see cref="HomePanels.Arrange"/>. A layer lies over the page's three columns, which turn invisible but keep
/// running, as the game fills them without asking. Its own parts move into the layer while they are shown, and back when Home isn't arranged.
/// </summary>
internal static class HomeGrid
{
    internal const string Organization = "game.organization", Today = "game.today", Featured = "game.featured", Results = "game.results", Ranking = "game.ranking";
    internal static readonly string[] GamePanels = { Organization, Today, Featured, Results, Ranking };

    /// <summary>The size of one place, in the units of the layer.</summary>
    internal const float Width = 520f, Height = 200f;
    private const float FrameTop = 43f, FrameEnd = 6f, Side = 20f, Pad = 13f, Inner = Width - 2f * Side;

    /// <summary>One of the game's parts, with where it belongs.</summary>
    private sealed record Part(RectTransform Rect, Transform Parent, int Index, Vector2 AnchorMin, Vector2 AnchorMax, Vector2 Pivot, Vector2 Position, Vector2 Size);

    /// <summary>What is known of one Home page of the game. The columns are found before anything moves, as the parts in them lead there.</summary>
    internal sealed class Page
    {
        internal readonly HomeWindow_rd2 Home;
        internal readonly RectTransform Rect, Left, Middle, Right, List;
        internal readonly RectTransform? Title;

        internal Page(HomeWindow_rd2 home)
        {
            Home = home;
            Rect = home.GetComponent<RectTransform>();
            Left = home.orgRt.parent.GetComponent<RectTransform>();
            Middle = home.todayMatchesHolder.parent.GetComponent<RectTransform>();
            List = home.ranksScrollRect.GetComponent<RectTransform>();
            Right = List.parent.GetComponent<RectTransform>();
            var title = Right.Find("titleHolder");
            Title = title != null ? title.GetComponent<RectTransform>() : null;
        }

        internal RectTransform[] Columns => new[] { Left, Middle, Right };

        // Only while the grid is on.
        internal RectTransform? Layer, Shelf, Scroller;
        internal readonly ScrollRect?[] Lists = new ScrollRect?[HomeLayout.Columns]; // In the scroller, one for each column.
        internal float Step = 40f; // How far one step of the wheel goes.
        internal readonly RectTransform?[] Sheets = new RectTransform?[HomeLayout.Pages];
        internal readonly bool[] IsDrawn = new bool[HomeLayout.Pages];
        internal readonly List<Image> Dots = new();
        internal readonly Dictionary<string, RectTransform> Boxes = new();
        internal readonly List<(RectTransform List, RectTransform[] Parts)> Stacks = new();
        internal HomeLayout Layout = HomeLayout.Parse("");
        internal GameObject? OrganizationTitle;
        internal Image? Frame;
        internal (int Width, int Height) Size; // Of the page, when the two below were measured.
        internal float Bottom; // Of the ranking, above the lower edge of its column.
        internal readonly float[] Offsets = new float[HomeLayout.Columns]; // From the middle of a column to that of its boxes.
        internal readonly float[] Lefts = new float[HomeLayout.Columns];
        internal bool HasFailed;

        // To undo it all.
        internal readonly List<(RectTransform Rect, Action Back)> Moved = new();
        internal readonly List<Image> Frames = new();
        internal readonly List<(CanvasGroup Group, float Alpha, bool Interactable, bool Blocks)> Hidden = new();
    }

    private static readonly Dictionary<IntPtr, Page> Pages = new();
    private static Page? _page;
    private static int _shown;
    private static float _nextTurn;
    private static bool _noWheel;

    /// <summary>A new career has a new page.</summary>
    internal static Page Of(HomeWindow_rd2 home)
    {
        if (Pages.TryGetValue(home.Pointer, out var known) && known.Left != null) return known;
        foreach (var old in Pages.Where(p => p.Value.Home == null || p.Value.Left == null).Select(p => p.Key).ToList()) Pages.Remove(old);
        return Pages[home.Pointer] = new(home);
    }

    // For the edit mode.

    /// <summary>Covers all places. Null while Home isn't arranged.</summary>
    internal static RectTransform? Layer => _page is { Layer: { } layer } && layer != null ? layer : null;

    /// <summary>Where a place is in the layer, from its top-left corner and downwards. In a column that scrolls, as if it was at its top.</summary>
    internal static Rect PlaceOf(int column, int place, int size) => new(_page?.Lefts[column] ?? 0f, place * Height, Width, size * Height);

    /// <summary>Where the object that the panels of a column are in begins. A column that scrolls has one of its own.</summary>
    internal static float OriginOf(int column) => _page is { Layout.Scrolls: true } page ? page.Lefts[column] : 0f;

    /// <summary>How far a column is scrolled down.</summary>
    internal static float ScrollOf(int column) => _page is { Layout.Scrolls: true } page ? page.Lists[column]!.content.anchoredPosition.y : 0f;

    /// <summary>Scrolls a column down, or up below 0.</summary>
    /// <returns>False if it can't go any further, or doesn't scroll.</returns>
    internal static bool ScrollColumn(int column, float down) => _page is { Layout.Scrolls: true } page && Move(page.Lists[column]!, down);

    /// <summary>The panel as it is drawn now, with its title. Null if it isn't on Home, or on a page or so far down that it wasn't shown yet.</summary>
    internal static RectTransform? Find(string id) => Layer != null && _page!.Boxes.TryGetValue(id, out var box) && box != null ? box : null;

    /// <summary>Called after the panels were drawn again. Everything from <see cref="Find"/> is a new object then.</summary>
    internal static event Action? Drawn;

    /// <summary>The page on screen, from 0. An empty second page can be shown too, to drop something on it.</summary>
    internal static int Shown
    {
        get => _shown;
        set
        {
            _shown = Math.Clamp(value, 0, HomeLayout.Pages - 1);
            if (Layer == null) return;
            if (ShowSheet(_page!)) Tell();
        }
    }

    /// <summary>A panel that can be on Home.</summary>
    /// <param name="Draw">Draws it into any box, with its title and frame, as wide and high as on Home. The game's own parts are copies there, so nothing leaves Home.</param>
    internal sealed record Known(string Id, string Title, IReadOnlyList<HomeSize> Sizes, Action<RectTransform, HomeSize> Draw);

    /// <summary>All panels that are there now: the game's own first, then those of the mods.</summary>
    internal static IReadOnlyList<Known> All
    {
        get
        {
            if (Layer == null) return Array.Empty<Known>();
            var page = _page!;
            return GamePanels.Concat(HomePanels.All.OrderBy(e => e.Order).Select(e => e.Id)).Distinct()
                .Select(id => new Known(id, TitleOf(page, id), SizesOf(id), (box, size) => Fill(page, box, id, size, false))).ToList();
        }
    }

    /// <summary>What is drawn: the layout without panels that aren't there now, such as those of a mod that was taken out.</summary>
    internal static HomeLayout Placed => _page!.Layout;

    /// <summary>The layout to begin with, for going back to it.</summary>
    internal static HomeLayout Start => HomeLayout.Parse(HomePanels.Arranged?.Start ?? "").Only(IsKnown);

    /// <summary>The dot at a point of the layer, a little larger than it is drawn. Below 0 if there is none.</summary>
    internal static int DotAt(Vector2 at)
    {
        if (Layer is not { } layer || Placed.Scrolls || Mathf.Abs(at.x - layer.sizeDelta.x - DotsAside) > DotStep) return -1;
        var number = Mathf.FloorToInt((at.y - layer.sizeDelta.y / 2f) / DotStep + HomeLayout.Pages / 2f);
        return number is >= 0 and < HomeLayout.Pages ? number : -1;
    }

    /// <summary>Moves the drawn panels to their places in a layout, and hides those that aren't in it. Nothing is drawn or saved.</summary>
    /// <param name="except">A panel to leave where it is.</param>
    internal static void Put(HomeLayout layout, string? except = null)
    {
        var page = _page!;
        foreach (var (id, box) in page.Boxes)
        {
            if (id == except || box == null) continue;
            var spot = layout.Find(id);
            box.gameObject.SetActive(spot != null);
            if (spot is not { } at) continue;
            var holder = HolderOf(page, at);
            if (box.parent != holder) box.SetParent(holder, false);
            Place(box, at);
            Dress(box);
        }
        Stretch(page, layout, except != null);
    }

    private static RectTransform HolderOf(Page page, HomeSpot spot) => page.Layout.Scrolls ? page.Lists[spot.Column]!.content : page.Sheets[spot.Page]!;

    private static void Place(RectTransform box, HomeSpot spot)
    {
        var place = PlaceOf(spot.Column, spot.Place, spot.Size);
        Ui.Place(box, place.x - OriginOf(spot.Column), place.y, place.width, place.height);
    }

    /// <summary>Makes the columns that scroll as long as their panels, with one more place below them while Home is edited.</summary>
    /// <param name="keep">Not shorter than before, so that a column stays where it is while one of its panels is dragged elsewhere.</param>
    private static void Stretch(Page page, HomeLayout layout, bool keep = false)
    {
        if (!page.Layout.Scrolls) return;
        for (var i = 0; i < page.Lists.Length; i++)
        {
            var length = keep ? Math.Max(layout.LengthOf(i), page.Layout.LengthOf(i)) : layout.LengthOf(i);
            if (HomeEditor.IsOpen) length++;
            var content = page.Lists[i]!.content;
            Ui.SetHeight(content, length * Height);
            content.anchoredPosition = new Vector2(0f, Mathf.Clamp(content.anchoredPosition.y, 0f, Math.Max(0, length - HomeLayout.Places) * Height));
        }
    }

    /// <summary>Saves another layout and moves the panels there. Only those that are new or have another size are drawn.</summary>
    internal static void Keep(HomeLayout next)
    {
        var page = _page!;
        var before = page.Layout;
        HomePanels.Keep(page, () => Save(next));
        page.Layout = next;
        // Today's matches leaves out the featured one while that has a panel of its own.
        var isOther = (before.Find(Featured) == null) != (next.Find(Featured) == null);
        foreach (var (id, box) in page.Boxes.ToList())
        {
            if (next.Find(id) is { } spot && spot.Size == before.Find(id)?.Size && !(isOther && id == Today)) continue;
            if (id == Ranking) HomePanels.ShowHidden(); // An open tab has switched the game's list off.
            page.Boxes.Remove(id);
            Discard(box);
        }
        if (next.Scrolls != before.Scrolls)
        {
            _shown = 0;
            Array.Clear(page.IsDrawn, 0, page.IsDrawn.Length);
            ShowSheet(page);
        }
        else if (next.Scrolls) DrawNear(page);
        else foreach (var spot in next.Spots) if (page.IsDrawn[spot.Page] && !page.Boxes.ContainsKey(spot.Id)) DrawSpot(page, spot);
        Put(next);
        ShowDots(page);
    }

    /// <summary>Destroys a box, but not the game's parts in it.</summary>
    internal static void Discard(RectTransform? box)
    {
        if (box == null) return;
        if (_page is { } page && page.Shelf != null)
        {
            Rescue(page, box);
            page.Stacks.RemoveAll(s => s.List == null || s.List.IsChildOf(box));
        }
        UnityEngine.Object.DestroyImmediate(box.gameObject);
    }

    /// <summary>While Home is edited, the title makes room for the minus, and the tabs of the ranking for the sizes.</summary>
    internal static void Dress(RectTransform box)
    {
        var isEdited = HomeEditor.IsOpen;
        box.GetChild(0).gameObject.SetActive(!isEdited); // The sign before the title.
        var title = box.GetChild(1).GetComponent<RectTransform>();
        title.anchoredPosition = new Vector2(isEdited ? Side + 12f : Side, title.anchoredPosition.y);
        for (var i = 2; i < box.childCount; i++)
            if (box.GetChild(i) is var part && part.name == HomePanels.TabMark && part.Find("Tabs") != null) part.gameObject.SetActive(!isEdited);
    }

    /// <summary>Everything as it is without the edit mode.</summary>
    internal static void EndEdit()
    {
        if (Layer == null) return;
        Put(Placed);
        if (_shown > 0 && Placed.Spots.All(s => s.Page == 0)) Shown = 0;
        else ShowDots(_page!);
    }

    // The layout.

    /// <summary>True while a layout is saved. Whoever saves it draws what has changed, so the setting doesn't have to.</summary>
    internal static bool IsSaving { get; private set; }

    private static void Save(HomeLayout next)
    {
        IsSaving = true;
        try { HomePanels.Arranged!.Save(next.ToString() is { Length: > 0 } text ? text : "none"); } // Nothing at all would mean the layout to start with.
        finally { IsSaving = false; }
    }

    /// <summary>The one in use. Until the player has changed something, it is the one to start with, and is worked out anew each time.</summary>
    internal static HomeLayout Layout
    {
        get
        {
            if (HomePanels.Arranged is not { } arranged) return HomeLayout.Parse("");
            var saved = arranged.Read();
            if (!string.IsNullOrWhiteSpace(saved)) return HomeLayout.Parse(saved);
            var layout = HomeLayout.Parse(arranged.Start);
            if (!HomePanels.CarryOver) return layout;

            // What the player had on Home before stays there.
            layout = layout.Only(id => EntryOf(id) is not { } entry || HomePanels.IsShown(entry));
            foreach (var entry in HomePanels.All.OrderBy(e => e.Order))
                if (layout.Find(entry.Id) == null && HomePanels.IsShown(entry)) layout = layout.AddFree(entry.Id, (int)entry.Sizes[0], 1, (int)entry.Column);
            return layout;
        }
    }

    /// <summary>Saves another layout and draws it.</summary>
    internal static void Change(HomeLayout next)
    {
        if (HomePanels.Arranged == null) return;
        Save(next);
        HomePanels.DrawIfChanged();
    }

    private static HomePanels.Entry? EntryOf(string id) => HomePanels.All.FirstOrDefault(e => e.Id == id);
    private static bool IsKnown(string id) => GamePanels.Contains(id) || EntryOf(id) != null;

    internal static IReadOnlyList<HomeSize> SizesOf(string id) => id switch
    {
        Organization => new[] { HomeSize.Medium },
        Featured => new[] { HomeSize.Small },
        Results => new[] { HomeSize.Small, HomeSize.Medium },
        Today or Ranking => new[] { HomeSize.Small, HomeSize.Medium, HomeSize.Large },
        _ => EntryOf(id)?.Sizes ?? Array.Empty<HomeSize>(),
    };

    // Moving the game's parts. All of this runs after every Renew, so it has to be quick.

    /// <summary>
    /// Makes the page ready for the grid, or gives everything back to the game. The game switches its parts on again each time it fills the
    /// page, so this has to run then, also when no panel has to be drawn.
    /// </summary>
    /// <returns>Whether the grid is on.</returns>
    internal static bool Settle(Page page)
    {
        var isResized = page.Size != PageSize.Of(page.Rect);
        if (isResized) page.HasFailed = false; // There may be room now.
        if (!IsWanted(page))
        {
            if (page.Layer != null) Leave(page);
            return false;
        }
        try
        {
            if (page.Layer == null)
            {
                if (!page.Home.gameObject.activeInHierarchy) return false; // Nothing can be measured. The game fills the page when it opens.
                Enter(page);
            }
            else if (isResized && page.Home.gameObject.activeInHierarchy && !Skips.IsSkipping) EnterAgain(page); // Nothing is drawn during a skip, so the panels would be gone until its end.
            Measure(page);
            // The game asks this one whether to light it, a frame from now, and switches it on itself when it needs it.
            page.Home.featuredMatch.gameObject.SetActive(false);
            page.Home.bgContoller.HideFeaturedLights();
            foreach (var (list, parts) in page.Stacks) Stack(list, parts);
            return true;
        }
        catch (Exception e)
        {
            GiveUp(page, e);
            return false;
        }
    }

    private static bool IsWanted(Page page)
    {
        if (HomePanels.Arranged is not { } arranged || page.HasFailed || GlobalValues.IsTutorial || GlobalValues.DataTeam == null) return false;
        try { return arranged.IsOn(); }
        catch (Exception e) { Plugin.Logger.LogError($"{arranged.ModId}: could not check whether Home is arranged: {e}"); return false; }
    }

    private static void GiveUp(Page page, Exception problem)
    {
        page.HasFailed = true;
        Plugin.Logger.LogError($"Home can't be arranged, so it stays as the game has it: {problem}");
        Leave(page);
    }

    /// <summary>For another shape of screen. The columns can only be measured with the game's parts in them. The player stays on the same page and as far down.</summary>
    private static void EnterAgain(Page page)
    {
        var (shown, scrolled) = (_shown, page.Lists.Select(list => list!.content.anchoredPosition).ToList());
        TakeApart(page);
        Enter(page);
        _shown = shown;
        for (var i = 0; i < scrolled.Count; i++) page.Lists[i]!.content.anchoredPosition = scrolled[i];
    }

    private static void Enter(Page page)
    {
        page.Size = PageSize.Of(page.Rect);
        var home = page.Home;
        if (page.Title == null) throw new InvalidOperationException("the title of the ranking isn't there");
        HomePanels.Clear(page);
        foreach (var column in page.Columns) LayoutRebuilder.ForceRebuildLayoutImmediate(column);

        _page = page;
        _shown = 0;
        page.Frame = HomePanels.FindFrame(home.orgRt) ?? HomePanels.FindFrame(home.teamRt);
        try { page.OrganizationTitle = HomePanels.TitleOf(home); }
        catch (Exception e) { Plugin.Logger.LogWarning($"Could not find the title of Organization: {e.Message}"); }
        page.Bottom = page.Right.InverseTransformPoint(page.List.TransformPoint(new Vector3(0f, page.List.rect.yMin))).y - page.Right.rect.yMin;
        for (var i = 0; i < page.Offsets.Length; i++)
        {
            var (column, box) = (page.Columns[i], i == 2 ? page.List : MiddleOf(page.Columns[i]));
            page.Offsets[i] = column.InverseTransformPoint(box.TransformPoint(box.rect.center)).x - column.rect.center.x;
        }

        var roots = page.Columns.Select(column => RootOf(home, column)).ToList();
        var last = page.Right.transform;
        while (last.parent != home.transform) last = last.parent;
        page.Layer = Ui.Empty(home.transform, "QualityGrid");
        page.Layer.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        page.Layer.SetSiblingIndex(last.GetSiblingIndex() + 1);
        page.Shelf = Ui.Empty(page.Layer, "Shelf");
        Hide(page.Shelf.gameObject.AddComponent<CanvasGroup>());
        for (var i = 0; i < page.Sheets.Length; i++) page.Sheets[i] = Ui.Empty(page.Layer, "Page");
        AddDots(page);
        AddColumns(page);

        // First remember them all, as each one that leaves moves up the others.
        var wanted = new[] { home.orgRt, home.eventsTitleRt, home.eventsRt, page.List, home.skrimsTitle.GetComponent<RectTransform>(), home.skrimsHolder,
            home.upcomingTourneysTitle.GetComponent<RectTransform>(), home.upcomingTourneysHolder };
        var parts = wanted.Where(rect => !wanted.Any(other => other != rect && rect.IsChildOf(other)))
            .Select(rect => new Part(rect, rect.parent, rect.GetSiblingIndex(), rect.anchorMin, rect.anchorMax, rect.pivot, rect.anchoredPosition, rect.sizeDelta))
            .OrderBy(part => part.Index).ToList();
        var sizes = parts.Select(part => part.Rect.rect.size).ToList();
        foreach (var part in parts)
        {
            var speeds = part.Rect.GetComponentsInChildren<ScrollRect>(true).Select(list => (List: list, Speed: list.scrollSensitivity)).ToList();
            page.Moved.Add((part.Rect, () =>
            {
                PutBack(part);
                foreach (var (list, speed) in speeds) if (list != null) list.scrollSensitivity = speed; // See Quiet.
            }));
        }
        for (var i = 0; i < parts.Count; i++)
        {
            var rect = parts[i].Rect;
            // The panels have frames of their own. The ranking keeps the game's, as its list and scroll bar are fitted to it.
            var frame = rect == home.orgRt ? HomePanels.FindFrame(rect)
                : rect == home.eventsRt || rect == home.skrimsHolder || rect == home.upcomingTourneysHolder ? rect.GetComponent<Image>() : null;
            if (frame != null && frame.enabled && frame.GetComponent<Mask>() == null)
            {
                page.Frames.Add(frame);
                frame.enabled = false;
            }
            rect.SetParent(page.Shelf, false);
            // One that was never laid out has no width yet.
            Ui.Place(rect, 0f, 0f, sizes[i].x >= 400f ? sizes[i].x : Width, sizes[i].y);
        }

        foreach (var root in roots.Distinct())
        {
            var group = root.GetComponent<CanvasGroup>();
            if (group == null) group = root.gameObject.AddComponent<CanvasGroup>();
            page.Hidden.Add((group, group.alpha, group.interactable, group.blocksRaycasts));
            Hide(group);
        }
    }

    private static void Hide(CanvasGroup group) => (group.alpha, group.interactable, group.blocksRaycasts) = (0f, false, false);

    /// <summary>What has to disappear for a column: its scroll box, or the column itself. The next task and the tournaments must not be in it.</summary>
    private static Transform RootOf(HomeWindow_rd2 home, Transform column)
    {
        var root = column;
        for (var at = column; at != home.transform; at = at.parent)
        {
            if (at == null) throw new InvalidOperationException($"{column.name} isn't on the page");
            if (at.GetComponent<ScrollRect>() != null) root = at;
        }
        if (home.taskTxt.transform.IsChildOf(root) || home.activeTourneyHolder.IsChildOf(root)) throw new InvalidOperationException($"{root.name} has more than a column in it");
        return root;
    }

    /// <summary>Puts the layer over the columns, wherever this resolution has them.</summary>
    private static void Measure(Page page)
    {
        var home = page.Home.transform;
        var middles = page.Columns.Select((column, i) => At(column, r => new Vector2(r.center.x + page.Offsets[i], r.center.y)).x).ToArray();
        // The title's middle is 17 below the top of its place.
        var top = At(page.Title!, r => r.center).y + 17f;
        var room = top - At(page.Right, r => new Vector2(0f, r.yMin + page.Bottom)).y;
        const float all = HomeLayout.Places * Height;
        var scale = room >= all - 20f ? 1f : room / all;
        if (!(scale > 0.3f) || !(middles[0] < middles[1] && middles[1] < middles[2])) throw new InvalidOperationException($"the columns aren't where they should be: {string.Join(", ", middles)}, {room} high");

        for (var i = 0; i < middles.Length; i++) page.Lefts[i] = (middles[i] - middles[0]) / scale;
        var layer = page.Layer!;
        Ui.Place(layer, 0f, 0f, page.Lefts[^1] + Width, all);
        layer.localScale = new Vector3(scale, scale, 1f);
        layer.localPosition = new Vector3(middles[0] - Width * scale / 2f, top);
        for (var i = 0; i < page.Sheets.Length; i++) Ui.Place(page.Sheets[i]!, 0f, 0f, layer.sizeDelta.x, all);
        Ui.Place(page.Scroller!, 0f, 0f, layer.sizeDelta.x, all);
        for (var i = 0; i < page.Lists.Length; i++) Ui.Place(page.Lists[i]!.transform.parent.GetComponent<RectTransform>(), page.Lefts[i], 0f, Width + BarRoom, all);

        Vector3 At(RectTransform rect, Func<Rect, Vector2> point)
        {
            var at = point(rect.rect);
            return home.InverseTransformPoint(rect.TransformPoint(new Vector3(at.x, at.y)));
        }
    }

    /// <summary>A column can be wider than the boxes in it, so a box says where the middle is.</summary>
    private static RectTransform MiddleOf(RectTransform column)
    {
        for (var i = 0; i < column.childCount; i++)
        {
            var box = column.GetChild(i).GetComponent<RectTransform>();
            if (box != null && box.gameObject.activeSelf && box.rect.width >= Inner) return box;
        }
        return column;
    }

    /// <summary>Gives everything back. The game then fills the page once more, as the number of results depends on the room in its column.</summary>
    private static void Leave(Page page)
    {
        HomeEditor.Close(); // It can have one of the parts in its hand.
        TakeApart(page);
        if (GamePages.Current == "home" && page.Home.gameObject.activeInHierarchy && GlobalValues.DataTeam != null) Ui.Safely("filling Home again", page.Home.Renew);
    }

    private static void TakeApart(Page page)
    {
        HomePanels.Clear(page);
        // In the order they had, so that each one finds its old place.
        foreach (var (rect, back) in page.Moved) if (rect != null) Ui.Safely("a part of Home", back);
        foreach (var frame in page.Frames) if (frame != null) frame.enabled = true;
        foreach (var (group, alpha, interactable, blocks) in page.Hidden)
            if (group != null) (group.alpha, group.interactable, group.blocksRaycasts) = (alpha, interactable, blocks);
        page.Moved.Clear();
        page.Frames.Clear();
        page.Hidden.Clear();
        page.Boxes.Clear();
        page.Stacks.Clear();
        page.Dots.Clear();
        if (page.Layer != null) UnityEngine.Object.DestroyImmediate(page.Layer.gameObject);
        (page.Layer, page.Shelf, page.Scroller) = (null, null, null);
        Array.Clear(page.Lists, 0, page.Lists.Length);
        Array.Clear(page.Sheets, 0, page.Sheets.Length);
        Array.Clear(page.IsDrawn, 0, page.IsDrawn.Length);
    }

    private static void PutBack(Part part)
    {
        var rect = part.Rect;
        rect.SetParent(part.Parent, false);
        rect.SetSiblingIndex(part.Index);
        (rect.anchorMin, rect.anchorMax, rect.pivot) = (part.AnchorMin, part.AnchorMax, part.Pivot);
        (rect.sizeDelta, rect.anchoredPosition) = (part.Size, part.Position);
    }

    // Drawing.

    /// <summary>Another number when a panel in the layout has something else to show.</summary>
    internal static int State(Page page)
    {
        try
        {
            var (home, layout) = (page.Home, Layout);
            var state = HashCode.Combine(layout.ToString(), HomeMatches.State(), HasToday(), home.skrimsHolder.gameObject.activeSelf, home.upcomingTourneysHolder.gameObject.activeSelf);
            foreach (var left in page.Lefts) state = HashCode.Combine(state, Mathf.RoundToInt(left)); // The panels are placed by these.
            foreach (var spot in layout.Spots) if (EntryOf(spot.Id) is { State: not null } entry) state = HashCode.Combine(state, HomePanels.StateOf(entry));
            return state;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Could not check whether Home has changed: {e}");
            return 0;
        }
    }

    internal static void Draw(Page page)
    {
        try
        {
            Empty(page);
            page.Layout = Layout.Only(IsKnown);
            _page = page;
            ShowSheet(page);
        }
        catch (Exception e)
        {
            GiveUp(page, e);
            return;
        }
        Tell();
    }

    private static void Tell() => Ui.Safely("arranging Home", () => Drawn?.Invoke());

    /// <summary>Takes the panels away. The game's parts leave them first, as they would go with them.</summary>
    private static void Empty(Page page)
    {
        HomePanels.ShowHidden();
        page.Stacks.Clear();
        foreach (var box in page.Boxes.Values)
        {
            if (box == null) continue;
            Rescue(page, box);
            UnityEngine.Object.DestroyImmediate(box.gameObject);
        }
        page.Boxes.Clear();
        Array.Clear(page.IsDrawn, 0, page.IsDrawn.Length);
    }

    private static void Rescue(Page page, RectTransform box)
    {
        foreach (var (rect, _) in page.Moved) if (rect.IsChildOf(box)) rect.SetParent(page.Shelf, false);
    }

    /// <summary>Shows the sheet of the current page, or the columns that scroll, and draws what hasn't been drawn yet.</summary>
    /// <returns>Whether a page was drawn for the first time.</returns>
    private static bool ShowSheet(Page page)
    {
        var scrolls = page.Layout.Scrolls;
        if (scrolls) _shown = 0;
        else ToTop(page);
        page.Scroller!.gameObject.SetActive(scrolls);
        for (var i = 0; i < page.Sheets.Length; i++) page.Sheets[i]!.gameObject.SetActive(!scrolls && i == _shown);
        ShowDots(page);
        if (scrolls)
        {
            Stretch(page, page.Layout);
            DrawNear(page);
            return false;
        }
        if (page.IsDrawn[_shown]) return false;
        page.IsDrawn[_shown] = true;
        // One that was moved here while this page was hidden is drawn already.
        foreach (var spot in page.Layout.Spots.Where(s => s.Page == _shown && !page.Boxes.ContainsKey(s.Id))) DrawSpot(page, spot);
        return true;
    }

    private static void DrawSpot(Page page, HomeSpot spot)
    {
        var box = Ui.Empty(HolderOf(page, spot), HomePanels.Mark);
        page.Boxes[spot.Id] = box;
        Place(box, spot);
        Fill(page, box, spot.Id, (HomeSize)spot.Size, true);
        if (!_noWheel) Quiet(box);
    }

    /// <summary>Draws the panels of columns that scroll which are on screen or up to a place below it. While Home is edited, all of them.</summary>
    private static void DrawNear(Page page)
    {
        foreach (var spot in page.Layout.Spots)
            if (!page.Boxes.ContainsKey(spot.Id) && (HomeEditor.IsOpen || spot.Place * Height < ScrollOf(spot.Column) + (HomeLayout.Places + 1) * Height)) DrawSpot(page, spot);
    }

    /// <summary>For the edit mode, which needs a panel for each of its outlines.</summary>
    internal static void DrawNear() { if (Placed.Scrolls) DrawNear(_page!); }

    /// <summary>The dots are there when the second page has something on it, and always while Home is edited.</summary>
    internal static void ShowDots() { if (Layer != null) ShowDots(_page!); }

    private static void ShowDots(Page page)
    {
        var two = !page.Layout.Scrolls && (_shown > 0 || HomeEditor.IsOpen || page.Layout.Spots.Any(s => s.Page > 0));
        for (var i = 0; i < page.Dots.Count; i++)
        {
            page.Dots[i].transform.parent.gameObject.SetActive(two);
            page.Dots[i].color = Color.white with { a = i == _shown ? 1f : 0.28f };
        }
    }

    /// <summary>Draws a panel into a box of its size: the title, the frame and what is in it.</summary>
    /// <param name="real">False draws copies of the game's parts, which then stay where they are.</param>
    private static void Fill(Page page, RectTransform box, string id, HomeSize size, bool real)
    {
        var modId = EntryOf(id)?.ModId ?? Plugin.Id;
        var title = TitleOf(page, id);
        try
        {
            var heading = HomePanels.Heading(box, title, Side, 2f);
            var home = page.Home;
            switch (id)
            {
                case Organization:
                    Parts(page, box, size, real, home.orgRt, home.eventsTitleRt, home.eventsRt);
                    break;
                case Today when !HasToday() && Instead(home) is { Length: > 0 } parts:
                    Parts(page, box, size, real, parts);
                    break;
                case Today when home.skrimsHolder.gameObject.activeSelf && HasToday():
                    // The game has the invitations in its left column then. Here they come before the matches, as they wait for an answer.
                    var matches = Ui.Empty(box, "Matches");
                    Ui.Place(matches, 0f, 0f, Inner, 0f);
                    Ui.SetHeight(matches, HomePanels.Fill(matches, Inner, modId, title, panel => HomeMatches.DrawToday(panel, HomeSize.Large)).ContentHeight);
                    Parts(page, box, size, real, home.skrimsHolder, matches);
                    if (!real) UnityEngine.Object.DestroyImmediate(matches.gameObject);
                    break;
                case Today:
                    DrawPanel(box, size, modId, title, panel =>
                    {
                        if (HasToday()) HomeMatches.DrawToday(panel, size);
                        else panel.Note(T("No matches today."));
                    });
                    break;
                case Featured:
                    DrawPanel(box, size, modId, title, panel => HomeMatches.DrawFeatured(panel, size));
                    break;
                case Results:
                    DrawPanel(box, size, modId, title, panel => HomeMatches.DrawResults(panel, size));
                    break;
                case Ranking when size == HomeSize.Small:
                    DrawPanel(box, size, modId, title, DrawPlace);
                    break;
                case Ranking:
                    DrawRanking(page, box, size, heading, real);
                    break;
                default:
                    var entry = EntryOf(id)!;
                    // A saved size may be one the panel no longer has. It then draws the next smaller one, or scrolls.
                    var fitting = entry.Sizes.Where(s => s <= size).DefaultIfEmpty(entry.Sizes[0]).Max();
                    DrawPanel(box, size, modId, title, panel => { if (entry.DrawSized is { } draw) draw(panel, fitting); else entry.Draw(panel); });
                    break;
            }
        }
        catch (Exception e)
        {
            Rescue(page, box);
            page.Stacks.RemoveAll(s => s.List == null || s.List.IsChildOf(box));
            for (var i = box.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(box.GetChild(i).gameObject);
            HomePanels.Heading(box, title, Side, 2f);
            DrawPanel(box, size, modId, title, _ => throw e); // Says so, and logs it.
        }
    }

    /// <summary>The frame of a panel, and a box in it that cuts off what is too large.</summary>
    private static RectTransform Inside(RectTransform box, HomeSize size)
    {
        var height = (int)size * Height - FrameTop - FrameEnd;
        HomePanels.Frame(box, 0f, FrameTop, Width, height);
        var inside = Ui.Empty(box, "Inside");
        Ui.Place(inside, 0f, FrameTop, Width, height);
        inside.gameObject.AddComponent<RectMask2D>();
        return inside;
    }

    private static void DrawPanel(RectTransform box, HomeSize size, string modId, string title, Action<Panel> draw)
    {
        var inside = Inside(box, size);
        var content = Ui.Empty(inside, "Content");
        var room = HomePanels.Room(size);
        Ui.Place(content, Side, Pad, Inner, room);
        var height = HomePanels.Fill(content, Inner, modId, title, draw).ContentHeight;
        Ui.SetHeight(content, height);
        if (height > room + 8f) // A line more in another language may use the free edge below.
            Scroll(inside, content, height);
    }

    /// <summary>Puts something that is higher than its frame into a list that scrolls.</summary>
    private static void Scroll(RectTransform inside, RectTransform content, float height)
    {
        var list = Ui.Scroll(inside, 0f, 0f, Width - 2f, inside.rect.height);
        Ui.SetHeight(list, height - 2f * content.anchoredPosition.y); // As much room below as above.
        content.SetParent(list, false);
    }

    /// <summary>The game's own boxes, one below the other. They can grow each time the game fills them, so there is always a list around them.</summary>
    private static void Parts(Page page, RectTransform box, HomeSize size, bool real, params RectTransform[] parts)
    {
        var inside = Inside(box, size);
        var list = Ui.Scroll(inside, 0f, 0f, Width - 2f, inside.rect.height);
        if (real)
        {
            foreach (var part in parts) part.SetParent(list, false);
            page.Stacks.Add((list, parts));
        }
        else parts = parts.Where(part => part.gameObject.activeSelf).Select(part => CopyOf(part, list)).ToArray();
        Stack(list, parts);
    }

    private static RectTransform CopyOf(RectTransform part, Transform into) => Native.Copy(part, into, part.name, _ => { });

    private static void Stack(RectTransform list, RectTransform[] parts)
    {
        const float gap = 8f;
        var y = 0f;
        foreach (var part in parts)
        {
            if (!part.gameObject.activeSelf) continue; // The game has nothing to show in it.
            var size = part.rect.size;
            Ui.Place(part, (Width - size.x) / 2f, y, size.x, size.y);
            y += size.y + gap;
        }
        Ui.SetHeight(list, Mathf.Max(0f, y - gap));
    }

    private static bool HasToday()
    {
        try { return HomeMatches.HasToday(); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check today's matches: {e}"); return true; } // The panel then says that something is wrong.
    }

    /// <summary>What the game shows on a day without matches. Both can be on, and the second one then needs its title.</summary>
    private static RectTransform[] Instead(HomeWindow_rd2 home)
    {
        var (invitations, tournaments) = (home.skrimsHolder.gameObject.activeSelf, home.upcomingTourneysHolder.gameObject.activeSelf);
        if (invitations && tournaments) return new[] { home.skrimsHolder, home.upcomingTourneysTitle.GetComponent<RectTransform>(), home.upcomingTourneysHolder };
        return invitations ? new[] { home.skrimsHolder } : tournaments ? new[] { home.upcomingTourneysHolder } : Array.Empty<RectTransform>();
    }

    private static void DrawRanking(Page page, RectTransform box, HomeSize size, TMP_Text heading, bool real)
    {
        var height = (int)size * Height - FrameTop - FrameEnd;
        var room = Ui.Empty(box, "Room");
        Ui.Place(room, 0f, FrameTop, Width, height);
        if (real)
        {
            heading.ForceMeshUpdate(true, false); // The tabs keep clear of the words, which have no size before this.
            if (HomePanels.DrawRankingTabs(box, heading.rectTransform, room, page.List.gameObject) is { } open)
            {
                if (open.Height - 2f * open.Content.anchoredPosition.y > height + 0.5f) Scroll(open.Box, open.Content, open.Height);
                return;
            }
        }
        var list = real ? page.List : CopyOf(page.List, box);
        // The game's frame reaches a little over its list. If it has none, it was around the column and ours takes its place.
        var frame = HomePanels.FindFrame(list);
        var over = frame != null ? Mathf.Clamp((frame.rectTransform.rect.height - list.rect.height) / 2f, 0f, 20f) : 10f;
        if (frame == null) HomePanels.Frame(box, 0f, FrameTop, Width, height);
        if (real) list.SetParent(box, false);
        list.SetAsLastSibling();
        var width = Mathf.Min(list.rect.width, Width);
        Ui.Place(list, (Width - width) / 2f, FrameTop + over, width, height - 2f * over);
    }

    /// <summary>The ranking where there is only room for our own place in it.</summary>
    private static void DrawPlace(Panel panel)
    {
        var club = GlobalValues.DataTeam;
        var table = new List<DataTeam>();
        foreach (var team in DataTeams.ERSTable()) table.Add(team);
        var place = table.FindIndex(t => t.Id == club.Id) + 1;
        var history = Rankings.History(club);
        var change = history.Count > 1 ? club.ERS - history[^2].Points : 0;
        panel.Numbers((place == 0 ? "-" : $"#{place}", T("place")), (T($"{club.ERS:N0}"), T("points")),
            (new(T($"{change:+#,0;-#,0;0}"), change > 0 ? Tone.Good : change < 0 ? Tone.Bad : Tone.Normal), T("this month")));
        if (place == 0 || table.Count < 2) return;

        var next = table[place == 1 ? 1 : place - 2];
        var gap = Math.Abs(next.ERS - club.ERS);
        panel.Note(gap == 0 ? T($"Level with {next.Name}.")
            : place == 1 ? T(gap, $"1 point ahead of {next.Name}.", $"{gap:N0} points ahead of {next.Name}.")
            : T(gap, $"1 point behind {next.Name}.", $"{gap:N0} points behind {next.Name}."));
    }

    // Titles.

    private static string TitleOf(Page page, string id)
    {
        var home = page.Home;
        switch (id)
        {
            case Organization: return WordsOf(page.OrganizationTitle) ?? T("Organization");
            case Today:
                var parts = HasToday() ? Array.Empty<RectTransform>() : Instead(home);
                return WordsOf(parts.Length == 0 ? home.todayMatchesTitle : parts[0] == home.skrimsHolder ? home.skrimsTitle : home.upcomingTourneysTitle) ?? T("Today's Matches");
            case Featured: return T("Featured Match");
            case Results: return WordsOf(home.recentMatchesTitle) ?? T("Recent Results");
            case Ranking: return WordsOf(page.Title!.gameObject) ?? T("ERS Global Ranking");
            default: return EntryOf(id) is { } entry ? Translations.Of(entry.ModId).Text(entry.Title) : id;
        }
    }

    /// <summary>The game's own words for a title, in the player's language. The sign before them is a text too, but a short one.</summary>
    private static string? WordsOf(GameObject? title)
    {
        if (title == null) return null;
        var words = title.GetComponentsInChildren<TMP_Text>(true).Select(t => t.text ?? "").OrderByDescending(t => t.Length).FirstOrDefault();
        return string.IsNullOrWhiteSpace(words) ? null : words;
    }

    // Two pages.

    private const float DotStep = 20f, DotsAside = 14f; // From one to the next, and from the edge of the places to their middle.

    private static void AddDots(Page page)
    {
        const float dot = 10f, click = 20f;
        for (var i = 0; i < HomeLayout.Pages; i++)
        {
            var number = i;
            var area = Ui.Box(page.Layer!, "Dot", Color.clear); // Larger than the dot, so it is easy to hit.
            area.anchorMin = area.anchorMax = new Vector2(1f, 0.5f);
            area.pivot = new Vector2(0.5f, 0.5f);
            area.anchoredPosition = new Vector2(DotsAside, ((HomeLayout.Pages - 1) / 2f - i) * DotStep);
            area.sizeDelta = new Vector2(click, click);
            area.gameObject.AddComponent<Button>().onClick.AddListener((UnityAction)(() => Ui.Safely("the pages of Home", () => Shown = number)));
            var face = Ui.Layer(area, "Face", Look.Rounded(5), Color.white, (click - dot) / 2f);
            page.Dots.Add(face.GetComponent<Image>());
        }
    }

    // Columns that scroll.

    private const float BarRoom = 14f; // Beside a column, for its scroll bar.

    private static void AddColumns(Page page)
    {
        if (page.Home.centerScrollRect is { } theirs && theirs != null) page.Step = Mathf.Clamp(theirs.scrollSensitivity, 40f, 100f);
        page.Scroller = Ui.Empty(page.Layer!, "Columns");
        for (var i = 0; i < page.Lists.Length; i++)
        {
            const float height = HomeLayout.Places * Height;
            var content = Ui.Scroll(Ui.Empty(page.Scroller, "Column"), 0f, 0f, Width + BarRoom, height);
            Ui.Place(content, 0f, 0f, Width, height);
            page.Lists[i] = content.parent.GetComponent<ScrollRect>();
        }
        if (!_noWheel) Quiet(page.Scroller);
    }

    private static void ToTop(Page page)
    {
        foreach (var list in page.Lists) list!.content.anchoredPosition = Vector2.zero;
    }

    private static bool IsScrolled(Page page)
    {
        if (!page.Layout.Scrolls) return false;
        for (var i = 0; i < page.Lists.Length; i++) if (ScrollOf(i) > 0.5f) return true;
        return false;
    }

    // The wheel.

    /// <summary>Unity gives the wheel to the list under the mouse, also when that is at its end. So the lists here leave it to <see cref="Turn"/>.</summary>
    private static void Quiet(RectTransform box)
    {
        foreach (var list in box.GetComponentsInChildren<ScrollRect>(true)) if (list.vertical) list.scrollSensitivity = 0f;
    }

    internal static void Tick()
    {
        if (Layer == null) return;
        var page = _page!;
        // Home opens on the first page, and with its columns at the top.
        if ((_shown > 0 || IsScrolled(page)) && GamePages.Current != "home")
        {
            ToTop(page);
            Shown = 0;
            return;
        }
        if (page.Layout.Scrolls && page.Boxes.Count < page.Layout.Spots.Count)
        {
            try { DrawNear(page); }
            catch (Exception e) { GiveUp(page, e); return; }
        }
        if (_noWheel || HomeEditor.IsHolding) return; // The edit mode reads the wheel itself then.
        try
        {
            if (Input.mouseScrollDelta.y is var turn && turn != 0f) Turn(Input.mousePosition, turn);
        }
        catch (Exception e)
        {
            _noWheel = true; // It would fail again on every frame. The dots still work, and Unity moves the lists again.
            Plugin.Logger.LogError($"The mouse wheel can't change the page of Home: {e}");
            foreach (var list in page.Layer!.GetComponentsInChildren<ScrollRect>(true)) if (list.vertical) list.scrollSensitivity = page.Step;
        }
    }

    /// <summary>
    /// What the wheel does at a point on the screen. A list there that can still move that way comes first, then its column. With fixed
    /// places the page turns, but not with the rest of a turn that has moved a list to its end.
    /// </summary>
    /// <param name="turn">Below 0 is down.</param>
    internal static void Turn(Vector2 mouse, float turn)
    {
        // One turn arrives over several frames.
        var isNew = Time.unscaledTime >= _nextTurn;
        _nextTurn = Time.unscaledTime + 0.25f;
        var events = EventSystem.current;
        if (_noWheel || Layer is not { } layer || events == null || GamePages.Current != "home" || ModMenu.IsOpen || UserContextMenu.IsOpen || StyledDropdown.IsListOpen || GamePages.IsCovered()) return;
        var canvas = layer.GetComponentInParent<Canvas>().rootCanvas;
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        if (!RectTransformUtility.RectangleContainsScreenPoint(layer, mouse, camera)) return;

        var page = _page!;
        var down = -turn * page.Step;
        if (!HomeEditor.IsOpen) // The lists don't get the wheel then.
        {
            var hits = new Il2CppSystem.Collections.Generic.List<RaycastResult>();
            events.RaycastAll(new PointerEventData(events) { position = mouse }, hits);
            if (hits.Count > 0 && hits[0].gameObject.transform is var hit && hit.IsChildOf(layer))
            {
                for (var list = hit.GetComponentInParent<ScrollRect>(); list != null && list.transform.IsChildOf(layer); list = list.transform.parent.GetComponentInParent<ScrollRect>())
                    if (Move(list, down)) return;
            }
            else if (page.Layout.Scrolls) return; // Something lies over the columns.
        }
        if (page.Layout.Scrolls)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, mouse, camera, out var at);
            ScrollColumn(Math.Max(0, Array.FindLastIndex(page.Lefts, left => left <= at.x)), down);
            return;
        }
        var next = _shown + (turn < 0f ? 1 : -1);
        if (!isNew || next is < 0 or >= HomeLayout.Pages || next > 0 && !HomeEditor.IsOpen && page.Layout.Spots.All(s => s.Page == 0)) return;
        Shown = next;
    }

    /// <summary>Scrolls a list down, or up below 0.</summary>
    /// <returns>False if it is at its end, or has nothing to scroll.</returns>
    private static bool Move(ScrollRect list, float down)
    {
        if (!list.vertical || list.content == null) return false;
        var view = list.viewport != null ? list.viewport : list.GetComponent<RectTransform>();
        var room = list.content.rect.height - view.rect.height;
        if (room < 1f) return false;
        var at = (1f - list.verticalNormalizedPosition) * room;
        var to = Mathf.Clamp(at + down, 0f, room);
        if (Mathf.Abs(to - at) < 0.05f) return false;
        list.verticalNormalizedPosition = 1f - to / room;
        return true;
    }
}
