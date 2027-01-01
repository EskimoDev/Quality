using System;
using System.Threading;
using HarmonyLib;
using UnityEngine;

namespace QualityLib;

internal static class Autosaves
{
    private static readonly string Part = Mark("fewer autosaves");
    private const float QuitTimeout = 10f;
    internal sealed record Deferred(int Career, string Slot, IntPtr Club);

    private static bool _attached, _ready, _quitSaveRequested;
    private static float? _quitBy;
    private static Deferred? _deferred;
    private static Deferred? _releasedQuit;

    private static Deferred? Pending => Volatile.Read(ref _deferred);

    internal static Deferred? ForSave()
    {
        try { return Pending is { } deferred && IsCurrent(deferred) ? deferred : null; }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check which career is saving. {e}"); return null; }
    }

    internal static void Attach()
    {
        if (_attached) return;
        _attached = true;
        // The coroutine state below belongs to this version of the game.
        if (GameCheck.Version != GameCheck.TestedOn) { GameCheck.Broke(Part, $"only works on game version {GameCheck.TestedOn}"); return; }
        var patches = new[] { typeof(ContinueSaveScope), typeof(MeasuredSavePatch), typeof(CloudQuitSavePatch) };
        Plugin.Need(Part, patches);
        if (!Array.TrueForAll(patches, Plugin.IsAttached) || !Plugin.IsAttached(typeof(FramePatch)) ||
            !Plugin.IsAttached(typeof(SaveStartedPatch)) || !Plugin.IsAttached(typeof(SaveWrittenPatch)))
        {
            GameCheck.Broke(Part, "something it needs is off");
            return;
        }
        try
        {
            Application.wantsToQuit += (Func<bool>)BeforeQuit;
            _ready = true;
        }
        catch (Exception e) { GameCheck.Broke(Part, e.Message); Plugin.Logger.LogError($"Could not add the save before closing the game. {e}"); }
    }

