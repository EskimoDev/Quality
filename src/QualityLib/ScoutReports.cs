using System;
using System.Linq;
using HarmonyLib;
using GamePlayers = Il2CppSystem.Collections.Generic.List<DataPlayer>;

namespace QualityLib;

/// <summary>The email with recommended players that the club's scout sends every 14 days. Scout tips in Talk come from elsewhere.</summary>
public static class ScoutReports
{
    /// <summary>
    /// Return true to leave a player out of the report. Only players the game could have picked by itself are asked about. If nobody is left,
    /// the game's own list is used and the email says so.
    /// </summary>
    public static event Func<DataPlayer, bool>? LeftOut
    {
        add { Plugin.Need(Mark("what the scout reports on"), typeof(ScoutCandidatesPatch), typeof(ScoutEmailPatch)); _leftOut += value; }
        remove => _leftOut -= value;
    }
    private static Func<DataPlayer, bool>? _leftOut;

    // The game writes the email straight after it has collected the players.
    private static bool _nobodyFits;

    internal static GamePlayers Narrow(GamePlayers candidates)
    {
        _nobodyFits = false;
        if (_leftOut == null || candidates.Count == 0) return candidates;
        var left = candidates.Snapshot().Where(p => !Ask.Any(_leftOut, p)).ToList();
        _nobodyFits = left.Count == 0;
        if (left.Count == 0 || left.Count == candidates.Count) return candidates;
        var narrowed = new GamePlayers();
        foreach (var player in left) narrowed.Add(player);
        return narrowed;
    }

    internal static void SayIfNobodyFits()
    {
        if (!_nobodyFits) return;
        _nobodyFits = false;
        var email = DataEmails.Emails.Snapshot().FindLast(e => e?.Content?.TryCast<ScoutRecomendationContent>() != null);
        if (email != null) email.BodyBeforeContent = $"{email.BodyBeforeContent?.TrimEnd()}\n\n{T("Nobody I can recommend fits what you asked for, so this is my usual list.")}\n";
    }
}

/// <summary>The game picks at random from this list, as many players as the scout's level allows.</summary>
[HarmonyPatch(typeof(ScoutEventEngine), nameof(ScoutEventEngine.CollectReportCandidates))]
internal static class ScoutCandidatesPatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(ref GamePlayers __result)
    {
        try { __result = ScoutReports.Narrow(__result); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not narrow down the scout's report: {e}"); }
    }
}

[HarmonyPatch(typeof(ScoutEventEngine), nameof(ScoutEventEngine.SendScoutReportEmail))]
internal static class ScoutEmailPatch
{
    private static void Postfix()
    {
        try { ScoutReports.SayIfNobodyFits(); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not add a line to the scout's report: {e}"); }
    }
}
