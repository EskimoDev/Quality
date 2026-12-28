using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>
/// The card in the game's email about the end of a tournament. The clubs, the players and the tournament are from the career, and the results
/// are made up here, so that every kind can be seen on any day.
/// </summary>
internal static class TournamentEndTests
{
    private const string Mod = "eskimodev.quality", Option = "ReportCards";

    /// <summary>All with the card. "old" is "third" with the game's own view.</summary>
    private static readonly string[] Kinds = { "third", "won", "absent", "out", "bare" };

    internal static void Register()
    {
        Tests.BuiltIn("tournament end email: every kind", Mod, EveryKind, fresh: true);
        Tests.BuiltIn("tournament end email: the option", Mod, OptionOff, fresh: true);
        TestCommands.Register("endmail", "endmail <third|won|absent|out|bare|old>: makes this email about the end of a tournament, with real clubs and made-up results, and opens it, so don't save afterwards. old is third with the game's own view, and leaves the option off.", Show);
    }

    private sealed record Sample(DataEmail Email, DataTournament Tournament, IReadOnlyList<DataTeam> Clubs, DataPlayer? Mvp);

    /// <param name="Share">Of the prize pool, in percent.</param>
    private sealed record Result(double Share, int Ers, int Before, int After, int Wins, int Losses, double KillsToDeaths);

    // The third club loses points, but passes the second, which loses more. That is what the game explains behind its "i".
    private static readonly Result[] Eight =
    {
        new(40, 210, 2, 1, 6, 1, 1.16), new(20, -140, 3, 8, 5, 2, 1.08), new(10, -60, 5, 7, 4, 2, 1.05), new(8, 45, 8, 6, 4, 3, 1.02),
        new(5.5, -90, 1, 2, 3, 2, 1.01), new(5.5, 10, 12, 12, 3, 3, 0.98), new(5.5, -50, 4, 5, 3, 2, 0.99), new(5.5, -15, 9, 9, 3, 3, 0.96),
    };

    private static readonly Result[] Six =
    {
        new(42, 95, 31, 26, 5, 0, 1.19), new(22, 60, 35, 32, 4, 2, 1.07), new(12, 30, 40, 38, 3, 2, 1.03), new(9, 5, 29, 29, 3, 3, 1.0),
        new(7.5, -20, 27, 30, 2, 2, 0.97), new(7.5, -5, 44, 45, 2, 3, 0.94),
    };

    // Making the email

