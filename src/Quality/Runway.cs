using System;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>A Home panel with how many months each budget covers its fixed monthly costs. It only reads the career.</summary>
internal sealed class Runway
{
    private const int FewMonths = 3;

    internal readonly ConfigEntry<bool> On;

    internal Runway(ConfigFile file, string section) =>
        On = file.Bind(section, "Runway", false, "For how many months each budget covers its fixed monthly costs.");

    /// <summary>Another number after a change of a wage budget or of anyone's wage.</summary>
    internal int State() => Read().GetHashCode();

    internal void Draw(Panel panel, HomeSize? size)
    {
        var (club, academy) = Read();
        // One line for both teams. The academy's own purse pays its wages first and can't pay the main team's. The club pays the rest.
        var wages = new[] { Months(club.Budget, club.Wages), Months((long)club.Budget + academy.Budget, club.Wages + academy.Wages) }.Min();
        // Wages are all the game books every month. The rest is paid once, such as fees, travel, fines and the shop.
        var budgets = new (BudgetType Type, long? Months)[] { (BudgetType.WAGE, wages), (BudgetType.TRANSFER, null), (BudgetType.OPERATIONAL, null), (BudgetType.MARKETING, null) };
        if (size != null)
        {
            panel.Numbers(budgets.Select(b => (b.Months switch { null => new Cell("-", Tone.Soft), 0 => new("< 1", Tone.Bad), { } left => new(T($"{left:N0}"), ToneOf(left)) }, Money.NameOf(b.Type))).ToArray());
            panel.Note(T("In months, at today's wages. A dash means no fixed costs."));
            return;
        }
        panel.Table(new("", 150f), new("", Right: true) { FitText = true });
        foreach (var (type, months) in budgets)
            panel.Row(new Cell[] { Money.NameOf(type), months switch
            {
                null => new(T("no fixed costs"), Tone.Soft),
                0 => new(T("less than a month at today's wages"), Tone.Bad),
                { } left => new(T(left, "1 month at today's wages", $"{left:N0} months at today's wages"), ToneOf(left)),
            } }, onClick: () => GamePages.Open("finances"));

        static Tone ToneOf(long months) => months < FewMonths ? Tone.Bad : Tone.Normal;
    }

    /// <summary>The number of paydays the money is enough for, or null if there is nothing to pay.</summary>
    private static long? Months(long money, long wages) => wages <= 0 ? null : Math.Max(0, money) / wages;

    private static ((int Budget, long Wages) Club, (int Budget, long Wages) Academy) Read()
    {
        var club = GlobalValues.DataTeam;
        return ((DataFinances.WageBudget, SkipDeals.Wages(club)),
            club.GetAcademyTeam() is { } academy ? (DataFinances.LedgerOfUserSquad(academy)?.WageBudget ?? 0, SkipDeals.Wages(academy)) : default);
    }
}
