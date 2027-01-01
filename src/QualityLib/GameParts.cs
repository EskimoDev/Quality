using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>A part of one of the game's own pages that <see cref="GameParts"/> can fill.</summary>
public enum GamePart
{
    /// <summary>The whole Statistics page. It scrolls by itself.</summary>
    Statistics,
    /// <summary>The Statistic tab of a player's page. It doesn't scroll. The game's round dial stays in the top left corner, 456 by 282.</summary>
    PlayerStatistics,
    /// <summary>
    /// The whole Training page. It is an area of 1617 by 980 from the top left corner, without a margin, and doesn't scroll. If the window has
    /// less room, everything gets smaller. It is drawn each time it opens, because roles, picks and bans change on other pages.
    /// </summary>
    Training,
    /// <summary>The empty space below History &amp; Comparison on Attributes, 913 by 233. The game's own tab stays visible.</summary>
    PlayerAttributes,
    /// <summary>The empty space below Wage history on the Contract tab of a player's page, 913 by 233. The game's own tab stays visible.</summary>
    PlayerContract,
    /// <summary>
    /// The empty space right of the Contract box on the Contract tab of a player's page, 440 wide, from the top of the box's heading to the bottom
    /// of the box. If the window has less room, everything gets smaller. The game's own tab stays visible. It is drawn each time the tab opens,
    /// because terms can change on other pages.
    /// </summary>
    PlayerContractBeside,
    /// <summary>
    /// The whole Squad page, of your club and of others. See <see cref="FilledPart.Team"/>. It is an area of 1617 by 980 from the top left corner,
    /// without a margin, and doesn't scroll. If the window has less room, everything gets smaller. The game's page stays there unseen, so
    /// <see cref="SquadActions"/> can use its buttons. It is drawn each time it opens and whenever the game fills its own page again.
    /// </summary>
    Squad,
    /// <summary>
    /// The whole Transfers page. It is an area of 1617 by 980 from the top left corner, without a margin, and doesn't scroll. If the window has
    /// less room, everything gets smaller. The game's page stays there unseen. It is drawn each time it opens, because offers change on other
    /// pages.
    /// </summary>
    Transfers,
    /// <summary>
    /// A strip at the bottom of the Finances page, 1617 by 132. The game's page stays visible above it and gets a little smaller to make room, only
    /// while a mod shows this part.
    /// </summary>
    Finances,
    /// <summary>
    /// The whole Scouting page, with its tabs for players and staff. It is an area of 1617 by 980 from the top left corner, without a margin, and
    /// doesn't scroll. If the window has less room, everything gets smaller. The game's page stays there unseen. It is drawn each time it opens,
    /// and when another page sends the player there for a role. See <see cref="FilledPart.Visit"/>.
    /// </summary>
    Scouting,
    /// <summary>
    /// The whole Tournaments page with the calendar, but not the page of one tournament. It is an area of 1617 by 980 from the top left corner,
    /// without a margin, and doesn't scroll. If the window has less room, everything gets smaller. The game's page stays there unseen. It is
    /// drawn each time it opens, because teams are signed up on other pages.
    /// </summary>
    Tournaments,
    /// <summary>
    /// The whole Sponsors page with both of its tabs. It is an area of 1617 by 980 from the top left corner, without a margin, and doesn't
    /// scroll. If the window has less room, everything gets smaller. The game's page stays there unseen, but its shirt isn't a part of the
    /// interface and stays on screen behind yours. It is drawn each time it opens, because sponsors also answer by email.
    /// </summary>
    Sponsors,
}

/// <summary>A part of a game page while a mod fills it.</summary>
public sealed class FilledPart
{
    internal string ModId { get; init; } = "";
    internal GamePart Part { get; init; }
    internal Func<bool> IsShown { get; init; } = null!;
    internal Action<FilledPart, Panel> Draw { get; init; } = null!;

    /// <summary>The player the page is about, or null on a page that isn't about one.</summary>
    public DataPlayer? Player { get; internal set; }

    /// <summary>The team <see cref="GamePart.Squad"/> is about, which can be an academy or another club. Null on every other part.</summary>
    public DataTeam? Team { get; internal set; }