    private static Sample Make(string kind)
    {
        var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
        var tier = kind switch { "won" => TournamentType.Major, "absent" => TournamentType.T2, _ => TournamentType.T1 };
        var tournament = Ratings.Tournaments(today.AddDays(-365), today.AddDays(365)).Where(t => t.Tier == tier && !string.IsNullOrEmpty(t.LogoKey))
            .OrderByDescending(t => t.State == TournamentState.Finished).ThenByDescending(t => t.IsLan).FirstOrDefault() ?? throw new TestFailed($"the career has no {tier} tournament with a logo");

        var results = kind == "absent" ? Six : Eight;
        var own = GlobalValues.DataTeam;
        var clubs = Experiments.Rivals().Where(t => !DataTeam.IsOwnedByUser(t) && !t.IsAcademy && t.PrevRank > 0 && NewsEmailTests.HasLogo(t)).ToList()
            .OrderBy(t => t.PrevRank).Take(results.Length * 2).ToList();
        Check(clubs.Count >= results.Length, $"only {clubs.Count} other clubs have a logo and five players");

        // The MVP is from the champion. If we are that and none of ours has a photo, it is someone from the other finalist.
        var mvp = kind switch { "bare" => null, "won" => WithPhoto(own), _ => null };
        if (kind != "bare" && mvp == null)
        {
            var home = clubs.FirstOrDefault(c => WithPhoto(c) != null) ?? throw new TestFailed("no player of these clubs has a photo");
            mvp = WithPhoto(home);
            clubs.Remove(home);
            clubs.Insert(0, home);
        }
        if (kind is "third" or "bare") clubs.Insert(2, own);
        if (kind == "won") clubs.Insert(0, own);
        clubs = clubs.Take(results.Length).ToList();

        var fund = tournament.PrizeFund > 0 ? tournament.PrizeFund : 500_000;
        var places = new Il2CppSystem.Collections.Generic.List<TournamentFinalData>();
        for (var i = 0; i < results.Length; i++)
        {
            var place = new TournamentFinalData(i + 1, clubs[i], (int)Math.Round(fund * results[i].Share / 100), Points(i));
            if (kind != "bare") (place.RankBefore, place.RankAfter) = (Before(i), After(i));
            places.Add(place);
        }

        var content = kind == "bare" ? new TournamentFinalContent(places) : new TournamentFinalContent(places, Summary());
        var words = TournamentEngine.BuildFinalEmailTexts(CreatorDataEmails.Emails, own, tournament);
        var email = new DataEmail(EmailAuthorFactory.Create(tournament), true, content)
        {
            Subject = words.Item1, Greetings = "", BodyBeforeContent = words.Item2, BodyAfterContent = words.Item3, Closing = "", Date = GlobalValues.CurrentDate, IsRead = false, IsActive = false,
        };
        DataEmails.Add(email);
        return new(email, tournament, clubs, mvp);

        // At the Major the second and the third club win points, so there is a kind without the "i" for them.
        int Points(int i) => kind == "won" && i is 1 or 2 ? (i == 1 ? 120 : 40) : results[i].Ers;
        int Before(int i) => results[i].Before;
        int After(int i) => kind == "won" && i is 1 or 2 ? (i == 1 ? 3 : 4) : results[i].After;

        TournamentFinalSummary Summary()
        {
            const int maps = 14;
            var records = new Il2CppSystem.Collections.Generic.List<TournamentFinalRecord>();
            for (var i = 0; i < results.Length; i++)
            {
                var (from, to) = i < 4 ? (i + 1, i + 1) : (5, results.Length);
                records.Add(Record(clubs[i], results[i].Wins, results[i].Losses, results[i].KillsToDeaths, from, to, Before(i), After(i)));
            }
            if (kind == "out")
            {
                var ours = Record(own, 2, 3, 0.95, 9, 12, 14, 16);
                ours.Ers = new Il2CppSystem.Nullable<int>(-35);
                records.Add(ours);
            }
            return new TournamentFinalSummary
            {
                TournamentId = tournament.Id, Name = tournament.Name, LogoKey = tournament.LogoKey, PrizeFund = fund, ERSFund = tournament.ERSFund,
                IsLan = tournament.IsLan, City = tournament.City, Country = tournament.Country, Tier = tier,
                DateStart = new(today.AddDays(-11).Ticks), DateEnd = new(today.AddDays(-1).Ticks), Teams = kind switch { "won" => 32, "absent" => 12, _ => 16 },
                MvpPlayerId = mvp!.Id, MvpNick = mvp.Nick, MvpTeamId = mvp.TeamId, MvpKills = maps * 22 + 5, MvpDeaths = maps * 15 + 3, MvpMaps = maps,
                OurTeamId = kind == "absent" ? "" : own.Id, Records = records,
            };
        }
    }

    private static TournamentFinalRecord Record(DataTeam team, int wins, int losses, double killsToDeaths, int from, int to, int before, int after)
    {
        var deaths = (wins + losses) * 212;
        return new TournamentFinalRecord
        {
            TeamId = team.Id, Nick = team.Nick, Country = team.Country, Wins = wins, Losses = losses, Kills = (int)(deaths * killsToDeaths), Deaths = deaths, Assists = (int)(deaths * 0.31),
            PlaceFrom = from, PlaceTo = to, RankBefore = before, RankAfter = after,
        };
    }

    private static DataPlayer? WithPhoto(DataTeam team) => team.GetMainSquadPlayers().Snapshot().FirstOrDefault(NewsEmailTests.HasPhoto);

    // What is on the screen

    private static RectTransform[] Hosts() => ReportEmailTests.Hosts();
    private static RectTransform Card() => ReportEmailTests.Card();
    private static int OwnViews() => Active<EmailTournamentResultsView>().Length;

