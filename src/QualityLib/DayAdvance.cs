using System;
using System.Reflection;
using System.Threading;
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
    private static readonly Rules<Action<DayAdvancing>> Registered = new("day", Mark("the end of a day"), allRun: true);
    private static readonly Rules<Action> Begun = new("new day", Mark("the start of a day"), allRun: true);
    private static int _refreshPending;
    private static long _leaving;
    private static Il2CppSystem.Action? _budgetChanged;

    /// <summary>Called each time the day is ready to advance, after prompts are settled. After a stop, pressing Continue calls it again on the same date.</summary>
    public static void Before(string modId, Action<DayAdvancing> run) => Registered.Add(modId, run);

    /// <summary>Called once per day, when the game has finished working out the new day and before the player or a skip carries on.</summary>
    public static void After(string modId, Action run) => Begun.Add(modId, run);

    internal static void HasBegun() => Begun.Each(run => run());

    internal static long Today => GlobalValues.CurrentDate.Ticks / TimeSpan.TicksPerDay;

    /// <summary>The day something belongs to that happens now. Once the day is ready to advance, that is the next one.</summary>
    internal static long Day => Today is var today && today == _leaving ? today + 1 : today;

    /// <summary>Call after changing something your rules depend on, so a greyed-out Continue is checked again.</summary>
    public static void Refresh()
    {
        var calendar = CalendarController.Instance;
        if (calendar == null || calendar.IsDayInProgress || calendar.IsContinueInteractable) return;
        // Only a waiting prompt is ours to check. Another mod may have greyed it out while it saves, and locking it twice can leave it locked.
        if (ContinueLockPatch.SomethingIsWaiting()) calendar.SetButtonActive(false);
    }

    internal static void WatchBudgets()
    {
        // The game clears this delegate when it resets the career's finances.
        _budgetChanged ??= (Il2CppSystem.Action)(Action)QueueRefresh;
        var others = Il2CppSystem.Delegate.Remove(DataFinances.OnChangeBudget, _budgetChanged);
        DataFinances.OnChangeBudget = Il2CppSystem.Delegate.Combine(others, _budgetChanged).Cast<Il2CppSystem.Action>();
    }

    private static bool _passing;
    private static MenuWindow? _open;

    /// <summary>A window of ours from before the day would stay on top of the game's screen for passing days. One that opens meanwhile is about that day.</summary>
    internal static void CloseWindows()
    {
        var passing = CalendarController.Instance is { IsDayInProgress: true };
        if (passing && !_passing && _open != null && _open == MenuWindow.Current) ModMenu.Close();
        (_passing, _open) = (passing, MenuWindow.Current);
    }

    internal static void QueueRefresh() => Interlocked.Exchange(ref _refreshPending, 1);

    internal static void RefreshIfChanged()
    {
        // Budget sliders and squad moves can notify us before the full change is done.
        if (Interlocked.Exchange(ref _refreshPending, 0) == 0 || !GameEvents.IsCareerOpen) return;
        Refresh();
        HomePanels.RefreshIfChanged();
    }

    /// <summary>
    /// Asked after each day of a skip, with the days skipped so far. Return true to carry on past the game's limit of 7 days, false to
    /// stop here, or null for the game's own limit. A prompt that needs an answer still stops the skip.
    /// </summary>
    public static event Func<int, bool?>? KeepSkipping;

    internal static bool? ShouldKeepSkipping(int days) => Ask.First<Func<int, bool?>, bool?>(KeepSkipping, ask => ask(days), null);

    internal static bool ShouldStop()
    {
        _leaving = Today;
        var day = new DayAdvancing();
        Registered.Each(run => run(day));
        return day.Stopped;
    }
}

[HarmonyPatch]
internal static class ContinueSquadPatch
{
    private static MethodBase[] TargetMethods() => new MethodBase[]
    {
        AccessTools.Method(typeof(DataTeam), nameof(DataTeam.AddUser)),
        AccessTools.Method(typeof(DataTeam), nameof(DataTeam.RemoveUser)),
    };

    private static void Postfix(DataTeam __instance)
    {
        try { if (GameEvents.IsCareerOpen && DataTeam.IsOwnedByUser(__instance)) DayAdvance.QueueRefresh(); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check a squad change for Continue: {e}"); }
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

        Skips.AboutToAnswer();
        var openedOffer = false;
        // Before anything answers: the shop can have been turned off in this same frame.
        Run("the shop being off", ShopOff.Drop);
        Run("chats", () => openedOffer = Chats.Settle());
        Run("invitations", Invitations.Settle);
        Run("offers", Offers.Settle);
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
/// If nothing is waiting, they were greyed out for another reason, such as another mod saving, and stay that way.
/// </summary>
[HarmonyPatch(typeof(CalendarController), nameof(CalendarController.SetButtonActive))]
internal static class ContinueLockPatch
{
    private static void Prefix(ref bool isActive)
    {
        if (isActive) return;
        try { isActive = !GlobalValues.IsTutorial && SomethingIsWaiting() && Chats.AllHaveReplies() && Emails.AllHaveReplies() && Money.IsHandled() && SponsorGoals.IsHandled(); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check the waiting prompts: {e}"); }
    }

    internal static bool SomethingIsWaiting() => Chats.AreWaiting || Emails.AreWaiting || Money.Unallocated > 0 || SponsorGoals.AreWaiting;
}

/// <summary>A skip is one coroutine that counts its days and stops at 7. Its count is only used for that limit and for what it says at the end.</summary>
[HarmonyPatch(typeof(CalendarController._NextDayLoop_d__54), nameof(CalendarController._NextDayLoop_d__54.MoveNext))]
internal static class SkipLimitPatch
{
    private const int Starting = 0, DayDone = 3, Limit = 7;
    private static int _days;

    private static void Prefix(CalendarController._NextDayLoop_d__54 __instance)
    {
        try
        {
            if (__instance.__1__state == Starting) { _days = 0; Skips.Begin(); }
            if (__instance.__1__state != DayDone) return;
            if (DayAdvance.ShouldKeepSkipping(++_days) is not { } more) return;
            __instance._daysPassed_5__4 = more ? Math.Min(__instance._daysPassed_5__4, Limit - 1) : Limit;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not change how long the skip is: {e}"); }
    }
}

/// <summary>Continue and skip both work out each day in this coroutine. It returns false when it has finished.</summary>
[HarmonyPatch(typeof(CalendarController._DoNextDayEngine_d__71), nameof(CalendarController._DoNextDayEngine_d__71.MoveNext))]
internal static class DayBegunPatch
{
    private static void Postfix(bool __result)
    {
        if (__result) return;
        DayAdvance.HasBegun();
        Ui.Safely("the Home panels after a day", HomePanels.DayDone);
    }
}
