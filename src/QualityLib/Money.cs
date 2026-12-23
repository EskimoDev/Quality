using System;

namespace QualityLib;

/// <summary>The club's budgets. The academy's own purse is not touched.</summary>
public static class Money
{
    private static readonly Rules<Func<BudgetType?>> Registered = new("money", Mark("unallocated money"));

    /// <summary>Adds a rule naming the budget that takes unallocated money on Continue or skip, or null to leave it for the player.</summary>
    public static void RegisterAllocation(string modId, Func<BudgetType?> rule) => Registered.Add(modId, rule);

    public static int Unallocated => DataFinances.Club?.UnlocatedBudget ?? 0;

    /// <summary>Moves as much unallocated money as fits in a budget. Returns the amount moved.</summary>
    public static int Allocate(BudgetType target)
    {
        if (target is not (BudgetType.TRANSFER or BudgetType.WAGE or BudgetType.MARKETING or BudgetType.OPERATIONAL))
            throw new ArgumentException($"Money cannot be allocated to {target}.", nameof(target));
        var amount = Unallocated;
        if (amount <= 0) return 0;
        amount = (int)Math.Min(amount, int.MaxValue - (long)DataFinances.Get(target));
        if (amount == 0) return 0;
        DataFinances.Club.Add(target, amount);
        DataFinances.Club.UnlocatedBudget -= amount;
        DataFinances.OnChangeBudget?.Invoke();
        return amount;
    }

    /// <summary>Whether the budget that pays for this kind of cost has enough in it.</summary>
    public static bool CanAfford(FinanceType cost, int amount)
    {
        var engine = FinancesEventEngine.Instance;
        return engine != null && DataFinances.Get(engine.GetBudgetTypeByFinance(cost)) >= amount;
    }

    /// <summary>The budget's name as the game shows it.</summary>
    public static string NameOf(BudgetType budget) => budget switch
    {
        BudgetType.TRANSFER => T("Transfers"), BudgetType.WAGE => T("Wages"), BudgetType.OPERATIONAL => T("Operating"), BudgetType.MARKETING => T("Marketing"), BudgetType.UNALLOCATED => T("Unallocated"), _ => budget.ToString(),
    };

    internal static void Settle()
    {
        if (Unallocated <= 0) return;
        var (target, mod) = Registered.First(rule => rule(), null);
        if (target == null) return;
        var amount = Allocate(target.Value);
        if (amount > 0) Skips.Note(mod, T($"Moved ${amount:N0} to {NameOf(target.Value)}"));
    }

    internal static bool IsHandled() => Unallocated <= 0 || Registered.First(rule => rule(), null).Answer != null;
}

/// <summary>Rewards for completed sponsor goals, which hold up the day until claimed.</summary>
public static class SponsorGoals
{
    private static readonly Rules<Func<bool>> Registered = new("sponsor goal", Mark("sponsor goals"));

    /// <summary>Adds a rule. If any returns true, rewards are claimed on Continue or skip.</summary>
    public static void Register(string modId, Func<bool> rule) => Registered.Add(modId, rule);

    /// <summary>Claims every completed goal and returns how many there were.</summary>
    public static int ClaimAll()
    {
        var claimed = 0;
        foreach (var sponsor in GlobalValues.DataTeam?.GetSponsors().Snapshot() ?? new())
            foreach (var goal in sponsor?.SponsorQuests.Snapshot() ?? new())
            {
                if (goal == null || !goal.IsCompleted || goal.IsClaimed) continue;
                goal.ClaimReward();
                claimed++;
            }
        return claimed;
    }

    internal static void Settle()
    {
        if (!AreWaiting) return;
        var (claim, mod) = Registered.First(rule => rule(), false);
        if (claim && ClaimAll() is > 0 and var claimed) Skips.Note(mod, T(claimed, "Claimed a sponsor goal reward", $"Claimed {claimed} sponsor goal rewards"));
    }

    internal static bool IsHandled() => !AreWaiting || Registered.First(rule => rule(), false).Answer;

    internal static bool AreWaiting => GlobalValues.DataTeam != null && SponsorsEventEngine.Instance?.HasCompletedQuests() == true; // No club while a career is closing.
}
