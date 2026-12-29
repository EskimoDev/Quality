using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PersonMatterTests;
using static QualityLib.TestTools.PersonTalkTests;
using static QualityLib.TestTools.PersonTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>
/// QP Personality: friendships that grow from results, fade when two part, and exist from the start. The results are written into the game's own ledger. What
/// comes of it is read from the row on the player's page, the psychologist's letter and the notice after a refused bid.
/// </summary>
internal static class BondTests
{
    private const string Mod = PlusTests.Mod, Store = "PersonCharacter", Played = "quality-bonds";
    private static string _rival = "";

    internal static void Register()
    {
        foreach (var (won, lost) in new[] { (39, 1), (40, 0), (0, 79), (0, 80) }) Test($"{won} won and {lost} lost", () => Points(won, lost));
        foreach (var who in new[] { "your club", "your academy", "another club", "a qualifier" }) Test($"a title for {who}", () => Title(who));
        Test("a week counts once over save and load", Once);
        Test("the first count of a file from 0.21", OldFile);
        Test("the draw after loading, a week and a title", Draw);
        Test("apart for 12 months", Fading);
        Test("together again, in the academy and on loan", Together);
        Test("a friend retires", Retired);
        Test("a chosen pair never fades", Chosen);
        Test("starting pairs", Starting);
        Test("neutral and hidden", Resting);
        Test("no notice while both are here", Notice);
        Test("the psychologist tells it", Letter);
        Test("nothing with Personality off", Off);

        static void Test(string name, Func<IEnumerable<Wait>> run) => Tests.BuiltIn("person: friends, " + name, Mod, () => Run(run), opens: true);
    }

    internal static IEnumerable<Wait> Run(Func<IEnumerable<Wait>> run)
    {
        foreach (var wait in Fresh(null)) yield return wait;
        foreach (var wait in LoanContractDateTests.WithCleanCareer(run)) yield return wait;
    }

    // What happened

    /// <summary>Players of yours without an open deal, in a career whose ledger is empty, with characters on.</summary>
    internal static string[] Begin(int count)
    {
        DataStandings.Ledger.Matches.Clear();
        DataStandings.Ledger.Events.Clear();
        _rival = Experiments.Rivals().First(t => !t.IsAcademy).Id;
        Enable();
        var ids = PlusTests.Players(20).Where(p => !p.WillRetire && !DataOffers.HasActiveNegotiations(p) && !DataOffers.ReturnIsUserInTransfers(p)).Take(count).Select(p => p.Id).ToArray();
        SkipIf(ids.Length < count, $"needs {count} players without an open deal");
        return ids;
    }

    /// <summary>Series of today with just these in the line-up.</summary>
    internal static void Play(string[] side, int won, int lost = 0, string tournament = Played, string? team = null)
    {
        for (var i = 0; i < won + lost; i++)
        {
            var isWon = i < won;
            team ??= GlobalValues.TeamId;
            var row = new StandingsMatch
            {
                Date = GlobalValues.CurrentDate.Date, MatchId = $"quality-bonds-{Guid.NewGuid():N}", TournamentId = tournament,
                WinnerId = isWon ? team : _rival, LoserId = isWon ? _rival : team, WinnerLineup = new(), LoserLineup = new()
            };
            foreach (var id in side) (isWon ? row.WinnerLineup : row.LoserLineup).Add(id);
            DataStandings.Ledger.Matches.Add(row);
        }
    }

    /// <summary>A tournament this team has won today.</summary>
    private static string Win(string team, bool ended = true)
    {
        var tournament = new DataTournament
        {
            Id = $"quality-bonds-{Guid.NewGuid():N}", Name = "Test tournament", DateEnd = GlobalValues.CurrentDate, State = TournamentState.Finished, Tier = TournamentType.T2,
        };
        tournament.FinalList ??= new();
        tournament.FinalList.Add(new TournamentFinalData { TeamId = team, Place = 1 });
        DataTournaments.Add(tournament);
        if (ended) DataStandings.Ledger.Events.Add(new StandingsEvent { TournamentId = tournament.Id, EndDate = GlobalValues.CurrentDate.Date, Prizes = new(), Tier = TournamentType.T2 });
        return tournament.Id;
    }

