using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;

namespace Quality;

/// <summary>Everyone who played in a year, to compare one player with them on bars. Used by a player's career and by the yearly top 20.</summary>
internal sealed class Averages
{
    internal const int EnoughMaps = 10;

    private readonly List<PlayerStats> _everyone;

    internal Averages(int year)
    {
        _everyone = Seasons.In(year).Values.Select(s => s.All).Where(s => s.Rounds > 0).ToList();
        // Early in a year nobody has played much yet.
        var regulars = _everyone.Where(s => s.Maps >= EnoughMaps).ToList();
        AreRegulars = regulars.Count > 1;
        if (AreRegulars) _everyone = regulars;
        Total = _everyone.Aggregate(default(PlayerStats), (sum, s) => sum + s);
    }

    internal PlayerStats Total { get; }

    /// <summary>Whether only those with at least <see cref="EnoughMaps"/> count.</summary>
    internal bool AreRegulars { get; }

    /// <summary>What the ends of a bar are.</summary>
    internal string Ends => AreRegulars ? T($"The ends are the lowest and highest of everyone with at least {EnoughMaps} maps.")
        : T("The ends are the lowest and highest of everyone who played.");

    /// <summary>A bar for one number, or null if the game doesn't have it for this player or this year.</summary>
    internal StatBar? Bar(PlayerStats own, string label, Func<PlayerStats, double?> number, Func<double, string> write, bool lowIsBest = false) =>
        Bar(_everyone, Total, own, label, number, write, lowIsBest);

    /// <summary>The same for other numbers than <see cref="PlayerStats"/>.</summary>
    internal static StatBar? Bar<T>(IEnumerable<T> everyone, T total, T own, string label, Func<T, double?> number, Func<double, string> write, bool lowIsBest = false)
    {
        if (number(own) is not { } mine || number(total) is not { } average) return null;
        var all = everyone.Select(number).OfType<double>().ToList();
        if (all.Count == 0) return null;
        var (low, high) = lowIsBest ? (all.Max(), all.Min()) : (all.Min(), all.Max());
        return new StatBar(label, mine, average, low, high, write(mine)) { Compared = Words.T($"average {write(average)}") };
    }

    internal static List<StatBar> Shown(params StatBar?[] bars) => bars.OfType<StatBar>().ToList();
    internal static double? Share(int part, int whole) => whole == 0 ? null : (double)part / whole;

    internal static string Two(double v) => T($"{v:0.00}");
    internal static string Whole(double v) => T($"{v:0}");
    internal static string Percent(double v) => T($"{v:P0}");
}
