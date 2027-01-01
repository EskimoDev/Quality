using System;
using System.Collections.Generic;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class ClubMoveSponsorTests
{
    internal static void Register() =>
        Tests.BuiltIn("clubs move sponsor goals", PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(Goals), fresh: true);

    private static IEnumerable<Wait> Goals()
    {
        var home = GlobalValues.DataTeam;
        var target = ClubMoveTests.Free();
        var oldGoal = AddGoal(home);
        var newGoal = AddGoal(target);
        home.InitSponsors();

        // Without a move only the current club's sponsor should see the money.
        DataFinances.TransferBudget = 100_000;
        DataFinances.OnChangeBudget?.Invoke();
        Same(100_000, oldGoal.Current, "old sponsor before moving");
        Same(0, newGoal.Current, "computer sponsor before moving");

        ClubMoveTests.Move(target);
        Same(DataFinances.TransferBudget, newGoal.Current, "new sponsor on arrival");
        DataFinances.TransferBudget = 200_000;
        DataFinances.OnChangeBudget?.Invoke();
        Same(200_000, newGoal.Current, "new sponsor after moving");
        Same(100_000, oldGoal.Current, "old sponsor after moving");
        yield break;
    }

    private static BudgetGoalQuest AddGoal(DataTeam team)
    {
        var quest = new BudgetGoalQuest(BudgetType.TRANSFER, int.MaxValue);
        var sponsor = new DataSponsor { Id = $"quality-club-{Guid.NewGuid():N}", Name = "Test sponsor", Nick = "Test sponsor" };
        sponsor.SponsorQuests.Add(new SponsorQuest(quest, new MoneyReward(1000, BudgetType.OPERATIONAL)));
        DataSponsors.Add(sponsor);
        team.AddSponsor(sponsor.Id);
        return quest;
    }
}
