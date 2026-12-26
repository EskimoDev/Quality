using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>
/// The edit mode of an arranged Home, see <see cref="HomePanels.Edit"/>. It lies over the page in one object of its own: a clear layer that
/// keeps clicks from the panels, a minus and sizes for each of them, and the bar with those that aren't on Home. While the mouse moves,
/// only what is already drawn is moved. All points are in the units of <see cref="HomeGrid.Layer"/>, from its top left corner and downwards.
/// </summary>
internal static class HomeEditor
{
    internal const string Name = "QualityHomeEditor";

    private const float SlideTime = 0.2f, HoldTime = 0.5f, PickUp = 6f;
    private const float Strip = 188f, BarGap = 12f, Beside = 28f, After = 30f; // The room above the places, and how far the bar reaches past them.
    private const float ColumnSide = 10f, ColumnTop = 8f; // How far a minus may reach past a column that scrolls.
    private const float AboveTitles = 8f, Edge = 60f, Slowest = 100f, Fastest = 1200f; // Holding a panel this near to the top or bottom turns the page, or scrolls, in units a second.
    private const float CardWidth = 196f, CardHeight = 86f, CardStep = 206f, FirstCard = 146f, TrayHeight = 114f;

    /// <summary>Where a panel would land. The cyan of the game's buttons, as amber already marks what is chosen.</summary>
    private static Color Landing => Look.C(0x35C4CC);

    /// <summary>The minus and the sizes of a panel. They move together with it. In a column that scrolls, their points count from its top.</summary>
    private sealed class Handle
    {
        internal Handle(string id, int size, RectTransform frame) => (Id, Size, Frame) = (id, size, frame);

        internal readonly string Id;
        internal readonly int Size;
        internal readonly RectTransform Frame;
        internal RectTransform? Box;
        internal bool IsShown;
        internal int Column;
        internal Vector2 At, From, To;
        internal float Began;

        internal void Move(Vector2 at)
        {
            At = at;
            var place = new Vector2(at.x - HomeGrid.OriginOf(Column), -at.y);
            Frame.anchoredPosition = place;
            if (Box != null) Box.anchoredPosition = place;
        }
    }

    /// <summary>A panel in the player's hand.</summary>
    /// <param name="Grip">Where in the panel the mouse holds it.</param>
    /// <param name="Page">The page it was picked up on, which is shown again if the drag is called off.</param>
    private sealed record Drag(string Id, int Size, Vector2 Grip, RectTransform Hand, int Page)
    {
        internal Vector2 At { get; set; }
        internal (int Page, int Column, int Place)? Target { get; set; }
        internal HomeLayout? Next { get; set; } // Null until the target was worked out.
    }

    private static RectTransform? _root;
    private static RectTransform _panels = null!, _aim = null!, _bar = null!, _hot = null!, _cardList = null!;
    private static Camera? _camera;
    private static NativeButton _undo = null!;
    private static NativeWindow? _question;
    private static IReadOnlyList<HomeGrid.Known> _known = Array.Empty<HomeGrid.Known>();
    private static readonly RectTransform[] Columns = new RectTransform[HomeLayout.Columns]; // What the outlines of a column are in. One that scrolls has its own.
    private static RectTransform[] _slots = Array.Empty<RectTransform>(); // The free places, or the end of each column that scrolls.
    private static readonly Dictionary<string, Handle> Handles = new();
    private static readonly Dictionary<string, RectTransform> Cards = new();
    private static readonly List<RectTransform> Controls = new();
    private static readonly List<(CanvasGroup Group, float Alpha, bool Interactable, bool Blocks)> Strips = new();
    private static readonly Stack<HomeLayout> Past = new();
    private static (string Id, bool IsCard, Vector2 At)? _press;
    private static Drag? _drag;
    private static Vector2 _mouse, _last;
    private static (int Page, float Since) _hold; // The page that holding the panel here leads to, see LeadsTo.
    private static float _cardsWidth, _cardRoom;
    private static int _page;
    private static bool _isTurning;

    internal static bool IsOpen { get; private set; }
    internal static bool IsDragging => _drag != null;

    /// <summary>From the press on, also before the panel has moved. The wheel belongs to the edit mode then.</summary>
    internal static bool IsHolding => _press != null;

    /// <summary>Off in the tests, which press, move and let go by themselves.</summary>
    internal static bool ReadsMouse { get; set; } = true;

    // Opening and closing.

    internal static void Open()
    {
        if (IsOpen || HomeGrid.Layer == null || GamePages.Current != "home" || CalendarController.Instance is not { IsDayInProgress: false }) return;
        IsOpen = true;
        Past.Clear();
        HomeGrid.Drawn += Renewed;
        Do(Build);
    }

