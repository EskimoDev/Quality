using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using static QualityLib.TestTools.CupScreens;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;
using static QualityLib.TestTools.WorldCupTests;

namespace QualityLib.TestTools;

/// <summary>National squads of five starters and up to two substitutes, what the coach can change, and who plays.</summary>
internal static class CupSquadTests
{
    internal static void Register()
    {
        Tests.BuiltIn("national squad: five starters and two substitutes", PlusTests.Mod, Seven);
        Tests.BuiltIn("national squad: the coach changes a place", PlusTests.Mod, Places);
        Tests.BuiltIn("national squad: a place that stays empty", PlusTests.Mod, Empty);
        Tests.BuiltIn("national squad: only a lost place is filled", PlusTests.Mod, Lost);
        Tests.BuiltIn("national squad: why someone can't have a place", PlusTests.Mod, Obstacles);
        Tests.BuiltIn("national squad: a change is told once, and the choice is locked", PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(Told), fresh: true);
        Add("starter and substitute swap after the lock", Swap);
        Add("a substitute plays for an injured starter", Injured);
        Add("a missing starter takes priority over an injury", Missing);
        Add("walkovers go by seed when both sides are short", Walkovers);
        Add("a substitute has the title", Title);

        static void Add(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("national squad: " + name, PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(() => Staged(run)), fresh: true);
    }

    private static IEnumerable<Wait> Staged(Func<IEnumerable<Wait>> run)
    {
        try
        {
            StageCup(true);
            foreach (var wait in run()) yield return wait;
        }
        finally { Restore(); CloseMessages(); }
    }

    private static string Text(object of, string field) => Field(of, field).ToString()!;
    private static List<object> List(object of, string field) => Rows(of, field).Cast<object>().ToList();
    private static List<string> Ids(object team, string cut) => List(team, "Players").Where(p => Text(p, "Cut") == cut).Select(p => Text(p, "Id")).ToList();
    private static string Shown(object team) => $"{string.Concat(Ids(team, "Selected"))}/{string.Concat(Ids(team, "Substitute"))}";
    private static string Chosen(object cup) => string.Join(",", ((List<string>)Field(cup, "Squad")));

    // Nine made-up players, 0 the best. 1 to 4 are from one club, and 8 has retired.

    private static bool Nobody(string one, string other) => false;

    private static object Fresh(Func<string, string, bool>? rivals = null, params string[] unfit)
    {
        var team = Make("CupTeam", Saved(new { Country = "X", Players = Enumerable.Range(0, 9).Select(n =>
            new { Id = n.ToString(), Rating = 20 - n, Club = n is >= 1 and <= 4 ? "club" : "", Cut = n == 8 ? 4 : unfit.Contains(n.ToString()) ? 5 : 1 }) }));
        Func<string, string?> partner = _ => null;
        Ask("CupSquads", "Select", team, "", rivals ?? Nobody, partner);
        return team;
    }

    private static object Prepared() => Make("CupEdition", Saved(new { Year = 2028, Format = 2, Coach = "X", Job = 2 }));

    private static List<string> Apply(object team, IEnumerable<string> chosen)
    {
        Func<string, string, bool> rivals = Nobody;
        return ((IEnumerable)Ask("CupSquads", "Apply", team, chosen.ToList(), rivals)!).Cast<object>().Select(g => $"{Field(g, "Item1")}>{Field(g, "Item2")}").ToList();
    }

    /// <summary>The country with the squad that is saved in the edition.</summary>
    private static object With(object cup, params string[] unfit)
    {
        var team = Fresh(null, unfit);
        if (((List<string>)Field(cup, "Squad")).Count > 0) Apply(team, (List<string>)Field(cup, "Squad"));
        return team;
    }

    private static IEnumerable<Wait> Seven()
    {
        Same("01235/67", Shown(Fresh()), "at most three from the club among all seven");
        Same(89d, Read<double>(Fresh(), "Strength"), "the strength, of the five alone");
        Same("01235/7", Shown(Fresh((a, b) => (a, b) is ("0", "6") or ("6", "0"))), "a rival of a starter among the substitutes");
        Same("01235/6", Shown(Fresh((a, b) => (a, b) is ("7", "6") or ("6", "7"))), "two rivals among the substitutes");
        Same("01235/", Shown(Fresh(null, "6", "7")), "a country without substitutes");
        yield break;
    }

    private static IEnumerable<Wait> Places()
    {
        var cup = Prepared();
        bool Put(string id, int place) => Call(cup, "Put", id, place, December, With(cup)) is true;
        Check(!Put("4", 4), "a fourth player from the club got in");
        Same("", Chosen(cup), "the choice after that");
        Check(!Put("8", 6), "a retired player got in");
        Check(Put("4", 3), "a player from the club couldn't take the place of another");
        Same("0,1,2,4,5,6,7", Chosen(cup), "the choice");
        Same("01245/67", Shown(With(cup)), "the squad");
        Same(89d, Read<double>(With(cup), "Strength"), "the strength for the seeds");
        Same("4", string.Concat(List(With(cup), "Players").Where(p => Text(p, "Cut") is "Selected" or "Substitute" && Field(p, "IsAutomatic") is false).Select(p => Text(p, "Id"))), "picked by hand");
        Check(Put("7", 0), "a substitute couldn't change places with a starter");
        Same("12457/06", Shown(With(cup)), "the best player on the bench");
        Check(Call(cup, "Put", "3", 0, OnDay(-2), With(cup)) is false, "changed after the lock");
        Same("12457/06", Shown(With(Make("CupEdition", Saved(cup)))), "the squad after a reload");
        Check(Call(cup, "Automatic", December) is true, "couldn't go back to the automatic squad");
        Same("01235/67", Shown(With(cup)), "the automatic squad");

        var old = Make("CupEdition", Saved(new { Year = 2028, Coach = "X", Job = 2 }));
        Check(Call(old, "Put", "6", 0, December, Fresh()) is false, "an older edition takes a squad");
        yield break;
    }

    private static IEnumerable<Wait> Empty()
    {
        var cup = Prepared();
        Check(Call(cup, "Clear", 4, December, With(cup)) is false, "a starter's place was left empty");
        Check(Call(cup, "Clear", 5, December, With(cup)) is true, "a substitute's place couldn't be left empty");
        Same("01235/7", Shown(With(cup)), "the squad with one substitute");
        Same("01235/7", Shown(With(Make("CupEdition", Saved(cup)))), "the same after a reload");
        // Other changes leave it empty.
        Check(Call(cup, "Put", "4", 3, December, With(cup)) is true, "couldn't change a starter");
        Same("01245/7", Shown(With(cup)), "the squad after another change");
        Same("4>3", string.Join(" ", Apply(Fresh(null, "4"), (List<string>)Field(cup, "Squad"))), "who had to go");
        Same("01235/7", Shown(With(cup, "4")), "the squad after an injury");
        Check(Call(cup, "Clear", 5, December, With(cup)) is true, "couldn't leave the other one empty");
        Same("01245/", Shown(With(cup)), "the squad without substitutes");
        Check(Call(cup, "Clear", 5, December, With(cup)) is false, "an empty place was left empty again");
        Check(Call(cup, "Put", "6", 5, December, With(cup)) is true, "couldn't fill an empty place");
        Same("01245/6", Shown(With(cup)), "the squad with the place filled");
        yield break;
    }

    private static IEnumerable<Wait> Lost()
    {
        var chosen = new[] { "0", "1", "2", "4", "7", "5", "6" };
        var team = Fresh();
        Same("", string.Join(" ", Apply(team, chosen)), "who had to go while all can play");
        Same("01247/56", Shown(team), "the chosen squad");
        team = Fresh(null, "4");
        Same("4>3", string.Join(" ", Apply(team, chosen)), "an injured starter");
        Same("01237/56", Shown(team), "the squad with only that place filled");
        team = Fresh(null, "5");
        Same("5>", string.Join(" ", Apply(team, chosen)), "an injured substitute with nobody left who fits");
        Same("01247/6", Shown(team), "the squad with one substitute");

        // Too few for the starters, so a substitute moves up. 3 would be the fourth from the club.
        team = Fresh(null, "0");
        Same("0>5", string.Join(" ", Apply(team, chosen)), "a starter whom nobody outside can replace");
        Same("12457/6", Shown(team), "the squad after a substitute moved up");
        yield break;
    }

    private static IEnumerable<Wait> Obstacles()
    {
        Func<string, string, bool> rivals = (a, b) => (a, b) is ("0", "6") or ("6", "0");
        var team = Fresh(rivals);
        string Why(string id, int place) => Ask("CupSquads", "Obstacle", team, id, place, rivals) is { } why ? $"{Field(why, "Item1")} {Field(why, "Item2")}".Trim() : "";
        Same("Rival 0", Why("6", 5), "a rival of a starter");
        Same("", Why("6", 0), "in place of that rival");
        Same("Club", Why("4", 4), "a fourth from the club");
        Same("", Why("4", 3), "in place of one from the club");
        Same("Retired", Why("8", 6), "a retired player");
        Same("", Why("7", 0), "a substitute who changes places");
        yield break;
    }

    private static IEnumerable<Wait> Told()
    {
        var book = Start();
        var cup = Field(book, "Current");
        var (country, pick) = ("", "");
        foreach (var team in List(cup, "Provisional"))
        {
            country = Text(team, "Country");
            var now = AllCountries().Single(t => Text(t, "Country") == country);
            if (Ids(now, "Substitute").Count < 2) continue;
            Check(Call(cup, "Choose", country, December) is true, "couldn't choose a country");
            pick = List(now, "Players").Where(p => Read<bool>(p, "CanPlay") && Text(p, "Cut") is not ("Selected" or "Substitute")).Select(p => Text(p, "Id"))
                .FirstOrDefault(id => Call(cup, "Put", id, 6, December, now) is true) ?? "";
            if (pick != "") break;
        }
        SkipIf(pick == "", "no country has an eighth player who fits");
        object Ours() => ((IEnumerable)Ask("CupSquads", "For", cup)!).Cast<object>().Single(t => Text(t, "Country") == country);
        Check(Ids(Ours(), "Substitute").Contains(pick), "the chosen substitute isn't in the squad");

        var empty = Ids(Ours(), "Substitute")[0] == pick ? 6 : 5;
        Check(Call(cup, "Clear", empty, December, Ours()) is true, "couldn't leave a place empty");
        var chosen = Chosen(cup);
        var available = List(Ours(), "Players").Where(p => Read<bool>(p, "CanPlay")).Skip(4)
            .Select(p => DataPlayers.Get(Text(p, "Id"))).ToList();
        var statuses = available.Select(p => p.PhysicalStatus.CurrentStatus).ToList();
        try
        {
            foreach (var player in available) player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Injured;
            Same(0, ((ICollection)Ask("CupSquads", "Mend", cup)!).Count, "a change without a possible five");
            Same(chosen, Chosen(cup), "chosen players and empty place during the shortage");
        }
        finally
        {
            for (var i = 0; i < available.Count; i++) available[i].PhysicalStatus.CurrentStatus = statuses[i];
        }
        Same(0, ((ICollection)Ask("CupSquads", "Mend", cup)!).Count, "a change after recovery");
        Same(pick, Ids(Ours(), "Substitute").Single(), "the chosen reserve after recovery");

        var starter = Ids(Ours(), "Selected")[0];
        DataPlayers.Get(starter).PhysicalStatus.CurrentStatus = PhysicalStatusType.Injured;
        var gone = ((IEnumerable)Ask("CupSquads", "Mend", cup)!).Cast<object>().Select(g => (string)Field(g, "Item1")).ToList();
        Same(starter, string.Join(",", gone), "who had to go");
        Same(0, ((ICollection)Ask("CupSquads", "Mend", cup)!).Count, "the same change told again");
        Check(!((List<string>)Field(cup, "Squad")).Contains(starter) && ((List<string>)Field(cup, "Squad")).Contains(pick), "the wrong player had to go");

        var wanted = Shown(Ours());
        Advance(book, January);
        Advance(book, OnDay(-2));
        Same(wanted, Shown(List(cup, "Field").Single(t => Text(t, "Country") == country)), "the squad that was locked");
        yield break;
    }

    // With the squads locked, on the day of our first match

    private static object Us => List(Cup, "Field").Single(t => Text(t, "Country") == Text(Cup, "Coach"));
    private static List<string> Playing(object cup, object team) => ((IEnumerable)Ask("CupSquads", "Playing", cup, team)!).Cast<object>().Select(p => Text(p, "Id")).ToList();
    private static List<string> PlayedIn(object match) => (List<string>)Call(match, "PlayedFor", Text(Cup, "Coach"))!;
    private static object OurMatch => List(Cup, "Results").First(m => Call(m, "Has", Text(Cup, "Coach")) is true);

    private static (string Starter, string Substitute) Two()
    {
        var bench = Ids(Us, "Substitute");
        SkipIf(bench.Count == 0, "our country has no substitute");
        return (Ids(Us, "Selected")[0], bench[0]);
    }

    private static IEnumerable<Wait> Swap()
    {
        var (starter, substitute) = Two();
        bool Swapped(string from, string to) => Ask("WorldCup", "Swap", from, to) is true;
        Check(Ask("CupLeave", "IsAway", DataPlayers.Get(substitute), Date) is true, "a substitute isn't on national duty");
        Check(!Swapped(substitute, starter), "a substitute was taken for a starter");
        Check(Ask("WorldCup", "Put", substitute, 0) is false && Ask("WorldCup", "Clear", 5) is false && Ask("WorldCup", "Automatic") is false, "the seven aren't fixed after the lock");
        Check(Swapped(starter, substitute), "couldn't swap before the match");
        Check(Playing(Cup, Us).Contains(substitute) && !Playing(Cup, Us).Contains(starter), "the wrong five would play");
        PlayDay();
        Check(PlayedIn(OurMatch).Contains(substitute) && !PlayedIn(OurMatch).Contains(starter), "the wrong five played");
        var figures = List(OurMatch, "Maps").SelectMany(m => List(m, "Players")).Select(p => Text(p, "Id")).ToHashSet();
        Check(figures.Contains(substitute) && !figures.Contains(starter), "the figures are of the wrong five");
        Check(!Swapped(substitute, starter), "swapped after the match of the day");
        Date = Date.AddDays(1);
        Check(Swapped(substitute, starter), "couldn't swap back on the next day");
        Check(PlayedIn(OurMatch).Contains(substitute), "the first match changed with it");
        yield break;
    }

    private static IEnumerable<Wait> Injured()
    {
        var (starter, _) = Two();
        var bench = Ids(Us, "Substitute"); // The best one first.
        var five = string.Join(",", Ids(Us, "Selected"));
        static void Hurt(string id) => DataPlayers.Get(id).PhysicalStatus.CurrentStatus = PhysicalStatusType.Injured;
        var fit = bench.ToDictionary(id => id, id => DataPlayers.Get(id).PhysicalStatus.CurrentStatus);
        AccessTools.Field(Cup.GetType(), "Leader").SetValue(Cup, starter);
        Same(starter, (string)Ask("CupSeries", "LeaderOf", Cup, Us)!, "the leader while they are fit");
        Hurt(starter);
        foreach (var id in bench) Hurt(id);
        Same(five, string.Join(",", Playing(Cup, Us)), "without a fit substitute");
        foreach (var (id, status) in fit) DataPlayers.Get(id).PhysicalStatus.CurrentStatus = status;

        var playing = Playing(Cup, Us);
        Check(playing.Contains(bench[0]) && !playing.Contains(starter) && playing.Count == 5, "the best substitute doesn't play for the injured starter");
        var leader = (string)Ask("CupSeries", "LeaderOf", Cup, Us)!;
        Check(leader != starter && playing.Contains(leader), "nobody who plays leads");
        var most = playing.Max(id => DataPlayers.Get(id).Attributes.GetValue(AttributeType.Leader));
        Same(most, DataPlayers.Get(leader).Attributes.GetValue(AttributeType.Leader), "how well the next leader leads");

        // The same rule for a country that nobody coaches, in the matches of the same day.
        var other = List(Cup, "Field").FirstOrDefault(t => (int)Field(t, "Seed") is > 17 and < 32 && Ids(t, "Substitute").Count > 0);
        var theirs = other == null ? "" : Ids(other, "Selected")[0];
        if (other != null) Hurt(theirs);
        PlayDay();
        Same(string.Join(",", playing), string.Join(",", PlayedIn(OurMatch)), "who played for us");
        Check(!List(OurMatch, "Maps").SelectMany(m => List(m, "Players")).Any(p => Text(p, "Id") == starter), "the injured starter has figures");
        if (other != null)
        {
            var match = List(Cup, "Results").Single(m => Call(m, "Has", Text(other, "Country")) is true);
            Check(!((List<string>)Call(match, "PlayedFor", Text(other, "Country"))!).Contains(theirs), "another country played with an injured starter");
        }

        // An edition from before there were substitutes plays its five.
        var old = Field(OldBook(), "Current");
        var team = List(old, "Field")[0];
        Hurt(Ids(team, "Selected")[0]);
        Same(string.Join(",", Ids(team, "Selected")), string.Join(",", Playing(old, team)), "an older edition with an injured starter");
        yield break;
    }

    private static IEnumerable<Wait> Missing()
    {
        var (starter, substitute) = Two();
        var team = Make("CupTeam", Saved(Us));
        var other = List(Cup, "Field").First(t => t != Us);
        foreach (var id in Ids(team, "Substitute").Skip(1))
            Rows(team, "Players").Remove(List(team, "Players").Single(p => Text(p, "Id") == id));
        var missing = List(team, "Players").Last(p => Text(p, "Cut") == "Selected");
        AccessTools.Field(missing.GetType(), "Id").SetValue(missing, "missing-starter");
        AccessTools.Field(missing.GetType(), "Rating").SetValue(missing, 0f);
        DataPlayers.Get(starter).PhysicalStatus.CurrentStatus = PhysicalStatusType.Injured;
        var five = ((IEnumerable)Ask("CupSquads", "PlayersOf", Cup, team)!).Cast<DataPlayer>().Select(p => p.Id).ToList();
        Check(five.Count == 5 && five.Contains(starter) && five.Contains(substitute), "watch lost a usable five");
        object Play() => Ask("CupSeries", "Play", Cup, -2, team, other, 42)!;
        var match = Play();
        Check(!Read<bool>(match, "IsWalkover") && PlayedIn(match).SequenceEqual(five), "calculation lost the same five");

        DataPlayers.Get(substitute).PhysicalStatus.CurrentStatus = PhysicalStatusType.Injured;
        match = Play();
        Check(Read<bool>(match, "IsWalkover") && Rows(match, "OnePlayed").Count == 0 && Rows(match, "TwoPlayed").Count == 0, "walkover has participants");
        yield break;
    }

    private static IEnumerable<Wait> Walkovers()
    {
        object Side(int seed, int count)
        {
            var team = List(Cup, "Field").Single(t => (int)Field(t, "Seed") == seed);
            return Make("CupTeam", Saved(new { Seed = seed, Country = Text(team, "Country"), Players = Ids(team, "Selected").Take(count).Select(id => new { Id = id }) }));
        }
        var top = Side(1, 3);
        var lower = Side(8, 4);
        var full = Side(8, 5);
        string Winner(object a, object b) => Text(Ask("CupSeries", "Play", Cup, 8, a, b, 42)!, "Winner");
        Same(Text(top, "Country"), Winner(top, lower), "three against four");
        Same(Text(top, "Country"), Winner(lower, top), "four against three");
        Same(Text(full, "Country"), Winner(top, full), "only the lower seed has five");
        Same(Text(full, "Country"), Winner(full, top), "only the first side has five");
        yield break;
    }

    private static IEnumerable<Wait> Title()
    {
        foreach (var day in WideDays)
        {
            Date = OnDay(day);
            PlayDay();
        }
        var cup = List(Book, "History").Single();
        Same("Finished", Text(cup, "End"), "played to the end");
        Date = OnDay(8).AddDays(1);
        var champions = List(cup, "Field").Single(t => Text(t, "Country") == Text(cup, "Champion"));
        SkipIf(Ids(champions, "Substitute").Count == 0, "the champions have no substitute");
        foreach (var id in Ids(champions, "Selected").Concat(Ids(champions, "Substitute")))
            Same(1, ((ICollection)Ask("CupTitles", "Of", id, null)!).Count, $"titles of {id}");
        Check(List(cup, "Players").Any(p => Text(p, "Id") == Text(cup, "Mvp")), "the MVP never played");
        yield break;
    }
}
