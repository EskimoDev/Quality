using System;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace QualityLib;

public enum MatchOutcome { Normal, Win, Lose }

/// <summary>Decides matches before they are played.</summary>
public static class Matches
{
    /// <summary>
    /// Return Win or Lose to fix a team's results, or Normal to leave them alone. Covers matches that are skipped, played in the
    /// background or watched. When both teams have a fixed result, the first team's counts. A team that can't field five players still forfeits.
    /// </summary>
    public static event Func<DataTeam, MatchOutcome>? Outcome;

    /// <summary>True if the first team must win, false if the second must, null if the match is open.</summary>
    internal static bool? FirstTeamWins(string? first, string? second)
    {
        if (Outcome == null) return null;
        var outcome = For(first);
        if (outcome != MatchOutcome.Normal) return outcome == MatchOutcome.Win;
        outcome = For(second);
        return outcome == MatchOutcome.Normal ? null : outcome == MatchOutcome.Lose;
    }

    private static MatchOutcome For(string? id)
    {
        var team = string.IsNullOrEmpty(id) ? null : DataTeams.Get(id);
        return team == null ? MatchOutcome.Normal : Ask.First(Outcome, ask => ask(team), MatchOutcome.Normal);
    }
}

/// <summary>Every match that isn't watched to the end is rolled from this plan: one chance per map.</summary>
[HarmonyPatch(typeof(MatchOddsCalculator), nameof(MatchOddsCalculator.BuildPlan), typeof(DataMatch), typeof(Il2CppSystem.Collections.Generic.IReadOnlyList<MapType>))]
internal static class MatchPlanPatch
{
    private static void Postfix(SeriesPlan? __result)
    {
        if (__result == null) return;
        try
        {
            if (Matches.FirstTeamWins(__result.Team1Id, __result.Team2Id) is not { } wins) return;
            var chance = wins ? 1f : 0f;
            var maps = __result.Team1MapChances?.TryCast<Il2CppStructArray<float>>();
            if (maps == null) { Plugin.Logger.LogError("Could not fix a match result: the map chances have changed type."); return; }
            for (var i = 0; i < maps.Length; i++) maps[i] = chance;
            __result._Team1SeriesChance_k__BackingField = chance;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not fix a match result: {e}"); }
    }
}

/// <summary>In a watched match every bullet, grenade and bomb blast comes through here. The side that must lose does no damage to the other.</summary>
[HarmonyPatch(typeof(SimManager), nameof(SimManager.PerformShooting))]
internal static class LiveShotPatch
{
    internal static bool Missing { get; private set; }

    private static bool Prefix(SimPlayer who, SimPlayer target, string specialWeaponId)
    {
        Missing = false;
        try
        {
            if (who == null || target == null) return true;
            string shooter = who.team.teamData.id, victim = target.team.teamData.id;
            if (shooter == victim || Matches.FirstTeamWins(shooter, victim) != false) return true;
            if (!string.IsNullOrEmpty(specialWeaponId)) return false; // Grenades and the bomb always hit, so skip their damage.
            Missing = true; // Bullets are still fired and seen. They only miss.
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not fix a watched match: {e}"); }
        return true;
    }

    private static void Finalizer() => Missing = false;
}

[HarmonyPatch(typeof(SimManager), nameof(SimManager.GetRandomFloat))]
internal static class LiveAimPatch
{
    // A shot misses when this roll is above its chance to hit.
    private static void Postfix(ref float __result)
    {
        if (LiveShotPatch.Missing) __result = 2f;
    }
}
