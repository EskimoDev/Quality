using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>The hall of fame and each year's top 20: the cards and the table on the left, and the player who is chosen on the right.</summary>
internal static class HallOfFameTests
{
    private const string Mod = "eskimodev.quality", PageName = "eskimodev.quality.hall-of-fame", BestPlayers = "Best players";

    internal static void Register()
    {
        Tests.BuiltIn("hall of fame: the best players", Mod, () => MadeUp(BestOf));
        Tests.BuiltIn("hall of fame: a year's top 20", Mod, () => MadeUp(YearOf));
        Tests.BuiltIn("hall of fame: choosing a player, and the tabs", Mod, () => MadeUp(Choosing, many: true));
        Tests.BuiltIn("hall of fame: a click on a trophy", Mod, () => MadeUp(TrophyClick));
        Tests.BuiltIn("hall of fame: very long names", Mod, () => MadeUp(LongNames, many: true));
        Tests.BuiltIn("hall of fame: nobody yet, and only two", Mod, FewPlayers);
        Tests.Register("honours: places in this year's tournaments", Mod, Placings);
        TestCommands.Register("hall", "hall <year or best> [place]: opens the Hall of fame on that list, with the player in that place chosen. For pictures.", Show);
    }

    private static IEnumerable<Wait> Show(string[] a)
    {
        if (a.Length == 0 || a[0] != "best" && !int.TryParse(a[0], out _)) throw new TestFailed("give a year, or best");
        var place = 1;
        if (a.Length > 1 && (!int.TryParse(a[1], out place) || place < 1)) throw new TestFailed("give a place from 1");
        foreach (var wait in OpenHall()) yield return wait;
        foreach (var wait in OpenTab(a[0] == "best" ? BestPlayers : a[0])) yield return wait;
        Choose(place);
        yield return Wait.Pause(0.5f);
        TestCommands.Print(string.Join(" | ", Texts(Right).Take(4)));
    }

    // What is on the page

    // The button on the left has the same name as the page.
    private static Transform? Page => Active<RectTransform>().FirstOrDefault(r => r.name == PageName && r.GetComponent<Button>() == null);
    private static Button? SideButton => Active<Button>().FirstOrDefault(b => b.name == PageName);
    internal static RectTransform[] Parts(string name, Component? of = null) =>
        (of ?? Page)?.GetComponentsInChildren<RectTransform>().Where(r => r.name == name).OrderByDescending(r => r.position.y).ThenBy(r => r.position.x).ToArray() ?? Array.Empty<RectTransform>();
    internal static string[] Texts(Component? of) => of == null ? Array.Empty<string>() : of.GetComponentsInChildren<TMP_Text>().Select(t => t.text).ToArray();

    private static string[] Plain(Component? of) => Texts(of).Select(t => Regex.Replace(t, "<[^>]+>", "")).ToArray();
    internal static RectTransform Right => Parts("HallPlayer").SingleOrDefault() ?? throw new TestFailed("nobody is shown on the right");
    private static RectTransform[] Rows => Parts("TableRow");
    private static string Title => MainWindows._instance._nameWindow.text;
    private static RectTransform? CardOf(int place) => Parts("HallCard").FirstOrDefault(c => Plain(c).Contains($"#{place}"));
    private static RectTransform? RowOf(int place) => Rows.FirstOrDefault(r => Plain(r).FirstOrDefault() == $"{place}");

    /// <summary>The nick and the place on the right, which must belong together.</summary>
    internal static void IsChosen(string nick, int place)
    {
        var texts = Plain(Right);
        Check(texts.Contains(nick) && texts.Contains($"#{place}"), $"the right part isn't about #{place} {nick}: {string.Join(" | ", texts.Take(6))}");
        var lit = Rows.Where(r => r.Find("Highlight").gameObject.activeSelf).Select(r => Plain(r)[0]).ToList();
        Same(place > 3 && RowOf(place) != null ? $"{place}" : "", string.Join(", ", lit), "rows that are lit up");
    }

