using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>The Home panel with how long each budget lasts. The months are counted here by paying one payday after another, as the game does.</summary>
internal static class RunwayTests
{
    private const string Mod = "eskimodev.quality", Option = "Runway", Title = "How Long the Money Lasts";
    private const string Wages = "Wages", AcademyWages = "Academy wages", TooLittle = "less than a month at today's wages";

    internal static void Register()
    {
        Tests.BuiltIn("home: how long the money lasts", Mod, Budgets, fresh: true, applies: StatsTests.HomeApplies);
        Tests.BuiltIn("home: how long the money lasts, with an academy", Mod, WithAcademy, fresh: true, applies: StatsTests.HomeApplies);
        Tests.BuiltIn("home: how long the money lasts, payday", Mod, Payday, fresh: true, applies: StatsTests.HomeApplies);
    }

    private static RectTransform? Find() =>
        Active<RectTransform>().FirstOrDefault(r => r.name == "QualityPanel" && r.GetChild(1).GetComponent<TMP_Text>().text == Title);

    private static TMP_Text? Line(string budget) => Find()?.GetComponentsInChildren<RectTransform>().Where(r => r.name == "Row")
        .Select(r => r.GetComponentsInChildren<TMP_Text>()).FirstOrDefault(t => t[0].text == budget)?[1];

    private static string? Shown(string budget) => Line(budget)?.text;

    private static long Main => UserEventEngine.GetFirstTeamPayroll(GlobalValues.DataTeam).Snapshot().Sum(p => (long)(p.Contract?.Salary ?? 0));
    private static long Reserves => GlobalValues.DataTeam.GetAcademyTeam()?.GetAllMembers().Snapshot().Sum(p => (long)(p.Contract?.Salary ?? 0)) ?? 0;
    private static BudgetLedger? Purse => GlobalValues.DataTeam.GetAcademyTeam() is { } academy ? DataFinances.LedgerOfUserSquad(academy) : null;

    /// <summary>Pays both teams until the club's wage budget can't.</summary>
    private static string Expected()
    {
        var (main, reserves, months) = (Main, Reserves, -1);
        for (long club = DataFinances.WageBudget, purse = Purse?.WageBudget ?? 0; club >= 0; months++)
        {
            Check(months < 10_000, "the test budget lasts too long to count");
            club -= main;
            purse -= reserves;
            if (purse < 0) (club, purse) = (club + purse, 0);
        }
        return Text(Math.Max(0, months));
    }

    private static string Text(long months) => months == 0 ? TooLittle : months == 1 ? "1 month at today's wages" : $"{months:N0} months at today's wages";

    private static IEnumerable<Wait> Budgets()
    {
        var main = Main;
        Check(main > 0, "the test club pays no wages");
        if (Purse is { } purse) purse.WageBudget = (int)Reserves * 100; // The academy has a test of its own.
        DataFinances.WageBudget = (int)(main * 7 + main / 2);
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        Check(Find() == null, "the panel is there with the option off");

        Set(Mod, Option, true);
        Same(Text(7), Shown(Wages), "seven and a half months of wages");
        Same(Expected(), Shown(Wages), "the months counted by payday");
        Same(Panel.Color(Tone.Normal), Line(Wages)!.color, "the colour of seven months");
        foreach (var budget in new[] { "Transfers", "Operating", "Marketing" }) Same("no fixed costs", Shown(budget), $"the {budget} budget");

        // Home stays open here.
        Career.AddMoney(BudgetType.WAGE, (int)-main * 5);
        yield return Wait.Until(() => Shown(Wages) == Text(2), "two months after money left the budget", 5f);
        Same(Panel.Color(Tone.Bad), Line(Wages)!.color, "the colour of two months");
        Career.AddMoney(BudgetType.WAGE, (int)main);
        yield return Wait.Until(() => Shown(Wages) == Text(3), "three months after money came in", 5f);
        Same(Panel.Color(Tone.Normal), Line(Wages)!.color, "the colour of three months");

        // A contract that doubles the wages of the whole club.
        var player = GlobalValues.DataTeam.GetAllPlayers().Snapshot().First(p => !ContractEngine.IsOnLoan(p));
        ContractEngine.CreateNewContractPlayer(new ContractOffer(GlobalValues.CurrentDate, 24, player, GlobalValues.TeamId, player.Contract.Salary + (int)main, 0, TypeContract.FULLTIME, 0));
        Check(Main > main, "the new contract didn't raise the wages");
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        Same(Expected(), Shown(Wages), "the months after a new contract");
        Check(Shown(Wages) != Text(3), "the new contract made no difference");

        foreach (var empty in new[] { 0, -5000 })
        {
            DataFinances.WageBudget = empty;
            foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
            Same(TooLittle, Shown(Wages), $"a wage budget of {empty}");
            Same(Panel.Color(Tone.Bad), Line(Wages)!.color, $"the colour of a wage budget of {empty}");
        }

        Set(Mod, Option, false);
        Check(Find() == null, "the panel stayed with the option off");
    }

    private static IEnumerable<Wait> WithAcademy()
    {
        foreach (var player in Experiments.Academy().GetAllPlayers().Snapshot()) ComingUpTests.Hire(player);
        var (main, reserves) = (Main, Reserves);
        Check(main > 0 && reserves > 0, "both teams need wages for this");
        Set(Mod, Option, true);
        // Enough of its own, runs out on the way, empty, and a debt the club still has to cover.
        foreach (var (inPurse, own) in new[] { (reserves * 50, 50), (reserves * 2, 2), (0, 0), (-reserves, 0) })
        {
            (DataFinances.WageBudget, Purse!.WageBudget) = ((int)((main + reserves) * 6), (int)inPurse);
            foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
            Same(Expected(), Shown(Wages), $"the club's months with {inPurse} in the academy's purse");
            Same(Text(own), Shown(AcademyWages), $"the academy's months with {inPurse} in its purse");
        }
    }

    /// <summary>Lets the game pay the wages and looks which budget they came from.</summary>
    private static IEnumerable<Wait> Payday()
    {
        while (GlobalValues.CurrentDate.AddDays(1).Day != 1)
        {
            Situation.Clear();
            foreach (var wait in QualityTests.AdvanceWithoutPause(skip: false)) yield return wait;
        }
        DataFinances.WageBudget = (int)((Main + Reserves) * 5 / 2);
        Set(Mod, Option, true);
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        var before = Shown(Wages);
        Same(Expected(), before, "the months before payday");

        var (budget, booked) = (DataFinances.WageBudget, DataFinances.Transactions.Count);
        foreach (var wait in ComingUpTests.NextDay()) yield return wait;
        Same(1, GlobalValues.CurrentDate.Day, "the day of the month");
        var wages = DataFinances.Transactions.Snapshot().Skip(booked).Where(t => t.TypeTransaction == FinanceType.WAGE).ToList();
        Check(wages.Count > 0, "the game paid no wages on the 1st");
        Check(wages.All(t => t.TypeBudget == BudgetType.WAGE), "the game took wages from another budget");
        Check(DataFinances.WageBudget < budget, "the wage budget didn't go down on payday");
        Same(Expected(), Shown(Wages), "the months after payday");
        Check(Shown(Wages) != before, "payday made no difference");
    }
}
