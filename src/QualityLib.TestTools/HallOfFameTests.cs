using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>The hall of fame, the cards of a yearly top 20, and the game's email about it.</summary>
internal static class HallOfFameTests
{
    private const string Mod = "eskimodev.quality", PageName = "eskimodev.quality.hall-of-fame", MailButton = "eskimodev.quality.Top 20";

    internal static void Register()
    {
        Tests.BuiltIn("hall of fame: the best players", Mod, Best);
        Tests.BuiltIn("hall of fame: a year's top 20", Mod, Cards);
        Tests.BuiltIn("hall of fame: the top 20 email", Mod, Email);
        Tests.Register("honours: places in this year's tournaments", Mod, Placings);
    }

    // The button on the left has the same name as the page.
    private static Transform? Page => Active<RectTransform>().FirstOrDefault(r => r.name == PageName && r.GetComponent<Button>() == null);
    private static Button? SideButton => Active<Button>().FirstOrDefault(b => b.name == PageName);
    internal static RectTransform[] Parts(string name, Component? of = null) =>
        (of ?? Page)?.GetComponentsInChildren<RectTransform>().Where(r => r.name == name).OrderByDescending(r => r.position.y).ToArray() ?? Array.Empty<RectTransform>();
    internal static string[] Texts(Component? of) => of == null ? Array.Empty<string>() : of.GetComponentsInChildren<TMP_Text>().Select(t => t.text).ToArray();

    /// <summary>
    /// Last year gets a made-up top 20 of the club's own players. The first won a Major as its MVP and lost a semi-final, the second won a tier 1
    /// tournament. Everything goes back afterwards.
    /// </summary>
    private static IEnumerable<Wait> MadeUp(Func<DataPlayer[], int, IEnumerable<Wait>> run)
    {
        var players = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().Take(5).ToArray();
        var (first, second, year) = (players[0], players[1], Seasons.ThisYear - 1);
        var (engine, kept) = (PlayerOfYearEngine.Instance, SeasonArchive.Now);
        var stats = new[] { first, second }.Select(p => PlayerStatsDatabase.Get(p.Id) ?? throw new TestFailed($"{p.Nick} has no statistics")).ToArray();
        var honours = stats.Select(s => s._careerHonours).ToArray();
        var before = (engine._topHistory, engine._frozenYear, engine._emailsSent);
        var years = (kept.First, kept.Years);
        try
        {
            stats[0]._careerHonours = Won(("A Major", TournamentType.Major, 1, true), ("Lost final", TournamentType.T1, 2, false), ("Tiny cup", TournamentType.T3, 1, false));
            stats[1]._careerHonours = Won(("Big cup", TournamentType.T1, 1, false));
            var top = new Il2CppSystem.Collections.Generic.List<string>();
            foreach (var player in players) top.Add(player.Id);
            var history = new Il2CppSystem.Collections.Generic.Dictionary<int, Il2CppSystem.Collections.Generic.List<string>>();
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
            foreach (var wait in run(players, year)) yield return wait;
        }
        finally
        {
            for (var i = 0; i < stats.Length; i++) stats[i]._careerHonours = honours[i];
            (engine._topHistory, engine._frozenYear, engine._emailsSent) = before;
            (kept.First, kept.Years) = years;
            GamePages.Open("home");
        }

        Il2CppSystem.Collections.Generic.List<CareerHonour> Won(params (string Name, TournamentType Tier, int Place, bool Mvp)[] all)
        {
            var list = new Il2CppSystem.Collections.Generic.List<CareerHonour>();
            foreach (var (name, tier, place, mvp) in all)
                list.Add(new CareerHonour { TournamentId = name, TournamentName = name, LogoKey = "", Year = year, Tier = tier, Place = place, IsMvp = mvp });
            return list;
        }
    }

