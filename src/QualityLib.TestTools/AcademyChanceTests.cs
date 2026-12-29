using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.DuoTests;
using static QualityLib.TestTools.PersonMatterTests;
using static QualityLib.TestTools.PersonTalkTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>
/// QP Personality: an academy player asks for a chance after a poor run of the third of the five. Judged by letters, morale and squads in the game.
/// </summary>
internal static class AcademyChanceTests
{
    private const string Mod = PlusTests.Mod, Store = "PersonCharacter", Part = "AcademyChances", Setting = "PersonAcademyChances";
    private const string Letter = ": can I have a chance?";

    private static string[] _five = Array.Empty<string>();
    private static string _writer = "";

    private static string Target => _five[2];
    private static int Today => RequestTests.Today;
    private static int Letters => PlusPlaceTests.Mails(Letter);
    private static int Notices => PlusPlaceTests.Mails(P(_writer).Nick + PersonMailTests.Notice);

    internal static void Register()
    {
        Test("the letter, its card and the page", Asks);
        Test("the best one with the role writes", Best);
        Test("a lead of five hundredths is enough", () => Limits(_ => { }, true, fourth: 95));
        Test("the fourth is too close", () => Limits(_ => { }, false, fourth: 94));
        Test("the last series was good", () => Limits(form => form[9]!["Ratings"]![Target] = 100, false));
        Test("only seven starts", () => Limits(form => { for (var i = 0; i < 3; i++) form[i]!["Ratings"]!.AsObject().Remove(Target); }, false));
        Test("a missing rating in the last series", () => Limits(form => form[9]!["Ratings"]!.AsObject().Remove(Target), false));
        Test("only nine series", () => Limits(form => form.RemoveAt(0), false));
        Test("nobody plays the same role", OtherRole);
        foreach (var setting in new[] { Setting, "QPPersonality" }) Test($"nothing with {setting} off", () => Off(setting));
        Test("ratings of a real series", Ratings);
        Test("a trial kept", TrialKept);
        Test("a trial broken", TrialBroken);
        Test("a start later on", LaterKept);
        Test("no start in twelve weeks", LaterBroken);
        foreach (var answered in new[] { true, false }) Test(answered ? "not yet" : "no answer", () => Refused(answered));
        Test("the writer leaves", WriterLeaves);
        Test("the other player leaves", TargetLeaves);
        Test("days with the setting off don't count", Paused);
        Test("a file from 0.21.1", Older);
        foreach (var newer in new[] { false, true }) Test(newer ? "a newer section" : "a damaged section", () => Unread(newer));
        Test("an error stops only this part", Failure);

        static void Test(string name, Func<IEnumerable<Wait>> run) => Tests.BuiltIn("person: academy chance, " + name, Mod, () => RequestTests.Run(run), opens: true);
    }

    /// <summary>One academy player shares the third starter's role, and ten series are on record in which that starter was last. The letter is due tomorrow.</summary>
    private static IEnumerable<Wait> Poor(int fourth = 105, Action<JsonArray>? change = null)
    {
        _five = RequestTests.Team();
        var academy = Experiments.Academy().GetAllPlayers().Snapshot();
        foreach (var player in academy)
        {
            ComingUpTests.Hire(player);
            TrainingRoleTests.Give(player, PlayerMainRole.AWPer);
            (player.IsIGL, player.WillRetire) = (false, false);
            if (player.PhysicalStatus is { } status) status.CurrentStatus = PhysicalStatusType.Active;
            player.Attributes.SetValue(AttributeType.StressResistance, 0f, false, false);
        }
        _writer = academy[0].Id;
        TrainingRoleTests.Give(P(_writer), PlayerMainRole.Rifler);
        TrainingRoleTests.Give(P(Target), PlayerMainRole.Rifler);
        Cheer(new[] { _writer });
        SkipIf(Ask(Store, "WhyNotPromote", P(_writer)) != null, "needs room in the main team and no LAN tournament");
        Set(Mod, Setting, true);
        Days(1);
        SaveNow();
        var record = Read();
        var form = new JsonArray(Enumerable.Range(0, 10).Select(i =>
        {
            var ratings = new JsonObject();
            foreach (var (id, index) in _five.Select((id, index) => (id, index))) ratings[id] = index == 2 ? 90 : index == 3 ? fourth : 110;
            return (JsonNode)new JsonObject { ["Id"] = $"made-up-{i}", ["Day"] = Today - 30 + 3 * i, ["Ratings"] = ratings };
        }).ToArray());
        change?.Invoke(form);
        record[Part]!["Form"] = form;
        foreach (var wait in RequestTests.Open(record)) yield return wait;
        Same(0, Letters, "letters before the run is judged");
    }