    /// <summary>True while the page is open and shows this part in place of the game's own.</summary>
    public bool IsOpen => GameParts.IsOpen(this);

    /// <summary>How high the part is. On a page that scrolls, that is what fits without scrolling.</summary>
    public float Height { get; internal set; }

    /// <summary>
    /// Set while <see cref="GamePart.Training"/> is drawn because the game has asked for another tab of its page since the last time: the job of
    /// the trainer, or Analyst for the maps. Otherwise null.
    /// </summary>
    public StaffRole? AskedFor { get; internal set; }

    /// <summary>
    /// Set while <see cref="GamePart.Scouting"/> is drawn because another page has sent the player there for a role since the last time.
    /// Otherwise null, also when the player opens Scouting from the menu.
    /// </summary>
    public ScoutingVisit? Visit { get; internal set; }

    /// <summary>
    /// Work that goes on while the part is open, such as counting something long. Set it while the part is drawn. Runs once a frame, so stop
    /// after a few milliseconds and return true if there is more. After false it rests until the part is drawn again.
    /// </summary>
    public Func<bool>? Work { get; set; }

    internal bool IsWorking;

    /// <summary>Draws the part again on the next frame, for example after the player picked something on it.</summary>
    public void Refresh() => GameParts.Refresh(Part);

    /// <summary>
    /// Shows these numbers in the game's round dial on <see cref="GamePart.PlayerStatistics"/>, in place of the whole career. Call it each time
    /// the part is drawn. Without it, the dial shows the game's own again.
    /// </summary>
    public void ShowOverview(PlayerStats stats) => GameParts.ShowOverview(this, stats);
}

/// <summary>Puts a panel in the place of a part of one of the game's own pages. Its button on the left, its title and the back button keep working.</summary>
public static class GameParts
{
    /// <summary>What was done to a part of a page, to undo it.</summary>
    private sealed class Place
    {
        internal RectTransform? Window, Root, Content;
        internal PlayerStatsView? Tab;
        internal readonly List<(CanvasGroup Group, float Alpha, bool Interactable, bool Blocks)> Hidden = new();
        internal readonly List<(RectTransform Part, Vector3 At, Vector3 Scale)> Smaller = new(); // The game's own, to make room below.
        internal (string Player, PlayerStats Stats)? Overview;
        internal bool HasOverview; // Since it was last drawn.

        // What is drawn stays when the player goes elsewhere, and is only made again if any of this has changed.
        internal FilledPart? Part;
        internal (IntPtr Player, (long Day, int Career, int Changes, int Watched) Now, string Language) DrawnFor;
        internal Vector2 Size;
        internal readonly PageSize Resized = new(); // While it is open.
        internal bool Stale, Unfinished; // Unfinished if more was still being read.

        internal TrainingWindow? Training;
        internal StaffRole GameTab; // The one the game's Training page is on.
        internal StaffRole? AskedFor;
        internal bool KeepsButtons; // Those that mods put on the page stay.
    }

    /// <summary>What everything of ours on a page is in.</summary>
    internal const string Name = "QualityPart";

    internal static readonly List<FilledPart> All = new();
    private static readonly Dictionary<GamePart, Place> Places = new();
    // The Contract tab has two parts, so several can be open.
    private static readonly Dictionary<GamePart, IntPtr> _open = new(); // With the player each one is about.
    private static readonly HashSet<GamePart> _shown = new(); // Those of them that a mod fills.
    private static ScoutingVisit? _visit; // Until Scouting is drawn.
    private static int _changed; // An option may have, so ask again whether Statistics will be covered. The game wants to know before it opens.

