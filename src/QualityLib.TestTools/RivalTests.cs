using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using static QualityLib.TestTools.BondTests;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.DuoTests;
using static QualityLib.TestTools.PersonMatterTests;
using static QualityLib.TestTools.PersonTalkTests;
using static QualityLib.TestTools.RelationTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>
/// QP Personality: rivals and nemeses. Where a level comes from is read from the player's page. What it does is read from morale, letters, the wage an offer
/// asks and the game's own answer to an offer.
/// </summary>
internal static class RivalTests
{
    private const string Mod = PlusTests.Mod, Store = "PersonCharacter", Part = "Rivals", Setting = "PersonRivals";
    private const string Rivals = " are rivals", Nemeses = " are nemeses", Demand = ": it's ";
    private const int Rival = -1, Nemesis = -2; // As saved.

    private static int Today => RequestTests.Today;
    private static int Demands => PlusPlaceTests.Mails(Demand);

    internal static void Register()
    {
        foreach (var (how, points) in new[] { ("five defeats", 3), ("four defeats and a win", 2), ("a Major final", 6), ("a tier 1 final", 6), ("a second Major final", 12), ("a tier 2 final", 0),
            ("a qualifier", 0), ("an IGL change", 6), ("a cover as IGL", 0), ("one place", 2), ("two roles", 0) })
            Test($"points from {how}", () => Source(how, points));
        foreach (var drawn in new[] { true, false }) Test(drawn ? "a month of defeats" : "a month of defeats for two who can't clash", () => Draw(drawn));
        foreach (var how in new[] { "in time", "a day early", "one has a nemesis" }) Test($"from rivals to nemeses, {how}", () => Rise(how));
        foreach (var nemesis in new[] { true, false }) Test($"{(nemesis ? "nemeses" : "rivals")} cool off", () => Cool(nemesis));
        Test("two rivals at most, and a place free again", Room);
        Test("friends never clash", AreFriends);
        Test("another club", OtherClub);
        Test("the wage and the answer of a signing", Signing);
        Test("the wage of a renewal", Renewal);
        foreach (var how in new[] { "rivals", "nemeses", "one on the bench", "a win", "the setting off" }) Test($"a defeat, {how}", () => Defeat(how));
        Test("the letter, once for a level", Letter);
        foreach (var nemesis in new[] { true, false }) Test($"a talk to two {(nemesis ? "nemeses" : "rivals")}", () => Talk(nemesis));
        foreach (var how in new[] { "both stay", "no answer", "a talk", "a release", "the setting off", "the other leaves later" }) Test($"them or me, {how}", () => Asks(how));
        Test("the cheat", Cheat);
        Test("what the national teams ask", Bonds);
        Test("a file from 0.21.1", Older);
        foreach (var newer in new[] { false, true }) Test(newer ? "a newer section" : "a damaged section", () => Unread(newer));
        Test("an error stops only this part", Failure);

        static void Test(string name, Func<IEnumerable<Wait>> run) => Tests.BuiltIn("person: rivals, " + name, Mod, () => BondTests.Run(run), opens: true);
    }

    // What happened before

    /// <summary>Players of yours in a career without results, on the first day whose results count. Each seven days bring one count.</summary>
    internal static string[] Ready(int count)
    {
        var ids = Begin(count);
        Set(Mod, Setting, true);
        Days(1);
        return ids;
    }

    private static string Key(string one, string other) => (string)Ask(Store, "PairKey", one, other)!;

