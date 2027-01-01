using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;

namespace Quality;

/// <summary>The title of one column.</summary>
/// <param name="Text">In the player's language, as it stands in a sentence.</param>
/// <param name="X">Its left edge in the table.</param>
/// <param name="Sort">What a click does, or null if the column can't be sorted.</param>
/// <param name="IsDown">Whether the rows are in its order now, and then whether the largest is first.</param>
internal sealed record TableTitle(string Text, float X, float Width, bool IsRight = false, Action? Sort = null, bool? IsDown = null)
{
    /// <summary>The name of the part, for tests.</summary>
    internal string Name { get; init; } = "";

    /// <summary>The whole name under the mouse, where a long one can end in dots.</summary>
    internal bool HasTooltip { get; init; }
}

/// <summary>
/// The top of a group of rows on Quality's pages: the name of the group and the titles of the columns on one line, with a thin line below. It has
/// no ground of its own. A click on a title sorts, and the next one turns the order round.
/// </summary>
internal static class TableHead
{
    internal const float High = 36f;

    /// <param name="name">What the rows are, such as Bench.</param>
    /// <param name="open">What a click on the name does, or null.</param>
    internal static void Draw(Transform into, float y, float width, string name, IReadOnlyList<TableTitle> titles, Action? open = null)
    {
        const float pad = 12f, line = 1f, arrows = 36f, titleLeast = 60f;
        var room = (titles.Count > 0 ? titles.Min(t => t.X) : width) - pad - 6f;
        // The first title may move right for a long name, but keeps enough room to be read and clicked. Past that, the name gets smaller.
        var words = NativeUi.Heading(into, name).Place(0f, y - 1f).Rect.GetComponentsInChildren<TMP_Text>(true).Last();
        var used = Mathf.Ceil(words.GetPreferredValues(name, 10000f, 0f).x);
        var first = titles.OrderBy(t => t.X).FirstOrDefault();
        var most = (first is { IsRight: false } ? first.X + first.Width - titleLeast : room + pad) - arrows - 8f;
        if (used > most)
        {
            var share = Mathf.Max(0.6f, most / used);
            words.enableAutoSizing = false;
            words.fontSize *= share;
            used *= share;
        }
        var ends = arrows + used + 8f;
        if (open != null) Fill(into, Color.clear, 0f, y, room, High).Clickable(open);
        foreach (var title in titles)
        {
            var x = title.IsRight ? title.X : Mathf.Min(Mathf.Max(title.X, ends), title.X + Mathf.Max(0f, title.Width - titleLeast));
            var space = title.Width - (x - title.X);
            var isSorted = title.IsDown != null;
            var part = OneLine(into, title.Text, 14f, isSorted ? White : SquadFacts.Grey, x, y, space, High, title.IsRight ? TextAlignmentOptions.Right : TextAlignmentOptions.Left, least: Least); // Not Midline, or "Age" stands higher than "Price".
            if (title.Name != "") part.Rect.name = title.Name;
            if (title.Sort is { } sort) part.Clickable(sort);
            if (title.HasTooltip) part.Tooltip(title.Text);
            if (title.IsDown is not { } down) continue;
            var wide = Mathf.Min(space, WidthOf(part));
            Fill(into, SquadFacts.Orange, title.IsRight ? x + space - wide : x, down ? y + High - 3f : y + 6f, wide, 2f);
        }
        Fill(into, Line, 0f, y + High - line, width, line);
    }
}