    private static IEnumerable<Wait> Asked()
    {
        foreach (var wait in Poor()) yield return wait;
        Days(1);
        Same(1, Letters, "letters after a poor run");
    }

    private static JsonNode Row()
    {
        SaveNow();
        return Read()[Part]!["Tryouts"]!.AsArray().Single()!;
    }

    private static void Answer(string how) => Ask(Store, "AnswerTryout", Row()["Id"]!.GetValue<string>(), Choice(Store + "+TryState", how));

    private static DataEmail Mail() => DataEmails.Emails.Snapshot().Single(e => e.Subject?.Contains(Letter) == true);

    /// <summary>You bring the writer up and start them for the last of the five.</summary>
    private static void Start()
    {
        var team = GlobalValues.DataTeam;
        Move(_writer, team);
        team.MainSquad.Remove(_writer);
        team.MainSquad[team.MainSquad.IndexOf(_five[4])] = _writer;
        Check(team.GetMainSquadPlayers().Snapshot().Any(p => p.Id == _writer), "the writer isn't in the five");
    }

    private static string Squads()
    {
        var team = GlobalValues.DataTeam;
        return string.Join(" | ", new[] { team.MainSquad, team.FullSquad, team.GetAcademyTeam().FullSquad }.Select(s => string.Join(" ", s.Snapshot())));
    }

    // The letter

    private static IEnumerable<Wait> Asks()
    {
        foreach (var wait in Asked()) yield return wait;
        var mail = Mail();
        Same((P(_writer).Nick + Letter, _writer), (mail.Subject, mail.Author.AuthorId), "the subject and the sender");
        Ask(Store, "OpenMail", mail);
        yield return Wait.Until(() => PersonWordsTests.OnCard($"{P(Target).Nick} has been rated last in the five, at 0.90."), "the reason on the card", 5f);
        Check(new[] { "A trial", "Later", "Not yet" }.All(PersonWordsTests.OnCard), "an answer is missing");
        Ask(Store, "Hide", Target, true);
        yield return Wait.Until(() => !PersonWordsTests.OnCard(P(Target).Nick), "a card without the hidden player", 5f);
        Ask(Store, "Hide", Target, false);
        foreach (var wait in PersonWordsTests.Page(P(_writer))) yield return wait;
        Check(PersonWordsTests.Shows("A chance in the first team"), "the open question isn't on the writer's page");
        Set(Mod, Setting, false);
        yield return Wait.Until(() => !PersonWordsTests.Shows("A chance in the first team"), "a page without the question while the setting is off", 5f);
    }

    private static IEnumerable<Wait> Best()
    {
        foreach (var wait in Poor()) yield return wait;
        var three = GlobalValues.DataTeam.GetAcademyTeam().GetAllPlayers().Snapshot().OrderByDescending(p => p.Id == _writer).Take(3).ToList();
        foreach (var player in three) TrainingRoleTests.Give(player, PlayerMainRole.Rifler);
        var best = three.OrderByDescending(p => p.Rating).ThenBy(p => p.Id, StringComparer.Ordinal).First();
        Days(1);
        Same(1, Letters, "letters with three who could write");
        Same(best.Id, Mail().Author.AuthorId, "the one who writes");
    }

    private static IEnumerable<Wait> Limits(Action<JsonArray> change, bool comes, int fourth = 105)
    {
        foreach (var wait in Poor(fourth, change)) yield return wait;
        Days(1);
        Same(comes ? 1 : 0, Letters, "letters");
    }