    /// <summary>
    /// Fills a part of a game page. Call it when your mod loads. It is drawn when the page or tab opens for the first time, for another player,
    /// after each day, match and signing, and when more has been read of what it shows. If none of that happened since, it is still there when the
    /// player comes back. Only <see cref="GamePart.Training"/>, <see cref="GamePart.PlayerContractBeside"/>, <see cref="GamePart.Squad"/>,
    /// <see cref="GamePart.Transfers"/>, <see cref="GamePart.Scouting"/>, <see cref="GamePart.Tournaments"/> and <see cref="GamePart.Sponsors"/> are drawn each time they open. If it shows anything else that can change, call <see cref="FilledPart.Refresh"/> then.
    /// </summary>
    /// <param name="isShown">Return false to leave the game's own there. Call <see cref="Refresh()"/> after an option behind it changes. If several mods fill the same part, the first one that says true does.</param>
    /// <param name="draw">Fills the part. If it throws, the game's own comes back.</param>
    public static void Fill(string modId, GamePart part, Func<bool> isShown, Action<FilledPart, Panel> draw)
    {
        Plugin.Need(Mark("pages of mods"), typeof(PageLeftPatch));
        if (part == GamePart.Statistics) Plugin.Need(Mark("pages of mods"), typeof(CoveredListsPatch));
        if (part == GamePart.PlayerStatistics) Plugin.Need(Mark("the numbers on a player's page"), typeof(OverviewPatch), typeof(CoveredHistoryPatch));
        if (part == GamePart.Squad) Plugin.Need(Mark("pages of mods"), typeof(SquadButtonsPatch));
        if (part == GamePart.Scouting) Plugin.Need(Mark("pages of mods"), typeof(ScoutingVisitPatch));
        All.Add(new() { ModId = modId, Part = part, IsShown = isShown, Draw = draw });
        Refresh();
    }

    /// <summary>Draws every part again, or gives it back to the game, after an option changed: the open one on the next frame, the others when they open.</summary>
    public static void Refresh() => Interlocked.Exchange(ref _changed, 1);

    internal static void Refresh(GamePart part)
    {
        if (Places.TryGetValue(part, out var place)) place.Stale = true;
    }

    /// <summary>Another page has sent the player to Scouting.</summary>
    internal static void Visited(ScoutingVisit visit) => _visit = visit;

    /// <summary>More has been read. A part that isn't on screen and was waiting for it is drawn again when it opens.</summary>
    internal static void ReadMore()
    {
        foreach (var part in _open.Keys) Refresh(part);
    }

    internal static bool IsShown => _shown.Count > 0 && GamePages.IsOpen;

    internal static bool IsOpen(FilledPart part) =>
        GamePages.IsOpen && _shown.Contains(part.Part) && Places.TryGetValue(part.Part, out var place) && place.Part == part;

    internal static void Forget()
    {
        Places.Clear();
        _open.Clear();
        _shown.Clear();
        _visit = null;
        Refresh();
        foreach (var part in All) (part.Player, part.Team, part.Visit) = (null, null, null);
    }

    internal static void Tick()
    {
        if (All.Count == 0) return;
        // While a career closes or loads, its pages can still be there for some frames, but the club is gone. Nothing can be drawn then.
        var shown = GamePages.IsOpen && GlobalValues.DataTeam != null ? Open() : null;
        if (GamePages.IsOpen && Interlocked.Exchange(ref _changed, 0) != 0)
        {
            foreach (var place in Places.Values) place.Stale = true;
            CoveredLists.Covered = Wanted(GamePart.Statistics) != null;
            CoveredHistory.Covered = Wanted(GamePart.PlayerStatistics) != null;
        }
        CoveredLists.Tick(shown?.Part == GamePart.Statistics);
        MakeAhead();
        var beside = shown?.Part == GamePart.PlayerContract;
        foreach (var gone in _open.Keys.Where(k => k != shown?.Part && !(beside && k == GamePart.PlayerContractBeside)).ToList()) Close(gone);
        if (shown is not { } open) return;
        Tick(open.Part, open.Window, open.Player, open.Team);
        if (beside) Tick(GamePart.PlayerContractBeside, open.Window, open.Player, null);
    }

    private static void Close(GamePart part)
    {
        _open.Remove(part);
        _shown.Remove(part);
    }

