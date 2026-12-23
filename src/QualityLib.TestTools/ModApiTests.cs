using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class ModApiTests
{
    private const string Quality = "eskimodev.quality";
    private const string Name = "test-budget";
    private const BudgetType Budget = BudgetType.MARKETING;

    internal static void Register()
    {
        Later.Register(Plugin.Id, Name, data => Career.AddMoney(Budget, int.Parse(data!)));
        Tests.Register("later: saved calls stay with their career", Quality, SavedCalls, fresh: true);
        Tests.Register("later: missed date and missing handler", Quality, MissedDates, fresh: true);
        Tests.Register("key events: Home lines expire and are gone on reload", Quality, HomeLines, fresh: true);
    }

    private static DateTime Today() => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    private static IEnumerable<Wait> NextDay(int expectedChange)
    {
        var budget = Situation.Budget(Budget);
        foreach (var wait in AdvanceDay()) yield return wait;
        Same(budget + expectedChange, Situation.Budget(Budget), $"marketing budget on {Today():d}");
    }

    private static IEnumerable<Wait> AdvanceDay()
    {
        var date = Today().AddDays(1);
        Situation.Clear();
        SkipIf(GlobalValues.TryGetTodayMatch(out _), "use a baseline without a player match in the test days");
        foreach (var wait in QualityTests.AdvanceWithoutPause(skip: false)) yield return wait;
        Same(date, Today(), "date after Continue");
    }

    private static IEnumerable<Wait> SavedCalls()
    {
        const int Amount = 37;
        var slot = SlotController.CurrentSlot;
        var other = "quality-later-test-" + Guid.NewGuid().ToString("N");
        var source = BackupStorage.GetSlotPath(slot);
        var copy = BackupStorage.GetSlotPath(other);
        BuiltInCommands.SaveNow();
        try
        {
            // Open the same clean starting position in a separate slot, before it has any calls.
            foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(copy, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
            }
            Check(SlotController.ListUnpackedSlot(other), "the game did not register the separate slot");

            var due = Today().AddDays(2);
            var id = Later.In(Plugin.Id, 2, Name, Amount.ToString());
            Same(id, Later.On(Plugin.Id, due.AddDays(1), Name, Amount.ToString()), "id of the repeated request");
            var extra = Later.On(Plugin.Id, due.AddDays(1), Name, Amount.ToString(), allowDuplicate: true);
            Check(extra != id, "an explicit duplicate reused the first id");
            var cancelled = Later.On(Plugin.Id, due, Name, "1234");
            Check(Later.Cancel(Plugin.Id, cancelled), "could not cancel the call");
            BuiltInCommands.SaveNow();
            // This cancellation is deliberately unsaved. The original call must come back from disk.
            Check(Later.Cancel(Plugin.Id, id), "the first call was already gone");

            foreach (var wait in BuiltInCommands.Load(other)) yield return wait;
            Same(other, SlotController.CurrentSlot, "separate slot");
            Same(0, Later.Pending(Plugin.Id).Count, "calls in the separate career");
            for (var i = 0; i < 3; i++)
                foreach (var wait in NextDay(0)) yield return wait;

            foreach (var wait in BuiltInCommands.Load(slot)) yield return wait;
            foreach (var wait in NextDay(0)) yield return wait;
            foreach (var wait in NextDay(Amount)) yield return wait;
            foreach (var wait in NextDay(Amount)) yield return wait;
            BuiltInCommands.SaveNow();
            foreach (var wait in BuiltInCommands.Load(slot)) yield return wait;
            foreach (var wait in NextDay(0)) yield return wait;
        }
        finally
        {
            if (SlotController.CurrentSlot != other && Directory.Exists(copy)) SlotController.DeleteSlot(other);
        }
    }

    private static IEnumerable<Wait> MissedDates()
    {
        Later.In(Plugin.Id, 1, Name, "53");
        var orphan = Later.In(Plugin.Id, 90, "test-missing-handler");
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        foreach (var wait in NextDay(53)) yield return wait;
        var now = GlobalValues.CurrentDate;
        var budget = Situation.Budget(Budget);
        try
        {
            // Check the retention boundary without simulating two months of fixtures.
            GlobalValues.CurrentDate = now.AddDays(59);
            Later.RunDue();
            var waiting = Later.Pending(Plugin.Id);
            Check(waiting.Count == 1 && waiting[0].Id == orphan, "the missing handler's call was dropped early");
            GlobalValues.CurrentDate = now.AddDays(60);
            Later.RunDue();
            Same(0, Later.Pending(Plugin.Id).Count, "calls after 60 days without their handler");
            Same(budget, Situation.Budget(Budget), "marketing budget after the missed call ran once");
        }
        finally { GlobalValues.CurrentDate = now; }
    }

    private static IEnumerable<Wait> HomeLines()
    {
        const string Neutral = "Quality test neutral line";
        const string Good = "Quality test good line";
        const string Bad = "Quality test bad line";
        const string Long = "Quality test long-lived line";

        if (GamePages.Current != "home") GamePages.Open("home");
        yield return BuiltInCommands.PageReady("home", 0.5f);
        Check(!HasLine(Neutral) && !HasLine(Good) && !HasLine(Bad), "Home showed a line before the mod added it");
        KeyEvents.Add(Neutral);
        KeyEvents.Add(Good, Tone.Good, days: 2);
        KeyEvents.Add(Bad, Tone.Bad, days: 2);
        Check(HasLine(Neutral) && HasLine(Good) && HasLine(Bad), "Home did not draw all three lines");

        foreach (var wait in AdvanceDay()) yield return wait;
        Check(!HasLine(Neutral) && HasLine(Good) && HasLine(Bad), "the one-day line or the two-day lines had the wrong lifetime");
        foreach (var wait in AdvanceDay()) yield return wait;
        Check(!HasLine(Neutral) && !HasLine(Good) && !HasLine(Bad), "expired lines were still visible on Home");

        KeyEvents.Add(Long, days: 10);
        Check(HasLine(Long), "Home did not draw the line before saving");
        var slot = SlotController.CurrentSlot;
        BuiltInCommands.SaveNow();
        foreach (var wait in BuiltInCommands.Load(slot)) yield return wait;
        Check(GamePages.Current == "home", "the reloaded career did not open on Home");
        Check(!HasLine(Long), "Home still showed the mod's line after loading");

        static bool HasLine(string text) => BuiltInCommands.Active<HomeKeyEvent>().Any(row => row.txt.text.Contains(text, StringComparison.Ordinal));
    }
}