    /// <summary>Points between two players, and a level if there is one. All days are days ago.</summary>
    internal static void Put(string one, string other, int points, int level = 0, int rise = 0, int since = 0, int told = 0, int lost = 0) => PersonStepsTests.In(Part, sections =>
    {
        var part = HarmonyLib.AccessTools.Field(sections.GetType(), Part).GetValue(sections)!;
        var key = Key(one, other);
        var grudges = (Dictionary<string, int[]>)part.GetType().GetProperty("Grudges")!.GetValue(part)!;
        // The last two finals numbers: how many were lost in a row, and by whom. Here always by the first player.
        grudges[key] = new[] { points, Today - rise, 1, lost, lost == 0 ? 0 : key.StartsWith(one + "|", StringComparison.Ordinal) ? 1 : 2, 0 };
        if (level == 0) return;
        var feuds = (System.Collections.IList)part.GetType().GetProperty("Feuds")!.GetValue(part)!;
        var feud = Activator.CreateInstance(feuds.GetType().GetGenericArguments()[0], true)!;
        void Give(string name, object value) => feud.GetType().GetProperty(name)!.SetValue(feud, value);
        Give("A", key.Split('|')[0]);
        Give("B", key.Split('|')[1]);
        Give("Level", Enum.ToObject(feud.GetType().GetProperty("Level")!.PropertyType, level));
        Give("Since", Today - since);
        Give("Told", told < 0 ? 0 : Today - told);
        feuds.Add(feud);
    });

    /// <summary>A final of today that the first has lost against the second.</summary>
    private static void Final(string loser, string winner, TournamentType tier, bool ended = true)
    {
        var other = Experiments.Rivals().First(t => !t.IsAcademy).Id;
        var tournament = new DataTournament
        {
            Id = $"quality-rivals-{Guid.NewGuid():N}", Name = "Test tournament", DateEnd = GlobalValues.CurrentDate, State = TournamentState.Finished, Tier = tier
        };
        tournament.FinalList ??= new();
        tournament.FinalList.Add(new TournamentFinalData { TeamId = GlobalValues.TeamId, Place = 1 });
        tournament.FinalList.Add(new TournamentFinalData { TeamId = other, Place = 2 });
        DataTournaments.Add(tournament);
        if (ended) DataStandings.Ledger.Events.Add(new StandingsEvent { TournamentId = tournament.Id, EndDate = GlobalValues.CurrentDate.Date, Prizes = new(), Tier = tier });
        var row = new StandingsMatch
        {
            Date = GlobalValues.CurrentDate.Date, MatchId = $"quality-rivals-{Guid.NewGuid():N}", TournamentId = tournament.Id,
            WinnerId = GlobalValues.TeamId, LoserId = other, WinnerLineup = new(), LoserLineup = new()
        };
        row.WinnerLineup.Add(winner);
        row.LoserLineup.Add(loser);
        DataStandings.Ledger.Matches.Add(row);
    }

    private static IEnumerable<Wait> Change(string old, string next, bool covered) => Edit(record =>
        record["IglSwitch"]!["List"]!.AsArray().Add(new JsonObject
        {
            ["Id"] = $"quality-rivals-{old}", ["Day"] = Today, ["Old"] = old, ["New"] = next, ["How"] = 0, ["Covered"] = covered, ["Until"] = Today + 28, ["Done"] = true
        }));

    // Points and levels

    private static IEnumerable<Wait> Source(string how, int points)
    {
        // One pair ends just above the line and one just below it.
        var four = Ready(4);
        foreach (var (one, other, more) in new[] { (four[0], four[1], 0), (four[2], four[3], 1) })
        {
            Put(one, other, points == 0 ? 11 : Math.Max(0, 12 - points - more), lost: how == "a second Major final" ? 1 : 0);
            foreach (var id in new[] { one, other }) TrainingRoleTests.Give(P(id), PlayerMainRole.Rifler);
            switch (how)
            {
                case "five defeats": Play(new[] { one, other }, 0, 5); break;
                case "four defeats and a win": Play(new[] { one, other }, 1, 4); break;
                case "a Major final" or "a second Major final": Final(one, other, TournamentType.Major); break;
                case "a tier 1 final": Final(one, other, TournamentType.T1); break;
                case "a tier 2 final": Final(one, other, TournamentType.T2); break;
                case "a qualifier": Final(one, other, TournamentType.Major, ended: false); break;
                case "an IGL change" or "a cover as IGL":
                    foreach (var wait in Change(one, other, how == "a cover as IGL")) yield return wait;
                    break;
                default:
                    if (how == "two roles") TrainingRoleTests.Give(P(other), PlayerMainRole.AWPer);
                    foreach (var id in new[] { one, other }) Play(new[] { id }, 1, 0, team: P(id).TeamId);
                    break;
            }
            // A week for each pair, so the two pairs don't compete with each other.
            if (how is "one place" or "two roles")
            {
                Days(7);
                Same(points > 0 && more == 0 ? $"{other} Rival" : "", Kinds(one), "the page after the week");
            }
        }
        if (how is "one place" or "two roles") yield break;
        Same("", Kinds(four[0]), "a rival before the week is over");
        Days(7);
        Same(points == 0 ? "" : $"{four[1]} Rival", Kinds(four[0]), "the page after the week");
        // A second final brings twelve points, so nobody can start below it.
        if (how != "a second Major final") Same("", Kinds(four[2]), "the page of a pair one point short");
    }

