using UnityEngine;

namespace QualityLib;

/// <summary>A final in the recent results on an arranged Home, and the MVP of its tournament. See <see cref="HomePanels.DrawFinal"/>.</summary>
public sealed class HomeFinal
{
    /// <summary>How high the match's own row is, at the top of the place.</summary>
    public const float RowHeight = Panel.RowHeight;

    internal HomeFinal(DataMatch match, DataTournament tournament, DataPlayer player, HomeSize size) => (Match, Tournament, Player, Size) = (match, tournament, player, size);

    public DataMatch Match { get; }
    public DataTournament Tournament { get; }
    public DataPlayer Player { get; }

    /// <summary>The size of the panel with the results.</summary>
    public HomeSize Size { get; }

    /// <summary>The row with the tournament, the teams and the score. It is in front of what you draw, and it is only there while you draw.</summary>
    public RectTransform Row { get; internal set; } = null!;

    /// <summary>Moves the tournament's name and the stage in the row, to keep them clear of a picture. They are shortened if they don't fit.</summary>
    public void PlaceName(float left, float right) => Ui.Place(Row.GetChild(1).GetComponent<RectTransform>(), left, 0f, right - left, RowHeight); // The first one is the logo.
}
