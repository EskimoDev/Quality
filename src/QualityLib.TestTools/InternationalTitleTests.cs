using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;
using static QualityLib.TestTools.WorldCupTests;

namespace QualityLib.TestTools;

/// <summary>World Cup and Nations Masters titles on a player's pages and in the email about their career. The events are made up and added to the
/// career's history.</summary>
internal static class InternationalTitleTests
{
    private const string Mod = PlusTests.Mod;

    internal static void Register()
    {
        Tests.BuiltIn("international titles: accolades and the trophy strip", Mod, Accolades, fresh: true);
        Tests.BuiltIn("international titles: Hall of fame", Mod, Hall, fresh: true);
        Tests.BuiltIn("international titles: visible with the switches off, files untouched", Mod, SwitchedOff, fresh: true);
        Tests.BuiltIn("international titles: none from files of another timeline", Mod, () => LoanContractDateTests.WithCleanCareer(OtherTimeline), fresh: true);
        Tests.BuiltIn("international titles: career email", Mod, Email, fresh: true);
        TestCommands.Register("intlshow", "intlshow <nick> <Accolades|Rating|email>: gives a squad player made-up international titles and opens that, for pictures. email retires them, so don't save afterwards.", a => Show(a[0], a[1]));
    }

    private static IEnumerable<Wait> Show(string nick, string what)
    {
        CupPageTests.SwitchOn();
        var player = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().First(p => p.Nick == nick);
        var year = Seasons.ThisYear;
        object Won(int ev, int when, bool mvp) => new
        {
            Event = ev, Year = when, First = new DateTime(when, 11, 30), End = 1, Champion = player.Country, Mvp = mvp ? player.Id : "",
            Field = new[] { new { Country = player.Country, Players = new[] { new { Id = player.Id, Cut = 0 } } } },
        };
        if (((ICollection)Ask("CupTitles", "Of", player.Id, null)!).Count == 0)
        {
            Add(Won(0, year - 1, true));
            Add(Won(1, year - 2, false));
            Add(Won(1, year - 1, false));
        }
        if (what != "email")
        {
            foreach (var wait in PlayerCareerTests.OpenCareer(player, what)) yield return wait;
            yield break;
        }
        CareerEmailTests.Retire(player);
        foreach (var wait in CareerEmailTests.EndDay()) yield return wait;
        foreach (var wait in MvpEmailTests.Open(CareerEmailTests.About(player).Single().Email)) yield return wait;
    }

    private static DataPlayer First() => GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().First();

    /// <summary>A finished event that Sweden won with this player, unless told otherwise.</summary>
    private static object Edition(int ev, int year, string player, bool mvp = false, int end = 1, string champion = "Sweden") => new
    {
        Event = ev, Year = year, First = ev == 2 ? new DateTime(year, 1, 9) : ev == 3 ? new DateTime(year, 5, 30) : new DateTime(year, 11, 30), End = end, Champion = champion, Mvp = mvp ? player : "",
        Field = new[] { new { Country = "Sweden", Players = new[] { new { Id = player, Cut = 0 } } } },
    };

    private static void Add(object edition) => Rows(Ask("WorldCup", "get_Book")!, "History").Add(Make("CupEdition", Saved(edition)));

    /// <summary>A World Cup with its MVP award and two Nations Masters.</summary>
    private static void AddTitles(string player)
    {
        var year = Seasons.ThisYear;
        Add(Edition(0, year - 1, player, mvp: true));
        Add(Edition(1, year - 2, player));
        Add(Edition(1, year - 1, player));
    }

    /// <summary>Only these, as tournament, tier, place and MVP award.</summary>
    private static void Give(string player, int year, params (string Name, TournamentType Tier, int Place, bool Mvp)[] wins)
    {
        var honours = new Il2CppSystem.Collections.Generic.List<CareerHonour>();
        foreach (var (name, tier, place, mvp) in wins)
            honours.Add(new CareerHonour { TournamentId = name, TournamentName = name, LogoKey = "", Year = year, Tier = tier, Place = place, IsMvp = mvp });
        PlayerStatsDatabase.Get(player)._careerHonours = honours;
    }

