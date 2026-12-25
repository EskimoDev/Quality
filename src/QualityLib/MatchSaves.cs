using System;
using System.Threading;
using HarmonyLib;

namespace QualityLib;

internal static class MatchSaves
{
    private static readonly string Part = Mark("One save per match");
    private static bool _attached, _ready;
    private static int _warned, _watchedCareer = -1, _failedCareer = -1, _failureCount;
    private static string? _watchedMatch;
    private static Il2CppSystem.Threading.Thread? _retry;

    internal readonly record struct Retry(int Failure, IntPtr? Writer);

    internal static bool Enabled => _ready && Speed.OneSavePerMatch;

    internal static void Attach()
    {
        if (_attached) return;
        _attached = true;
        try
        {
            if (GameCheck.Version != GameCheck.TestedOn)
                throw new InvalidOperationException($"Only works on game version {GameCheck.TestedOn}.");
            var patches = new[] { typeof(WatchedStartSaveScope), typeof(SkipMatchSaveScope), typeof(SkipResultSaveScope), typeof(MatchAutoSavePatch) };
            Plugin.Need(Part, patches);
            if (!Array.TrueForAll(patches, Plugin.IsAttached)) throw new InvalidOperationException("A save hook is unavailable.");
            SlotController.OnException += (Il2CppSystem.Action<SlotException>)(Action<SlotException>)SaveFailed;
            _ready = true;
        }
        catch (Exception e)
        {
            GameCheck.Broke(Part, e.Message);
            Warn(e.Message);
        }
    }

    internal static void Warn(string reason)
    {
        if (Interlocked.Exchange(ref _warned, 1) == 0) Plugin.Logger.LogWarning($"Could not omit an extra match save. {reason}");
    }

    internal static bool CanFollowMatch()
    {
        if (!Enabled || !GameEvents.IsCareerOpen || GlobalValues.IsTutorial) return false;
        if (SceneController.Instance == null || MatchesEngine.Instance == null || GlobalValues.DataTeam == null ||
            string.IsNullOrEmpty(SlotController.CurrentSlot))
        {
            Warn("The career or match engine is missing.");
            return false;
        }
        return SceneController.Instance.CurrentState == GameState.Managing && !WorldHandover.InProgress;
    }

    internal static bool IsNewUserMatch(DataMatch match) => !match.IsMatchOver && !match.ByTechicalIssue &&
        match.Type != TypeMatch.TRAINING && (DataTeam.IsOwnedByUser(match.Team1Id) || DataTeam.IsOwnedByUser(match.Team2Id));

    internal static void WatchedStartOmitted(DataMatch match)
    {
        _watchedMatch = match.Id;
        _watchedCareer = GameEvents.Career;
    }

    // The starting save is only left out when Fewer autosaves owes nothing, so the last save on disk is from just before the match. Quitting must use that one.
    internal static bool QuittingDuringMatch() => _watchedCareer == GameEvents.Career &&
        (WorldHandover.InProgress || SceneController.Instance?.CurrentState == GameState.Simulating) &&
        _watchedMatch != null && (GlobalValues.CurrentMatch?.Id == _watchedMatch || GlobalValues.SuspendedUserMatch?.Id == _watchedMatch);

    private static void SaveFailed(SlotException error)
    {
        try
        {
            if (error?.Type != SlotExceptionType.AutoSave) return;
            _retry = null;
            _failureCount++;
            _failedCareer = GameEvents.Career;
        }
        catch (Exception e) { Warn(e.Message); }
    }

    // AutoSave normally joins the last writer and reports any error. Leave it that work if the outcome is still unknown.
    internal static bool CanOmit()
    {
        if (SaveWriter._writer?.IsAlive == true || SaveWriter._failure != null) return false;
        if (_failedCareer != GameEvents.Career) return true;
        if (_retry?.IsAlive != false) return false;
        _failedCareer = -1;
        _retry = null;
        return true;
    }

    internal static Retry? RetryBeforeSave() => _failedCareer == GameEvents.Career
        ? new Retry(_failureCount, SaveWriter._writer?.Pointer) : null;

    internal static void ObserveRetry(Retry? before)
    {
        if (before is { } attempt && attempt.Failure == _failureCount && _failedCareer == GameEvents.Career &&
            SaveWriter._writer is { } writer && writer.Pointer != attempt.Writer)
            _retry = writer;
    }
}

