using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using HarmonyLib;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

internal static class WorldCupTests
{
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };
    // Also for the tests of the pages.
    internal static readonly DateTime December = new(2027, 12, 1), January = new(2028, 1, 1);
    internal static Type Of(string name) => AccessTools.TypeByName("Quality." + name) ?? throw new TestFailed("Missing " + name);
    internal static object Make(string type, string json = "{}") => JsonSerializer.Deserialize(json, Of(type), Json)!;
    internal static string Saved(object value) => JsonSerializer.Serialize(value, Json);
    internal static object? Call(object target, string method, params object?[] args) =>
        AccessTools.Method(target.GetType(), method).Invoke(target, args);
    internal static object Field(object target, string name) => AccessTools.Field(target.GetType(), name).GetValue(target)!;
    internal static IList Rows(object target, string name) => (IList)Field(target, name);

    internal static void Register()
    {
        TestCommands.Register("cswc", "cswc countries|calendar|cup|state|accept|decline|pick <country>: inspect or test the Cup and its job offer.", Command);
        Tests.BuiltIn("world cup: selection, rivals and club limit", PlusTests.Mod, Squads);
        Tests.BuiltIn("world cup: personality on, off and on the day thread", PlusTests.Mod, () => BondTests.Run(Personality), opens: true);
        Tests.BuiltIn("world cup: tied group, pots and quarter-finals", PlusTests.Mod, Draw);
        Tests.BuiltIn("world cup: map training, reload and two-sided veto", PlusTests.Mod, TrainingLevels, fresh: true);
        Tests.BuiltIn("world cup: dates, job, cancellation and backup", PlusTests.Mod, Calendar, fresh: true);
        Tests.BuiltIn("world cup: all 31 matches, reload and unchanged game", PlusTests.Mod, Whole, fresh: true);
        Tests.BuiltIn("world cup: nothing changes a locked squad", PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(Locked), fresh: true);
        Tests.BuiltIn("world cup: an error that stays ends the Cup", PlusTests.Mod, Stuck, fresh: true);
        Tests.BuiltIn("world cup: the end is still told after a skip", PlusTests.Mod, Told, fresh: true);
        Tests.BuiltIn("world cup: the file and a newer one", PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(Files), fresh: true);
    }

    private static void Command(string[] args)
    {
        Check(GameEvents.IsCareerOpen, "Open a test career first.");
        var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
        switch (args.FirstOrDefault())
        {
            case "countries":
                foreach (var team in ((IList)Ask("CupSquads", "Countries", "", Choice("CupEvent", "WorldCup"), today.Year)!).Cast<object>().OrderByDescending(t => Read<double>(t, "Strength")))
                    TestCommands.Print($"{Field(team, "Country")} {Read<double>(team, "Strength"):0.00} " +
                        string.Join(" ", Rows(team, "Players").Cast<object>().Take(10).Select(p => $"{Field(p, "Rating"):0.00}/{Field(p, "Cut")}")));
                break;
            case "calendar":
                var taken = Ask("CupBook", "Taken", today.Year);
                TestCommands.Print($"Next {Ask("CupBook", "Next", today)}, club tournaments in {today.Year}: {(taken as ICollection)?.Count ?? 0}, first day of the Nations Masters: " +
                    (taken == null ? "no schedule" : Ask("CupBook", "FreeDays", today.Year, taken) is DateTime day ? $"{day:d MMMM}" : "no free days"));
                break;
            case "cup":
                foreach (var _ in Whole()) { }
                TestCommands.Print("31 series, replay matched and game checks passed.");
                break;
            case "state":
                var book = Ask("WorldCup", "get_Book");
                TestCommands.Print(book == null ? "Cup off" : $"{Rows(book, "History").Count} editions, current " +
                    (Field(book, "Current") is { } c ? $"{Field(c, "Year")} {Field(c, "Job")} offer {Field(c, "Offer")} coach {Field(c, "Coach")} goal {Field(c, "Goal")} {Rows(c, "Results").Count} results" : "none"));
                break;
            case "accept":
            case "decline":
                Check(Ask("WorldCup", "Answer", args[0] == "accept") is true, "No open job offer.");
                break;
            case "pick":
                Check(Ask("WorldCup", "Choose", string.Join(" ", args.Skip(1))) is true, "Enable cheats and pick a country in the provisional field before the draw.");
                break;
            default: TestCommands.Fail("Use cswc countries, calendar, cup, state, accept, decline or pick."); break;
        }
    }

    private static IEnumerable<Wait> Personality()
    {
        const string queries = "CupRelationships", mod = PlusTests.Mod;
        var ids = RivalTests.Ready(3);
        DuoTests.Friends(ids[0], ids[1]);
        RivalTests.Put(ids[0], ids[2], 14, level: -1);

        var people = DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot()
            .Where(p => !p.Retired).Select(p => p.Id).Distinct().ToArray();
        bool Wants(string id, int year) => Ask(queries, "WantsToPlay", id, year) is true;
        (bool Rival, string? Partner) Bonds() => (Ask(queries, "AreRivals", ids[0], ids[2]) is true, (string?)Ask(queries, "PartnerOf", ids[0]));
        var year = December.Year;
        var declines = people.Where(id => !Wants(id, year)).ToArray();
        Check(declines.Length > 0 && declines.Length < people.Length / 10, "few players decline");
        var who = declines[0];
        Check(Task.Run(() => Bonds() == (true, ids[1]) && !Wants(who, year)).GetAwaiter().GetResult(), "answers on another thread");
        Check(people.Any(id => Wants(id, year) != Wants(id, year + 1)), "the edition year counts");
        Check(Wants("unknown player", year), "no character");
        Ask("PersonCharacter", "Hide", who, true);
        Check(!Wants(who, year), "a hidden character still counts");

        Set(mod, "PersonRivals", false);
        Same((false, (string?)null), Bonds(), "with Rivalries off");
        Check(!Wants(who, year), "Rivalries does not change willingness");
        Set(mod, "PersonRivals", true);
        Set(mod, "QPPersonality", false);
        Same((false, (string?)null), Bonds(), "with Personality off");
        Check(people.All(id => Wants(id, year)), "everyone wants to play with Personality off");
        Set(mod, "QPPersonality", true);
        Check(!Wants(who, year), "the same answer after switching Personality back on");
        Ask("QualityPlus", "Answer", false);
        Same((false, (string?)null), Bonds(), "in a career that said no");
        Check(Wants(who, year), "the refusal rests in a career that said no");
        yield break;
    }

    private static IEnumerable<Wait> Squads()
    {
        Same("", (string)Ask("CupSquads", "Country", "Non representative")!, "no national side");
        Same("Kosovo", (string)Ask("CupSquads", "Country", "Kosovo")!, "Kosovo");
        Same(Ask("CupSquads", "Country", "UAE"), Ask("CupSquads", "Country", "United Arab Emirates"), "one spelling");
        var team = Make("CupTeam", Saved(new { Players = Enumerable.Range(0, 9).Select(n =>
            new { Id = n.ToString(), Rating = 20 - n, Club = n is >= 1 and <= 4 ? "club" : "", Cut = n == 8 ? 4 : 1 }) }));
        string Pick(string keep, Func<string, string, bool> rivals, Func<string, string?> mate)
        {
            Ask("CupSquads", "Select", team, keep, rivals, mate);
            return string.Concat(Rows(team, "Players").Cast<object>().Where(p => Field(p, "Cut").ToString() == "Selected").Select(p => Field(p, "Id")));
        }
        Same("01235", Pick("", (_, _) => false, _ => null), "at most three");
        bool Rivals(string a, string b) => a == "0" && b is "1" or "2" or "3" || b == "0" && a is "1" or "2" or "3";
        Same("12356", Pick("", Rivals, _ => null), "the best five can leave out the best player");
        Same("04567", Pick("0", Rivals, _ => null), "standoff");
        Same("", Pick("", (_, _) => true, _ => null), "no legal five");
        foreach (var p in Rows(team, "Players")) AccessTools.Field(p.GetType(), "Rating").SetValue(p, 10f);
        Same("01237", Pick("", (_, _) => false, id => id == "0" ? "7" : id == "7" ? "0" : null), "friends break a tie");
        yield break;
    }

    private static IEnumerable<Wait> Draw()
    {
        var book = Make("CupBook");
        var cup = Make("CupEdition", Saved(new
        {
            Year = 2028,
            Field = Enumerable.Range(0, 16).Select(i => new { Country = ((char)('A' + i)).ToString(), Group = i / 4, Seed = i + 1 }),
            Results = new[] { Game("B", "A", 11), Game("A", "C", 0), Game("A", "D", 0),
                Game("B", "C", 11), Game("D", "B", 0), Game("C", "D", 10) }
        }));
        static object Game(string winner, string loser, int rounds) =>
            new { Day = 2, One = winner, Two = loser, Winner = winner, Maps = new[] { new { A = 13, B = rounds } } };
        string Table() => string.Concat(((IList)Call(cup, "Table", 0)!).Cast<object>().Select(t => Field(t, "Country")));
        Same("BACD", Table(), "head to head beats round difference");
        var games = ((IEnumerable)Call(cup, "Games", 6)!).Cast<object>().Select(g =>
            $"{Field(Field(g, "Item1"), "Country")}{Field(Field(g, "Item2"), "Country")}");
        Same("BN IF EJ MA", string.Join(" ", games), "crossed quarters in bracket order");
        Rows(cup, "Results").Clear();
        Same("ABCD", Table(), "seed as last tie-break");
        var pool = Rows(cup, "Field");
        foreach (var team in pool)
            for (var i = 0; i < 5; i++) Rows(team, "Players").Add(Make("CupPlayer", Saved(new { Rating = 20 - (int)Field(team, "Seed") })));
        var worldCup = Choice("CupEvent", "WorldCup");
        static DateTime In(int year) => new(year, 1, 2);
        var seeds = (IList)Call(book, "Seeds", pool, worldCup, In(2028))!;
        Same("A", Field(seeds[0]!, "Country").ToString(), "first field by strength");
        Rows(book, "History").Add(Make("CupEdition", Saved(new { Year = 2028, End = 1, Field = new[] { new { Country = "P", Points = 200 } } })));
        seeds = (IList)Call(book, "Seeds", pool, worldCup, In(2030))!;
        Same("P", Field(seeds[0]!, "Country").ToString(), "second draw by points");
        Same("200 150 100 50 0", string.Join(" ", new[] { 2030, 2031, 2032, 2033, 2034 }.Select(y => Call(book, "Points", "P", In(y)))), "full for two years, then fading over four");
        Same(0, (int)Call(book, "Points", "P", In(2028))!, "a result before it was played");
        yield break;
    }

    // Use the live player pool, but a separate book, clock and club calendar. Never set GlobalValues.CurrentDate.
    internal static object Start()
    {
        var book = Make("CupBook");
        Call(book, "Open", GlobalValues.WorldSeed, December);
        Advance(book, December);
        return book;
    }

    internal static readonly DateTime November = new(2027, 11, 1), MastersFirst = new(2027, 11, 30);

    /// <summary>The same with the Nations Masters of 2027, from 30 November to 2 December in the made-up calendar.</summary>
    internal static object StartMasters(string schedule = "Playing", DateTime? from = null)
    {
        var book = Make("CupBook");
        SetMasters(book, true);
        Call(book, "Open", GlobalValues.WorldSeed, from ?? November);
        Advance(book, from ?? November, schedule: schedule);
        return book;
    }

    internal static void SetMasters(object book, bool on) => AccessTools.Field(book.GetType(), "Masters").SetValue(book, on);

    /// <param name="schedule">Playing: the club calendar of a usual year, free from 30 November to 3 December. Clash: never free. NoSchedule: no dates.</param>
    internal static void Advance(object book, DateTime date, bool leave = false, string schedule = "Playing")
    {
        Func<int, List<(DateTime, DateTime)>?> taken = year => schedule switch
        {
            "Clash" => new() { (new(year, 1, 1), new(year, 12, 31)) },
            "Playing" => new() { (new(year, 1, 11), new(year, 11, 29)), (new(year, 12, 4), new(year, 12, 26)) },
            _ => null
        };
        Call(book, "Advance", date, leave, taken, null);
    }

    private static IEnumerable<Wait> Calendar()
    {
        Same(2028, (int)Ask("CupBook", "Next", January)!, "before the deadline");
        Same(2030, (int)Ask("CupBook", "Next", January.AddDays(1))!, "switched on too late");
        foreach (var day in new[] { 8, 9 })
            Same(day == 8, (bool)Ask("CupBook", "Overlap", January.AddDays(1), January.AddDays(8), January.AddDays(day - 1), January.AddDays(day + 10))!, "registration at the boundary");
        var book = Start();
        var cup = Field(book, "Current");
        Same("Offered", Field(cup, "Job").ToString(), "December invitation");
        Check((bool)Call(cup, "Answer", false, December)!, "decline");
        Check(!(bool)Call(cup, "Answer", true, December)!, "a second reply");
        Check((bool)Call(cup, "Choose", Field(cup, "Offer"), December)!, "cheat choice");
        Advance(book, January);
        Advance(book, January.AddDays(1), schedule: "Clash");
        Advance(book, January.AddDays(2));
        Same(1, Rows(book, "History").Count, "a clash only once");
        Same("Clash", Field(cup, "End").ToString(), "deferred");
        Same("", Field(cup, "Coach").ToString(), "job over");
        Call(book, "Open", GlobalValues.WorldSeed, December);
        Same(0, Rows(book, "History").Count, "a backup before the Cup");
        Advance(book, January.AddDays(3));
        Check(Field(book, "Current") == null, "a late switch started the Cup");
        // Off on 2 January. Only the first of these was noted in the file.
        foreach (var (paused, last, back) in new[] { (true, 0, 1), (false, -5, 1), (false, -5, 3), (false, 0, 3) })
        {
            book = Start();
            Advance(book, January.AddDays(last));
            AccessTools.Field(book.GetType(), "Paused").SetValue(book, paused);
            Advance(book, January.AddDays(back));
            var what = $"seen on {January.AddDays(last):d MMMM}, back on {January.AddDays(back):d MMMM}, paused {paused}";
            Same(1, Rows(book, "History").Count, "editions, " + what);
            Same("Lapsed", Field(Rows(book, "History")[0]!, "End").ToString(), "the Cup, " + what);
            Same(0, Rows(Rows(book, "History")[0]!, "Field").Count, "squads, " + what);
        }
        var shortField = Make("CupEdition");
        Call(shortField, "Draw", Rows(shortField, "Field"), 123);
        Same("TooFew", Field(shortField, "End").ToString(), "too few countries");
        book = Drawn();
        Same("Expired", Field(Field(book, "Current"), "Job").ToString(), "unanswered offer");
        yield break;
    }

    /// <summary>On 2 January, with the squads locked.</summary>
    private static object Drawn()
    {
        var book = Start();
        Advance(book, January);
        Advance(book, January.AddDays(1));
        return book;
    }

    private static IEnumerable<Wait> TrainingLevels()
    {
        var pool = MapPractice.Pool.Distinct().ToArray();
        var map = pool.OrderByDescending(m => Math.Abs(MapPractice.LevelOf(m) - 50)).First();
        var expected = (float)((3 * MapPractice.LevelOf(map) + 100) / 5);
        Check(expected != 50f, "need a club map away from 50");
        var legacy = Make("CupTeam", Saved(new
        {
            Players = Enumerable.Range(0, 6).Select(i => new { Club = i is 3 or 4 ? "" : GlobalValues.TeamId, Cut = i == 5 ? 1 : 0 })
        }));
        Same(expected, (float)Call(legacy, "Level", map)!, "three club players, two free agents and a reserve in an old save");
        var restored = Make("CupTeam", Saved(legacy));
        foreach (var player in Rows(restored, "Players")) AccessTools.Field(player.GetType(), "Club").SetValue(player, "");
        Same(expected, (float)Call(restored, "Level", map)!, "the saved levels survive a change of club");

        var book = Drawn();
        var cup = Field(book, "Current");
        var teams = Rows(cup, "Field").Cast<object>().ToList();
        Dictionary<int, float> Levels(object team) => (Dictionary<int, float>)Field(team, "Training");
        Check(teams.All(t => Levels(t)?.Count == MapPractice.All.Count), "every squad has levels at the draw");
        // A save from before there were levels, with its squads locked.
        foreach (var team in teams) AccessTools.Field(team.GetType(), "Training").SetValue(team, null);
        Call(book, "Open", GlobalValues.WorldSeed, January.AddDays(1));
        Check(teams.All(t => Levels(t)?.Count == MapPractice.All.Count), "opening an old save didn't fix the levels of every squad");
        var us = teams[0];
        var them = teams[1];
        var plan = Make("CupEdition", Saved(new
        {
            Year = 2028, Coach = Field(us, "Country"), Pick = (int)pool[3], Ban = (int)pool[1], Ban2 = (int)pool[2]
        }));
        for (var i = 0; i < pool.Length; i++)
        {
            Levels(us)[(int)pool[i]] = 50;
            Levels(them)[(int)pool[i]] = 60 - i;
        }
        object Play(int day) => Ask("CupSeries", "Play", plan, day, us, them, 731)!;
        int Played(object result, int i) => (int)Field(Rows(result, "Maps")[i]!, "Map");
        var series = Play(6);
        Same((int)pool[3], Played(series, 0), "our pick");
        Same((int)pool[0], Played(series, 1), "their strongest map");
        // Move training from our first ban to their pick. Only the second map's chance should change.
        Levels(us)[(int)pool[1]] -= 8;
        Levels(us)[(int)pool[0]] += 8;
        Check((float)Field(Play(6), "Chance") > (float)Field(series, "Chance"), "training on the second map didn't help the series");
        Levels(us)[(int)pool[1]] = Levels(us)[(int)pool[0]] = 50;

        var opener = Play(2);
        var played = Played(opener, 0);
        Check(!pool.Skip(1).Take(2).Concat(pool.TakeLast(3)).Any(m => (int)m == played), "a map banned by either country survived");
        float Chance()
        {
            var next = Play(2);
            Same(played, Played(next, 0), "same veto and roll");
            return (float)Field(next, "Chance");
        }
        Levels(us)[played] += 8;
        var better = Chance();
        Check(better > (float)Field(opener, "Chance"), "our training didn't help");
        Levels(them)[played] += 8;
        Check(Chance() < better, "their training didn't help");
        yield break;
    }

    private static IEnumerable<Wait> Locked()
    {
        var team = Rows(Field(Drawn(), "Current"), "Field")[0]!;
        List<DataPlayer> Lineup() => (List<DataPlayer>)Ask("CupSquads", "Lineup", team)!;
        var five = Lineup();
        Same(5, five.Count, "players in the locked squad");
        var before = string.Join(", ", five.Select(p => p.Id));
        foreach (var player in five.Take(4)) player.TeamId = GlobalValues.TeamId;
        Same(before, string.Join(", ", Lineup().Select(p => p.Id)), "the squad with four at one club");
        five[0].PhysicalStatus.CurrentStatus = PhysicalStatusType.Injured;
        five[1].Retired = true;
        Same(before, string.Join(", ", Lineup().Select(p => p.Id)), "the squad after an injury and a retirement");
        yield break;
    }

    private static IEnumerable<Wait> Stuck()
    {
        // One country alone can't play a group, so every try fails.
        var book = Make("CupBook", Saved(new
        {
            AsOf = January.AddDays(6),
            Current = new { Year = 2028, Coach = "A", Job = 2, Field = new[] { new { Country = "A", Seed = 1 } } }
        }));
        var failed = false;
        try { Advance(book, January.AddDays(7), true); }
        catch (System.Reflection.TargetInvocationException) { failed = true; }
        Check(failed, "nothing failed, so this proves nothing");
        Check(Field(book, "Current") != null, "the Cup was given up on its last day");
        Advance(book, January.AddDays(8));
        Same(1, Errors.Take().Count, "errors logged"); // Also keeps this one from failing the test.
        Check(Field(book, "Current") == null, "the Cup still blocks the next one");
        Same("Lapsed", Field(Rows(book, "History")[0]!, "End").ToString(), "the Cup that can't be finished");
        Advance(book, new DateTime(2029, 12, 1));
        Same(2030, (int)Field(Field(book, "Current"), "Year"), "the next Cup");
        yield break;
    }

    private static IEnumerable<Wait> Told()
    {
        GamePages.Open("home");
        yield return BuiltInCommands.PageReady("home", 0.5f, "squad");
        yield return Wait.Until(() => Messages.Count == 0, "older messages to go away", 20f);
        var next = (int)Ask("CupBook", "Next", new DateTime(GlobalValues.CurrentDate.Ticks).Date)!;
        var skipping = AccessTools.Field(typeof(Skips), "_skipping");
        var notes = (List<JournalEntry>)AccessTools.Field(typeof(Skips), "Entries").GetValue(null)!;
        var before = notes.Count;
        try
        {
            skipping.SetValue(null, true);
            Ask("WorldCup", "Report", Make("CupEdition", Saved(new { Year = 2028, End = 1, Champion = "Sweden" })));
            Ask("WorldCup", "Report", Make("CupEdition", Saved(new { Year = 2020, End = 5 }))); // An old one that lapses years later.
        }
        finally { skipping.SetValue(null, false); }
        Same(before + 2, notes.Count, "lines for the report of the skip");
        Check(notes[before].Text.Contains("won the 2028 World Cup"), $"the winner isn't in the report: {notes[before].Text}");
        Check(notes[before + 1].Text.Contains($"The next one is in {next}."), $"the wrong next Cup: {notes[before + 1].Text}");

        yield return Wait.Pause(1f);
        Same(2, Messages.Count, "messages about the end of a Cup");
        Check(GamePages.Open("squad"), "couldn't open Squad");
        yield return Wait.Pause(0.3f);
        Same(2, Messages.Count, "messages after the player moved on");
        GamePages.Open("home");
        yield return Wait.Until(() => Messages.Count == 0, "the messages to go away", 20f);
    }

    private static IEnumerable<Wait> Files()
    {
        PlusAnswer.Yes();
        Set(PlusTests.Mod, "QualityPlus", true);
        Set(PlusTests.Mod, "QPWorldCup", true);
        var file = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(PlusTests.PathHere)!, PlusTests.Plus + ".worldcup.json");
        var slot = SlotController.CurrentSlot;
        Rows(Ask("WorldCup", "get_Book")!, "History").Add(Make("CupEdition", Saved(new { Year = 2024, End = 1, Champion = "Sweden" })));
        BuiltInCommands.SaveNow();
        Same(1, JsonDocument.Parse(System.IO.File.ReadAllText(file)).RootElement.GetProperty("Format").GetInt32(), "the format in the file");
        foreach (var wait in BuiltInCommands.Load(slot)) yield return wait;
        Same("Sweden", Field(Rows(Ask("WorldCup", "get_Book")!, "History")[0]!, "Champion").ToString(), "the champion after loading");

        // The game's slot and the independent copy made it to disk, but the main book did not.
        var stale = Saved(new { Format = 1, World = GlobalValues.WorldSeed });
        foreach (var wait in BuiltInCommands.Load(slot, () => System.IO.File.WriteAllText(file, stale))) yield return wait;
        Same("Sweden", Field(Rows(Ask("WorldCup", "get_Book")!, "History")[0]!, "Champion").ToString(), "the champion from the recovery copy");

        const string newer = "{ \"World\": \"unknown shape\", \"History\": 5, \"Format\": 2 }";
        foreach (var wait in BuiltInCommands.Load(slot, () => System.IO.File.WriteAllText(file, newer))) yield return wait;
        Check(Ask("WorldCup", "get_Book") == null, "a newer file is in use");
        BuiltInCommands.SaveNow();
        Same(newer, System.IO.File.ReadAllText(file), "a newer file after a save");
        Check(!System.IO.File.Exists(file + ".unreadable"), "a newer file was treated as damaged");
    }

    private static IEnumerable<Wait> Whole()
    {
        var before = WorldCupSnapshot.Take();
        var control = MyRandom.OpenScope(917, 1);
        (int Roll, string Id) expected;
        try { expected = (MyRandom.Range(0, 1000000), MyRandom.NewId()); }
        finally { control.Dispose(); }
        var outer = MyRandom.OpenScope(917, 1);
        try
        {
            PlayAndReload();
            Same(expected, (MyRandom.Range(0, 1000000), MyRandom.NewId()), "game roll and id streams");
        }
        finally { outer.Dispose(); }
        WorldCupSnapshot.CheckAgainst(before);
        yield break;
    }

    private static void PlayAndReload()
    {
        var book = Start();
        var cup = Field(book, "Current");
        Check((bool)Call(cup, "Answer", true, December)!, "accept");
        Advance(book, January);
        Advance(book, January.AddDays(1));
        Check((bool)Call(cup, "OurDay", 2)!, "our first match");
        Same(0, Rows(cup, "Results").Count, "waiting for Continue");
        Advance(book, January.AddDays(1), true);
        Same(8, Rows(cup, "Results").Count, "opening day");
        Advance(book, January.AddDays(4));
        Same(24, Rows(cup, "Results").Count, "rest day");
        foreach (var map in Rows(cup, "Results").Cast<object>().SelectMany(m => Rows(m, "Maps").Cast<object>()))
            Same(10, Rows(map, "Players").Count, "figures for both fives");
        var restored = Make("CupBook", Saved(book));
        for (var day = 6; day <= 8; day++) Advance(book, January.AddDays(day - 1), true);
        Advance(restored, January.AddDays(7), true);
        Advance(restored, January.AddDays(7), true);
        Same(Saved(book), Saved(restored), "catch-up from a saved draw, including all figures");
        Same(1, Rows(book, "History").Count, "one history entry");
        Same("Finished", Field(cup, "End").ToString(), "played to the end");
        var teams = Rows(cup, "Field").Cast<object>().ToList();
        Same(16, teams.Count, "field");
        foreach (var group in teams.GroupBy(t => Field(t, "Group")))
            Same("0123", string.Concat(group.Select(t => ((int)Field(t, "Seed") - 1) / 4)), "one of each pot");
        var matches = Rows(cup, "Results").Cast<object>().ToList();
        Same(31, matches.Count, "series");
        Same(24, matches.Take(24).Select(m => string.Join("/", new[] { Field(m, "One"), Field(m, "Two") }.OrderBy(x => x))).Distinct().Count(), "different group games");
        foreach (var match in matches)
        {
            var maps = Rows(match, "Maps");
            Check((int)Field(match, "Day") <= 4 ? maps.Count == 1 : maps.Count is 2 or 3, "wrong series length");
        }
        var champion = Field(cup, "Champion");

        // What stays in the file for good. The figures of each player have to add up to all the maps.
        Same(0, Rows(cup, "Provisional").Count, "provisional squads kept");
        foreach (var team in teams) Same(5, Rows(team, "Players").Count, $"players kept for {Field(team, "Country")}");
        Check(teams.All(t => Field(t, "Training") == null), "map levels kept");
        var played = matches.SelectMany(m => Rows(m, "Maps").Cast<object>()).ToList();
        Same(0, played.Sum(m => Rows(m, "Players").Count), "figures kept for single maps");
        var figures = Rows(cup, "Players").Cast<object>().ToList();
        Same(played.Count * 10, figures.Sum(p => (int)Field(p, "Maps")), "maps of all players");
        Same(played.Sum(m => (int)Field(m, "A") + (int)Field(m, "B")) * 10, figures.Sum(p => (int)Field(p, "Rounds")), "rounds of all players");
        Same(Field(cup, "Mvp"), figures.Where(p => Field(p, "Country").Equals(champion)).OrderByDescending(p => (double)Field(p, "Rating"))
            .ThenBy(p => (string)Field(p, "Id"), StringComparer.Ordinal).Select(p => Field(p, "Id")).First(), "the MVP by the figures kept");
        Check(Saved(cup).Length < 100_000, $"a finished Cup takes {Saved(cup).Length} characters in the file");
        Same(champion, Field(matches.Last(), "Winner"), "champion");
        Check((int)Call(book, "Points", champion, new DateTime(2030, 1, 2))! >= 200, "points for next draw");
        var next = Make("CupEdition", Saved(new { Provisional = teams }));
        Call(next, "Invite", Field(cup, "Coach"), 1, cup);
        Same((bool)Field(cup, "Met"), Field(cup, "Coach").Equals(Field(next, "Offer")), "asked again only after meeting the target");
    }
}