    private static string[] Tiles() => PlayerCareerTests.Parts("Trophy").SelectMany(t => PlayerCareerTests.Texts(t)).ToArray();
    private static string Table() => string.Join(" / ", PlayerCareerTests.Rows().Select(r => r[^2]));

    private static IEnumerable<Wait> Accolades()
    {
        CupPageTests.SwitchOn();
        var (player, engine, year) = (First(), PlayerOfYearEngine.Instance, Seasons.ThisYear - 1);
        engine._topHistory = new();
        Give(player.Id, year, ("Big cup", TournamentType.T1, 1, true));
        foreach (var wait in PlayerCareerTests.OpenCareer(player, "Accolades")) yield return wait;
        var (tiles, table) = (string.Join(" / ", Tiles()), Table());

        // Nothing of these is a title of this player.
        Add(Edition(0, year, player.Id, mvp: true, end: 2));
        Add(Edition(1, year, player.Id, champion: "Norway"));
        foreach (var wait in PlayerCareerTests.Pick("Accolades")) yield return wait;
        Same(tiles, string.Join(" / ", Tiles()), "the trophy strip without an international title");
        Same(table, Table(), "the tables without an international title");

        AddTitles(player.Id);
        foreach (var wait in PlayerCareerTests.Pick("Accolades")) yield return wait;
        Same("CSWC, with Sweden / Big cup / CSWC, with Sweden / Nations Masters, with Sweden / Nations Masters, with Sweden / Big cup", Table(), "the tables");
        Same(4, PlayerCareerTests.Parts("Trophy").Length, "boxes in the trophy strip");
        Check(Tiles().Contains("CSWC wins") && Tiles().Contains("Nations Masters wins"), $"the strip says {string.Join(" | ", Tiles())}");
        var awards = PlayerCareerTests.Parts("Trophy").Select(t => PlayerCareerTests.Texts(t)).Single(t => t.Contains("MVP awards"));
        Check(awards.Contains("2"), $"the MVP awards say {string.Join(" | ", awards)}");

        Add(Edition(2, year, player.Id));
        Add(Edition(3, year, player.Id));

        // Every kind at once is the most boxes there can be.
        var top = new Il2CppSystem.Collections.Generic.List<string>();
        top.Add(player.Id);
        engine._topHistory[year] = top;
        (engine._frozenYear, engine._emailsSent) = (year, 20);
        Give(player.Id, year, ("Big cup", TournamentType.T1, 1, true), ("A Major", TournamentType.Major, 1, false), ("Small cup", TournamentType.T2, 1, false), ("Lost", TournamentType.T2, 2, false));
        foreach (var wait in PlayerCareerTests.Pick("Accolades")) yield return wait;
        yield return Wait.Pause(0.3f);
        Same(10, PlayerCareerTests.Parts("Trophy").Length, "boxes with every kind");
        foreach (var name in new[] { "January Cup", "May Cup" })
            Check(Tiles().Contains(name + " wins") && Table().Contains(name + ", with Sweden"), $"missing {name} title");
        foreach (var text in PlayerCareerTests.Parts("Trophy").SelectMany(t => t.GetComponentsInChildren<TMP_Text>()))
            Check(!text.isTextTruncated, $"\"{text.text}\" is cut off in the trophy strip");
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> Hall()
    {
        CupPageTests.SwitchOn();
        var (player, year) = (First(), Seasons.ThisYear - 1);
        // Far ahead of everyone, so that they are the one on the right.
        Give(player.Id, year, Enumerable.Range(0, 100).Select(i => ($"Major {i}", TournamentType.Major, 1, i == 0)).ToArray());

        foreach (var wait in Open()) yield return wait;
        var card = Card();
        Same(140f, Trophies().rect.height, "the trophies without an international title");
        Check(!HallOfFameTests.Texts(Trophies()).Contains("International"), "an empty International line");

        AddTitles(player.Id);
        foreach (var wait in Open()) yield return wait;
        var texts = HallOfFameTests.Texts(Trophies());
        Same(176f, Trophies().rect.height, "the trophies with international titles");
        Check(texts.Contains("International") && texts.Any(t => t.EndsWith("</b> CSWC")) && texts.Any(t => t.EndsWith("2</color></b> Nations Masters")),
            $"the trophies say {string.Join(" | ", texts)}");
        Check(texts.Contains("2"), $"the MVP award of the CSWC isn't counted: {string.Join(" | ", texts)}");
        var first = HallOfFameTests.Texts(CupScreens.Named("HallResult").OrderByDescending(r => r.position.y).First());
        Check(first.Contains("CSWC, with Sweden"), $"the first of the honours is {string.Join(" | ", first)}");
        Same(card, Card(), "place and points with international titles");
        GamePages.Open("home");

        IEnumerable<Wait> Open()
        {
            foreach (var wait in HallOfFameTests.OpenHall()) yield return wait;
            yield return Wait.Until(() => CupScreens.Named("HallPlayer").Length == 1 && HallOfFameTests.Texts(CupScreens.Named("HallPlayer")[0]).Contains(player.Nick), "the player on the right", 30f);
            yield return Wait.Pause(0.3f);
        }

        static RectTransform Trophies() => CupScreens.Named("HallTrophies").Single();
        static string Card() => string.Join(" | ", HallOfFameTests.Texts(CupScreens.Named("HallCard").OrderBy(c => c.position.x).First()));
    }

    private static IEnumerable<Wait> SwitchedOff()
    {
        CupPageTests.SwitchOn();
        var id = First().Id;
        AddTitles(id);
        Add(Edition(2, Seasons.ThisYear - 1, id));
        Add(Edition(3, Seasons.ThisYear - 1, id));
        Add(Edition(0, Seasons.ThisYear + 5, id)); // Later than today, as after going back to a backup.
        var (slot, seed, main) = (SlotController.CurrentSlot, GlobalValues.WorldSeed, CupScreens.CupPath);
        var recovery = Path.ChangeExtension(main, ".recovery.json");
        SaveNow();
        int Count() => ((ICollection)Ask("CupTitles", "Of", id, null)!).Count;
        string Files() => string.Join("|", new[] { main, recovery }.Select(f => File.Exists(f) ? Convert.ToBase64String(File.ReadAllBytes(f)) : "none"));
        Same(5, Count(), "titles with everything on, and the Nations Masters off");

        foreach (var setting in new[] { "QPWorldCup", "QualityPlus" })
        {
            Set(Mod, setting, false);
            var before = Files();
            foreach (var wait in Load(slot)) yield return wait;
            Same(5, Count(), $"titles with {setting} off");
            foreach (var wait in PlayerCareerTests.OpenCareer(DataPlayers.Get(id), "Accolades")) yield return wait;
            Check(Table().Contains("Nations Masters, with Sweden"), $"with {setting} off the tables say {Table()}");
            GamePages.Open("home");
            SaveNow();
            Check(before == Files(), $"a save with {setting} off changed the CSWC's files");
            Set(Mod, setting, true);
        }

        Set(Mod, "QPWorldCup", false);
        foreach (var wait in Load(slot, () => File.WriteAllText(main, "{ broken"))) yield return wait;
        Same(5, Count(), "titles from the recovery copy");
        Check(!File.Exists(main + ".unreadable") && File.ReadAllText(main) == "{ broken", "the damaged file was touched");

        var other = Saved(new { Format = 1, World = seed + 1, History = new[] { Edition(0, Seasons.ThisYear - 1, id) } });
        foreach (var (content, what) in new[] { ("{ broken", "two damaged files"), (other, "another world's files") })
        {
            foreach (var wait in Load(slot, () => { File.WriteAllText(main, content); File.WriteAllText(recovery, content); })) yield return wait;
            var before = Files();
            Same(0, Count(), $"titles with {what}");
            SaveNow();
            Check(before == Files(), $"a save changed {what}");
        }

        foreach (var wait in Load(slot, () => { File.Delete(main); File.Delete(recovery); })) yield return wait;
        Same(0, Count(), "titles in a career without a history");
        SaveNow();
        Same("none|none", Files(), "files after saving a career without a history");
    }

    private static DateTime _later;
    private static bool Later(ref DateTime __result)
    {
        __result = _later;
        return false;
    }

    /// <summary>A backup without the events' files was restored, and the files of the career as it went on before are still there. Its next CSWC never counts.</summary>
    private static IEnumerable<Wait> OtherTimeline()
    {
        CupPageTests.SwitchOn();
        var (id, year, main, slot) = (First().Id, Seasons.ThisYear, CupScreens.CupPath, SlotController.CurrentSlot);
        SaveNow();
        var left = Saved(new { Format = 1, World = GlobalValues.WorldSeed, AsOf = new DateTime(year + 1, 1, 15), History = new[] { Edition(0, year - 1, id), Edition(0, year + 1, id) } });
        Set(Mod, "QPWorldCup", false);
        foreach (var wait in Load(slot, () =>
        {
            File.WriteAllText(main, left);
            File.Delete(Path.ChangeExtension(main, ".recovery.json"));
        })) yield return wait;
        int Count() => ((ICollection)Ask("CupTitles", "Of", id, null)!).Count;
        Same(1, Count(), "titles on the day of the backup");

        var clock = new Harmony(Plugin.Id + ".latertitles");
        try
        {
            _later = new DateTime(year + 1, 1, 20); // Past the final and the date of the file.
            clock.Patch(AccessTools.PropertyGetter(Of("WorldCup"), "Today"), prefix: new HarmonyMethod(typeof(InternationalTitleTests), nameof(Later)));
            Same(1, Count(), "titles once the date of the other final has passed");
            Set(Mod, "QPWorldCup", true);
            Check(Ask("WorldCup", "get_Book") != null, "the CSWC is still off");
            Same(1, Count(), "titles after switching the CSWC on");
        }
        finally { clock.UnpatchSelf(); }
    }

    private static IEnumerable<Wait> Email()
    {
        CupPageTests.SwitchOn();
        var (player, plain) = (CareerEmailTests.Mine()[0], CareerEmailTests.Mine()[1]);
        var year = Seasons.ThisYear;
        Give(player.Id, year, ("Big cup", TournamentType.T1, 1, false));
        AddTitles(player.Id);
        Add(Edition(2, year - 1, player.Id));
        Add(Edition(3, year - 1, player.Id));
        Add(Edition(0, year + 5, player.Id, mvp: true)); // After the last day.
        CareerEmailTests.Retire(player);
        CareerEmailTests.Retire(plain);
        foreach (var wait in CareerEmailTests.EndDay()) yield return wait;

        var email = CareerEmailTests.About(player).Single().Email;
        var sentence = $"For Sweden they won the CSWC in {year - 1} and the Nations Masters in {year - 2} and {year - 1}.";
        Check(email.Body.Contains(sentence) && email.Body.Contains("1 MVP award"), $"the letter is: {email.Body}");
        foreach (var name in new[] { "January Cup", "May Cup" })
            Check(email.Body.Contains($"For Sweden they won the {name} in {year - 1}."), $"missing {name} in the letter");
        var other = CareerEmailTests.About(plain).Single().Email;
        Check(!other.Body.Contains("For Sweden"), $"the letter without a title is: {other.Body}");

        foreach (var wait in MvpEmailTests.Open(email)) yield return wait;
        yield return Wait.Pause(1f);
        CheckCard("with the CSWC on");

        Set(Mod, "QPWorldCup", false);
        yield return Wait.Pause(1f);
        CheckCard("with the CSWC off");
        GamePages.Open("home");

        void CheckCard(string when)
        {
            var texts = Active<TMP_Text>().Select(t => t.text).ToArray();
            foreach (var expected in new[] { "1 CSWC", "2 Nations Masters", "1 January Cup", "1 May Cup", $"CSWC {year - 1}, with Sweden", $"Nations Masters {year - 1}, Nations Masters {year - 2}, with Sweden" })
                Check(texts.Contains(expected), $"{when} the card has no \"{expected}\": {string.Join(" | ", texts)}");
            Check(!texts.Any(t => t.Contains($"CSWC {year + 5}")), $"{when} the card has a title from after the last day");
        }
    }
}
