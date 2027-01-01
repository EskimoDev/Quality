using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using HarmonyLib;
using static QualityLib.TestTools.CupScreens;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;
using static QualityLib.TestTools.WorldCupTests;

namespace QualityLib.TestTools;

/// <summary>The World Cup of 32 countries with its qualifier, the points every country starts with, and what older versions left in a save. The whole event is
/// played in <see cref="WorldCupTests"/>.</summary>
internal static class WideCupTests
{
    internal static void Register()
    {
        Add("the pairs of the qualifier and who gets in", Pairs, false);
        Add("44, 36 and 32 countries", Fewer, false);
        Add("the order of the 48, and 31 countries", Order, false);
        Add("both rounds of the qualifier on one day", OneDay, true);
        Add("an older one that is on ends as it began", OldRunning, true);
        Add("an older one that is over stays as it is", OldFinished, false);
        Add("an older one that is only prepared changes over", Prepared, true);
        Add("starting points are given once and fade", Points, true);
        Add("small cup winners in the Nations Masters", Winners, false);
        Add("nobody twice in the small cups of a year", Twice, false);
        Add("a pause doesn't cancel a CSWC or a Masters", Paused, true);
        Tests.BuiltIn("wide world cup: file formats 1, 2 and 3", PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(Formats), fresh: true);

        static void Add(string name, Func<IEnumerable<Wait>> run, bool fresh) => Tests.BuiltIn("wide world cup: " + name, PlusTests.Mod, run, fresh: fresh);
    }

    private static string Text(object of, string field) => Field(of, field).ToString()!;
    private static List<object> List(object of, string field) => Rows(of, field).Cast<object>().ToList();
    private static int SeedOf(object team) => (int)Field(team, "Seed");
    private static object Event(string name) => Choice("CupEvent", name);

    // Made-up countries. Each is named by its seed.

    private static object Locked(int countries) => Make("CupEdition", Saved(new
    {
        Year = 2028, Format = 2, Field = Enumerable.Range(1, countries).Select(i => new { Country = $"C{i}", Seed = i, Group = -1 })
    }));

    private static object Team(object cup, int seed) => List(cup, "Field").Single(t => SeedOf(t) == seed);
    private static string Status(object cup, int seed) => Call(cup, "Status", Team(cup, seed))!.ToString()!;

    private static string PairsOf(object cup, int day) => string.Join(" ", ((IEnumerable)Call(cup, "Pairs", day)!).Cast<object>()
        .Select(p => $"{SeedOf(Field(p, "Item1"))}-{(Field(p, "Item2") is { } two ? SeedOf(two) : "")}"));

    /// <summary>Gives every match of a day a result.</summary>
    /// <param name="upset">Whether the lower seed of the two wins, by the seed of the first.</param>
    private static int Settle(object cup, int day, Func<int, bool> upset)
    {
        var games = ((IEnumerable)Call(cup, "Games", day)!).Cast<object>().Select(g => (One: Field(g, "Item1"), Two: Field(g, "Item2"))).ToList();
        foreach (var (one, two) in games)
            Rows(cup, "Results").Add(Make("CupSeries", Saved(new
            {
                Day = day, One = Text(one, "Country"), Two = Text(two, "Country"), Winner = Text(upset(SeedOf(one)) ? two : one, "Country"), Maps = new[] { new { A = 13, B = 5 } }
            })));
        return games.Count;
    }

    private static string Entrants(object cup)
    {
        Call(cup, "DrawAfterQualifier", 5);
        var teams = List(cup, "Field").Where(t => (int)Field(t, "Group") >= 0).OrderBy(SeedOf).ToList();
        Same(32, teams.Count, "countries in the groups");
        foreach (var group in teams.GroupBy(t => Field(t, "Group"))) Same("0123", string.Concat(group.Select(t => teams.IndexOf(t) / 8)), "one of each pot");
        return string.Join(" ", teams.Skip(16).Select(SeedOf));
    }