    /// <summary>One part of the open page.</summary>
    private static void Tick(GamePart at, RectTransform window, DataPlayer? player, DataTeam? team)
    {
        if (All.All(p => p.Part != at)) return;
        var now = player?.Pointer ?? team?.Pointer ?? IntPtr.Zero;
        var isNew = !Places.TryGetValue(at, out var place) || place.Window != window;
        var opened = isNew || !_open.TryGetValue(at, out var before) || before != now;
        if (isNew)
        {
            if (place != null) Restore(place);
            Places[at] = place = new() { Window = window, Tab = window.GetComponent<PlayerStatsView>(), KeepsButtons = at == GamePart.Squad };
            if (at == GamePart.Training && window.GetComponent<TrainingWindow>() is { } training) (place.Training, place.GameTab) = (training, training._trainingType);
        }
        // The buttons for the game's tabs are hidden, so if this changes, something else has sent the player there.
        if (place!.Training != null && place.Training._trainingType is var tab && tab != place.GameTab) (place.GameTab, place.AskedFor, place.Stale) = (tab, tab, true);
        if (at == GamePart.Scouting && _visit != null) place.Stale = true;
        if (place.Resized.HasChanged(window, opened || isNew)) place.Stale = true;
        var drawnFor = (now, ModPages.Now, Translations.Language);
        var changed = place.Stale || drawnFor != place.DrawnFor;
        if (!opened && (Skips.IsSkipping || !changed))
        {
            if (Skips.IsSkipping || !_shown.Contains(at) || place.Part is not { IsWorking: true, Work: { } work } busy) return;
            busy.IsWorking = false; // Also if it throws.
            try { busy.IsWorking = work(); }
            catch (Exception e) { Failed(busy, place, e); }
            return;
        }

        var part = Wanted(at);
        Cover(at, part != null);
        // Roles, picks and bans are changed on other pages, so Training is drawn whenever it opens. So are the terms beside the Contract box, Squad, Transfers, Scouting, Tournaments and Sponsors.
        var isKept = at is not (GamePart.Training or GamePart.PlayerContractBeside or GamePart.Squad or GamePart.Transfers or GamePart.Scouting or GamePart.Tournaments or GamePart.Sponsors) && !changed && !place.Unfinished && part != null && place.Part == part && place.Root != null
            && place.Size == window.rect.size;
        _open[at] = now;
        if (part == null) _shown.Remove(at);
        else _shown.Add(at);
        (place.Stale, place.DrawnFor) = (false, drawnFor);
        var visit = at == GamePart.Scouting ? _visit : null;
        if (visit != null) _visit = null; // Also if the game's own page is there, which has the role already.
        if (part == null) { Restore(place); return; }
        (part.Player, part.Team, part.AskedFor, place.AskedFor, part.Visit) = (player, team, place.AskedFor, null, visit);
        if (isKept)
        {
            if (CoversTab(at)) Hide(place, window); // The game can have added something.
            return;
        }
        try
        {
            ModPages.GetReady();
            part.Work = null;
            Draw(part, place, keepScroll: !opened);
            part.IsWorking = part.Work != null;
            (place.Part, place.Size, place.Unfinished) = (part, window.rect.size, ModPages.IsReading);
        }
        catch (Exception e) { Failed(part, place, e); }
    }

    private static void Failed(FilledPart part, Place place, Exception error)
    {
        Plugin.Logger.LogError($"{part.ModId}: its part of {part.Part} failed: {error}");
        _shown.Remove(part.Part);
        Cover(part.Part, false);
        Restore(place);
    }

    private static bool CoversTab(GamePart part) => part is not (GamePart.PlayerAttributes or GamePart.PlayerContract or GamePart.PlayerContractBeside or GamePart.Finances);

    // The game's own interface parts in the filters, tabs, lists and buttons of these pages. The first copy of each takes the longest.
    private static readonly Action<RectTransform>[] Copies =
    {
        into => NativeUi.TakeDropdown(into), into => NativeUi.TakeTab(into), into => NativeUi.TakeSearchBox(into), into => NativeUi.TakePageNumbers(into),
        NativeTable.Highlight, into => NativeUi.Tint(into.gameObject.AddComponent<Image>(), ButtonColor.Cyan),
        into => NativeUi.Tint(into.gameObject.AddComponent<Image>(), ButtonColor.Grey), into => NativeUi.Tick(into, true, _ => { }), into => NativeUi.SkillMark(into),
        into => NativeUi.Heading(into, ""), into => NativeUi.Panel(into), into => NativeUi.Lock(into),
    };
    private static int _copied;
    private static float _idleFrom;

