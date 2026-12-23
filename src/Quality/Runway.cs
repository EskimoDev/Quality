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

    internal void Draw(Panel panel)
    {
        var (club, academy) = Read();
        var (purse, reserves) = academy ?? default;
        panel.Table(new("", 150f), new("", Right: true) { FitText = true });
        // The club also pays what the academy's own purse can't, so its budget has to last for both.
        Row(Money.NameOf(BudgetType.WAGE), new[] { Months(club.Budget, club.Wages), Months((long)club.Budget + purse, club.Wages + reserves) }.Min());
        if (academy != null) Row("Academy wages", Months(purse, reserves));
        // Wages are all the game books every month. The rest is paid once, such as fees, travel, fines and the shop.
        foreach (var budget in new[] { BudgetType.TRANSFER, BudgetType.OPERATIONAL, BudgetType.MARKETING }) Row(Money.NameOf(budget), null);

        void Row(string name, long? months) => panel.Row(new Cell[] { name, months switch
        {
            null => new("no fixed costs", Tone.Soft),
            0 => new("less than a month at today's wages", Tone.Bad),
            1 => new("1 month at today's wages", Tone.Bad),
            _ => new($"{months:N0} months at today's wages", months < FewMonths ? Tone.Bad : Tone.Normal),
        } }, onClick: () => GamePages.Open("finances"));
    }

    /// <summary>The number of paydays the money is enough for, or null if there is nothing to pay.</summary>
    private static long? Months(long money, long wages) => wages <= 0 ? null : Math.Max(0, money) / wages;

    private static ((int Budget, long Wages) Club, (int Budget, long Wages)? Academy) Read()
    {
        var club = GlobalValues.DataTeam;
        return ((DataFinances.WageBudget, SkipDeals.Wages(club)),
            club.GetAcademyTeam() is { } academy ? (DataFinances.LedgerOfUserSquad(academy)?.WageBudget ?? 0, SkipDeals.Wages(academy)) : null);
    }
}