    private static IEnumerable<Wait> Pairs()
    {
        var cup = Locked(48);
        Same("17-32 18-31 19-30 20-29 21-28 22-27 23-26 24-25 33-48 34-47 35-46 36-45 37-44 38-43 39-42 40-41", PairsOf(cup, -2), "first round");
        Same("", PairsOf(cup, -1), "second round before the first");
        Same("In Waits Waits", $"{Status(cup, 16)} {Status(cup, 17)} {Status(cup, 48)}", "before the first day");

        // 17, 18 and 33 lose to lower seeds.
        Same(16, Settle(cup, -2, one => one is 17 or 18 or 33), "matches of the first round");
        Same("17-48 18-40 25-39 26-38 27-37 28-36 29-35 30-34", PairsOf(cup, -1), "the best loser meets the lowest winner");
        Same("In SecondChance In Out PlaysAgain PlaysAgain", string.Join(" ", new[] { 32, 17, 24, 33, 48, 34 }.Select(s => Status(cup, s))), "after the first day");
        Call(cup, "DrawAfterQualifier", 5);
        Check(List(cup, "Field").All(t => (int)Field(t, "Group") < 0), "the groups were drawn before the qualifier was over");

        Same(8, Settle(cup, -1, one => one == 17), "matches of the second round");
        Same("Out In In Out", string.Join(" ", new[] { 17, 48, 18, 40 }.Select(s => Status(cup, s))), "after the second day");
        Same("18 19 20 21 22 23 24 25 26 27 28 29 30 31 32 48", Entrants(cup), "who got through the qualifier");
        foreach (var day in new[] { 2, 3, 4 }) Same(16, ((IEnumerable)Call(cup, "Games", day)!).Cast<object>().Count(), $"group matches on day {day}");
        yield break;
    }

    private static IEnumerable<Wait> Fewer()
    {
        var cup = Locked(44);
        Same("17-32 18-31 19-30 20-29 21-28 22-27 23-26 24-25 33- 34- 35- 36- 37-44 38-43 39-42 40-41", PairsOf(cup, -2), "first round of 44");
        Same(12, Settle(cup, -2, _ => false), "matches of the first round of 44");
        Same("PlaysAgain", Status(cup, 33), "a country without an opponent");
        Same("25-40 26-39 27-38 28-37 29-36 30-35 31-34 32-33", PairsOf(cup, -1), "second round of 44");
        Same(8, Settle(cup, -1, _ => false), "matches of the second round of 44");
        Same(string.Join(" ", Enumerable.Range(17, 16)), Entrants(cup), "who gets in of 44");

        cup = Locked(36);
        Same(8, Settle(cup, -2, _ => false), "matches of the first round of 36");
        Same("25- 26- 27- 28- 29-36 30-35 31-34 32-33", PairsOf(cup, -1), "second round of 36");
        Same("In SecondChance PlaysAgain", $"{Status(cup, 25)} {Status(cup, 32)} {Status(cup, 33)}", "after the first day of 36");
        Same(4, Settle(cup, -1, one => one == 32), "matches of the second round of 36");
        Same(string.Join(" ", Enumerable.Range(17, 15).Append(33)), Entrants(cup), "who gets in of 36");

        cup = Locked(32);
        Same(8, Settle(cup, -2, _ => true), "matches of the first round of 32");
        Check(Call(cup, "IsDone", -1) is true, "the second round of 32 countries still waits for matches");
        Same(string.Join(" ", Enumerable.Range(17, 16)), Entrants(cup), "who gets in of 32");
        yield break;
    }

    /// <summary>Countries that can field five, the strongest first. Named A, B and so on, or by number.</summary>
    private static IList Pool(int count, Func<int, string> name, string without = "") => (IList)Field(Make("CupEdition", Saved(new
    {
        Field = Enumerable.Range(0, count).Select(i => new { Country = name(i), Players = Enumerable.Range(0, name(i) == without ? 4 : 5).Select(_ => new { Rating = 20 - i / 10f }) })
    })), "Field");