    /// <summary>Gives the career a seed with these answers to the first draws of each pair.</summary>
    internal static int Luck(params (string One, string Other, bool[] Draws)[] pairs)
    {
        var seed = Enumerable.Range(1, 100_000).First(s => pairs.All(p => p.Draws.Select((wanted, i) => (bool)Ask(Store, "Clicks", s, Key(p.One, p.Other), i + 1)! == wanted).All(same => same)));
        var book = Ask(Store, "get_Current")!;
        book.GetType().GetProperty("Seed")!.SetValue(book, seed);
        return seed;
    }

    private static string Key(string one, string other) => (string)Ask(Store, "PairKey", one, other)!;

    /// <summary>The row about a friend on this player's page, or empty.</summary>
    internal static string Row(string id)
    {
        foreach (var friend in (System.Collections.IEnumerable)Ask(Store, "Relations", id)!)
        {
            object? Of(string name) => friend.GetType().GetProperty(name)!.GetValue(friend);
            var going = (string)Of("Going")!;
            return $"{((DataPlayer)Of("Player")!).Nick}: {Of("Why")} | {Of("Since")}" + (going.StartsWith("Apart") ? $" | {going}" : "");
        }
        return "";
    }

    private static int Number(DateTime day) => (int)(day.Ticks / TimeSpan.TicksPerDay);
    private static DateTime Now => new DateTime(GlobalValues.CurrentDate.Ticks).Date;
    private static string Month(DateTime day) => day.ToString("MMMM yyyy", Translations.Culture);

    private static IEnumerable<Wait> Edit(Action<JsonNode> change)
    {
        SaveNow();
        var record = Read();
        change(record);
        return Load(SlotController.CurrentSlot, () => File.WriteAllText(FileHere, record.ToJsonString()));
    }

    internal static IEnumerable<Wait> Apart(string one, string other, DateTime since)
    {
        var key = Key(one, other);
        return Edit(record =>
        {
            record["Duos"]!["Bonds"]![key]![4] = Number(since);
            // A level goes only once it is a year old too, so a friendship is at least as old as the time apart.
            foreach (var row in record["Duos"]!["Friends"]!.AsArray())
                if (Key(row!["A"]!.GetValue<string>(), row["B"]!.GetValue<string>()) == key && row["Since"]!.GetValue<int>() > Number(since)) row["Since"] = Number(since);
        });
    }

    internal static string[] Friends()
    {
        var two = Begin(2);
        Luck((two[0], two[1], new[] { true }));
        Play(two, 40);
        Days(7);
        Same($"{P(two[1]).Nick}: 40 series together | Since {Month(Now)}", Row(two[0]), "the row of two new friends");
        return two;
    }

    // Growing

    private static IEnumerable<Wait> Points(int won, int lost)
    {
        var two = Begin(2);
        Luck((two[0], two[1], new[] { true }));
        Play(two, won, lost);
        Days(6);
        Same("", Row(two[0]), "a friend before the week was over");
        Days(1);
        var enough = 2 * won + lost >= 80;
        Same(enough ? $"{P(two[1]).Nick}: {won + lost} series together | Since {Month(Now)}" : "", Row(two[0]), "the row of the first");
        Same(enough, Row(two[1]).StartsWith($"{P(two[0]).Nick}: "), "the row of the second");
        yield break;
    }

    private static IEnumerable<Wait> Title(string who)
    {
        var two = Begin(2);
        var team = who switch
        {
            "your academy" => Experiments.Academy(), "another club" => Experiments.Rivals().First(t => !t.IsAcademy && t.Id != _rival), _ => GlobalValues.DataTeam
        };
        if (team.Id != GlobalValues.TeamId) two = team.GetAllPlayers().Snapshot().Where(p => !p.Retired).Take(2).Select(p => p.Id).ToArray();
        SkipIf(two.Length < 2, "needs two players there");
        Luck((two[0], two[1], new[] { true }));
        Play(two, 35, 0, Win(team.Id, who != "a qualifier"), team.Id);
        Days(7);
        Same(who == "a qualifier" ? "" : $"{P(two[1]).Nick}: 35 series and 1 title together | Since {Month(Now)}", Row(two[0]), "the row after the title");
        if (who == "a qualifier") yield break;
        Play(two, 1, 0, Win(team.Id), team.Id);
        Days(7);
        Check(Row(two[0]).StartsWith($"{P(two[1]).Nick}: 36 series and 2 titles together"), $"the row after two titles: {Row(two[0])}");
    }