[HarmonyPatch(typeof(PopupStartDebugMatch), nameof(PopupStartDebugMatch.StartSimulation))]
internal static class WatchedStartSaveScope
{
    [ThreadStatic] internal static DataMatch? Match;

    private static void Prefix(out DataMatch? __state)
    {
        __state = Match;
        Match = null;
        try
        {
            if (!MatchSaves.CanFollowMatch()) return;
            if (GlobalValues.CurrentMatch is not { Id.Length: > 0 } match) { MatchSaves.Warn("The match to watch is missing."); return; }
            if (GlobalValues.SuspendedUserMatch == null && !GlobalValues.WatchingMatch && MatchSaves.IsNewUserMatch(match)) Match = match;
        }
        catch (Exception e) { MatchSaves.Warn(e.Message); }
    }

    private static void Finalizer(DataMatch? __state) => Match = __state;
}

[HarmonyPatch(typeof(CalendarController._NextDayLoop_d__54), nameof(CalendarController._NextDayLoop_d__54.MoveNext))]
internal static class SkipMatchSaveScope
{
    [ThreadStatic] internal static bool ChecksEvents;

    private static void Prefix(CalendarController._NextDayLoop_d__54 __instance, out bool __state)
    {
        __state = ChecksEvents;
        ChecksEvents = false;
        try
        {
            // Before stepping the first day and after working out a day, the loop checks for events.
            // Its branches that end a match return true from CheckForEvents,
            // so this same MoveNext calls AutoSaveMeasured before handing the day back or making a backup.
            ChecksEvents = MatchSaves.Enabled && __instance.__1__state is 0 or 3;
        }
        catch (Exception e) { MatchSaves.Warn(e.Message); }
    }

    private static void Finalizer(bool __state) => ChecksEvents = __state;
}

[HarmonyPatch(typeof(MatchesEngine), nameof(MatchesEngine.EndMatch), typeof(DataMatch), typeof(SeriesResult), typeof(bool))]
internal static class SkipResultSaveScope
{
    [ThreadStatic] internal static DataMatch? Match;

    private static void Prefix(DataMatch? __0, out DataMatch? __state)
    {
        __state = Match;
        Match = null;
        try
        {
            if (!SkipMatchSaveScope.ChecksEvents || !MatchSaves.CanFollowMatch()) return;
            if (__0 == null) { MatchSaves.Warn("The match ending a skip is missing."); return; }
            if (MatchSaves.IsNewUserMatch(__0) && __0.Date.Date.Ticks == GlobalValues.CurrentDate.Date.Ticks) Match = __0;
        }
        catch (Exception e) { MatchSaves.Warn(e.Message); }
    }

    private static void Finalizer(DataMatch? __state) => Match = __state;
}

[HarmonyPatch(typeof(SlotController), nameof(SlotController.AutoSave))]
internal static class MatchAutoSavePatch
{
    private static bool Prefix(out MatchSaves.Retry? __state)
    {
        __state = null;
        try
        {
            __state = MatchSaves.RetryBeforeSave();
            if (!MatchSaves.Enabled || (WatchedStartSaveScope.Match == null && SkipResultSaveScope.Match == null) || !MatchSaves.CanOmit()) return true;
            // While Fewer autosaves owes a save, this one has to be written, or quitting in the match would lose those days too.
            if (WatchedStartSaveScope.Match is { IsMatchOver: true, ByTechicalIssue: true } start && Autosaves.ForSave() == null &&
                GlobalValues.CurrentMatch?.Pointer == start.Pointer &&
                (WorldHandover.InProgress || SceneController.Instance?.CurrentState == GameState.Simulating))
            {
                WatchedStartSaveScope.Match = null;
                MatchSaves.WatchedStartOmitted(start);
                return false;
            }
            if (SkipResultSaveScope.Match is { IsMatchOver: true } result && result.Team1Score + result.Team2Score > 0 &&
                GlobalValues.CurrentMatch == null)
            {
                SkipResultSaveScope.Match = null;
                return false;
            }
        }
        catch (Exception e) { MatchSaves.Warn(e.Message); }
        return true;
    }

    private static void Postfix(bool __runOriginal, MatchSaves.Retry? __state)
    {
        try { if (__runOriginal) MatchSaves.ObserveRetry(__state); }
        catch (Exception e) { MatchSaves.Warn(e.Message); }
    }
}
