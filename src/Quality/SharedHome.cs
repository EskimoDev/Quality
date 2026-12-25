using System.Collections.Generic;
using System.Linq;
using QualityLib;

namespace Quality;

/// <summary>Where a panel is. Page, column and place start at 1, as in a saved layout.</summary>
internal sealed record SharedSpot(string Panel, int Page, int Column, int Place, int Size)
{
    private const int Pages = 2, Columns = 3, Places = 4, LongestColumn = 200;

    /// <summary>The same limits as the library has for a saved layout.</summary>
    internal bool Fits(bool scrolls) => Column is >= 1 and <= Columns && Size is 1 or 2 or 4 && Place >= 1
        && (scrolls ? Page == 1 && Place <= LongestColumn : Page is >= 1 and <= Pages && Place + Size - 1 <= Places);

    internal bool Clashes(SharedSpot other) =>
        Panel == other.Panel || Page == other.Page && Column == other.Column && Place < other.Place + other.Size && other.Place < Place + Size;

    /// <summary>The first page to the last, and in each of them this column first.</summary>
    internal IEnumerable<SharedSpot> Others() =>
        from page in Enumerable.Range(1, Pages)
        from next in Enumerable.Range(0, Columns)
        from place in Enumerable.Range(1, Places)
        select this with { Page = page, Column = (Column - 1 + next) % Columns + 1, Place = place };
}

/// <summary>
/// The Home layout in a share code: P for pages or S for columns that scroll, then each panel, such as QO111M for page 1, column 1, place 1
/// and size M. Where columns scroll there is no page, so it is QO11M there.
/// </summary>
/// <param name="Unknown">How many panels a newer version has added, which are left out.</param>
internal sealed record SharedHome(bool Scrolls, IReadOnlyList<SharedSpot> Spots, int Unknown)
{
    private const int MostPanels = 24; // The places of two pages.
    private const string Letters = "?SM?L";

    /// <summary>The player's own, without the panels of other mods.</summary>
    internal static SharedHome Now()
    {
        var scrolls = HomePanels.Scrolls;
        return new(scrolls, HomePanels.Placed.Where(p => PanelTable.Of(p.Id) is { } known && known.Sizes.Contains(p.Size))
            .Select(p => new SharedSpot(p.Id, p.Page, p.Column, p.Place, (int)p.Size)).Where(s => s.Fits(scrolls)).ToList(), 0);
    }

    /// <summary>The panels of other mods on the player's Home. Those that can be seen now come first.</summary>
    internal static List<HomePlace> OfOtherMods() => HomePanels.Placed.Where(p => PanelTable.Of(p.Id) == null).OrderBy(p => p.Title == "").ToList();

    /// <summary>The options that switch on what the layout needs.</summary>
    internal List<Option> Options() => OptionTable.All.Where(o => o.Id == "OA" || Spots.Any(s => PanelTable.Of(s.Panel)!.Id == o.Id)).ToList();

    internal string Write() => (Scrolls ? "S" : "P")
        + string.Concat(Spots.Select(s => $"{PanelTable.Of(s.Panel)!.Id}{(Scrolls ? "" : $"{s.Page}")}{s.Column}{s.Place}{Letters[s.Size]}"));

    /// <summary>Null if anything is wrong. Expects capitals, digits and nothing else.</summary>
    /// <param name="isNewer">The code has a newer list, so it can have panels that aren't known here.</param>
    internal static SharedHome? Read(string part, bool isNewer)
    {
        if (part.Length == 0 || part[0] is not ('P' or 'S')) return null;
        var scrolls = part[0] == 'S';
        var (spots, unknown) = (new List<SharedSpot>(), new HashSet<string>());
        for (var at = 1; at < part.Length;)
        {
            if (spots.Count == MostPanels || at + 2 >= part.Length || !ShareCode.IsLetter(part[at]) || !ShareCode.IsLetter(part[at + 1])) return null;
            var id = part.Substring(at, 2);
            var start = at += 2;
            while (at < part.Length && ShareCode.IsDigit(part[at])) at++;
            if (at == part.Length) return null;
            var numbers = (scrolls ? "1" : "") + part[start..at];
            var size = part[at++] switch { 'S' => 1, 'M' => 2, 'L' => 4, _ => 0 };
            if (numbers.Length < 3 || ShareCode.Number(numbers[2..]) is not { } place || place > 1000) return null;

            var known = PanelTable.All.FirstOrDefault(p => p.Id == id);
            if (known == null ? !isNewer : !known.Sizes.Contains((HomeSize)size)) return null;
            if (known == null) unknown.Add(id);
            var spot = new SharedSpot(known?.Panel ?? id, numbers[0] - '0', numbers[1] - '0', (int)place, size);
            if (!spot.Fits(scrolls) || spots.Any(spot.Clashes)) return null;
            spots.Add(spot);
        }
        return new(scrolls, spots.Where(s => !unknown.Contains(s.Panel)).ToList(), unknown.Count);
    }

    /// <summary>
    /// The text for the setting, with panels of other mods added: where they are now, or else in the next free place. Where columns scroll
    /// they go to the end of theirs.
    /// </summary>
    /// <returns>Also the panels that found no place.</returns>
    internal (string Layout, List<HomePlace> Lost) With(IEnumerable<HomePlace> others)
    {
        var (spots, lost) = (Spots.ToList(), new List<HomePlace>());
        foreach (var other in others)
        {
            var now = new SharedSpot(other.Id, other.Page, other.Column, other.Place, (int)other.Size);
            var places = Scrolls
                ? new[] { now with { Page = 1, Place = spots.Where(s => s.Column == now.Column).Select(s => s.Place + s.Size).DefaultIfEmpty(1).Max() } }
                : now.Others().Prepend(now);
            if (places.FirstOrDefault(p => p.Fits(Scrolls) && !spots.Any(p.Clashes)) is { } free) spots.Add(free);
            else lost.Add(other);
        }
        var parts = spots.Select(s => $"{s.Panel}={s.Page}/{s.Column}/{s.Place}/{Letters[s.Size]}");
        var layout = string.Join(", ", Scrolls ? parts.Prepend("scroll") : parts);
        return (layout == "" ? "none" : layout, lost); // Nothing at all would mean the layout to start with.
    }
}
