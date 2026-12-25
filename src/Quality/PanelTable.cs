using System.Collections.Generic;
using System.Linq;
using QualityLib;

namespace Quality;

/// <summary>A panel that can be on Home, as the share code sees it.</summary>
/// <param name="Id">Its two letters in a code, for Quality's own the same as those of its option. Never change them, and never give them to another panel.</param>
/// <param name="Panel">What a saved layout calls it.</param>
internal sealed record PanelLetters(string Id, string Panel, params HomeSize[] Sizes);

/// <summary>Every panel of Quality and of the game that can be on Home. The test "share code: every panel is known" compares it with Home.</summary>
internal static class PanelTable
{
    private const HomeSize Small = HomeSize.Small, Medium = HomeSize.Medium, Large = HomeSize.Large;

    internal static IReadOnlyList<PanelLetters> All { get; } = new PanelLetters[]
    {
        new("QO", "game.organization", Medium),
        new("QF", "game.featured", Small),
        new("QT", "game.today", Small, Medium, Large),
        new("QR", "game.results", Small, Medium),
        new("QK", "game.ranking", Small, Medium, Large),
        new("OB", $"{Plugin.Id}.season", Small),
        new("OC", $"{Plugin.Id}.squad", Medium),
        new("OE", $"{Plugin.Id}.maps", Small, Medium),
        new("OF", $"{Plugin.Id}.top", Small, Medium),
        new("OG", $"{Plugin.Id}.week", Small),
        new("OH", $"{Plugin.Id}.events", Small, Medium),
        new("OL", $"{Plugin.Id}.coming", Small, Medium),
        new("OS", $"{Plugin.Id}.loans", Small, Medium),
        new("OT", $"{Plugin.Id}.money", Small),
    };

    internal static PanelLetters? Of(string panel) => All.FirstOrDefault(p => p.Panel == panel);
}
