using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using QualityLib;

namespace Quality;

/// <summary>The filters above the statistics pages: which tournaments, from when, where they were played, and how many maps someone needs.</summary>
internal sealed class StatFilters
{
    private static readonly EventTiers[] Kinds = { EventTiers.Big, EventTiers.All, EventTiers.Major, EventTiers.Tier1, EventTiers.Tier2, EventTiers.Tier3 | EventTiers.Tier4 };
    private static readonly int[] Months = { 12, 0, 3, 6 }; // 0 is this year.
    private static readonly int[] Least = { 0, 10, 20, 50, 1 }; // 0 is automatic.
    private static readonly int WholeCareer = Months.Length;

    private readonly EventTiers _start;
    private readonly int _startTime;
    private int _kind, _place, _least;
    private int _time; // A place in Months, WholeCareer or a past year. Not the place in the list, as that gets another year at New Year.

    /// <param name="start">The kind of tournaments it starts with.</param>
    /// <param name="months">How many months back it starts with: 3, 6 or 12.</param>
    internal StatFilters(EventTiers start, int months = 12)
    {
        (_start, _startTime) = (start, Array.IndexOf(Months, months));
        Reset();
        GameEvents.CareerOpened += Reset;
    }

    private void Reset() => (_kind, _time, _place, _least) = (Array.IndexOf(Kinds, _start), _startTime, 0, 0);

    /// <summary>What <see cref="_time"/> can be, in the order of the list. The past years of this career come newest first.</summary>
    private static List<int> Times => Enumerable.Range(0, Months.Length)
        .Concat(Enumerable.Range(Statistics.FirstYear, Math.Max(0, Seasons.ThisYear - Statistics.FirstYear)).Reverse()).Append(WholeCareer).ToList();

    /// <summary>What the filters ask for now.</summary>
    internal StatsQuestion Question
    {
        get
        {
            var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
            var (from, to) = (new DateTime(today.Year, 1, 1), today);
            if (_time < Months.Length) { if (Months[_time] is > 0 and var months) from = today.AddMonths(-months); }
            else if (_time == WholeCareer) from = new(Statistics.FirstYear, 1, 1);
            else (from, to) = (new(_time, 1, 1), new(_time, 12, 31));
            return new(from, to) { Tiers = Kinds[_kind], Place = (EventPlace)_place };
        }
    }

    // One for each dropdown of Panel.Dropdowns.
    internal (string Label, IReadOnlyList<string> Choices, int Current, Action<int> Pick) Events(string label = "") =>
        (label, new[] { T("Majors and tier 1"), T("All events"), T("Majors"), T("Tier 1"), T("Tier 2"), T("Tier 3 and 4") }, _kind, at => _kind = at);

    internal (string Label, IReadOnlyList<string> Choices, int Current, Action<int> Pick) Time(string label = "")
    {
        var (times, months) = (Times, new[] { T("Last 12 months"), T("This year"), T("Last 3 months"), T("Last 6 months") });
        return (label, times.Select(t => t < months.Length ? months[t] : t == WholeCareer ? T("Whole career") : $"{t}").ToList(), times.IndexOf(_time), at => _time = times[at]);
    }

    internal (string Label, IReadOnlyList<string> Choices, int Current, Action<int> Pick) Places(string label = "") =>
        (label, new[] { T("LAN and online"), T("LAN"), T("Online") }, _place, at => _place = at);

    /// <param name="maps">How many maps everyone has, or every team.</param>
    internal (string Label, IReadOnlyList<string> Choices, int Current, Action<int> Pick) Enough(string label, IEnumerable<int> maps) =>
        (label, Least.Select(n => n == 0 ? T($"Automatic ({Automatic(maps)})") : T(n, "1 map", $"{n} maps")).ToList(), _least, at => _least = at);

    /// <summary>How many maps someone needs to be in the lists.</summary>
    internal int Needed(IEnumerable<int> maps) => Least[_least] is > 0 and var chosen ? chosen : Automatic(maps);

    /// <summary>A quarter of the most anyone played, so that one good weekend is never on top, and early in a year there is still a list.</summary>
    private static int Automatic(IEnumerable<int> maps) => Math.Clamp(maps.DefaultIfEmpty(0).Max() / 4, 3, 30);
}

/// <summary>One number of a player, for a bar, a list or a comparison.</summary>
/// <param name="Of">Null if they had too few tries for it to mean something.</param>
internal sealed record StatNumber(string Label, Func<PlayerLine, double?> Of, Func<double, string> Write, bool LowIsBest = false)
{
    private const int FewDuels = 20, FewClutches = 20, FewKills = 50;

