using System;
using System.Collections.Generic;
using System.Linq;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;
using static QualityLib.TestTools.WorldCupTests;

namespace QualityLib.TestTools;

/// <summary>The national events over real days of a test career, with its own club calendar. The other tests use a made-up clock.</summary>
internal static class CupRun
{
    private static readonly List<string> Found = new(); // The errors of the last run.
    private static bool _running;
    private static DateTime _stop;

    internal static void Register()
    {
        TestCommands.Register("cswcrun", "cswcrun <days>: switches the CSWC, the Nations Masters and the January and May cups on, takes the job offers, skips that many days and lists every edition and error. Changes the open test career.", Run);
        DayAdvance.After(Plugin.Id, () => { if (_running) Collect(); });
        Tests.BuiltIn("nations masters: cswcrun passes just the days asked for", PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(Short), fresh: true);
    }

    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    /// <summary>Ends a skip on the right day, as Skip to date does, but without turning cheats on.</summary>
    private static bool? Keep(int days) => Today < _stop;

    private static IEnumerable<Wait> Run(string[] words)
    {
        Check(InCareer && GameEvents.IsCareerOpen, "open a test career first");
        var days = words.Length == 1 && int.TryParse(words[0], out var number) ? number : 0;
        Check(days > 0, "use cswcrun <days>, such as cswcrun 75");
        ModMenu.Close();
        CupScreens.Restore();
        foreach (var wait in TestCommands.Run("cswcstage real")) yield return wait;

        // The Masters first. From 1 December on, the World Cup would otherwise take its place at once.
        Set(PlusTests.Mod, "QPMasters", true);
        Set(PlusTests.Mod, "QPCups", true);
        CupPageTests.SwitchOn();
        using var settings = new Tests.Settings(); // Puts back what is set from here on.
        Set(PlusTests.Mod, "SkipWorldCup", true); // Otherwise the skip stops on each of our match days.
        var (from, end, undismissable) = (Today, Today.AddDays(days), GlobalValues.ManagerUndismissable);
        Errors.Take(); // Those from before.
        Found.Clear();
        _running = true;
        DayAdvance.KeepSkipping += Keep;
        try
        {
            GlobalValues.ManagerUndismissable = true; // Invitations are left unanswered, and a year without a match ends a career.
            Accept();
            while (Today < end)
            {
                // A week is the game's own longest skip, and every offer is open for longer.
                _stop = Today.AddDays(Math.Min(7, (end - Today).Days));
                foreach (var wait in BuiltInCommands.Until(_stop)) yield return wait;
                Accept();
            }
        }
        finally
        {
            _running = false;
            DayAdvance.KeepSkipping -= Keep;
            GlobalValues.ManagerUndismissable = undismissable;
            Collect();
            TestCommands.Print($"{from:d MMM yyyy} to {Today:d MMM yyyy}, {(Today - from).Days} of {days} days");
            Show();
        }
    }

    private static void Accept()
    {
        if (Ask("WorldCup", "get_Coming") is { } cup && Field(cup, "Job").ToString() == "Offered" && Ask("WorldCup", "Answer", true) is true)
            TestCommands.Print($"{Today:d MMM yyyy}: took the job with {Field(cup, "Coach")}, {Field(cup, "Event")} {Field(cup, "Year")}");
    }

    /// <summary>Parts of a day run before and after this is called, so an error can belong to the day before.</summary>
    private static void Collect() => Found.AddRange(Errors.Take().Select(e => $"by {Today:d MMM yyyy}: {e}"));

    private static void Show()
    {
        if (Ask("WorldCup", "get_Book") is not { } book) TestCommands.Print("The CSWC is off or paused, so there are no editions to list.");
        else
        {
            var cups = Rows(book, "History").Cast<object>().ToList();
            if (Field(book, "Current") is { } current) cups.Add(current);
            if (Field(book, "Ahead") is { } ahead) cups.Add(ahead);
            if (cups.Count == 0) TestCommands.Print("no editions");
            foreach (var cup in cups) Show(cup);
        }
        TestCommands.Print(Found.Count == 0 ? "No day logged an error." : $"{Found.Count} errors were logged:");
        foreach (var error in Found) TestCommands.Print("  " + error);
    }

    private static void Show(object cup)
    {
        var (moves, coach, champion) = (Field(cup, "Event").ToString() != "WorldCup", (string)Field(cup, "Coach"), (string)Field(cup, "Champion"));
        DateTime DateOf(int day) => (DateTime)Call(cup, "DateOf", day)!;
        // One that found no free days only has a date to file it under.
        var dates = moves && Rows(cup, "Field").Count == 0 && Field(cup, "End").ToString() != "Playing" ? "not held"
            : $"{Read<DateTime>(cup, "FirstMatch"):d MMM yyyy} to {DateOf(8):d MMM yyyy}";
        TestCommands.Print($"{Field(cup, "Event")} {Field(cup, "Year")}: {dates}, {Field(cup, "End")}, champions {(champion == "" ? "none" : champion)}, "
            + (coach == "" ? $"no national job ({Field(cup, "Job")})" : $"you coach {coach}, target {Field(cup, "Goal")} {(champion == "" ? "open" : Field(cup, "Met") is true ? "met" : "missed")}"));
        if (coach == "") return;
        foreach (var match in Rows(cup, "Results").Cast<object>().Where(m => Call(m, "Has", coach) is true))
        {
            var first = Field(match, "One").Equals(coach);
            var maps = Rows(match, "Maps").Cast<object>().Select(m => (A: (int)Field(m, "A"), B: (int)Field(m, "B"))).Select(m => first ? m : (A: m.B, B: m.A));
            TestCommands.Print($"  {DateOf((int)Field(match, "Day")):d MMM}: {(Field(match, "Winner").Equals(coach) ? "won" : "lost")} against {Field(match, first ? "Two" : "One")}, {string.Join(", ", maps.Select(m => $"{m.A}-{m.B}"))}");
        }
    }

    private static IEnumerable<Wait> Short()
    {
        var from = Today;
        foreach (var wait in TestCommands.Run("cswcrun 9")) yield return wait; // More than one skip, and the second one is short.
        Same(from.AddDays(9), Today, "the date after nine days");
        Same("", string.Join(" | ", Found), "errors in nine days");
        Check(Ask("WorldCup", "get_Book") != null && new[] { "QPMasters", "QPCups" }.All(key => ConfigOf(PlusTests.Mod).Single(s => s.Key.Key == key).Value.BoxedValue is true), "the events aren't on");
    }
}