    /// <summary>Whether two can clash at all is drawn from the career's seed. Without a point between them nothing else decides.</summary>
    private static IEnumerable<Wait> Draw(bool drawn)
    {
        var two = Ready(2);
        var key = "rivals|" + Key(two[0], two[1]);
        var seed = Enumerable.Range(1, 100_000).First(s => (double)Ask(Store, "Roll", s, key)! < 1d / 8 == drawn);
        var book = Ask(Store, "get_Current")!;
        book.GetType().GetProperty("Seed")!.SetValue(book, seed);
        for (var i = 0; i < 4; i++)
        {
            Same("", Kinds(two[0]), $"a rival after {i} weeks");
            Play(two, 0, 5);
            if (i == 2) foreach (var wait in LoadHere()) yield return wait;
            Days(7);
        }
        Same(drawn ? $"{two[1]} Rival" : "", Kinds(two[0]), "the page after four weeks");
        Same(drawn ? $"{two[0]} Rival" : "", Kinds(two[1]), "the page of the other");
    }

    private static IEnumerable<Wait> Rise(string how)
    {
        var three = Ready(3);
        // The count comes in six days: its week began when the career's characters were switched on, a day before Ready moved on.
        Put(three[0], three[1], 24, Rival, since: 182 - 6 - (how == "a day early" ? 1 : 0));
        if (how == "one has a nemesis") Put(three[0], three[2], 30, Nemesis);
        Days(7);
        Same(how switch { "in time" => $"{three[1]} Nemesis", "a day early" => $"{three[1]} Rival", _ => $"{three[2]} Nemesis, {three[1]} Rival" }, Kinds(three[0]), "the page after the week");
        yield break;
    }

    private static IEnumerable<Wait> Cool(bool nemesis)
    {
        var two = Ready(2);
        Put(two[0], two[1], nemesis ? 12 : 6, nemesis ? Nemesis : Rival, rise: 181);
        Days(7); // Six of them are past the half year.
        Same($"{two[1]} {(nemesis ? "Nemesis" : "Rival")}", Kinds(two[0]), "the page after less than a week");
        Days(7);
        Same(nemesis ? $"{two[1]} Rival" : "", Kinds(two[0]), "the page after a full week without a rise");
        yield break;
    }

    private static IEnumerable<Wait> Room()
    {
        var four = Ready(4);
        Put(four[0], four[1], 20, Rival);
        Put(four[0], four[2], 19, Rival);
        Put(four[0], four[3], 18);
        Days(7);
        Same($"{four[1]} Rival, {four[2]} Rival", Kinds(four[0]), "two rivals and one who waits");
        RetirementRoll.ForceRetire(P(four[1]));
        yield return Wait.Pause(.1f);
        Days(7);
        Same($"{four[2]} Rival, {four[3]} Rival", Kinds(four[0]), "the page once a place is free");
    }

    private static IEnumerable<Wait> AreFriends()
    {
        var two = Ready(2);
        DuoTests.Friends(two[0], two[1], best: false);
        Put(two[0], two[1], 11);
        Play(two, 0, 5);
        Days(7);
        Same($"{two[1]} Friend", Kinds(two[0]), "two friends after five defeats");
        yield break;
    }

    private static IEnumerable<Wait> OtherClub()
    {
        var two = Ready(2);
        Put(two[0], two[1], 14, Rival);
        RosterTests.Sign(P(two[1]), Experiments.Rivals().First(t => !t.IsAcademy && !t.IsDisbanded && !DataTeam.IsOwnedByUser(t)));
        Days(7);
        foreach (var wait in LoadHere()) yield return wait;
        Same($"{two[1]} Rival", Kinds(two[0]), "the page after the move and loading");
    }

