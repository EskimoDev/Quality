using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using TMPro;

namespace QualityLib;

[StructLayout(LayoutKind.Auto)] // The fields are spread over two files, so they have no fixed order.
public readonly partial record struct GraphPoint
{
    /// <summary>
    /// Fills a small panel, 500 wide, that is shown in place of <see cref="Tip"/> while the mouse is over the point. It only runs once the mouse
    /// is there. Clicks go through it.
    /// </summary>
    public Action<Panel>? Card { get; init; }
}

public sealed partial class Panel
{
    /// <summary>People beside each other with a small photo and their name below it, such as a line-up in a <see cref="GraphPoint.Card"/>. Draws nothing without people.</summary>
    /// <param name="people">Picture and name. The game shows its own empty picture for someone without a photo. About five fit.</param>
    public Panel Faces(IReadOnlyList<(Cell Picture, string Name)> people)
    {
        if (people.Count == 0) return this;
        const float line = 24f;
        // The size never depends on the photos, as the game can load them later.
        var side = Math.Min(92f, (_width - Gap * (people.Count - 1)) / people.Count);
        var left = (_width - people.Count * (side + Gap) + Gap) / 2f;
        for (var i = 0; i < people.Count; i++)
        {
            var (picture, name) = people[i];
            var box = Ui.Layer(_box, "Face", Look.Box(6), Look.Tile);
            Ui.Place(box, left + i * (side + Gap), Height, side, side + line);
            Picture(box, picture, 0f, 0f, side, whole: true);
            var text = Ui.Text(box, name, 14f, Look.Text, TextAlignmentOptions.Center);
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            Ui.Shrink(text);
            FitText(text, 14f);
            Ui.Place(text.rectTransform, 2f, side, side - 4f, line);
        }
        Advance(side + line, Gap);
        return this;
    }
}