    private static IEnumerable<Wait> Once()
    {
        var two = Friends();
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        Days(14);
        Check(Row(two[0]).Contains(": 40 series together"), $"a week counted again: {Row(two[0])}");
        Play(two, 0, 1);
        Days(7);
        Check(Row(two[0]).Contains(": 41 series together"), $"the next week: {Row(two[0])}");
    }

    private static IEnumerable<Wait> OldFile()
    {
        var two = Begin(2);
        var seed = Luck((two[0], two[1], new[] { true }));
        Play(two, 5);
        Days(1);
        foreach (var wait in Edit(record =>
        {
            record.AsObject().Remove("Duos");
            record["Seed"] = seed;
            var facts = record["IglFacts"]!;
            facts["Pairs"] = new JsonObject { [Key(two[0], two[1])] = 90 };
            facts["PairsTo"] = Number(Now.AddDays(-1));
        })) yield return wait;
        // The five of yesterday came after 0.21 last counted.
        Same($"{P(two[1]).Nick}: 95 series together | Since {Month(Now)}", Row(two[0]), "the row on opening the old career");
        Days(7);
        Check(Row(two[0]).Contains(": 95 series together"), "the old pairs counted twice");
        SaveNow();
        Same(0, Read()["IglFacts"]!["Pairs"]!.AsObject().Count, "pairs left in the old place");
    }

    private static IEnumerable<Wait> Draw()
    {
        var two = Begin(2);
        Luck((two[0], two[1], new[] { false, true }));
        Play(two, 40);
        SaveNow();
        for (var i = 0; i < 2; i++)
        {
            foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
            Days(7);
            Same("", Row(two[0]), "a friend after a failed draw");
        }
        Play(two, 5);
        Days(7);
        Same("", Row(two[0]), "another draw without a title");
        Play(two, 1, 0, Win(GlobalValues.TeamId));
        Days(7);
        Check(Row(two[0]).Contains("1 title together"), "no second chance after a title");
    }

    // Fading

    private static IEnumerable<Wait> Fading()
    {
        var two = Friends();
        var nick = P(two[1]).Nick;
        RosterTests.Sign(P(two[1]), DataTeams.Get(_rival));
        Days(1);
        Check(Row(two[0]).Contains("40 series together"), "the row on the day after the move");
        var since = Now.AddDays(1).AddMonths(-12).AddDays(1);
        foreach (var wait in Apart(two[0], two[1], since)) yield return wait;
        Days(1);
        // Apart is said from the day it is seen, with the month.
        Same($"{nick}: 40 series together", Row(two[0]).Split(" | ")[0], "the row of a pair apart");
        Check(Row(two[0]).EndsWith($" | Apart since {Month(since)}"), $"the row a day short of a year: {Row(two[0])}");
        foreach (var wait in Apart(two[0], two[1], Now.AddDays(1).AddMonths(-12))) yield return wait;
        Days(1);
        Same(("", ""), (Row(two[0]), Row(two[1])), "the rows after 12 months");

        // Their points start again from 0.
        RosterTests.Sign(P(two[1]), GlobalValues.DataTeam);
        Play(two, 39);
        Days(7);
        Same("", Row(two[0]), "old points still count");
        Play(two, 1);
        Days(7);
        Check(Row(two[0]).Contains(": 40 series together"), "no friends with 80 new points");
    }

