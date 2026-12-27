using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>What a review of the parts together found: wages of two teams, deals that wait, and months without points.</summary>
internal static class NextVersionTests
{
    private const string Mod = "eskimodev.quality", HistoryPage = "eskimodev.quality.ers-history";

    internal static void Register()
    {
        Tests.BuiltIn("skip day: a raise leaves room for the academy's wages", Mod, RaiseWithAcademy, fresh: true);
        Tests.BuiltIn("home: coming up, a deal that waits past its date", Mod, WaitingDeal, fresh: true);
        Tests.BuiltIn("ers history: a year with months missing", Mod, MissingMonths, fresh: true);
    }

    /// <summary>On payday the game takes what the academy's purse can't pay from the club's wage budget.</summary>
    private static IEnumerable<Wait> RaiseWithAcademy()
    {
        var club = GlobalValues.DataTeam;
        var academy = Experiments.Academy();
        foreach (var hired in academy.GetAllPlayers().Snapshot()) ComingUpTests.Hire(hired);
        Situation.Clear();
        var player = club.GetAllPlayers().Snapshot().First(p => !ContractEngine.IsOnLoan(p));
        var before = player.Contract.Salary;
        var main = UserEventEngine.GetFirstTeamPayroll(club).Snapshot().Sum(p => p.Contract?.Salary ?? 0);
        var reserves = academy.GetAllMembers().Snapshot().Sum(p => p.Contract?.Salary ?? 0);
        Check(reserves > 0, "the test academy has no wages");
        var purse = DataFinances.LedgerOfUserSquad(academy);
        var (budget, own) = (DataFinances.WageBudget, purse.WageBudget);
        try
        {
            (DataFinances.WageBudget, purse.WageBudget) = (main + reserves + 499, 0);
            TalkEventEngine.Instance.CreateDialogBySubject(DialogSubject.wage_demand, player, (before + 500).ToString());
            Check(Situation.DayIsHeld(), "a raise didn't wait on Ask me");
            Same(before, player.Contract.Salary, "the salary on Ask me");

            Set(Mod, "WageDemands", "Accept");
            Check(Situation.DayIsHeld(), "a raise that leaves too little for the academy didn't wait");
            Same(before, player.Contract.Salary, "the salary while the budget is a dollar short");

            DataFinances.WageBudget++;
            Situation.DayIsHeld();
            Same(before + 500, player.Contract.Salary, "the salary once both teams can be paid");

            // What the game takes for the academy leaves just enough for the main team.
            purse.WageBudget = -reserves;
            FinancesEventEngine.CoverAcademyWageDebt(CreatorDataEmails.Emails);
            Same(UserEventEngine.GetFirstTeamPayroll(club).Snapshot().Sum(p => p.Contract?.Salary ?? 0), DataFinances.WageBudget, "what is left for the main team's wages");
        }
        finally { (DataFinances.WageBudget, purse.WageBudget) = (budget, own); }
        yield break;
    }

    /// <summary>The game holds a deal past its date while a team is playing. The old contract is still settled then.</summary>
    private static IEnumerable<Wait> WaitingDeal()
    {
        const string what = "contract ends";
        var player = GlobalValues.DataTeam.GetAllPlayers().Snapshot().First(p => p.Contract is { IsContract: true, TypeContract: TypeContract.FULLTIME }
            && !DataOffers.ReturnIsUserInTransfers(p));
        player.Contract.EndDate = GlobalValues.CurrentDate.AddDays(3);
        foreach (var other in new[] { "ComingUpLoans", "ComingUpPromises", "ComingUpTournaments" }) Set(Mod, other, false);
        Set(Mod, "ComingUpContractDays", 3);
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        Same(null, ComingUpTests.DaysOf(player, what), "the days left with the option off");
        Set(Mod, "ComingUp", true);
        Same("3 days", ComingUpTests.DaysOf(player, what), "the days left without a deal");

        var deal = new ContractOffer(GlobalValues.CurrentDate.AddDays(-1), 24, player, GlobalValues.TeamId, player.Contract.Salary, 0, TypeContract.FULLTIME, 0);
        DataOffers.ContractTransfers.Add(deal);
        try
        {
            Check(DataOffers.ReturnIsUserInTransfers(player), "the game doesn't count the deal as agreed");
            foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
            Same(null, ComingUpTests.DaysOf(player, what), "the days left with a renewal that waits");

            deal.IsActiveNegolations = false;
            Check(!DataOffers.ReturnIsUserInTransfers(player), "the game still counts the deal after it was called off");
            foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
            Same("3 days", ComingUpTests.DaysOf(player, what), "the days left after the deal was called off");
        }
        finally { DataOffers.ContractTransfers.Remove(deal); }
    }

    /// <summary>A team without points for two months has fewer than thirteen points in a year's graph, and not older ones in their place.</summary>
    private static IEnumerable<Wait> MissingMonths()
    {
        var table = DataTeams.ERSTable().Snapshot();
        var (team, rival) = (table[40], table[41]);
        var history = team.ERSData.History;
        Check(history.Count > 6, "the fixture needs a team with half a year of history");
        var gap = new[] { history.Count - 4, history.Count - 5 };
        var before = gap.Select(i => history[i]).ToArray();
        using var past = new ErsHistoryTests.PastYears(team, rival);
        try
        {
            foreach (var i in gap) history[i] = 0f;
            yield return Wait.Pause(0f); // Points are read once a frame, and the career that just opened may have read them in this one.
            var from = new DateTime(GlobalValues.CurrentDate.Year, GlobalValues.CurrentDate.Month, 1).AddMonths(-12);
            var expected = Rankings.LongHistory(team).Count(m => m.Month >= from);
            Check(expected is > 1 and < 13, $"the last year should have months missing but has {expected}");

            ModPages.All.Single(p => p.Name == HistoryPage).Open(team);
            yield return Wait.Until(() => Tab("1 year") != null, "the tab for one year", 10f);
            Tab("1 year")!.onClick.Invoke();
            yield return Wait.Until(() => Points() == expected, $"{expected} months in the graph of one year", 5f);
            Tab("Whole career")!.onClick.Invoke();
            yield return Wait.Until(() => Points() > 13, "the whole career in the graph", 5f);
        }
        finally
        {
            for (var i = 0; i < gap.Length; i++) history[gap[i]] = before[i];
            GamePages.Open("home");
        }

        static RectTransform? Page() => Active<RectTransform>().FirstOrDefault(r => r.name == HistoryPage);
        static Button? Tab(string name) => Page()?.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == $"Tab {name}");
        static int Points() => Page()?.GetComponentsInChildren<RectTransform>().Count(r => r.name == "Reach") ?? 0;
    }
}