    /// <summary>Copies those one in a frame while the player looks at Home, once each time the game runs.</summary>
    private static void MakeAhead()
    {
        const float settle = 1f; // Home has enough to do when it opens.
        if (_copied == Copies.Length) return;
        if (!Look.IsGame || !GameEvents.IsCareerOpen || GamePages.Current != "home" || Skips.IsSkipping || CalendarController.Instance is not { IsDayInProgress: false })
        {
            _idleFrom = Time.unscaledTime + settle;
            return;
        }
        if (Time.unscaledTime < _idleFrom || !All.Any(p => Ask.Any(p.IsShown))) return;
        var copy = Copies[_copied++];
        Ui.Safely("copying the game's interface ahead of time", () => Native.MakeAhead(copy));
    }

    /// <summary>The first mod that wants to fill this part now.</summary>
    private static FilledPart? Wanted(GamePart part) => All.FirstOrDefault(p => p.Part == part && Ask.Any(p.IsShown));

    /// <summary>The part on screen now. The game keeps pages it has left switched on, so only the open one counts.</summary>
    private static (GamePart Part, RectTransform Window, DataPlayer? Player, DataTeam? Team)? Open()
    {
        var windows = MainWindows._instance;
        var current = windows._currentWindow;
        if (current == null) return null;
        if (current == windows._statistic) return (GamePart.Statistics, current.GetComponent<RectTransform>(), null, null);
        if (current == windows._training) return (GamePart.Training, current.GetComponent<RectTransform>(), null, null);
        if (current == windows._squad) return current.TryCast<SquadWindow>()?._team is { } team ? (GamePart.Squad, current.GetComponent<RectTransform>(), null, team) : null;
        if (current == windows._transfers) return (GamePart.Transfers, current.GetComponent<RectTransform>(), null, null);
        if (current == windows._finances) return (GamePart.Finances, current.GetComponent<RectTransform>(), null, null);
        if (current == windows._scouting) return (GamePart.Scouting, current.GetComponent<RectTransform>(), null, null);
        if (current == windows._tournaments) return (GamePart.Tournaments, current.GetComponent<RectTransform>(), null, null);
        if (current == windows._sponsors) return (GamePart.Sponsors, current.GetComponent<RectTransform>(), null, null);
        if (current != windows._player || current.TryCast<Player>() is not { } page) return null;
        if (page._player is not { } player) return null;
        if (page._attributes != null && page._currentWindow == page._attributes)
            return (GamePart.PlayerAttributes, page._attributes.GetComponent<RectTransform>(), player, null);
        if (page._contract != null && page._currentWindow == page._contract)
            return (GamePart.PlayerContract, page._contract.GetComponent<RectTransform>(), player, null);
        if (page._statistic == null || page._currentWindow != page._statistic) return null;
        return (GamePart.PlayerStatistics, page._statistic.GetComponent<RectTransform>(), player, null);
    }

