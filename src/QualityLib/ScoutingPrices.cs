using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Unity.IL2CPP.Hook;
using HarmonyLib;

namespace QualityLib;

/// <summary>
/// For every price on the Scouting page the game ranks the player's whole team and works out the market value twice. This ranks each team
/// once, and keeps the value for the second time. It only remembers while the page fills its list, which is one call in one frame, so nothing
/// a price depends on can change in between. Prices anywhere else, such as in a deal, never use it.
/// Hooked natively like <see cref="PlayerPower"/>, because the market asks for the same things all day.
/// </summary>
internal static class ScoutingPrices
{
    private static readonly string Part = Mark("faster Scouting");

    private delegate int Price(IntPtr page, IntPtr player, IntPtr method);
    private delegate int Cost(IntPtr player, IntPtr method);
    private delegate int Rank(IntPtr player, IntPtr team, IntPtr method);

    private static Price _price = null!;
    private static Cost _cost = null!;
    private static Rank _rank = null!;
    private static MethodBase? _ranking;
    private static readonly List<INativeDetour> Detours = new(); // Kept, or the hooks would be cleaned up.
    private static bool _tried;

    private static bool _remember;
    [ThreadStatic] private static bool _pricing; // Only the thread that works out a price for the page. The market has its own.
    private static readonly Dictionary<IntPtr, Dictionary<IntPtr, int>> Ranks = new(); // By team, then player.
    private static readonly Dictionary<(IntPtr Player, int Role), float> Ratings = new();
    private static (IntPtr Player, int Cost) _last;

    /// <summary>For tests: how many times a remembered rank was used.</summary>
    internal static int Kept;

    internal static void Attach()
    {
        if (_tried) return;
        _tried = true;
        Plugin.Need(Part, typeof(ScoutingPassPatch));
        if (!Plugin.IsAttached(typeof(ScoutingPassPatch))) return;
        try
        {
            var price = AccessTools.DeclaredMethod(typeof(PlayerScouting), nameof(PlayerScouting.GetDisplayPriceCached));
            var cost = AccessTools.DeclaredPropertyGetter(typeof(DataPlayer), nameof(DataPlayer.TransferCost));
            var rank = AccessTools.DeclaredMethod(typeof(SellingTeamWillingnessCalculator), nameof(SellingTeamWillingnessCalculator.GetPlayerRankOnTeam));
            var all = new MethodBase[] { price, cost, rank };
            if (all.Any(m => m == null || Hooks.Address(m) == IntPtr.Zero)) throw new MissingMethodException("a price function wasn't found");
            if (all.FirstOrDefault(m => Hooks.IsTaken(m, nameof(ScoutingPrices))) is { } taken) { GameCheck.TakenOver(Part, $"another mod has replaced {Hooks.NameOf(taken)}"); return; }
            _ranking = rank;
            // The page's own function goes last, because the other two do nothing without it.
            Detours.Add(INativeDetour.CreateAndApply<Cost>(Hooks.Address(cost), GetCost, out _cost));
            Detours.Add(INativeDetour.CreateAndApply<Rank>(Hooks.Address(rank), GetRank, out _rank));
            Detours.Add(INativeDetour.CreateAndApply<Price>(Hooks.Address(price), GetPrice, out _price));
        }
        catch (Exception e) { GameCheck.Broke(Part, $"{nameof(ScoutingPrices)}: {e.Message}"); Plugin.Logger.LogError($"{nameof(ScoutingPrices)} could not be attached: {e}"); }
    }

    /// <summary>The page is about to fill its list, and has just emptied its own prices.</summary>
    internal static void Begin()
    {
        _remember = false;
        Ranks.Clear();
        Ratings.Clear();
        try
        {
            // While a day passes, another thread can change players. A mod that changes the ranking has to be asked every time.
            _remember = Speed.FasterScouting && _ranking != null && CalendarController.Instance is { IsDayInProgress: false } && Harmony.GetPatchInfo(_ranking) == null;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not prepare the prices in Scouting: {e}"); }
    }

    /// <summary>Works out the prices of all these players in one go, for a page of a mod. Each keeps its own.</summary>
    internal static void Prepare(IEnumerable<FoundPlayer> players)
    {
        Begin();
        try
        {
            foreach (var player in players) _ = _remember ? Remembering(() => player.Price ?? 0) : player.Price;
        }
        finally { _remember = false; }
    }

    private static int GetPrice(IntPtr page, IntPtr player, IntPtr method) =>
        _remember ? Remembering(() => _price(page, player, method)) : _price(page, player, method);

    private static int Remembering(Func<int> price)
    {
        var before = PlayerPower.Use(Ratings);
        _last = default;
        _pricing = true;
        try { return price(); }
        finally
        {
            _pricing = false;
            PlayerPower.Use(before);
        }
    }

    private static int GetCost(IntPtr player, IntPtr method)
    {
        if (!_pricing) return _cost(player, method);
        if (_last.Player == player) return Speed.Checking ? PlayerPower.Check(_last.Cost, _cost(player, method)) : _last.Cost;
        var cost = _cost(player, method);
        _last = (player, cost);
        return cost;
    }

    private static int GetRank(IntPtr player, IntPtr team, IntPtr method)
    {
        if (!_pricing || !_remember || !Find(player, team, out var rank)) return _rank(player, team, method);
        return Speed.Checking ? PlayerPower.Check(rank, _rank(player, team, method)) : rank;
    }

    private static bool Find(IntPtr player, IntPtr team, out int rank)
    {
        rank = 0;
        if (team == IntPtr.Zero) return false;
        try
        {
            if (!Ranks.TryGetValue(team, out var ranks)) Ranks[team] = ranks = RankAll(new DataTeam(team));
            if (!ranks.TryGetValue(player, out rank)) return false;
            Kept++;
            return true;
        }
        catch (Exception e)
        {
            _remember = false;
            Plugin.Logger.LogError($"Could not rank a team for Scouting: {e}");
            return false;
        }
    }

    /// <summary>As GetPlayerRankOnTeam does it: the club with its academy, best rating first, and equal ratings in the order of the list.</summary>
    private static Dictionary<IntPtr, int> RankAll(DataTeam team)
    {
        var players = DataTeam.ResolveOwningClub(team) is { } club ? club.GetAllPlayersAndAcademy() : team.GetAllPlayers();
        var (ranks, places) = (new Dictionary<IntPtr, int>(), new Dictionary<string, int>());
        var place = 0;
        foreach (var player in players.Snapshot().OrderByDescending(p => p.Rating))
        {
            place++;
            // The game looks for the first one with the same id.
            places.TryAdd(player.Id, place);
            ranks[player.Pointer] = places[player.Id];
        }
        return ranks;
    }
}

[HarmonyPatch(typeof(PlayerScouting), nameof(PlayerScouting.BeginPass))]
internal static class ScoutingPassPatch
{
    private static void Prefix() => ScoutingPrices.Begin();
}
