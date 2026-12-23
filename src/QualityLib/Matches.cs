using System;
using System.Linq;
using HarmonyLib;

namespace QualityLib;

public enum MatchOutcome { Normal, Win, Lose }

/// <summary>Decides matches before they are played.</summary>
public static class Matches
{
    /// <summary>
    /// Return Win or Lose to fix a team's results, or Normal to leave them alone. Covers matches that are skipped, played in the
    /// background or watched. When both teams have a fixed result, the first team's counts. A team that can't field five players still forfeits.
    /// </summary>
    public static event Func<DataTeam, MatchOutcome>? Outcome
    {
        add { Plugin.Need(Mark("match results"), typeof(MatchResultPatch), typeof(LiveShotPatch), typeof(LiveAimPatch)); _outcome += value; }
        remove => _outcome -= value;
    }
    private static Func<DataTeam, MatchOutcome>? _outcome;

    /// <summary>
    /// True if <see cref="Outcome"/> decides this match, or another mod has changed how the game works out the odds. The game's own numbers
    /// then don't explain the result. It doesn't say who wins.
    /// </summary>
    public static bool OddsAreChanged(DataMatch match) =>
        FirstTeamWins(match.Team1Id, match.Team2Id) != null || AccessTools.GetDeclaredMethods(typeof(MatchOddsCalculator)).Any(Hooks.IsChangedByOthers);

    /// <summary>
    /// True if <see cref="OddsAreChanged"/>, or another mod has changed a function that makes or records a result. It can't tell whether that
    /// mod really changes the result. Also true for a mod that only listens there, so use <see cref="GameEvents.MatchFinished"/> for that.
    /// </summary>
    public static bool ResultIsChanged(DataMatch match) =>
        OddsAreChanged(match)
        || AccessTools.GetDeclaredMethods(typeof(MatchesEngine)).Where(m => m.Name is nameof(MatchesEngine.ResolveSeries) or nameof(MatchesEngine.ForceSeries)
            or nameof(MatchesEngine.GenerateSeriesMaps) or nameof(MatchesEngine.FastSimulation) or nameof(MatchesEngine.EndMatch) or nameof(MatchesEngine.CloseWatchedMatch)).Any(Hooks.IsChangedByOthers)
        || AccessTools.GetDeclaredMethods(typeof(SimManager)).Where(m => m.Name is nameof(SimManager.PerformShooting) or nameof(SimManager.GetRandomFloat)).Any(Hooks.IsChangedByOthers);

    /// <summary>True if the first team must win, false if the second must, null if the match is open.</summary>
    internal static bool? FirstTeamWins(string? first, string? second)
    {
        if (_outcome == null) return null;
        var outcome = For(first);
        if (outcome != MatchOutcome.Normal) return outcome == MatchOutcome.Win;
        outcome = For(second);
        return outcome == MatchOutcome.Normal ? null : outcome == MatchOutcome.Lose;
    }

    /// <summary>The same for a watched match, asked from one team's side. Both sides get the same answer, also if both should win.</summary>
    internal static bool? Wins(string team, string rival)
    {
        var first = GlobalValues.CurrentMatch?.Team1Id;
        if (first != team && first != rival) first = string.CompareOrdinal(team, rival) < 0 ? team : rival;
        return FirstTeamWins(first, first == team ? rival : team) is { } wins ? wins == (first == team) : null;
    }

    private static MatchOutcome For(string? id)
    {
        var team = string.IsNullOrEmpty(id) ? null : DataTeams.Get(id);
        return team == null ? MatchOutcome.Normal : Ask.First(_outcome, ask => ask(team), MatchOutcome.Normal);
    }
}

/// <summary>
/// Every match that isn't watched to the end passes through here once, when its result is turned into maps and rounds. The functions that
/// work out the odds would be the obvious place, but other mods replace those.
/// </summary>
[HarmonyPatch(typeof(MatchesEngine), nameof(MatchesEngine.GenerateSeriesMaps))]
internal static class MatchResultPatch
{
    private static void Prefix(DataMatch? match, SeriesResult? series, int startMapIndex)
    {
        try
        {
            if (match == null || series?.MapWinnersTeamOne is not { } maps || Matches.FirstTeamWins(match.Team1Id, match.Team2Id) is not { } wins) return;
            if (series.Team1Score > series.Team2Score == wins) return;

            // Maps that were watched stay as they were. The team that must win takes all the others.
            var needed = Math.Max(series.Team1Score, series.Team2Score);
            var (first, second) = (0, 0);
            var played = Math.Min(startMapIndex, maps.Count);
            for (var i = 0; i < played; i++) { if (maps[i]) first++; else second++; }
            if ((wins ? second : first) >= needed) return;
            while (maps.Count > played) maps.RemoveAt(maps.Count - 1);
            for (; (wins ? first : second) < needed; maps.Add(wins)) { if (wins) first++; else second++; }
            (series.Team1Score, series.Team2Score) = (first, second);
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
            if (shooter == victim || Matches.Wins(shooter, victim) != false) return true;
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
