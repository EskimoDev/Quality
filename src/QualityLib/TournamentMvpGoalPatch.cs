using System;
using System.Linq;
using System.Threading;
using HarmonyLib;

namespace QualityLib;

[HarmonyPatch(typeof(TournamentMVPQuest), nameof(TournamentMVPQuest.OnStatsUpdated))]
internal static class TournamentMvpGoalPatch
{
    internal static bool Enabled { get; set; } = true; // The test tools also run the game's callback with the fix off.
    private static int _warned;

    private static void Prefix(TournamentMVPQuest __instance, int place, out int? __state)
    {
        __state = null;
        try
        {
            if (Enabled && place == 1 && GameEvents.IsCareerOpen && !__instance.IsCompleted)
                __state = __instance.Current;
        }
        catch (Exception e) { Warn(e.Message); }
    }

    private static void Postfix(TournamentMVPQuest __instance, string tournamentId, bool __runOriginal, int? __state)
    {
        if (!__runOriginal || __state is not { } before) return;
        try
        {
            if (__instance.Current != before) return;
            var club = GlobalValues.DataTeam;
            var stats = __instance._entityStats;
            if (club == null || stats == null || string.IsNullOrEmpty(club.Id) || string.IsNullOrEmpty(stats.Id))
            { Warn("The club or its placement stats are missing."); return; }
            if (stats.Id != club.Id || club.IsAcademy) return;

            var tournament = string.IsNullOrEmpty(tournamentId) ? null : DataTournaments.Get(tournamentId);
            if (tournament == null) { Warn("The tournament is missing."); return; }
            if (tournament.State != TournamentState.Finished || string.IsNullOrEmpty(tournament.MVPId)) return;
            var mvp = tournament.MVPId;
            if (club.MainSquad == null || club.FullSquad == null)
            { Warn("The club's squad lists are missing."); return; }
            if (club.MainSquad.Contains(mvp) || !club.FullSquad.Contains(mvp)) return;

            var history = stats._tournamentHistory;
            if (history == null || history.Count == 0 || history[history.Count - 1] != tournamentId)
            { Warn("The club's new placement is missing."); return; }
            if (history.IndexOf(tournamentId) != history.Count - 1) return; // SetPlace appends before it raises the event.

            if (tournament.PlayersStats == null || !tournament.PlayersStats.TryGetValue(mvp, out var award)
                || award == null || string.IsNullOrEmpty(award.TeamId) || __instance._conditions == null)
            { Warn("The MVP's tournament record or the goal's conditions are missing."); return; }
            if (award.TeamId != club.Id || !__instance.Check(tournament)) return;

            var goal = club.GetSponsors().Snapshot().SelectMany(s => (s?.SponsorQuests).Snapshot())
                .FirstOrDefault(g => g?.Quest?.Pointer == __instance.Pointer);
            if (goal == null) { Warn("The sponsor goal is missing."); return; }
            if (!goal.IsCompleted && !goal.IsClaimed) __instance.Current = before + 1;
        }
        catch (Exception e) { Warn(e.Message); }
    }

    private static void Warn(string reason)
    {
        if (Interlocked.Exchange(ref _warned, 1) == 0) Plugin.Logger.LogWarning($"Could not count a tournament MVP for a sponsor goal. {reason}");
    }
}
