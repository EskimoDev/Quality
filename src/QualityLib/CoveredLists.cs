using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace QualityLib;

/// <summary>
/// The game fills and sorts its own lists of all players and teams each time Statistics opens. While a mod's page covers them that is left out,
/// and made up for when the game's own page comes back.
/// </summary>
internal static class CoveredLists
{
    // The game fills its lists on another thread, so that one only reads and writes these.
    private static volatile bool _covered, _missing;
    private static bool _asked; // Whether the game is about to fill them.

    /// <summary>Whether a mod's page is over the lists, or will be when Statistics opens.</summary>
    internal static bool Covered { set => _covered = value && Plugin.IsAttached(typeof(CoveredListsPatch)); }

    /// <param name="isOpen">Whether the Statistics page is on screen.</param>
    internal static void Tick(bool isOpen)
    {
        // Opening the page fills them anyway, so there is only something to do if it is open already.
        if (_covered || !isOpen) { _asked = !_covered; return; }
        if (!_missing || _asked) return;
        _asked = true;
        if (MainWindows._instance._statistic.TryCast<StatisticWindow>() is not { } page) return;
        // Each fills its list and shows it on a later frame.
        page._teams.Init();
        page._playersStats.Init();
    }

    /// <returns>Whether the game may fill a list now.</returns>
    internal static bool MayFill()
    {
        _missing = _covered;
        return !_covered;
    }

    /// <returns>Whether the game may sort and show a list now. Not before it is filled, as the game picks the first one on its first visit.</returns>
    internal static bool MayShow()
    {
        if (_covered) _missing = true; // What it would have shown has changed.
        return !_missing;
    }
}

internal static class CoveredListsPatch
{
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods() => new[]
    {
        AccessTools.DeclaredMethod(typeof(PlayersStatsView), nameof(PlayersStatsView.FillPlayerStatContexts)),
        AccessTools.DeclaredMethod(typeof(StatisticTeams), nameof(StatisticTeams.FillTeams)),
        AccessTools.DeclaredMethod(typeof(PlayersStatsView), nameof(PlayersStatsView.Renew)),
        AccessTools.DeclaredMethod(typeof(StatisticTeams), nameof(StatisticTeams.Renew)),
    };

    private static bool Prefix(System.Reflection.MethodBase __originalMethod) =>
        __originalMethod.Name == nameof(StatisticTeams.Renew) ? CoveredLists.MayShow() : CoveredLists.MayFill();
}

/// <summary>
/// To fill its list of tournaments on a player's page, the game opens every year the player has played in, one after the other. In a long career
/// that takes three seconds for each player. While a mod's part covers the list, that is left out, and made up for when the game's own comes back.
/// </summary>
internal static class CoveredHistory
{
    private static bool _covered;
    private static string? _filling;

    internal static bool Covered { set => _covered = value && Plugin.IsAttached(typeof(CoveredHistoryPatch)); }

    /// <summary>The player whose lists were left out, or null if there is nothing to make up for.</summary>
    internal static string? Missing { get; private set; }

    /// <summary>The game is about to fill the tab for this player.</summary>
    internal static void Filling(string playerId) => (_filling, Missing) = (playerId, null);

    /// <returns>Whether the game may fill this list now. Teams have the same lists on a page of their own.</returns>
    internal static bool MayFill(Component list)
    {
        if (!_covered || list.GetComponentInParent<PlayerStatsView>(true) == null) return true;
        Missing = _filling;
        return false;
    }
}

internal static class CoveredHistoryPatch
{
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods() => new[]
    {
        AccessTools.DeclaredMethod(typeof(TournamentHistoryListView), nameof(TournamentHistoryListView.Setup)),
        AccessTools.DeclaredMethod(typeof(MatchHistoryListView), nameof(MatchHistoryListView.Setup)),
    };

    private static bool Prefix(MonoBehaviour __instance) => CoveredHistory.MayFill(__instance);
}