    private static IEnumerable<Wait> Together()
    {
        var two = Friends();
        Experiments.Academy();
        RosterTests.Sign(P(two[1]), DataTeams.Get(_rival));
        foreach (var wait in Apart(two[0], two[1], Now.AddMonths(-11))) yield return wait;
        Check(Row(two[0]).Contains("Apart since"), "not apart, so this proves nothing");
        DataTeams.Get(_rival).RemoveUser(P(two[1]));
        GlobalValues.DataTeam.GetAcademyTeam().AddUser(P(two[1]));
        Days(1);
        Check(Row(two[0]).Contains("40 series together") && !Row(two[0]).Contains("Apart"), "squad and academy count as apart");

        GlobalValues.DataTeam.GetAcademyTeam().RemoveUser(P(two[1]));
        RosterTests.Sign(P(two[1]), GlobalValues.DataTeam);
        ComingUpTests.Lend(P(two[1]), GlobalValues.DataTeam, DataTeams.Get(_rival));
        yield return Wait.Pause(.3f);
        foreach (var wait in Apart(two[0], two[1], Now.AddMonths(-11))) yield return wait;
        Days(1);
        Check(Row(two[0]).Contains("Apart since"), "a loan counts as together");
    }

    private static IEnumerable<Wait> Retired()
    {
        var two = Friends();
        RetirementRoll.ForceRetire(P(two[1]));
        yield return Wait.Pause(.1f);
        Days(1);
        Same("", Row(two[0]), "a friend who has retired");
    }

    private static IEnumerable<Wait> Chosen()
    {
        var two = Begin(2);
        Play(two, 20);
        Days(7);
        PartnerCheatTests.Choose(two[0], two[1]);
        RosterTests.Sign(P(two[1]), DataTeams.Get(_rival));
        foreach (var wait in Apart(two[0], two[1], Now.AddMonths(-25))) yield return wait;
        Days(8);
        Check(Row(two[0]).StartsWith($"{P(two[1]).Nick}: Chosen by you | Since "), $"the row of a chosen pair: {Row(two[0])}");
    }

    // From the start

    private static IEnumerable<Wait> Starting()
    {
        Begin(1);
        var all = DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot().Where(p => !p.Retired).Select(p => p.Id).ToHashSet();
        var pairs = new[] { ("NioK", "m9NEzY"), ("dnok", "maegrixx"), ("zyvox", "arxen") }.Where(p => all.Contains(p.Item1) && all.Contains(p.Item2)).ToList();
        SkipIf(pairs.Count == 0, "none of the starting pairs is in this career");
        foreach (var (one, other) in pairs) Same("", Row(one), "a starting pair with the setting off");
        Set(Mod, "PersonPairs", true);
        foreach (var (one, other) in pairs)
            foreach (var (id, friend) in new[] { (one, other), (other, one) })
                Same($"{P(friend).Nick}: Publicly known duo | Comes with Quality", Row(id).Split(" | Apart")[0], $"the row of {id}");
        Check(all.Count(id => Row(id) != "") == 2 * pairs.Count, "somebody else has a friend from the start");

        var (a, b) = pairs[0];
        var born = P(b).BirthDate;
        P(b).BirthDate = born.AddDays(1);
        Same("", Row(a), "somebody with another birth date");
        P(b).BirthDate = born;

        var mate = DataTeams.Get(P(a).TeamId).GetAllPlayers().Snapshot().FirstOrDefault(p => !p.Retired && p.Id != a && Row(p.Id) == "" && !DataOffers.HasActiveNegotiations(p));
        SkipIf(mate == null || DataOffers.HasActiveNegotiations(P(a)) || DataOffers.HasActiveNegotiations(P(b)), "the rest needs a team-mate without an open deal");
        PartnerCheatTests.Choose(a, mate!.Id);
        Same("", Row(b), "the one left alone");
        Check((bool)Ask(Store, "RemoveFriend", a, mate.Id)!, "the chosen partner can't be removed");
        Same(("", ""), (Row(a), Row(b)), "a removed starting pair came back");
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        Same("", Row(a), "a removed starting pair after loading");
    }

