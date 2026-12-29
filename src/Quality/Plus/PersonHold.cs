using System;
using System.Linq;
using HarmonyLib;
using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

/// <summary>
/// The game lifts low morale by itself, a step at a time, and would soon undo what an IGL change cost. That lift waits at the level after the change.
/// Wins, bonuses, talks and everything else work as always.
/// </summary>
internal static partial class PersonCharacter
{
    private static void AttachHold()
    {
        try
        {
            var lift = AccessTools.Method(typeof(MentalStatus), nameof(MentalStatus.ShiftStatus), new[] { typeof(int), typeof(MentalChangeReason) });
            if (!OtherMods.HasReplaced(lift, "Holding morale after an IGL change"))
                new Harmony(Id + ".hold").Patch(lift, new HarmonyMethod(typeof(PersonCharacter), nameof(Lifting)));
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not hold morale after an IGL change. The game's own recovery gives it back sooner. {e}"); }
    }

    // The daily recovery is one step with this reason. More at once comes from a cheat.
    private static bool Lifting(MentalStatus __instance, int __0, MentalChangeReason __1)
    {
        if (__0 != 1 || __1 != MentalChangeReason.MoraleRecovery) return true;
        try { return !IsAtHold(__instance); }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Could not check a player's morale after an IGL change. {e}");
            return true;
        }
    }

    private static bool IsAtHold(MentalStatus status)
    {
        lock (Gate)
        {
            if (Cheats.Loyal || Current?.Sections is not { } sections) return false;
            return sections.Change?.List.Where(c => c.Done).SelectMany(c => c.Losses).Any(Held) == true
                || StepParts(sections).Any(p => (p != sections.Academy || AcademyActive) && (p != sections.Rivals || RivalsActive) && p.Steps.Exists(l => l.Done && Held(l)));

            bool Held(Loss l) => l.HeldUntil >= Today && l.Lost > 0 && !l.Returned && (int)status.CurrentStatus >= l.After
                && DataPlayers.Get(l.Id) is { } player && (l is StepLoss ? Ours(player) : Own(player)) && player.MentalStatus?.Pointer == status.Pointer;
        }
    }

    private static void Hold(Swap change, Loss loss)
    {
        if (loss.Lost > 0) loss.HeldUntil = change.Day + 1 + change.HeldFor(loss);
    }

    /// <summary>
    /// Days that don't count, as this part or the rules rested. The way back moves along for as long as a hold is left, or the file would look damaged. Once it is
    /// over it stays over.
    /// </summary>
    private static void MoveDates(ChangeSection changes, int from, int days)
    {
        foreach (var change in changes.List)
        {
            if (change.Until >= from || change.Losses.Exists(l => l.HeldUntil >= from)) change.Until += days;
            foreach (var loss in change.Losses.Where(l => l.HeldUntil >= from)) loss.HeldUntil += days;
        }
    }
}
