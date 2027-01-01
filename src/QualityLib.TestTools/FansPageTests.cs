using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.FanTests;
using static QualityLib.TestTools.PlayerCareerTests;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.SponsorDealTests;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>The Fans page of QP Finances. The money in the books and the fans who really leave decide whether its numbers are right.</summary>
internal static class FansPageTests
{
    private const string PageName = "eskimodev.quality.fans", Usage = "fanspage [example|new|cost]";

    internal static void Register()
    {
        TestCommands.Register("fanspage", Usage + ": switches QP Finances on and opens the Fans page. With example, a year with a title, a star who leaves and comes back, and a slump passes first. new is for a career without a count. cost: how long drawing it takes after such a year, without the first time. Changes the open career, but doesn't save it.", Command);
        Test("comes and goes", ComesAndGoes);
        Test("before the first count", BeforeCount);
        Test("a day passes while it is open", DayPasses);
        Test("shows what they really pay", Pays);
        Test("shows starter banners", StarterBanners);
        Test("a star takes as many as it says", StarLeaves);
        Test("a whole year", WholeYear);
        Test("months are saved", Saved);
        Test("draws in time", Cost);

        static void Test(string name, Func<IEnumerable<Wait>> run) => Tests.BuiltIn("finances page fans " + name, Mod, () => LoanContractDateTests.WithCleanCareer(() => NotCounted(run)), fresh: true);
    }

    private static IEnumerable<Wait> Command(string[] words)
    {
        Check(InCareer && (words.Length == 0 || words.Length == 1 && words[0] is "example" or "new" or "cost"), "open a test career first, then use " + Usage);
        ModMenu.Close();
        if (words.Length == 1 && words[0] == "cost")
        {
            foreach (var wait in Cost()) yield return wait;
            yield break;
        }
        On();
        if (words.Length == 1 && words[0] == "example")
        {
            Year();
            foreach (var date in Active<DateController>()) date.UpdateDate(); // The year passed without the game's own days.
        }
        foreach (var wait in Visit()) yield return wait;
        if (words.Length == 1 && words[0] == "new") Check(Dots() == 0, "the fans of this career were counted already, so use fresh before it");
    }

    /// <summary>The first count, and then twelve months in which everything happens that moves fans.</summary>
    private static (DataPlayer Star, string Title) Year()
    {
        var title = "";
        var club = GlobalValues.DataTeam;
        var star = Best();
        var rival = DataTeams.ERSTable().Snapshot().First(t => t.Id != club.Id && !t.IsAcademy);
        ToThe(1);
        for (var month = 1; month <= 12; month++)
        {
            star.PrRating = 96;
            if (month == 2) title = Win(club);
            if (month == 3) Leave(star);
            if (month == 5)
            {
                club.MainSquad.Add(star.Id);
                club.FullSquad.Add(star.Id);
            }
            // Nobody watches from the sixth to the ninth month. Many do after it, so that there is only one slump.
            if (month is <= 5 or >= 10) MatchStorage.Add(Match(club, rival, TypeMatch.GROUP, month <= 5 ? 20_000_000 : 100_000_000));
            ToThe(1);
        }
        return (star, title);
    }

    private static DataPlayer Best() => GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().OrderByDescending(p => p.PrRating).First();

    private static void Leave(DataPlayer player)
    {
        GlobalValues.DataTeam.MainSquad.Remove(player.Id);
        GlobalValues.DataTeam.FullSquad.Remove(player.Id);
    }

    // The page

    private static Button? MenuButton() => Active<Button>().FirstOrDefault(b => b.name == PageName);

    private static RectTransform[] Parts(string start) => Active<RectTransform>().Where(r => r.name.StartsWith(start)).ToArray();
    internal static string[] TextsOf(string part) => Texts(Parts(part).FirstOrDefault(r => r.name == part) ?? throw new TestFailed($"there is no {part} on the page"));
    internal static int Dots() => Parts("Fans dot").Length;

    internal static long Number(string text) => long.Parse("0" + new string(text.Where(char.IsDigit).ToArray()));

