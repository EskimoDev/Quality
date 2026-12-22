using System;
using HarmonyLib;

namespace QualityLib;

public sealed class DayAdvancing
{
    internal bool Stopped { get; private set; }

    /// <summary>Keeps the game on the current day and ends a skip.</summary>
    public void Stop() => Stopped = true;
}

/// <summary>Runs code each time Continue or skip is about to move to the next day.</summary>
public static class DayAdvance
{
    private static readonly Rules<Action<DayAdvancing>> Registered = new("day");

    /// <summary>Called once per day, after every prompt is settled and only if nothing else holds the day up.</summary>
    public static void Before(string modId, Action<DayAdvancing> run) => Registered.Add(modId, run);

    /// <summary>Call after changing something your rules depend on, so a greyed-out Continue is checked again.</summary>
    public static void Refresh()
    {
        var calendar = CalendarController.Instance;
        if (calendar != null && !calendar.IsContinueInteractable) calendar.SetButtonActive(false);
    }

    internal static bool ShouldStop()
    {
        var day = new DayAdvancing();
        Registered.Each(run => run(day));
        return day.Stopped;
    }
}

/// <summary>
/// CheckForEvents decides whether the day may advance, for both Continue and skip.
/// Prompts with a rule are settled first. The game's own check then runs unchanged on what is left.
/// </summary>
[HarmonyPatch(typeof(CalendarController), nameof(CalendarController.CheckForEvents))]
internal static class DayCheckPatch
{
    private static bool Prefix(ref bool __result)
    {
        if (GlobalValues.IsTutorial) return true;

        var openedOffer = false;
        Run("chats", () => openedOffer = Chats.Settle());
        Run("invitations", Invitations.Settle);
        Run("emails", Emails.Settle);
        Run("sponsor goals", SponsorGoals.Settle);
        Run("money", Money.Settle); // Last, so it also picks up anything paid out above.

        if (!openedOffer) return true;
        __result = true; // An offer is on screen: stop without sending the player to another page.
        return false;
    }

    private static void Postfix(ref bool __result)
    {
        if (!__result && !GlobalValues.IsTutorial) __result = DayAdvance.ShouldStop();
    }

    private static void Run(string what, Action step)
    {
        try { step(); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not settle {what}; the game will ask as usual. {e}"); }
    }
}

/// <summary>
/// The game greys out Continue and skip while a prompt is waiting. They stay usable when every waiting prompt has a rule;
/// DayCheckPatch then settles them on the click. Until that click the player can still answer by hand.
/// </summary>
[HarmonyPatch(typeof(CalendarController), nameof(CalendarController.SetButtonActive))]
internal static class ContinueLockPatch
{
    private static void Prefix(ref bool isActive)
    {
        if (isActive) return;
        try { isActive = !GlobalValues.IsTutorial && Chats.AllHaveReplies() && Emails.AllHaveReplies() && Money.IsHandled() && SponsorGoals.IsHandled(); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check the waiting prompts: {e}"); }
    }
}