    private static IEnumerable<Wait> Open(DataEmail email, bool own = false)
    {
        foreach (var wait in TopPlayerEmailTests.Inbox()) yield return wait;
        TopPlayerEmailTests.Row(email).OnClick();
        if (own) yield return Wait.Until(() => OwnViews() == 1 && Hosts().Length == 0, "the game's own view", 5f);
        else yield return Wait.Until(() => Hosts().Length == 1, "the card", 5f);
        yield return Wait.Pause(1f); // The email grows with the card.
    }

    private static IEnumerable<Wait> Show(string[] a)
    {
        var kind = a.FirstOrDefault() ?? "";
        if (kind != "old" && !Kinds.Contains(kind)) throw new TestFailed("give third, won, absent, out, bare or old");
        Set(Mod, Option, kind != "old"); // It stays like this, or the email would change before the picture is taken.
        var sample = Make(kind == "old" ? "third" : kind);
        foreach (var wait in Open(sample.Email, own: kind == "old")) yield return wait;
        TestCommands.Print($"{kind}: {sample.Tournament.Name}, {sample.Tournament.Tier}");
    }

    // Tests

    private static IEnumerable<Wait> EveryKind()
    {
        Set(Mod, Option, true);
        foreach (var kind in Kinds)
        {
            var sample = Make(kind);
            foreach (var wait in Open(sample.Email)) yield return wait;
            Same(0, OwnViews(), $"the game's own views beside the {kind} card");

            var (card, texts) = (Card(), TopPlayerEmailTests.Texts(Card()));
            foreach (var club in sample.Clubs) Check(texts.Contains(club.Name) || texts.Contains(club.Nick), $"the {kind} card doesn't name {club.Name}: {string.Join(" | ", texts)}");
            if (sample.Mvp != null) Has(sample.Mvp.Nick);
            Has(kind == "absent" ? "5–6" : "5–8");
            foreach (var text in kind switch
            {
                "third" => new[] { "of 16 teams", "−60", "#5 → #7", "4–2" }, "won" => new[] { "of 32 teams", "Runner-up", "+210" }, "absent" => new[] { "of 12 teams", "5–0" },
                "out" => new[] { "9–12", "No prize money", "−35", "#14 → #16" }, _ => new[] { "3rd", "−60" },
            }) Has(text);
            if (kind == "third") Check(card.GetComponentsInChildren<EmailErsPassInfo>(true).Length > 0, "nothing explains why the third club passed the second");

            MvpEmailTests.CheckTexts(card, kind);
            foreach (var text in card.GetComponentsInChildren<TMP_Text>().Where(t => t.GetComponentInParent<EmailErsPassInfo>() == null))
                Check(text.fontSize >= 13f, $"\"{text.text}\" has letters of only {text.fontSize} on the {kind} card");
            GamePages.Open("home");
            DataEmails.Delete(sample.Email);

            void Has(string text) => Check(texts.Contains(text), $"the {kind} card has no \"{text}\": {string.Join(" | ", texts)}");
        }
    }

    private static IEnumerable<Wait> OptionOff()
    {
        Set(Mod, Option, false);
        var sample = Make("third");
        var letter = sample.Email.BodyBeforeContent;
        foreach (var wait in Open(sample.Email, own: true)) yield return wait;

        // With the email still open.
        Set(Mod, Option, true);
        yield return Wait.Until(() => Hosts().Length == 1 && OwnViews() == 0, "the card with the option on again", 5f);
        Set(Mod, Option, false);
        yield return Wait.Until(() => Hosts().Length == 0 && OwnViews() == 1, "the game's own view after turning the option off", 5f);
        Check(Active<EmailView>().Any(v => v._bodyBeforeContent.isActiveAndEnabled && v._bodyBeforeContent.text == letter), "the letter isn't the game's own again");
        Same(letter, sample.Email.BodyBeforeContent, "the letter in the email");
        GamePages.Open("home");
        DataEmails.Delete(sample.Email);
    }
}
