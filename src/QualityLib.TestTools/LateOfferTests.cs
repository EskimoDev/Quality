using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using HarmonyLib;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.CupScreens;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;
using static QualityLib.TestTools.WorldCupTests;

namespace QualityLib.TestTools;

/// <summary>A national event that is switched on on the last day before its squads lock, and the job that "Not here" can cost.</summary>
internal static class LateOfferTests
{
    private const string WorldCup = "WorldCup", Masters = "Masters", JanuaryCup = "JanuaryCup", May = "MayCup";
    private static readonly string[] All = { WorldCup, Masters, JanuaryCup, May };

    internal static void Register()
    {
        Tests.BuiltIn("late offer: the CSWC switched on on 31 December, 1 January and 2 January", PlusTests.Mod, Cswc, fresh: true);
        Tests.BuiltIn("late offer: the last day of the Nations Masters and the small cups", PlusTests.Mod, Others, fresh: true);
        Tests.BuiltIn("late offer: the January Cup on the day of the CSWC final", PlusTests.Mod, Overlap, fresh: true);
        foreach (var ev in All)
            foreach (var answer in new[] { "accept", "decline", "nothing" })
                Tests.BuiltIn($"late offer: {ev}, the letter on switching on and {answer}", PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(() => Live(ev, answer)), fresh: true);
        Tests.BuiltIn("late offer: the job that a no can cost", PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(AtRisk), fresh: true);
    }

    private static string Text(object of, string field) => Field(of, field).ToString()!;

    /// <summary>The day the squads lock in the made-up calendar.</summary>
    private static DateTime LockOf(string ev) => ev switch { WorldCup => OnDay(-2), Masters => MastersFirst.AddDays(-1), _ => SmallFirst(ev) };

    /// <summary>Takes the offer on its last day, leaves it open in a copy, and goes on to the next day.</summary>
    private static void AnswerAndLock(object book, DateTime day, string schedule, string what, Action<object>? prepare = null, bool ahead = false)
    {
        var cup = Field(book, ahead ? "Ahead" : "Current");
        Check(cup != null, $"nothing is prepared, {what}");
        Same("Offered", Text(cup!, "Job"), $"the job, {what}");
        var country = Text(cup!, "Offer");
        var open = Make("CupBook", Saved(book));
        prepare?.Invoke(open);
        AccessTools.Field(open.GetType(), "Hold").SetValue(open, true); // Without a coach a cup of one day would be over at the lock.
        Check(Call(cup!, "Answer", true, day) is true, $"the offer can't be accepted, {what}");
        foreach (var one in new[] { book, open })
        {
            Advance(one, day, true, schedule);
            Advance(one, day.AddDays(1), schedule: schedule);
        }
        var (taken, left) = (Field(book, "Current"), Field(open, "Current"));
        Check(taken != null && left != null, $"the event ended at the lock, {what}");
        Same($"Accepted {country}", $"{Text(taken!, "Job")} {Text(taken!, "Coach")}", $"the job at the lock, {what}");
        Check(Rows(taken!, "Field").Cast<object>().Any(t => Text(t, "Country") == country), $"the coach's country isn't in, {what}");
        Same("Expired ", $"{Text(left!, "Job")} {Text(left!, "Coach")}", $"the unanswered offer, {what}");
    }

    private static IEnumerable<Wait> Cswc()
    {
        Start(); // Skips a career with too few countries.
        foreach (var day in new[] { January.AddDays(-1), January, January.AddDays(1) })
        {
            var book = Make("CupBook");
            Call(book, "Open", GlobalValues.WorldSeed, day);
            Advance(book, day);
            var what = $"switched on on {day:d MMMM}";
            if (day >= LockOf(WorldCup))
            {
                Check(Field(book, "Current") == null && Rows(book, "History").Count == 0, $"a CSWC began, {what}");
                continue;
            }
            for (var next = day; next < January; next = next.AddDays(1)) Advance(book, next, true);
            Advance(book, January);
            AnswerAndLock(book, January, "Playing", what);
        }
        yield break;
    }

    private static IEnumerable<Wait> Others()
    {
        AnswerAndLock(StartMasters(from: LockOf(Masters).AddDays(-1)), LockOf(Masters).AddDays(-1), "Playing", "Nations Masters", b => SetMasters(b, true));
        foreach (var ev in new[] { JanuaryCup, May })
        {
            var last = LockOf(ev).AddDays(-1);
            AnswerAndLock(StartSmall(ev, from: last), last, "Cups", ev, b => SetCups(b, true));
            // With the first of its two days taken, the squads lock a day later, and so the last day is one later too.
            last = LockOf(ev);
            AnswerAndLock(StartSmall(ev, "SecondOnly", last), last, "SecondOnly", ev + " with one day", b => SetCups(b, true));
        }
        yield break;
    }

