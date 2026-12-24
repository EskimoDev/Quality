using System;
using System.Collections.Generic;
using System.Linq;
using Conditions.Tournament;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class TournamentMvpGoalTests
{
    private const string Mod = QualityLib.Plugin.Id;
    private const TournamentType Fits = TournamentType.T2;

    internal static void Register()
    {
        Tests.BuiltIn("native: mvp goal counts a starter once", Mod, Starter, fresh: true);
        Tests.BuiltIn("native: mvp goal counts a benched player once and pays the reward", Mod, () => Bench(true), fresh: true);
        Tests.BuiltIn("native: mvp goal gives no bench credit with the fix off", Mod, () => Bench(false), fresh: true);
        Tests.BuiltIn("native: mvp goal ignores a rival MVP and a tournament outside the goal", Mod, OutsideGoal, fresh: true);
    }

    private static IEnumerable<Wait> Starter() => WithGoal((stats, goal, mvp, changes) =>
    {
        Place(stats, mvp, stats.Id, Fits);
        Same(1, changes(), "progress notifications for the starter");
        Check(!goal.IsCompleted, "one MVP completed a goal that needs two");
    });

    private static IEnumerable<Wait> Bench(bool enabled) => WithGoal((stats, goal, mvp, changes) =>
    {
        Place(stats, mvp, stats.Id, Fits, replay: true);
        Same(enabled ? 1 : 0, changes(), "progress notifications for a benched MVP, including a repeat placement");
        Check(!goal.IsCompleted, "one MVP completed a goal that needs two");
        if (!enabled) return;

        var budget = Situation.Budget(BudgetType.OPERATIONAL);
        var reward = goal.Reward.Cast<MoneyReward>().GetFinalAmount();
        Check(reward > 0, "the test reward has no value");
        goal.ClaimReward();
        Check(!goal.IsClaimed, "the game paid an unfinished goal");

        Place(stats, mvp, stats.Id, Fits);
        Same(2, changes(), "progress notifications after a second tournament");
        Check(goal.IsCompleted && !goal.IsClaimed, "the game did not make the completed reward claimable");
        goal.ClaimReward();
        Check(goal.IsClaimed, "the game did not mark the reward as claimed");
        Place(stats, mvp, stats.Id, Fits);
        goal.ClaimReward();
        Same(2, changes(), "progress notifications after claiming");
        Same(budget + reward, Situation.Budget(BudgetType.OPERATIONAL), "operating budget after claiming twice");
    }, bench: true, enabled: enabled);

    private static IEnumerable<Wait> OutsideGoal() => WithGoal((stats, goal, mvp, changes) =>
    {
        var rival = Experiments.Players().First();
        Place(stats, rival.Id, rival.TeamId, Fits, place: 2);
        Same(0, changes(), "progress notifications for a rival MVP");

        Place(stats, mvp, stats.Id, TournamentType.T3);
        Same(0, changes(), "progress notifications for the wrong tournament tier");
        Check(!goal.IsCompleted, "an ineligible MVP completed the sponsor goal");
    }, bench: true);

    private static void Place(EntityStats stats, string mvp, string mvpTeam, TournamentType tier, int place = 1, bool replay = false)
    {
        var tournament = new DataTournament
        {
            Id = $"quality-mvp-{Guid.NewGuid():N}", Name = "Test MVP tournament", DateEnd = GlobalValues.CurrentDate,
            State = TournamentState.Finished, Tier = tier, MVPId = mvp,
        };
        tournament.PlayersStats.Add(mvp, new TournamentStats(tournament.Id, mvpTeam));
        DataTournaments.Add(tournament);
        try
        {
            stats.SetPlace(tournament.Id, place);
            if (replay) stats.SetPlace(tournament.Id, place);
        }
        finally { DataTournaments.Remove(tournament.Id); }
    }

    private static IEnumerable<Wait> WithGoal(Action<EntityStats, SponsorQuest, string, Func<int>> run, bool bench = false, bool enabled = true)
    {
        var club = GlobalValues.DataTeam;
        var starters = club.MainSquad;
        Check(starters.Count > 0, "the test club has no starters");
        var mvp = starters[0];
        Check(club.FullSquad.Contains(mvp), "the starter is missing from the first-team roster");
        var conditions = new Il2CppSystem.Collections.Generic.List<TournamentCondition>();
        conditions.Add(new TournamentTier { Tier = Fits });
        var quest = new TournamentMVPQuest(conditions, 2);
        var goal = new SponsorQuest(quest, new MoneyReward(1000, BudgetType.OPERATIONAL));
        var sponsor = new DataSponsor { Id = $"quality-mvp-{Guid.NewGuid():N}", Name = "Test sponsor", Nick = "Test sponsor", Status = SponsorStatus.ContractSigned };
        sponsor.SponsorQuests.Add(goal);
        var changes = 0;
        quest.OnValueChanged = (Il2CppSystem.Action)(Action)(() => changes++);

        // Use the game's subscription and placement event without changing the real results or other goals.
        var byTeam = TeamStatsDatabase.Instance._dataDict;
        var hadStats = byTeam.TryGetValue(club.Id, out var original);
        var stats = new EntityStats(club.Id);
        var wasEnabled = TournamentMvpGoalPatch.Enabled;
        var budget = DataFinances.OperationalBudget;
        var transactions = DataFinances.Transactions.Count;
        var movedToBench = false;
        try
        {
            DataSponsors.Add(sponsor);
            club.SponsorList.Add(sponsor.Id);
            byTeam[club.Id] = stats;
            TournamentMvpGoalPatch.Enabled = enabled;
            goal.Initialize();
            if (bench)
            {
                starters.RemoveAt(0);
                movedToBench = true;
                Check(!starters.Contains(mvp), "the MVP is still in the starting five");
            }
            run(stats, goal, mvp, () => changes);
        }
        finally
        {
            goal.Dispose();
            quest.OnValueChanged = null;
            if (movedToBench) starters.Insert(0, mvp);
            if (hadStats) byTeam[club.Id] = original;
            else byTeam.Remove(club.Id);
            club.SponsorList.Remove(sponsor.Id);
            DataSponsors.Remove(sponsor.Id);
            TournamentMvpGoalPatch.Enabled = wasEnabled;
            DataFinances.OperationalBudget = budget;
            while (DataFinances.Transactions.Count > transactions) DataFinances.Transactions.RemoveAt(DataFinances.Transactions.Count - 1);
        }
        yield break;
    }
}
