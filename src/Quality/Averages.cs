using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;

namespace Quality;

/// <summary>Everyone who played in a year, to compare one player with them on bars. Used by a player's career and by the yearly top 20.</summary>
internal sealed class Averages
{
    internal const int EnoughMaps = 10;

    private readonly List<(string Id, PlayerStats Stats)> _everyone;
    private readonly List<(string Id, PlayerSeason Season)> _top = new(); // Enough maps at Majors and tier 1.
    private readonly IReadOnlyDictionary<string, PlayerSeason> _players;
    private static readonly Dictionary<int, (int? Revision, string Language, Averages Data)> Years = new();

    static Averages() => GameEvents.CareerOpened += Years.Clear;

    internal static Averages ForYear(int year)
    {
        var current = year == Seasons.ThisYear;
        var revision = current ? null : Seasons.Revision(year);
        var language = Translations.Language;
        var players = current ? Seasons.In(year) : null;
        if (!current && revision == null)
        {
            Years.Remove(year);
            return new(Seasons.In(year));
        }
        if (Years.TryGetValue(year, out var saved) && saved.Revision == revision && saved.Language == language
            && (!current || ReferenceEquals(saved.Data._players, players))) return saved.Data;

        var data = new Averages(players ?? Seasons.In(year));
        Years[year] = (revision, language, data);
        return data;
    }

    private Averages(IReadOnlyDictionary<string, PlayerSeason> players)
    {
        _players = players;
        var all = new List<(string Id, PlayerStats Stats)>();
        var regulars = new List<(string Id, PlayerStats Stats)>();
        foreach (var (id, season) in players)
        {
            if (season.All.Rounds > 0)
            {
                all.Add((id, season.All));
                if (season.All.Maps >= EnoughMaps) regulars.Add((id, season.All));
            }
            if (season.Big is { Maps: >= EnoughMaps, Rounds: > 0 }) _top.Add((id, season));
        }
        // Early in a year nobody has played much yet.
        AreRegulars = regulars.Count > 1;
        _everyone = AreRegulars ? regulars : all;
        Total = _everyone.Aggregate(default(PlayerStats), (sum, p) => sum + p.Stats);
    }

    internal PlayerSeason? Of(string id) => _players.GetValueOrDefault(id);

    internal PlayerStats Total { get; }

    private bool AreRegulars { get; }

    /// <summary>What the ends of a bar are.</summary>
    internal string Ends => AreRegulars ? T($"The ends are the lowest and highest of everyone with at least {EnoughMaps} maps.")
        : T("The ends are the lowest and highest of everyone who played.");

    /// <summary>A bar for one number, or null if the game doesn't have it for this player or this year.</summary>
    internal StatBar? Bar(PlayerStats own, string label, Func<PlayerStats, double?> number, Func<double, string> write, bool lowIsBest = false) =>
        Bar(_everyone.Select(p => p.Stats), Total, own, label, number, write, lowIsBest);

    /// <summary>The same for other numbers than <see cref="PlayerStats"/>.</summary>
    internal static StatBar? Bar<T>(IEnumerable<T> everyone, T total, T own, string label, Func<T, double?> number, Func<double, string> write, bool lowIsBest = false)
    {
        if (number(own) is not { } mine || number(total) is not { } average) return null;
        var all = everyone.Select(number).OfType<double>().ToList();
        if (all.Count == 0) return null;
        var (low, high) = lowIsBest ? (all.Max(), all.Min()) : (all.Min(), all.Max());
        return MakeBar(label, mine, average, low, high, write);
    }

    private static StatBar MakeBar(string label, double mine, double average, double low, double high, Func<double, string> write) =>
        new(label, mine, average, low, high, write(mine)) { Compared = T($"average {write(average)}") };

    internal static List<StatBar> Shown(params StatBar?[] bars) => bars.OfType<StatBar>().ToList();
    internal static double? Share(int part, int whole) => whole == 0 ? null : (double)part / whole;

    internal static string Two(double v) => T($"{v:0.00}");
    internal static string Whole(double v) => T($"{v:0}");
    internal static string Percent(double v) => T($"{v:P0}");

    private sealed record Measure(string Name, Func<PlayerStats, double?> Value, Func<double, string> Write, bool Big = false);
    private sealed record Comparison(Measure Measure, List<(string Id, double Value)> Values);

