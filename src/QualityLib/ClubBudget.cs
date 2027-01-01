using System;
using System.Collections.Generic;
using System.Linq;

namespace QualityLib;

/// <summary>The four sums a club keeps when the computer runs it.</summary>
public readonly record struct ClubBudget(int Transfer, int Operational, int Wage, int Marketing)
{
    // The one source for previews and the actual move. It counts on no bonus and no sponsor, so it also holds for a club that lives by QP Finances.
    /// <summary>What the manager would find here, including six months of the payroll after the change of CEO.</summary>
    public static ClubBudget For(DataTeam team) => For(team, Refunds(new() { team.Id }));

    // AI clubs pay on booking. For loans the price stores GetLoanFee at signing, which can change before arrival.
    internal static Dictionary<string, int> Refunds(HashSet<string> sides)
    {
        var refunds = new Dictionary<string, int>();
        foreach (var deal in DataOffers.ContractTransfers.Snapshot())
        {
            if (deal is not { IsActiveNegolations: true, TransferPrice: > 0 }
                || !sides.Contains(deal.TeamInput) && !sides.Contains(deal.TeamOutput)
                || string.IsNullOrEmpty(deal.TeamInput) || string.IsNullOrEmpty(deal.TeamOutput)
                || DataTeam.IsOwnedByUser(deal.TeamInput) || DataTeam.IsOwnedByUser(deal.TeamOutput)) continue;
            refunds[deal.TeamInput] = checked(refunds.GetValueOrDefault(deal.TeamInput) + deal.TransferPrice);
            refunds[deal.TeamOutput] = checked(refunds.GetValueOrDefault(deal.TeamOutput) - deal.TransferPrice);
        }
        return refunds;
    }

    internal static ClubBudget For(DataTeam team, Dictionary<string, int> refunds)
    {
        var grant = checked((int)AiEconomyPasses.AnnualBudgetGrant(Math.Max(1, WorldMath.RoundToInt(team.Rating))));
        var transfer = Math.Clamp(checked(team._transferBudget + refunds.GetValueOrDefault(team.Id)), grant / 4, grant);
        var staff = team.IsAcademy ? team.GetAllMembers() : UserEventEngine.GetFirstTeamPayroll(team);
        var wage = staff.Snapshot().Sum(p => (long)(p.Contract?.Salary ?? 0));
        if (!team.IsAcademy)
        {
            wage -= DataStaffs.GetByRoleAndTeam(StaffRole.CEO, team.Id).Contract?.Salary ?? 0;
            wage += DataStaffs.GetMyStaffByRole(StaffRole.CEO).Contract?.Salary ?? 0;
        }
        // At the start the game gives 50% for transfers, 20% for operations and 10% for marketing.
        return new(transfer, transfer * 2 / 5, checked((int)(wage * 6)), transfer / 5);
    }

    internal static ClubBudget Settle(BudgetLedger ledger)
    {
        long left = (long)ledger.TransferBudget + ledger.UnlocatedBudget + ledger.WageBudget
            + ledger.OperationalBudget + ledger.MarketingBudget;
        // Keep wages and operating money first. A debt larger than everything the club has leaves it with zero.
        int Keep(long amount)
        {
            var kept = checked((int)Math.Max(0, Math.Min(left, amount)));
            left -= kept;
            return kept;
        }
        var wage = Keep(ledger.WageBudget);
        var operations = Keep(ledger.OperationalBudget);
        var marketing = Keep(ledger.MarketingBudget);
        return new(Keep(left), operations, wage, marketing);
    }

    internal void Store(DataTeam team) =>
        (team._transferBudget, team.OperationalBudget, team.WageBudget, team.MarketingBudget) = (Transfer, Operational, Wage, Marketing);

    internal void Start(BudgetLedger ledger)
    {
        (ledger.TransferBudget, ledger.OperationalBudget, ledger.WageBudget, ledger.MarketingBudget) = (Transfer, Operational, Wage, Marketing);
        ledger.UnlocatedBudget = 0;
        ledger.Transactions = new();
    }
}
