using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;

namespace Quality;

/// <summary>What the card of a yearly top 20 shows from Quality's own numbers.</summary>
/// <param name="Top20Places">Up to three from the years before, the oldest first.</param>
internal sealed record TopPlayerNumbers(IReadOnlyList<StatBar> Bars, string? Ends, IReadOnlyList<Averages.Rank> BestRanks, (string Short, string Exact) RankedAmong,
    IReadOnlyList<(int Year, int Place)> Top20Places, double? LastYearRating)
{
    /// <param name="honours">Everything the player has won.</param>
    internal static TopPlayerNumbers For(string? playerId, int year, IReadOnlyList<Honour> honours)
    {
        if (string.IsNullOrEmpty(playerId))
            return new(Array.Empty<StatBar>(), null, Array.Empty<Averages.Rank>(), default, Array.Empty<(int, int)>(), null);

        var averages = Averages.ForYear(year);
        IReadOnlyList<StatBar> bars = averages.Of(playerId) is { } season
            ? averages.Bars(season.All, mail: true)
            : Array.Empty<StatBar>();
        const int earlier = 3;
        var places = honours.Where(h => h.Kind == HonourKind.Top20 && h.Year < year).Take(earlier).Reverse()
            .Select(h => (h.Year, h.Place)).ToList();
        double? rating = Seasons.Of(playerId, year - 1) is { All.Rounds: > 0 } last ? last.All.Rating : null;
        return new(bars, bars.Count > 0 ? averages.Ends : null, averages.Best(playerId), averages.RankedAmong, places, rating);
    }
}
