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
    internal sealed record Entry(string ModId, string Title, HomeColumn Column, Func<bool> IsShown, Action<Panel> Draw, int Order, Func<int>? State = null, Func<bool>? InPlace = null);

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
    /// Adds a panel to the left column that can take the place of the game's own Organization part, at the top. The lines the game shows
    /// there stay, above and below what you draw. If that doesn't work, the game's part stays and the panel is where its order puts it.
    /// </summary>
    /// <param name="inPlace">Asked each time Home is drawn. False puts the panel between the others, and the game's part back.</param>
    public static void AddInsteadOfOrganization(string modId, string title, Func<bool> isShown, Func<bool> inPlace, Action<Panel> draw, int order = 0)
    {
        Plugin.Need(Mark("panels on the Home page"), typeof(HomePatch));
        All.Add(new(modId, title, HomeColumn.Left, isShown, draw, order, InPlace: inPlace));
    }

    private sealed record RankingTab(string ModId, string Caption, Func<bool> IsShown, Func<bool> IsOpen, Action<bool> Open, Action<Panel, float> Draw);
    private static readonly List<RankingTab> RankingTabs = new();

    /// <summary>Adds a tab beside the game's own ranking. Your panel then takes the whole place of the ranking while its tab is open.</summary>
    /// <param name="isOpen">Whether your tab is the open one. Keep it where it suits you, such as in a setting.</param>
    /// <param name="open">Called with true when the player opens your tab, and with false when they open another.</param>
    /// <param name="draw">Fills the panel. It is called twice: first with 0, then with the height that is left over, for a graph that uses all the room.</param>
    public static void AddRankingTab(string modId, string caption, Func<bool> isShown, Func<bool> isOpen, Action<bool> open, Action<Panel, float> draw)
    {
        Plugin.Need(Mark("panels on the Home page"), typeof(HomePatch));
        RankingTabs.Add(new(modId, caption, isShown, isOpen, open, draw));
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

    private const string Mark = "QualityPanel", TabMark = "QualityRankingTab";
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
        if (!Skips.IsSkipping && All.Any(IsInstead)) state = HashCode.Combine(state, OrganizationState(home));
        if (!Skips.IsSkipping) state = HashCode.Combine(state, RankingTabs.FindIndex(t => Asked(t, t.IsShown) && Asked(t, t.IsOpen)));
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
                if (column.GetChild(i).name is Mark or TabMark) UnityEngine.Object.DestroyImmediate(column.GetChild(i).gameObject);

        // The game's own part comes back first, and only goes again once a panel is in its place.
        foreach (var part in Hidden) if (part != null) part.SetActive(true);
        Hidden.Clear();

        var shown = All.Where(IsShown).OrderBy(e => e.Order).ToList();
        _frame = null;
        if (Look.IsGame && shown.Count > 0)
        {
            try { _frame = FindFrame(home.orgRt) ?? FindFrame(home.teamRt); }
            catch (Exception e) { Plugin.Logger.LogWarning($"Could not read the Home frame: {e.Message}"); }
        }
        var first = home.orgRt.GetSiblingIndex() + 1;
        if (shown.FirstOrDefault(IsInstead) is { } instead && PutInPlace(instead, home, left, first))
        {
            shown.Remove(instead);
            first++;
        }
        Stack(shown, HomeColumn.Left, left, first);
        Stack(shown, HomeColumn.Middle, middle, home.todayMatchesHolder.GetSiblingIndex() + 1);

        var title = right.Find("titleHolder").GetComponent<RectTransform>();
        _space ??= (title.anchoredPosition.y, ranking.offsetMax.y);
        var used = 0f;
        foreach (var entry in shown.Where(e => e.Column == HomeColumn.Right)) used += Place(entry, right, 0, used);
        // The ranking starts below them, and keeps its bottom edge.
        title.anchoredPosition = new Vector2(title.anchoredPosition.x, _space.Value.Title - used);
        ranking.offsetMax = new Vector2(ranking.offsetMax.x, _space.Value.List - used);
        DrawRankingTabs(right, title, ranking);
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

    // What is switched off of the game's Organization part: its title and its box.
    private static readonly List<GameObject> Hidden = new();
    private static HomeTeamMember[] _portraits = Array.Empty<HomeTeamMember>();
    private static bool _toldInPlace;

    /// <summary>True while a panel is drawn that takes the place of Organization.</summary>
    internal static bool IsInPlace { get; private set; }

    private static bool IsInstead(Entry entry)
    {
        if (entry.InPlace == null || !IsShown(entry)) return false;
        try { return entry.InPlace(); }
        catch (Exception e) { Plugin.Logger.LogError($"{entry.ModId}: could not check where to show {entry.Title}: {e}"); return false; }
    }

    /// <summary>Another number when the game has filled Organization with something else, also on the same day.</summary>
    private static int OrganizationState(HomeWindow_rd2 home)
    {
        try
        {
            var lines = home.teamAlerts.Snapshot().Aggregate(0, (sum, line) => HashCode.Combine(sum, line.txt.text, line.bg.color));
            return home.orgMembers.Aggregate(lines, (sum, member) => HashCode.Combine(sum, member.playerImg._link, member.frameImg.color, member.frameImg.gameObject.activeSelf));
        }
        catch { return 0; } // PutInPlace runs into the same and logs it.
    }

    /// <summary>The colour around a player's portrait in Organization, or null if it is the white one of a player who is well.</summary>
    internal static Color? RingOf(string id)
    {
        if (!IsInPlace || _portraits.FirstOrDefault(p => p.playerImg._link == id && p.frameImg.gameObject.activeSelf) is not { } portrait) return null;
        var color = portrait.frameImg.color;
        Color.RGBToHSV(color, out _, out var strength, out _);
        return strength > 0.2f ? color : null;
    }

    /// <summary>
    /// Draws a panel where the game has Organization, with copies of the game's lines around it, and hides the game's part. Copies, because
    /// the game destroys its own lines each time it fills the part, and fails if they are already gone.
    /// </summary>
    /// <returns>False if something is missing. Then nothing has changed.</returns>
    private static bool PutInPlace(Entry entry, HomeWindow_rd2 home, Transform left, int index)
    {
        Exception? problem = null;
        try
        {
            var title = TitleOf(home);
            Transform squad = home.teamRt;
            while (squad.parent != home.orgRt) squad = squad.parent ?? throw new InvalidOperationException("the portraits aren't in Organization");
            LayoutRebuilder.ForceRebuildLayoutImmediate(home.orgRt); // New lines get their width here.
            var lines = home.teamAlerts.Snapshot();
            if (lines.Any(line => line.transform.parent != home.orgRt)) throw new InvalidOperationException("the lines aren't in Organization");
            lines = lines.OrderBy(line => line.transform.GetSiblingIndex()).ToList();
            var (at, height) = (squad.GetSiblingIndex(), home.teamAlert_prefab.GetComponent<RectTransform>().rect.height);
            _portraits = home.orgMembers.ToArray();
            IsInPlace = true;
            Place(entry with { Draw = Draw }, left, index, null);
            if (problem == null)
            {
                if (title != null) Hidden.Add(title);
                Hidden.Add(home.orgRt.gameObject);
                foreach (var part in Hidden) part.SetActive(false);
                _toldInPlace = false;
                return true;
            }

            void Draw(Panel panel)
            {
                try
                {
                    foreach (var line in lines.Where(l => l.transform.GetSiblingIndex() < at)) Copy(line, panel, height);
                    entry.Draw(panel);
                    panel.Space();
                    foreach (var line in lines.Where(l => l.transform.GetSiblingIndex() > at)) Copy(line, panel, height);
                }
                catch (Exception e) { problem = e; }
            }
        }
        catch (Exception e) { problem = e; }
        finally { IsInPlace = false; }

        if (left.childCount > index && left.GetChild(index).name == Mark) UnityEngine.Object.DestroyImmediate(left.GetChild(index).gameObject);
        if (!_toldInPlace) Plugin.Logger.LogError($"{entry.ModId}: {entry.Title} can't take the place of Organization on Home, so the game's own part stays: {problem}");
        _toldInPlace = true;
        return false;
    }

    /// <summary>The word above the box, or null if nothing above it has words. Then it is in the box itself.</summary>
    private static GameObject? TitleOf(HomeWindow_rd2 home)
    {
        for (var i = home.orgRt.GetSiblingIndex() - 1; i >= 0; i--)
        {
            var above = home.orgRt.parent.GetChild(i);
            if (above.GetComponentInChildren<TMP_Text>(true) == null) continue;
            if (home.taskTxt.transform.IsChildOf(above)) throw new InvalidOperationException("the title isn't above Organization");
            return above.gameObject;
        }
        return null;
    }

    /// <summary>The whole line as it is, so its words, colours, sign and any click come along.</summary>
    private static void Copy(HomeTeamAlert line, Panel panel, float height) => panel.Box(height, box =>
    {
        var width = line.GetComponent<RectTransform>().rect.width;
        var copy = UnityEngine.Object.Instantiate(line.gameObject, box, false);
        copy.name = "Line";
        // Letters from a second font are objects of their own. The copy makes them again.
        foreach (var letters in copy.GetComponentsInChildren<TMP_SubMeshUI>(true)) UnityEngine.Object.DestroyImmediate(letters.gameObject);
        Ui.Place(copy.GetComponent<RectTransform>(), 0f, 0f, width > 1f ? Mathf.Min(width, box.sizeDelta.x) : box.sizeDelta.x, height);
    });

    /// <summary>The tabs are level with the game's title, at the other end of its line, so the ranking keeps its height.</summary>
    private static void DrawRankingTabs(Transform right, RectTransform title, RectTransform ranking)
    {
        var shown = RankingTabs.Where(t => Asked(t, t.IsShown)).ToList();
        if (shown.Count == 0) return;
        try
        {
            var open = shown.FindIndex(t => Asked(t, t.IsOpen));
            var bar = Ui.Empty(right, TabMark);
            var tabs = NativeUi.Tabs(bar, shown.Select(t => Translations.Of(t.ModId).Text(t.Caption)).Prepend(T("Ranking")).ToList(), open + 1, at =>
            {
                for (var i = 0; i < shown.Count; i++) shown[i].Open(i == at - 1);
                (_drawnFor, _late) = (default, true); // Not now: the tab that was clicked goes with it.
            });
            tabs.Place(0f, 0f);
            bar.pivot = new Vector2(1f, 0.5f);
            bar.sizeDelta = tabs.Rect.sizeDelta;
            var line = right.InverseTransformPoint(title.TransformPoint(title.rect.center)).y;
            var end = right.InverseTransformPoint(ranking.TransformPoint(new Vector3(ranking.rect.xMax, 0f))).x;
            bar.localPosition = new Vector3(end, line);
            // In some languages the title and the tabs are long. Smaller tabs then stay clear of it.
            var words = title.GetComponentsInChildren<Graphic>().Max(part => right.InverseTransformPoint(part.rectTransform.TransformPoint(new Vector3(part.TryCast<TMP_Text>() is { } text ? text.textBounds.max.x : part.rectTransform.rect.xMax, 0f))).x);
            var free = end - words - 14f;
            if (bar.sizeDelta.x > free) bar.localScale = Vector3.one * Mathf.Clamp(free / bar.sizeDelta.x, 0.6f, 1f);
            if (open < 0) return;

            const float width = 480f, side = 20f;
            var pad = Look.IsGame ? 15f : 10f;
            var box = Ui.Empty(right, TabMark);
            (box.anchorMin, box.anchorMax, box.pivot) = (ranking.anchorMin, ranking.anchorMax, ranking.pivot);
            (box.offsetMin, box.offsetMax) = (ranking.offsetMin, ranking.offsetMax);
            var room = box.rect.size;
            var (content, used) = Fill(0f);
            if (room.y - 2f * pad - used is > 1f and var left)
            {
                UnityEngine.Object.DestroyImmediate(content.gameObject);
                (content, used) = Fill(left);
            }
            Frame(box, (room.x - width) / 2f - side, 0f, width + 2f * side, room.y);
            if (Look.IsGame) content.SetAsLastSibling();
            ranking.gameObject.SetActive(false);
            Hidden.Add(ranking.gameObject);

            (RectTransform Content, float Height) Fill(float extra)
            {
                var inner = Ui.Empty(box, "Content");
                var panel = new Panel(inner, width);
                shown[open].Draw(panel, extra);
                Ui.Place(inner, (room.x - width) / 2f, pad, width, panel.ContentHeight);
                return (inner, panel.ContentHeight);
            }
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Could not draw the tabs beside the ranking on Home, so the game's own part stays: {e}");
            for (var i = right.childCount - 1; i >= 0; i--)
                if (right.GetChild(i).name == TabMark) UnityEngine.Object.DestroyImmediate(right.GetChild(i).gameObject);
        }

    }

    private static bool Asked(RankingTab tab, Func<bool> ask)
    {
        try { return ask(); }
        catch (Exception e) { Plugin.Logger.LogError($"{tab.ModId}: could not check the tab {tab.Caption} on Home: {e}"); return false; }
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