    private static void Draw(FilledPart part, Place place, bool keepScroll)
    {
        var window = place.Window!;
        if (place.Root == null)
        {
            place.Root = Ui.Empty(window, Name);
            place.Root.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Ui.Fill(place.Root, 0f);
            // The game leaves a strip free above this page that its own pages without tabs use.
            if (part.Part == GamePart.Statistics && window.parent is { } pages && pages.TryCast<RectTransform>() is { } room)
                place.Root.offsetMax = new Vector2(0f, Mathf.Max(0f, window.InverseTransformPoint(room.TransformPoint(new Vector3(0f, room.rect.yMax))).y - window.rect.yMax));
        }
        var root = place.Root;
        if (part.Part is GamePart.PlayerAttributes or GamePart.PlayerContract)
        {
            // Measure in the tab itself. The page can still be sliding in.
            var graph = (part.Part == GamePart.PlayerContract ? window.GetComponent<UserContractWindow>()._diagramController
                : window.GetComponent<AttributeOverview>()._diagramController).GetComponent<RectTransform>();
            var corner = window.InverseTransformPoint(graph.TransformPoint(graph.rect.min));
            var top = corner.y - 8f;
            var width = window.rect.xMax - corner.x;
            var canvas = window.GetComponentInParent<Canvas>().rootCanvas.GetComponent<RectTransform>();
            var height = top - window.InverseTransformPoint(canvas.TransformPoint(canvas.rect.min)).y;
            if (width <= 0 || height <= 0) { Restore(place); return; }
            Ui.Place(root, corner.x - window.rect.xMin, window.rect.yMax - top, width, height);
            part.Height = 233f;
            place.Content = ModPages.Fill(root, new Vector2(913f, part.Height), panel => part.Draw(part, panel));
            return;
        }
        if (part.Part == GamePart.PlayerContractBeside)
        {
            // The box is three above any of its values: value, "Container", row, box.
            var box = window.GetComponent<UserContractWindow>()._typeContract.transform.parent.parent.parent.Cast<RectTransform>();
            Vector3 In(RectTransform from, float x, float y) => window.InverseTransformPoint(from.TransformPoint(new Vector3(x, y)));
            var corner = In(box, box.rect.xMin, box.rect.yMax);
            var heading = box.parent.Find("Title_v2")?.TryCast<RectTransform>();
            var top = heading != null ? In(heading, heading.rect.xMin, heading.rect.yMax).y : corner.y + 42f;
            var (x, height) = (corner.x + 473f, top - In(box, box.rect.xMin, box.rect.yMin).y);
            var width = Mathf.Min(440f, window.rect.xMax - x);
            if (width <= 0 || height <= 0) { Restore(place); return; }
            Ui.Place(root, x - window.rect.xMin, window.rect.yMax - top, width, height);
            part.Height = height;
            place.Content = ModPages.Fill(root, new Vector2(440f, height), panel => part.Draw(part, panel));
            return;
        }
        if (part.Part == GamePart.Finances)
        {
            const float strip = 132f, edge = 20f; // The window reaches the end of the screen, but the game's boxes end this far above it.
            var room = window.rect;
            var scale = Mathf.Min(1f, room.width / FullPage.x);
            var (high, below) = (strip * scale, edge * scale);
            if (room.width <= 0f || room.height <= 4f * high) { Restore(place); return; }
            MakeRoom(place, window, 1f - (high + below) / room.height); // Their own free edge shrinks too and is the gap above the strip.
            Ui.Place(root, 0f, room.height - high - below, room.width, high);
            part.Height = strip;
            place.Content = ModPages.Fill(root, new Vector2(FullPage.x, strip), panel => part.Draw(part, panel));
            return;
        }
        if (CoversTab(part.Part)) Hide(place, window);
        place.HasOverview = false;
        if (part.Part == GamePart.Statistics)
        {
            part.Height = ModPages.RoomIn(root);
            place.Content = ModPages.Fill(root, keepScroll ? place.Content : null, panel => part.Draw(part, panel));
        }
        else if (part.Part is GamePart.Training or GamePart.Squad or GamePart.Transfers or GamePart.Scouting or GamePart.Tournaments or GamePart.Sponsors)
        {
            if (place.KeepsButtons) root.SetAsFirstSibling(); // Behind the buttons that stay. What else is in front can't be seen.
            if (PageSize.Room(window) is { } bounds) Ui.Place(root, bounds.x, bounds.y, bounds.width, bounds.height);
            part.Height = FullPage.y;
            place.Content = ModPages.Fill(root, FullPage, panel => part.Draw(part, panel));
        }
        else
        {
            ModPages.Clear(root);
            part.Height = root.rect.height;
            part.Draw(part, new Panel(root, root.rect.width));
        }
        if (!place.HasOverview) RestoreOverview(place);
    }

    private static readonly Vector2 FullPage = PageSize.FullPage;

    /// <summary>Makes the game's own invisible. It stays switched on, as the game does that itself for its tabs, and other parts are copied from there.</summary>
    private static void Hide(Place place, Transform parent)
    {
        var dial = place.Tab != null && place.Tab._overallStatsView != null ? place.Tab._overallStatsView.transform : null;
        for (var i = 0; i < parent.childCount; i++)
        {
            var child = parent.GetChild(i);
            if (child == place.Root || child == dial || place.KeepsButtons && ScreenButtons.IsOnPage(child)) continue;
            if (dial != null && dial.IsChildOf(child)) { Hide(place, child); continue; }
            var group = child.GetComponent<CanvasGroup>() ?? child.gameObject.AddComponent<CanvasGroup>();
            if (!place.Hidden.Exists(h => h.Group == group)) place.Hidden.Add((group, group.alpha, group.interactable, group.blocksRaycasts));
            (group.alpha, group.interactable, group.blocksRaycasts) = (0f, false, false);
        }
    }

