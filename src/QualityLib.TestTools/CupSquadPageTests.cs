using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.CupScreens;
using static QualityLib.TestTools.HallOfFameTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;
using static QualityLib.TestTools.WorldCupTests;

namespace QualityLib.TestTools;

/// <summary>The Squad page of the country the player coaches, by clicking its buttons, and the ways there. The rules alone are in <see cref="CupSquadTests"/>.</summary>
internal static class CupSquadPageTests
{
    internal static void Register()
    {
        TestCommands.Register("cswcsquad", "cswcsquad before|starter|during|injured|past|real: the Squad page of your country for pictures. Don't save.", Command);
        Add("choose a substitute and go back", false, Choose);
        Add("a substitute becomes a starter", false, Promote);
        Add("leave a place empty and fill it", false, Empty);
        Add("the in-game leader before the lock", false, Leader);
        Add("other countries have no buttons", false, Others);
        Add("swap for an injured starter until the match", true, Injured);
        Add("matches and ratings", true, Ratings);
        Add("a past event", true, Past);
        Add("Match day, International and the window say who plays", true, WhoPlays);
        Add("a January Cup job doesn't get in the way of a swap", true, TwoJobs);

        static void Add(string name, bool locked, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("national squad page: " + name, PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(() => Staged(locked, run)), fresh: true);
    }

    private static IEnumerable<Wait> Staged(bool locked, Func<IEnumerable<Wait>> run)
    {
        try
        {
            StageCup(locked);
            if (!locked) Coach();
            foreach (var wait in run()) yield return wait;
        }
        finally { Restore(); CloseMessages(); }
    }

    // What is on the page

    private static string Text(object of, string field) => Field(of, field).ToString()!;
    private static List<object> List(object of, string field) => Rows(of, field).Cast<object>().ToList();
    private static List<string> Ids(object team, string cut) => List(team, "Players").Where(p => Text(p, "Cut") == cut).Select(p => Text(p, "Id")).ToList();
    private static string Nick(string id) => DataPlayers.Get(id).Nick;
    private static List<string> Saved7 => (List<string>)Field(Cup, "Squad");
    private static List<RectTransform> Shown(string name) => Named(name).OrderByDescending(r => r.position.y).ToList();
    private static bool Says(Component row, string text) => Texts(row).Any(t => t.Contains(text));
    private static bool IsOf(Component row, string id) => Texts(row).Contains(Nick(id));
    private static RectTransform? In(Component row, string name) => Parts(name, row).SingleOrDefault();
    private static RectTransform RowOf(string name, string id) => Shown(name).FirstOrDefault(r => IsOf(r, id)) ?? throw new TestFailed($"{Nick(id)} isn't in a row {name}");

    /// <summary>The coached country: as of today with the coach's choice before the lock, and the locked one after it.</summary>
    private static object Us => (Read<bool>(Cup, "Open") ? ((IEnumerable)Ask("CupSquads", "For", Cup)!).Cast<object>() : List(Cup, "Field")).Single(t => Text(t, "Country") == Text(Cup, "Coach"));

    private static IEnumerable<Wait> OpenSquad()
    {
        Ask("CupPage", "ShowSquad", Text(Cup, "Coach"));
        return CupPageTests.Open("Squad");
    }

    /// <summary>A real click, and then the page as it is drawn again.</summary>
    private static IEnumerable<Wait> Press(RectTransform part)
    {
        NativeTests.Press(part);
        return CupPageTests.Drawn();
    }

    /// <summary>The first candidate that can be chosen without scrolling.</summary>
    private static RectTransform FirstChoice(Func<RectTransform, bool>? which = null)
    {
        var row = Shown("Cup candidate").Take(6).FirstOrDefault(r => In(r, "Cup choose") != null && (which == null || which(r)));
        SkipIf(row == null, "nobody in the first rows can be chosen");
        return row!;
    }

    /// <summary>Takes the job of a country with two substitutes and some more players who could be in the squad.</summary>
    private static void Coach()
    {
        var all = AllCountries();
        foreach (var team in List(Cup, "Provisional"))
        {
            var country = Text(team, "Country");
            var now = all.Single(t => Text(t, "Country") == country);
            var spare = List(now, "Players").Count(p => Read<bool>(p, "CanPlay") && Text(p, "Cut") is not ("Selected" or "Substitute"));
            if (Ids(now, "Substitute").Count < 2 || spare < 3) continue;
            Check(Call(Cup, "Choose", country, Date) is true, "couldn't choose a country");
            Ask("CupPage", "Refresh");
            return;
        }
        SkipIf(true, "no country has ten players");
    }

    private static void Hurt(string id) => DataPlayers.Get(id).PhysicalStatus.CurrentStatus = PhysicalStatusType.Injured;

    // Before the lock

    private static IEnumerable<Wait> Choose()
    {
        foreach (var wait in OpenSquad()) yield return wait;
        Same("5 2 6", $"{Shown("Cup player").Count} {Shown("Cup substitute").Count} {Shown("Cup change").Count}", "starters, substitutes and places to open");
        var last = Shown("Cup substitute")[1];
        Check(Says(last, "Choose below"), "the last substitute's place isn't open");
        Check(Says(Named("Cup Squad").Single(), "7 of 7 chosen"), "it doesn't say that all seven are chosen");
        Check(Named("Cup automatic").Single().GetComponent<Button>() is { interactable: false }, "there is a way back from the automatic squad");
        var seven = Ids(Us, "Selected").Concat(Ids(Us, "Substitute")).ToList();
        foreach (var row in Shown("Cup candidate"))
        {
            Check(!seven.Any(id => IsOf(row, id)), "one of the seven is a candidate for a substitute's place");
            Check((In(row, "Cup choose") != null) != (In(row, "Cup why") != null && Says(row, "Can't be chosen")), $"neither a button nor a reason, or both: {string.Join(" | ", Texts(row))}");
        }

        var chosen = FirstChoice();
        var nick = List(Us, "Players").Select(p => Text(p, "Id")).First(id => IsOf(chosen, id));
        var gone = seven.First(id => IsOf(last, id));
        foreach (var wait in Press(In(chosen, "Cup choose")!)) yield return wait;
        Check(Saved7.Contains(nick) && !Saved7.Contains(gone), "the wrong player was chosen");
        Check(Says(RowOf("Cup substitute", nick), "Picked by hand") && Says(RowOf("Cup substitute", nick), "Choose below"), "the chosen player isn't marked, or their place has closed");
        Check(Says(Named("Cup by hand").Single(), "1 picked by hand"), "the number picked by hand");
        Check(Says(RowOf("Cup candidate", gone), "In the automatic squad"), "it doesn't say who was in the automatic squad");

        foreach (var wait in Press(Named("Cup automatic").Single())) yield return wait;
        Same(0, Saved7.Count, "players in a squad of the coach's own");
        Check(IsOf(Shown("Cup substitute")[1], gone), "the automatic squad isn't back");
    }

    private static IEnumerable<Wait> Promote()
    {
        foreach (var wait in OpenSquad()) yield return wait;
        var (five, bench) = (Ids(Us, "Selected"), Ids(Us, "Substitute"));
        var row = Shown("Cup player")[4];
        var starter = five.First(id => IsOf(row, id));
        foreach (var wait in Press(In(row, "Cup change")!)) yield return wait;
        Same(0, Named("Cup leave empty").Length, "ways to leave a starter's place empty");
        Check(bench.All(id => Shown("Cup candidate").Take(2).Any(r => IsOf(r, id))), "the substitutes aren't the first candidates for a starter's place");
        var up = bench.First(id => In(RowOf("Cup candidate", id), "Cup choose") != null);
        foreach (var wait in Press(In(RowOf("Cup candidate", up), "Cup choose")!)) yield return wait;
        Check(Ids(Us, "Selected").Contains(up) && Ids(Us, "Substitute").Contains(starter), "the two didn't change places");
        RowOf("Cup player", up);
        RowOf("Cup substitute", starter);
        Same(0, Named("Cup by hand").Length, "players picked by hand after a swap among the seven");
    }

    private static IEnumerable<Wait> Empty()
    {
        foreach (var wait in OpenSquad()) yield return wait;
        foreach (var wait in Press(Named("Cup leave empty").Single())) yield return wait;
        Same("1 1", $"{Shown("Cup substitute").Count} {Shown("Cup empty").Count}", "substitutes and empty places");
        Check(Says(Named("Cup Squad").Single(), "6 of 7 chosen"), "it doesn't say that a place is empty");
        Same(0, Named("Cup leave empty").Length, "ways to empty an empty place");
        foreach (var wait in Press(In(FirstChoice(), "Cup choose")!)) yield return wait;
        Same("2 0", $"{Shown("Cup substitute").Count} {Shown("Cup empty").Count}", "substitutes and empty places after a choice");
    }

    private static IEnumerable<Wait> Leader()
    {
        foreach (var wait in OpenSquad()) yield return wait;
        var list = Named("Cup leader").Single().GetComponent<TMP_Dropdown>();
        var to = (list.value + 1) % 5;
        var nick = list.options[to].text;
        list.value = to;
        Same(nick, Nick(Text(Cup, "Leader")), "the leader that was chosen");
        foreach (var wait in CupPageTests.Drawn()) yield return wait;
        Same(to, Named("Cup leader").Single().GetComponent<TMP_Dropdown>().value, "the leader on the page");
    }

    private static IEnumerable<Wait> Others()
    {
        var other = Text(List(Cup, "Provisional").First(t => Text(t, "Country") != Text(Cup, "Coach")), "Country");
        Ask("CupPage", "ShowSquad", other);
        foreach (var wait in CupPageTests.Open("Squad")) yield return wait;
        CheckNoButtons();
        var team = AllCountries().Single(t => Text(t, "Country") == other);
        Same(Ids(team, "Substitute").Count, Shown("Cup substitute").Count, "substitutes of another country");
    }

    private static void CheckNoButtons()
    {
        Same(5, Shown("Cup player").Count, "starters");
        foreach (var name in new[] { "Cup change", "Cup choose", "Cup automatic", "Cup leave empty", "Cup leader" }) Same(0, Named(name).Length, $"parts named {name}");
    }

    // After the lock

    private static (string Starter, List<string> Bench) Two()
    {
        var bench = Ids(Us, "Substitute"); // The best one first.
        SkipIf(bench.Count < 2, "our country has no two substitutes");
        foreach (var id in bench) DataPlayers.Get(id).PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        return (Ids(Us, "Selected")[0], bench);
    }

    private static IEnumerable<Wait> Injured()
    {
        var (starter, bench) = Two();
        foreach (var wait in OpenSquad()) yield return wait;
        Same("5 0", $"{Named("Cup change").Length} {Named("Cup choose").Length}", "places to open and players to choose while all are fit");

        Hurt(starter);
        foreach (var wait in CupPageTests.Drawn()) yield return wait;
        var hurt = RowOf("Cup player", starter);
        Check(Says(hurt, "Injured") && Says(hurt, "Choose below"), "the injured starter's place isn't open");
        Check(Says(RowOf("Cup substitute", bench[0]), "Plays today"), "it doesn't say who plays");
        Check(Says(Named("Cup who plays").Single(), $"{Nick(starter)} is injured, {Nick(bench[0])} plays."), "the next match doesn't say who plays");
        foreach (var wait in Press(In(RowOf("Cup substitute", bench[1]), "Cup choose")!)) yield return wait;
        Check(Ids(Us, "Selected").Contains(bench[1]) && Ids(Us, "Substitute").Contains(starter), "the two didn't change places");
        Same(0, Named("Cup who plays").Length, "words about an injury after the swap");

        // Any starter's place can be opened.
        var other = Ids(Us, "Selected").First(id => id != bench[1]);
        foreach (var wait in Press(In(RowOf("Cup player", other), "Cup change")!)) yield return wait;
        Check(In(RowOf("Cup substitute", starter), "Cup choose") == null, "an injured substitute can be chosen");
        foreach (var wait in Press(In(RowOf("Cup substitute", bench[0]), "Cup choose")!)) yield return wait;
        Check(Ids(Us, "Selected").Contains(bench[0]), "the second swap failed");

        PlayDay();
        foreach (var wait in CupPageTests.Drawn()) yield return wait;
        Same(0, Named("Cup change").Length + Named("Cup choose").Length, "buttons after the match of the day");
        Same(7, Named("Cup rating").Length, "rows of ratings");
    }

    /// <summary>Plays up to a day and then coaches a country that is still in and has substitutes, with the most matches there can be.</summary>
    private static void PlayTo(int last)
    {
        foreach (var day in WideDays.Where(d => d <= last))
        {
            Date = OnDay(day);
            PlayDay();
        }
        var results = List(Cup, "Results");
        int Played(string country) => results.Count(m => Call(m, "Has", country) is true);
        var winner = results.Where(m => (int)Field(m, "Day") == last).Select(m => Text(m, "Winner"))
            .Where(c => Ids(List(Cup, "Field").Single(t => Text(t, "Country") == c), "Substitute").Count == 2).OrderByDescending(Played).FirstOrDefault();
        SkipIf(winner == null, "no country that is still in has two substitutes");
        AccessTools.Field(Cup.GetType(), "Coach").SetValue(Cup, winner);
        Date = OnDay(last + 1);
        Pass();
    }

    private static IEnumerable<Wait> Ratings()
    {
        foreach (var wait in OpenSquad()) yield return wait;
        Same("1 0", $"{Named("Cup no ratings").Length} {Named("Cup rating").Length}", "a word before the first match, and rows");
        PlayTo(7);
        foreach (var wait in OpenSquad()) yield return wait;
        var country = Text(Cup, "Coach");
        var matches = List(Cup, "Results").Where(m => Call(m, "Has", country) is true).ToList();
        Same(matches.Count, Named("Cup opponent").Length, "opponents");
        Check(Named("Cup opponent").All(o => o.GetComponentsInChildren<TMP_Text>().All(t => t.rectTransform.rect.width <= o.rect.width)), "a name is wider than its column");
        foreach (var id in Ids(Us, "Selected").Concat(Ids(Us, "Substitute")))
        {
            var ratings = matches.Select(m => List(m, "Maps").SelectMany(map => List(map, "Players")).Where(p => Text(p, "Id") == id).ToList()).Where(f => f.Count > 0)
                .Select(f => f.Sum(p => (double)Field(p, "Rating") * (int)Field(p, "Rounds")) / f.Sum(p => (int)Field(p, "Rounds"))).ToList();
            var texts = Texts(RowOf("Cup rating", id));
            Same($"{matches.Count(m => ((List<string>)Call(m, "PlayedFor", country)!).Contains(id))}", texts[^2], $"matches of {Nick(id)}");
            Same(ratings.Count == 0 ? "-" : ratings.Average().ToString("0.00", Translations.Culture), texts[^1], $"total rating of {Nick(id)}");
            Same(matches.Count - ratings.Count, texts.Skip(1).Take(matches.Count).Count(t => t == "-"), $"matches without {Nick(id)}");
        }
    }

    private static IEnumerable<Wait> Past()
    {
        PlayTo(7);
        var country = Text(Cup, "Coach");
        PlayDay();
        var cup = List(Book, "History").Single();
        Date = OnDay(8).AddDays(20);
        Ask("CupPage", "ShowYear", Choice("CupEvent", "WorldCup"), 2028);
        Ask("CupPage", "ShowSquad", country);
        foreach (var wait in CupPageTests.Open("Squad")) yield return wait;
        CheckNoButtons();
        var team = List(cup, "Field").Single(t => Text(t, "Country") == country);
        foreach (var id in Ids(team, "Selected")) RowOf("Cup player", id);
        foreach (var id in Ids(team, "Substitute")) RowOf("Cup substitute", id);
        Same(0, Named("Cup miss").Length, "players who weren't in the squad");
    }

    private static IEnumerable<Wait> WhoPlays()
    {
        var (starter, bench) = Two();
        Hurt(starter);
        var words = $"{Nick(starter)} is injured, {Nick(bench[0])} plays.";
        foreach (var wait in CupPageTests.Open("Match day")) yield return wait;
        RowOf("Cup starter", bench[0]);
        Check(!Shown("Cup starter").Any(r => IsOf(r, starter)), "the injured starter is on Match day");
        Check(Named("Cup who plays").Any(r => Says(r, words)), "Match day doesn't say who plays");
        foreach (var wait in Press(Named("Cup to squad").Single())) yield return wait;
        RowOf("Cup player", starter);

        Ask("International", "Open");
        yield return NationalMatchDayTests.InternationalReady();
        yield return Wait.Pause(.6f);
        RowOf("International starter", bench[0]);
        Check(Says(Named("Cup who plays").Single(), words), "International doesn't say who plays");
        Check(!Says(Named("International substitutes").Single(), Nick(bench[0])), "someone who plays is still a substitute");

        // Quality's own window, for when the game's can't be used.
        var game = Ask("CupMatchDay", "Next", Cup)!;
        Ask("CupPopup", "ShowOwn", Cup, Date, Field(game, "Item2"), Field(game, "Item3"));
        yield return Wait.Until(() => Named("Cup choice squad").Length == 1, "Quality's own window", 5f);
        yield return Wait.Pause(.5f);
        Check(Named("Cup choice").Single().GetComponentsInChildren<TMP_Text>().Any(t => t.text == words), "the window doesn't say who plays");
        NativeTests.Press(Named("Cup choice squad").Single());
        yield return Wait.Until(() => Named("Cup player").Length == 5 && Named("Cup choice").Length == 0, "the squad from the window", 10f);
    }

    private static IEnumerable<Wait> TwoJobs()
    {
        var (starter, bench) = Two();
        Set(PlusTests.Mod, "QPCups", true);
        var ahead = Make("CupEdition", Saved(new { Event = 2, Format = 1, Year = 2028, First = new DateTime(2028, 1, 11), Coach = "Nowhere", Job = 2 }));
        AccessTools.Field(Book.GetType(), "Ahead").SetValue(Book, ahead);
        Check(Ask("WorldCup", "get_Coming") == ahead, "the January Cup isn't being prepared, so this proves nothing");
        Check(Ask("WorldCup", "Swap", starter, bench[0]) is true, "couldn't swap at the CSWC");
        Check(Ids(Us, "Selected").Contains(bench[0]), "the wrong squad was changed");
        yield break;
    }

    // Pictures

    private static IEnumerable<Wait> Command(string[] words)
    {
        Check(InCareer, "open a test career first");
        var screen = words.FirstOrDefault() ?? "";
        Check(screen is "before" or "starter" or "during" or "injured" or "past" or "real", "use before, starter, during, injured, past or real");
        ModMenu.Close();
        Restore();
        if (screen == "real") yield break;
        var before = screen is "before" or "starter";
        StageCup(!before);
        if (before)
        {
            Coach();
            Date = January.AddDays(-4); // Some days are left.
            var pick = List(Us, "Players").Where(p => Read<bool>(p, "CanPlay") && Text(p, "Cut") is not ("Selected" or "Substitute")).Select(p => Text(p, "Id"))
                .FirstOrDefault(id => Ask("WorldCup", "Put", id, 6) is true);
            if (pick != null && List(Us, "Players").FirstOrDefault(p => Read<bool>(p, "CanPlay") && Text(p, "Cut") is not ("Selected" or "Substitute")) is { } next) Hurt(Text(next, "Id"));
            AccessTools.Field(Of("CupPage"), "_counted").SetValue(null, Activator.CreateInstance(AccessTools.Field(Of("CupPage"), "_counted").FieldType)); // The page reads the players once a day.
        }
        else PlayTo(screen == "during" ? 7 : 5); // Before the final, or before the quarter-final.
        if (screen == "injured") Hurt(Ids(Us, "Selected")[4]);
        if (screen == "past")
        {
            var country = Text(Cup, "Coach");
            foreach (var day in new[] { 6, 7, 8 })
            {
                Date = OnDay(day);
                PlayDay();
            }
            Ask("CupPage", "ShowYear", Choice("CupEvent", "WorldCup"), 2028);
            Ask("CupPage", "ShowSquad", country);
            foreach (var wait in CupPageTests.Open("Squad")) yield return wait;
        }
        else foreach (var wait in OpenSquad()) yield return wait;
        if (screen == "starter")
            foreach (var wait in Press(In(Shown("Cup player")[4], "Cup change")!)) yield return wait;
        yield return Wait.Pause(1f);
    }
}
