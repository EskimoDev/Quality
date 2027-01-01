using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>Buttons beside the ERS graph, on Organization and Statistics, and beside Details on Squad.</summary>
public static class TeamButtons
{
    private sealed record Entry(string ModId, string Caption, Action<DataTeam> OnClick, Func<bool>? IsShown, bool OnSquad);

    private const string Mark = "QualityTeamButtons";
    private static readonly List<Entry> All = new();
    private static readonly Dictionary<string, (RectTransform Parent, TMP_Text? Title, DataTeam Team)> Places = new();
    private static readonly List<RectTransform> SquadCopies = new();
    private static readonly List<(RectTransform Part, Vector2 Place)> Moved = new(); // What made room for them, and where the game has it.
    private static SquadWindow? _squad;

    /// <summary>Adds a button. Call it when your mod loads.</summary>
    /// <param name="onClick">Gets the team the graph is about.</param>
    /// <param name="isShown">Asked each time the graph shows another team. Call <see cref="Refresh"/> after an option behind it changes.</param>
    public static void Add(string modId, string caption, Action<DataTeam> onClick, Func<bool>? isShown = null) =>
        Add(modId, caption, onClick, isShown, onSquad: false);

    /// <summary>Adds a button to the ERS graphs and, if requested, also to Squad.</summary>
    public static void Add(string modId, string caption, Action<DataTeam> onClick, Func<bool>? isShown, bool onSquad)
    {
        Plugin.Need(Mark("buttons beside the ERS graph"), typeof(TeamPagePatch), typeof(TeamStatisticsPatch));
        if (onSquad) Plugin.Need(Mark("buttons on Squad"), typeof(SquadButtonsPatch));
        All.Add(new(modId, caption, onClick, isShown, onSquad));
    }

    /// <summary>Shows or hides the buttons again, after an option changed.</summary>
    public static void Refresh()
    {
        foreach (var (parent, title, team) in Places.Values)
            if (parent != null) Ui.Safely("the buttons beside the ERS graph", () => Draw(parent, title, team));
        if (_squad != null) Show(_squad);
        GameParts.Refresh(GamePart.Squad);
    }

    /// <summary>
    /// The buttons that mods have put on Squad, for a page of your own in its place: what each says, and what a click on it does for this team.
    /// </summary>
    public static IReadOnlyList<(string Caption, Action OnClick)> OnSquad(DataTeam team) => All.Where(e => e.OnSquad && IsShown(e))
        .Select(e => (Translations.Of(e.ModId).Text(e.Caption), (Action)(() => e.OnClick(team)))).ToList();

    internal static void Clear()
    {
        Places.Clear();
        RemoveSquadButtons();
        _squad = null;
    }