    /// <summary>Ends the edit mode. What was changed stays, and a panel in the player's hand goes back.</summary>
    internal static void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        HomeGrid.Drawn -= Renewed;
        var drag = _drag;
        (_press, _drag) = (null, null);
        Ui.Safely("the top of Home", ShowStrip);
        Ui.Safely("the end of editing Home", () =>
        {
            if (drag != null) HomeGrid.Shown = drag.Page;
            HomeGrid.EndEdit();
        });
        Ui.Safely("the panel that was dragged", () => HomeGrid.Discard(drag?.Hand));
        Ui.Remove(_root);
        _root = null;
        Forget();
        Past.Clear();
        var question = _question;
        _question = null;
        question?.Close();
    }

    /// <summary>Escape ends the edit mode, unless something in front of it takes the key.</summary>
    internal static bool Escape()
    {
        if (!IsOpen || GamePages.IsCovered() || StyledDropdown.IsListOpen || UserContextMenu.IsOpen) return false;
        Close();
        return true;
    }

    private static void Do(Action run)
    {
        try { run(); }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Home can't be edited any more: {e}");
            Close();
        }
    }

    /// <summary>All panels were drawn again, so everything here is about objects that are gone.</summary>
    private static void Renewed()
    {
        if (!IsOpen || _isTurning) return;
        Do(() =>
        {
            var hand = _drag?.Hand;
            (_press, _drag) = (null, null);
            HomeGrid.Discard(hand);
            Build();
        });
    }

    private static void Forget()
    {
        Handles.Clear();
        Cards.Clear();
        Controls.Clear();
        _known = Array.Empty<HomeGrid.Known>();
    }

    internal static void Tick()
    {
        if (!IsOpen) return;
        if (_root == null || HomeGrid.Layer is not { } layer || _root.parent != layer.parent || GamePages.Current != "home" || CalendarController.Instance is not { IsDayInProgress: false })
        {
            Close();
            return;
        }
        Do(() =>
        {
            if (_page != HomeGrid.Shown) Show(_drag?.Next ?? HomeGrid.Placed);
            FollowColumns();
            Slide();
            if (ReadsMouse) ReadMouse();
            HoldToTurn();
            HoldAtEdge();
        });
    }

    /// <summary>Everything drawn over a column that scrolls moves with it.</summary>
    private static void FollowColumns()
    {
        if (!HomeGrid.Placed.Scrolls) return;
        for (var i = 0; i < Columns.Length; i++) Columns[i].anchoredPosition = new Vector2(ColumnSide, HomeGrid.ScrollOf(i) - ColumnTop);
    }

    // The mouse. Everything below ReadMouse only gets points on the screen.

    private static void ReadMouse()
    {
        Vector2 mouse = Input.mousePosition;
        var turn = Input.mouseScrollDelta.y;
        if (_press == null && _drag == null)
        {
            if (Input.GetMouseButtonDown(0) && !IsBehind()) Press(mouse);
            else if (turn != 0f && !IsBehind()) Wheel(mouse, turn);
            return;
        }
        if (!Application.isFocused) Cancel();
        else if (Input.GetMouseButtonUp(0)) Release(mouse);
        else if (!Input.GetMouseButton(0)) Cancel(); // Let go where the game couldn't see it.
        else
        {
            if (mouse != _mouse) Move(mouse);
            if (turn != 0f) Wheel(mouse, turn);
        }
    }

    internal static bool IsBehind() => ModMenu.IsOpen || GamePages.IsCovered() || UserContextMenu.IsOpen || StyledDropdown.IsListOpen;

    private static Vector2 PointOf(Vector2 screen)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(_root!, screen, _camera, out var point);
        return new Vector2(point.x, -point.y);
    }

    private static bool IsOn(RectTransform? rect, Vector2 screen) =>
        rect != null && rect.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(rect, screen, _camera);

    internal static void Press(Vector2 screen)
    {
        (_press, _mouse) = (null, screen);
        var at = PointOf(screen);
        // A button, which gets its click from the game. Those of a panel that is scrolled out of sight can be behind the bar.
        if (Controls.Any(c => IsOn(c, screen) && c.IsChildOf(_bar) == at.y < -BarGap)) return;
        if (IsOn(_cardList.parent.GetComponent<RectTransform>(), screen))
        {
            foreach (var (id, card) in Cards) if (IsOn(card, screen)) _press = (id, true, at);
            return;
        }
        if (at.y is < 0f or > HomeLayout.Places * HomeGrid.Height) return;
        foreach (var spot in HomeGrid.Placed.Spots)
            if (spot.Page == HomeGrid.Shown && HomeGrid.PlaceOf(spot.Column, spot.Place, spot.Size).Contains(InColumn(spot.Column, at))) _press = (spot.Id, false, at);
    }

    /// <summary>The same point, counted from the top of a column that may be scrolled.</summary>
    private static Vector2 InColumn(int column, Vector2 at) => new(at.x, at.y + HomeGrid.ScrollOf(column));

    internal static void Move(Vector2 screen)
    {
        _mouse = screen;
        var at = PointOf(screen);
        if (_drag == null)
        {
            if (_press is not { } press || (at - press.At).magnitude <= PickUp) return;
            _drag = Take(press.Id, press.IsCard, press.At);
        }
        Follow(_drag, at);
    }

    internal static void Release(Vector2 screen)
    {
        if (_drag is not { } drag) { _press = null; return; }
        if (screen.x < 0f || screen.y < 0f || screen.x > Screen.width || screen.y > Screen.height) { Cancel(); return; }
        Move(screen);
        LetGo(drag.Next!);
    }

    /// <summary>Puts everything back to where it was before the drag, and shows the page of then.</summary>
    internal static void Cancel()
    {
        if (_drag is { } drag) HomeGrid.Shown = drag.Page;
        LetGo(HomeGrid.Placed);
    }

    /// <summary>
    /// The wheel moves the cards sideways if there are more than fit. Elsewhere it turns the page or scrolls the column under a panel that is
    /// held. Without one, <see cref="HomeGrid.Tick"/> does that.
    /// </summary>
    internal static void Wheel(Vector2 screen, float turn)
    {
        if (IsOn(_hot.parent.GetComponent<RectTransform>(), screen)) ScrollCards(_cardList.anchoredPosition.x + turn * CardStep);
        else if (_press is { } press)
        {
            _last = PointOf(screen);
            TurnPage(_drag ?? Take(press.Id, press.IsCard, press.At), () => HomeGrid.Turn(screen, turn));
        }
    }

    private static void ScrollCards(float x) => _cardList.anchoredPosition = new Vector2(Mathf.Clamp(x, Mathf.Min(0f, _cardRoom - _cardsWidth), 0f), 0f);

    // Dragging.

    private static Drag Take(string id, bool isCard, Vector2 at)
    {
        var known = _known.First(k => k.Id == id);
        var spot = HomeGrid.Placed.Find(id);
        var size = spot?.Size ?? (int)known.Sizes[0];
        var grip = spot is { } s ? InColumn(s.Column, at) - HomeGrid.PlaceOf(s.Column, s.Place, s.Size).position : default;
        var box = isCard ? null : HomeGrid.Find(id) ?? throw new InvalidOperationException($"{id} isn't drawn");

        var hand = Ui.Empty(_root!, "Hand");
        Ui.Place(Ui.Box(hand, "Back", Look.WindowLow), 0f, 0f, HomeGrid.Width, size * HomeGrid.Height - 6f); // Ends with the panel's own frame, so there is only one.
        hand.anchorMin = hand.anchorMax = new Vector2(0f, 1f);
        hand.pivot = new Vector2(0.5f, 0.5f);
        hand.sizeDelta = new Vector2(HomeGrid.Width, size * HomeGrid.Height);
        hand.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
        // A panel from the bar is a copy as long as it is in the hand, so the game's own parts stay where they are until it is let go.
        var drag = new Drag(id, size, isCard ? new Vector2(HomeGrid.Width / 2f, 20f) : grip, hand, HomeGrid.Shown);
        _drag = drag; // From here on, closing puts everything back.
        _hold = (LeadsTo(at), float.PositiveInfinity); // The title of a panel in the first place is at the edge already.
        if (box != null) box.SetParent(hand, false);
        else
        {
            box = Ui.Empty(hand, "Panel");
            known.Draw(box, (HomeSize)size);
            HomeGrid.Dress(box);
        }
        Ui.Place(box, 0f, 0f, HomeGrid.Width, size * HomeGrid.Height);
        if (isCard) ShowCards();
        return drag;
    }

    private static void Follow(Drag drag, Vector2 at)
    {
        _last = at;
        drag.At = at - drag.Grip;
        var middle = drag.At + new Vector2(HomeGrid.Width, drag.Size * HomeGrid.Height) / 2f;
        drag.Hand.anchoredPosition = new Vector2(Mathf.Round(middle.x), -Mathf.Round(middle.y)); // Whole points keep its lines sharp.

        (int Page, int Column, int Place)? target = null;
        if (at.y >= -BarGap)
        {
            var column = 0;
            for (var i = 1; i < HomeLayout.Columns; i++) if (Away(i) < Away(column)) column = i;
            var last = HomeGrid.Placed.Scrolls ? HomeGrid.Placed.LengthOf(column) : HomeLayout.Places - drag.Size;
            target = (HomeGrid.Shown, column, Math.Clamp(Mathf.RoundToInt(InColumn(column, drag.At).y / HomeGrid.Height), 0, last));
        }
        if (drag.Next != null && target == drag.Target) return;

        // Always from the layout before the drag, so that passing over a place changes nothing.
        drag.Target = target;
        drag.Next = target is { } to ? HomeGrid.Placed.Drop(drag.Id, to.Page, to.Column, to.Place, drag.Size) : HomeGrid.Placed.Without(drag.Id);
        Show(drag.Next);

        float Away(int column) => Mathf.Abs(HomeGrid.PlaceOf(column, 0, 1).center.x - middle.x);
    }

    /// <summary>Holding a panel over the other page's dot, or at the edge towards that page, turns the page, also while the mouse is still.</summary>
    private static void HoldToTurn()
    {
        if (_drag is not { } drag) return;
        var to = LeadsTo(_last);
        if (to != _hold.Page) _hold = (to, Time.unscaledTime);
        if (to < 0 || to == HomeGrid.Shown || Time.unscaledTime - _hold.Since < HoldTime) return;
        TurnPage(drag, () => HomeGrid.Shown = to);
    }

    /// <summary>The page that holding a panel at a point leads to: that of a dot, the first at the top edge and the last at the bottom. Below 0 if there is none.</summary>
    private static int LeadsTo(Vector2 at)
    {
        var dot = HomeGrid.DotAt(at);
        if (dot >= 0 || HomeGrid.Placed.Scrolls) return dot;
        var near = EdgeAt(at);
        // At the top only the gap above the titles counts, as a panel for the first place is held by its title there.
        return near > 0f ? HomeLayout.Pages - 1 : near < 0f && at.y < AboveTitles ? 0 : -1;
    }

    /// <summary>Turns the page, or scrolls, under the panel in the hand.</summary>
    private static void TurnPage(Drag drag, Action turn)
    {
        _isTurning = true; // The page may be drawn for the first time now, and the drag goes on.
        try { turn(); }
        finally { _isTurning = false; }
        if (HomeGrid.Shown != _page)
        {
            drag.Next = null;
            _hold = (LeadsTo(_last), float.PositiveInfinity); // Not again until the mouse has left.
        }
        FollowColumns();
        Follow(drag, _last);
    }

    /// <summary>How near a point is to the top, below 0, or to the bottom, up to 1. The bar is no edge, as letting go there takes the panel off Home.</summary>
    private static float EdgeAt(Vector2 at)
    {
        const float bottom = HomeLayout.Places * HomeGrid.Height - Edge;
        return at.y < -BarGap ? 0f : Mathf.Clamp((at.y < Edge ? at.y - Edge : Mathf.Max(0f, at.y - bottom)) / Edge, -1f, 1f);
    }

    /// <summary>Holding a panel near the top or bottom scrolls the column under it, also while the mouse is still.</summary>
    private static void HoldAtEdge()
    {
        if (_drag is not { Target: { } target } drag) return;
        var near = EdgeAt(_last);
        if (near == 0f) return;
        // A slow frame must not make it jump.
        if (!HomeGrid.ScrollColumn(target.Column, Mathf.Sign(near) * Mathf.Lerp(Slowest, Fastest, Mathf.Abs(near)) * Mathf.Min(Time.unscaledDeltaTime, 0.05f))) return;
        FollowColumns();
        Follow(drag, _last);
    }

    private static void LetGo(HomeLayout next)
    {
        var drag = _drag;
        (_press, _drag) = (null, null);
        if (drag == null) return;
        try { Commit(next, (drag.Id, drag.At)); }
        finally { HomeGrid.Discard(drag.Hand); } // The panel has left it by now.
    }

    // Changes.

    /// <param name="flying">A panel that was let go, and where. It slides to its place from there.</param>
    private static void Commit(HomeLayout next, (string Id, Vector2 At)? flying = null, bool isUndo = false)
    {
        var before = HomeGrid.Placed;
        if (next.ToString() != before.ToString())
        {
            try { HomeGrid.Keep(next); }
            catch
            {
                Ui.Safely("putting Home back", () =>
                {
                    HomeGrid.Change(before);
                    HomePanels.Refresh();
                });
                throw;
            }
            if (!isUndo) Past.Push(before);
        }
        if (next.Scrolls != before.Scrolls) Build(); // Everything here is drawn for one of the two.
        else Fit(flying);
    }

    private static void Undo()
    {
        if (Past.Count > 0) Commit(Past.Pop(), isUndo: true);
    }

    private static void AskReset()
    {
        const float width = 560f, side = 60f, button = 44f;
        var turnOff = HomePanels.Arranged?.TurnOff;
        var window = _question = NativeUi.Window(T("Reset Home"), width, turnOff == null ? 220f : 275f);
        NativeUi.Text(window.Content, T("Which Home do you want back?")).Place(0f, 0f, width - side, 40f);
        Choice(50f, T("The layout to start with"), () => Commit(HomeGrid.Start));
        if (turnOff != null) Choice(105f, T("The game's own page"), () => { Close(); turnOff(); });

        void Choice(float y, string caption, Action run) => NativeUi.Button(window.Content, caption, () =>
        {
            window.Close();
            if (IsOpen) Do(run);
        }, ButtonColor.Cyan).Place(0f, y, width - side, button);
    }

    // What is on screen.

    private static void Build()
    {
        Ui.Remove(_root);
        Forget();
        var layer = HomeGrid.Layer ?? throw new InvalidOperationException("Home isn't arranged");
        var size = layer.sizeDelta;
        _root = Ui.Empty(layer.parent, Name);
        _root.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        Ui.Place(_root, 0f, 0f, size.x, size.y);
        (_root.localScale, _root.localPosition) = (layer.localScale, layer.localPosition);
        var canvas = _root.GetComponentInParent<Canvas>().rootCanvas;
        _camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        _known = HomeGrid.All;
        HomeGrid.DrawNear();

        // The cover is clear, but it catches the clicks. The dots beside the places and the scroll bars stay free.
        var scrolls = HomeGrid.Placed.Scrolls;
        if (!scrolls) Ui.Place(Ui.Box(_root, "Cover", Color.clear), -10f, -10f, size.x + 12f, size.y + 20f);
        else for (var i = 0; i < Columns.Length; i++) Ui.Place(Ui.Box(_root, "Cover", Color.clear), HomeGrid.OriginOf(i), 0f, HomeGrid.Width, size.y);
        _panels = Ui.Empty(_root, "Panels");
        Ui.Place(_panels, 0f, 0f, size.x, size.y);
        for (var i = 0; i < Columns.Length; i++) Columns[i] = scrolls ? DrawColumn(i, size.y) : _panels;
        _slots = new RectTransform[scrolls ? HomeLayout.Columns : HomeLayout.Columns * HomeLayout.Places];
        for (var i = 0; i < _slots.Length; i++)
        {
            var column = scrolls ? i : i / HomeLayout.Places;
            _slots[i] = Outline(Columns[column], "Free place", Color.white with { a = 0.3f }, Color.clear);
            PlaceOutline(_slots[i], column, scrolls ? 0 : i % HomeLayout.Places, 1);
        }
        _aim = Outline(_panels, "Target", Landing, Landing with { a = 0.04f });
        HideStrip(layer.parent);
        DrawBar(size.x + Beside + After, Strip / layer.localScale.y);
        HomeGrid.ShowDots();
        Fit();
    }

    /// <summary>For the outlines of a column that scrolls. It cuts them off where the panels are, but leaves room for the minus of the first one.</summary>
    private static RectTransform DrawColumn(int column, float height)
    {
        var view = Ui.Empty(_panels, "Column");
        Ui.Place(view, HomeGrid.OriginOf(column) - ColumnSide, -ColumnTop, HomeGrid.Width + ColumnSide + 2f, height + ColumnTop);
        view.gameObject.AddComponent<RectMask2D>();
        var inside = Ui.Empty(view, "Inside");
        Ui.Place(inside, ColumnSide, ColumnTop, HomeGrid.Width, height);
        return inside;
    }

    private static void PlaceOutline(RectTransform box, int column, int place, int size)
    {
        var at = HomeGrid.PlaceOf(column, place, size);
        Ui.Place(box, at.x - HomeGrid.OriginOf(column), at.y, at.width, at.height - 6f);
    }

    /// <summary>A panel like the ones below it, as wide as all of them, where the next task and the tournaments are otherwise.</summary>
    private static void DrawBar(float width, float height)
    {
        const float inner = 14f, line = 36f, top = 6f, side = 20f;
        var bar = _bar = Ui.Box(_root!, "Bar", Color.clear); // Clear, but it catches the clicks.
        Ui.Place(bar, -Beside, -height, width, height - BarGap);
        var x = width - After;
        foreach (var (caption, color, run) in new (string, ButtonColor, Action)[] { (T("Done"), ButtonColor.Green, Close), (T("Reset"), ButtonColor.Cyan, AskReset), (T("Undo"), ButtonColor.Cyan, Undo) })
        {
            var button = NativeUi.Button(bar, caption, () => Do(run), color);
            var wide = button.Seen.x;
            x -= wide;
            button.Place(x, top, wide, line);
            Controls.Add(button.Rect);
            _undo = button; // The last one.
            x -= inner;
        }
        var scrolls = HomeGrid.Placed.Scrolls;
        var ways = NativeUi.Tabs(bar, new[] { T("One screen"), T("Columns scroll") }, scrolls ? 1 : 0,
            to => Do(() => Commit(to == 1 ? HomeGrid.Placed.WithScrolling() : HomeGrid.Placed.WithPlaces())));
        x -= ways.Rect.sizeDelta.x + inner;
        ways.Place(x, top - 2f);
        Controls.Add(ways.Rect);
        x -= 24f;

        var title = HomePanels.Heading(bar, T("Edit Home"), Beside + side, top + 3f);
        var from = Beside + side + title.GetPreferredValues(title.text, 1000f, 0f).x + 28f;
        var help = Write(bar, scrolls ? T("Drag a panel to another place. The others make room.") : T("Drag a panel to another place. Whatever was there takes its old place."), 16f, Look.Soft);
        help.alignment = TextAlignmentOptions.Left; // On one line with the title.
        Ui.Place(help.rectTransform, from, top + 3f, Mathf.Max(0f, x - from), 30f);

        var tray = Ui.Empty(bar, "Tray");
        var room = width - Beside - After;
        Ui.Place(tray, Beside, top + 43f, room, TrayHeight);
        HomePanels.Frame(tray, 0f, 0f, room, TrayHeight);
        _hot = Outline(tray, "Hot", Landing, Landing with { a = 0.08f });
        var note = Ui.Text(tray, T("Not on Home. Drag one down to add it."), 14f, Look.Soft, TextAlignmentOptions.TopLeft);
        note.textWrappingMode = TextWrappingModes.Normal;
        Ui.Shrink(note);
        Ui.Place(note.rectTransform, side, 14f, FirstCard - side - inner, TrayHeight - 24f);
        var view = Ui.Empty(tray, "View");
        _cardRoom = room - FirstCard - side;
        Ui.Place(view, FirstCard, 0f, _cardRoom, TrayHeight);
        view.gameObject.AddComponent<RectMask2D>();
        _cardList = Ui.Empty(view, "Cards");
        Ui.Place(_cardList, 0f, 0f, 0f, TrayHeight);
    }

    /// <summary>Makes room for the bar. The game goes on filling both parts, so they only turn invisible.</summary>
    private static void HideStrip(Transform page)
    {
        if (Strips.Count > 0 || page.GetComponent<HomeWindow_rd2>() is not { } home) return;
        foreach (var part in new[] { home.taskTxt.transform, home.activeTourneyHolder })
        {
            var root = part;
            while (root.parent != page) root = root.parent;
            var group = root.GetComponent<CanvasGroup>();
            if (group == null) group = root.gameObject.AddComponent<CanvasGroup>();
            Strips.Add((group, group.alpha, group.interactable, group.blocksRaycasts));
            (group.alpha, group.interactable, group.blocksRaycasts) = (0f, false, false);
        }
    }

    private static void ShowStrip()
    {
        foreach (var (group, alpha, interactable, blocks) in Strips)
            if (group != null) (group.alpha, group.interactable, group.blocksRaycasts) = (alpha, interactable, blocks);
        Strips.Clear();
    }

    /// <summary>After a change: a minus and sizes for every panel on Home, a card for every other one, and all of them in their places.</summary>
    private static void Fit((string Id, Vector2 At)? flying = null)
    {
        var layout = HomeGrid.Placed;
        foreach (var gone in Handles.Values.Where(h => layout.Find(h.Id) == null).ToList())
        {
            Handles.Remove(gone.Id);
            Ui.Remove(gone.Frame);
        }
        foreach (var spot in layout.Spots)
        {
            var old = Handles.GetValueOrDefault(spot.Id);
            if (old?.Size == spot.Size) continue;
            var handle = Handles[spot.Id] = DrawHandle(spot);
            if (old == null) continue;
            (handle.At, handle.IsShown, handle.Column) = (old.At, old.IsShown, old.Column);
            Ui.Remove(old.Frame);
        }
        if (flying is { } let && Handles.TryGetValue(let.Id, out var dropped) && layout.Find(let.Id) is { } landed)
            (dropped.At, dropped.IsShown, dropped.Column) = (InColumn(landed.Column, let.At), true, landed.Column);
        Controls.RemoveAll(c => c == null);
        ShowCards();
        Show(layout);
        _undo.Enabled = Past.Count > 0;
    }

    /// <summary>Lets the panels slide to where a layout has them. The one in the hand stays there.</summary>
    private static void Show(HomeLayout layout)
    {
        _page = HomeGrid.Shown;
        HomeGrid.Put(layout, _drag?.Id);
        foreach (var handle in Handles.Values)
        {
            var wasShown = handle.IsShown;
            handle.IsShown = false;
            if (layout.Find(handle.Id) is { } spot && spot.Page == _page && handle.Id != _drag?.Id)
            {
                var to = HomeGrid.PlaceOf(spot.Column, spot.Place, spot.Size).position;
                handle.Box = HomeGrid.Find(handle.Id);
                if (!wasShown) handle.At = to;
                else if (handle.Column != spot.Column) handle.At.y += HomeGrid.ScrollOf(spot.Column) - HomeGrid.ScrollOf(handle.Column); // The same point on the screen.
                handle.Column = spot.Column;
                if (handle.Frame.parent != Columns[spot.Column]) handle.Frame.SetParent(Columns[spot.Column], false);
                (handle.From, handle.To, handle.Began, handle.IsShown) = (handle.At, to, Time.unscaledTime, true);
                handle.Move(handle.At);
            }
            handle.Frame.gameObject.SetActive(handle.IsShown);
        }
        for (var i = 0; i < _slots.Length; i++)
        {
            if (layout.Scrolls) PlaceOutline(_slots[i], i, layout.LengthOf(i), 1);
            else _slots[i].gameObject.SetActive(!layout.Spots.Any(s => s.Covers(_page, i / HomeLayout.Places, i % HomeLayout.Places, 1)));
        }
        var aim = _drag != null ? layout.Find(_drag.Id) : null;
        _aim.gameObject.SetActive(aim != null);
        if (aim is { } at)
        {
            _aim.SetParent(Columns[at.Column], false);
            _aim.SetAsLastSibling();
            PlaceOutline(_aim, at.Column, at.Place, at.Size);
        }
        FollowColumns();
        _hot.gameObject.SetActive(_drag != null && _drag.Target == null);
    }

    private static void Slide()
    {
        foreach (var handle in Handles.Values)
        {
            if (!handle.IsShown || handle.At == handle.To) continue;
            var left = 1f - Mathf.Clamp01((Time.unscaledTime - handle.Began) / SlideTime);
            handle.Move(left <= 0f ? handle.To : Vector2.Lerp(handle.To, handle.From, left * left * left)); // Fast at first, then gently.
        }
    }

    private static Handle DrawHandle(HomeSpot spot)
    {
        var (width, height) = (HomeGrid.Width, spot.Size * HomeGrid.Height);
        var frame = Ui.Layer(Columns[spot.Column], $"Edit {spot.Id}", null!, Color.white with { a = 0.012f });
        Ui.Place(frame, 0f, 0f, width, height - 2f);
        var minus = Ui.Layer(frame, "Minus", Look.Rounded(14), Look.C(0xDFE2E8));
        Ui.Place(minus, -9f, -7f, 28f, 28f);
        Ui.Place(Ui.Layer(minus, "Line", null!, Look.C(0x1A1D27)), 7.5f, 12.5f, 13f, 3f);
        OnClick(minus, () => Commit(HomeGrid.Placed.Without(spot.Id)));

        var sizes = _known.First(k => k.Id == spot.Id).Sizes;
        if (sizes.Count < 2) return new(spot.Id, spot.Size, frame);
        var x = width - 4f - sizes.Count * 32f;
        foreach (var size in sizes)
        {
            var isNow = (int)size == spot.Size;
            var box = Ui.Layer(frame, $"Size {size}", null!, isNow ? Look.Amber : Color.black with { a = 0.35f });
            Ui.Place(box, x, 6f, 28f, 25f);
            var letter = Ui.Text(box, LetterOf(size), 13f, isNow ? Look.C(0x15171F) : Look.Text, TextAlignmentOptions.Center);
            letter.fontStyle = FontStyles.Bold;
            Ui.Fill(letter.rectTransform, 0f);
            OnClick(box, () => Commit(HomeGrid.Placed.Resize(spot.Id, (int)size)));
            x += 32f;
        }
        return new(spot.Id, spot.Size, frame);
    }

    private static string LetterOf(HomeSize size)
    {
        // Translators: a small panel on Home, as on clothes. One letter, or two at most
        if (size == HomeSize.Small) return T("S");
        // Translators: a medium panel on Home, as on clothes. One letter, or two at most
        if (size == HomeSize.Medium) return T("M");
        // Translators: a large panel on Home, as on clothes. One letter, or two at most
        return T("L");
    }

    /// <summary>One card beside the other for what isn't on Home. Each is drawn once, when it is first needed.</summary>
    private static void ShowCards()
    {
        var x = 0f;
        foreach (var known in _known)
        {
            var isOff = HomeGrid.Placed.Find(known.Id) == null && known.Id != _drag?.Id;
            if (!Cards.TryGetValue(known.Id, out var card))
            {
                if (!isOff) continue;
                Cards[known.Id] = card = DrawCard(known);
            }
            card.gameObject.SetActive(isOff);
            if (!isOff) continue;
            Ui.Place(card, x, (TrayHeight - CardHeight) / 2f, CardWidth, CardHeight);
            x += CardStep;
        }
        _cardsWidth = Mathf.Max(0f, x - (CardStep - CardWidth));
        ScrollCards(_cardList.anchoredPosition.x);
    }

    private static RectTransform DrawCard(HomeGrid.Known known)
    {
        const float side = 10f, top = 29f, scale = (CardWidth - 2f * side) / 480f;
        var card = Ui.Layer(_cardList, $"Card {known.Id}", Look.Box(6), Look.Tile);
        var title = Write(card, known.Title, 14f, Look.Text);
        title.fontStyle = FontStyles.Bold;
        (title.fontSizeMax, title.fontSizeMin, title.enableAutoSizing) = (14f, 9.5f, true); // Long ones get smaller here in English too.
        Ui.Place(title.rectTransform, side, 4f, CardWidth - 2f * side, 22f);
        var view = Ui.Empty(card, "View");
        Ui.Place(view, side, top, CardWidth - 2f * side, CardHeight - top - 4f);
        view.gameObject.AddComponent<RectMask2D>();
        // The whole panel, moved so that only what is inside its frame can be seen.
        var picture = Ui.Empty(view, "Picture");
        var size = known.Sizes[0];
        Ui.Place(picture, -20f * scale, -56f * scale, HomeGrid.Width, (int)size * HomeGrid.Height);
        picture.localScale = new Vector3(scale, scale, 1f);
        var group = picture.gameObject.AddComponent<CanvasGroup>();
        (group.alpha, group.blocksRaycasts) = (0.85f, false);
        known.Draw(picture, size);
        return card;
    }

    private static void OnClick(RectTransform rect, Action run)
    {
        rect.GetComponent<Image>().raycastTarget = true;
        rect.gameObject.AddComponent<Button>().onClick.AddListener((UnityAction)(() => Do(run)));
        Controls.Add(rect);
    }

    private static TextMeshProUGUI Write(RectTransform into, string what, float size, Color color)
    {
        var text = Ui.Text(into, what, size, color);
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Ellipsis;
        Ui.Shrink(text);
        return text;
    }

    /// <summary>A box in the style of the game's own ones, with a thin line and brighter corners, in any colour. It keeps them at another size.</summary>
    private static RectTransform Outline(Transform into, string name, Color line, Color fill)
    {
        const float corner = 12f;
        var box = Ui.Layer(into, name, null!, fill);
        var thin = line with { a = line.a * 0.35f };
        foreach (var x in new[] { 0f, 1f })
        {
            Line(new(x, 0f), new(x, 1f), new(x, 0.5f), new(1f, 0f), thin);
            Line(new(0f, x), new(1f, x), new(0.5f, x), new(0f, 1f), thin);
            foreach (var y in new[] { 0f, 1f })
            {
                Line(new(x, y), new(x, y), new(x, y), new(corner, 2f), line);
                Line(new(x, y), new(x, y), new(x, y), new(2f, corner), line);
            }
        }
        return box;

        void Line(Vector2 min, Vector2 max, Vector2 pivot, Vector2 size, Color color)
        {
            var part = Ui.Layer(box, "Line", null!, color);
            (part.anchorMin, part.anchorMax, part.pivot) = (min, max, pivot);
            (part.sizeDelta, part.anchoredPosition) = (size, Vector2.zero);
        }
    }
}

/// <summary>Both Continue and skip come through here. Neither starts a day while Home is edited.</summary>
[HarmonyPatch(typeof(CalendarController), nameof(CalendarController.ClickContinue))]
internal static class ContinueWhileEditingPatch
{
    private static bool Prefix() => !HomeEditor.IsOpen;
}