    // Contracts

    private static IEnumerable<Wait> Signing()
    {
        PlusOfferTests.On("SigningBonus");
        var two = Ready(2);
        var target = FreeAgent();
        PersonOfferTests.Character(target, 0, 0);
        var offer = Sent(target, PlusOfferTests.NewTerms(0, 0));
        Same(10_000, Asked(offer), "without a rival");
        DuoTests.Friends(two[1], target.Id, best: false);
        Put(two[0], target.Id, 12, Rival);
        Same(11_500, Asked(offer), "with a rival here, who counts before a friend");
        Set(Mod, Setting, false);
        Same(9_500, Asked(offer), "with Rivalries off only the friend counts");
        Set(Mod, Setting, true);

        var second = FreeAgent(target.Id);
        PersonOfferTests.Character(second, 0, 0);
        var refused = PlusOfferTests.Offer(second, 2 * second.ComputeWage(GlobalValues.TeamId, false)) ?? throw new TestFailed("the game made no offer");
        SkipIf(Negotiations.IsRefused(refused), "this player says no for another reason");
        Put(two[0], second.Id, 30, Nemesis);
        Check(Negotiations.IsRefused(refused), "a nemesis signs at double the wage");
        Set(Mod, "Cheats:Enabled", true);
        Set(Mod, "OffersAccepted", true);
        Check(!Negotiations.IsRefused(refused), "a nemesis refuses although every offer is accepted");
        Set(Mod, "OffersAccepted", false);
        Set(Mod, Setting, false);
        Check(!Negotiations.IsRefused(refused), "a nemesis refuses with Rivalries off");
        Set(Mod, Setting, true);
        Check(Negotiations.IsRefused(refused), "no nemesis, so the next step proves nothing");
        ContractEngine.Instance.FirePlayer(P(two[0]));
        yield return Wait.Pause(.3f);
        Check(!Negotiations.IsRefused(refused), "a nemesis refuses although the other has left");
    }

    private static IEnumerable<Wait> Renewal()
    {
        PlusOfferTests.On("SigningBonus");
        var three = Ready(3);
        var player = P(three[0]);
        PersonOfferTests.Character(player, 0, 0);
        var offer = Sent(player, PlusOfferTests.NewTerms(0, 0));
        Same(10_000, Asked(offer), "without a rival");
        Put(three[0], three[1], 12, Rival);
        Same(11_000, Asked(offer), "with a rival");
        Put(three[0], three[2], 30, Nemesis);
        Same(12_500, Asked(offer), "with a nemesis, and nothing adds up");
        Check(!Negotiations.IsRefused(offer), "a renewal is refused because of a nemesis");
        Set(Mod, Setting, false);
        Same(10_000, Asked(offer), "with Rivalries off");
        yield break;
    }

    // Defeats

    private static IEnumerable<Wait> Defeat(string how)
    {
        var five = RequestTests.Team();
        Set(Mod, Setting, true);
        Days(1);
        var (one, other, nemesis) = (five[2], five[3], how == "nemeses");
        Put(one, other, nemesis ? 30 : 14, nemesis ? Nemesis : Rival);
        if (how == "the setting off") Set(Mod, Setting, false);
        var squad = GlobalValues.DataTeam.MainSquad;
        var sixth = GlobalValues.DataTeam.GetAllPlayers().Snapshot().FirstOrDefault(p => !five.Contains(p.Id))?.Id;
        if (how == "one on the bench")
        {
            SkipIf(sixth == null, "needs a sixth player");
            squad.Remove(sixth!);
            squad[squad.IndexOf(other)] = sixth!;
        }
        // The fifth is nobody's rival.
        void Lost(int steps, string when) => Same((7 - steps, 7 - steps, 7), (Mood(one), Mood(other), Mood(five[4])), "morale " + when);

        RequestTests.Play(how == "a win");
        if (how is not ("rivals" or "nemeses"))
        {
            Lost(0, "after the match");
            yield break;
        }
        Lost(1, "after the defeat");
        foreach (var wait in LoadHere()) yield return wait;
        Lost(1, "after loading");
        Days((nemesis ? 14 : 28) - 2);
        Cheer(five);
        RequestTests.Play(false);
        Lost(0, "after a defeat a day too early to cost another step");
        RequestTests.Play(false);
        Lost(1, "after the next one that counts");
    }