    private static IEnumerable<Wait> Overlap()
    {
        var last = OnDay(8);
        foreach (var waits in new[] { true, false })
        {
            var book = Start();
            SkipIf(Entered() < 36, "too few countries can field five for a January Cup beside the CSWC");
            Advance(book, January);
            Advance(book, OnDay(-2));
            Advance(book, OnDay(7), true);
            AccessTools.Field(book.GetType(), "Hold").SetValue(book, waits);
            Advance(book, last);
            Same(waits, Field(book, "Current") != null, "whether the final still waits");
            SetCups(book, true);
            Advance(book, last);
            AnswerAndLock(book, last, "Playing", waits ? "before the final" : "after the final", b => SetCups(b, true), ahead: waits);
            Same(new DateTime(2028, 1, 11), Read<DateTime>(Field(book, "Current"), "Lock"), "the lock of the January Cup");
        }
        yield break;
    }

    // With the switch, the mail and the clock of CupScreens

    /// <summary>The club calendar "Cups" of <see cref="WorldCupTests.Advance"/>. The career itself has no dates for these years.</summary>
    private static bool Taken(int __0, ref List<(DateTime, DateTime)> __result)
    {
        var year = __0;
        __result = new() { (new(year, 1, 13), new(year, 5, 27)), (new(year, 6, 3), new(year, 11, 29)), (new(year, 12, 4), new(year, 12, 26)) };
        return false;
    }

    private static IEnumerable<Wait> Live(string ev, string answer)
    {
        var harmony = new Harmony(Plugin.Id + ".lateoffer");
        try
        {
            harmony.Patch(AccessTools.Method(Of("CupBook"), "Taken"), prefix: new HarmonyMethod(typeof(LateOfferTests), nameof(Taken)));
            StageCup(false, ev == Masters, ev is JanuaryCup or May ? ev : null);
            // As if nothing had ever been prepared.
            var book = Book;
            Rows(book, "History").Clear();
            AccessTools.Field(book.GetType(), "Current").SetValue(book, null);
            AccessTools.Field(book.GetType(), "AsOf").SetValue(book, default(DateTime));
            Set(PlusTests.Mod, "QPWorldCup", false);
            Date = LockOf(ev).AddDays(-1);
            Same(0, Letters.Length, "letters before switching on");
            Set(PlusTests.Mod, "QPWorldCup", true);
            Check(Cup != null, "nothing is prepared after switching on");
            Same($"{ev} Offered", $"{Text(Cup, "Event")} {Text(Cup, "Job")}", "the event and its job after switching on");
            Same(1, Letters.Length, "letters right after switching on");
            Check(MailPage.NeedsAnswer(Letter(1)), "the letter doesn't ask");
            var country = Text(Cup, "Offer");
            if (answer != "nothing")
            {
                foreach (var wait in OpenLetter(1)) yield return wait;
                NativeTests.Press(Named($"Cup {answer}").Single());
                Same(answer == "accept" ? "Accepted" : "Declined", Text(Cup, "Job"), "the answer on the same day");
            }

            // An open offer holds up neither Continue nor a skip.
            var leaving = new DayAdvancing();
            Pass(leaving);
            Check(!leaving.Stopped, "Continue stopped on the day before the lock");
            CupActionTests.Skipping(() => Pass(leaving = new DayAdvancing()));
            Check(!leaving.Stopped, "a skip stopped on the day before the lock");
            Date = LockOf(ev);
            Pass();
            Check(Cup != null && Rows(Cup, "Field").Count > 0, "the squads aren't locked on the next day");
            Same(answer switch { "accept" => $"Accepted {country}", "decline" => "Declined ", _ => "Expired " }, $"{Text(Cup, "Job")} {Text(Cup, "Coach")}", "the job at the lock");
            Check(!MailPage.NeedsAnswer(Letter(1)) && Ask("WorldCup", "Answer", true) is false, "the letter can still be answered after the lock");
        }
        finally
        {
            Restore();
            harmony.UnpatchSelf();
            CloseMessages();
        }
    }

    // The question "Use Quality Plus in this career?"

    /// <summary>A file with a job at a May Cup whose squads lock after so many days.</summary>
    private static JsonObject FileWith(DateTime today, int days, int job = 2) => JsonNode.Parse(Saved(new
    {
        Format = 2, World = GlobalValues.WorldSeed, AsOf = today,
        Current = new { Event = 3, Format = 1, Year = today.AddDays(days).Year, First = today.AddDays(days), Offer = "Sweden", Coach = job is 2 or 6 ? "Sweden" : "", Job = job }
    }))!.AsObject();

