using System;
using System.Collections.Generic;
using System.Linq;

namespace QualityLib;

/// <summary>How many of the four places in a column of Home a panel takes.</summary>
public enum HomeSize { Small = 1, Medium = 2, Large = 4 }

/// <summary>Where a panel is on an arranged Home. All numbers start at 0.</summary>
internal readonly record struct HomeSpot(string Id, int Page, int Column, int Place, int Size)
{
    internal bool Covers(int page, int column, int place, int size) => Page == page && Column == column && Place < place + size && Place + Size > place;
    internal bool Clashes(HomeSpot other) => Id == other.Id || Covers(other.Page, other.Column, other.Place, other.Size);
    /// <summary>In a column that scrolls. The limit only keeps a broken text from making an endless one.</summary>
    internal bool FitsColumn => Page == 0 && Column is >= 0 and < HomeLayout.Columns && Size is 1 or 2 or 4 && Place is >= 0 and < 200;
    internal bool Fits => Page is >= 0 and < HomeLayout.Pages && Column is >= 0 and < HomeLayout.Columns && Size is 1 or 2 or 4 && Place >= 0 && Place + Size <= HomeLayout.Places;
}

/// <summary>Which panel is where on an arranged Home. It never changes: every move gives a new one, so undo only has to keep the old one.</summary>
internal sealed class HomeLayout
{
    internal const int Pages = 2, Columns = 3, Places = 4;
    private const string Letters = "?SM?L", ScrollMark = "scroll";

    internal IReadOnlyList<HomeSpot> Spots { get; }

    /// <summary>
    /// The columns are lists without gaps and as long as they need to be, instead of pages with a fixed number of places. Everything is on the
    /// first page then, and a place is counted from the top of its column.
    /// </summary>
    internal bool Scrolls { get; }

    private HomeLayout(IEnumerable<HomeSpot> spots, bool scrolls = false) => (Spots, Scrolls) = (scrolls ? Pack(spots) : spots.ToArray(), scrolls);

    private static HomeSpot[] Pack(IEnumerable<HomeSpot> spots) => spots.GroupBy(s => s.Column).OrderBy(g => g.Key).SelectMany(column =>
    {
        var next = 0;
        return column.OrderBy(s => s.Page).ThenBy(s => s.Place).Select(s => s with { Page = 0, Place = (next += s.Size) - s.Size }).ToList();
    }).ToArray();

    /// <summary>How many places a column has in use.</summary>
    internal int LengthOf(int column) => Spots.Where(s => s.Column == column).Sum(s => s.Size);

    /// <summary>The same panels in the same columns, with the second page below the first.</summary>
    internal HomeLayout WithScrolling() => Scrolls ? this : new(Spots, true);

    /// <summary>The same panels in places. What is below the end of the page goes to the second page, or to a free place on the first.</summary>
    internal HomeLayout WithPlaces()
    {
        if (!Scrolls) return this;
        var spots = Spots.Where(s => s.Fits).ToList();
        foreach (var spot in Spots.Where(s => !s.Fits).OrderByDescending(s => s.Size).ThenBy(s => s.Place)) // Large ones are the hardest to place.
        {
            PutFree(spots, spot with { Page = Pages - 1, Place = 0 });
            if (spots.All(s => s.Id != spot.Id)) PutFree(spots, spot with { Page = 0, Place = 0 });
        }
        return new(spots);
    }

    /// <summary>Reads what <see cref="ToString"/> wrote. Leaves out what can't be read, doesn't fit or is already taken.</summary>
    internal static HomeLayout Parse(string text)
    {
        var spots = new List<HomeSpot>();
        var parts = text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var scrolls = parts.Contains(ScrollMark);
        foreach (var part in parts)
        {
            var (id, at) = part.LastIndexOf('=') is > 0 and var split ? (part[..split], part[(split + 1)..].Split('/')) : ("", Array.Empty<string>());
            if (at.Length != 4 || !int.TryParse(at[0], out var page) || !int.TryParse(at[1], out var column) || !int.TryParse(at[2], out var place) || at[3].Length != 1) continue;
            var spot = new HomeSpot(id, page - 1, column - 1, place - 1, Letters.IndexOf(at[3][0]));
            if ((spot.Fits || scrolls && spot.FitsColumn) && !spots.Any(spot.Clashes)) spots.Add(spot);
        }
        return new(spots, scrolls);
    }

    /// <summary>Such as "game.organization=1/1/1/M": page, column, place and size. Columns that scroll have the word "scroll" in front.</summary>
    public override string ToString() => string.Join(", ", (Scrolls ? new[] { ScrollMark } : Array.Empty<string>()).Concat(Spots.Select(s => $"{s.Id}={s.Page + 1}/{s.Column + 1}/{s.Place + 1}/{Letters[s.Size]}")));

    internal HomeSpot? Find(string id) => Spots.Where(s => s.Id == id).Select(s => (HomeSpot?)s).FirstOrDefault();
    internal HomeLayout Only(Func<string, bool> known) => new(Spots.Where(s => known(s.Id)), Scrolls);
    internal HomeLayout Without(string id) => Only(other => other != id);