    // Letters

    private static object Level(bool nemesis) => Choice(Store + "+Feeling", nemesis ? "Nemesis" : "Rival");

    private static IEnumerable<Wait> Letter()
    {
        var four = Ready(4);
        Put(four[0], four[1], 14, Rival, told: -1);
        Days(1);
        Same(1, PlusPlaceTests.Mails(Rivals), "letters about new rivals");
        var mail = DataEmails.Emails.Snapshot().Single(e => e.Subject?.Contains(Rivals) == true);
        Check(new[] { four[0], four[1] }.All(id => mail.Subject.Contains(P(id).Nick)), $"the subject: {mail.Subject}");
        Ask(Store, "OpenMail", mail);
        yield return Wait.Until(() => PersonWordsTests.OnCard("After a run of defeats") && PersonWordsTests.OnCard("Talk to both"), "the reason and the button", 5f);
        Ask(Store, "Hide", four[1], true);
        yield return Wait.Until(() => !PersonWordsTests.OnCard("After a run of defeats"), "a card without the hidden player", 5f);
        Ask(Store, "Hide", four[1], false);
        foreach (var wait in LoadHere()) yield return wait;
        Days(20);
        Same(1, PlusPlaceTests.Mails(Rivals), "letters three weeks later");

        Put(four[2], four[3], 30, Nemesis, told: -1);
        Set(Mod, Setting, false);
        Days(2);
        Same(0, PlusPlaceTests.Mails(Nemeses), "letters with the setting off");
        Set(Mod, Setting, true);
        Days(1);
        Same((1, 1), (PlusPlaceTests.Mails(Nemeses), PlusPlaceTests.Mails(Rivals)), "letters about nemeses and rivals");
    }

    private static IEnumerable<Wait> Talk(bool nemesis)
    {
        var five = RequestTests.Team();
        Set(Mod, Setting, true);
        Days(1);
        var (one, other) = (five[2], five[3]);
        Put(one, other, nemesis ? 30 : 14, nemesis ? Nemesis : Rival);
        var before = (Mood(one), Mood(other));
        Ask(Store, "TalkToBoth", one, other, Level(!nemesis));
        Same((before, $"{other} {(nemesis ? "Nemesis" : "Rival")}"), ((Mood(one), Mood(other)), Kinds(one)), "a talk about another level");
        Ask(Store, "TalkToBoth", one, other, Level(nemesis));
        var after = ((before.Item1 - 1, before.Item2 - 1), nemesis ? $"{other} Rival" : "");
        Same(after, ((Mood(one), Mood(other)), Kinds(one)), "morale and the page after the talk");
        Ask(Store, "TalkToBoth", one, other, Level(nemesis));
        Ask(Store, "TalkToBoth", one, other, Level(false));
        Same(after, ((Mood(one), Mood(other)), Kinds(one)), "after a double click");
        foreach (var wait in LoadHere()) yield return wait;
        Ask(Store, "TalkToBoth", one, other, Level(false));
        Days(14);
        Ask(Store, "TalkToBoth", one, other, Level(false));
        Same(after, ((Mood(one), Mood(other)), Kinds(one)), "after loading and two weeks");
        if (!nemesis) yield break;
        foreach (var wait in PersonWordsTests.Page(P(one))) yield return wait;
        Check(PersonWordsTests.Shows("Next talk from") && !PersonWordsTests.Shows("Talk to both"), "the page offers a second talk");
    }

    // Them or me

    private static JsonNode Row()
    {
        SaveNow();
        return Read()[Part]!["Demands"]!.AsArray().Single()!;
    }