    internal static IEnumerable<Wait> Visit()
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        (MenuButton() ?? throw new TestFailed("there is no Fans on the left")).onClick.Invoke();
        yield return PageReady(PageName, 0.5f);
        yield return Wait.Until(() => Parts("Fans hero").Length == 1, "the Fans page", 10f);
    }

    // The tests

    private static IEnumerable<Wait> ComesAndGoes()
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        Check(MenuButton() == null, "Fans is on the left with the option off");
        On();
        foreach (var wait in Visit()) yield return wait;
        var others = Active<Button>().Where(b => b.transform.parent == MenuButton()!.transform.parent).OrderBy(b => b.transform.GetSiblingIndex()).Select(b => b.name).ToList();
        Same("finances", others[others.IndexOf(PageName) - 1], "the button above Fans");
        Set(Mod, "QPFinances", false);
        yield return Wait.Pause(0.5f);
        Check(MenuButton() == null, "Fans stays on the left after switching off");
        Check(Parts("Fans hero").Length == 0, "the open page still shows fans after switching off");
        Same(0, Parts("Fans player ").Length, "starter banners after switching off");
    }

    private static IEnumerable<Wait> BeforeCount()
    {
        On();
        foreach (var wait in Visit()) yield return wait;
        var next = new DateTime(Now.Year, Now.Month, 1).AddMonths(1);
        Check(TextsOf("Fans curve").Any(t => t.Contains($"1 {next:MMMM}", StringComparison.OrdinalIgnoreCase)), $"the page says {string.Join(" | ", TextsOf("Fans curve"))}");
        Same(0, Dots(), "dots before the first count");
        var month = Now;
        ToThe(1);
        Same(next, Now, "the day of the first count");
        foreach (var wait in Visit()) yield return wait;
        Check(Dots() > 0, "there is no curve after the first count");
        Check(Texts(Parts("Fans hero")[0].parent).Any(t => t == $"Since {month:MMMM}"), "the page doesn't say since when it counts");
    }

    private static IEnumerable<Wait> DayPasses()
    {
        On();
        while (Now.AddDays(1).Day != 1) NextDay();
        foreach (var wait in Visit()) yield return wait;
        Same(0, Dots(), "dots before the first count");
        // The game changes the date some frames before the day is done, and the page is drawn in between.
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        yield return Wait.Pause(0.3f);
        DayAdvance.HasBegun();
        yield return Wait.Pause(0.3f);
        Check(Dots() > 0, "the open page doesn't show the count of the day that began");
    }

    private static IEnumerable<Wait> Pays()
    {
        Famous();
        On();
        ToThe(1);
        ToThe(1); // Only a whole month pays everything.
        var sold = OneSale();
        foreach (var wait in Visit()) yield return wait;
        var sums = TextsOf("Fans pay").Where(t => t.StartsWith("$")).Select(Number).ToList();
        Same(3, sums.Count, "sums on the page");
        Same(sold, sums[0], "what fans pay in a month");
        Same(sums[0], sums[1] + sums[2], "what loyal and casual fans pay together");
    }

    private static IEnumerable<Wait> StarterBanners()
    {
        var club = GlobalValues.DataTeam;
        var starters = club.GetMainSquadPlayers().Snapshot().ToArray();
        Same(5, starters.Length, "starters in the test career");
        foreach (var player in starters) player.PrRating = 78;
        var (star, missing) = (starters[0], starters[1]);
        star.PrRating = missing.PrRating = 96;
        star.Nick = "Wonderkid_07";
        (missing.PhotoKey, missing.IsCustomPhoto) = ("test-no-photo", true);
        On();
        foreach (var wait in Visit()) yield return wait;

        var banners = Parts("Fans player ");
        Same(5, banners.Length, "starter banners");
        var names = banners.SelectMany(b => Texts(b)).ToArray();
        foreach (var player in starters)
        {
            var nick = player.Nick.ToUpperInvariant();
            var texts = TextsOf($"Fans player {player.Id}");
            Same(1, names.Count(text => text.Equals(nick, StringComparison.OrdinalIgnoreCase)), $"names for {nick}");
            Check(texts.Contains(nick), $"{nick} is on another banner");
            Check(texts.Contains($"Fame {player.PrRating}"), $"{nick} has no fame line");
            if (player.PrRating == 78) Check(texts.Contains("Not famous enough yet"), $"{nick} has no low fame note");
        }
        var lead = banners.Single(b => b.name == $"Fans player {star.Id}");
        Check(banners.Where(b => b != lead).All(b => b.rect.width < lead.rect.width && b.rect.height < lead.rect.height), "the first of the tied stars doesn't have the largest banner");
        var portrait = banners.Single(b => b.name == $"Fans player {missing.Id}").GetComponentsInChildren<ImageLoader>()
            .Single(p => p._type == ImageLoaderType.PLAYER && p._link == missing.Id);
        Check(portrait.loadedDefault && portrait.GetComponent<Image>().sprite != null, "the player without a photo has no silhouette");
        Same(4, portrait.GetComponentsInChildren<Image>().Count(image => image.sprite != null), "layers of the silhouette");
        var art = banners.SelectMany(b => b.GetComponentsInChildren<Image>()).Where(image => image.GetComponentInParent<ImageLoader>() == null);
        Check(!art.Any(image => image.sprite != null && image.sprite.rect.size == new Vector2(168f, 186f)), "a drawn shirt is still on a banner");

        club.MainSquad.Remove(starters[^1].Id);
        foreach (var wait in Visit()) yield return wait;
        Same(4, Parts("Fans player ").Length, "banners after removing a starter");
        Parts($"Fans player {star.Id}").Single().GetComponent<Button>().onClick.Invoke();
        yield return Wait.Until(() => Active<Player>().Any(p => p._player?.Id == star.Id), "the player opened from the banner", 10f);
    }

    private static IEnumerable<Wait> StarLeaves()
    {
        Famous();
        var star = Best();
        star.PrRating = 100;
        On();
        ToThe(1);
        ToThe(1);
        foreach (var wait in Visit()) yield return wait;
        Same(5, Parts("Fans player ").Length, "starters on the page");
        var brings = Number(TextsOf($"Fans player {star.Id}").First(t => t.StartsWith("Brings ")));
        Check(brings > 1000, $"{star.Nick} with a fame of {star.PrRating} brings {brings}");
        Leave(star);
        ToThe(1);
        foreach (var wait in Visit()) yield return wait;
        var mark = Parts("Fans mark").Select(m => Texts(m)).FirstOrDefault(m => m.Contains($"{star.Nick} leaves")) ?? throw new TestFailed("the curve doesn't say that the star left");
        Same(brings, Number(mark[1]), "fans who left with the star");
    }

    private static IEnumerable<Wait> WholeYear()
    {
        Famous();
        On();
        var (star, title) = Year();
        foreach (var wait in Visit()) yield return wait;
        Check(Texts(Parts("Fans hero")[0].parent).Contains("The last twelve months"), "the page doesn't say that it shows a year");
        Same(13, TextsOf("Fans curve").Count(t => t.Length == 3 && t.All(char.IsLetter)), "names of months");
        var marks = Parts("Fans mark").Select(m => Texts(m)[0]).ToList();
        Check(Dots() is 4 or 5, $"{Dots()} dots on the curve"); // The last month has a white one if it has no mark.
        foreach (var words in new[] { $"{title} won", $"{star.Nick} leaves", $"{star.Nick} signs", "Fewer viewers" }) Check(marks.Contains(words), $"{words} is missing, there is {string.Join(", ", marks)}");
        // Money that waits for a budget puts a red mark beside Finances, the button that Fans is copied from.
        var finances = Active<Button>().First(b => b.name == "finances" && b.transform.parent == MenuButton()!.transform.parent);
        var red = finances.GetComponentsInChildren<Indicator>(true).Select(i => i._container).FirstOrDefault(c => c != null && c.activeInHierarchy) ?? throw new TestFailed("Finances has no red mark after a year of income");
        int Named(Button button) => button.GetComponentsInChildren<RectTransform>().Count(r => r.name == red.name); // Other parts may have the same name.
        Same(Named(finances) - 1, Named(MenuButton()!), $"parts called {red.name} on Fans, without the red mark of Finances");
        // A month more, and the first one is gone.
        ToThe(1);
        foreach (var wait in Visit()) yield return wait;
        Same(13, TextsOf("Fans curve").Count(t => t.Length == 3 && t.All(char.IsLetter)), "names of months a month later");
    }

    private static IEnumerable<Wait> Saved()
    {
        Famous();
        On();
        ToThe(1);
        NextDay();
        var title = Win(GlobalValues.DataTeam);
        ToThe(1);
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        foreach (var wait in Visit()) yield return wait;
        Check(TextsOf("Fans curve").Contains($"{title} won"), "the title is gone after loading");

        // As Quality wrote it before there was this page.
        foreach (var wait in Load(SlotController.CurrentSlot, () =>
        {
            var file = JsonNode.Parse(File.ReadAllText(FileHere))!;
            Check(file.AsObject().Remove("History"), "the months aren't in the file");
            File.WriteAllText(FileHere, file.ToJsonString());
        })) yield return wait;
        foreach (var wait in Visit()) yield return wait;
        Same(0, Dots(), "dots with an older file");
        ToThe(1);
        foreach (var wait in Visit()) yield return wait;
        Check(Dots() > 0, "an older file gets no curve after the next count");
    }

    private static IEnumerable<Wait> Cost()
    {
        Famous();
        On();
        Year();
        foreach (var wait in Visit()) yield return wait;
        foreach (var wait in SponsorsPageTests.InTime("FansPage", "The Fans page", Visit)) yield return wait;
    }
}
