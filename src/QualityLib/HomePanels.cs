using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>Where a panel goes on the Home page. The left and middle columns scroll. The right one has the ranking, which makes room.</summary>
public enum HomeColumn { Left, Middle, Right }

/// <summary>Adds panels to the game's Home page, between its own ones and in the same look.</summary>
public static class HomePanels
{
    internal sealed record Entry(string ModId, string Title, HomeColumn Column, Func<bool> IsShown, Action<Panel> Draw, int Order, Func<int>? State = null);

    internal static readonly List<Entry> All = new();

    /// <summary>Adds a panel. Call it when your mod loads.</summary>
    /// <param name="isShown">Asked each time Home is drawn, so an option can turn the panel off.</param>
    /// <param name="draw">Fills the panel. Runs when Home opens after a new day, a match or a signing, so it should be quick.</param>
    /// <param name="order">Panels with a lower number come first.</param>
    public static void Add(string modId, string title, HomeColumn column, Func<bool> isShown, Action<Panel> draw, int order = 0)
    {
        Plugin.Need(Mark("panels on the Home page"), typeof(HomePatch));
        All.Add(new(modId, title, column, isShown, draw, order));
    }

    /// <summary>The same for a panel that can also change between days, for example after an answer in Talk.</summary>
    /// <param name="state">Asked each time Home opens while the panel is shown, and with Home open at the end of a day and after a change of a budget or your squads. The panels are drawn again if the number is another one than before.</param>
    public static void Add(string modId, string title, HomeColumn column, Func<bool> isShown, Action<Panel> draw, Func<int> state, int order = 0)
    {
        Plugin.Need(Mark("panels on the Home page"), typeof(HomePatch));
        All.Add(new(modId, title, column, isShown, draw, order, state));
    }

    /// <summary>
    /// Draws the panels again now. They are drawn for each new day, match and signing, so call this after anything else that changes yours,
    /// such as an option.
    /// </summary>
    public static void Refresh()
    {
        _drawnFor = default;
        if (All.Count > 0 && _home != null) Draw(_home);
    }

    private const string Mark = "QualityPanel";
    private static HomeWindow_rd2? _home;
    private static Image? _frame;

    private static bool _late;

    static HomePanels() => RecentMatches.Read += () => (_drawnFor, _late) = (default, true);

    internal static void Tick()
    {
        if (!_late || Skips.IsSkipping) return;
        _late = false;
        if (_home != null && _home.gameObject.activeInHierarchy) Draw(_home);
        else _drawnFor = default;
    }

    /// <summary>After a budget or squad change with Home open. A change during a day waits for <see cref="DayDone"/>.</summary>
    internal static void RefreshIfChanged()
    {
        if (CalendarController.Instance is { IsDayInProgress: false }) DayDone();
    }

    /// <summary>The game fills an open Home while it still works out the day, so what changes after that would only show once the page is opened again.</summary>
    internal static void DayDone()
    {
        if (_home != null && GamePages.Current == "home") Draw(_home);
    }

    // The page is filled again every time it opens, but the panels only change when something has happened.
    private static (IntPtr Page, long Day, int Career, int Changes, int State) _drawnFor;

    internal static void Draw(HomeWindow_rd2 home)
    {
        var state = Skips.IsSkipping ? 0 : All.Where(e => e.State != null && IsShown(e)).Aggregate(0, (sum, e) => HashCode.Combine(sum, StateOf(e)));
        var now = (home.Pointer, GlobalValues.CurrentDate.Date.Ticks, GameEvents.Career, GameEvents.Changes, state);
        if (now == _drawnFor) return;
        _home = home;
        // Nobody can read the page while days fly by, and drawing it takes as long as part of a day. Tick does it when the skip has ended.
        if (Skips.IsSkipping) { _late = true; return; }
        (_home, _drawnFor) = (home, now);
        Ui.Font ??= home.taskTxt.font;
        if (home.ranks.Concat(home.additionalRanks).FirstOrDefault(r => r.highlightOurTeamImg.gameObject.activeSelf)?.highlightOurTeamImg is { } own) (Look.Own, Look.OwnShape) = (own.color, own.sprite);

        // Every column is a list of titles and boxes. The page's own parts lead to them.
        var left = home.orgRt.parent;
        var middle = home.todayMatchesHolder.parent;
        var ranking = home.ranksScrollRect.GetComponent<RectTransform>();
        var right = ranking.parent;
        foreach (var column in new[] { left, middle, right })
            for (var i = column.childCount - 1; i >= 0; i--)
                if (column.GetChild(i).name == Mark) UnityEngine.Object.DestroyImmediate(column.GetChild(i).gameObject);

        var shown = All.Where(IsShown).OrderBy(e => e.Order).ToList();
        _frame = null;
        if (Look.IsGame && shown.Count > 0)
        {
            try { _frame = FindFrame(home.orgRt) ?? FindFrame(home.teamRt); }
            catch (Exception e) { Plugin.Logger.LogWarning($"Could not read the Home frame: {e.Message}"); }
        }
        Stack(shown, HomeColumn.Left, left, home.orgRt.GetSiblingIndex() + 1);
        Stack(shown, HomeColumn.Middle, middle, home.todayMatchesHolder.GetSiblingIndex() + 1);

        var title = right.Find("titleHolder").GetComponent<RectTransform>();
        _space ??= (title.anchoredPosition.y, ranking.offsetMax.y);
        var used = 0f;
        foreach (var entry in shown.Where(e => e.Column == HomeColumn.Right)) used += Place(entry, right, 0, used);
        // The ranking starts below them, and keeps its bottom edge.
        title.anchoredPosition = new Vector2(title.anchoredPosition.x, _space.Value.Title - used);
        ranking.offsetMax = new Vector2(ranking.offsetMax.x, _space.Value.List - used);
        LayoutRebuilder.MarkLayoutForRebuild(left.GetComponent<RectTransform>());
        LayoutRebuilder.MarkLayoutForRebuild(middle.GetComponent<RectTransform>());
    }