    private static string Letter(int i) => ((char)('A' + i)).ToString();
    private static string Seeds(object book, IList pool, string ev, DateTime on, string between = "") =>
        string.Join(between, ((IList)Call(book, "Seeds", pool, Event(ev), on)!).Cast<object>().Select(t => Text(t, "Country")));

    private static IEnumerable<Wait> Order()
    {
        var book = Make("CupBook", Saved(new { History = new[] { new { Year = 2028, End = 1, Field = new[] { new { Country = "C50", Points = 30 }, new { Country = "C49", Points = 10 } } } } }));
        var on = new DateTime(2030, 1, 2);
        Same(string.Join(" ", Enumerable.Range(1, 46).Prepend(49).Prepend(50).Select(i => $"C{i}")), Seeds(book, Pool(50, i => $"C{i + 1}"), "WorldCup", on, " "), "by points, then by strength");
        Same(16, Seeds(book, Pool(31, i => $"C{i + 1}"), "WorldCup", on, " ").Split(' ').Length, "countries of a CSWC with 31 to choose from");
        Same(32, Seeds(book, Pool(32, i => $"C{i + 1}"), "WorldCup", on, " ").Split(' ').Length, "countries of a CSWC with 32 to choose from");

        // Three fives total 92.75 between the 15th (93) and 16th (92.5). B and C have the better top player.
        var pool = Pool(31, i => $"T{i}", "T30");
        book = Make("CupBook", Saved(new { Started = January, StartingPoints = new { T30 = 60 } }));
        foreach (var country in new[] { "A", "C", "B" })
        {
            var ratings = country == "A" ? new[] { 19, 19, 19, 18, 17.75f } : new[] { 20, 19, 18, 18, 17.75f, 15 };
            var team = Make("CupTeam", Saved(new { Country = country, Players = ratings.Select((rating, i) => new { Id = i.ToString(), Rating = rating, Cut = i < 5 ? 0 : 1 }) }));
            if (country == "B")
            {
                Func<string, string, bool> rivals = (_, _) => false;
                Ask("CupSquads", "Apply", team, new List<string> { "5", "1", "2", "3", "4", "0" }, rivals);
                Same("Substitute", Text(List(team, "Players")[0], "Cut"), "the best player on the bench");
            }
            pool.Add(team);
        }
        Same("C A T15 T16", Seeds(book, pool, "JanuaryCup", new DateTime(2029, 1, 9), " "), "outside the first 16");
        var ranking = ((IEnumerable)Call(book, "Ranking", pool, on, false)!).Cast<object>().Select(r => Text(Field(r, "Item1"), "Country")).ToList();
        Same("B C A", string.Join(" ", ranking.Skip(15).Take(3)), "places 16 to 18");
        Check(!ranking.Contains("T30"), "a points holder without five took a place");
        Same(string.Join(" ", ranking), Seeds(book, pool, "WorldCup", on, " "), "ranking and draw");
        yield break;
    }

    private static IEnumerable<Wait> OneDay()
    {
        var book = Start();
        var cup = Field(book, "Current");
        OfferTo(cup, 17);
        Check(Call(cup, "Answer", true, December) is true, "accept");
        Advance(book, January);
        string Dates() => string.Join(" ", WideDays.Select(day => ((DateTime)Call(cup, "DateOf", day)!).Day));
        Same("2 3 4 5 6 7 8 9 10", Dates(), "dates with all nine days free");

        // A club event took 10 January on the morning the squads lock.
        Advance(book, OnDay(-2), schedule: "Short");
        Same("2 2 3 4 5 6 7 8 9", Dates(), "dates with eight days free");
        Same(0, Rows(cup, "Results").Count, "our match didn't wait");
        var until = AccessTools.Field(book.GetType(), "Until");
        until.SetValue(book, -2); // As the button on Match day does.
        Advance(book, OnDay(-2), true, "Short");
        until.SetValue(book, null);
        Same(FirstRound(cup), Rows(cup, "Results").Count, "matches of the first round");
        Same(-1, (int)Call(cup, "DayOf", OnDay(-2))!, "the round that is next on the same day");
        Advance(book, OnDay(-2), true, "Short");
        Same(FirstRound(cup) + SecondRound(cup), Rows(cup, "Results").Count, "matches of the day");
        Check(List(cup, "Field").Count(t => (int)Field(t, "Group") >= 0) == 32, "the groups aren't drawn that evening");

        var mail = Make("CupBook");
        foreach (var day in new[] { -2, -1 }) Ask("CupMail", "Queue", mail, cup, day);
        var letters = List(mail, "Pending");
        Check(Text(letters[0], "Subject").Contains("First round, 2 January") && Text(letters[1], "Subject").Contains("Second round, 2 January"),
            $"the reports of the day don't name the round: {string.Join(" | ", letters.Select(l => Text(l, "Subject")))}");

        Advance(book, new DateTime(2028, 1, 9), true, "Short");
        Same("Finished", Text(List(book, "History").Single(), "End"), "played to the end on 9 January");

        book = Start();
        Advance(book, January);
        Advance(book, OnDay(-2), schedule: "Shorter");
        Same("Clash", Text(List(book, "History").Single(), "End"), "with only seven days free");
        yield break;
    }