    /// <summary>Puts a panel in the first free place from this page on. Without one it stays off Home. A column that scrolls gets it at its end.</summary>
    internal HomeLayout AddFree(string id, int size, int page = 0, int column = 0)
    {
        if (Scrolls) return new(Without(id).Spots.Append(new(id, 0, column, int.MaxValue, size)), true);
        var spots = Without(id).Spots.ToList();
        PutFree(spots, new(id, page, column, 0, size));
        return new(spots);
    }

    /// <summary>Another size at the same place. What has to make room goes to the next free place.</summary>
    internal HomeLayout Resize(string id, int size)
    {
        if (Find(id) is not { } old || old.Size == size) return this;
        if (Scrolls) return new(Spots.Select(s => s.Id == id ? s with { Size = size } : s), true);
        return Push(Without(id).Spots.ToList(), old with { Size = size, Place = Math.Min(old.Place, Places - size) });
    }

    /// <summary>
    /// Drops a panel on a place. What was there goes to where the panel came from, or up or down in the same column. A panel that wasn't on
    /// Home, or one that can't swap, pushes it to the next free place. In columns that scroll the others make room for it.
    /// </summary>
    internal HomeLayout Drop(string id, int page, int column, int at, int size)
    {
        var spots = Spots.ToList();
        var me = Find(id);
        size = me?.Size ?? size;
        if (Scrolls)
        {
            // Between the others, which make room. Its top says where: past the middle of a panel is below it.
            var others = Without(id).Spots;
            var before = others.Where(s => s.Column == column && s.Place + s.Size / 2.0 <= at).Select(s => s.Id).ToHashSet();
            var dropped = new HomeSpot(id, 0, column, 100000, size);
            return new(others.Where(s => s.Column != column || before.Contains(s.Id)).Append(dropped).Concat(others.Where(s => s.Column == column && !before.Contains(s.Id)).Select(s => s with { Place = s.Place + 100001 })), true);
        }
        var place = Math.Clamp(at, 0, Places - size);
        var target = new HomeSpot(id, page, column, place, size);
        var hit = spots.Where(s => s.Id != id && s.Covers(page, column, place, size)).ToList();
        if (me is not { } from) return Push(spots, target);
        if (hit.Count == 0) return new(spots.Select(s => s.Id == id ? target : s));

        if (page == from.Page && column == from.Column)
        {
            // The panels in between move up or down, and the column closes up.
            var order = spots.Where(s => s.Id != id && s.Page == page && s.Column == column).OrderBy(s => s.Place).ToList();
            var line = at + (at > from.Place ? size / 2.0 + 0.01 : 0);
            var index = order.FindIndex(s => s.Place + s.Size / 2.0 > line);
            order.Insert(index < 0 ? order.Count : index, from);
            var next = 0;
            foreach (var spot in order)
            {
                spots[spots.FindIndex(s => s.Id == spot.Id)] = spot with { Place = next };
                next += spot.Size;
            }
            return new(spots);
        }

        // The two blocks change places. The larger one says how large they are.
        var low = Math.Min(place, hit.Min(s => s.Place));
        var block = Math.Max(place + size, hit.Max(s => s.Place + s.Size)) - low;
        var home = Math.Min(from.Place, Places - block);
        var mine = spots.Where(s => s.Covers(from.Page, from.Column, home, block)).ToList();
        if (mine.Any(s => s.Place < home || s.Place + s.Size > home + block)) return Push(Without(id).Spots.ToList(), target);

        foreach (var spot in mine) spots[spots.IndexOf(spot)] = spot with { Page = page, Column = column, Place = spot.Place - home + low };
        foreach (var spot in hit) spots[spots.IndexOf(spot)] = spot with { Page = from.Page, Column = from.Column, Place = spot.Place - low + home };

        // Exactly where it was dropped, if what came along leaves room for that.
        var now = spots.First(s => s.Id == id);
        var exact = spots.Select(s => s.Id == id ? target : mine.Any(m => m.Id == s.Id) && s.Clashes(target) ? s with { Place = now.Place } : s).ToList();
        return new(IsClean(exact) ? exact : spots);
    }

    private static bool IsClean(List<HomeSpot> spots) => spots.All(s => s.Fits) && !spots.Where((s, i) => spots.Skip(i + 1).Any(s.Clashes)).Any();

    private static HomeLayout Push(List<HomeSpot> spots, HomeSpot target)
    {
        var hit = spots.Where(target.Clashes).ToList();
        spots.RemoveAll(hit.Contains);
        spots.Add(target);
        foreach (var spot in hit) PutFree(spots, spot);
        return new(spots);
    }

    private static void PutFree(List<HomeSpot> spots, HomeSpot spot)
    {
        for (var page = spot.Page; page < Pages; page++)
            for (var i = 0; i < Columns; i++)
                for (var place = 0; place <= Places - spot.Size; place++)
                {
                    var free = spot with { Page = page, Column = (spot.Column + i) % Columns, Place = place };
                    if (spots.Any(free.Clashes)) continue;
                    spots.Add(free);
                    return;
                }
    }
}