    /// <summary>Everything of the game's shrinks towards the middle of the top edge, so nothing moves against the rest.</summary>
    private static void MakeRoom(Place place, RectTransform window, float scale)
    {
        GiveBackRoom(place);
        var top = new Vector3(window.rect.center.x, window.rect.yMax);
        for (var i = 0; i < window.childCount; i++)
        {
            if (window.GetChild(i).TryCast<RectTransform>() is not { } child || child == place.Root) continue;
            var (at, size) = (child.localPosition, child.localScale);
            place.Smaller.Add((child, at, size));
            child.localPosition = new Vector3(top.x + (at.x - top.x) * scale, top.y + (at.y - top.y) * scale, at.z);
            child.localScale = new Vector3(size.x * scale, size.y * scale, size.z);
        }
    }

    private static void GiveBackRoom(Place place)
    {
        foreach (var (part, at, scale) in place.Smaller)
            if (part != null) (part.localPosition, part.localScale) = (at, scale);
        place.Smaller.Clear();
    }

    private static void Restore(Place place)
    {
        Ui.Remove(place.Root);
        GiveBackRoom(place);
        (place.Root, place.Content, place.Part) = (null, null, null);
        foreach (var (group, alpha, interactable, blocks) in place.Hidden)
            if (group != null) (group.alpha, group.interactable, group.blocksRaycasts) = (alpha, interactable, blocks);
        place.Hidden.Clear();
        RestoreOverview(place);
    }

    private static void Cover(GamePart part, bool covered)
    {
        if (part == GamePart.Statistics) CoveredLists.Covered = covered;
        if (part == GamePart.PlayerStatistics) CoveredHistory.Covered = covered;
    }

    private static void RestoreOverview(Place place)
    {
        var player = place.Overview?.Player ?? CoveredHistory.Missing;
        if (player == null) return;
        place.Overview = null;
        if (place.Tab != null) place.Tab.Setup(player);
    }

    internal static void ShowOverview(FilledPart part, PlayerStats stats)
    {
        if (part.Player is not { } player || !Places.TryGetValue(part.Part, out var place) || place.Tab == null) return;
        place.HasOverview = true;
        if (place.Overview is { } now && now.Player == player.Id && now.Stats == stats) return; // The ring would start again from nothing.
        place.Overview = (player.Id, stats);
        Show(place.Tab, stats);
    }

    /// <summary>The game has just filled the tab with its own totals.</summary>
    internal static void Filled(PlayerStatsView tab, string playerId)
    {
        if (!Places.TryGetValue(GamePart.PlayerStatistics, out var place) || place.Tab != tab || place.Overview is not { } overview) return;
        if (overview.Player == playerId) Show(tab, overview.Stats);
        else place.Overview = null;
    }

    /// <summary>Gives the dial a total with the same numbers, so that the game writes them and picks the ring and its colour itself.</summary>
    private static void Show(PlayerStatsView tab, PlayerStats stats)
    {
        var total = new GameStats { Kills = stats.Kills, Deaths = stats.Deaths, Damage = stats.Damage, KASTCount = stats.KastRounds };
        total.CurrentImpactRating = new AvgStat { Value = (float)stats.Rating };
        if (stats.Maps > 0)
        {
            // The game counts maps and rounds from the results on each map. Who won doesn't show here.
            var map = new MapOverviewStats();
            map.OverallStats.IncrementStat(ResultType.Win, stats.Maps);
            map._statsBySide[Side.CT].IncrementStat(ResultType.Win, stats.Rounds);
            total._mapStatistics[default] = map;
        }
        tab._overallStatsView.Setup(total);
    }
}

[HarmonyPatch(typeof(PlayerStatsView), nameof(PlayerStatsView.Setup))]
internal static class OverviewPatch
{
    private static void Prefix(string playerId) => CoveredHistory.Filling(playerId);
    private static void Postfix(PlayerStatsView __instance, string playerId) => Ui.Safely("the numbers on a player's page", () => GameParts.Filled(__instance, playerId));
}
