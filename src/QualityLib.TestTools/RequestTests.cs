using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json.Nodes;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PersonMatterTests;
using static QualityLib.TestTools.PersonTalkTests;
using static QualityLib.TestTools.PersonTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>
/// QP Personality: the request after bad results, by letters, morale and money in the game. The first of the five is the IGL and would like to keep the
/// role, the second one speaks.
/// </summary>
internal static class RequestTests
{
    private const string Mod = PlusTests.Mod, Store = "PersonCharacter";
    private const string Talk = "we have to talk about results", Thanks = "thanks for backing me", Stepped = "7 6 7 7 7";

    internal static void Register()
    {
        Test("six lost and two wins short", () => Limits(4, .6f, 10, true));
        Test("only five lost", () => Limits(5, .7f, 10, false));
        Test("1.9 wins short", () => Limits(3, .49f, 10, false));
        Test("nine series", () => Limits(3, .6f, 9, false));
        Test("nothing with Personality off", Off);
        Test("nobody to speak", Nobody);
        foreach (var why in new[] { "has led only nine series", "is the only one" }) Test($"a new starter, as the IGL {why}", () => Reason(why));
        Test("no answer", NoAnswer);
        Test("a bet won", Won);
        Test("a bet lost", Lost);
        Test("an agreement without a wage", Agreement);
        Test("an agreement that lapses", Lapse);
        Test("an agreement can't be put off by agreeing again", AgreedAgain);
        foreach (var kept in new[] { true, false }) Test($"a new starter {(kept ? "plays" : "never plays")}", () => Starter(kept));
        foreach (var index in new[] { 0, 1 }) Test($"the {(index == 0 ? "IGL" : "speaker")} leaves", () => Leaves(index));
        Test("26 weeks without a series", TooLong);
        foreach (var count in new[] { 9, 10 }) Test($"the game's notice about a losing run with {count} series", () => Streak(count));
        foreach (var igl in new[] { true, false }) Test($"a notice settled on its last day by {(igl ? "another IGL" : "a new starter")}", () => LastDay(igl));

        static void Test(string name, Func<IEnumerable<Wait>> run) => Tests.BuiltIn("person: request, " + name, Mod, () => Run(run), opens: true);
    }

    internal static IEnumerable<Wait> Run(Func<IEnumerable<Wait>> run)
    {
        foreach (var wait in Fresh(null)) yield return wait;
        foreach (var wait in LoanContractDateTests.WithCleanCareer(run)) yield return wait;
    }

    internal static int Today => (int)(GlobalValues.CurrentDate.Ticks / TimeSpan.TicksPerDay);
    private static int Letters => PlusPlaceTests.Mails(Talk);
    private static int Notices => PlusPlaceTests.Mails(PersonMailTests.Notice);

    /// <summary>Five who mind little else. Only the second one asks for another IGL.</summary>
    internal static string[] Team()
    {
        var five = Start(old: 1, next: 0, third: 0, fourth: 0, fifth: -1);
        foreach (var player in GlobalValues.DataTeam.GetAllPlayers().Snapshot())
        {
            Lean(player, 0, 0);
            Lean(player, 1, 0);
        }
        Lean(P(five[1]), 1, -1);
        return five;
    }

    /// <summary>Writes a run of series into the file, as if they had been played, and opens the career with it.</summary>
    internal static IEnumerable<Wait> Bad(string[] five, int won = 3, float chance = .5f, int count = 10, int led = 10)
    {
        SaveNow();
        var record = Read();
        var facts = record["IglFacts"]!;
        facts["Series"] = new JsonArray(Enumerable.Range(0, count).Select(i => (JsonNode)new JsonObject
        {
            ["Id"] = $"made-up-{i}", ["Day"] = Today - 20 + i, ["Chance"] = chance, ["Won"] = i < won,
            ["Five"] = new JsonArray(five.Select(id => (JsonNode)JsonValue.Create(id)!).ToArray()), ["Leader"] = five[0], ["Free"] = false, ["Deal"] = ""
        }).ToArray());
        (facts["LedBy"], facts["Led"]) = (five[0], led);
        return Open(record);
    }