    internal static void Show(SquadWindow page) => Ui.Safely("the buttons on Squad", () =>
    {
        RemoveSquadButtons();
        _squad = page;
        var team = page._team;
        var label = page._moreInfoButtonText;
        var source = label != null ? label.GetComponentInParent<Button>() : null;
        if (team == null || label == null || source == null || !source.gameObject.activeSelf) return;
        var shown = All.Where(e => e.OnSquad && IsShown(e)).ToList();
        if (shown.Count == 0) return;

        const float gap = 10f;
        var rect = source.GetComponent<RectTransform>();
        float Edge(RectTransform part, float x) => rect.parent.InverseTransformPoint(part.TransformPoint(new Vector3(x, 0f))).x;
        var bars = new[]
        {
            page._physicalLabel.rectTransform, page._physicalValue.rectTransform, page._physicalBar.rectTransform,
            page._moraleLabel.rectTransform, page._moraleValue.rectTransform, page._moraleBar.rectTransform,
            page._cohesionLabel.rectTransform, page._cohesionValue.rectTransform, page._cohesionBar.rectTransform,
        };
        var beforeBars = bars.Min(part => Edge(part, part.rect.xMin));
        var afterBars = bars.Max(part => Edge(part, part.rect.xMax));
        var end = Edge(rect, rect.rect.xMax);
        var padding = Mathf.Max(12f, rect.rect.width - label.rectTransform.rect.width);
        var buttons = shown.Select(entry => (Entry: entry, Caption: Translations.Of(entry.ModId).Text(entry.Caption)))
            .Select(b => (b.Entry, b.Caption, Width: Mathf.Max(rect.rect.width, Mathf.Ceil(label.GetPreferredValues(b.Caption, 1000f, 0f).x) + padding))).ToList();
        try
        {
            // The bars move over by what the buttons take, so that they stay as far from the last button as they were from Details.
            var left = end + gap;
            var shift = beforeBars > end ? buttons.Sum(b => b.Width + gap) : 0f;
            var pageRect = page.GetComponent<RectTransform>();
            if (afterBars + shift + gap > Edge(pageRect, pageRect.rect.xMax)) left = afterBars + gap; // No room on this screen.
            else if (shift > 0f) MoveOver(bars, rect, shift);
            foreach (var (entry, caption, width) in buttons)
            {
                var copy = Native.Button(source, rect.parent, entry.Caption, caption, () => entry.OnClick(team));
                SquadCopies.Add(copy);
                copy.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
                copy.GetComponentInChildren<TMP_Text>().rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width - padding);
                copy.anchoredPosition += Vector2.right * (left - Edge(copy, copy.rect.xMin));
                left = Edge(copy, copy.rect.xMax) + gap;
            }
        }
        catch
        {
            RemoveSquadButtons();
            throw;
        }
    });

    /// <summary>Moves the largest parts that hold the bars but not the button, so that whatever belongs to a bar comes along.</summary>
    private static void MoveOver(IEnumerable<RectTransform> bars, RectTransform button, float shift)
    {
        foreach (var bar in bars)
        {
            Transform part = bar;
            while (part.parent != null && !button.IsChildOf(part.parent)) part = part.parent;
            var whole = part.GetComponent<RectTransform>();
            if (Moved.Any(m => m.Part == whole)) continue;
            Moved.Add((whole, whole.anchoredPosition));
            whole.anchoredPosition += Vector2.right * whole.parent.InverseTransformVector(button.parent.TransformVector(new Vector3(shift, 0f))).x;
        }
    }

    private static void RemoveSquadButtons()
    {
        foreach (var copy in SquadCopies) Ui.Remove(copy);
        SquadCopies.Clear();
        foreach (var (part, place) in Moved)
            if (part != null) part.anchoredPosition = place;
        Moved.Clear();
    }

    internal static void Show(OrganizationWindow page) => Ui.Safely("the team page buttons", () =>
    {
        var graph = page._diagramController;
        var parent = graph != null && graph.gameObject.activeInHierarchy ? graph.GetComponent<RectTransform>() : null;
        if (parent == null || parent.rect.width <= 0f) parent = page.GetComponent<RectTransform>();
        Show("team", parent, null, page._team);
    });

    internal static void Show(StatisticTeams page) => Ui.Safely("the Statistics team buttons", () =>
    {
        var graph = page._diagramController;
        var title = graph != null ? graph._title : null;
        Show("statistics", title != null ? title.rectTransform : null, title, page._selectedTeam);
    });

    private static void Show(string page, RectTransform? parent, TMP_Text? title, DataTeam? team)
    {
        if (Places.TryGetValue(page, out var old) && old.Parent != null && old.Parent != parent)
            Remove(old.Parent);
        Places.Remove(page);
        if (parent == null || team == null) return;
        Places[page] = (parent, title, team);
        Draw(parent, title, team);
    }

    private static void Remove(RectTransform parent)
    {
        for (var i = parent.childCount - 1; i >= 0; i--)
            if (parent.GetChild(i) is { } old && old.name == Mark) Ui.Remove(old.GetComponent<RectTransform>());
    }

    private static void Draw(RectTransform parent, TMP_Text? title, DataTeam team)
    {
        const float height = 28f, gap = 8f;
        Remove(parent);
        var shown = All.Where(IsShown).ToList();
        if (shown.Count == 0) return;

        if (title != null) Ui.Font ??= title.font;
        var bar = Ui.Empty(parent, Mark);
        bar.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        var x = 0f;
        foreach (var entry in shown)
        {
            var caption = Translations.Of(entry.ModId).Text(entry.Caption);
            var (rect, text) = Ui.Button(bar, entry.Caption, caption, Ui.Kind.Field, () => entry.OnClick(team));
            text.fontSize = 16f;
            var width = text.GetPreferredValues(caption, 1000f, 0f).x + 34f;
            Ui.Place(rect, x, 0f, width, height);
            x += width + gap;
        }
        bar.sizeDelta = new Vector2(x - gap, height);
        if (title != null)
        {
            bar.anchorMin = bar.anchorMax = bar.pivot = new Vector2(0f, 0.5f);
            bar.anchoredPosition = new Vector2(title.GetPreferredValues(title.text, 1000f, 0f).x + 16f, 0f);
        }
        else
        {
            bar.anchorMin = bar.anchorMax = bar.pivot = Vector2.one;
            bar.anchoredPosition = new Vector2(-8f, -4f);
        }
    }

    private static bool IsShown(Entry entry) => entry.IsShown == null || Ask.Any(entry.IsShown);
}

// Init sets the team ID and calls Renew through the virtual table.
[HarmonyPatch(typeof(SquadWindow), nameof(SquadWindow.Renew))]
internal static class SquadButtonsPatch
{
    private static void Postfix(SquadWindow __instance)
    {
        TeamButtons.Show(__instance);
        GameParts.Refresh(GamePart.Squad);
    }
}

// Renew calls this after filling the graph, including when Init opens the page for another team.
[HarmonyPatch(typeof(OrganizationWindow), nameof(OrganizationWindow.SetupMatches))]
internal static class TeamPagePatch
{
    private static void Postfix(OrganizationWindow __instance) => TeamButtons.Show(__instance);
}

/// <summary>A click on a row, and the first row when the page opens, both end up in the one with two arguments.</summary>
[HarmonyPatch(typeof(StatisticTeams), nameof(StatisticTeams.OnRowClickHandler), typeof(StatisticTeamRow), typeof(bool))]
internal static class TeamStatisticsPatch
{
    private static void Postfix(StatisticTeams __instance) => TeamButtons.Show(__instance);
}