    private static (float Title, float List)? _space;

    // Look for the resizable image around the whole squad, excluding alerts and player pictures.
    private static Image? FindFrame(RectTransform panel)
    {
        if (panel == null) return null;
        return panel.GetComponentsInChildren<Image>(true).FirstOrDefault(image =>
            image.enabled && image.sprite != null && (image.type is Image.Type.Sliced or Image.Type.Tiled) &&
            image.sprite.border != Vector4.zero && image.rectTransform.rect.width >= 480f &&
            image.rectTransform.rect.height >= panel.rect.height - 30f);
    }

    private static bool IsShown(Entry entry)
    {
        try { return entry.IsShown(); }
        catch (Exception e) { Plugin.Logger.LogError($"{entry.ModId}: could not check whether to show {entry.Title}: {e}"); return false; }
    }

    private static int StateOf(Entry entry)
    {
        try { return entry.State!(); }
        catch (Exception e) { Plugin.Logger.LogError($"{entry.ModId}: could not check whether {entry.Title} has changed: {e}"); return 0; }
    }

    private static void Stack(List<Entry> shown, HomeColumn column, Transform into, int index)
    {
        foreach (var entry in shown.Where(e => e.Column == column)) Place(entry, into, index++, null);
    }

    /// <summary>Draws one panel. Columns that stack their children need no height; elsewhere it is how far down to start.</summary>
    private static float Place(Entry entry, Transform into, int index, float? down)
    {
        const float width = 480f, title = 50f, side = 20f;
        var pad = Look.IsGame ? 15f : 10f;
        var box = Ui.Empty(into, Mark);
        Ui.Place(box, 0f, 0f, width, title);
        box.SetSiblingIndex(index);

        var chevron = Ui.Text(box, "»", 24f, Look.Amber);
        chevron.fontStyle = FontStyles.Bold;
        Ui.Place(chevron.rectTransform, -20f, 21f, 20f, 26f);
        var heading = Ui.Text(box, Translations.Of(entry.ModId).Text(entry.Title), 18f, Look.Text);
        heading.fontStyle = FontStyles.Bold;
        Ui.Place(heading.rectTransform, 0f, 21f, width, 30f);

        var content = Ui.Empty(box, "Content");
        var panel = new Panel(content, width);
        try { entry.Draw(panel); }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"{entry.ModId}: the Home panel {entry.Title} failed: {e}");
            panel.Note(T("This panel could not be drawn. The log has the details."));
        }
        var inside = Look.IsGame ? panel.ContentHeight : panel.Height;
        Ui.Place(content, 0f, title + pad, width, inside);
        var height = title + inside + 2f * pad;
        Frame(box, -side, title, width + 2f * side, height - title);
        if (Look.IsGame) content.SetAsLastSibling();
        box.sizeDelta = new Vector2(width, height);
        if (down is { } y)
        {
            box.anchorMin = box.anchorMax = box.pivot = new Vector2(0.5f, 1f);
            box.anchoredPosition = new Vector2(0f, -y);
        }
        return height;
    }

    /// <summary>The game draws a thin box with brighter corners around each part of the page.</summary>
    private static void Frame(RectTransform box, float x, float y, float width, float height)
    {
        if (Look.IsGame)
        {
            var frame = Ui.Layer(box, "Frame", _frame != null ? _frame.sprite : Look.PanelFrame, Color.white);
            if (_frame != null) Ui.CopyImage(_frame, frame.GetComponent<Image>());
            Ui.Place(frame, x, y, width, height);
            return;
        }

        const float corner = 12f;
        var faint = Look.Text with { a = 0.03f };
        var bright = Look.Text with { a = 0.14f };
        foreach (var (left, top, wide, tall, color) in new[]
        {
            (0f, 0f, width, 1f, faint), (0f, height, width, 1f, faint), (0f, 0f, 1f, height, faint), (width, 0f, 1f, height, faint),
            (0f, 0f, corner, 2f, bright), (0f, 0f, 2f, corner, bright), (width - corner, 0f, corner, 2f, bright), (width - 1f, 0f, 2f, corner, bright),
            (0f, height - 1f, corner, 2f, bright), (0f, height - corner, 2f, corner, bright), (width - corner, height - 1f, corner, 2f, bright), (width - 1f, height - corner, 2f, corner, bright),
        }) Ui.Place(Ui.Layer(box, "Frame", null!, color), x + left, y + top, wide, tall);
    }
}

[HarmonyPatch(typeof(HomeWindow_rd2), nameof(HomeWindow_rd2.Renew))]
internal static class HomePatch
{
    private static void Postfix(HomeWindow_rd2 __instance)
    {
        try { HomePanels.Draw(__instance); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not add the panels to Home: {e}"); }
    }
}