    private static void Click(RectTransform? part, string what) => (part != null ? part.GetComponent<Button>() : throw new TestFailed($"{what} isn't there")).onClick.Invoke();

    /// <summary>Also on another page of the table.</summary>
    private static void Choose(int place)
    {
        if (place > 3 && RowOf(place) == null) TurnTo((place - 4) / 17 + 1);
        Click(place <= 3 ? CardOf(place) : RowOf(place), $"#{place}");
    }

    private static void TurnTo(int page)
    {
        var numbers = Parts("PageNumbers").SingleOrDefault() ?? throw new TestFailed("there are no page numbers");
        if (numbers.GetComponent<Pagination>() is { } game) { game.SetPage(page - 1); return; }
        for (var i = 1; i < page; i++) numbers.Find("Next").GetComponent<Button>().onClick.Invoke();
    }

    internal static IEnumerable<Wait> OpenHall()
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        var button = SideButton ?? throw new TestFailed("there is no Hall of fame button on the left");
        button.onClick.Invoke();
        // Until the next frame draws it, the page still has what an earlier test showed on it.
        yield return Wait.Pause(0f);
        yield return Wait.Until(IsReady, "the hall of fame", 20f);
    }

    private static bool IsReady() => ModPages.IsShown && GamePages.Current == PageName && Parts($"Tab {BestPlayers}").Length == 1 && !Texts(Page).Any(t => t.StartsWith("Still"));

    internal static IEnumerable<Wait> OpenTab(string name)
    {
        var tab = Parts($"Tab {name}").SingleOrDefault() ?? throw new TestFailed($"there is no tab {name}");
        tab.GetComponent<Button>().onClick.Invoke();
        yield return Wait.Pause(0f);
        yield return Wait.Until(() => IsReady() && Title == (name == BestPlayers ? "Hall of fame" : $"Top 20 of {name}"), $"the list {name}", 20f);
    }

    /// <summary>Makes the page count again, as it only does that when something it knows of has changed.</summary>
    internal static void CountAgain()
    {
        Set(Mod, "HallOfFame", false);
        Set(Mod, "HallOfFame", true);
    }

    // Made-up careers

    /// <summary>
    /// Last year gets a made-up top 20 of the club's own players. The first won a Major as its MVP and lost a semi-final, the second won a tier 1
    /// tournament. Everything goes back afterwards.
    /// </summary>
    /// <param name="many">A full top 20 and forty players who won something, so that the best players fill two pages.</param>
    private static IEnumerable<Wait> MadeUp(Func<DataPlayer[], int, IEnumerable<Wait>> run, bool many = false)
    {
        var players = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().Take(5).ToArray();
        if (many)
        {
            var known = players.Select(p => p.Id).ToHashSet();
            players = players.Concat(Experiments.Players().Where(p => !known.Contains(p.Id) && PlayerStatsDatabase.Get(p.Id) != null).Take(35)).ToArray();
            Same(40, players.Length, "players for the lists");
        }
        var (first, second, year) = (players[0], players[1], Seasons.ThisYear - 1);
        var (engine, kept) = (PlayerOfYearEngine.Instance, SeasonArchive.Now);
        var stats = players.Select(p => PlayerStatsDatabase.Get(p.Id) ?? throw new TestFailed($"{p.Nick} has no statistics")).ToArray();
        var honours = stats.Select(s => s._careerHonours).ToArray();
        var before = (engine._topHistory, engine._frozenYear, engine._emailsSent);
        var years = (kept.First, kept.Years);
        try
        {
            stats[0]._careerHonours = Won(("A Major", TournamentType.Major, 1, true), ("Lost final", TournamentType.T1, 2, false), ("Tiny cup", TournamentType.T3, 1, false));
            stats[1]._careerHonours = Won(("Big cup", TournamentType.T1, 1, false));
            // More for each than any real player of a test career has, and fewer from one to the next.
            if (many)
                for (var i = 0; i < stats.Length; i++)
                    stats[i]._careerHonours = Won(Enumerable.Range(0, 60 - i).Select(n => ($"Made-up Major {n + 1}", TournamentType.Major, 1, n == 0)).ToArray());
            var top = new Il2CppSystem.Collections.Generic.List<string>();
            foreach (var player in players.Take(20)) top.Add(player.Id);
            var history = new Il2CppSystem.Collections.Generic.Dictionary<int, Il2CppSystem.Collections.Generic.List<string>>();
            if (many)
            {
                // A year earlier the first two were the other way round, and the last two weren't there.
                var earlier = new Il2CppSystem.Collections.Generic.List<string>();
                foreach (var player in new[] { second, first }.Concat(players.Skip(2).Take(16)).Concat(players.Skip(20).Take(2))) earlier.Add(player.Id);
                history[year - 1] = earlier;
            }
            history[year] = top;
            (engine._topHistory, engine._frozenYear, engine._emailsSent) = (history, year, 20);
            kept.First = year;
            kept.Years = new()
            {
                [year] = new()
                {
                    Teams = { GlobalValues.TeamId }, LineUps = new(),
                    Players =
                    {
                        [first.Id] = "40,1000,900,600,100,80000,700,100,90,120,5,1200,20,300||0",
                        [second.Id] = "50,1000,500,1000,100,60000,600,80,120,90,4,800,20,0||0",
                    },
                    Fourths = new() { new() { Name = "Lost semi-final", Tier = (int)TournamentType.T2, Players = { first.Id } } },
                },
            };
            CountAgain();
            foreach (var wait in run(players, year)) yield return wait;
        }
        finally
        {
            for (var i = 0; i < stats.Length; i++) stats[i]._careerHonours = honours[i];
            (engine._topHistory, engine._frozenYear, engine._emailsSent) = before;
            (kept.First, kept.Years) = years;
            CountAgain();
            GamePages.Open("home");
        }

        Il2CppSystem.Collections.Generic.List<CareerHonour> Won(params (string Name, TournamentType Tier, int Place, bool Mvp)[] all)
        {
            var list = new Il2CppSystem.Collections.Generic.List<CareerHonour>();
            foreach (var (name, tier, place, mvp) in all) list.Add(Win(name, year, tier, place, mvp));
            return list;
        }
    }

    private static CareerHonour Win(string name, int year, TournamentType tier = TournamentType.Major, int place = 1, bool mvp = false) =>
        new() { TournamentId = name, TournamentName = name, LogoKey = "", Year = year, Tier = tier, Place = place, IsMvp = mvp };

    // The tests

    private static IEnumerable<Wait> BestOf(DataPlayer[] players, int year)
    {
        // Give this player enough points to be the first in a developed test career too.
        const int extraTitles = 30;
        var honours = PlayerStatsDatabase.Get(players[0].Id)._careerHonours;
        for (var i = 0; i < extraTitles; i++) honours.Add(Win($"Test Major {i + 1}", year));
        CountAgain();
        foreach (var wait in OpenHall()) yield return wait;
        foreach (var wait in OpenTab(BestPlayers)) yield return wait;
        Check(Parts("HallCard").Length is > 0 and <= 3, $"there are {Parts("HallCard").Length} cards");
        Check(!Rows.Any(r => Plain(r).Contains(players[0].Nick)), "the best player is in the table as well");
        Check(Rows.Length == 0 || Plain(Rows[0])[0] == "4", $"the table starts with {(Rows.Length == 0 ? "" : Plain(Rows[0])[0])}");

        // First in the top 20, a Major, its MVP award, and a season with a rating of 1.20.
        var points = 100 + (1 + extraTitles) * 30 + 40 + 40.0;
        var now = Seasons.Of(players[0].Id, Seasons.ThisYear)?.All ?? default;
        if (now.Maps >= 40) points += Math.Max(0, now.Rating - 1) * 200;
        var card = Plain(CardOf(1));
        Check(card.Contains(players[0].Nick) && card.Contains($"{points:0}"), $"the first card is {string.Join(" | ", card)}, without {players[0].Nick} and {points:0} points");
        IsChosen(players[0].Nick, 1);
        var texts = Plain(Right);
        foreach (var text in new[] { $"{points:0} points", GlobalValues.DataTeam.Name, $"{1 + extraTitles}", $"#1 {year}", "Honours" })
            Check(texts.Contains(text), $"the right part has no \"{text}\": {string.Join(" | ", texts)}");
        if (now.Maps < 40 || now.Rating < 1.2) Check(texts.Any(t => t.StartsWith($"Best season: {year} ") && t.EndsWith("40 maps")), $"the best season isn't {year}: {string.Join(" | ", texts)}");
        Same(6, Parts("Average", Right).Length, "bars of the best season");

        // Only the first titles are drawn until the list is scrolled.
        var results = Parts("HallResult", Right).Length;
        Check(results is > 4 and < 10, $"{results} titles are drawn at once");
        var scroll = Parts("HallResults", Right).Single().GetComponentInChildren<ScrollRect>();
        scroll.verticalNormalizedPosition = 0f;
        yield return Wait.Pause(0.1f);
        Same(1 + extraTitles, Parts("HallResult", Right).Length, "titles after scrolling to the end");

        Click(Parts("HallTrophies").SingleOrDefault(), "the strip with the trophies");
        yield return Wait.Until(() => GamePages.Current == Mod + ".player-career" && Active<TMP_Text>().Any(t => t.text == "Test Major 1"), "the list of what they won", 10f);

        Set(Mod, "HallOfFame", false);
        Check(SideButton == null, "the button on the left stayed with the option off");
        Check(Active<Button>().Any(b => b.name == "tournaments"), "the game's own Tournaments button is gone");
        Set(Mod, "HallOfFame", true);
        Check(SideButton != null, "the button on the left didn't come back");
    }

    private static IEnumerable<Wait> YearOf(DataPlayer[] players, int year)
    {
        foreach (var wait in OpenHall()) yield return wait;
        foreach (var wait in OpenTab($"{year}")) yield return wait;
        Same(3, Parts("HallCard").Length, "cards");
        Same(2, Rows.Length, "rows in the table");
        for (var place = 1; place <= players.Length; place++)
        {
            var part = place <= 3 ? CardOf(place) : RowOf(place);
            Check(Plain(part).Contains(players[place - 1].Nick), $"#{place} says {string.Join(" | ", Plain(part))}");
        }
        Check(!Texts(Page).Any(t => t.StartsWith("vs ")), "the first year is compared with one that has no top 20");
        Check(Plain(CardOf(1)).Contains("1.20"), $"the first card has no rating: {string.Join(" | ", Plain(CardOf(1)))}");

        IsChosen(players[0].Nick, 1);
        var texts = Plain(Right);
        foreach (var text in new[] { GlobalValues.DataTeam.Name, $"Results of {year}", "A Major", "1st", "Lost final", "2nd", "Lost semi-final", "3rd-4th", "0.90", $"{0.4:P0}", "80", $"{0.7:P0}", "1.50", "1.20" })
            Check(texts.Contains(text), $"the right part has no \"{text}\": {string.Join(" | ", texts)}");
        Check(texts.Any(t => t.EndsWith($", age {year - players[0].BirthDate.Year}")), $"the age that year is missing: {string.Join(" | ", texts)}");
        Check(!texts.Any(t => t.Contains("Tiny cup")), "a tier 3 tournament is in the results");
        Same(6, Parts("Average", Right).Length, "marks at the average");
        var kills = Parts("Average", Right)[1]; // The rating comes first.
        Check(Mathf.Abs(kills.anchoredPosition.x / kills.parent.GetComponent<RectTransform>().rect.width - 0.5f) < 0.02f, "the average for kills isn't halfway between the lowest and highest");

        Choose(2);
        IsChosen(players[1].Nick, 2);
        Check(Plain(Right).Contains("Big cup") && !Plain(Right).Contains("A Major"), "the results on the right aren't the second player's");
        // Nothing is known about this one's season.
        Choose(4);
        IsChosen(players[3].Nick, 4);
        Check(Plain(Right).Contains("No numbers for this year.") && !Plain(RowOf(4)).Any(t => t.StartsWith("0.")), "numbers are shown that aren't known");

        // Third place's email hasn't been sent yet, so nobody may see who is above it.
        PlayerOfYearEngine.Instance._emailsSent = 17;
        foreach (var wait in OpenHall()) yield return wait;
        foreach (var wait in OpenTab(BestPlayers)) yield return wait;
        foreach (var wait in OpenTab($"{year}")) yield return wait;
        Same(0, Parts("HallCard").Length, "cards before the emails about the first three");
        Same(2, Rows.Length, "players who are announced");
        IsChosen(players[3].Nick, 4);
        Check(!Plain(Page).Any(t => t is "#1" or "#2" or "#3"), "the page gives away the winner");
    }

    private static IEnumerable<Wait> Choosing(DataPlayer[] players, int year)
    {
        foreach (var wait in OpenHall()) yield return wait;
        foreach (var wait in OpenTab(BestPlayers)) yield return wait;
        var began = Time.realtimeSinceStartup;
        foreach (var wait in OpenTab($"{year}")) yield return wait;
        Runner.Timing($"hall year {(Time.realtimeSinceStartup - began) * 1000f:F0}ms");
        Same(17, Rows.Length, "rows for #4 to #20");
        for (var place = 1; place <= 20; place++)
            Check(Plain(place <= 3 ? CardOf(place) : RowOf(place)).Contains(players[place - 1].Nick), $"{players[place - 1].Nick} isn't #{place}");
        Check(Texts(Page).Contains($"vs {year - 1}"), "the year isn't compared with the one before");
        Check(Plain(RowOf(4)).Contains("=") && Plain(RowOf(20)).Contains("new"), $"the changes are wrong: {string.Join(" | ", Plain(RowOf(4)))} and {string.Join(" | ", Plain(RowOf(20)))}");
        IsChosen(players[0].Nick, 1);
        Check(Plain(Right).Contains($"#2 in {year - 1}") && Parts("Arrow up", Right).Length == 1, "the right part doesn't say that the first went up from #2");
        Choose(9);
        IsChosen(players[8].Nick, 9);

        foreach (var wait in OpenTab($"{year - 1}")) yield return wait;
        IsChosen(players[1].Nick, 1);

        began = Time.realtimeSinceStartup;
        foreach (var wait in OpenTab(BestPlayers)) yield return wait;
        Runner.Timing($"hall best {(Time.realtimeSinceStartup - began) * 1000f:F0}ms");
        Check(Texts(Page).Contains("30 players"), "the page doesn't say that there are 30 players");
        IsChosen(players[0].Nick, 1);
        var table = Parts("Table").Single();
        var row = RowOf(12) ?? throw new TestFailed("#12 isn't in the table");
        var second = PointsOn(RowOf(5)!);
        Check(second >= PointsOn(row) && PointsOn(row) >= PointsOn(RowOf(20)!), "the table isn't in the order of the points");

        var watch = System.Diagnostics.Stopwatch.StartNew();
        Click(row, "#12");
        Runner.Timing($"hall choose {watch.Elapsed.TotalMilliseconds:F1}ms");
        CheckSame(12);
        Check(table != null && row != null && Parts("Table").Single() == table, "a click drew the table again");
        Click(CardOf(2), "#2");
        CheckSame(2);

        TurnTo(2);
        yield return Wait.Pause(0f);
        Same(10, Rows.Length, "rows on the second page");
        IsChosen(Plain(CardOf(2)).First(t => players.Any(p => p.Nick == t)), 2);
        Click(RowOf(25), "#25");
        CheckSame(25);

        // The page is as it was after coming back from the player's own.
        var nick = NickOf(RowOf(25)!);
        PressMore();
        yield return Wait.Until(() => MainWindows._instance._currentWindowParams?.TryCast<DataPlayer>()?.Nick == nick, $"the page of {nick}", 10f);
        MainWindows._instance.GoBack();
        yield return Wait.Pause(0f);
        yield return Wait.Until(IsReady, "the hall of fame again", 10f);
        IsChosen(nick, 25);

        // The best place of each on their medal: 18th and 4th in both years, the first, and one who was never there, with a faded medal.
        foreach (var (index, number) in new[] { (17, "18"), (3, "4"), (0, ""), (22, "") })
            foreach (var wait in Medal(index, number)) yield return wait;

        IEnumerable<Wait> Medal(int index, string number)
        {
            var who = players[index].Nick;
            if (!Rows.Concat(Parts("HallCard")).Any(r => Plain(r).Contains(who))) TurnTo(Rows.Any(r => Plain(r).FirstOrDefault() == "4") ? 2 : 1);
            yield return Wait.Pause(0f);
            Click(Rows.Concat(Parts("HallCard")).FirstOrDefault(r => Plain(r).Contains(who)), who);
            yield return Wait.Pause(0.2f);
            // The first picture of the strip is the top 20's.
            var strip = Parts("HallTrophies", Right).Single();
            var medal = strip.GetComponentsInChildren<Image>().Where(i => i.name == "Picture" && i.sprite != null).OrderBy(i => i.transform.position.x).First();
            TopPlayerEmailTests.CheckNumber(medal, number, who);
        }

        void CheckSame(int place)
        {
            var part = place <= 3 ? CardOf(place)! : RowOf(place)!;
            IsChosen(NickOf(part), place);
            var points = place <= 3 ? double.Parse(Plain(part).Last(t => Regex.IsMatch(t, @"^\d+$"))) : PointsOn(part);
            Check(Plain(Right).Contains($"{points:0} points"), $"the points of #{place} are different on the right");
        }
        string NickOf(RectTransform part) => Plain(part).First(t => players.Any(p => p.Nick == t));
        static double PointsOn(RectTransform row) => double.Parse(Plain(row)[3]); // After the place and two lines about the player.
        static void PressMore() => Right.GetComponentsInChildren<Button>().First(b => b.name == "More info").onClick.Invoke();
    }

    /// <summary>With the mouse on the picture itself, for a player who isn't the first one shown.</summary>
    private static IEnumerable<Wait> TrophyClick(DataPlayer[] players, int year)
    {
        foreach (var on in new[] { true, false })
        {
            Set(Mod, "PlayerCareer", on);
            foreach (var wait in OpenHall()) yield return wait;
            foreach (var wait in OpenTab($"{year}")) yield return wait;
            Choose(2);
            yield return Wait.Pause(0.2f);
            IsChosen(players[1].Nick, 2);
            var strip = Parts("HallTrophies").Single();
            var pictures = Parts("Picture", strip).OrderBy(p => p.position.x).ToArray();
            Same(4, pictures.Length, "pictures for MVP, Majors, tier 1 and tier 2");
            NativeTests.Press(strip, on: pictures[2]);
            if (on)
            {
                yield return Wait.Until(() => GamePages.Current == Mod + ".player-career" && Active<TMP_Text>().Any(t => t.text == "Big cup"), "the accolades after a click on a trophy", 10f);
                Check(!Active<TMP_Text>().Any(t => t.text == "A Major"), "the accolades are the first player's");
            }
            else yield return Wait.Until(() => Active<Player>().Any(p => p._player?.Id == players[1].Id), "the player's own page with Player career off", 10f);
        }
    }

    /// <summary>In the made-up language, where every text is a third longer too.</summary>
    private static IEnumerable<Wait> LongNames(DataPlayer[] players, int year)
    {
        const string text = "Wolfeschlegelsteinhausenbergerdorff";
        var names = players.Select(p => (p.Nick, p.Name, p.Surname)).ToArray();
        var language = Translations.Language;
        try
        {
            foreach (var player in players) (player.Nick, player.Name, player.Surname) = ($"{text}{text}", text, text);
            foreach (var player in players.Take(3)) PlayerStatsDatabase.Get(player.Id)._careerHonours.Insert(0, Win($"{text} {text} {text}", year));
            CountAgain();
            foreach (var wait in OpenHall()) yield return wait;
            foreach (var pretend in new[] { false, true })
                foreach (var tab in new[] { $"{year}", BestPlayers })
                {
                    foreach (var wait in OpenTab(tab)) yield return wait;
                    if (pretend)
                    {
                        Translations.Language = Translations.Pretend;
                        ModPages.All.First(p => p.Name == PageName).Refresh();
                        yield return Wait.Pause(0.1f);
                    }
                    foreach (var place in new[] { 1, 5 })
                    {
                        Choose(place);
                        yield return Wait.Pause(0f);
                        CheckLayout($"{tab} with #{place} chosen{(pretend ? ", longer texts" : "")}");
                    }
                    Translations.Language = language;
                    ModPages.All.First(p => p.Name == PageName).Refresh();
                    yield return Wait.Pause(0f);
                }
        }
        finally
        {
            Translations.Language = language;
            for (var i = 0; i < players.Length; i++) (players[i].Nick, players[i].Name, players[i].Surname) = names[i];
        }
    }

    /// <summary>No letters outside the page or their card, row or box, and none on top of others.</summary>
    private static void CheckLayout(string where)
    {
        const float slack = 3f;
        var page = Parts("Content").First(c => c.parent == Page);
        var texts = page.GetComponentsInChildren<TMP_Text>().Where(t => t.isActiveAndEnabled && !string.IsNullOrWhiteSpace(t.text) && t.GetComponentInParent<ScrollRect>() == null).Select(t => (Text: t, At: Letters(t))).ToList();
        foreach (var (text, at) in texts)
        {
            Check(Holds(page.rect, at), $"\"{text.text}\" at {at} leaves the page on {where}");
            for (var box = text.transform.parent; box != page; box = box.parent)
                if (box.name is "HallCard" or "TableRow" or "HallTrophies" or "HallResults" or "HallSeason" or "HallPlayer" && box.GetComponent<RectTransform>() is var rect)
                    Check(Holds(On(rect, rect.rect.min, rect.rect.max), at), $"\"{text.text}\" at {at} goes over the edge of {box.name} on {where}");
        }
        for (var i = 0; i < texts.Count; i++)
            foreach (var other in texts.Skip(i + 1))
                Check(!Meet(texts[i].At, other.At), $"\"{texts[i].Text.text}\" at {texts[i].At} and \"{other.Text.text}\" at {other.At} overlap on {where}");

        bool Meet(Rect a, Rect b) => Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin) > slack && Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin) > slack;
        bool Holds(Rect box, Rect part) => part.xMin >= box.xMin - slack && part.xMax <= box.xMax + slack && part.yMin >= box.yMin - slack && part.yMax <= box.yMax + slack;
        Rect On(RectTransform part, Vector2 min, Vector2 max)
        {
            var (a, b) = (page.InverseTransformPoint(part.TransformPoint(new Vector3(min.x, min.y, 0f))), page.InverseTransformPoint(part.TransformPoint(new Vector3(max.x, max.y, 0f))));
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        // The box of a text is much higher than its letters.
        Rect Letters(TMP_Text text)
        {
            text.ForceMeshUpdate(false, false);
            var info = text.textInfo;
            var (min, max) = (new Vector2(float.MaxValue, float.MaxValue), new Vector2(float.MinValue, float.MinValue));
            for (var i = 0; i < info.characterCount; i++)
            {
                var letter = info.characterInfo[i];
                if (!letter.isVisible) continue;
                min = new Vector2(Mathf.Min(min.x, letter.bottomLeft.x), Mathf.Min(min.y, letter.bottomLeft.y));
                max = new Vector2(Mathf.Max(max.x, letter.topRight.x), Mathf.Max(max.y, letter.topRight.y));
            }
            Check(min.x <= max.x, $"\"{text.text}\" has no letters to see on {where}");
            return On(text.rectTransform, min, max);
        }
    }

    /// <summary>Everyone's honours are taken away, and then two players get one each.</summary>
    private static IEnumerable<Wait> FewPlayers()
    {
        var all = PlayerStatsDatabase.List.Cast<Il2CppSystem.Collections.Generic.List<EntityStats>>().Snapshot().Where(s => s?._careerHonours is { Count: > 0 }).Select(s => (Stats: s, Honours: s._careerHonours)).ToList();
        var two = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().Take(2).Select(p => (Player: p, Stats: PlayerStatsDatabase.Get(p.Id) ?? throw new TestFailed($"{p.Nick} has no statistics"))).ToArray();
        var own = two.Select(p => p.Stats._careerHonours).ToArray();
        var engine = PlayerOfYearEngine.Instance;
        var history = engine._topHistory;
        try
        {
            foreach (var (stats, _) in all) stats._careerHonours = new();
            engine._topHistory = new();
            CountAgain();
            foreach (var wait in OpenHall()) yield return wait;
            Check(Texts(Page).Any(t => t.StartsWith("Nobody has won anything yet.")), $"the empty page says {string.Join(" | ", Texts(Page))}");
            Same(0, Parts("HallCard").Length + Parts("Table").Length + Parts("HallPlayer").Length, "cards, tables and players on an empty page");
            Same(1, Parts("Tabs").Length, "rows of tabs without a finished year");

            for (var i = 0; i < two.Length; i++)
            {
                var honours = new Il2CppSystem.Collections.Generic.List<CareerHonour>();
                for (var n = 0; n < 40 - 20 * i; n++) honours.Add(Win($"Cup {n + 1}", Seasons.ThisYear));
                two[i].Stats._careerHonours = honours;
            }
            CountAgain();
            foreach (var wait in OpenHall()) yield return wait;
            Same(2, Parts("HallCard").Length, "cards for two players");
            Same(0, Parts("Table").Length, "tables for two players");
            Check(Texts(Page).Contains("2 players"), "the page doesn't say that there are two players");
            for (var place = 1; place <= 2; place++)
            {
                Click(CardOf(place), $"#{place}");
                IsChosen(two[place - 1].Player.Nick, place);
            }
        }
        finally
        {
            for (var i = 0; i < two.Length; i++) two[i].Stats._careerHonours = own[i];
            foreach (var (stats, honours) in all) stats._careerHonours = honours;
            engine._topHistory = history;
            CountAgain();
            GamePages.Open("home");
        }
    }

    /// <summary>Compares with what the game's own tournaments say, for everyone who finished in the first four this year.</summary>
    private static IEnumerable<Wait> Placings()
    {
        foreach (var wait in StatsTests.Played(_ => { }, toTheEnd: true)) yield return wait;
        var today = new DateTime(GlobalValues.CurrentDate.Ticks);
        var (seen, fourths) = (0, 0);
        foreach (var tournament in Ratings.Tournaments(new(today.Year, 1, 1), today))
        {
            if (tournament.State != TournamentState.Finished || tournament.DateEnd.Year != today.Year || tournament.Tier is not (TournamentType.Major or TournamentType.T1 or TournamentType.T2)) continue;
            foreach (var player in tournament.PlayersStats)
            {
                if (player.Value is not { Place: >= 1 and <= 4 } part) continue;
                seen++;
                if (part.Place == 4) fourths++;
                Check(Honours.Placings(player.Key, today.Year).Any(p => p.Place == part.Place && p.Tournament == tournament.Name && p.Tier == tournament.Tier),
                    $"{DataPlayers.Get(player.Key)?.Nick} finished {part.Place} in {tournament.Name}, but it isn't in the list");
            }
        }
        SkipIf(seen == 0, "no tournament from tier 2 up has finished this year");
        Check(fourths > 0, "nobody finished fourth");
    }
}