    internal static StatNumber Rating => new(T("EMTV rating"), l => PerRound(l, l.Stats.Rating), Averages.Two);
    internal static StatNumber Kills => new(T("Kills per round"), l => PerRound(l, l.Stats.KillsPerRound), Averages.Two);
    internal static StatNumber Deaths => new(T("Deaths per round"), l => PerRound(l, l.Stats.DeathsPerRound), Averages.Two, LowIsBest: true);
    internal static StatNumber Damage => new(T("Damage per round"), l => PerRound(l, l.Stats.DamagePerRound), Averages.Whole);
    internal static StatNumber Kast => new(T("KAST"), l => PerRound(l, l.Stats.Kast), Averages.Percent);
    internal static StatNumber KillsToDeaths => new(T("K/D"), l => Averages.Share(l.Stats.Kills, l.Stats.Deaths), Averages.Two);
    internal static StatNumber MultiKills => new(T("Rounds with 2+ kills"), l => Averages.Share(l.Stats.MultiKillRounds, l.Stats.Rounds), Averages.Percent);
    internal static StatNumber Headshots => new(T("Headshots"), l => l.Stats.Kills < FewKills ? null : l.HeadshotShare, Averages.Percent);
    internal static StatNumber OpeningDuels => new(T("Opening duels won"), l => l.Stats.OpeningKills + l.Stats.OpeningDeaths is var duels && duels < FewDuels ? null : Averages.Share(l.Stats.OpeningKills, duels), Averages.Percent);
    internal static StatNumber Clutches => new(T("Clutches won"), l => l.Stats.ClutchesPlayed < FewClutches ? null : Averages.Share(l.Stats.ClutchesWon, l.Stats.ClutchesPlayed), Averages.Percent);
    internal static StatNumber AwpKills => new(T("AWP kills per round"), l => PerRound(l, l.Stats.Rounds == 0 ? 0 : (double)l.Stats.SniperKills / l.Stats.Rounds), Averages.Two);
    internal static StatNumber MapsWon => new(T("Maps won"), l => l.MapWinShare, Averages.Percent);

    private static double? PerRound(PlayerLine line, double value) => line.Stats.Rounds == 0 ? null : value;

    internal string Text(PlayerLine line) => Of(line) is { } value ? Write(value) : "-";
}

/// <summary>Everyone with enough maps, to compare one player with them.</summary>
internal sealed class StatCrowd
{
    // By how many maps someone needs. They go together with the answer, or this would keep those of earlier days and closed careers.
    private static readonly ConditionalWeakTable<StatsAnswer, Dictionary<int, StatCrowd>> Kept = new();

    private readonly List<PlayerLine> _everyone;
    private readonly PlayerLine _total;
    private readonly Dictionary<string, (double Low, double High)?> _ends = new(); // By label.

    /// <summary>The same one for as long as the numbers are the same, as this goes through everyone.</summary>
    internal static StatCrowd Of(StatsAnswer answer, int needed)
    {
        var crowds = Kept.GetOrCreateValue(answer);
        return crowds.TryGetValue(needed, out var known) ? known : crowds[needed] = new StatCrowd(answer, needed);
    }

    private StatCrowd(StatsAnswer answer, int needed)
    {
        _everyone = answer.Players.Values.Where(l => l.Stats.Maps >= needed).ToList();
        _total = _everyone.Aggregate(default(PlayerLine), (sum, line) => sum + line);
    }

    internal int Count => _everyone.Count;

    /// <summary>A bar for each number this player has, with the average in the middle. Empty if nobody has enough maps.</summary>
    internal List<StatBar> Bars(PlayerLine own, params StatNumber[] numbers) => Averages.Shown(numbers.Select(n =>
        n.Of(own) is { } mine && Ends(n) is { } ends ? new StatBar(n.Label, mine, (ends.Low + ends.High) / 2, ends.Low, ends.High, n.Write(mine)) : (StatBar?)null).ToArray());

    /// <summary>
    /// The ends of a bar, as far below the average as above it, and a little further than anyone gets. With the worst and the best as the ends,
    /// whoever leads has only full bars, and the average is somewhere else on each.
    /// </summary>
    internal (double Low, double High)? Ends(StatNumber number) => _ends.TryGetValue(number.Label, out var known) ? known : _ends[number.Label] = EndsOf(number);

    private (double Low, double High)? EndsOf(StatNumber number)
    {
        const double room = 1.15;
        var all = _everyone.Select(number.Of).OfType<double>().ToList();
        if (all.Count == 0 || number.Of(_total) is not { } average) return null;
        var reach = Math.Max(room * all.Max(v => Math.Abs(v - average)), 1e-6);
        return number.LowIsBest ? (average + reach, average - reach) : (average - reach, average + reach);
    }
}
