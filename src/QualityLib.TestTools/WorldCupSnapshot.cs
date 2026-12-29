using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Take both readings in one frame, with no intervening club day or save.</summary>
internal static class WorldCupSnapshot
{
    internal static Dictionary<string, string> Take()
    {
        var result = new Dictionary<string, string>();
        var players = DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot();
        var clubs = DataTeams.List.Cast<Il2CppSystem.Collections.Generic.List<DataTeam>>().Snapshot();
        result["players"] = string.Join("\n", players.Select(p =>
            $"{p.Id}/{p.TeamId}/{p.Rating:R}/{p.Form}/{p.LastMatchDate.Ticks}/{p.IsIGL}/{p.MentalStatus?.CurrentStatus}/{p.PhysicalStatus?.CurrentStatus}/{p.Contract?.EndDate.Ticks}/{p.CareerEarnings}"));
        result["clubs"] = string.Join("\n", clubs.Select(t =>
            $"{t.Id}/{t.ERS}/{t.PrevRank}/{t.TransferBudget}/{t.WageBudget}/{t.MarketingBudget}/{t.OperationalBudget}/" +
            string.Join(",", t.MainSquad.Snapshot()) + "/" + string.Join(",", t.FullSquad.Snapshot()) + "/" +
            string.Join(",", GlobalValues.MapPool.Select(m => t.MapTraining?.ContainsKey(m) == true ? t.MapTraining[m].ToString("R") : "-"))));
        result["stats"] = Stats(PlayerStatsDatabase.List.Cast<Il2CppSystem.Collections.Generic.List<EntityStats>>().Snapshot()) +
            Stats(TeamStatsDatabase.List.Cast<Il2CppSystem.Collections.Generic.List<EntityStats>>().Snapshot());
        result["standings"] = $"{DataStandings.Ledger?.Matches?.Count}/{DataStandings.Ledger?.Events?.Count}";
        result["finances"] = Money(DataFinances.Club) + "/" + Money(DataFinances.Academy);
        result["matches"] = $"{GlobalValues.TeamId}/{GlobalValues.CurrentMatch?.Id}/" + string.Join(",", GlobalValues.TodayMatches.Snapshot().Select(m => m.Id));
        foreach (var year in new[] { 2027, 2028, GlobalValues.CurrentDate.Year })
        {
            var first = new Il2CppSystem.DateTime(new DateTime(year, 1, 1).Ticks);
            var last = new Il2CppSystem.DateTime(new DateTime(year + 1, 1, 1).Ticks - 1);
            result[$"storage {year}"] = $"{MatchStorage.CountByDateRange(first, last, null)}/{MapStatsStorage.CountByDateRange(first, last, null)}/{DataTournaments.CountByDateRange(first, last, null)}";
        }
        var records = StrategyPersistance.Instance?._strategyManager?.usageStats?.records;
        result["tactics"] = records == null ? "" : string.Join("\n", records.Snapshot().Select(r => $"{r.matchId}/{r.roundNo}/{r.tacticId}/{r.won}/{r.playedAtTicks}"));
        result["dice"] = $"{MatchAIGenerator._rng?.Pointer}/{MyRandom.rnd?.Pointer}/{MyRandom._side?.Pointer}/{MyRandom.IsSeeded}";
        return result;
    }

    private static string Money(BudgetLedger? ledger) =>
        $"{ledger?.OperationalBudget}/{ledger?.WageBudget}/{ledger?.TransferBudget}/{ledger?.MarketingBudget}/{ledger?.UnlocatedBudget}/{ledger?.Transactions?.Count}";

    private static string Stats(IEnumerable<EntityStats> all)
    {
        var text = new StringBuilder();
        foreach (var row in all)
        {
            var s = row.OverAll;
            text.AppendLine($"{row.Id}/{row.TournamentMVPCount}/{row._careerHonours?.Count}/{row._tournamentHistory?.Count}/" +
                $"{s?._matchHistory?.Count}/{s?.MapPlayed}/{s?.RoundsPlayed}/{s?.Kills}/{s?.Deaths}/{s?.Assists}/{s?.Damage}");
        }
        return text.ToString();
    }

    internal static void CheckAgainst(Dictionary<string, string> before)
    {
        foreach (var (key, value) in Take()) Check(before[key] == value, $"The World Cup changed {key}.");
    }
}