    private static IEnumerable<Wait> Asks(string how)
    {
        var four = Ready(4);
        Put(four[0], four[1], 30, Nemesis, told: 5);
        Put(four[2], four[3], 30, Nemesis, told: 0); // Only one demand in six months.
        Days(1);
        Same(0, Demands, "demands six days after the letter");
        Days(1);
        Same(1, Demands, "demands a week after the letter");
        var mail = DataEmails.Emails.Snapshot().Single(e => e.Subject?.Contains(Demand) == true);
        var writer = mail.Author.AuthorId;
        Check(four.Take(2).Contains(writer), "somebody else writes");
        var other = writer == four[0] ? four[1] : four[0];
        var id = Row()["Id"]!.GetValue<string>();
        int Notices() => PlusPlaceTests.Mails(P(writer).Nick + PersonMailTests.Notice);
        Ask(Store, "OpenMail", mail);
        yield return Wait.Until(() => new[] { "Talk to both", "Review release", "Both stay" }.All(PersonWordsTests.OnCard), "the three answers", 5f);
        DataFinances.Club.OperationalBudget = 1_000_000_000;
        var money = PersonTalkTests.Money;

        switch (how)
        {
            case "both stay":
                Ask(Store, "AnswerBothStay", id);
                Ask(Store, "AnswerBothStay", id);
                Same(money, PersonTalkTests.Money, "money after a click");
                foreach (var wait in LoadHere()) yield return wait;
                Days(6);
                Same(0, Notices(), "notices in the week after the demand");
                Days(2);
                break;
            case "no answer":
                Days(14);
                Same(0, Notices(), "notices on the last day to answer");
                Days(1);
                break;
            case "a talk":
                Ask(Store, "TalkToBoth", writer, other, Level(true));
                break;
            case "a release":
                Ask(Store, "ReviewRelease", id);
                var popup = PopupCreator.Instance._contractFirePopup;
                yield return Wait.Until(() => popup.gameObject.activeInHierarchy, "the game's own window", 5f);
                Same((money, true), (PersonTalkTests.Money, DataTeam.IsOwnedByUser(P(other).TeamId)), "money and the player before Confirm");
                popup.gameObject.SetActive(false);
                ContractEngine.Instance.FirePlayer(P(other));
                yield return Wait.Pause(.3f);
                break;
            case "the setting off":
                Set(Mod, Setting, false);
                break;
            case "the other leaves later":
                Ask(Store, "AnswerBothStay", id);
                Days(8);
                Same((1, true), (Notices(), (bool)Ask(Store, "Judging", writer)!), "the notice");
                RosterTests.Sign(P(other), Experiments.Rivals().First(t => !t.IsAcademy && !t.IsDisbanded && !DataTeam.IsOwnedByUser(t)));
                Days(1);
                Same(false, Ask(Store, "Judging", writer), "a notice although the other has left");
                yield break;
        }
        var expected = how is "both stay" or "no answer" ? 1 : 0;
        if (expected == 0) Days(25);
        Same((expected, 1), (Notices(), Demands), "notices and demands in the end");
    }

    // The cheat, the national teams

    private static IEnumerable<Wait> Cheat()
    {
        var three = Ready(3);
        SkipIf(P(three[0]).TeamId != P(three[1]).TeamId, "needs two of one team");
        bool Choose() => (bool)Ask(Store, "ChooseRival", P(three[0]), P(three[1]))!;
        Check(!Choose(), "a rival named without the cheat");
        Set(Mod, "Cheats:Enabled", true);
        Set(Mod, "ChooseRivals", true);
        Set(Mod, Setting, false);
        Check(!Choose(), "a rival named with Rivalries off");
        Set(Mod, Setting, true);
        Check(Choose() && !Choose(), "two rivals named once");
        foreach (var wait in PersonWordsTests.Page(P(three[0]))) yield return wait;
        Check(PersonWordsTests.Shows("Chosen by you") && PersonWordsTests.Shows("Name a rival") && PersonWordsTests.Shows("Remove"), "the row and its links");
        foreach (var wait in LoadHere()) yield return wait;
        Days(2);
        Same(($"{three[1]} Rival", 0), (Kinds(three[0]), PlusPlaceTests.Mails(Rivals)), "the page after loading, and letters about it");
        Ask(Store, "RemoveRival", three[0], three[1]);
        Same("", Kinds(three[0]), "the page after removing");
        for (var i = 0; i < 5; i++)
        {
            Play(new[] { three[0], three[1] }, 0, 5);
            Days(7);
        }
        Same("", Kinds(three[0]), "a removed pair came back by itself");
    }

