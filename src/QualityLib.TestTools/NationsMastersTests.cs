using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using HarmonyLib;
using TMPro;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.CupScreens;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;
using static QualityLib.TestTools.WorldCupTests;

namespace QualityLib.TestTools;

/// <summary>The Nations Masters, on the World Cup's own code. What both share is tested with the World Cup.</summary>
internal static class NationsMastersTests
{
    private static readonly DateTime LockDay = MastersFirst.AddDays(-1), Last = MastersFirst.AddDays(2);
    private static object Masters => Choice("CupEvent", "Masters");

    internal static void Register()
    {
        Tests.BuiltIn("nations masters: free days, late, off and backup", PlusTests.Mod, Calendar, fresh: true);
        Tests.BuiltIn("nations masters: the field by ranking", PlusTests.Mod, Entry);
        Tests.BuiltIn("nations masters: all seven matches, reload and unchanged game", PlusTests.Mod, Whole, fresh: true);
        Tests.BuiltIn("nations masters: the CSWC follows and the job is remembered", PlusTests.Mod, Follows, fresh: true);
        Tests.BuiltIn("nations masters: a CSWC saved before it existed", PlusTests.Mod, Older, fresh: true);
        Tests.BuiltIn("nations masters: a player who doesn't want to", PlusTests.Mod, Unwilling, fresh: true);
        Add("offer letter", false, Offer);
        Add("cheats, targets and the switch", false, Pick);
        Add("skip stops, daily mail and one news item", true, Mail);
        Add("one line for a year without it", false, Cancelled);
        Add("pages of both events", false, Pages);
        Add("bracket, match day and history", true, Bracket);
        Add("national duty from the first match", true, Duty);
        Add("Match day turns to the event that begins", true, Begins);
        Add("switched off, it ends without news", false, Quiet);
        Add("the switch asks first while one is on", false, Asks);

        static void Add(string name, bool locked, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("nations masters: " + name, PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(() => Staged(locked, run)), fresh: true);
    }

    private static IEnumerable<Wait> Staged(bool locked, Func<IEnumerable<Wait>> run)
    {
        try
        {
            var row = CupSettings.Rows.OfType<ToggleRow>().Single(r => r.Label == "Nations Masters");
            Check(!row.Get(), "the Nations Masters is on by default");
            StageCup(locked, masters: true);
            Check(row.Get(), "the switch isn't the one that counts");
            foreach (var wait in run()) yield return wait;
        }
        finally { Restore(); CloseMessages(); }
    }

    private static string Text(object of, string field) => Field(of, field).ToString()!;

    private static IEnumerable<Wait> Calendar()
    {
        static DateTime? Free(params (DateTime, DateTime)[] taken) => (DateTime?)Ask("CupBook", "FreeDays", 2027, taken.ToList());
        DateTime Day(int month, int day) => new(2027, month, day);
        Same(Day(11, 21), Free(), "nothing in the way");
        Same(Day(11, 30), Free((Day(11, 14), Day(11, 29)), (Day(12, 3), Day(12, 26))), "exactly three days");
        Same(null, Free((Day(11, 14), Day(11, 29)), (Day(12, 2), Day(12, 26))), "two days aren't enough");
        Same(null, Free((Day(11, 1), Day(12, 8)), (Day(12, 11), Day(12, 26))), "too late in December");

        var book = StartMasters();
        var cup = Field(book, "Current");
        Same(MastersFirst, (DateTime)Field(cup, "First"), "first day");
        Same("Offered", Text(cup, "Job"), "the offer in November");
        SetMasters(book, false);
        Advance(book, November.AddDays(3));
        SetMasters(book, true);
        Advance(book, November.AddDays(4));
        Check(Field(book, "Current") == cup && Text(cup, "End") == "Playing", "off and on again before the lock ended it");
        // A club event was moved into it.
        Advance(book, LockDay.AddDays(-1));
        Advance(book, LockDay, schedule: "Clash");
        Same("Clash", Text(cup, "End"), "dates taken at the lock");
        Same(1, Rows(book, "History").Count, "history after the clash");

        // Never free. It is said once, and the World Cup isn't held up.
        book = StartMasters("Clash");
        Advance(book, November.AddDays(1));
        Same("Clash", Text(Rows(book, "History").Cast<object>().Single(), "End"), "a year without free days");
        Advance(book, December);
        Same("WorldCup", Text(Field(book, "Current"), "Event"), "the event in December");
        Call(book, "Open", GlobalValues.WorldSeed, November.AddDays(-1));
        Same(0, Rows(book, "History").Count, "history in a backup from October");
        Same("NoSchedule", Text(Rows(StartMasters("NoSchedule"), "History")[0]!, "End"), "a year without dates");

        // Switched on when the squads would already be locked.
        book = StartMasters(from: LockDay);
        Check(Field(book, "Current") == null && Rows(book, "History").Count == 0, "it started too late");

        // Switched off and left off.
        book = StartMasters();
        SetMasters(book, false);
        Advance(book, Last);
        Check(Field(book, "Current") != null, "given up before its days were over");
        Advance(book, Last.AddDays(1));
        Same("Lapsed", Text(Rows(book, "History").Cast<object>().Single(), "End"), "left off");
        Advance(book, Last.AddDays(2));
        Same("WorldCup", Text(Field(book, "Current"), "Event"), "the event after it");
        yield break;
    }

    private static IEnumerable<Wait> Entry()
    {
        // The weakest of 18 has points from two years ago.
        var pool = (IList)Field(Make("CupEdition", Saved(new
        {
            Field = Enumerable.Range(0, 18).Select(i => new { Country = ((char)('A' + i)).ToString(), Players = Enumerable.Range(0, 5).Select(_ => new { Rating = 20 - i / 2f }) })
        })), "Field");
        var book = Make("CupBook", Saved(new { History = new[] { new { Year = 2028, End = 1, Field = new[] { new { Country = "R", Points = 60 } } } } }));
        string Seeds(string ev) => string.Concat(((IList)Call(book, "Seeds", pool, Choice("CupEvent", ev), new DateTime(2029, 11, 29))!).Cast<object>().Select(t => Field(t, "Country")));
        Same("RABCDEFG", Seeds("Masters"), "the best eight of the ranking");
        Same("RABCDEFGHIJKLMNO", Seeds("WorldCup"), "the best 16 of the ranking, with fewer than 32 countries");
        Rows(book, "History").Clear();
        Same("ABCDEFGH", Seeds("Masters"), "by strength before there are points");
        yield break;
    }

    private static IEnumerable<Wait> Whole()
    {
        var before = WorldCupSnapshot.Take();
        var book = StartMasters();
        var cup = Field(book, "Current");
        Same(8, Rows(cup, "Provisional").Count, "provisional field");
        Check(Call(cup, "Answer", true, November) is true, "accept");
        Advance(book, LockDay.AddDays(-1));
        Same(0, Rows(cup, "Field").Count, "squads two days before");
        Advance(book, LockDay);
        Same(8, Rows(cup, "Field").Count, "squads locked the day before");
        Advance(book, LockDay, true);
        Same(0, Rows(cup, "Results").Count, "results before the first match day");
        Advance(book, MastersFirst);
        Same(0, Rows(cup, "Results").Count, "waiting for Continue");
        var restored = Make("CupBook", Saved(book));
        SetMasters(restored, true);
        for (var day = 0; day < 3; day++) Advance(book, MastersFirst.AddDays(day), true);
        Advance(restored, Last, true);
        Same(Saved(book), Saved(restored), "catch-up from a saved draw");
        WorldCupSnapshot.CheckAgainst(before);

        Same("Finished", Text(cup, "End"), "played to the end");
        var matches = Rows(cup, "Results").Cast<object>().ToList();
        Same("6666778", string.Concat(matches.Select(m => Field(m, "Day"))), "quarter-finals, semi-finals and final");
        Check(matches.All(m => Rows(m, "Maps").Count is 2 or 3), "not all best of three");
        int SeedOf(object country) => (int)Field(Rows(cup, "Field").Cast<object>().Single(t => Field(t, "Country").Equals(country)), "Seed");
        Same("1-8 4-5 2-7 3-6", string.Join(" ", matches.Take(4).Select(m => $"{SeedOf(Field(m, "One"))}-{SeedOf(Field(m, "Two"))}")), "quarter-finals by seed");

        // Half of 10 a win, and of 200, 120, 80 and 40 for the round.
        Same("115 70 45 45 20 20 20 20", string.Join(" ", Rows(cup, "Field").Cast<object>().Select(t => (int)Field(t, "Points")).OrderByDescending(p => p)), "half the points of a CSWC");
        var coach = Field(cup, "Coach");
        var ours = matches.Where(m => Call(m, "Has", coach) is true).ToList();
        var met = Text(cup, "Goal") == "SemiFinal" ? ours.Count > 1
            : ours.Any(m => Rows(m, "Maps").Cast<object>().Any(map => Field(m, "One").Equals(coach) == (int)Field(map, "A") > (int)Field(map, "B")));
        Same(met, (bool)Field(cup, "Met"), "the target");
        yield break;
    }

    private static IEnumerable<Wait> Follows()
    {
        foreach (var met in new[] { true, false })
        {
            var book = StartMasters();
            var cup = Field(book, "Current");
            Check(Call(cup, "Answer", true, November) is true, "no job to take");
            var coach = Text(cup, "Coach");
            Advance(book, LockDay.AddDays(-1));
            for (var day = -1; day < 3; day++) Advance(book, MastersFirst.AddDays(day), true);
            Check(Field(book, "Current") == null, "the CSWC began on the day of the final");
            AccessTools.Field(cup.GetType(), "Met").SetValue(cup, met);
            Advance(book, Last.AddDays(1));
            var next = Field(book, "Current");
            Same("WorldCup 2028", $"{Field(next, "Event")} {Field(next, "Year")}", "the next event");
            Same(met, Text(next, "Offer") == coach, $"the same country asks, with the target met: {met}");
            Same(1, Rows(book, "History").Count, "history lines");
        }
        yield break;
    }

    private static IEnumerable<Wait> Older()
    {
        var book = OldBook();
        Advance(book, January.AddDays(1), true);
        var file = JsonNode.Parse(Saved(book))!;
        Strip(file);
        Check(new[] { "First", "Event", "Format", "Started" }.All(name => !file.ToJsonString().Contains($"\"{name}\"")), "this isn't an older file");
        var opened = Make("CupBook", file.ToJsonString());
        SetMasters(opened, true);
        Same(Saved(Field(book, "Current")), Saved(Field(opened, "Current")), "the CSWC after opening");
        foreach (var one in new[] { book, opened }) Advance(one, January.AddDays(7), true);
        Same(Saved(Rows(book, "History")), Saved(Rows(opened, "History")), "the CSWC played to its end");
        Same("Finished", Text(Rows(opened, "History").Cast<object>().Single(), "End"), "its end");
        yield break;

        static void Strip(JsonNode? node)
        {
            if (node is JsonArray list) foreach (var item in list) Strip(item);
            if (node is not JsonObject row) return;
            foreach (var name in new[] { "Event", "First", "Format", "Squad", "Clubs", "OnePlayed", "TwoPlayed", "Automatic", "StartingPoints", "Started" }) row.Remove(name);
            foreach (var (_, value) in row) Strip(value);
        }
    }

    private static string _unwilling = "";
    private static bool Wants(string __0, ref bool __result)
    {
        __result = __0 != _unwilling;
        return false;
    }

    private static IEnumerable<Wait> Unwilling()
    {
        var harmony = new Harmony(Plugin.Id + ".cupwants");
        object Player(string ev) => ((IList)Ask("CupSquads", "Countries", "", Choice("CupEvent", ev), MastersFirst.Year)!).Cast<object>().SelectMany(t => Rows(t, "Players").Cast<object>())
            .Single(p => Text(p, "Id") == _unwilling);
        var strongest = ((IList)Ask("CupSquads", "Countries", "", Masters, MastersFirst.Year)!).Cast<object>().OrderByDescending(t => Read<double>(t, "Strength")).First();
        _unwilling = Text(Rows(strongest, "Players").Cast<object>().First(p => Text(p, "Cut") == "Selected"), "Id");
        try
        {
            harmony.Patch(AccessTools.Method(Of("CupRelationships"), "WantsToPlay"), prefix: new HarmonyMethod(typeof(NationsMastersTests), nameof(Wants)));
            Same("Declined", Text(Player("Masters"), "Cut"), "a player who doesn't want to play");
            Same("Selected", Text(Player("WorldCup"), "Cut"), "the same player in the CSWC");
        }
        finally { harmony.UnpatchSelf(); }
        yield break;
    }

    // With the pages and the mail

    private static IEnumerable<Wait> Offer()
    {
        Pass();
        Pass();
        Same(1, Letters.Length, "letters");
        var letter = Letter(1);
        Check(letter.Subject.Contains("Nations Masters") && letter.BodyBeforeContent.Contains("from 30 November to 2 December 2027")
            && letter.BodyBeforeContent.Contains("reply before 29 November"), $"wrong letter: {letter.Subject}, {letter.BodyBeforeContent}");
        foreach (var wait in OpenLetter(1)) yield return wait;
        NativeTests.Press(Named("Cup accept").Single());
        Same("Accepted", Text(Cup, "Job"), "the answer");
        Same(Text(Cup, "Offer"), Text(Cup, "Coach"), "national job");
    }

    private static IEnumerable<Wait> Pick()
    {
        string Seeded(int seed) => Text(Rows(Cup, "Provisional")[seed - 1]!, "Country");
        Set(PlusTests.Mod, "Cheats:Enabled", false);
        Check(Ask("WorldCup", "Choose", Seeded(1)) is false, "chose with cheats off");
        Set(PlusTests.Mod, "Cheats:Enabled", true);
        foreach (var (seed, goal) in new[] { (4, "SemiFinal"), (5, "MapWin") })
        {
            Check(Ask("WorldCup", "Choose", Seeded(seed)) is true, "couldn't choose a country");
            Same(goal, Text(Cup, "Goal"), $"the target of seed {seed}");
        }
        Set(PlusTests.Mod, "QPMasters", false);
        Check(Ask("WorldCup", "get_Current") == null && Cup != null, "switched off, it doesn't rest");
        Set(PlusTests.Mod, "QPMasters", true);
        Check(Ask("WorldCup", "get_Current") == Cup, "switched on again, it isn't back");
        Date = LockDay;
        Check(Ask("WorldCup", "Choose", Seeded(1)) is false, "chose after the lock");
        yield break;
    }

    private static IEnumerable<Wait> Mail()
    {
        AccessTools.Field(Of("CupEdition"), "RestReported").SetValue(Cup, false); // The stage was drawn without mail.
        CupActionTests.Skipping(() =>
        {
            var day = new DayAdvancing();
            Pass(day);
            Check(!day.Stopped, "skip stopped on the day of the lock");
            Check(Letter(5).BodyBeforeContent.Contains("squads are locked") && Letter(5).BodyBeforeContent.Contains("quarter-finals"), "no word about the lock");
            Date = MastersFirst;
            Pass(day = new DayAdvancing());
            Check(day.Stopped && Rows(Cup, "Results").Count == 0, "skip passed our match");
            Set(PlusTests.Mod, "SkipWorldCup", true);
            PlayMasters();
        });
        Same(5, Letters.Length, "the lock, three days and one news item");
        Check(Letter(6).Subject.Contains("Nations Masters, 30 November 2027") && Letter(6).BodyBeforeContent.Contains("Out:"), "the first day's report");
        Check(Letter(0).Subject.Contains("won the 2027 Nations Masters") && Letter(0).BodyBeforeContent.Contains("Final:"), "the winner's news");
        var past = Rows(Book, "History").Cast<object>().Single();
        Same("Masters 2027 Finished", $"{Field(past, "Event")} {Field(past, "Year")} {Field(past, "End")}", "history line");
        Check(Ask("CupMail", "MissingResults", Book) is false, "its own mail counts as missing results");
        Check(Ask("CupMail", "MissingResults", Make("CupBook")) is true, "mail without results isn't noticed");
        Date = Last.AddDays(1);
        Pass();
        Same("WorldCup", Text(Cup, "Event"), "the next event");
        Same(5, Letters.Length, "letters on the next day");
        yield break;
    }

    private static IEnumerable<Wait> Cancelled()
    {
        Cancel();
        Pass();
        Same(1, Letters.Length, "news about it");
        Same(1, Rows(Book, "History").Count, "history lines");
        Check(Letter(0).BodyBeforeContent.Contains("no three free days"), "reason missing");
        yield break;
    }

    private static TMP_Dropdown Switcher => Named("Cup event").Single().GetComponent<TMP_Dropdown>();

    private static IEnumerable<Wait> Pages()
    {
        var world = Entered();
        SkipIf(world < 32, "fewer than 32 countries can field five in this career");
        foreach (var (at, entrants) in new[] { (1, 8), (0, world), (1, 8) })
        {
            foreach (var wait in CupPageTests.Open("Squad")) yield return wait; // Both events have this tab.
            if (Switcher.value != at) Switcher.value = at;
            foreach (var wait in CupPageTests.Open("Squad")) yield return wait;
            foreach (var wait in CupPageTests.Open(at == 1 ? "Overview" : "Qualifier")) yield return wait;
            if (at == 1) Same(entrants, Named("Cup entrant").Length, "countries that would be in");
            else Same(FirstPairs(world), Named("Cup fixture").Length, "pairs of the qualifier as of today");
            foreach (var wait in CupPageTests.Open("Road to the Cup")) yield return wait;
            Same(entrants, Named("Cup in").Length, "countries on the road");
            foreach (var wait in CupPageTests.Open("Squad")) yield return wait;
            Same(at, Switcher.value, "the event on Squad");
            foreach (var wait in CupPageTests.Open("Match day")) yield return wait;
            Same(at, Named("Cup accept").Length, "offers on Match day");
        }
    }

    private static IEnumerable<Wait> Bracket()
    {
        Ask("CupPage", "ShowEvent", Masters);
        foreach (var wait in CupPageTests.Open("Overview")) yield return wait;
        Same(4, Named("Cup fixture").Length, "quarter-finals once the squads are locked");
        Same(0, Named("Cup place").Length, "groups");
        foreach (var wait in CupPageTests.Open("Match day")) yield return wait;
        Same(10, Named("Cup starter").Length, "both fives");
        Check(Active<TMP_Text>().Any(t => t.text?.Contains("Quarter-final     /     30 November 2027     /     Best of three") == true), "the heading of the match is wrong");

        Date = MastersFirst;
        foreach (var wait in CupPageTests.Open("Match day")) yield return wait;
        var cup = Cup;
        NativeTests.Press(Named("Cup calculate").Single());
        Same(4, Rows(cup, "Results").Count, "the button calculated the day");
        yield return Wait.Until(() => Named("Cup score").Length == 1, "the calculated match", 5f);
        (AccessTools.Field(Of("CupMatch"), "_open").GetValue(null) as NativeWindow)?.Close();
        PlayMasters();

        Ask("CupPage", "ShowYear", Masters, 2027);
        foreach (var wait in CupPageTests.Open("Overview")) yield return wait;
        Same(7, Named("Cup tie").Length, "matches in the bracket");
        Same(1, Named("Cup champions").Length, "champions");
        foreach (var wait in CupPageTests.OpenInternational("History")) yield return wait;
        var past = Named("Cup past").Single().GetComponentsInChildren<TMP_Text>().Select(t => t.text).ToList();
        Check(past.Contains("2027") && past.Contains("Nations Masters"), $"the past winner is wrong: {string.Join(" | ", past)}");
        Same(5, Named("Cup record").Length, "lines of the record");
        Same(1, Named("Cup coached").Length, "events you coached");
        foreach (var wait in CupPageTests.PressTab("Ranking")) yield return wait;
        // The starting points can put the runners-up ahead.
        var name = Translations.Country(Text(cup, "Champion"));
        var points = 115 + StartingPoints(Book, Field(cup, "Champion"));
        var line = Named("Cup rank").Select(r => r.GetComponentsInChildren<TMP_Text>().Select(t => t.text).ToList()).Single(t => t.Contains(name));
        Check(line.Contains($"{points}"), $"the champions should have {points} points: {string.Join(" | ", line)}");
    }

    private static IEnumerable<Wait> Duty()
    {
        var player = Starter();
        GamePages.Open("squad");
        yield return PageReady("squad", .5f);
        Ask("CupDuty", "Refresh");
        Same(0, Named("Cup duty").Length, "badges the day before");
        Date = MastersFirst;
        Ask("CupDuty", "Refresh");
        var mark = Named("Cup duty").FirstOrDefault(r => r.parent.GetComponent<PlayerSquadCard>()._player.Id == player.Id) ?? throw new TestFailed("no badge for our starter");
        Check(mark.GetComponentInChildren<TMP_Text>(true).text.Contains("Nations Masters until 2 December"), "the badge doesn't name the event");
        Date = Last.AddDays(1);
        Ask("CupDuty", "Refresh");
        Same(0, Named("Cup duty").Length, "badges after the final");
    }

    private static IEnumerable<Wait> Begins()
    {
        // The player looks at an old World Cup before the Masters is there.
        var (cup, current) = (Cup, AccessTools.Field(Of("CupBook"), "Current"));
        current.SetValue(Book, null);
        SkipIf(Entered() < 32, "fewer than 32 countries can field five in this career");
        foreach (var wait in CupPageTests.Open("Qualifier")) yield return wait;
        Ask("CupPage", "ShowYear", Choice("CupEvent", "WorldCup"), 2028);
        foreach (var wait in CupPageTests.Open("Qualifier")) yield return wait;
        current.SetValue(Book, cup);
        Date = MastersFirst;
        foreach (var wait in CupPageTests.Open("Match day")) yield return wait;
        Same(1, Switcher.value, "the event on the match day");
        Same(10, Named("Cup starter").Length, "both fives on the match day");

        // While it is on, the player can still look at the other one.
        Switcher.value = 0;
        foreach (var wait in CupPageTests.Open("Match day")) yield return wait;
        Same(0, Switcher.value, "the event the player chose");
        Same(0, Named("Cup starter").Length, "fives for the CSWC");
    }

    private static IEnumerable<Wait> Quiet()
    {
        Set(PlusTests.Mod, "QPMasters", false);
        Date = Last.AddDays(1);
        Pass();
        Same("Lapsed", Text(Rows(Book, "History").Cast<object>().Single(), "End"), "the one that was left off");
        Same(0, Letters.Length + Rows(Book, "Pending").Count, "news about what the player switched off");
        yield break;
    }

    private static IEnumerable<Wait> Asks()
    {
        const string warning = "This year's Nations Masters will rest";
        var row = CupSettings.Rows.OfType<ToggleRow>().Single(r => r.Label == "Nations Masters");
        ModMenu.Open(CupSettings);
        row.Set(false);
        yield return Wait.Pause(.1f);
        Check(row.Get() && PlusTests.Visible(warning) == 1, "it was switched off without a question");
        ModesTests.Click("Close"); // The last button says Cancel.
        Check(row.Get() && MenuWindow.Current?.Page == CupSettings, "Cancel switched it off or didn't go back");
        row.Set(false);
        yield return Wait.Pause(.1f);
        ModesTests.Click("Switch off");
        Check(!row.Get() && MenuWindow.Current?.Page == CupSettings, "the answer didn't switch it off or didn't go back");
        row.Set(true);
        Check(row.Get() && MenuWindow.Current?.Page == CupSettings, "switching it on asks");

        // Nothing stops while none is on.
        AccessTools.Field(Of("CupBook"), "Current").SetValue(Book, null);
        row.Set(false);
        Check(!row.Get() && MenuWindow.Current?.Page == CupSettings, "it asks although none is on");
        ModMenu.Close();
    }
}
