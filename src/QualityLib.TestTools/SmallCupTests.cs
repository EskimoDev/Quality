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

/// <summary>The January Cup and the May Cup on the World Cup's own code, and international leave. What all events share is tested with the World Cup.</summary>
internal static class SmallCupTests
{
    private const string January = "JanuaryCup", May = "MayCup";
    private static readonly string[] Both = { January, May };
    private static readonly DateTime First = SmallFirst(May);

    internal static void Register()
    {
        Tests.BuiltIn("small cups: two days, one, none, moved, late, off and backup", PlusTests.Mod, Days, fresh: true);
        Tests.BuiltIn("small cups: all three matches, reload and unchanged game", PlusTests.Mod, Whole, fresh: true);
        Tests.BuiltIn("small cups: semi-finals and final on one day", PlusTests.Mod, OneDay, fresh: true);
        Tests.BuiltIn("small cups: the January Cup after a CSWC", PlusTests.Mod, After, fresh: true);
        Tests.BuiltIn("small cups: a January Cup prepared beside an older CSWC", PlusTests.Mod, PreparedJanuary, fresh: true);
        Tests.BuiltIn("small cups: an offer during the CSWC", PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(Overlap), fresh: true);
        Tests.BuiltIn("small cups: a career saved before they existed", PlusTests.Mod, Older, fresh: true);
        Tests.BuiltIn("small cups: a player who declines the May Cup", PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(Unwilling), fresh: true);
        Add("offer letter", false, Offer);
        Add("skip stops, daily mail and one news item", true, Mail);
        Add("pages before the squads lock", false, Pages);
        Add("result and players due back", true, Result);
        Add("the switch asks first while one is on", false, Asks);
        Add("who is on leave and until when", true, Leave);
        Add("practice needs a stand-in", true, () => Benched(Practice));
        Add("everything off through the final", true, Off);
        Add("already off when loading before the final", true, OffAtLoad);
        Add("a past cup after a transfer", true, Past);
        Add("figures of a practice match go to whoever plays", true, () => Benched(Recorded));
        Add("no practice with a hook missing or a side that is short", true, () => Benched(Refused));
        Add("an injured starter with a stand-in", true, () => Benched(Injured));
        Add("a stand-in for someone who has left", true, () => Benched(Stale));
        Add("training reminders leave out who is away", true, Reminders);

        static void Add(string name, bool locked, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("small cups: " + name, PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(() => Staged(locked, run)), fresh: true);
    }

    private static ToggleRow Row => CupSettings.Rows.OfType<ToggleRow>().Single(r => r.Label == "January and May cups");

    private static IEnumerable<Wait> Staged(bool locked, Func<IEnumerable<Wait>> run)
    {
        try
        {
            Check(!Row.Get(), "the January and May cups are on by default");
            StageCup(locked, small: May);
            Check(Row.Get(), "the switch isn't the one that counts");
            foreach (var wait in run()) yield return wait;
        }
        finally { Restore(); CloseMessages(); }
    }

    private static string Text(object of, string field) => Field(of, field).ToString()!;
    private static List<object> List(object of, string field) => Rows(of, field).Cast<object>().ToList();
    private static List<string> Countries(object of, string field) => List(of, field).Select(t => Text(t, "Country")).ToList();

    private static IEnumerable<Wait> Days()
    {
        Same("0 1 2 3", string.Join(" ", new[] { "WorldCup", "Masters", January, May }.Select(ev => Convert.ToInt32(Choice("CupEvent", ev)))), "event numbers in a save");
        foreach (var ev in Both)
        {
            var (opens, first) = (SmallOpens(ev), SmallFirst(ev));
            var book = StartSmall(ev);
            var cup = Field(book, "Current");
            Same($"{ev} 2027 {first:d} False Offered", $"{Text(cup, "Event")} {Text(cup, "Year")} {(DateTime)Field(cup, "First"):d} {Text(cup, "OneDay")} {Text(cup, "Job")}", "both days are free");
            foreach (var (schedule, day) in new[] { ("FirstOnly", first), ("SecondOnly", first.AddDays(1)) })
            {
                var one = Field(StartSmall(ev, schedule), "Current");
                Same($"{day:d} True", $"{(DateTime)Field(one, "First"):d} {Text(one, "OneDay")}", $"{ev}, {schedule}");
            }

            // A club event moves onto the first day on the morning the squads would lock.
            Advance(book, first.AddDays(-1), schedule: "Cups");
            Advance(book, first, schedule: "SecondOnly");
            Same($"{first.AddDays(1):d} True 0", $"{(DateTime)Field(cup, "First"):d} {Text(cup, "OneDay")} {Rows(cup, "Field").Count}", $"{ev} after a club event moved");
            Advance(book, first.AddDays(1), schedule: "SecondOnly");
            Same(4, Rows(cup, "Field").Count, "countries on the day that is left");

            // No day at all: one line, and an older backup is as if nothing had been said.
            book = StartSmall(ev, "Clash");
            Advance(book, opens.AddDays(1), schedule: "Clash");
            Same("Clash", Text(List(book, "History").Single(), "End"), $"{ev} without a free day");
            Call(book, "Open", GlobalValues.WorldSeed, opens.AddDays(-1));
            Same(0, Rows(book, "History").Count, "history in an older backup");

            // Dates can still come until the first day.
            book = StartSmall(ev, "NoSchedule");
            Check(Field(book, "Current") == null && Rows(book, "History").Count == 0, $"{ev} was given up before there were dates");
            Advance(book, first, schedule: "NoSchedule");
            Same("NoSchedule", Text(List(book, "History").Single(), "End"), $"{ev} without dates");

            book = StartSmall(ev, from: first);
            Check(Field(book, "Current") == null && Rows(book, "History").Count == 0, $"{ev} started too late");

            book = StartSmall(ev);
            SetCups(book, false);
            Advance(book, first.AddDays(1), schedule: "Cups");
            Check(Field(book, "Current") != null, "given up before its days were over");
            Advance(book, first.AddDays(2), schedule: "Cups");
            Same("Lapsed", Text(List(book, "History").Single(), "End"), $"{ev} left off");

            // The semi-finals are over and the final isn't. A pause through the final ends it, and a save that was only missed is caught up.
            book = StartSmall(ev);
            Advance(book, first.AddDays(-1), schedule: "Cups");
            Advance(book, first, schedule: "Cups");
            Advance(book, first, true, "Cups");
            foreach (var (paused, back, end) in new[] { (true, 3, "Lapsed"), (true, 1, "Finished"), (false, 3, "Finished") })
            {
                var copy = Make("CupBook", Saved(book));
                SetCups(copy, true);
                AccessTools.Field(copy.GetType(), "Paused").SetValue(copy, paused);
                Advance(copy, first.AddDays(back), true, "Cups");
                var past = List(copy, "History").Single();
                Same($"{end} {end == "Finished"}", $"{Text(past, "End")} {Text(past, "Champion") != ""}", $"{ev}, back after {back} days, paused {paused}");
            }
        }
        yield break;
    }

    private static IEnumerable<Wait> Whole()
    {
        var before = WorldCupSnapshot.Take();
        foreach (var ev in Both)
        {
            var first = SmallFirst(ev);
            var book = StartSmall(ev);
            var cup = Field(book, "Current");
            Same(4, Rows(cup, "Provisional").Count, "provisional field");
            Check(Call(cup, "Answer", true, SmallOpens(ev)) is true, "accept");
            Advance(book, first.AddDays(-1), schedule: "Cups");
            Same(0, Rows(cup, "Field").Count, "squads the day before");
            Advance(book, first, schedule: "Cups");
            Same("4 0", $"{Rows(cup, "Field").Count} {Rows(cup, "Results").Count}", "squads locked, waiting for Continue");
            var restored = Make("CupBook", Saved(book));
            SetCups(restored, true);
            Advance(book, first, true, "Cups");
            Same(2, Rows(cup, "Results").Count, "semi-finals on the first day");
            Advance(book, first.AddDays(1), true, "Cups");
            Advance(restored, first.AddDays(1), true, "Cups");
            Same(Saved(book), Saved(restored), "catch-up from a saved draw");

            var matches = List(cup, "Results");
            Same("Finished 778", $"{Text(cup, "End")} {string.Concat(matches.Select(m => Field(m, "Day")))}", "two semi-finals and a final");
            Check(matches.All(m => Rows(m, "Maps").Count is 2 or 3), "not all best of three");
            int SeedOf(object country) => (int)Field(List(cup, "Field").Single(t => Field(t, "Country").Equals(country)), "Seed");
            Same("1-4 2-3", string.Join(" ", matches.Take(2).Select(m => $"{SeedOf(Field(m, "One"))}-{SeedOf(Field(m, "Two"))}")), "semi-finals by seed");
            // A quarter of 10 a win, and of 200, 120 and 80 for the round.
            Same("55 32 20 20", string.Join(" ", List(cup, "Field").Select(t => (int)Field(t, "Points")).OrderByDescending(p => p)), "a quarter of the points of a CSWC");
            Same(Saved(Rows(book, "History")), JsonNode.Parse(Saved(Make("CupFile", Saved(book))))!["History"]!.ToJsonString(), "a small cup in the file");
        }
        WorldCupSnapshot.CheckAgainst(before);
        yield break;
    }

    private static IEnumerable<Wait> OneDay()
    {
        var book = StartSmall(May, "FirstOnly");
        var cup = Field(book, "Current");
        Check(Call(cup, "Answer", true, SmallOpens(May)) is true, "accept");
        Advance(book, First.AddDays(-1), schedule: "FirstOnly");
        Advance(book, First, schedule: "FirstOnly");
        var until = AccessTools.Field(book.GetType(), "Until");
        until.SetValue(book, 7); // As the button on Match day does.
        Advance(book, First, true, "FirstOnly");
        until.SetValue(book, null);
        Same(2, Rows(cup, "Results").Count, "the final was played with the semi-finals");
        Check(List(cup, "Results").All(m => Rows(m, "Maps").Count == 1), "semi-finals of more than one map");

        // The final was watched and saved, and the game closed before Home took the result.
        var closed = Make("CupBook", Saved(book));
        SetCups(closed, true);
        AccessTools.Field(closed.GetType(), "Hold").SetValue(closed, true);
        var watched = Field(closed, "Current");
        var pair = ((IEnumerable)Call(watched, "Games", 8)!).Cast<object>().Single();
        var live = Ask("CupSeries", "Play", watched, 8, Field(pair, "Item1"), Field(pair, "Item2"), 1)!;
        AccessTools.Field(watched.GetType(), "Live").SetValue(watched, live);
        Advance(closed, First, schedule: "FirstOnly");
        Same($"Finished {Text(live, "Winner")} 3", $"{Text(watched, "End")} {Text(watched, "Champion")} {Rows(watched, "Results").Count}", "a watched final on reopening");

        Advance(book, First, true, "FirstOnly");
        Same("Finished", Text(cup, "End"), "over on the same day");
        Check(Rows(List(cup, "Results").Last(), "Maps").Count is 2 or 3, "the final isn't best of three");

        // The ranking of today has the points at once. A draw on that day wouldn't.
        var began = StartingPoints(book, Field(cup, "Champion"));
        foreach (var of in new[] { book, Make("CupBook", Saved(book)) })
            Same($"{55 + began} {began}", $"{Call(of, "PointsNow", Text(cup, "Champion"), First)} {Call(of, "Points", Text(cup, "Champion"), First)}", "points of the champion on the day");

        // Two reports of the same date.
        var mail = Make("CupBook");
        foreach (var day in new[] { 7, 8 }) Ask("CupMail", "Queue", mail, cup, day);
        var letters = List(mail, "Pending");
        Check(Text(letters[0], "Subject").Contains("Semi-finals") && Text(letters[1], "Subject").Contains("Final,"), $"the subjects don't name the round: {string.Join(" | ", letters.Select(l => Text(l, "Subject")))}");
        Check(Text(letters[0], "Body").Contains("semi-final winners") && Text(letters[1], "Body").Contains("won today's May Cup final"), "the reports don't name the round");
        yield break;
    }

    private static IEnumerable<Wait> After()
    {
        var book = Start();
        SkipIf(Entered() < 44,"too few countries can field five for two small cups beside the CSWC");
        SetCups(book, true);
        Advance(book, WorldCupTests.January);
        Advance(book, OnDay(-2));
        var world = Field(book, "Current");
        Check(Field(book, "Ahead") == null, "the January Cup is prepared before it is known who is in the CSWC");
        Advance(book, OnDay(-2), true);
        Advance(book, OnDay(-1), true);
        var ahead = Field(book, "Ahead");
        Check(ahead != null, "the January Cup isn't prepared once the qualifier is over");
        Same(new DateTime(2028, 1, 11), (DateTime)Field(ahead!, "First"), "its first day");
        Same(4, Rows(ahead!, "Provisional").Count, "its provisional field");
        var entrants = List(world, "Field").Where(t => (int)Field(t, "Group") >= 0).Select(t => Text(t, "Country")).ToList();
        Same("", string.Join(", ", Countries(ahead!, "Provisional").Intersect(entrants)), "countries in both events");
        for (var day = 4; day <= 12; day++)
        {
            Advance(book, new DateTime(2028, 1, day));
            Advance(book, new DateTime(2028, 1, day), true);
        }
        var past = List(book, "History");
        Same("WorldCup Finished, JanuaryCup Finished", string.Join(", ", past.Select(h => $"{Text(h, "Event")} {Text(h, "End")}")), "both events of January");
        Advance(book, new DateTime(2028, 5, 1), schedule: "Cups");
        var may = Field(book, "Current");
        Same(4, Rows(may, "Provisional").Count, "the provisional field in May");
        Same("", string.Join(", ", Countries(may, "Provisional").Intersect(Countries(past[1], "Field").Concat(entrants))), "countries in both cups of a year, or in the CSWC too");
        yield break;
    }

    private static IEnumerable<Wait> PreparedJanuary()
    {
        var book = OldBook();
        SetCups(book, true);
        var ninth = new DateTime(2028, 1, 9);
        var ahead = Make("CupEdition", Saved(new { Event = 2, Year = 2028, First = ninth }));
        AccessTools.Field(book.GetType(), "Ahead").SetValue(book, ahead);
        Advance(book, ninth.AddDays(-7));
        Same("Squads", Text(ahead, "Format"), "squad upgrade");
        OfferTo(ahead, 1);
        Check(Call(ahead, "Answer", true, ninth.AddDays(-7)) is true, "no January job");
        book = Make("CupBook", Saved(book));
        SetCups(book, true);
        Advance(book, ninth.AddDays(-1), true);
        var saved = Saved(book);
        foreach (var schedule in new[] { "Playing", "SecondOnly", "Shorter" })
        {
            var copy = Make("CupBook", saved);
            SetCups(copy, true);
            Advance(copy, ninth, schedule: schedule);
            if (schedule == "Shorter")
            {
                Same("Clash", Text(List(copy, "History").Last(), "End"), "both old dates taken");
                continue;
            }
            var cup = Field(copy, "Current");
            Same(ninth.AddDays(schedule == "SecondOnly" ? 1 : 0), (DateTime)Field(cup, "First"), "opening after reload");
            Same(ninth.AddDays(1), Read<DateTime>(cup, "Last"), "last day after reload");
            Same(Text(ahead, "Coach"), Text(cup, "Coach"), "accepted January job");
        }
        yield break;
    }

    private static IEnumerable<Wait> Overlap()
    {
        try
        {
            StageCup(true);
            SkipIf(Entered() < 36, "too few countries can field five for a January Cup beside the CSWC");
            var world = Cup;
            PlayDay();
            Date = OnDay(-1);
            PlayDay(); // The January Cup waits for the end of the qualifier.
            var played = Rows(world, "Results").Count;
            SetCups(Book, true);
            Advance(Book, Date);
            var ahead = Field(Book, "Ahead");
            Check(ahead != null && Ask("WorldCup", "get_Coming") == null, "a disabled January Cup offers a job");
            Set(PlusTests.Mod, "QPCups", true);
            Check(Ask("WorldCup", "get_Current") == world && Ask("WorldCup", "get_Coming") == ahead, "the offer displaced the CSWC");
            var rows = ((IEnumerable)Ask("CupLists", "Of", Date.Year)!).Cast<object>();
            Check(rows.Any(r => Read<object>(r, "Cup") == ahead), "the January Cup is missing from the list");
            Check(Ask("WorldCup", "Answer", true) is true && Text(ahead!, "Job") == "Accepted", "the January offer could not be accepted");
            Set(PlusTests.Mod, "QPCups", false);
            Check(Ask("WorldCup", "get_Coming") == null && Ask("WorldCup", "get_Current") == world, "switching off the January Cup");
            Same(played, Rows(world, "Results").Count, "the CSWC went on by itself");
        }
        finally { Restore(); CloseMessages(); }
        yield break;
    }

    private static IEnumerable<Wait> Older()
    {
        var book = StartMasters();
        Call(Field(book, "Current"), "Answer", true, November);
        Advance(book, MastersFirst.AddDays(-2));
        Advance(book, MastersFirst.AddDays(-1));
        Advance(book, MastersFirst, true);
        var file = JsonNode.Parse(Saved(book))!;
        Strip(file);
        Check(!file.ToJsonString().Contains("OneDay") && !file.ToJsonString().Contains("Ahead"), "this isn't an older file");
        var opened = Make("CupBook", file.ToJsonString());
        SetMasters(opened, true);
        Same(Saved(book), Saved(opened), "the Nations Masters after opening");
        foreach (var one in new[] { book, opened }) Advance(one, MastersFirst.AddDays(2), true);
        Same(Saved(book), Saved(opened), "the Nations Masters played to its end");
        yield break;

        static void Strip(JsonNode? node)
        {
            if (node is JsonArray list) foreach (var item in list) Strip(item);
            if (node is not JsonObject row) return;
            foreach (var name in new[] { "OneDay", "StandIns", "NoPractice", "Ahead" }) row.Remove(name);
            foreach (var (_, value) in row) Strip(value);
        }
    }

    private static string _unwilling = "";
    private static bool Wants(string __0, int __1, ref bool __result)
    {
        __result = __0 != _unwilling || __1 != First.Year;
        return false;
    }

    private static IEnumerable<Wait> Unwilling()
    {
        CupPageTests.SwitchOn();
        var harmony = new Harmony(Plugin.Id + ".smallcupwants");
        List<object> All(string ev) => ((IList)Ask("CupSquads", "Countries", "", Choice("CupEvent", ev), First.Year)!).Cast<object>().ToList();
        string Cut(string ev) => Text(All(ev).SelectMany(t => List(t, "Players")).Single(p => Text(p, "Id") == _unwilling), "Cut");
        var strongest = All(May).OrderByDescending(t => Read<double>(t, "Strength")).First();
        _unwilling = Text(List(strongest, "Players").First(p => Text(p, "Cut") == "Selected"), "Id");
        try
        {
            Set(PlusTests.Mod, "QPPersonality", false);
            Same("Selected", Cut(May), "a player who would rather not, with Personality off");
            Set(PlusTests.Mod, "QPPersonality", true);
            harmony.Patch(AccessTools.Method(Of("CupRelationships"), "WantsToPlay"), prefix: new HarmonyMethod(typeof(SmallCupTests), nameof(Wants)));
            Same("Declined", Cut(May), "the same player with Personality on");
            Same("Selected", Cut(January), "the same player in January");
            var team = All(May).Single(t => Text(t, "Country") == Text(strongest, "Country"));
            var replaced = (IDictionary)Ask("CupSquads", "Replacements", team, "")!;
            Check(replaced.Count == 1 && replaced.Contains(_unwilling), "it isn't known who was replaced");
            Same("Selected", Text(replaced[_unwilling]!, "Cut"), "the one who was called up");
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
        Check(letter.Subject.Contains("May Cup") && letter.BodyBeforeContent.Contains("30–31 May 2027"), $"wrong letter: {letter.Subject}, {letter.BodyBeforeContent}");
        foreach (var wait in OpenLetter(1)) yield return wait;
        NativeTests.Press(Named("Cup accept").Single());
        Same("Accepted", Text(Cup, "Job"), "the answer");
    }

    private static IEnumerable<Wait> Mail()
    {
        CupActionTests.Skipping(() =>
        {
            var day = new DayAdvancing();
            Pass(day);
            Check(day.Stopped && Rows(Cup, "Results").Count == 0, "skip passed our match");
            Set(PlusTests.Mod, "SkipWorldCup", true);
            PlaySmall();
        });
        Same(3, Letters.Length, "two days and one news item");
        Check(Letter(7).Subject.Contains("May Cup, 30 May 2027"), $"the first day's report: {Letter(7).Subject}");
        Check(Letter(0).Subject.Contains("won the 2027 May Cup"), $"the winner's news: {Letter(0).Subject}");
        Check(Ask("CupMail", "MissingResults", Book) is false, "its own mail counts as missing results");
        Check(Ask("CupMail", "MissingResults", Make("CupBook")) is true, "mail without results isn't noticed");
        Date = First.AddDays(2);
        Pass();
        Same(3, Letters.Length, "letters on the next day");
        yield break;
    }

    private static IEnumerable<Wait> Pages()
    {
        Set(PlusTests.Mod, "QPMasters", true);
        Ask("International", "Open");
        yield return NationalMatchDayTests.InternationalReady();
        yield return Wait.Pause(.6f);
        Same(5, Named("International starter").Length, "the five of the country that asks");
        foreach (var wait in CupPageTests.PressTab("Events")) yield return wait;
        foreach (var ev in new[] { "WorldCup", "Masters", January, May })
            Same(1, Named($"International {ev}").Length, $"details for {ev}");
        // On 1 May the January Cup of this year was missed, so it keeps nobody out and has no winner for the Masters.
        var rules = Named("International event").SelectMany(r => r.GetComponentsInChildren<TMP_Text>()).Select(t => t.text).ToList();
        foreach (var rule in new[] { "The best four outside the first 16", "The May Cup winner, and the best of the ranking", "One cup winner" })
            Check(rules.Contains(rule), $"\"{rule}\" is missing: {string.Join(" | ", rules)}");
        foreach (var wait in CupPageTests.PressTab("Ranking")) yield return wait;
        // Position, country, points, and then the CSWC, the Masters, the January Cup and the May Cup.
        var ranks = Named("Cup rank").Select(r => r.GetComponentsInChildren<TMP_Text>().Select(t => t.text).Where(t => !string.IsNullOrEmpty(t)).ToArray()).ToList();
        var wanted = List(Cup, "Provisional").Select(t => Translations.Country(Text(t, "Country"))).OrderBy(n => n, StringComparer.Ordinal);
        Same(string.Join(", ", wanted), string.Join(", ", ranks.Where(r => r[6] == "Invited").Select(r => r[1]).OrderBy(n => n, StringComparer.Ordinal)), "who would be in the May Cup");
        Same(7, ranks.Count(r => r[4] == "Invited"), "countries in the Masters, without the place of the May Cup winner");
        Same(1, Named("Cup free places").Length, "lines about that place");
        foreach (var wait in CupPageTests.PressTab("History")) yield return wait;
        Same(List(Book, "History").Count == 0 ? 1 : 0, Named("Cup nothing yet").Length, "a word for an empty history");
        foreach (var wait in CupPageTests.PressTab("Events")) yield return wait;
        Check(Named("Cup logo").All(r => r.GetComponentInChildren<UnityEngine.UI.Image>()?.sprite != null), "an event without its logo");
        var listed = ((IEnumerable)Ask("CupLists", "Of", First.Year)!).Cast<object>().Single(c => Read<string>(c, "Name") == "May Cup");
        Same(First, Read<DateTime>(listed, "First"), "first match in the tournament list");
        Same(First.AddDays(1), Read<DateTime>(listed, "Last"), "last match in the tournament list");
        foreach (var wait in CupPageTests.Open("Calendar")) yield return wait;
        Same(12, Named("Cup month").Length, "months");
        Check(Named("Cup national day").Any(r => r.GetComponentsInChildren<TMP_Text>().Any(t => t.text == "May Cup")), "the May Cup isn't in the calendar");
        foreach (var wait in CupPageTests.Open("Overview")) yield return wait;
        Same(4, Named("Cup entrant").Length, "countries that would be in");
        foreach (var wait in CupPageTests.Open("Road to the Cup")) yield return wait;
        Same(4, Named("Cup in").Length, "countries on the road");
        Ask("CupPage", "ShowSquad", Text(Rows(Cup, "Provisional")[0]!, "Country"));
        foreach (var wait in CupPageTests.Open("Squad")) yield return wait;
        Same(5, Named("Cup player").Length, "players in the five");
        Check(Named("Cup reply").Length >= 5, "replies are missing");
        Same(5, Named("Cup why in").Length, "reasons for the five");
        foreach (var wait in CupPageTests.Open("Match day")) yield return wait;
        Same(1, Named("Cup accept").Length, "the offer on Match day");
    }

    private static IEnumerable<Wait> Result()
    {
        Starter();
        PlaySmall();
        Ask("CupPage", "ShowYear", Choice("CupEvent", May), 2027);
        foreach (var wait in CupPageTests.Open("Overview")) yield return wait;
        Same("3 1", $"{Named("Cup tie").Length} {Named("Cup champions").Length}", "matches and winners");
        var back = Named("Cup back");
        Check(back.Length > 0 && back[0].GetComponentsInChildren<TMP_Text>().Any(t => t.text == "Back 1 June"), "it doesn't say when the players are back");
        foreach (var wait in CupPageTests.OpenInternational("History")) yield return wait;
        Check(Named("Cup past").Single().GetComponentsInChildren<TMP_Text>().Any(t => t.text == "May Cup"), "the past winner has no event");
    }

    private static IEnumerable<Wait> Off()
    {
        PlayDay();
        Same("2 1", $"{Rows(Cup, "Results").Count} {Letters.Length}", "semi-finals and their report");
        Set(PlusTests.Mod, "QPWorldCup", false);
        Date = First.AddDays(3);
        Set(PlusTests.Mod, "QPWorldCup", true);
        var past = List(Book, "History").Single();
        Same("Lapsed 2", $"{Text(past, "End")} {Rows(past, "Results").Count}", "the cup after its days were over");
        Same("", Text(past, "Champion"), "champion");
        Pass();
        Same(1, Letters.Length, "letters after switching it on again");
        yield break;
    }

    private static IEnumerable<Wait> OffAtLoad()
    {
        PlayDay();
        var book = Book;
        foreach (var name in new[] { "Data", "Recovery" })
        {
            var data = AccessTools.Field(Of("WorldCup"), name).GetValue(null)!;
            AccessTools.Property(data.GetType(), "SaveChanges").SetValue(data, false);
        }
        AccessTools.Field(Of("WorldCup"), "_openedOn").SetValue(null, Date);
        Set(PlusTests.Mod, "QPWorldCup", false);
        Check(!(bool)Field(book, "Paused"), "the saved cup was already paused");
        for (var day = 1; day <= 3; day++)
        {
            Date = First.AddDays(day);
            Pass();
        }
        Set(PlusTests.Mod, "QPWorldCup", true);
        var past = List(Book, "History").Single();
        Same("Lapsed 2", $"{Text(past, "End")} {Rows(past, "Results").Count}", "only the semi-finals after loading with the switch off");
        Same("", Text(past, "Champion"), "champion");
        yield break;
    }

    private static IEnumerable<Wait> Past()
    {
        var player = Starter();
        PlaySmall();
        var cup = List(Book, "History").Single();
        var own = List(cup, "Field").SelectMany(t => List(t, "Players")).Single(p => Text(p, "Id") == player.Id && Text(p, "Cut") == "Selected");
        Date = First.AddDays(40);
        IEnumerable<Wait> Show()
        {
            Ask("CupPage", "ShowYear", Choice("CupEvent", May), 2027);
            foreach (var wait in CupPageTests.Open("Overview")) yield return wait;
        }
        bool Listed() => Named("Cup back").Any(r => r.GetComponentsInChildren<TMP_Text>().Any(t => t.text == player.Nick));
        bool Says(string text) => Named("Cup back").Concat(Named("Cup due back")).Any(r => r.GetComponentsInChildren<TMP_Text>(true).Any(t => t.text.Contains(text)));

        player.TeamId = ""; // Sold since then.
        foreach (var wait in Show()) yield return wait;
        Check(Listed(), "a player who was sold later is gone from the cup");
        Check(Says("due back") && !Says("Back 1 June") && !Says("again"), "a past cup says more than its dates");

        player.TeamId = GlobalValues.TeamId; // Or signed since then.
        var club = AccessTools.Field(own.GetType(), "Club");
        club.SetValue(own, "quality-elsewhere");
        foreach (var wait in Show()) yield return wait;
        Check(!Listed(), "a player who was signed later is listed");

        club.SetValue(own, GlobalValues.TeamId);
        AccessTools.Field(cup.GetType(), "End").SetValue(cup, Choice("CupEnd", "Lapsed"));
        foreach (var wait in Show()) yield return wait;
        Check(Listed() && Named("Cup due back").Length == 0, "a cancelled cup says when the players came back");
    }

    private static IEnumerable<Wait> Asks()
    {
        ModMenu.Open(CupSettings);
        Row.Set(false);
        yield return Wait.Pause(.1f);
        Check(Row.Get(), "it was switched off without a question");
        ModesTests.Click("Switch off");
        Check(!Row.Get() && Ask("WorldCup", "get_Current") == null, "the answer didn't switch it off");
        ModMenu.Close();
    }

    // International leave

    private static bool IsAway(DataPlayer player, DateTime day)
    {
        Date = day;
        Ask("CupDuty", "Refresh");
        return Ask("CupLeave", "IsAway", player, day) is true;
    }

    private static IEnumerable<Wait> Leave()
    {
        var player = Starter();
        Same("False True True False", string.Join(" ", Enumerable.Range(-1, 4).Select(n => IsAway(player, First.AddDays(n)))), "away from the first match day to the final");
        var outside = DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot()
            .First(p => !p.Retired && !List(Cup, "Field").SelectMany(t => List(t, "Players")).Any(s => Text(s, "Id") == p.Id && Text(s, "Cut") is "Selected" or "Substitute"));
        Check(!IsAway(outside, First), "someone outside the cup is away");

        var absence = Ask("CupLeave", "AbsenceOf", player) as Absence ?? throw new TestFailed("the Training page doesn't know");
        if (Training.AbsenceOf(player) == null) Same(First.AddDays(2), absence.Until, "the day they are back");
        if (Training.Roles.Select(r => DataStaffs.GetMyStaffByRole(r)).FirstOrDefault(s => s != null) is { } trainer)
        {
            TrainingTrouble On(DateTime day, bool computing)
            {
                IsAway(player, day);
                var was = CalendarController.IsDayBeingComputed;
                CalendarController.IsDayBeingComputed = computing;
                try { return TrainingEventEngine.GetTrainingTrouble(trainer, player); }
                finally { CalendarController.IsDayBeingComputed = was; }
            }
            // A day trains after the date has changed. So the first date still trains, and the morning after the final doesn't.
            if (On(First.AddDays(5), false) == TrainingTrouble.None)
                Same("None Player_Attend Player_Attend None", string.Join(" ", Enumerable.Range(0, 4).Select(n => On(First.AddDays(n), true))), "training missed");
            else TestCommands.Print("The player can't train in this career anyway, so training wasn't compared.");
        }

        // The ways it ends early. A transfer is none: they are still at the cup.
        var club = player.TeamId;
        player.TeamId = "";
        Check(IsAway(player, First), "a transfer ended it");
        player.TeamId = club;
        player.Retired = true;
        Check(!IsAway(player, First), "a retired player is still away");
        player.Retired = false;
        Set(PlusTests.Mod, "QPCups", false);
        Check(!IsAway(player, First), "still away with the cups off");
        Set(PlusTests.Mod, "QPCups", true);
        Check(IsAway(player, First), "not away with the cups on again");
        Call(Cup, "Cancel", Choice("CupEnd", "Lapsed"));
        Check(!IsAway(player, First), "still away from a cancelled cup");
        yield break;
    }

    private static IEnumerable<Wait> Practice()
    {
        var (player, club) = (Starter(), GlobalValues.DataTeam);
        string Five() => string.Join(",", club.MainSquad.ToArray());
        bool Blocks() => HomeSkrimInvite.GetScrimBlockingPlayers().Snapshot().Any(p => p.Id == player.Id);
        var five = Five();
        Check(IsAway(player, First) && Blocks(), "practice goes ahead without a starter");
        Check(HomeSkrimInvite.BuildScrimsUnavailableText(HomeSkrimInvite.GetScrimBlockingPlayers()).Contains("National duty"), "the reason is missing");
        Ask("CupLeave", "Open");
        yield return Wait.Until(() => Named("Cup away").Length > 0, "the page National duty", 10f);

        Career.MakeAvailable(club); // An injury would block it too.
        Cover();
        Check(!Blocks(), "a stand-in doesn't help");
        Check(club.GetMainSquadPlayers().Snapshot().Any(p => p.Id == player.Id), "the stand-in also plays elsewhere");
        Ask("CupLeave", "SkipPractice", true);
        Check(Blocks(), "practice goes ahead although it is skipped");
        Same(five, Five(), "the club's starting five");
        IsAway(player, First.AddDays(2));
        Check(!Blocks(), "practice is still blocked on the morning after the final");
    }

    private static List<DataPlayer> Free(DataTeam team) => ((IEnumerable)Ask("CupLeave", "Free", team)!).Cast<ValueTuple<DataPlayer, bool>>().Select(p => p.Item1).ToList();
    private static IDictionary StandIns => (IDictionary)Field(Cup, "StandIns");

    /// <summary>Fills the club's bench with free agents who aren't at the cup, up to the game's ten players. Only in memory, and only for the test.</summary>
    private static IEnumerable<Wait> Benched(Func<IEnumerable<Wait>> run)
    {
        var club = GlobalValues.DataTeam;
        var there = List(Cup, "Field").SelectMany(t => List(t, "Players")).Select(p => Text(p, "Id")).ToHashSet();
        var added = DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot()
            .Where(p => p != null && string.IsNullOrEmpty(p.TeamId) && !p.Retired && p.Attributes != null && !there.Contains(p.Id) && Training.AbsenceOf(p) == null)
            .Take(Math.Max(0, 10 - club.GetAllPlayers().Count)).ToList();
        try
        {
            foreach (var player in added) club.AddUser(player);
            Ask("CupDuty", "Refresh");
            foreach (var wait in run()) yield return wait;
        }
        finally
        {
            foreach (var player in added) club.RemoveUser(player);
            Ask("CupDuty", "Refresh");
        }
    }

    /// <summary>The best on the bench go in for everyone who is away.</summary>
    private static List<string> Cover()
    {
        var chosen = Free(GlobalValues.DataTeam).Select(p => p.Id).Where(id => Ask("CupLeave", "Choose", id) is true).ToList();
        SkipIf(chosen.Count == 0 || ((ICollection)Ask("CupLeave", "Missing")!).Count > 0, "this test club has too few players on the bench and in the academy");
        return chosen;
    }

    /// <summary>Another club with a full five at home and somebody on the bench.</summary>
    private static DataTeam Opponent() => DataTeams.ERSTable().Snapshot().FirstOrDefault(t => !DataTeam.IsOwnedByUser(t) && !t.IsAcademy
        && t.GetMainSquadPlayers().Snapshot() is { Count: 5 } five && five.All(p => p != null && Ask("CupLeave", "IsAway", p, Date) is false) && Free(t).Count > 0)
        ?? throw new TestSkipped("no other club has a full five and a player on the bench");

    /// <summary>Gives a player of another club a place in the staged book alone.</summary>
    private static void CallUp(DataPlayer player)
    {
        var slot = List(Cup, "Field").SelectMany(t => List(t, "Players")).Last(p => Text(p, "Cut") == "Selected" && DataPlayers.Get(Text(p, "Id"))?.TeamId != GlobalValues.TeamId);
        AccessTools.Field(slot.GetType(), "Id").SetValue(slot, player.Id);
        AccessTools.Field(slot.GetType(), "Club").SetValue(slot, player.TeamId);
        Check(IsAway(player, Date), "a player who was called up isn't away");
    }

    private static IEnumerable<Wait> Recorded()
    {
        var (player, club, other) = (Starter(), GlobalValues.DataTeam, Opponent());
        var theirs = other.GetMainSquadPlayers().Snapshot()[0];
        CallUp(theirs);
        Check(IsAway(player, First), "our starter isn't away");
        var chosen = Cover();
        string Fives() => string.Join(",", club.MainSquad.ToArray().Concat(other.MainSquad.ToArray()));
        var fives = Fives();
        var was = GlobalValues.CurrentMatch;
        var state = new object?[] { null };
        try
        {
            // As the simulation does it: the recorder first, then the two lists. No match is played.
            GlobalValues.CurrentMatch = new DataMatch
            {
                Id = "quality-practice", Team1Id = club.Id, Team2Id = other.Id, TournamentId = "", Type = TypeMatch.TRAINING, SeriesType = SeriesType.Bo1, Date = GlobalValues.CurrentDate
            };
            Ask("CupLeave", "Enter", state);
            Check(state[0] is true, "the stand-ins weren't prepared");
            MatchStatsRecorder.CreateRecorder(GlobalValues.CurrentMatch);
            var recorder = MatchStatsRecorder._instance ?? throw new TestFailed("a practice match has no recorder");
            MatchStatsRecorder.StartRecordingNewMap(MapPractice.Pool.First(), Side.CT);
            Same(10, recorder._playerMapStats.Count, "players with figures");
            foreach (var (team, away, ids) in new[] { (club, player, recorder._team1PlayerIds), (other, theirs, recorder._team2PlayerIds) })
            {
                var side = team.GetMainSquadPlayers().Snapshot().Select(p => p.Id).ToList();
                Check(side.Count == 5 && !side.Contains(away.Id) && (team.Id != club.Id || chosen.All(side.Contains)), $"the wrong five of {team.Name}: {string.Join(", ", side)}");
                Check(ids.Count == 5 && side.All(id => ids.Contains(id)), $"the recorder has other players of {team.Name}");
                Check(side.All(id => recorder._playerMapStats.ContainsKey(id)) && !recorder._playerMapStats.ContainsKey(away.Id), $"the map has figures for the wrong players of {team.Name}");
            }
        }
        finally
        {
            Ask("CupLeave", "Leave", state);
            if (MatchStatsRecorder._instance != null) MatchStatsRecorder.ClearRecorder();
            GlobalValues.CurrentMatch = was;
        }
        Same(fives, Fives(), "the starting fives of both clubs");
        Check(club.GetMainSquadPlayers().Snapshot().Any(p => p.Id == player.Id), "the stand-in also plays after practice");
        yield break;
    }

    private static IEnumerable<Wait> Refused()
    {
        var (player, other) = (Starter(), Opponent());
        Check(IsAway(player, First), "our starter isn't away");
        Cover();
        var invite = new UnityEngine.GameObject("Quality test").AddComponent<HomeSkrimInvite>();
        invite._opponent = other;
        bool May() => Ask("CupLeave", "MayStart", invite) is true;
        var harmony = new Harmony(Plugin.Id + ".unhook");
        var hooks = new[]
        {
            AccessTools.Method(typeof(HomeSkrimInvite), nameof(HomeSkrimInvite.GetScrimBlockingPlayers)), AccessTools.Method(typeof(DataTeam), nameof(DataTeam.GetMainSquadPlayers)),
            AccessTools.Method(typeof(MatchStatsRecorder), nameof(MatchStatsRecorder.CreateRecorder)), AccessTools.Method(typeof(SimulationMod), nameof(SimulationMod.StartSimulation))
        };
        try
        {
            Check(Ask("CupLeave", "get_Swaps") is true && May(), "practice is refused although everyone is covered");
            foreach (var hook in hooks)
            {
                harmony.Unpatch(hook, HarmonyPatchType.All, PlusTests.Plus + ".leave");
                Check(Ask("CupLeave", "get_Swaps") is false && !May(), $"practice can start without the hook on {hook.Name}");
                Ask("CupLeave", "Connect");
                Check(Ask("CupLeave", "get_Swaps") is true && May(), $"the hook on {hook.Name} didn't come back");
            }
            Same(1, Harmony.GetPatchInfo(hooks[1]).Postfixes.Count(p => p.owner == PlusTests.Plus + ".leave"), "hooks on the starting five");

            // The game's own start, with nothing but the last look in its way.
            Ask("CupLeave", "SkipPractice", true);
            harmony.Unpatch(hooks[0], HarmonyPatchType.All, PlusTests.Plus + ".leave");
            var match = GlobalValues.CurrentMatch?.Id;
            invite.StartMatch();
            Same(match, GlobalValues.CurrentMatch?.Id, "the match after a start that was refused");
            Ask("CupLeave", "Connect");
            Ask("CupLeave", "SkipPractice", false);

            // Somebody of theirs is away. One on the bench is enough, and nobody isn't.
            CallUp(other.GetMainSquadPlayers().Snapshot()[0]);
            Check(IsAway(player, First) && May(), "practice is refused although they have a player on the bench");
            foreach (var free in Free(other)) free.TeamId = "";
            Check(!May(), "practice can start against four players");
        }
        finally
        {
            Ask("CupLeave", "Connect");
            UnityEngine.Object.DestroyImmediate(invite.gameObject);
        }
        yield break;
    }

    private static IEnumerable<Wait> Injured()
    {
        var (player, club) = (Starter(), GlobalValues.DataTeam);
        Career.MakeAvailable(club);
        Career.MaxMorale(club);
        Check(IsAway(player, First), "our starter isn't away");
        Cover();
        UnityEngine.UI.Button Start() => Named("Cup practice start").Single().GetComponentInChildren<UnityEngine.UI.Button>(true);
        string Says() => string.Join(" ", Named("Cup practice").Single().GetComponentsInChildren<TMP_Text>(true).Select(t => t.text));
        Ask("CupLeave", "Open");
        yield return Wait.Until(() => Named("Cup practice start").Length == 1, "the page National duty", 10f);
        Check(Start().interactable, $"practice can't start although everyone is covered: {Says()}");
        var badges = Named("Cup away").Length;

        player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Injured;
        Ask("CupDuty", "Refresh");
        yield return Wait.Pause(.5f);
        Check(HomeSkrimInvite.GetScrimBlockingPlayers().Snapshot().Any(p => p.Id == player.Id), "the game's own check is gone");
        Check(!Start().interactable && Says().Contains(player.Nick), $"the page says that practice can start: {Says()}");
        Same(badges - 1, Named("Cup away").Length, "badges for national duty beside the injury");

        GamePages.Open("squad");
        yield return PageReady("squad", .5f);
        Ask("CupDuty", "Refresh");
        Check(!Named("Cup duty").Any(r => r.parent.GetComponent<PlayerSquadCard>()._player.Id == player.Id), "national duty covers the injury on Squad");
        var card = Active<PlayerSquadCard>().First(c => c._player?.Id == player.Id);
        Check(card._physicalStatusView.GetComponentsInChildren<UnityEngine.UI.Graphic>(true).All(g => g.canvasRenderer.GetAlpha() == 1f), "the injury can't be seen on Squad");
    }

    private static IEnumerable<Wait> Stale()
    {
        var (player, club) = (Starter(), GlobalValues.DataTeam);
        Check(IsAway(player, First), "our starter isn't away");
        SkipIf(Free(club).Count == 0, "this test club has nobody on the bench or in the academy");
        var reserve = Free(club)[0];
        StandIns["quality-gone"] = reserve.Id; // For a starter who has been sold.
        Check(Ask("CupLeave", "Choose", reserve.Id) is true, "the click did nothing");
        Same($"1 {reserve.Id}", $"{StandIns.Count} {StandIns.Values.Cast<string>().First()}", "stand-ins after one click");
        Check(!StandIns.Contains("quality-gone"), "the click only took out someone who had left");
        Check(Ask("CupLeave", "Choose", reserve.Id) is true && StandIns.Count == 0, "a second click doesn't take them out");

        // A stand-in who leaves doesn't come back by themselves.
        Ask("CupLeave", "Choose", reserve.Id);
        var team = reserve.TeamId;
        reserve.TeamId = "";
        Ask("CupDuty", "Refresh");
        reserve.TeamId = team;
        Ask("CupDuty", "Refresh");
        Same(0, StandIns.Count, "stand-ins after one has left");
        yield break;
    }

    private static IEnumerable<Wait> Reminders()
    {
        Prepare(); // Skips a club without all three trainers.
        var player = Starter();
        Check(IsAway(player, First), "our starter isn't away");
        var here = GlobalValues.DataTeam.GetAllPlayersAndAcademy().Snapshot().Where(p => p.IsActiveForTrainings() && Ask("CupLeave", "IsAway", p, First) is false).ToList();
        SkipIf(here.Count == 0 || !player.IsActiveForTrainings(), "nobody can train in this test club");
        bool Asks() => new TrainingTypeDefinition { _staff = StaffRole.Coach }.ShouldShow();
        bool AsksAll() => new TrainingIndicatorrDefinition().ShouldShow();
        var plans = DataTrainings.Trainings;
        foreach (var role in Training.Roles)
            foreach (var one in here) Training.SetPlan(one, DataStaffs.GetMyStaffByRole(role), Training.SkillsFor(role).Take(1));
        Check(!Asks() && !AsksAll(), "the game asks for a plan for someone who is away");

        // A plan of theirs doesn't stand in for one that is missing.
        IsAway(player, First.AddDays(-1)); // The game may not take a plan for someone who is away.
        foreach (var role in Training.Roles) Training.SetPlan(player, DataStaffs.GetMyStaffByRole(role), Training.SkillsFor(role).Take(1));
        IsAway(player, First);
        Check(!Asks() && !AsksAll(), "the game asks although everyone who is here has a plan");
        var coach = DataStaffs.GetMyStaffByRole(StaffRole.Coach).Id;
        plans.Remove(plans.Snapshot().First(t => t.PlayerId == here[0].Id && t.StaffId == coach));
        Check(Asks() && AsksAll(), "the game doesn't ask for a plan that is missing");
        Check(DataTrainings.Trainings.Pointer == plans.Pointer && plans.Snapshot().Any(t => t.PlayerId == player.Id), "the career's own plans changed");
        Check(player.IsActiveForTrainings(), "the player can't train outside the reminder");

        IsAway(player, First.AddDays(2));
        Training.SetPlan(here[0], DataStaffs.GetMyStaffByRole(StaffRole.Coach), Training.SkillsFor(StaffRole.Coach).Take(1));
        plans.Remove(plans.Snapshot().First(t => t.PlayerId == player.Id && t.StaffId == coach));
        Check(Asks(), "the game doesn't ask for a plan for someone who is back");
        yield break;
    }
}