    private static IEnumerable<Wait> Bonds()
    {
        var four = Ready(4);
        DuoTests.Friends(four[0], four[1]);
        Put(four[0], four[2], 14, Rival);
        Put(four[0], four[3], 30, Nemesis);
        RosterTests.Sign(P(four[3]), Experiments.Rivals().First(t => !t.IsAcademy && !t.IsDisbanded && !DataTeam.IsOwnedByUser(t)));
        string Of(int at) => Ask(Store, "BondOf", four[0], four[at])!.ToString()!;
        bool Rivals(int at) => (bool)Ask(Store, "AreRivals", four[at], four[0])!;
        Same(("Best", "Rival", "Nemesis"), (Of(1), Of(2), Of(3)), "a friend, a rival and a nemesis at another club");
        Same((false, true, true), (Rivals(1), Rivals(2), Rivals(3)), "who are rivals");
        Ask(Store, "Hide", four[2], true);
        Same(("Rival", $"{four[1]} Best, {four[3]} Nemesis"), (Of(2), Kinds(four[0])), "a hidden rival counts and isn't shown");
        Ask(Store, "SetNeutral", four[2], true);
        Same(("None", false), (Of(2), Rivals(2)), "a neutral player");
        Ask(Store, "SetNeutral", four[2], false);
        Set(Mod, Setting, false);
        Same(("Best", "None", "None"), (Of(1), Of(2), Of(3)), "with Rivalries off");
        Set(Mod, Setting, true);
        Set(Mod, "QPPersonality", false);
        Same(("None", "None"), (Of(1), Of(3)), "with Personality off");
        yield break;
    }

    // Files and errors

    private static IEnumerable<Wait> Older()
    {
        var two = Ready(2);
        Play(two, 0, 5);
        var people = "";
        foreach (var wait in Edit(record =>
        {
            record.AsObject().Remove(Part);
            people = record["People"]!.ToJsonString();
        })) yield return wait;
        Days(2);
        SaveNow();
        Same(people, Read()["People"]!.ToJsonString(), "the characters");
        Same((Today, 0), (Read()[Part]!["Day"]!.GetValue<int>(), Read()[Part]!["Grudges"]!.AsObject().Count), "the new section: its last day, and no points for results from before it");
        Same((0, 0), (PlusPlaceTests.Mails(Rivals), Demands), "letters");
    }

    private static IEnumerable<Wait> Unread(bool newer)
    {
        var two = Ready(2);
        Put(two[0], two[1], 14, Rival, told: -1);
        var original = "";
        foreach (var wait in Edit(record =>
        {
            record[Part]![newer ? "Version" : "From"] = newer ? 99 : -1;
            record[Part]!["Later"] = "keep this";
            original = record[Part]!.ToJsonString();
        })) yield return wait;
        Days(1);
        SaveNow();
        Same(("", 0), (Kinds(two[0]), PlusPlaceTests.Mails(Rivals)), "the page and letters from a section that rests");
        Same(original, Read()[Part]!.ToJsonString(), "the unread section");
        Others();
    }

    private static IEnumerable<Wait> Failure()
    {
        var three = Ready(3);
        Put(three[0], three[1], 14, Rival);
        DuoTests.Friends(three[0], three[2]);
        PersonStepsTests.In(Part, _ => throw new InvalidOperationException("on purpose"));
        var errors = Errors.Take();
        Check(errors.Count == 1 && errors[0].Contains("on purpose"), "the part didn't report just the expected error");
        Same($"{three[2]} Best", Kinds(three[0]), "the friend stays on the page");
        Days(1);
        Others();
        foreach (var wait in LoadHere()) yield return wait;
        Same($"{three[2]} Best, {three[1]} Rival", Kinds(three[0]), "the page once the career is opened again");
    }

    private static void Others()
    {
        SaveNow();
        foreach (var other in new[] { "Requests", "Duos", "Moves" }) Same(Today, Read()[other]!["Day"]!.GetValue<int>(), $"the last day of {other}");
    }
}