    internal static IEnumerable<Wait> Open(JsonNode record)
    {
        var text = record.ToJsonString();
        return Load(SlotController.CurrentSlot, () => File.WriteAllText(FileHere, text));
    }

    internal static JsonNode Saved(string list)
    {
        SaveNow();
        return Read()["Requests"]![list]!.AsArray().LastOrDefault() ?? throw new TestFailed($"nothing in {list}");
    }

    internal static void Answer(bool back) => Ask(Store, "AnswerRequest", Saved("Pleas")["Id"]!.GetValue<string>(), back);

    /// <summary>One series, and the day after it.</summary>
    internal static void Play(bool won, bool wait = true)
    {
        var match = MatchSaveTests.ScheduledMatch();
        MatchesEngine.ResolveSeries(match);
        var map = new MapOverallRecord(MapType.Mirage, GlobalValues.CurrentDate) { Id = $"quality-request-{Guid.NewGuid():N}" };
        MapStatsStorage.Add(map);
        match.AddMapStats(map);
        (match.Team1Score, match.Team2Score, match.IsMatchOver) = (won ? 1 : 0, won ? 0 : 1, true);
        GlobalValues.TodayMatches.Remove(match);
        if (wait) Days(1);
    }

    private static IEnumerable<Wait> Limits(int won, float chance, int count, bool comes)
    {
        var five = Team();
        foreach (var wait in Bad(five, won, chance, count)) yield return wait;
        Days(1);
        Same(comes ? 1 : 0, Letters, "letters about the results");
        Days(8);
        Same(comes ? 1 : 0, Letters, "letters a week later");
        Same(Same7, Moods(five), "morale because of a letter");
    }

    private static IEnumerable<Wait> Off()
    {
        var five = Team();
        foreach (var wait in Bad(five)) yield return wait;
        Set(Mod, "QPPersonality", false);
        Days(3);
        Play(false);
        Same((0, Same7), (Letters, Moods(five)), "letters and morale with the part off");
    }

    private static IEnumerable<Wait> Nobody()
    {
        var five = Team();
        Lean(P(five[1]), 1, 0);
        foreach (var wait in Bad(five)) yield return wait;
        Days(2);
        Same(0, Letters, "letters with nobody to write one");
        Lean(P(five[1]), 1, -1);
        Days(1);
        Same(1, Letters, "letters once somebody would write");
    }

    private static IEnumerable<Wait> Reason(string why)
    {
        var five = Team();
        var alone = why == "is the only one";
        if (alone) foreach (var id in five.Skip(1)) Lean(P(id), 3, -1);
        foreach (var wait in Bad(five, led: alone ? 10 : 9)) yield return wait;
        Days(1);
        Same(1, Letters, "letters");
        Answer(back: false); // Only a request for a new starter takes this answer.
        Play(false);
        Same(Same7, Moods(five), "morale after choosing a new starter");
    }

    private static IEnumerable<Wait> NoAnswer()
    {
        var five = Team();
        foreach (var wait in Bad(five)) yield return wait;
        Days(1);
        Play(false);
        Same(Same7, Moods(five), "morale after a series on the day of the letter");
        Play(false);
        Same(Stepped, Moods(five), "morale after a series without an answer");
        Answer(back: true);
        Same(Stepped, Moods(five), "morale after an answer that came too late");
    }

    private static IEnumerable<Wait> Won()
    {
        var five = Team();
        foreach (var wait in Bad(five)) yield return wait;
        Days(1);
        Answer(back: true);
        Answer(back: true);
        Same(Stepped, Moods(five), "morale after backing the IGL");
        Days(1);
        Play(true);
        Play(true);
        foreach (var wait in Open(Record())) yield return wait;
        Same((Stepped, 0), (Moods(five), PlusPlaceTests.Mails(Thanks)), "morale and letters after two of three wins");
        Play(true);
        Same((Same7, 1), (Moods(five), PlusPlaceTests.Mails(Thanks)), "morale and letters after three wins");
        foreach (var wait in Open(Record())) yield return wait;
        Days(10);
        Same((Same7, 1, 0), (Moods(five), PlusPlaceTests.Mails(Thanks), Notices), "morale, letters and notices ten days later");

        static JsonNode Record()
        {
            SaveNow();
            return Read();
        }
    }

