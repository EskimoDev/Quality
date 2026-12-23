using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using HarmonyLib;
using UnityEngine;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class AutosaveTests
{
    private const string Mod = "eskimodev.quality";
    private const string Setting = "Speed:FewerAutosaves";
    private const float StepTimeout = 20f;
    private const float LoadTimeout = 60f; // The first career after a start is slow with several games open.
    private static readonly CareerData<Note> Data = new(Plugin.Id + ".autosaves");
    private static int _writes;

    public sealed class Note { public long Day { get; set; } }

    internal static void Register()
    {
        var harmony = new Harmony(Plugin.Id + ".autosaves");
        harmony.Patch(AccessTools.Method(typeof(SaveWriter), nameof(SaveWriter.Write)),
            postfix: new HarmonyMethod(typeof(AutosaveTests), nameof(Written)));
        Tests.BuiltIn("autosaves: Continue and reload", Mod, ContinueAndReload, opens: true);
        Tests.BuiltIn("autosaves: manual save and skip", Mod, ManualAndSkip, opens: true);
        Tests.BuiltIn("autosaves: match result", Mod, MatchResult, opens: true);
        TestCommands.Register("autosave-quit", "autosave-quit arm|quit|verify: prepare a skipped save, close with Unity if requested, or check it after restart.", Quit);
    }

    private static void Written(bool __runOriginal)
    {
        if (__runOriginal) Interlocked.Increment(ref _writes);
    }
    private static int Writes() => Volatile.Read(ref _writes);
    private static Wait WriterIdle() => Wait.Until(() => SaveWriter._writer?.IsAlive != true, "the save writer to finish", StepTimeout);
    private static DateTime Today() => new DateTime(GlobalValues.CurrentDate.Ticks).Date;
    private static long SavedDay(string slot) => new DateTime(SlotController.LoadSlot(slot).GlobalValuesData.CurrentDate.Ticks).Date.Ticks;

    private static IEnumerable<Wait> WithinStep(IEnumerable<Wait> steps, string what, float limit = StepTimeout)
    {
        var deadline = Time.realtimeSinceStartup + limit;
        foreach (var wait in steps)
        {
            var left = deadline - Time.realtimeSinceStartup;
            if (left <= 0) throw new TestFailed($"waited {limit:0}s for {what}");
            var seconds = Math.Min(wait.Seconds, left);
            yield return wait.Done is { } done ? Wait.Until(done, wait.For, seconds) : Wait.Pause(seconds);
            if (Time.realtimeSinceStartup >= deadline) throw new TestFailed($"waited {limit:0}s for {what}");
        }
    }

    private static IEnumerable<Wait> ContinueAndReload()
    {
        Dictionary<string, string>? playedNormally = null, loadedNormally = null;
        foreach (var fewer in new[] { false, true })
        {
            foreach (var wait in WithinStep(BuiltInCommands.Fresh(null), "the clean career to open", LoadTimeout)) yield return wait;
            Set(Mod, Setting, fewer);
            HoldClock();
            yield return WriterIdle();

            var slot = SlotController.CurrentSlot;
            var end = Today().AddDays(6);
            while (end.Day % 3 == 1) end = end.AddDays(1);
            var total = 0;
            while (Today() < end)
            {
                var from = Today();
                var before = Writes();
                foreach (var wait in Continue()) yield return wait;
                var expected = !fewer || Today().Month != from.Month || Today().Day % 3 == 1 ? 1 : 0;
                var written = Writes() - before;
                Same(expected, written, $"career writes on {Today():dd MMM}");
                total += written;
            }
            TestCommands.Print($"{total} Continue saves with fewer autosaves {(fewer ? "on" : "off")}");
            if (fewer) Check(SavedDay(slot) < end.Ticks, "the last Continue saved before leaving");
            Data.Value.Day = Today().Ticks;
            var beforeExit = Writes();
            Check(GamePages.Open("settings"), "Settings didn't open");
            yield return Wait.Until(() => BuiltInCommands.Active<BackToMainMenuBtn>().Length > 0, "the Back to Main Menu button", StepTimeout);
            BuiltInCommands.Active<BackToMainMenuBtn>().Single().OnClick();
            yield return Wait.Until(() => BuiltInCommands.InMainMenu && !GameEvents.IsCareerOpen,
                "the Back to Main Menu button's transition", StepTimeout);
            yield return WriterIdle();
            Same(1, Writes() - beforeExit, "writes when returning to the main menu");
            Same(end.Ticks, SavedDay(slot), "day in the save after leaving");
            var played = Files(slot);

            foreach (var wait in WithinStep(BuiltInCommands.Load(slot), "the saved career to reopen", LoadTimeout)) yield return wait;
            Same(end, Today(), "reloaded day");
            Same(end.Ticks, Data.Value.Day, "reloaded mod data");
            HoldClock();
            SlotController.AutoSave();
            yield return WriterIdle();
            var loaded = Files(slot);
            if (!fewer) (playedNormally, loadedNormally) = (played, loaded);
            else
            {
                Compare(playedNormally!, played, "on leaving");
                Compare(loadedNormally!, loaded, "after loading and saving again");
            }
        }
    }

    /// <summary>The game's clock moves on with real time, so a slower computer saves a later minute. That has nothing to do with the option.</summary>
    private static void HoldClock()
    {
        foreach (var clock in Resources.FindObjectsOfTypeAll<TimeController>()) clock.enabled = false;
        GlobalValues.CurrentDate = new(Today().AddHours(8).Ticks);
    }

    private static IEnumerable<Wait> Continue()
    {
        var next = Today().AddDays(1);
        Situation.Clear();
        // Keep the whole-career comparison away from the quick match's own random choices.
        SkipIf(GlobalValues.TryGetTodayMatch(out _), "use a baseline without a player match in the Continue test days");
        foreach (var wait in WithinStep(QualityTests.AdvanceWithoutPause(skip: false), "Continue to finish")) yield return wait;
        yield return WriterIdle();
        Same(next, Today(), "day after Continue");
    }

    private static Dictionary<string, string> Files(string slot)
    {
        var root = BackupStorage.GetSlotPath(slot);
        var files = Directory.EnumerateFiles(root, "*.mpack", SearchOption.AllDirectories)
            .Where(path => Path.GetFileName(path) != "SlotMeta.mpack")
            // The game keeps the save before the last one here, which is an older day when saves were left out.
            .Where(path => !Path.GetRelativePath(root, path).StartsWith(Path.Combine("Backups", "prev"))).Append(Data.FilePath);
        return files.ToDictionary(path => Path.GetRelativePath(root, path), path =>
        {
            using var stream = File.OpenRead(path);
            using var sha = SHA256.Create();
            return Convert.ToHexString(sha.ComputeHash(stream));
        });
    }

    private static void Compare(Dictionary<string, string> normal, Dictionary<string, string> fewer, string when)
    {
        Same(normal.Count, fewer.Count, $"career file count {when}");
        foreach (var (file, hash) in normal) Same(hash, fewer.GetValueOrDefault(file), $"{file} {when}");
    }

    private static IEnumerable<Wait> OmitOne()
    {
        yield return WriterIdle();
        while (true)
        {
            var before = Writes();
            var from = Today();
            foreach (var wait in Continue()) yield return wait;
            if (Today().Month != from.Month || Today().Day % 3 == 1) continue;
            Same(before, Writes(), "writes after the omitted Continue save");
            yield break;
        }
    }

    private static IEnumerable<Wait> ManualAndSkip()
    {
        foreach (var wait in WithinStep(BuiltInCommands.Fresh(null), "the clean career to open", LoadTimeout)) yield return wait;
        Set(Mod, Setting, true);
        foreach (var wait in OmitOne()) yield return wait;
        var slot = SlotController.CurrentSlot;
        Data.Value.Day = Today().Ticks;
        var before = Writes();
        SlotController.AutoSave();
        yield return WriterIdle();
        Same(1, Writes() - before, "writes after a requested save");
        Same(Today().Ticks, SavedDay(slot), "day in the requested save");

        var end = Today().AddDays(1);
        while (end.Day % 3 == 1) end = end.AddDays(1);
        Situation.Clear();
        SkipIf(GlobalValues.TryGetTodayMatch(out _), "use a baseline without a match on the skip day");
        Set(Mod, "Cheats:Enabled", true);
        Set(Mod, "SkipToDate", end.ToString("yyyy-MM-dd"));
        before = Writes();
        Data.Value.Day = end.Ticks;
        foreach (var wait in WithinStep(QualityTests.AdvanceWithoutPause(skip: true), "Skip to finish")) yield return wait;
        yield return WriterIdle();
        Same(end, Today(), "day at the end of the skip");
        Same(1, Writes() - before, "writes at the end of the skip");
        Same(end.Ticks, SavedDay(slot), "day in the save after a skip");

        foreach (var wait in WithinStep(BuiltInCommands.Load(slot), "the saved career to reopen", LoadTimeout)) yield return wait;
        Same(end, Today(), "reloaded date after the skip");
        Same(end.Ticks, Data.Value.Day, "reloaded mod data after the skip");
    }

    private static IEnumerable<Wait> MatchResult()
    {
        // Not every clean career has a match soon, so one can be kept for this test with "baseline <slot> match".
        var career = Directory.Exists(Path.Combine(SeparateSaves.Folder, "Baseline-match")) ? "match" : null;
        foreach (var fewer in new[] { false, true })
        {
            foreach (var wait in WithinStep(BuiltInCommands.Fresh(career), "the clean career to open", LoadTimeout)) yield return wait;
            Set(Mod, Setting, fewer);
            for (var days = 0; days < 14 && !GlobalValues.TryGetTodayMatch(out _); days++)
                foreach (var wait in Continue()) yield return wait;
            SkipIf(!GlobalValues.TryGetTodayMatch(out _), "keep a career within two weeks of a match with: baseline <slot> match");
            yield return WriterIdle();
            var before = Writes();
            Situation.Clear();
            BuiltInCommands.Press("ContinueBtn");
            yield return Wait.Until(() => BuiltInCommands.Active<PopupStartDebugMatch>().Length > 0, "the match preview", StepTimeout);
            var match = GlobalValues.CurrentMatch;
            var id = match.Id;
            BuiltInCommands.Active<PopupStartDebugMatch>()[0].FastResult();
            yield return WriterIdle();
            Same(1, Writes() - before, $"writes for an instant match with fewer autosaves {(fewer ? "on" : "off")}");
            Check(match.Team1Score + match.Team2Score > 0, "the match has no result");
            var score = (match.Team1Score, match.Team2Score, match.MapStatsIds.Count);
            // The game logs an error if its result window is still open when another career loads.
            yield return Wait.Until(() => BuiltInCommands.Active<WinLossPopup>().Length > 0, "the result window", StepTimeout);
            foreach (var result in BuiltInCommands.Active<WinLossPopup>()) result.gameObject.SetActive(false);
            foreach (var wait in WithinStep(BuiltInCommands.Load(SlotController.CurrentSlot), "the saved career to reopen", LoadTimeout)) yield return wait;
            var saved = MatchStorage.Get(id) ?? throw new TestFailed("the match is missing after reloading");
            Same(score, (saved.Team1Score, saved.Team2Score, saved.MapStatsIds.Count), "the reloaded result and maps");
        }
    }

    private static IEnumerable<Wait> Quit(string[] args)
    {
        var marker = Path.Combine(SeparateSaves.Folder, "autosave-quit.txt");
        switch (args.SingleOrDefault())
        {
            case "arm":
            case "quit":
                Set(Mod, Setting, true); // Any other change of a setting would undo Speed.FewerAutosaves.
                foreach (var wait in OmitOne()) yield return wait;
                var slot = SlotController.CurrentSlot;
                var day = Today().Ticks;
                Check(SavedDay(slot) < day, "the game already saved the test day");
                Data.Value.Day = day;
                File.WriteAllLines(marker, new[] { slot, day.ToString() });
                TestCommands.Print("The Continue save was skipped. Close the game now, then run autosave-quit verify after restarting.");
                if (args[0] == "quit") Application.Quit();
                break;
            case "verify":
                var expected = File.ReadAllLines(marker);
                var ticks = long.Parse(expected[1]);
                Same(ticks, SavedDay(expected[0]), "day saved on exit");
                foreach (var wait in WithinStep(BuiltInCommands.Load(expected[0]), "the saved career to reopen", LoadTimeout)) yield return wait;
                Same(ticks, Today().Ticks, "day after reopening");
                Same(ticks, Data.Value.Day, "mod data saved on exit");
                File.Delete(marker);
                break;
            default:
                TestCommands.Fail("use autosave-quit arm, quit or verify");
                break;
        }
    }
}