    private static IEnumerable<Wait> OtherRole()
    {
        foreach (var wait in Poor()) yield return wait;
        TrainingRoleTests.Give(P(_writer), PlayerMainRole.AWPer);
        Days(1);
        Same(0, Letters, "letters from somebody with another role");
        TrainingRoleTests.Give(P(_writer), PlayerMainRole.Rifler);
        Days(1);
        Same(1, Letters, "letters once the role fits");
    }

    private static IEnumerable<Wait> Off(string setting)
    {
        foreach (var wait in Poor()) yield return wait;
        Set(Mod, setting, false);
        Days(3);
        Same((0, 7), (Letters, Mood(_writer)), "letters and morale while off");
    }

    /// <summary>The ratings behind the letter against the maps the game has saved.</summary>
    private static IEnumerable<Wait> Ratings()
    {
        _five = RequestTests.Team();
        Set(Mod, Setting, true);
        Days(1);
        var match = MatchSaveTests.ScheduledMatch();
        var maps = MatchesEngine.Instance.GenerateSeriesMaps(match, MatchesEngine.ResolveSeries(match), 0).Snapshot();
        match.IsMatchOver = true;
        GlobalValues.TodayMatches.Remove(match);
        Check(maps.Count > 0 && match.MapStats.Count == maps.Count, "the game didn't keep the maps");
        Days(1);
        SaveNow();
        var row = Read()[Part]!["Form"]!.AsArray().Single(f => f!["Id"]!.GetValue<string>() == match.Id)!["Ratings"]!.AsObject();
        Same(5, row.Count, "starters with a rating");
        foreach (var id in _five)
        {
            var sum = maps.Select(m => PlayerStats.Of(m._playerStats[id])).Aggregate((a, b) => a + b);
            Check(Math.Abs(sum.Rating * 100 - row[id]!.GetValue<int>()) <= .51, $"{P(id).Nick} has {row[id]} instead of {sum.Rating:0.000}");
        }
        yield break;
    }

    // The promises

    private static IEnumerable<Wait> TrialKept()
    {
        foreach (var wait in Asked()) yield return wait;
        var before = (Squads(), PersonTalkTests.Money);
        Answer("Trial");
        Same(before, (Squads(), PersonTalkTests.Money), "the squads and the money after a click");
        Days(1);
        Same(before.Item1, Squads(), "the squads a day later");
        Start();
        for (var i = 0; i < 3; i++) RequestTests.Play(false);
        // The rest of the five series doesn't matter any more.
        GlobalValues.DataTeam.MainSquad[GlobalValues.DataTeam.MainSquad.IndexOf(_writer)] = _five[4];
        for (var i = 0; i < 4; i++) RequestTests.Play(false);
        Days(10);
        Same((0, 7), (Notices, Mood(_writer)), "notices and morale after a kept trial");
    }

    private static IEnumerable<Wait> TrialBroken()
    {
        foreach (var wait in Asked()) yield return wait;
        Answer("Trial");
        Days(1);
        for (var i = 0; i < 2; i++) RequestTests.Play(false);
        foreach (var wait in Reload()) yield return wait;
        Days(8);
        Same(0, Notices, "notices while three of five are still possible");
        RequestTests.Play(false);
        Days(1);
        Same((1, 7), (Notices, Mood(_writer)), "notices and morale once the trial can't be kept");
        foreach (var wait in Reload()) yield return wait;
        Days(8);
        Same((1, 1), (Notices, Letters), "notices and letters after loading and another week");
    }

    private static IEnumerable<Wait> LaterKept()
    {
        foreach (var wait in Asked()) yield return wait;
        Answer("Later");
        Answer("Later");
        Same(6, Mood(_writer), "morale after putting it off");
        foreach (var wait in Reload()) yield return wait;
        Days(1);
        Same(6, Mood(_writer), "morale after loading");
        Start();
        RequestTests.Play(false);
        Same(7, Mood(_writer), "morale after a start");
        foreach (var wait in Reload()) yield return wait;
        Days(90);
        Same((0, 7), (Notices, Mood(_writer)), "notices and morale after twelve weeks");
    }

    private static IEnumerable<Wait> LaterBroken()
    {
        foreach (var wait in Asked()) yield return wait;
        Answer("Later");
        Days(1);
        RequestTests.Play(false);
        Days(82);
        Same(0, Notices, "notices on the last day");
        Days(1);
        Same(1, Notices, "notices the day after");
        Days(8);
        Same((1, 6), (Notices, Mood(_writer)), "notices and morale another week later");
    }