    private static IEnumerable<Wait> Lost()
    {
        var five = Team();
        foreach (var wait in Bad(five)) yield return wait;
        Days(1);
        Answer(back: true);
        Days(1);
        for (var i = 0; i < 3; i++) Play(false);
        Same(0, Notices, "notices within a week of the letter");
        Days(7);
        Same((1, Stepped), (Notices, Moods(five)), "notices and morale after a lost bet");
        Days(8);
        Same((1, 1), (Notices, Letters), "notices and requests another week later");
    }

    private static IEnumerable<Wait> Agreement()
    {
        var five = Team();
        foreach (var wait in Bad(five)) yield return wait;
        Days(1);
        var next = Saved("Pleas")["Next"]!.GetValue<string>();
        Agree(five.Skip(1).First(id => id != next && id != five[4])); // Whoever is named first and then not minds, as always.
        Agree(next);
        Days(7);
        Give(next);
        Days(1);
        Same((6, 7, Budget), ((int)P(five[0]).MentalStatus.CurrentStatus, (int)P(next).MentalStatus.CurrentStatus, PersonTalkTests.Money), "the old IGL, the new one and money after a change the team asked for");
        Play(true);
        Play(true);
        Same(Same7, Moods(five), "morale after two wins");
        Days(10);
        Same(0, Notices, "notices after the change");
    }

    private static IEnumerable<Wait> Lapse()
    {
        var five = Team();
        foreach (var wait in Bad(five)) yield return wait;
        Days(1);
        Agree(Saved("Pleas")["Next"]!.GetValue<string>());
        Days(30);
        Same((0, Same7), (Notices, Moods(five)), "notices and morale while the agreement holds");
        Days(20);
        Same((1, 7, Budget), (Notices, (int)P(five[0]).MentalStatus.CurrentStatus, PersonTalkTests.Money), "notices, the IGL and money after it lapsed");
    }

    private static IEnumerable<Wait> AgreedAgain()
    {
        var five = Team();
        foreach (var wait in Bad(five)) yield return wait;
        Days(1);
        var next = Saved("Pleas")["Next"]!.GetValue<string>();
        Agree(next);
        Days(20);
        Agree(next);
        Days(20);
        Same(1, Notices, "notices once the first agreement's days are over");
    }

    private static IEnumerable<Wait> Starter(bool kept)
    {
        var five = Team();
        foreach (var wait in Bad(five, led: 9)) yield return wait;
        Days(1);
        Answer(back: false);
        if (kept)
        {
            // Somebody else played in the bad run, so the last of the five is new.
            SaveNow();
            var record = Read();
            record["Requests"]!["Pleas"]![0]!["Regulars"]!.AsArray().RemoveAt(4);
            foreach (var wait in Open(record)) yield return wait;
        }
        Days(1);
        for (var i = 0; i < 5; i++) Play(false);
        Days(3);
        Same(0, Notices, "notices after five series");
        Play(false);
        Days(8);
        Same((kept ? 0 : 1, Same7), (Notices, Moods(five)), "notices and morale after six series");
    }

    private static IEnumerable<Wait> Leaves(int index)
    {
        var five = Team();
        foreach (var wait in Bad(five)) yield return wait;
        Days(1);
        Answer(back: true);
        ContractEngine.Instance.FirePlayer(P(five[index]));
        yield return Wait.Pause(.3f);
        Days(1);
        if (index == 0) Same(7, (int)P(five[1]).MentalStatus.CurrentStatus, "the speaker once the IGL is gone");
        Days(9);
        Same(0, Notices, "notices after somebody left");
    }

