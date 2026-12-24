using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using HarmonyLib;

namespace QualityLib;

internal static class AcademyClosingPatch
{
    internal static bool Enabled { get; set; } = true; // The test tools also close an academy with the fix off.
    private static int _warned;

    private sealed record Closing(FinancesEventEngine Engine, BudgetLedger Club, BudgetLedger Academy)
    {
        internal bool Checking = true;
    }

    [ThreadStatic] private static Closing? _closing;

    internal static void Attach() => Plugin.Need(Mark("academy closing"), typeof(AcademyClosingPatch),
        typeof(AcademyClosingBudgetPatch), typeof(AcademyClosingSweepPatch));

    private static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (var name in new[] { nameof(FinancesEventEngine.CloseOwnAcademyRefusal), nameof(FinancesEventEngine.CloseOwnAcademy) })
            yield return AccessTools.DeclaredMethod(typeof(FinancesEventEngine), name) ?? throw new MissingMethodException(nameof(FinancesEventEngine), name);
    }

    private static void Prefix(FinancesEventEngine __instance, out Closing? __state)
    {
        __state = _closing;
        _closing = null;
        try
        {
            if (!Enabled || !GameEvents.IsCareerOpen || !Plugin.IsAttached(typeof(AcademyClosingPatch))
                || !Plugin.IsAttached(typeof(AcademyClosingBudgetPatch)) || !Plugin.IsAttached(typeof(AcademyClosingSweepPatch))) return;

            var club = GlobalValues.DataTeam;
            var academy = club?.AcademyTeamName is { Length: > 0 } id ? DataTeams.Get(id) : null;
            var clubFunds = DataFinances.Club;
            var academyFunds = DataFinances.Academy;
            if (club == null || academy == null || !academy.IsAcademy || academy.OriginTeamId != club.Id
                || clubFunds?.Transactions == null || academyFunds?.Transactions == null || clubFunds.Pointer == academyFunds.Pointer)
            {
                Warn("The club's academy or its ledgers are missing.");
                return;
            }
            _closing = new Closing(__instance, clubFunds, academyFunds);
        }
        catch (Exception e) { Warn(e.Message); }
    }

    private static void Finalizer(Closing? __state) => _closing = __state;

    internal static void ReadBudget(ref int operating)
    {
        if (_closing is not { Checking: true } closing) return;
        // Each closure function reads this getter once, after the deal check and cost calculation.
        // Consume the scope here so reads from notifications later in the close see the real budget.
        closing.Checking = false;
        try { operating = (int)Math.Min(int.MaxValue, (long)closing.Academy.TotalBudget + Math.Max(0, operating)); }
        catch (Exception e) { _closing = null; Warn(e.Message); }
    }

    internal static void CoverShortfall()
    {
        if (_closing is not { } closing) return;
        _closing = null;
        try
        {
            var club = closing.Club;
            var academy = closing.Academy;
            if (closing.Checking || DataFinances.Club?.Pointer != club.Pointer || DataFinances.Academy?.Pointer != academy.Pointer
                || club.Transactions == null || academy.Transactions == null)
            {
                Warn("The closing check or its ledgers changed before the sweep.");
                return;
            }

            // The game has already booked the full severance and ended the contracts.
            var remaining = academy.TotalBudget;
            if (remaining > 0) return;
            if (remaining < 0)
            {
                var missing = checked(-remaining);
                _ = checked(academy.OperationalBudget + missing);
                if (missing > club.OperationalBudget
                    || !closing.Engine.TransferAcademyFunds(missing, BudgetType.OPERATIONAL, BudgetType.OPERATIONAL, true))
                {
                    Warn("The club could not cover the academy's shortfall before the sweep.");
                    return;
                }
            }
            // A sweep of zero skips clearing the individual budgets, even when they offset each other.
            if (academy.TotalBudget == 0) academy.ZeroAllBaskets();
            else Warn("The academy's budgets changed during the transfer.");
        }
        catch (Exception e) { Warn(e.Message); }
    }

    private static void Warn(string reason)
    {
        if (Interlocked.Exchange(ref _warned, 1) == 0) Plugin.Logger.LogWarning($"Could not fix the academy's closing budgets. {reason}");
    }
}

[HarmonyPatch(typeof(DataFinances), "get_" + nameof(DataFinances.OperationalBudget))]
internal static class AcademyClosingBudgetPatch
{
    private static void Postfix(bool __runOriginal, ref int __result)
    {
        if (__runOriginal) AcademyClosingPatch.ReadBudget(ref __result);
    }
}

[HarmonyPatch(typeof(FinancesEventEngine), nameof(FinancesEventEngine.SweepAcademyPurseIntoClub))]
internal static class AcademyClosingSweepPatch
{
    private static void Prefix() => AcademyClosingPatch.CoverShortfall();
}