    // What older versions left

    private static IEnumerable<Wait> OldRunning()
    {
        var book = OldBook();
        var cup = Field(book, "Current");
        Advance(book, January.AddDays(1), true);
        Same("First 8 16", $"{Field(cup, "Format")} {Rows(cup, "Results").Count} {Rows(cup, "Field").Count}", "format, matches and countries after its first day");
        Check(((IDictionary)Field(book, "StartingPoints")).Count > 0, "an older career got no starting points");
        Advance(book, January.AddDays(4), true);
        Same(24, Rows(cup, "Results").Count, "matches after the day off");
        Check(Field(cup, "RestReported") is true, "the day off is gone");
        Advance(book, January.AddDays(7), true);
        Same($"First Finished 31 {new DateTime(2028, 1, 8):d}", $"{Field(cup, "Format")} {Field(cup, "End")} {Rows(cup, "Results").Count} {Read<DateTime>(cup, "Last"):d}", "its end");
        Same("6666778", string.Concat(List(cup, "Results").Skip(24).Select(m => Field(m, "Day"))), "its knockout days");
        Check(List(cup, "Field").All(t => Rows(t, "Players").Count == 5), "a squad of an older one has substitutes");
        Check(List(cup, "Results").All(m => Rows(m, "OnePlayed").Count + Rows(m, "TwoPlayed").Count == 0), "an older one says who played");
        yield break;
    }

    private static object OldHistory() => new
    {
        Year = 2028, End = 1, Champion = "A", Mvp = "p0", Coach = "B", Job = 2, Goal = 2, Met = true,
        Field = Enumerable.Range(0, 16).Select(i => new { Country = Letter(i), Group = i / 4, Seed = i + 1, Points = i == 0 ? 260 : 10, Players = Enumerable.Range(0, 5).Select(p => new { Id = $"p{i * 5 + p}", Cut = 0 }) }),
        Results = new[] { new { Day = 5 + 1, One = "A", Two = "C", Winner = "A" }, new { Day = 8, One = "A", Two = "B", Winner = "A" } }
    };

    private static IEnumerable<Wait> OldFinished()
    {
        var book = Make("CupBook", Saved(new { History = new[] { OldHistory() } }));
        var cup = List(book, "History").Single();
        Same("First SemiFinal Accepted", $"{Field(cup, "Format")} {Field(cup, "Goal")} {Field(cup, "Job")}", "words that are numbers in the file");
        Same("2 3 4 5 6 7 8", string.Join(" ", new[] { 2, 3, 4, 5, 6, 7, 8 }.Select(day => ((DateTime)Call(cup, "DateOf", day)!).Day)), "its dates");
        Check(Call(cup, "IsRest", 5) is true && Call(cup, "OneMap", 4) is true && Call(cup, "OneMap", 6) is false, "its days mean something else now");
        Same("Quarter-final", (string)Ask("CupOverview", "StageOf", cup, List(cup, "Results")[0])!, "the stage of a match");
        Same(260, (int)Call(book, "Points", "A", new DateTime(2030, 1, 2))!, "points of its champions");
        Same(Saved(book), Saved(Make("CupBook", Saved(book))), "the book after another save");
        yield break;
    }