    internal static IEnumerable<Wait> OpenHall()
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        var button = SideButton ?? throw new TestFailed("there is no Hall of fame button on the left");
        button.onClick.Invoke();
        // Until the next frame draws it, the page still has what an earlier test showed on it.
        yield return Wait.Until(() => ModPages.IsShown && GamePages.Current == PageName && Parts("Dropdown").Length == 1 && !Texts(Page).Any(t => t.StartsWith("Still")), "the hall of fame", 20f);
    }

    private static IEnumerable<Wait> Best() => MadeUp(BestOf);

    private static IEnumerable<Wait> BestOf(DataPlayer[] players, int year)
    {
        // Give this player enough points to reach the table in a developed test career too.
        const int extraTitles = 30;
        var honours = PlayerStatsDatabase.Get(players[0].Id)._careerHonours;
        for (var i = 0; i < extraTitles; i++)
            honours.Add(new CareerHonour { TournamentId = $"test-major-{i}", TournamentName = $"Test Major {i + 1}", LogoKey = "", Year = year, Tier = TournamentType.Major, Place = 1 });
        Set(Mod, "HallOfFame", false);
        Set(Mod, "HallOfFame", true);
        foreach (var wait in OpenHall()) yield return wait;
        var field = Parts("Dropdown").Single().GetComponent<StyledDropdown>();
        if (field.value != 0) field.SelectOption(0);
        // The page can still show the five cards of a year for a moment.
        yield return Wait.Until(() => Parts("Card").Length is > 0 and <= 3 && !Texts(Page).Any(t => t.StartsWith("Still")), "the best players, with at most three large cards", 20f);
        var cards = Parts("Card");
        var row = Texts(cards[0]);
        Check(row.Contains($"#1 {players[0].Nick}"), $"the first card is {string.Join(" | ", row)}");
        Check(!Parts("Row").Any(r => Texts(r).Contains(players[0].Nick)), "the best player is in the list below as well");
        // First in the top 20, a Major, its MVP award, and a season with a rating of 1.20.
        var points = 100 + (1 + extraTitles) * 30 + 40 + 40.0;
        var now = Seasons.Of(players[0].Id, Seasons.ThisYear)?.All ?? default;
        if (now.Maps >= 40) points += Math.Max(0, now.Rating - 1) * 200;
        Check(row.Contains($"{points:0}"), $"the best player's row is {string.Join(" | ", row)}, without {points:0} points");
        Check(row.Any(t => t.StartsWith($"Top 20: #1 in {year}")) && row.Any(t => t.StartsWith("Majors: ") && t.EndsWith(" more")), $"the best player's card is {string.Join(" | ", row)}, without what they won");
        Check(Parts("Average", cards[0]).Length == 6, "the best season has no bars");
        var places = Parts("Row").Select(r => Texts(r).First(t => int.TryParse(t, out _))).ToList();
        Check(places.Count == 0 || places[0] == "4", $"the list goes on with {places.FirstOrDefault()}");

        cards[0].GetComponentsInChildren<Button>().First(b => b.name == "Accolades").onClick.Invoke();
        yield return Wait.Until(() => GamePages.Current == Mod + ".player-career" && Active<TMP_Text>().Any(t => t.text == "Test Major 1"), "the list of what they won", 10f);

        Set(Mod, "HallOfFame", false);
        Check(SideButton == null, "the button on the left stayed with the option off");
        Check(Active<Button>().Any(b => b.name == "tournaments"), "the game's own Tournaments button is gone");
        Set(Mod, "HallOfFame", true);
        Check(SideButton != null, "the button on the left didn't come back");
    }

    private static IEnumerable<Wait> Cards() => MadeUp(CardsOf);

    private static IEnumerable<Wait> CardsOf(DataPlayer[] players, int year)
    {
        foreach (var wait in OpenHall()) yield return wait;
        var field = Parts("Dropdown").Single().GetComponent<StyledDropdown>();
        Same($"Best players, Top 20 of {year}", string.Join(", ", field.options.Snapshot().Select(o => o.text)), "choices in the dropdown");
        var pointer = new PointerEventData(EventSystem.current);
        field.OnPointerClick(pointer);
        Check(StyledDropdown.IsListOpen, "the dropdown doesn't open");
        field.SelectOption(1);
        yield return Wait.Until(() => Parts("Card").Length == 5, "five cards", 5f);
        Check(!StyledDropdown.IsListOpen, "the list stayed open");
        Same($"Top 20 of {year}", MainWindows._instance._nameWindow.text, "the title");

        var cards = Parts("Card");
        for (var i = 0; i < cards.Length; i++) Check(Texts(cards[i]).Contains($"#{i + 1} {players[i].Nick}"), $"card {i + 1} says {string.Join(" | ", Texts(cards[i]))}");
        var texts = Texts(cards[0]);
        foreach (var text in new[]
        {
            $"{year - players[0].BirthDate.Year}", GlobalValues.DataTeam.Name, "MVP award", "A Major", "1st: A Major", "2nd: Lost final", "3rd-4th: Lost semi-final",
            "0.90", $"{0.4:P0}", "80", $"{0.7:P0}", "1.50", "1.20",
        })
            Check(texts.Contains(text), $"the first card has no \"{text}\": {string.Join(" | ", texts)}");
        Check(!texts.Any(t => t.Contains("Tiny cup")), "a tier 3 tournament is on the card");
        Same(6, Parts("Average", cards[0]).Length, "marks at the average on the first card");
        var kills = Parts("Average", cards[0])[1]; // The rating comes first.
        Check(Mathf.Abs(kills.anchoredPosition.x / kills.parent.GetComponent<RectTransform>().rect.width - 0.5f) < 0.02f, "the average for kills isn't halfway between the lowest and highest");
        Check(Texts(cards[1]).Contains("1st: Big cup") && Texts(cards[1]).Contains("No MVP awards."), $"the second card says {string.Join(" | ", Texts(cards[1]))}");
        // Cards must not run into each other.
        for (var i = 1; i < cards.Length; i++)
            Check(cards[i].anchoredPosition.y <= cards[i - 1].anchoredPosition.y - cards[i - 1].rect.height, $"card {i + 1} overlaps the one above");

        // Third place's email hasn't been sent yet, so nobody may see who is above it.
        PlayerOfYearEngine.Instance._emailsSent = 17;
        foreach (var wait in OpenHall()) yield return wait;
        Parts("Dropdown").Single().GetComponent<StyledDropdown>().SelectOption(0);
        yield return Wait.Pause(0.2f);
        Parts("Dropdown").Single().GetComponent<StyledDropdown>().SelectOption(1);
        yield return Wait.Until(() => Parts("Card").Length > 0, "the cards that are announced", 5f);
        yield return Wait.Pause(0.2f);
        Same(2, Parts("Card").Length, "cards before the emails about the first three");
        Check(!Texts(Page).Any(t => t.StartsWith("#1 ")), "the page gives away the winner");
    }

    private static IEnumerable<Wait> Email() => MadeUp(EmailOf);

    private static IEnumerable<Wait> EmailOf(DataPlayer[] players, int year)
    {
        DataEmail Send(int place, DataPlayer player)
        {
            var content = new PlayerOfYearAwardContent(place, player.Id, year, 660.3f, 1.25f, 178, 6, 1, 17, new Il2CppSystem.Collections.Generic.List<PlayerOfYearMatchRecord>());
            var email = new DataEmail(EmailAuthorFactory.CreateNews(NewsSource.EMTV), true, content) { Subject = $"Test top 20 #{place}", Greetings = "", BodyBeforeContent = "", BodyAfterContent = "", Closing = "" };
            content.Initialize(email);
            DataEmails.Add(email);
            return email;
        }
        var (email, unknown) = (Send(1, players[0]), Send(4, players[3])); // There are no numbers for the last one.
        try
        {
            GamePages.Open("inbox");
            yield return PageReady("inbox", 0.5f);
            foreach (var wait in Click(email)) yield return wait;
            Same("EMTV rating 1.20, ADR 80", Shown(), "the card in the email");
            Same("1.25, 178, 6, 1", Others(), "the game's other numbers");
            Check(TopButton() != null, "the email has no Top 20 button");

            foreach (var wait in Click(unknown)) yield return wait;
            Check(Shown().Contains(" 660") && Shown().EndsWith(" 17"), $"without a season the card says {Shown()}");
            foreach (var wait in Click(email)) yield return wait;
            Same("EMTV rating 1.20, ADR 80", Shown(), "the first card again");
            Same(1, Active<Button>().Count(b => b.name == MailButton), "Top 20 buttons after opening it twice");

            Set(Mod, "TopPlayerRating", false);
            yield return Wait.Pause(0.1f);
            Check(Shown().Contains(" 660") && Shown().EndsWith(" 17") && !Shown().Contains("EMTV") && !Shown().Contains("ADR"), $"with the option off the card says {Shown()}");
            Check(TopButton() == null, "the button stayed with the option off");
            Set(Mod, "TopPlayerRating", true);
            Set(Mod, "HallOfFame", false);
            yield return Wait.Pause(0.1f);
            Check(TopButton() == null, "the button stayed without the page it opens");
            Set(Mod, "HallOfFame", true);
            yield return Wait.Pause(0.1f);
            Same("EMTV rating 1.20, ADR 80", Shown(), "the card with the option on again");

            (TopButton() ?? throw new TestFailed("the button didn't come back")).onClick.Invoke();
            yield return Wait.Until(() => GamePages.Current == PageName && Parts("Card").Length == 5, "that year's top 20", 10f);
            Same($"Top 20 of {year}", MainWindows._instance._nameWindow.text, "the title of the page it opens");
        }
        finally { Emails.Delete(e => e.Subject?.StartsWith("Test top 20 #") == true); }

        static EmailPlayerOfYearAwardView Card() => Active<EmailPlayerOfYearAwardView>().FirstOrDefault() ?? throw new TestFailed("the email shows no card");
        static string Shown() => Card() is var card ? $"{card._pointsLabel.text} {card._pointsValue.text}, {card._matchMvpLabel.text} {card._matchMvpValue.text}" : "";
        static string Others() => Card() is var card ? $"{card._kdValue.text}, {card._mapsValue.text}, {card._trophiesValue.text}, {card._tournamentMvpValue.text}" : "";
        static Button? TopButton() => Active<Button>().FirstOrDefault(b => b.name == MailButton);
        static IEnumerable<Wait> Click(DataEmail email)
        {
            Active<EmailRow>().First(r => r._email.Pointer == email.Pointer).OnClick();
            yield return Wait.Until(() => Active<EmailPlayerOfYearAwardView>().Length == 1, "the card", 5f);
            yield return Wait.Pause(0.1f);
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
