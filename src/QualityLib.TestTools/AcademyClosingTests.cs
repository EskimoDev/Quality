using System;
using System.Collections.Generic;
using System.Linq;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class AcademyClosingTests
{
    internal static void Register()
    {
        Add("academy rich and club poor", cost => new(-1, new(1, cost, 2, 3, 4), 0, 10));
        Add("academy empty and club rich", cost => new(cost + 100, default, cost, 0));
        Add("both too poor", cost => new(cost - 11, new(1, 2, 0, 3, 4), 0, 0, Closes: false));
        Add("both rich", cost => new(cost + 100, new(2, cost, 3, 4, 5), 0, 14));
        Add("club covers only the shortfall", cost => new(cost - 10, new(1, 2, 0, 3, 4), cost - 10, 0));
        Add("still refuses an active deal", cost => new(0, new(1, cost, 2, 3, 4), 0, 0, Closes: false, Deal: true));
        Add("uses the game's budgets with the fix off", cost => new(cost + 100, default, 0, -cost, Enabled: false));
    }

    private sealed record Case(int ClubOperating, Budgets Academy, int ClubCharge, int Sweep, bool Closes = true, bool Enabled = true, bool Deal = false);

    private readonly record struct Budgets(int Transfer, int Wage, int Operating, int Marketing, int Unallocated)
    {
        internal int Total => Transfer + Wage + Operating + Marketing + Unallocated;

        internal static Budgets Read(BudgetLedger ledger) => new(ledger.Get(BudgetType.TRANSFER), ledger.Get(BudgetType.WAGE),
            ledger.Get(BudgetType.OPERATIONAL), ledger.Get(BudgetType.MARKETING), ledger.Get(BudgetType.UNALLOCATED));

        internal void Set(BudgetLedger ledger) => (ledger.TransferBudget, ledger.WageBudget, ledger.OperationalBudget,
            ledger.MarketingBudget, ledger.UnlocatedBudget) = (Transfer, Wage, Operating, Marketing, Unallocated);
    }

    private static void Add(string name, Func<int, Case> setup) =>
        Tests.BuiltIn("native: academy closing " + name, QualityLib.Plugin.Id, () => WithCleanCareer(setup), fresh: true);

    private static IEnumerable<Wait> WithCleanCareer(Func<int, Case> setup)
    {
        var test = new Steps(() => Close(setup));
        while (!test.Advance()) yield return Wait.Pause(0f);
        foreach (var wait in Fresh(null)) yield return wait; // Closing ends contracts and unlinks the team even without a save.
        if (test.Failure is { } failure) throw new TestFailed(failure);
    }

    private static IEnumerable<Wait> Close(Func<int, Case> setup)
    {
        var club = GlobalValues.DataTeam;
        var academy = Experiments.Academy();
        var player = academy.GetAllPlayers().Snapshot().First(p => !p.Retired && !ContractEngine.IsOnLoan(p));
        if (player.Contract is not { IsContract: true }) ComingUpTests.Hire(player);
        Same(academy.Id, player.TeamId, "the contracted player's team");
        Situation.Clear();

        var engine = FinancesEventEngine.Instance;
        var cost = engine.GetAcademyCloseCost();
        Check(cost > 11, $"the academy needs a severance bill over 11, but it is {cost}");
        var scenario = setup(cost);
        var clubFunds = DataFinances.Club;
        var academyFunds = DataFinances.Academy;
        var clubBefore = new Budgets(23, 37, scenario.ClubOperating, 41, 7);
        clubBefore.Set(clubFunds);
        scenario.Academy.Set(academyFunds);
        var academyBefore = Budgets.Read(academyFunds);
        Same(scenario.Academy, academyBefore, "academy budgets set up");
        Same(clubBefore, Budgets.Read(clubFunds), "club budgets set up");
        var transactionCount = academyFunds.Transactions.Count;

        var enabled = AcademyClosingPatch.Enabled;
        ContractOffer? deal = null;
        try
        {
            AcademyClosingPatch.Enabled = scenario.Enabled;
            if (scenario.Deal)
            {
                deal = new ContractOffer(GlobalValues.CurrentDate.AddDays(3), 24, player, club.Id, player.Contract.Salary, 0, TypeContract.FULLTIME, 0)
                    { ToAcademy = true, IsActiveNegolations = true };
                DataOffers.ContractTransfers.Add(deal);
                Check(DataOffers.HasActiveNegotiations(player), "the game doesn't count the academy player's deal as active");
            }

            var refusal = engine.CloseOwnAcademyRefusal();
            Same(clubBefore, Budgets.Read(clubFunds), "club budgets after the refusal check");
            Same(academyBefore, Budgets.Read(academyFunds), "academy budgets after the refusal check");
            Same(clubBefore.Operating, DataFinances.OperationalBudget, "operating budget read outside the refusal check");

            var closed = engine.CloseOwnAcademy();
            Same(scenario.Closes, string.IsNullOrEmpty(refusal), $"the game's refusal check ({refusal})");
            Same(scenario.Closes, closed, "the game's closing result");
            Same(!closed, club.GetAcademyTeam()?.Id == academy.Id, "whether the club kept its academy");
            Same(!closed, player.TeamId == academy.Id, "whether the player stayed at the academy");

            var clubAfter = Budgets.Read(clubFunds);
            var academyAfter = Budgets.Read(academyFunds);
            Same(clubBefore with { Operating = clubBefore.Operating - scenario.ClubCharge, Unallocated = clubBefore.Unallocated + scenario.Sweep },
                clubAfter, "all five club budgets after closing");
            Same(closed ? default : academyBefore, academyAfter, "all five academy budgets after closing");
            Same(closed ? cost : 0, clubBefore.Total + academyBefore.Total - clubAfter.Total - academyAfter.Total, "money taken from both ledgers");
            Same(clubAfter.Operating, DataFinances.OperationalBudget, "operating budget read outside the close");

            var fees = academyFunds.Transactions.Snapshot().Skip(transactionCount)
                .Where(t => t.TypeTransaction == FinanceType.CONTRACT).ToArray();
            Same(closed ? 1 : 0, fees.Length, "severance entries in the academy's books");
            if (closed) Same(-cost, fees[0].Amount, "severance booked by the game");
        }
        finally
        {
            AcademyClosingPatch.Enabled = enabled;
            if (deal != null) DataOffers.ContractTransfers.Remove(deal);
        }
        yield break;
    }
}