    internal static bool KeepSave(int startingMonth)
    {
        if (!_ready || !Speed.FewerAutosaves || _quitBy != null || startingMonth == 0) return true;
        try
        {
            if (!GameEvents.IsCareerOpen || GlobalValues.IsTutorial || SceneController.Instance?.CurrentState != GameState.Managing ||
                SlotController.CurrentSlot is not { Length: > 0 } slot || GlobalValues.DataTeam is not { } club) return true;
            var date = new DateTime(GlobalValues.CurrentDate.Ticks);
            if (date.Month != startingMonth || date.Day % 3 == 1) return true;
            if (MatchSaves.Enabled && !MatchSaves.CanOmit()) return true;
            // The save at the start of a watched match can be left out, so this one has to hold the day.
            if (MatchSaves.Enabled && GlobalValues.TodayMatches.Snapshot().Exists(MatchSaves.IsNewUserMatch)) return true;
            Volatile.Write(ref _deferred, new Deferred(GameEvents.Career, slot, club.Pointer));
            return false;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check whether to save on Continue. {e}"); return true; }
    }

    // A save already on the writer can cover an omitted save, but cannot cover a later omission.
    internal static void Written(Deferred deferred) => Interlocked.CompareExchange(ref _deferred, null, deferred);

    // A day still owed a save belongs to this career even after the club changes.
    internal static void MovingTo(DataTeam club)
    {
        if (ForSave() is { } pending)
            Interlocked.CompareExchange(ref _deferred, pending with { Club = club.Pointer }, pending);
    }

    private static bool IsCurrent(Deferred deferred) => GameEvents.IsCareerOpen && deferred.Career == GameEvents.Career &&
        deferred.Slot == SlotController.CurrentSlot && deferred.Club == GlobalValues.DataTeam?.Pointer;

    // MovingTo needs IsCurrent even while a successful move briefly blocks saving.
    internal static bool CanSaveOnQuit(Deferred deferred) => !ClubMove.SavingBlocked && IsCurrent(deferred);

    internal static bool BeforeQuit()
    {
        try
        {
            if (MatchSaves.QuittingDuringMatch()) return true;
            if (Pending is not { } deferred || ReferenceEquals(deferred, _releasedQuit) || !CanSaveOnQuit(deferred)) return true;
            if (IsAsking)
            {
                // Closing the game again is an answer too, so nobody is stuck if the window can't be used. A second click can still be from before it.
                if (Time.realtimeSinceStartup < _askedAt + 1f) return false;
                _releasedQuit = deferred;
                ModMenu.Close();
                return true;
            }
            _quitBy ??= Time.realtimeSinceStartup + QuitTimeout;
            return false;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check the save before quitting. {e}"); }
        return true;
    }

    internal static void Tick()
    {
        if (_quitBy is not { } deadline) return;
        var deferred = Pending;
        var failed = false;
        try
        {
            if (deferred != null && CanSaveOnQuit(deferred) && !MatchSaves.QuittingDuringMatch())
            {
                if (Time.realtimeSinceStartup >= deadline)
                {
                    failed = true;
                    Plugin.Logger.LogWarning($"The save before closing did not finish within {QuitTimeout:0} seconds.");
                }
                else
                {
                    // AutoSave joins the previous writer itself. Only call it when the game and writer are idle.
                    if (WorldHandover.InProgress || SceneController.Instance?.CurrentState != GameState.Managing ||
                        CalendarController.Instance?.IsDayInProgress != false || SaveWriter._writer?.IsAlive == true) return;
                    if (ReferenceEquals(Pending, deferred))
                    {
                        if (!_quitSaveRequested)
                        {
                            _quitSaveRequested = true;
                            SlotController.AutoSave();
                            return;
                        }
                        failed = true;
                        Plugin.Logger.LogWarning("The save before closing failed.");
                    }
                }
            }
        }
        catch (Exception e) { failed = deferred != null; Plugin.Logger.LogError($"Could not save before closing the game. {e}"); }

        _quitBy = null;
        _quitSaveRequested = false;
        // Without the question on screen, the game closes. It must never be stuck open.
        if (failed && Ask()) return;
        Release(deferred);
    }

    /// <summary>A resumed request must reach both of the game's quit handlers, even if the save failed.</summary>
    private static void Release(Deferred? deferred)
    {
        _releasedQuit = deferred;
        Quit();
    }

    private static void Quit()
    {
        try { Application.Quit(); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not resume closing the game. {e}"); }
    }

    private static readonly MenuPage Question = ModMenu.Window(Plugin.Id, Mark("Your progress is not saved")).Choices(500f, close: false);
    private static float _askedAt;

    private static bool IsAsking => MenuWindow.Current?.Page == Question;

    /// <summary>False if the question could not be shown. Closing its window keeps the game open, and closing the game later tries the save again.</summary>
    private static bool Ask()
    {
        Ui.Safely("the question about the save before closing", () =>
        {
            Question.Clear()
                .Note(T("The save before closing the game failed or took too long, so your latest days are not saved. The disk may be full, or another program may be using the save. If you close the game again while this window is open, it closes without saving."))
                .Button(T("Save and close the game"), T("Try again"), () => { ModMenu.Close(); Quit(); },
                    T("Tries the same save once more."))
                .Button(T("Go back to the career"), T("Keep playing"), ModMenu.Close,
                    T("The next save includes these days."))
                .Button(T("Close the game anyway"), T("Quit without saving"), () => { ModMenu.Close(); Release(Pending); },
                    T("You lose everything since the last save that worked."));
            ModMenu.Open(Question);
            _askedAt = Time.realtimeSinceStartup;
        });
        return IsAsking;
    }
}

[HarmonyPatch(typeof(CalendarController._NextDay_d__53), nameof(CalendarController._NextDay_d__53.MoveNext))]
internal static class ContinueSaveScope
{
    [ThreadStatic] internal static int StartingMonth;

    private static void Prefix(CalendarController._NextDay_d__53 __instance, out int __state)
    {
        __state = StartingMonth;
        StartingMonth = 0;
        try
        {
            // State 3 resumes just before AutoSaveMeasured. The skip uses a different coroutine.
            if (Speed.FewerAutosaves && __instance.__1__state == 3) StartingMonth = __instance._month_5__2;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not follow the Continue save. {e}"); }
    }

    private static void Finalizer(int __state) => StartingMonth = __state;
}

[HarmonyPatch(typeof(CalendarController), nameof(CalendarController.AutoSaveMeasured))]
internal static class MeasuredSavePatch
{
    private static bool Prefix() => Autosaves.KeepSave(ContinueSaveScope.StartingMonth);
}

[HarmonyPatch(typeof(CloudQuitWindow), nameof(CloudQuitWindow.HoldQuit))]
internal static class CloudQuitSavePatch
{
    // The cloud handler can stop Unity from calling later wantsToQuit handlers.
    private static bool Prefix(ref bool __result)
    {
        if (Autosaves.BeforeQuit()) return true;
        __result = false;
        return false;
    }
}