    private static IEnumerable<Wait> Prepared()
    {
        foreach (var accepted in new[] { true, false })
        {
            var file = JsonNode.Parse(Saved(Field(Start(), "Current")))!.AsObject();
            var sixteen = file["Provisional"]!.AsArray().OrderBy(t => (int)t!["Seed"]!).Take(16).Select(t => JsonNode.Parse(t!.ToJsonString())!).ToArray();
            var country = (string)sixteen[9]["Country"]!;
            foreach (var gone in new[] { "Format", "Squad", "Clubs" }) file.Remove(gone);
            file["Provisional"] = new JsonArray(sixteen);
            file["Offer"] = country;
            file["Coach"] = accepted ? country : "";
            file["Job"] = accepted ? 2 : 1;
            file["Goal"] = 0; // To win a group match.
            foreach (var (name, value) in new[] { ("Pick", 1), ("Ban", 2), ("Style", 2) }) file[name] = value;
            foreach (var (name, value) in new[] { ("Keep", "one-of-two"), ("Leader", "somebody") }) file[name] = value;
            file["Invited"] = true;
            var book = Make("CupBook", new JsonObject { ["World"] = GlobalValues.WorldSeed, ["AsOf"] = December, ["Current"] = file }.ToJsonString());
            var cup = Field(book, "Current");
            Same("First", Text(cup, "Format"), "the format before");

            Advance(book, December.AddDays(1));
            Check(Field(book, "Current") == cup, "another one took its place");
            Same("Wide", Text(cup, "Format"), "the format after");
            Same(Entered(), Rows(cup, "Provisional").Count, "countries after");
            Same($"{country} {(accepted ? country : "")} {(accepted ? "Accepted" : "Offered")}", $"{Field(cup, "Offer")} {Field(cup, "Coach")} {Field(cup, "Job")}", "the offer and the answer");
            Same("1 2 Aggressive one-of-two somebody True", string.Join(" ", new[] { "Pick", "Ban", "Style", "Keep", "Leader", "Invited" }.Select(name => Field(cup, name))), "what the player had chosen");
            var seed = SeedOf(List(cup, "Provisional").Single(t => Text(t, "Country") == country));
            Same(seed <= 4 ? "SemiFinal" : seed <= 8 ? "QuarterFinal" : seed <= 16 ? "LastSixteen" : "Groups", Text(cup, "Goal"), $"the target of seed {seed}");
            Advance(book, January);
            Advance(book, OnDay(-2));
            Same(Entered(), Rows(cup, "Field").Count, "squads that were locked");
        }
        // After upgrading while the coach's country couldn't field five, the wide cup still has the old goal.
        var upgraded = Start();
        var open = Field(upgraded, "Current");
        OfferTo(open, 17);
        Check(Call(open, "Answer", true, December) is true, "no job for seed 17");
        AccessTools.Field(open.GetType(), "Goal").SetValue(open, Choice("CupGoal", "GroupWin"));
        Rows(open, "Provisional").Remove(List(open, "Provisional").Single(t => SeedOf(t) == 17));
        Advance(upgraded, January);
        Advance(upgraded, OnDay(-2));
        Same(Text(open, "Coach"), Text(Team(open, 17), "Country"), "country back at lock");
        Same("Groups", Text(open, "Goal"), "the returning country's target");
        yield break;
    }

    private static int FormatOf(object book) => (int)JsonNode.Parse(Saved(Make("CupFile", Saved(book))))!["Format"]!;

