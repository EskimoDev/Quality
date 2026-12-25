using System.Collections.Generic;
using HarmonyLib;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Fewer autosaves and One save per match together: quitting during a match may lose the match, but no day before it.</summary>
internal static class MatchDaySaveTests
{
    private const string Mod = "eskimodev.quality";
    private static bool _schedule;
    private static DataMatch? _scheduled;

    internal static void Register()
    {
        var harmony = new Harmony(Plugin.Id + ".matchdaysaves");
        harmony.Patch(AccessTools.Method(typeof(CalendarController._NextDay_d__53), nameof(CalendarController._NextDay_d__53.MoveNext)),
            prefix: new HarmonyMethod(typeof(MatchDaySaveTests), nameof(BeforeContinueSave)));
        Tests.BuiltIn("native: match day saves, a match on the next day", Mod,
            () => AutosaveTests.WithinStep(NextDay(one: true), "the match on the next day", 90f), fresh: true);
        Tests.BuiltIn("native: match day saves, a match after a skipped save", Mod,
            () => AutosaveTests.WithinStep(AfterSkippedSave(), "the match after a skipped save", 90f), fresh: true);
        Tests.BuiltIn("native: match day saves, fewer autosaves alone", Mod,
            () => AutosaveTests.WithinStep(NextDay(one: false), "the match with fewer autosaves alone", 90f), fresh: true);
    }

    // The game clears the list of today's matches while it works out a day, and tournaments fill it again. State 3 comes after that, just before the save.
    private static void BeforeContinueSave(CalendarController._NextDay_d__53 __instance)
    {
        if (!_schedule || __instance.__1__state != 3) return;
        _schedule = false;
        _scheduled = MatchSaveTests.ScheduledMatch();
    }

    private static bool NextDaySavesAnyway()
    {
        var next = AutosaveTests.Today().AddDays(1);
        return next.Month != AutosaveTests.Today().Month || next.Day % 3 == 1;
    }

    private static IEnumerable<Wait> NextDay(bool one)
    {
        MatchSaveTests.Options(one, fewer: true);
        GlobalValues.CurrentMatch = null;
        do
        {
            foreach (var wait in AutosaveTests.OmitOne()) yield return wait;
        } while (NextDaySavesAnyway());

        var slot = SlotController.CurrentSlot;
        var before = AutosaveTests.Writes();
        _scheduled = null;
        _schedule = true;
        try
        {
            foreach (var wait in AutosaveTests.Continue()) yield return wait;
        }
        finally { _schedule = false; }
        var match = _scheduled ?? throw new TestFailed("the match was not scheduled before the Continue save");
        var onContinue = AutosaveTests.Writes() - before;
        var today = AutosaveTests.Today().Ticks;

        before = AutosaveTests.Writes();
        foreach (var wait in MatchSaveTests.StartWatched(match)) yield return wait;
        var atStart = AutosaveTests.Writes() - before;
        var savedDay = AutosaveTests.SavedDay(slot);
        var startedOnDisk = SlotController.LoadSlot(slot).GlobalValuesData.CurrentMatch?.Id;
        var id = match.Id;
        foreach (var wait in MatchSaveTests.LeaveWatched()) yield return wait;
        foreach (var wait in BuiltInCommands.RestoreBaseline(slot)) yield return wait;

        Same(one ? 1 : 0, onContinue, "writes on Continue to a day with a match");
        Same(one ? 0 : 1, atStart, "writes starting the match");
        Same(today, savedDay, "the day in the latest save while watching");
        Same(one ? null : id, startedOnDisk, "the match in the latest save while watching");
    }

    private static IEnumerable<Wait> AfterSkippedSave()
    {
        MatchSaveTests.Options(one: true, fewer: true);
        foreach (var wait in AutosaveTests.OmitOne()) yield return wait;
        var slot = SlotController.CurrentSlot;
        var today = AutosaveTests.Today().Ticks;
        var before = AutosaveTests.Writes();
        foreach (var wait in MatchSaveTests.StartWatched(MatchSaveTests.ScheduledMatch())) yield return wait;
        var atStart = AutosaveTests.Writes() - before;
        var savedDay = AutosaveTests.SavedDay(slot);
        foreach (var wait in MatchSaveTests.LeaveWatched()) yield return wait;
        foreach (var wait in BuiltInCommands.RestoreBaseline(slot)) yield return wait;

        Same(1, atStart, "writes starting a match while a day is not saved yet");
        Same(today, savedDay, "the day in the latest save while watching");
    }
}
