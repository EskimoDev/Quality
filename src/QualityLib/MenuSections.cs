using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

namespace QualityLib;

/// <summary>Names above the groups of buttons on the left of the game's pages. The game itself only leaves a little space between them.</summary>
public static class MenuSections
{
    private const string Section = "QualitySection", Space = "------spacer";
    internal const float Height = 28f;

    private static (string ModId, Func<bool> IsShown, (string Page, string Name)[] Names)? _sections;

    /// <summary>Names the groups. Call it when your mod loads, and <see cref="Refresh"/> after an option behind it changes. The last mod that does it wins.</summary>
    /// <param name="names">One of the pages in each group, as in <see cref="GamePages.Names"/>, and the name above it. A group without one keeps its space.</param>
    public static void Name(string modId, Func<bool> isShown, params (string Page, string Name)[] names)
    {
        if (names.FirstOrDefault(n => !GamePages.Names.ContainsKey(n.Page)) is { Page: not null } wrong) throw new ArgumentException($"There is no page called {wrong.Page}. There are: {string.Join(", ", GamePages.Names.Keys)}.", nameof(names));
        Plugin.Need(Mark("pages of mods"), typeof(PagesReadyPatch));
        Plugin.Need(Mark("the left menu highlight"), typeof(MenuHighlightPatch));
        _sections = (modId, isShown, names);
        Refresh();
    }

    /// <summary>Shows or hides the names again.</summary>
    public static void Refresh() => ModPages.Refresh();

    internal static bool AreOn => _sections is { } sections && Ask.Any(sections.IsShown);

    /// <summary>The spaces between the groups, from top to bottom, and the name of the group below each, or null.</summary>
    internal static List<(RectTransform Space, string? Name)> In(RectTransform menu)
    {
        var found = new List<(RectTransform, string?)>();
        var names = AreOn ? _sections!.Value.Names : Array.Empty<(string Page, string Name)>();
        for (var i = 0; i < menu.childCount; i++)
        {
            var child = menu.GetChild(i);
            if (!child.gameObject.activeSelf || !child.name.StartsWith(Space, StringComparison.Ordinal)) continue;
            string? name = null;
            for (var below = i + 1; below < menu.childCount && name == null && !menu.GetChild(below).name.StartsWith(Space, StringComparison.Ordinal); below++)
                name = names.FirstOrDefault(n => n.Page == menu.GetChild(below).name).Name;
            found.Add((child.GetComponent<RectTransform>(), name));
        }
        return found;
    }

    internal static void Clear(RectTransform space)
    {
        // At once, as the menu can be arranged twice in a frame.
        for (var i = space.childCount - 1; i >= 0; i--)
            if (space.GetChild(i).name == Section) UnityEngine.Object.DestroyImmediate(space.GetChild(i).gameObject);
    }

    internal static void Draw(RectTransform space, string name)
    {
        const float left = 33f, size = 13f, gap = 10f, end = 24f; // Level with the pictures on the buttons.
        Ui.Font ??= MainWindows._instance._nameWindow.font;
        // The space itself is narrower than the menu.
        var menu = space.parent.GetComponent<RectTransform>();
        var from = space.InverseTransformPoint(menu.TransformPoint(new Vector3(menu.rect.xMin, 0f))).x - space.rect.xMin;
        var width = menu.rect.width;
        var section = Ui.Empty(space, Section);
        Ui.Place(section, from, 0f, width, Height);
        var text = Ui.Text(section, Translations.Of(_sections!.Value.ModId).Text(name), size, Look.Soft);
        (text.fontStyle, text.characterSpacing) = (FontStyles.UpperCase | FontStyles.Bold, 4f);
        (text.overflowMode, text.textWrappingMode) = (TextOverflowModes.Ellipsis, TextWrappingModes.NoWrap);
        var needed = Mathf.Min(text.GetPreferredValues(text.text, width, 0f).x, width - left - end);
        Ui.Place(text.rectTransform, left, 6f, needed, Height - 6f);
        var line = left + needed + gap;
        if (width - end - line > gap) Ui.Rule(section, line, 6f + (Height - 6f) / 2f, width - end - line);
    }
}