    private static IEnumerable<Wait> Refused(bool answered)
    {
        foreach (var wait in Asked()) yield return wait;
        if (answered) Answer("Over");
        else
        {
            Days(14);
            Same(7, Mood(_writer), "morale on the last day to answer");
            Days(1);
        }
        Same(6, Mood(_writer), "morale after a no");
        Days(30);
        Same((6, 0, 1), (Mood(_writer), Notices, Letters), "morale, notices and letters a month later");
    }

    private static IEnumerable<Wait> WriterLeaves()
    {
        foreach (var wait in Asked()) yield return wait;
        Answer("Trial");
        Days(1);
        Move(_writer, Experiments.Rivals().First());
        for (var i = 0; i < 3; i++) RequestTests.Play(false);
        Days(10);
        Same(0, Notices, "notices from somebody who left");
        // Nothing is left open: a player who comes back doesn't bring the promise along.
        Move(_writer, GlobalValues.DataTeam);
        Days(10);
        Same(0, Notices, "notices after a return");
    }

    private static IEnumerable<Wait> TargetLeaves()
    {
        foreach (var wait in Asked()) yield return wait;
        Move(Target, Experiments.Rivals().First());
        Days(20);
        Same((7, 0), (Mood(_writer), Notices), "morale and notices once the question has no point");
    }

    // Pauses, files and errors

    private static IEnumerable<Wait> Paused()
    {
        foreach (var wait in Asked()) yield return wait;
        Set(Mod, Setting, false);
        Days(10);
        Set(Mod, Setting, true);
        Days(6);
        Same(7, Mood(_writer), "morale after sixteen days, ten of them off");
        Days(9);
        Same(6, Mood(_writer), "morale once fourteen days have counted");
    }

    private static IEnumerable<Wait> Older()
    {
        foreach (var wait in Poor()) yield return wait;
        SaveNow();
        var record = Read();
        record.AsObject().Remove(Part);
        var people = record["People"]!.ToJsonString();
        foreach (var wait in RequestTests.Open(record)) yield return wait;
        Days(2);
        SaveNow();
        Same(0, Letters, "letters without a record of the form");
        Same(people, Read()["People"]!.ToJsonString(), "the characters");
        Same(Today, Read()[Part]!["Day"]!.GetValue<int>(), "the last day of the new section");
    }

    private static IEnumerable<Wait> Unread(bool newer)
    {
        foreach (var wait in Poor()) yield return wait;
        SaveNow();
        var record = Read();
        record[Part]![newer ? "Version" : "Day"] = newer ? 99 : -1;
        record[Part]!["Later"] = "keep this";
        var original = record[Part]!.ToJsonString();
        foreach (var wait in RequestTests.Open(record)) yield return wait;
        Days(1);
        SaveNow();
        Same(0, Letters, "letters from a section that rests");
        Same(original, Read()[Part]!.ToJsonString(), "the unread section");
        Others();
    }

    private static IEnumerable<Wait> Failure()
    {
        foreach (var wait in Poor()) yield return wait;
        PersonStepsTests.In(Part, _ => throw new InvalidOperationException("on purpose"));
        var errors = Errors.Take();
        Check(errors.Count == 1 && errors[0].Contains("on purpose"), "the part didn't report just the expected error");
        Days(1);
        SaveNow();
        Same(0, Letters, "letters after an error");
        Others();
        foreach (var wait in Reload()) yield return wait;
        Days(1);
        SaveNow();
        Same(Today, Read()[Part]!["Day"]!.GetValue<int>(), "the last day of the part once the career is opened again");
        Same(0, Letters, "letters after a day nobody counted, as the form starts anew");
    }

    private static void Others()
    {
        foreach (var other in new[] { "Requests", "Duos", "Moves" }) Same(Today, Read()[other]!["Day"]!.GetValue<int>(), $"the last day of {other}");
    }

    private static IEnumerable<Wait> Reload()
    {
        SaveNow();
        return Load(SlotController.CurrentSlot);
    }
}