    private static IEnumerable<Measure> BarMeasures()
    {
        yield return new(T("EMTV rating"), s => s.Rating, Two);
        yield return new(T("Kills per round"), s => s.KillsPerRound, Two);
        yield return new(T("Survival"), s => 1 - s.DeathsPerRound, Percent);
        yield return new(T("Damage per round"), s => s.DamagePerRound, Whole);
        yield return new(T("KAST"), s => s.Kast, Percent);
        yield return new(T("K/D"), s => Share(s.Kills, s.Deaths), Two);
    }

    private List<Comparison>? _bars;
    private Comparison? _multiKills;

    private static Measure MultiKillMeasure => new(T("Rounds with 2+ kills"), s => Share(s.MultiKillRounds, s.Rounds), v => T($"{v:P1}"));
    private List<Comparison> BarComparisons => _bars ??= BarMeasures().Select(m => Compare(m, _everyone)).ToList();
    private Comparison MultiKills => _multiKills ??= Compare(MultiKillMeasure, _everyone);

    internal List<StatBar> Bars(PlayerStats own, bool mail = false)
    {
        var bars = new List<StatBar>();
        if (own.Rounds <= 0) return bars;
        foreach (var (measure, values) in mail ? BarComparisons.Append(MultiKills) : BarComparisons)
            if (values.Count > 0 && measure.Value(own) is { } mine && measure.Value(Total) is { } average)
                bars.Add(MakeBar(measure.Name, mine, average, values[^1].Value, values[0].Value, measure.Write));
        return bars;
    }

    internal sealed record Rank(string Name, string Value, int Place);
    private Dictionary<string, List<Rank>>? _ranks;

    /// <summary>Who the ranks are among, for a heading and for its tooltip.</summary>
    internal (string Short, string Exact) RankedAmong => (T(_top.Count, "Among 1 top player", $"Among {_top.Count} top players"),
        T($"Everyone with at least {EnoughMaps} maps at Majors and tier 1 that year. The numbers are from all events, unless Majors and tier 1 are named."));

    /// <summary>A player's best ranks among the top players, best first. Empty for someone who isn't one of them.</summary>
    internal IReadOnlyList<Rank> Best(string id)
    {
        if (Of(id) == null) return Array.Empty<Rank>();
        _ranks ??= RankEveryone();
        return _ranks.TryGetValue(id, out var best) ? best : Array.Empty<Rank>();
    }

    private static Comparison Compare(Measure measure, IEnumerable<(string Id, PlayerStats Stats)> players)
    {
        var values = new List<(string Id, double Value)>();
        foreach (var (id, stats) in players)
            if (measure.Value(stats) is { } value) values.Add((id, value));
        values.Sort((a, b) => b.Value.CompareTo(a.Value));
        return new(measure, values);
    }

    private Dictionary<string, List<Rank>> RankEveryone()
    {
        const int most = 7, always = 3, lowest = 20;
        var ranks = new Dictionary<string, List<Rank>>();
        if (_top.Count < 2) return ranks;
        var extra = new Measure[]
        {
            new(T("Assists per round"), s => Share(s.Assists, s.Rounds), Two),
            new(T("Opening kills per round"), s => Share(s.OpeningKills, s.Rounds), Two),
            new(T("Clutches won"), s => s.ClutchesWon, Whole),
            new(T("EMTV rating at Majors and tier 1"), s => s.Rating, Two, Big: true),
            new(T("K/D at Majors and tier 1"), s => Share(s.Kills, s.Deaths), Two, Big: true),
        };
        foreach (var measure in BarMeasures().Append(MultiKillMeasure).Concat(extra))
        {
            var values = Compare(measure, _top.Select(p => (p.Id, measure.Big ? p.Season.Big : p.Season.All))).Values;
            string? previous = null;
            var place = 0;
            for (var i = 0; i < values.Count; i++)
            {
                var (id, value) = values[i];
                var text = measure.Write(value);
                if (text != previous) (previous, place) = (text, i + 1);
                if (!ranks.TryGetValue(id, out var list)) ranks[id] = list = new();
                list.Add(new(measure.Name, text, place));
            }
        }
        return ranks.ToDictionary(p => p.Key, p => p.Value.OrderBy(r => r.Place).Take(most).Where((r, i) => i < always || r.Place <= lowest).ToList());
    }
}