    private static IEnumerable<Wait> Resting()
    {
        var two = Friends();
        foreach (var method in new[] { "SetNeutral", "Hide" })
        {
            Ask(Store, method, two[1], true);
            Same(("", ""), (Row(two[0]), Row(two[1])), $"the rows after {method}");
            Ask(Store, method, two[1], false);
            Check(Row(two[0]) != "" && Row(two[1]) != "", $"no friends after undoing {method}");
        }
        yield break;
    }

    // What it does

    private static IEnumerable<Wait> Notice()
    {
        var two = Begin(2);
        PartnerCheatTests.Choose(two[0], two[1]);
        var buyer = PlusClauseTests.Buyer();
        var actions = new List<EmailActions>();
        foreach (var id in two)
        {
            var club = actions.Count == 0 ? buyer : PlusClauseTests.Buyer(buyer.Id);
            club.ERS = GlobalValues.DataTeam.ERS + 1000;
            PlusClauseTests.Bid(P(id), club, P(id).TransferCost);
            actions.Add(Offers.Pending.Single(o => o.Person.Id == id).Email.Content.Actions);
        }
        foreach (var bid in actions) Check(!bid.GetCancelState().Text.Contains("4 weeks to fix it"), "a notice although the friend is here");
        var before = PlusPlaceTests.Mails(PersonMailTests.Notice);
        actions[1].Cancel();
        Days(1);
        Same(before, PlusPlaceTests.Mails(PersonMailTests.Notice), "letters after a refused bid for a friend");
        Lean(P(two[0]), 1, 1); // Nothing follows a no.
        RosterTests.Sign(P(two[1]), DataTeams.Get(_rival));
        Check(actions[0].GetCancelState().Text.Contains("4 weeks to fix it"), "no notice once they have parted");
        actions[0].Cancel();
        Days(1);
        DuoTests.Answer("No", two[0]); // The wish to follow comes first, and the notice waits its week.
        Days(7);
        Same(before + 1,PlusPlaceTests.Mails(PersonMailTests.Notice), "letters after a refused bid once they have parted");
        yield break;
    }

    private static IEnumerable<Wait> Letter()
    {
        var two = Begin(2);
        PersonWordsTests.Level(18);
        foreach (var id in two) for (var trait = 0; trait < 2; trait++) Lean(P(id), trait, trait + 1); // Enough for a word in each letter.
        Luck((two[0], two[1], new[] { true }));
        Play(two, 40);
        Days(48);
        var names = string.Join(" and ", Key(two[0], two[1]).Split('|').Select(id => P(id).Nick));
        Ask("AgreedPage", "OpenEmail", PersonWordsTests.Reports().Single());
        yield return Wait.Until(() => PersonWordsTests.OnCard($"New friends: {names}."), "the line about new friends", 10f);
        Ask(Store, "Hide", two[1], true);
        yield return Wait.Until(() => !PersonWordsTests.OnCard("New friends"), "a hidden friend on old mail", 5f);
        Ask(Store, "Hide", two[1], false);

        RosterTests.Sign(P(two[1]), DataTeams.Get(_rival));
        foreach (var wait in Apart(two[0], two[1], Now.AddMonths(-24))) yield return wait;
        Days(48);
        Ask("AgreedPage", "OpenEmail", PersonWordsTests.Reports().OrderBy(e => e.Date.Ticks).Last());
        yield return Wait.Until(() => PersonWordsTests.OnCard($"Lost touch: {names}."), "the line about lost friends", 10f);
        Check(!PersonWordsTests.OnCard("New friends"), "old news again");
    }

    private static IEnumerable<Wait> Off()
    {
        var two = Begin(2);
        Luck((two[0], two[1], new[] { true }));
        SaveNow(); // Keeps the seed.
        Set(Mod, "QPPersonality", false);
        Set(Mod, "PersonPairs", true);
        Play(two, 40);
        Days(14);
        Check(DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot().All(p => Row(p.Id) == ""), "a friend with Personality off");
        foreach (var wait in PersonWordsTests.Page(P(two[0]))) yield return wait;
        Check(!PersonWordsTests.Shows("Friends and rivals"), "a row with Personality off");
        Enable();
        Days(7);
        Check(Row(two[0]).Contains(": 40 series together"), "the weeks with Personality off were lost");
    }
}