    private static IEnumerable<Wait> TooLong()
    {
        var five = Team();
        foreach (var wait in Bad(five)) yield return wait;
        Days(1);
        Answer(back: true);
        Days(170);
        Same(Stepped, Moods(five), "morale before 26 weeks are over");
        Days(13);
        Same((Same7, 0), (Moods(five), Notices), "morale and notices after 26 weeks");
    }

    private static IEnumerable<Wait> LastDay(bool igl)
    {
        var five = Team();
        // The speaker minds no change of IGL, so only the notice can cost them anything.
        Lean(P(five[1]), 3, -1);
        PlusOfferTests.On(PlusClauseTests.Clauses);
        PlusClauseTests.Clause(P(five[1]), 60000, 400); // No club may use it during the test.
        foreach (var wait in Bad(five, led: igl ? 10 : 9)) yield return wait;
        Days(1);
        if (!igl) Answer(back: false);
        Days(1);
        for (var i = 0; i < (igl ? 3 : 6); i++) Play(false);
        Days(8);
        Same(1, Notices, "notices after it ended badly");
        SaveNow();
        var record = Read();
        var until = record["Clubs"]![GlobalValues.TeamId]!["Members"]![five[1]]!["Open"]!["Until"]!.GetValue<int>();
        if (!igl)
        {
            // Four starts of the last of the five count as a new starter's so far, so one more settles it.
            var plea = record["Requests"]!["Pleas"]![0]!;
            plea["Regulars"] = new JsonArray(five.Take(4).Select(id => (JsonNode)JsonValue.Create(id)!).ToArray());
            var series = plea["Series"]!.AsArray();
            for (var i = 4; i < series.Count; i++)
                series[i]!["Five"] = new JsonArray(five.Take(4).Select(id => (JsonNode)JsonValue.Create(id)!).ToArray());
            foreach (var wait in Open(record)) yield return wait;
        }
        Days(until - Today);
        var before = ((int)P(five[1]).MentalStatus.CurrentStatus, ClauseOf(five[1]));
        if (igl) Give(five[2]);
        else Play(false, wait: false);
        Days(1);
        Check((int)P(five[1]).MentalStatus.CurrentStatus >= before.Item1, "the speaker's morale fell although it was settled in time");
        Same((before.Item2, false), (ClauseOf(five[1]), P(five[1]).WantsTransfer), "the clause and a wish to leave");
        SaveNow();
        Check(Read()["Clubs"]![GlobalValues.TeamId]!["Members"]![five[1]]!["Open"] == null, "the notice is still open");

        static int ClauseOf(string id)
        {
            var terms = PlusTests.Terms(P(id))!;
            var clause = terms.GetType().GetProperty("Clause")!.GetValue(terms)!;
            return Convert.ToInt32(clause.GetType().GetProperty("Amount")!.GetValue(clause));
        }
    }

    /// <summary>What the game says about a player is given to the hook. Whether it brings a notice is up to the days after it.</summary>
    private static IEnumerable<Wait> Streak(int count)
    {
        var five = Team();
        foreach (var wait in Bad(five, chance: .3f, count: count)) yield return wait;
        Days(1);
        var hook = Choice(Store + "+Cause", "Request").GetType().DeclaringType!.GetMethod("Requested", BindingFlags.Static | BindingFlags.NonPublic) ?? throw new TestFailed("the hook is gone");
        foreach (var (index, reason) in new[] { (2, TransferRequestReason.BadStreak), (3, TransferRequestReason.LowLoyalty) })
        {
            var values = new object[] { P(five[index]), reason };
            hook.Invoke(null, values);
            Same(TransferRequestReason.None, (TransferRequestReason)values[1], $"the game's own answer to {reason}");
            Days(8);
            // One request at a time, so the second only gets through if the first was held back.
            Same(index == 2 && count == 10 ? 0 : 1, Notices, $"notices after {reason}");
        }
    }
}
