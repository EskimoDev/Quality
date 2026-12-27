using System;
using System.Collections.Generic;
using System.Linq;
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

    /// <summary>How high the part is. On a page that scrolls, that is what fits without scrolling.</summary>
    public float Height { get; internal set; }

    /// <summary>
    /// Set while <see cref="GamePart.Training"/> is drawn because the game has asked for another tab of its page since the last time: the job of
    /// the trainer, or Analyst for the maps. Otherwise null.
    /// </summary>
    public StaffRole? AskedFor { get; internal set; }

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
        internal (string Player, PlayerStats Stats)? Overview;
        internal bool HasOverview; // Since it was last drawn.

        // What is drawn stays when the player goes elsewhere, and is only made again if any of this has changed.
        internal FilledPart? Part;
        internal (IntPtr Player, (long Day, int Career, int Changes, int Watched) Now, string Language) DrawnFor;
        internal Vector2 Size;
        internal bool Stale, Unfinished; // Unfinished if more was still being read.

        internal TrainingWindow? Training;
        internal StaffRole GameTab; // The one the game's Training page is on.
        internal StaffRole? AskedFor;
    }

    /// <summary>What everything of ours on a page is in.</summary>
    internal const string Name = "QualityPart";

    internal static readonly List<FilledPart> All = new();
    private static readonly Dictionary<GamePart, Place> Places = new();
    private static (GamePart Part, IntPtr Player)? _open;
    private static FilledPart? _shown;
    private static readonly PageSize Size = new(); // Of the open one.
    private static bool _changed; // An option may have, so ask again whether Statistics will be covered. The game wants to know before it opens.

    /// <summary>
    /// Fills a part of a game page. Call it when your mod loads. It is drawn when the page or tab opens for the first time, for another player,
    /// after each day, match and signing, and when more has been read of what it shows. If none of that happened since, it is still there when the
    /// player comes back. Only <see cref="GamePart.Training"/> is drawn each time it opens. If it shows anything else that can change, call
    /// <see cref="FilledPart.Refresh"/> then.
    /// </summary>
    /// <param name="isShown">Return false to leave the game's own there. Call <see cref="Refresh"/> after an option behind it changes. If several mods fill the same part, the first one that says true does.</param>
    /// <param name="draw">Fills the part. If it throws, the game's own comes back.</param>
    public static void Fill(string modId, GamePart part, Func<bool> isShown, Action<FilledPart, Panel> draw)
    {
        Plugin.Need(Mark("pages of mods"), typeof(PageLeftPatch));
        if (part == GamePart.Statistics) Plugin.Need(Mark("pages of mods"), typeof(CoveredListsPatch));
        if (part == GamePart.PlayerStatistics) Plugin.Need(Mark("the numbers on a player's page"), typeof(OverviewPatch), typeof(CoveredHistoryPatch));
        All.Add(new() { ModId = modId, Part = part, IsShown = isShown, Draw = draw });
        Refresh();
    }

    /// <summary>Draws every part again, or gives it back to the game, after an option changed: the open one on the next frame, the others when they open.</summary>
    public static void Refresh()
    {
        foreach (var place in Places.Values) place.Stale = true;
        _changed = true;
    }

    internal static void Refresh(GamePart part)
    {
        if (Places.TryGetValue(part, out var place)) place.Stale = true;
    }

    /// <summary>More has been read. A part that isn't on screen and was waiting for it is drawn again when it opens.</summary>
    internal static void ReadMore()
    {
        if (_open is { } open) Refresh(open.Part);
    }

    internal static bool IsShown => _shown != null && GamePages.IsOpen;

    internal static void Forget()
    {
        Places.Clear();
        (_open, _shown, _changed) = (null, null, true);
        foreach (var part in All) part.Player = null;
    }

    internal static void Tick()
    {
        if (All.Count == 0) return;
        // While a career closes or loads, its pages can still be there for some frames, but the club is gone. Nothing can be drawn then.
        var shown = GamePages.IsOpen && GlobalValues.DataTeam != null ? Open() : null;
        if (_changed && GamePages.IsOpen)
        {
            _changed = false;
            CoveredLists.Covered = Wanted(GamePart.Statistics) != null;
            CoveredHistory.Covered = Wanted(GamePart.PlayerStatistics) != null;
        }
        CoveredLists.Tick(shown?.Part == GamePart.Statistics);
        MakeAhead();
        if (shown is not { } open || All.All(p => p.Part != open.Part))
        {
            (_open, _shown) = (null, null);
            return;
        }
        var now = (open.Part, open.Player?.Pointer ?? IntPtr.Zero);
        var opened = _open != now;
        if (!Places.TryGetValue(open.Part, out var place) || place.Window != open.Window)
        {
            Places[open.Part] = place = new() { Window = open.Window, Tab = open.Window.GetComponent<PlayerStatsView>() };
            if (open.Part == GamePart.Training && open.Window.GetComponent<TrainingWindow>() is { } training) (place.Training, place.GameTab) = (training, training._trainingType);
        }
        // The buttons for the game's tabs are hidden, so if this changes, something else has sent the player there.
        if (place.Training != null && place.Training._trainingType is var tab && tab != place.GameTab) (place.GameTab, place.AskedFor, place.Stale) = (tab, tab, true);
        if (Size.HasChanged(open.Window, opened)) place.Stale = true;
        var drawnFor = (now.Item2, ModPages.Now, Translations.Language);
        var changed = place.Stale || drawnFor != place.DrawnFor;
        if (!opened && (Skips.IsSkipping || !changed)) return;

        var part = Wanted(open.Part);
        Cover(open.Part, part != null);
        // Roles, picks and bans are changed on other pages, so Training is drawn whenever it opens.
        var isKept = open.Part != GamePart.Training && !changed && !place.Unfinished && part != null && place.Part == part && place.Root != null && place.Size == open.Window.rect.size;
        (_open, _shown) = (now, part);
        (place.Stale, place.DrawnFor) = (false, drawnFor);
        if (part == null) { Restore(place); return; }
        (part.Player, part.AskedFor, place.AskedFor) = (open.Player, place.AskedFor, null);
        if (isKept)
        {
            if (open.Part is not (GamePart.PlayerAttributes or GamePart.PlayerContract)) Hide(place, open.Window); // The game can have added something.
            return;
        }
        try
        {
            ModPages.GetReady();
            Draw(part, place, keepScroll: !opened);
            (place.Part, place.Size, place.Unfinished) = (part, open.Window.rect.size, ModPages.IsReading);
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"{part.ModId}: its part of {part.Part} failed: {e}");
            _shown = null;
            Cover(open.Part, false);
            Restore(place);
        }
    }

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
    private static (GamePart Part, RectTransform Window, DataPlayer? Player)? Open()
    {
        var windows = MainWindows._instance;
        var current = windows._currentWindow;
        if (current == null) return null;
        if (current == windows._statistic) return (GamePart.Statistics, current.GetComponent<RectTransform>(), null);
        if (current == windows._training) return (GamePart.Training, current.GetComponent<RectTransform>(), null);
        if (current != windows._player || current.TryCast<Player>() is not { } page) return null;
        if (page._player is not { } player) return null;
        if (page._attributes != null && page._currentWindow == page._attributes)
            return (GamePart.PlayerAttributes, page._attributes.GetComponent<RectTransform>(), player);
        if (page._contract != null && page._currentWindow == page._contract)
            return (GamePart.PlayerContract, page._contract.GetComponent<RectTransform>(), player);
        if (page._statistic == null || page._currentWindow != page._statistic) return null;
        return (GamePart.PlayerStatistics, page._statistic.GetComponent<RectTransform>(), player);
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
        Hide(place, window);
        place.HasOverview = false;
        if (part.Part == GamePart.Statistics)
        {
            part.Height = ModPages.RoomIn(root);
            place.Content = ModPages.Fill(root, keepScroll ? place.Content : null, panel => part.Draw(part, panel));
        }
        else if (part.Part == GamePart.Training)
        {
            LayOut(root, window);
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

    private static readonly Vector2 FullPage = new(1617f, 980f);

    /// <summary>
    /// Gives the part the place that a page of a mod's own has, wherever the game's window begins. Both are measured where they rest, as a
    /// page can still be on its way in or be parked far to the side.
    /// </summary>
    private static void LayOut(RectTransform root, RectTransform window)
    {
        if (MainWindows._instance._home is not { } home || home.GetComponent<RectTransform>() is not { } model || window.parent == null || model.parent != window.parent
            || window.parent.TryCast<RectTransform>() is not { } parent) return; // It fills the window.
        var (page, own) = (AtRest(model, parent.rect), AtRest(window, parent.rect));
        Ui.Place(root, page.xMin - own.xMin, own.yMax - page.yMax, page.width, page.height);

        static Rect AtRest(RectTransform rect, Rect room)
        {
            var size = Vector2.Scale(rect.anchorMax - rect.anchorMin, room.size) + rect.sizeDelta;
            var pivot = room.min + Vector2.Scale(room.size, rect.anchorMin + Vector2.Scale(rect.anchorMax - rect.anchorMin, rect.pivot)) + new Vector2(0f, rect.anchoredPosition.y);
            return new Rect(pivot - Vector2.Scale(rect.pivot, size), size);
        }
    }

    /// <summary>Makes the game's own invisible. It stays switched on, as the game does that itself for its tabs, and other parts are copied from there.</summary>
    private static void Hide(Place place, Transform parent)
    {
        var dial = place.Tab != null && place.Tab._overallStatsView != null ? place.Tab._overallStatsView.transform : null;
        for (var i = 0; i < parent.childCount; i++)
        {
            var child = parent.GetChild(i);
            if (child == place.Root || child == dial) continue;
            if (dial != null && dial.IsChildOf(child)) { Hide(place, child); continue; }
            var group = child.GetComponent<CanvasGroup>() ?? child.gameObject.AddComponent<CanvasGroup>();
            if (!place.Hidden.Exists(h => h.Group == group)) place.Hidden.Add((group, group.alpha, group.interactable, group.blocksRaycasts));
            (group.alpha, group.interactable, group.blocksRaycasts) = (0f, false, false);
        }
    }

    private static void Restore(Place place)
    {
        Ui.Remove(place.Root);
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
