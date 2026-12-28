using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;
using static QualityLib.TestTools.TrainingTabsTests;

namespace QualityLib.TestTools;

/// <summary>Clicks on the tab Maps of Quality's Training page, and looks at what the game practises, picks and bans afterwards.</summary>
internal static class TrainingMapsTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Test("every map is there", EveryMap);
        Test("ticks and rules change the practice", TicksAndRules);
        Test("without Auto", WithoutAuto);
        Test("pick and ban", PickAndBan);
        Test("a ban doesn't lose the selection", BanKeepsSelection);
        Test("a selection of banned maps comes back", BannedAlone);
        Test("another tick keeps a banned map selected", BannedAndAnother);
        Test("a rule chosen while only banned maps are selected stays", BannedAndOwnRule);
        Test("the numbers come true", NumbersComeTrue);
        Test("both Auto boxes agree", BothAutos);
        Test("no coach, no analyst and too few players", NobodyThere);
        Test("levels at both ends, without picks and bans", BothEnds);
        Test("no page while a career closes", CareerCloses);
        Test("quick, and nothing is left behind", Quick);

        static void Test(string name, Func<IEnumerable<Wait>> run) => Tests.BuiltIn($"training maps: {name}", Mod, run, fresh: true);
    }

    private static DataTeam Team => GlobalValues.DataTeam;
    private static RectTransform Row(MapType map) => Part($"MapRow {map}");
    private static string Cell(MapType map, int column) => TextOf(Part($"Cell {column}", Row(map)));
    private static Toggle AutoBox(string part) => Part("Maps Auto", Part(part)).GetComponentInChildren<Toggle>();
    private static int Whole(string text) => int.Parse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

    private static IEnumerable<Wait> OpenMaps()
    {
        foreach (var wait in OpenPage()) yield return wait;
        foreach (var wait in Tab("Maps")) yield return wait;
    }

    private static IEnumerable<Wait> Click(MapType map)
    {
        Row(map).GetComponent<Button>().onClick.Invoke();
        yield return Wait.Pause(0.2f);
    }

    private static IEnumerable<Wait> Rule(int rule)
    {
        var list = Part("MapsTitle").GetComponentInChildren<TMP_Dropdown>();
        SkipIf(list == null, "the list of rules is a drawn one, which this test can't choose from");
        list!.value = rule;
        yield return Wait.Pause(0.2f);
    }

    /// <summary>What the game practises on the next day, after the automatic had its turn.</summary>
    private static string NextDay()
    {
        RunAuto();
        return Names(Practise());
    }

    private static IEnumerable<Wait> EveryMap()
    {
        var pool = PrepareMaps(i => 40 + i * 5);
        foreach (var wait in OpenMaps()) yield return wait;
        foreach (var map in MapPractice.All)
        {
            Same(1, Parts($"MapRow {map}").Length, $"rows of {map}");
            Same($"{map}".ToUpperInvariant(), TextOf(Part("MapName", Row(map))), "the name on the picture");
            Same(MapPractice.IsInPool(map) ? 1 : 0, Parts($"Dot {map}").Length, $"marks of {map} on the scale");
            if (!MapPractice.IsInPool(map)) Same("not played", Cell(map, 7), $"what {map} is worth in a match, outside the pool");
        }
        float Height(MapType map) => Row(map).position.y;
        for (var i = 1; i < pool.Count; i++) Check(Height(pool[i]) > Height(pool[i - 1]), $"{pool[i]} is higher than {pool[i - 1]}, and its row isn't");
        foreach (var other in MapPractice.All.Except(pool)) Check(Height(other) < Height(pool[0]), $"{other} isn't below the pool");

        foreach (var map in new[] { pool[0], pool[^1] })
        {
            foreach (var wait in Click(map)) yield return wait;
            Check(TextOf(Part("MapsChosen")).Contains($"{map} | level"), $"a click on {map} doesn't show it at the right");
            Check(TextOf(Part("MapsCompare")).Contains($"{map}".ToUpperInvariant()), $"the comparison isn't about {map}");
        }
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> TicksAndRules()
    {
        var pool = PrepareMaps(i => 40 + i * 5);
        // The game is choosing by itself, so the page starts with Auto and Lowest maps.
        foreach (var wait in OpenMaps()) yield return wait;
        Check(AutoBox("MapsTitle").isOn, "Auto isn't ticked while the game chooses");
        Same(3, pool.Count(m => TextOf(Part("Cells", Row(m))).Contains("today")), "maps that say today");

        // Another tick makes a selection of four, and the three lowest have their turn.
        foreach (var wait in Tick(Row(pool[^1]))) yield return wait;
        Same("waits", TextOf(Part("State", Row(pool[^1]))), "what the fourth map says");
        Same(Names(pool.Take(3)), NextDay(), "the maps practised with four ticks");
        foreach (var wait in Tick(Row(pool[0]))) yield return wait;
        Same(Names(new[] { pool[1], pool[2], pool[^1] }), NextDay(), "the maps practised after the lowest was unticked");

        foreach (var wait in Rule(2)) yield return wait; // Lowest maps.
        Same(Names(pool.OrderBy(MapPractice.LevelOf).Take(3)), NextDay(), "the maps practised with Lowest maps");
        MapPractice.TogglePick(pool[^2]);
        foreach (var wait in OpenMaps()) yield return wait;
        foreach (var wait in Rule(1)) yield return wait; // For my picks.
        var expected = pool.Where(m => m != pool[^2]).OrderBy(MapPractice.LevelOf).Take(2).Append(pool[^2]).ToList();
        Same(MapPractice.LevelOf(pool[^2]) - MapPractice.Average < MapPractice.MostAbove, true, "whether the pick is close enough to the average for this test");
        Same(Names(expected), NextDay(), "the maps practised with For my picks");
        foreach (var wait in Rule(0)) yield return wait; // Selected maps.
        Same(Names(new[] { pool[1], pool[2], pool[^1] }), NextDay(), "the maps practised after going back to the selection");
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> WithoutAuto()
    {
        var pool = PrepareMaps(i => 40 + i * 5);
        foreach (var wait in OpenMaps()) yield return wait;
        foreach (var wait in Tick(Part("Maps Auto", Part("MapsTitle")))) yield return wait;
        Same(Names(pool.Take(3)), NextDay(), "the maps practised after Auto was switched off");
        foreach (var wait in Tick(Row(pool[^1]))) yield return wait;
        var practised = Practise();
        Same(3, practised.Count, "maps practised after a fourth tick");
        Check(practised.Contains(pool[^1]), "the map that was ticked last isn't practised");
        // Nothing else than the maps in the game may look ticked.
        foreach (var map in pool) Same(practised.Contains(map), Row(map).GetComponentInChildren<Toggle>().isOn, $"whether {map} is ticked");
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> PickAndBan()
    {
        var pool = PrepareMaps(i => 40 + i * 5);
        var map = pool[0]; // The lowest, so the game would practise it.
        foreach (var wait in OpenMaps()) yield return wait;
        foreach (var wait in Click(map)) yield return wait;
        foreach (var wait in Press(Part("MapPick"))) yield return wait;
        Check(MapTrainingEngine.IsPermaPicked(Team, map), "PICK didn't make it a pick in the game");
        Check(TextOf(Part("MapsChoices")).Contains($"{map}"), "the pick isn't in the list of picks and bans");

        foreach (var wait in Press(Part("MapBan"))) yield return wait;
        Check(MapTrainingEngine.IsPermaBanned(Team, map), "BAN didn't make it a ban in the game");
        Same(0, Row(map).GetComponentsInChildren<Toggle>().Length, "tick boxes of a banned map");
        Same("-", Cell(map, 6), "the level of a banned map with practice");
        Same(Names(pool.Skip(1).Take(3)), NextDay(), "the maps practised with the lowest one banned");

        foreach (var wait in Press(Part("MapBan"))) yield return wait;
        Check(!MapTrainingEngine.IsPermaBanned(Team, map), "a second click on BAN didn't take it back");
        Same(1, Row(map).GetComponentsInChildren<Toggle>().Length, "tick boxes after the ban was taken back");

        var outside = MapPractice.All.FirstOrDefault(m => !pool.Contains(m), map);
        if (outside != map)
        {
            foreach (var wait in Click(outside)) yield return wait;
            Same(0, Parts("MapPick").Length + Parts("MapBan").Length, "buttons for a map outside the pool");
        }
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> BanKeepsSelection()
    {
        var pool = PrepareMaps(i => 40 + i * 5);
        var three = pool.Take(3).ToList();
        bool Ticked(MapType map) => Row(map).GetComponentsInChildren<Toggle>().Any(t => t.isOn);
        foreach (var wait in OpenMaps()) yield return wait;
        // A fourth tick and back makes the game's three the selection.
        foreach (var wait in Tick(Row(pool[3]))) yield return wait;
        foreach (var wait in Tick(Row(pool[3]))) yield return wait;

        MapPractice.ToggleBan(pool[0]);
        foreach (var wait in OpenMaps()) yield return wait;
        foreach (var wait in Tick(Row(pool[^1]))) yield return wait;
        Check(!Ticked(pool[0]), "a banned map is shown as ticked");
        Same(Names(new[] { pool[1], pool[2], pool[^1] }), NextDay(), "the maps practised with one of the selection banned");
        MapPractice.ToggleBan(pool[0]);
        foreach (var wait in OpenMaps()) yield return wait;
        Same(Names(three.Append(pool[^1])), Names(MapPractice.All.Where(Ticked)), "the ticked maps after the ban ended");

        // Every selected map banned, and the rule chosen again. Three bans are all there are.
        foreach (var wait in Tick(Row(pool[^1]))) yield return wait;
        foreach (var map in three) MapPractice.ToggleBan(map);
        foreach (var wait in OpenMaps()) yield return wait;
        foreach (var wait in Rule(2)) yield return wait; // Lowest maps.
        NextDay();
        foreach (var wait in Rule(0)) yield return wait; // Selected maps.
        Check(!three.Any(Ticked), "a banned map is shown as ticked after the rule was chosen again");
        foreach (var map in three) MapPractice.ToggleBan(map);
        foreach (var wait in OpenMaps()) yield return wait;
        foreach (var map in three) Check(Ticked(map), $"{map} was lost from the selection while it was banned");
        GamePages.Open("home");
    }

    private static bool IsTicked(MapType map) => Row(map).GetComponentsInChildren<Toggle>().Any(t => t.isOn);

    private static IEnumerable<Wait> Ban(MapType map)
    {
        foreach (var wait in Click(map)) yield return wait;
        foreach (var wait in Press(Part("MapBan"))) yield return wait;
    }

    private static void Shows(string rule, string when) => Check(TextOf(Part("MapsTitle")).Contains(rule), $"the page doesn't show {rule} {when}");

    /// <summary>Selects the two lowest, bans the first and unticks the second, so that only a banned map is left.</summary>
    private static IEnumerable<Wait> OnlyBannedLeft(List<MapType> pool)
    {
        foreach (var wait in OpenMaps()) yield return wait;
        foreach (var wait in Tick(Row(pool[2]))) yield return wait; // The game starts with its three lowest.
        Same(Names(pool.Take(2)), NextDay(), "the maps practised with two selected");
        foreach (var wait in Ban(pool[0])) yield return wait;
        Same(Names(pool.Skip(1).Take(1)), NextDay(), "the maps practised with one of the two banned");
        foreach (var wait in Tick(Row(pool[1]))) yield return wait;
        Shows("Lowest maps", "with only a banned map selected");
    }

    private static IEnumerable<Wait> BannedAlone()
    {
        var pool = PrepareMaps(i => 40 + i * 10); // Far enough apart to stay in this order.
        foreach (var wait in OnlyBannedLeft(pool)) yield return wait;
        Same(Names(pool.Skip(1).Take(3)), NextDay(), "the maps practised with only a banned map selected");
        Team.MapTraining[pool[1]] = 95;
        Same(Names(pool.Skip(2).Take(3)), NextDay(), "the maps practised once another map is among the lowest");

        SwapNotes(copy: true); // As a save and a load do with them.
        foreach (var wait in OpenMaps()) yield return wait;
        Shows("Lowest maps", "after the notes were saved and read again");
        foreach (var wait in Ban(pool[0])) yield return wait; // Takes it back.
        Shows("Selected maps", "after the ban ended");
        Same($"{pool[0]}", Names(MapPractice.All.Where(IsTicked)), "the ticked maps after the ban ended");
        Same($"{pool[0]}", NextDay(), "the maps practised after the ban ended");

        // Without any selected map there is nothing to come back.
        foreach (var wait in Tick(Row(pool[0]))) yield return wait;
        Shows("Lowest maps", "without a selected map");
        foreach (var wait in Ban(pool[0])) yield return wait;
        NextDay();
        foreach (var wait in Ban(pool[0])) yield return wait;
        Shows("Lowest maps", "without a selected map, after a ban came and went");
        Same(Names(pool.OrderBy(MapPractice.LevelOf).Take(3)), NextDay(), "the maps practised without a selected map");
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> BannedAndAnother()
    {
        var pool = PrepareMaps(i => 40 + i * 10);
        foreach (var wait in OnlyBannedLeft(pool)) yield return wait;
        foreach (var wait in Tick(Row(pool[^1]))) yield return wait;
        Shows("Selected maps", "after another map was ticked");
        Same(Names(pool.Skip(1).Take(3)), NextDay(), "the maps practised after another map was ticked");
        foreach (var wait in Ban(pool[0])) yield return wait;
        Same(Names(pool.Take(4).Append(pool[^1])), Names(MapPractice.All.Where(IsTicked)), "the ticked maps after the ban ended");
        GamePages.Open("home");
    }

    /// <summary>Also a career from 0.20.1, which saved Lowest maps where only a banned map was left.</summary>
    private static IEnumerable<Wait> BannedAndOwnRule()
    {
        var pool = PrepareMaps(i => 40 + i * 10);
        foreach (var wait in OnlyBannedLeft(pool)) yield return wait;
        foreach (var wait in Rule(1)) yield return wait; // For my picks.
        foreach (var wait in Ban(pool[0])) yield return wait;
        Shows("For my picks", "after the player chose it and the ban ended");
        foreach (var wait in Ban(pool[0])) yield return wait;
        foreach (var wait in Rule(2)) yield return wait; // Lowest maps.
        foreach (var wait in Ban(pool[0])) yield return wait;
        Shows("Lowest maps", "after the player chose it and the ban ended");
        Same(Names(pool.OrderBy(MapPractice.LevelOf).Take(3)), NextDay(), "the maps practised after the player chose Lowest maps");
        foreach (var wait in Rule(0)) yield return wait; // Selected maps.
        Same($"{pool[0]}", Names(MapPractice.All.Where(IsTicked)), "the ticked maps after going back to the selection");
        GamePages.Open("home");
    }

    /// <summary>What the page says about a week,a month and the last month, against the levels after the game has practised that long.</summary>
    private static IEnumerable<Wait> NumbersComeTrue()
    {
        const int month = 30;
        var pool = PrepareMaps(i => 30 + i * 9);
        (Team.MapTrainingMonthAgo, Team.MapTrainingMonthCounter) = (null, 0);
        MapTrainingEngine.InitializeMapTraining(Team); // The game's first note, with the levels of today. Otherwise it comes with the next day.
        Set(Mod, "Training:MapsAuto", false);
        MapPractice.Choose(pool.Take(1));
        foreach (var wait in OpenMaps()) yield return wait;
        foreach (var map in pool) Same("0", Cell(map, 4), $"the last month of {map} on the day of the first note");
        var before = pool.ToDictionary(m => m, MapPractice.LevelOf);
        var expected = pool.ToDictionary(m => m, m => Whole(Cell(m, m == pool[0] ? 6 : 5)));
        // The gain is what a practised map gets more than one that is left alone.
        var gain = double.Parse(TextOf(Part("Gain 3")).Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture);
        var loss = MapPractice.LossAt(before[pool[0]]);

        // On the 30th day the game makes a new note, so the last month is looked at the day before.
        for (var day = 0; day < month - 1; day++)
        {
            MapTrainingEngine.Instance.NextDay();
            if (day == 0) Check(Math.Abs(MapPractice.LevelOf(pool[0]) - before[pool[0]] + loss - gain) < 0.006, $"the first day of practice brought {MapPractice.LevelOf(pool[0]) - before[pool[0]] + loss:0.000} before the loss, and the page says {gain:0.00}");
        }
        foreach (var wait in OpenMaps()) yield return wait;
        foreach (var map in pool)
        {
            var change = MapPractice.LevelOf(map) - before[map];
            Check(Math.Abs(change - Whole(Cell(map, 4))) <= 0.51, $"{map} changed by {change:+0.00;-0.00}, and the page says {Cell(map, 4)}");
        }

        MapTrainingEngine.Instance.NextDay();
        foreach (var map in pool) Check(Math.Abs(MapPractice.LevelOf(map) - expected[map]) <= 0.51, $"{map} is at {MapPractice.LevelOf(map):0.00} after {month} days, and the page said {expected[map]}");
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> BothAutos()
    {
        var pool = PrepareMaps(i => 30 + i * 9); // Far enough apart for the same three to be the lowest after a day.
        Set(Mod, "Training:MapsAuto", false);
        Set(Mod, "Training:MapsRule", "Lowest");
        MapPractice.Choose(pool.TakeLast(2));
        foreach (var wait in OpenMaps()) yield return wait;
        Check(!AutoBox("MapsTitle").isOn, "Auto is ticked although the maps were chosen by hand");
        foreach (var wait in Tick(Part("Maps Auto", Part("MapsTitle")))) yield return wait;

        foreach (var wait in Tab("Overview")) yield return wait;
        Check(AutoBox("TrainingMaps").isOn, "Auto is ticked on Maps, but not above the maps on Overview");
        Check(Part("Auto Maps", Part("TrainingAuto")).GetComponentInChildren<Toggle>().isOn, "Auto is ticked on Maps, but not under Automatic training");
        Same(Names(pool.Take(3)), NextDay(), "the maps practised after Auto was ticked on Maps");
        foreach (var wait in Tick(Part("Maps Auto", Part("TrainingMaps")))) yield return wait;

        foreach (var wait in Tab("Maps")) yield return wait;
        Check(!AutoBox("MapsTitle").isOn, "Auto was unticked on Overview, and is still ticked on Maps");
        foreach (var map in pool) Team.MapTraining[map] = pool.IndexOf(map) < 3 ? 80 : 40;
        Same(Names(pool.Take(3)), NextDay(), "the maps practised after Auto was unticked on Overview, although others are lower now");
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> NobodyThere()
    {
        var pool = PrepareMaps(i => 40 + i * 2);
        MapPractice.TogglePick(pool[^1]); // The game itself wouldn't practise it, as it is the highest. For my picks would.
        Check(MapPractice.LevelOf(pool[^1]) - MapPractice.Average < MapPractice.MostAbove, "the pick would rest, so this proves nothing");
        foreach (var (role, at) in new[] { (StaffRole.Coach, 1), (StaffRole.Analyst, 2) })
        {
            for (var tries = 0; tries < 5 && DataStaffs.GetMyStaffByRole(role) is { } person; tries++) Team.RemoveUser(person);
            Check(DataStaffs.GetMyStaffByRole(role) == null, $"the {role} couldn't be let go");
            foreach (var wait in OpenMaps()) yield return wait;
            Same("-", TextOf(Part($"Gain {at}")), $"what practice gets without a {role}");
            Check(TextOf(Part("MapsGain")).Contains($"{role} | nobody"), $"the page doesn't say that there is no {role}");
        }
        Same(TextOf(Part("Gain 0")), TextOf(Part("Gain 3")), "the gain of a day without coach and analyst");

        foreach (var player in Team.GetAllPlayers().Snapshot().Skip(4).ToList()) Team.RemoveUser(player);
        Same(4, Team.GetAllPlayers().Count, "players left at the club");
        var before = Names(MapPractice.Practised);
        foreach (var wait in OpenMaps()) yield return wait;
        foreach (var map in MapPractice.All)
            Check(Row(map).GetComponentsInChildren<Toggle>().All(t => !t.interactable), $"{map} can be ticked with four players");
        Check(!AutoBox("MapsTitle").interactable, "Auto can be ticked with four players");
        Check(TextOf(Part("MapsAuto")).Contains("five players"), "the page doesn't say why nothing can be ticked");
        foreach (var wait in Click(MapPractice.Pool[0])) yield return wait;
        Same(0, Part("MapPick").GetComponentsInChildren<Button>().Length, "clicks on PICK with four players");
        Set(Mod, "Training:MapsRule", "MyPicks");
        Set(Mod, "Training:MapsAuto", true); // Nobody has touched the maps in this career, so this counts.
        RunAuto();
        Same(before, Names(MapPractice.Practised), "the maps with four players");
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> BothEnds()
    {
        var pool = PrepareMaps(i => i == 0 ? 0 : i == 1 ? 100 : 50);
        Team.FirstPickMap = "";
        foreach (var wait in OpenMaps()) yield return wait;
        Same("0", TextOf(Part("Level", Row(pool[0]))), "the level of a map at 0");
        Same("100", TextOf(Part("Level", Row(pool[1]))), "the level of a map at 100");
        Same("0", Cell(pool[0], 5), "a map at 0 after a month without practice");
        Check(TextOf(Part("MapsChoices")).Contains("None yet"), "without picks and bans the page doesn't say so");
        foreach (var map in pool.Take(2)) foreach (var wait in Click(map)) yield return wait;

        // Everything it draws has to be on the page, whatever the levels are.
        foreach (var level in new[] { 0f, 100f, 50f })
        {
            foreach (var map in MapPractice.All) Team.MapTraining[map] = level;
            foreach (var wait in OpenMaps()) yield return wait;
            Same(pool.Count, pool.Sum(m => Parts($"Dot {m}").Length), $"marks on the scale with every map at {level}");
        }

        // The whole of both lists, with one more than fits.
        foreach (var map in pool.Take(3)) MapPractice.TogglePick(map);
        foreach (var map in pool.Skip(3).Take(4)) MapPractice.ToggleBan(map);
        foreach (var wait in OpenMaps()) yield return wait;
        var text = TextOf(Part("MapsChoices"));
        foreach (var map in pool.Where(m => MapTrainingEngine.IsPermaPicked(Team, m) || MapTrainingEngine.IsPermaBanned(Team, m))) Check(text.Contains($"{map}"), $"{map} isn't in the list of picks and bans");
        GamePages.Open("home");
    }

    /// <summary>The club goes before its pages do. Drawing one then logs an error, which fails the test.</summary>
    private static IEnumerable<Wait> CareerCloses()
    {
        foreach (var name in new[] { "Overview", "Players", "Maps" })
        {
            foreach (var wait in OpenPage()) yield return wait;
            foreach (var wait in Tab(name)) yield return wait;
            var club = Team;
            try
            {
                GlobalValues.DataTeam = null!;
                GameParts.Refresh(GamePart.Training);
                GameParts.Tick(); // Draws the open page at once, if it does.
            }
            finally { GlobalValues.DataTeam = club; }
            yield return Wait.Pause(0.3f);
            Same(1, Parts($"Training {name}").Length, $"{name} on the page once the club is back");
        }
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> Quick()
    {
        const int most = 250;
        var pool = PrepareMaps(i => 40 + i * 5);
        foreach (var wait in OpenMaps()) yield return wait;
        GameParts.Refresh(GamePart.Training);
        var watch = Stopwatch.StartNew();
        GameParts.Tick(); // Draws the open page at once.
        var drawn = watch.ElapsedMilliseconds;
        Check(drawn < most, $"Maps takes {drawn} ms to draw");
        yield return Wait.Pause(0.2f);

        // A tick leaves the rows alone that look the same.
        foreach (var wait in Tick(Row(pool[^1]))) yield return wait;
        var (kept, before) = (Part("Cells", Row(pool[^2])), Things());
        var box = Row(pool[^1]).GetComponentInChildren<Toggle>();
        watch.Restart();
        box.isOn = false;
        var ticked = watch.ElapsedMilliseconds;
        Check(ticked < most, $"a tick takes {ticked} ms");
        yield return Wait.Pause(0.2f);
        Check(kept != null && Part("Cells", Row(pool[^2])) == kept, "a tick draws the row of another map again");
        foreach (var wait in Tick(Row(pool[^1]))) yield return wait;
        for (var i = 0; i < 10; i++)
            foreach (var wait in Tick(Row(pool[^1]))) yield return wait;
        Same(before, Things(), "parts on the page after ten ticks");

        for (var i = 0; i < 10; i++) foreach (var wait in OpenMaps()) yield return wait;
        Same(before, Things(), "parts on the page after opening it ten times");
        TestCommands.Print($"Maps {drawn} ms, a tick {ticked} ms");
        GamePages.Open("home");

        static (int Parts, int Bodies) Things() => (Page!.GetComponentsInChildren<RectTransform>(true).Length, Resources.FindObjectsOfTypeAll<RectTransform>().Count(r => r.name == "Training Maps"));
    }
}