    private static IEnumerable<Wait> Formats()
    {
        Same(1, FormatOf(Make("CupBook", Saved(new { History = new[] { OldHistory() } }))), "the format of a book with nothing new");
        Same(2, FormatOf(Make("CupBook", Saved(new { StartingPoints = new Dictionary<string, int> { ["A"] = 60 }, Started = December }))), "with starting points");
        Same(2, FormatOf(Make("CupBook", Saved(new { Current = new { Year = 2028, Event = 3, First = new DateTime(2028, 5, 30) } }))), "legacy May Cup without a grant");
        Same(2, FormatOf(Make("CupBook", Saved(new { History = new[] { Small(2, 2028, "A", "A", "B", "C", "D") } }))), "legacy January Cup in history");
        Same(2, FormatOf(Make("CupBook", Saved(new { Ahead = new { Year = 2028 } }))), "any occupied ahead slot");
        foreach (var where in new[] { "Current", "Ahead" })
            Same(2, FormatOf(Make("CupBook", new JsonObject { [where] = new JsonObject { ["Year"] = 2028, ["Format"] = 1 } }.ToJsonString())), $"with something new as {where}");
        Same(2, FormatOf(Make("CupBook", Saved(new { History = new[] { new { Year = 2028, Format = 2 } } }))), "with something new in the history");

        // The way that reads a save while the events are off.
        const string id = "quality-cup-format-test";
        var path = Path.Combine(Path.GetDirectoryName(CupPath)!, id + ".json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            foreach (var format in new[] { 1, 2, 3 })
            {
                File.WriteAllText(path, Saved(new { Format = format, World = 7, History = new[] { OldHistory() } }));
                var file = Ask("WorldCup", "ReadOnly", id) ?? throw new TestFailed($"format {format} couldn't be read");
                Same(format == 3, (bool)Field(file, "IsNewer"), $"format {format} counts as newer");
                Same(format == 3 ? 0 : 1, Rows(Field(file, "Book"), "History").Count, $"past events in format {format}");
            }
        }
        finally { File.Delete(path); }
        yield break;
    }

    // Points

    private static IEnumerable<Wait> Points()
    {
        var book = Start();
        var given = (Dictionary<string, int>)Field(book, "StartingPoints");
        var able = AllCountries().Where(t => List(t, "Players").Count(p => Text(p, "Cut") == "Selected") == 5).Select(t => (Country: Text(t, "Country"), Strength: Read<double>(t, "Strength")))
            .OrderByDescending(t => t.Strength).ToList();
        Same(able.Count, given.Count, "countries with starting points");
        var first = able[0].Country;
        Same(60, given.Values.Max(), "the most");
        Same(60, given[first], "points of the strongest");
        for (var i = 1; i < able.Count; i++) // Equal strength goes by the best player.
            Check(able[i].Strength == able[i - 1].Strength || given[able[i].Country] <= given[able[i - 1].Country], $"{able[i].Country} has more than the stronger {able[i - 1].Country}");
        Check(given.Values.Min() >= 1 && given.Values.Count(p => p > 1) < 48, "the 48th and those after it don't have 1");

        var before = Saved(given);
        var earlier = December.AddYears(-2);
        Same(0, (int)Call(book, "Points", first, earlier)!, "draw before the grant");
        Same(0, (int)Call(book, "PointsNow", first, earlier)!, "ranking before the grant");
        var restored = Make("CupBook", Saved(book));
        Call(restored, "Open", GlobalValues.WorldSeed, earlier);
        Same(0, ((IDictionary)Field(restored, "StartingPoints")).Count, "future grant on rollback");
        Advance(restored, earlier);
        Same(earlier, (DateTime)Field(restored, "Started"), "fresh grant after rollback");
        Same(60, StartingPoints(restored, first), "points in the restored career");
        Advance(book, December.AddDays(9));
        Advance(book, January);
        var copy = Make("CupBook", Saved(book));
        Advance(copy, OnDay(-2));
        foreach (var one in new[] { book, copy })
        {
            Same(before, Saved(Field(one, "StartingPoints")), "the starting points later");
            Same(December, (DateTime)Field(one, "Started"), "the day they were given");
        }

        Call(copy, "Open", GlobalValues.WorldSeed, December);
        Same(before, Saved(Field(copy, "StartingPoints")), "rollback to the day of the grant");
        int On(DateTime day) => (int)Call(book, "Points", first, day)!;
        Same("60 60 30 0", $"{On(December)} {On(December.AddYears(2))} {On(December.AddYears(4))} {On(December.AddYears(6))}", "in full for two years, then fading over four");
        Rows(book, "History").Add(Make("CupEdition", Saved(new { Year = 2028, End = 1, Field = new[] { new { Country = first, Points = 100 } } })));
        Same(160, On(new DateTime(2028, 6, 1)), "with the points of a CSWC");
        Same(160, (int)Call(book, "PointsNow", first, new DateTime(2028, 6, 1))!, "the same in the ranking of the day");
        yield break;
    }