    private static IEnumerable<Wait> AtRisk()
    {
        const string line = "You lose your job as coach of ";
        var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
        var (slot, file, answer) = (SlotController.CurrentSlot, CupPath, PlusCareerTests.AnswerFile);
        PlusAnswer.IsLeftToTest = true;
        try
        {
            foreach (var setting in new[] { "QualityPlus", "QPWorldCup", "QPCups" }) Set(PlusTests.Mod, setting, true);
            // The next CSWC, as its number of the event is what a file has by default.
            var year = (int)Ask("CupBook", "Next", today)!;
            var cswc = FileWith(today, 10);
            cswc["Current"] = JsonNode.Parse(Saved(new { Format = 2, Year = year, Offer = "Sweden", Coach = "Sweden", Job = 2 }));
            var written = cswc.ToJsonString();
            foreach (var wait in Load(slot, () => Write(written))) yield return wait;
            yield return PlusCareerTests.Question();
            Same(1, PlusTests.Visible($"{line}{Translations.Country("Sweden")} at the CSWC if Quality Plus is still off here when the squads are chosen on 2 January {year}."), "lines about the CSWC job");
            Same(1, PlusTests.Visible("If you choose \"Not here\":"), "the line above it");
            Same(0, PlusTests.Visible("You can't confirm your bid"), "lines about a bid");
            ModesTests.Click("Close"); // Not here.
            SaveNow();
            Same(written, File.ReadAllText(file), "the file after a no and a save");

            // Without the job there is nothing to lose.
            foreach (var wait in Load(slot, () => { File.Delete(answer); Write(FileWith(today, 10, job: 3).ToJsonString()); })) yield return wait;
            yield return PlusCareerTests.Question();
            Same(0, PlusTests.Visible(line) + PlusTests.Visible("If you choose \"Not here\":"), "lines after a declined offer");
            ModMenu.Close();

            // The rest without loading. The file is read anew each time.
            Is(true, "an accepted job", FileWith(today, 10));
            Is(true, "a country chosen with cheats", FileWith(today, 10, job: 6));
            Is(false, "an open offer", FileWith(today, 10, job: 1));
            Is(false, "an expired offer", FileWith(today, 10, job: 4));

            var other = FileWith(today, 10);
            other["Current"]!["Field"] = new JsonArray(new JsonObject { ["Country"] = "Sweden" });
            Is(false, "locked squads", other);
            other = FileWith(today, 10);
            other["AsOf"] = today.AddDays(1);
            Is(false, "a book from a later date", other);
            other = FileWith(today, 10);
            other["World"] = GlobalValues.WorldSeed + 1;
            Is(false, "a book of another career", other);
            other = FileWith(today, 10);
            other["Format"] = 3;
            Is(false, "a newer file", other);

            // On the day of the lock the squads can still be chosen if the book was in use the day before.
            foreach (var (seen, paused) in new[] { (-1, false), (-1, true), (-2, false) })
            {
                other = FileWith(today, 0);
                (other["AsOf"], other["Paused"]) = (today.AddDays(seen), paused);
                Is((seen, paused) == (-1, false), $"the day of the lock, seen {-seen} days before, paused {paused}", other);
            }
            Is(false, "a lock that has passed", FileWith(today, -1));

            // A January job waits beside the CSWC that is on.
            other = FileWith(today, 10);
            var job = other["Current"]!.ToJsonString();
            other["Current"] = JsonNode.Parse(Saved(new { Format = 2, Year = today.Year, Field = new[] { new { Country = "Norway" } } }));
            other["Ahead"] = JsonNode.Parse(job);
            other["Ahead"]!["Event"] = 2;
            Is(true, "a January Cup job during a CSWC", other);

            Set(PlusTests.Mod, "QPCups", false);
            Is(false, "the small cups off", FileWith(today, 10));
            Set(PlusTests.Mod, "QPCups", true);
            Set(PlusTests.Mod, "QPWorldCup", false);
            Is(false, "the CSWC off", FileWith(today, 10));
        }
        finally { PlusAnswer.IsLeftToTest = false; }

        void Write(string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.Delete(Path.ChangeExtension(file, "recovery.json"));
            File.WriteAllText(file, text);
        }

        void Is(bool expected, string what, JsonObject book)
        {
            Write(book.ToJsonString());
            AccessTools.Field(Of("WorldCup"), "_onDisk").SetValue(null, null);
            Same(expected, Ask("WorldCup", "get_JobAtRisk") != null, $"whether a no can cost a job, {what}");
            Same(book.ToJsonString(), File.ReadAllText(file), $"the file after looking, {what}");
        }
    }
}
