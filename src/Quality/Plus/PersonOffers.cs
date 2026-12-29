using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

internal static partial class PlusCharacter
{
    internal readonly record struct Request(int Aim, int Roots, int Shortest)
    {
        internal int LastShort => Math.Max(Short, Shortest);
        internal bool Extra(int months) => months > 0 && (Roots < 0 && months > LastShort || Roots > 0 && months < Long);

        internal bool NeedsStart(PlusContracts.Promise promise) =>
            Aim > 0 && Negotiations.CanRefuse && PlusPlaces.IsOn && promise.Expected == PlusPlace.Starter && promise.Place != PlusPlace.Starter;

        // Keep the ordinary terms intact. Switching off during talks must give them back.
        internal PlusContracts.Terms Price(PlusContracts.Terms ordinary, int value)
        {
            var terms = ordinary.Copy();
            var sum = terms.Clause.Amount;
            var less = !PlusClauses.IsOn ? ordinary.Clause.Less : Aim switch
            {
                < 0 when sum <= 0 || sum > ClauseLimit * value => -PlusNumbers.NoClauseMore,
                > 0 => 0d,
                _ => LessForClause(sum, value, false)
            };
            terms.Clause = new(sum, less);
            if (Aim < 0 && terms.Promise.Place == PlusPlace.Starter || NeedsStart(terms.Promise))
                terms.Promise = terms.Promise with { Less = 0d };
            return terms;
        }
    }

    internal static Request? Asks(DataPlayer player) =>
        !PersonCharacter.Has(player.Id) ? null : new Request(AimOf(player), PersonCharacter.Trait(player.Id, PersonTrait.Roots),
            NegotiationEngine.GetMinAcceptableContractMonths(player));

    private static int AimOf(DataPlayer player) => PersonCharacter.Trait(player.Id, PersonTrait.Aim);

    internal static int StayWage(DataPlayer player, int rival, int months)
    {
        var share = Asks(player) switch
        {
            { Roots: > 0 } when months >= Long => StayLong,
            { Roots: < 0 } ask when ask.Extra(months) => StayShort,
            _ => (decimal)PlusNumbers.StayWage
        };
        return (int)Math.Min(int.MaxValue, Math.Ceiling(rival * share));
    }

    private static double Route(DataPlayer player, PlusContracts.Terms? terms, double normal)
    {
        var starts = PlusPlaces.IsOn && terms?.Promise.Place == PlusPlace.Starter;
        var low = terms != null && PlusClauses.Has(terms) && terms.Clause.Amount <= player.TransferCost * PlusNumbers.LowValue;
        var aim = AimOf(player);
        return Needed(normal, aim, low, starts && (aim == 0 || !HasReduction(terms!)),
            aim < 0 && PlusPlaces.IsOn && Mate(player, promisedOnly: true) != null, PersonCharacter.JoinCut(player));
    }

    /// <param name="friend">What a friend at your club takes off. It isn't added to the terms: the lower bar of the two counts.</param>
    private static double Needed(double normal, int aim, bool low, bool start, bool mate, double friend = 0d)
    {
        if (friend > 0d) return Math.Min(Needed(normal, aim, low, start, mate), Math.Max(normal * PlusNumbers.UnhappyFactor, Math.Round(normal - friend, 12)));
        if (aim == 0) return start && low ? normal - PlusNumbers.StarterCut : normal;
        var cut = aim > 0 ? start ? PlaceCut : 0d : (low ? TeamCut : 0d) + (mate ? TeamCut : 0d);
        return Math.Max(normal * PlusNumbers.UnhappyFactor, Math.Round(normal - cut, 12));
    }

    internal static bool HasReduction(PlusContracts.Terms terms) =>
        terms.Signing.Less > 0 || terms.Title.Less > 0 || terms.Promise.Less > 0;

    // Where only a full wage will bring a star, offering a start waives the usual discount.
    private static bool FullStart(DataPlayer player) =>
        PlusStars.IsAsked(player, TypeContract.FULLTIME) && !PlayerPersonalWillingnessCalculator.IsFreeAgent(player)
        && Standing(player) is { } star && star.Share < star.Bar
        && star.Share >= Needed(star.Normal, 1, false, true, false);

    private static DataPlayer? Mate(DataPlayer player, bool promisedOnly)
    {
        var starters = PlusContracts.InUse().Where(e => e.Terms.Promise.Place == PlusPlace.Starter)
            .Select(e => e.Person.Id).ToHashSet();
        if (promisedOnly && starters.Count == 0) return null;
        var leaving = SkipDeals.Agreed(GlobalValues.DataTeam, player).Going;
        var squad = GlobalValues.DataTeam.GetAllPlayers().Snapshot()
            .Where(p => p.Id != player.Id && !leaving.Contains(p.Id) && (!promisedOnly || starters.Contains(p.Id)))
            .OrderByDescending(p => starters.Contains(p.Id)).ThenByDescending(p => p.Rating).ToList();
        var known = Together(player.Id, squad);
        return squad.FirstOrDefault(p => known.Contains(p.Id));
    }

    private static readonly Dictionary<(string, string), bool> Pairs = new();
    private static long _day;
    internal static void ClearMaps() { lock (Pairs) Pairs.Clear(); }

    // Check all the candidates in one pass. Only open maps for a dated line-up they shared.
    private static HashSet<string> Together(string id, List<DataPlayer> squad)
    {
        var day = GlobalValues.CurrentDate.Date.Ticks;
        var known = new HashSet<string>();
        var needed = new Dictionary<string, int>();
        lock (Pairs)
        {
            if (day != _day) { Pairs.Clear(); _day = day; }
            foreach (var player in squad)
            {
                var other = player.Id;
                if (!Pairs.TryGetValue((id, other), out var met)) needed[other] = SharedMaps;
                else if (met) known.Add(other);
            }
        }
        if (needed.Count == 0 || DataStandings.Ledger?.Matches is not { } matches) return known;
        var seen = new HashSet<string>();
        foreach (var row in matches.Snapshot().AsEnumerable().Reverse())
        {
            if (row.Date.Ticks <= 0 || row.Date.Date.Ticks > day || string.IsNullOrEmpty(row.MatchId)) continue;
            var side = row.WinnerLineup?.Contains(id) == true ? row.WinnerLineup : row.LoserLineup;
            if (side == null || !side.Contains(id) || !seen.Add(row.MatchId)) continue;
            var both = side.Snapshot().Where(other => needed.GetValueOrDefault(other) > 0).Distinct().ToList();
            if (both.Count == 0 || MatchStorage.Get(row.MatchId) is not { IsMatchOver: true } match || match.Type == TypeMatch.TRAINING) continue;
            foreach (var map in match.MapStats.Snapshot())
            {
                if (map?._playerStats is not { } stats || !stats.ContainsKey(id)) continue;
                foreach (var other in both)
                    if (stats.ContainsKey(other) && --needed[other] == 0) known.Add(other);
            }
            if (needed.Values.All(n => n <= 0)) break;
        }
        lock (Pairs)
            if (day == _day)
                foreach (var other in needed.Keys) Pairs[(id, other)] = known.Contains(other);
        return known;
    }
}