    private static object Small(int ev, int year, string champion, params string[] field) => new
    {
        Event = ev, Year = year, First = ev == 2 ? new DateTime(year, 1, 9) : new DateTime(year, 5, 30), End = 1, Champion = champion, Field = field.Select(c => new { Country = c })
    };

    private static IEnumerable<Wait> Winners()
    {
        var on = new DateTime(2029, 11, 29);
        var book = Make("CupBook", Saved(new { History = new[] { Small(2, 2029, "R", "R"), Small(3, 2029, "S", "S") } }));
        Same("ABCDEFRS", Seeds(book, Pool(20, Letter), "Masters", on), "both winners and the best six");
        Same("ABCDEFGS", Seeds(book, Pool(20, Letter, "R"), "Masters", on), "with a winner that can't field five");
        book = Make("CupBook", Saved(new { History = new[] { Small(3, 2028, "S", "S"), Small(3, 2029, "B", "B") } }));
        Same("ABCDEFGH", Seeds(book, Pool(20, Letter), "Masters", on), "with last year's winner, and one that is in anyway");
        yield break;
    }

    private static IEnumerable<Wait> Twice()
    {
        var (january, may) = (new DateTime(2029, 1, 9), new DateTime(2029, 5, 30));
        var book = Make("CupBook");
        Same("QRST", Seeds(book, Pool(26, Letter), "JanuaryCup", january), "the January Cup, without the first 16");
        book = Make("CupBook", Saved(new { History = new[] { Small(2, 2029, "R", "Q", "R", "S", "T") } }));
        Same("UVWX", Seeds(book, Pool(26, Letter), "MayCup", may), "the May Cup, without those of January");

        // In a World Cup year also without the 32 that got into it: here the first 31 and C48. Nobody has points, so the order is by strength.
        var world = JsonNode.Parse(Saved(Locked(48)))!;
        world["End"] = 1;
        foreach (var team in world["Field"]!.AsArray()) if ((int)team!["Seed"]! is <= 31 or 48) team["Group"] = 0;
        book = Make("CupBook", new JsonObject { ["History"] = new JsonArray(world) }.ToJsonString());
        Same("C32 C33 C34 C35", Seeds(book, Pool(50, i => $"C{i + 1}"), "JanuaryCup", new DateTime(2028, 1, 11), " "), "the January Cup after a CSWC, also with one that lost in the qualifier");
        yield break;
    }

    private static IEnumerable<Wait> Paused()
    {
        var book = Start();
        Advance(book, January);
        Advance(book, OnDay(-2), true);
        AccessTools.Field(book.GetType(), "Paused").SetValue(book, true);
        Advance(book, new DateTime(2028, 1, 20), true);
        Same("Finished", Text(List(book, "History").Single(), "End"), "a CSWC that was off through its final");

        book = StartMasters();
        Advance(book, MastersFirst.AddDays(-2));
        Advance(book, MastersFirst.AddDays(-1));
        Advance(book, MastersFirst, true);
        AccessTools.Field(book.GetType(), "Paused").SetValue(book, true);
        Advance(book, MastersFirst.AddDays(5), true);
        Same("Finished", Text(List(book, "History")[0], "End"), "a Nations Masters that was off through its final");
        yield break;
    }
}
