using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PersonMatterTests;
using static QualityLib.TestTools.PersonTalkTests;
using static QualityLib.TestTools.PersonTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

internal static class PersonStepsTests
{
    private const string Mod = PlusTests.Mod, Store = "PersonCharacter";
    private static readonly string[] Parts = { "Requests", "Duos", "Moves" };

    internal static void Register()
    {
        Test("S1 floor, return and four weeks of recovery", Steps);
        Test("S1 the game saved a step before the characters", Behind);
        Test("S1 one step after a handover on request", Handover);
        Test("S1 a week between notices", Notices);
        Test("S1 two steps lost, both come back", TwoLost);
        foreach (var name in Parts)
        {
            Test($"S2 failure in {name}", () => Failure(name));
            foreach (var newer in new[] { false, true })
                Test($"S3 {(newer ? "newer" : "damaged")} {name}", () => Unread(name, newer));
        }

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("person: steps " + name, Mod, () => Run(run), opens: true);

        static IEnumerable<Wait> Run(Func<IEnumerable<Wait>> run)
        {
            foreach (var wait in Fresh(null)) yield return wait;
            foreach (var wait in LoanContractDateTests.WithCleanCareer(run)) yield return wait;
        }
    }

    internal static void In(string name, Action<object> run) => Ask(Store, "WithPart", Ask(Store, "get_Current"), name, run);

    private static object? Lose(string id, string name = "Requests")
    {
        object? loss = null;
        In(name, _ => loss = Ask(Store, "LoseStep", id));
        return loss;
    }

    private static int Today => (int)(GlobalValues.CurrentDate.Ticks / TimeSpan.TicksPerDay);

    private static IEnumerable<Wait> Steps()
    {
        var five = Start();
        var book = Ask(Store, "get_Current");
        Set(Mod, "QPPersonality", false);
        Action<object> tryLoss = _ => Ask(Store, "LoseStep", five[0]);
        Ask(Store, "WithPart", book, "Requests", tryLoss);
        Same(Same7, Moods(five), "a fall with Personality off");
        Enable();
        P(five[0]).MentalStatus._currentStatus = (MentalStatusType)5;
        P(five[1]).MentalStatus._currentStatus = (MentalStatusType)4;
        var day = Today;
        foreach (var id in five) Lose(id);
        foreach (var id in five) Lose(id, "Duos");
        Same("4 4 6 6 6", Moods(five), "one step at most across both parts");
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        Lose(five[2], "Duos");
        Same("4 4 6 6 6", Moods(five), "another step after loading");

        P(five[2]).MentalStatus.ShiftStatus(-1, MentalChangeReason.MatchLoss);
        P(five[3]).MentalStatus.ShiftStatus(1, MentalChangeReason.PositiveDialog);
        In("Requests", _ =>
        {
            foreach (var id in five.Skip(2).Take(2))
            {
                var loss = Ask(Store, "StepOn", id, day);
                Ask(Store, "GiveStep", loss);
                Ask(Store, "GiveStep", loss);
            }
        });
        Same("4 4 6 7 6", Moods(five), "one return, capped at the earlier level");
        void Recover() => P(five[4]).MentalStatus.ShiftStatus(1, MentalChangeReason.MoraleRecovery);
        Recover();
        Same("4 4 6 7 6", Moods(five), "a lift on the first day");
        Set(Mod, "QPPersonality", false);
        Days(3);
        P(five[0]).MentalStatus.ShiftStatus(1, MentalChangeReason.MoraleRecovery);
        Same("5 4 6 7 6", Moods(five), "the hold stayed on with Personality off");
        Enable();
        Days(28);
        Recover();
        Same("5 4 6 7 6", Moods(five), "a lift on the last day of the hold");
        Days(1);
        Recover();
        Same("5 4 6 7 7", Moods(five), "recovery after four counted weeks");
    }

    private static IEnumerable<Wait> TwoLost()
    {
        var five = Start();
        var first = Today;
        Lose(five[1]);
        Days(1);
        var second = Today;
        Lose(five[1], "Duos");
        Same("7 5 7 7 7", Moods(five), "two falls on two days");
        In("Requests", _ => Ask(Store, "GiveStep", Ask(Store, "StepOn", five[1], first)));
        In("Duos", _ => Ask(Store, "GiveStep", Ask(Store, "StepOn", five[1], second)));
        Same(Same7, Moods(five), "morale once both came back");
        yield break;
    }

    private static IEnumerable<Wait> Behind()
    {
        var five = Start();
        var day = Today;
        var loss = Lose(five[1]);
        P(five[1]).MentalStatus.ShiftStatus(-1, MentalChangeReason.MatchLoss);
        SaveNow();
        var earlier = Read().ToJsonString();
        Lose(five[0]);
        Ask(Store, "GiveStep", loss);
        Same("6 6 7 7 7", Moods(five), "before loading");
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot, () => File.WriteAllText(FileHere, earlier))) yield return wait;
        Lose(five[0]);
        In("Requests", _ => Ask(Store, "GiveStep", Ask(Store, "StepOn", five[1], day)));
        Same("6 6 7 7 7", Moods(five), "the same fall or return twice");
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        Lose(five[0], "Duos");
        Same("6 6 7 7 7", Moods(five), "the same fall after saving again");
        for (var i = 0; i < 2; i++) In("Requests", _ => Ask(Store, "GiveStep", Ask(Store, "StepOn", five[0], day)));
        Same("7 6 7 7 7", Moods(five), "the return of a fall our file didn't know");
    }

    /// <summary>The IGL who gave the role up on request yesterday has lost a step for that this morning.</summary>
    private static IEnumerable<Wait> Handover()
    {
        var five = Start();
        SaveNow();
        var record = Read();
        record["IglSwitch"]!["List"] = new JsonArray(new JsonObject
        {
            ["Id"] = "made-up", ["Day"] = Today - 1, ["Old"] = five[0], ["New"] = five[1], ["How"] = 1, ["Asked"] = "made-up", ["Until"] = Today + 28, ["Done"] = true,
            ["Losses"] = new JsonArray(new JsonObject { ["Id"] = five[0], ["Voice"] = 1, ["Steps"] = 1, ["Tried"] = 1, ["Before"] = 7, ["After"] = 6, ["Way"] = 1, ["HeldUntil"] = Today + 28 })
        });
        foreach (var wait in Load(SlotController.CurrentSlot, () => File.WriteAllText(FileHere, record.ToJsonString()))) yield return wait;
        foreach (var id in five.Take(2)) Lose(id, "Duos");
        Same("7 6 7 7 7", Moods(five), "a second step for the IGL, and one for somebody else");
        Days(1);
        Lose(five[0], "Duos");
        Same("6 6 7 7 7", Moods(five), "a step the day after");
    }

    private static IEnumerable<Wait> Notices()
    {
        var five = Start();
        int Letters() => DataEmails.Emails.Snapshot().Count(e => e.Subject?.Contains(PersonMailTests.Notice) == true);
        var before = Letters();
        void Send(int index) => Ask(Store, "Notify", P(five[index]));
        Send(0);
        Days(6);
        Send(1);
        Same(before + 1, Letters(), "two notices in a week");
        Days(1);
        Send(0);
        Same(before + 1, Letters(), "two matters for one player");
        Send(1);
        Same(before + 2, Letters(), "no notice a week later");
        yield break;
    }

    private static IEnumerable<Wait> Failure(string name)
    {
        var five = Break();
        var day = Today;
        var player = five[4];
        var before = (int)P(player).MentalStatus.CurrentStatus;
        In(name, sections =>
        {
            if (name != "Moves") Ask(Store, "LoseStep", player);
            var part = Ask(Store, "PartOf", sections, name)!;
            part.GetType().GetProperty("Other")!.SetValue(part, new Dictionary<string, JsonElement> { ["Before"] = JsonSerializer.SerializeToElement(day) });
            throw new InvalidOperationException("on purpose");
        });
        var errors = Errors.Take();
        Check(errors.Count == 1 && errors[0].Contains("on purpose"), "the part didn't report just the expected error");
        Same(name == "Moves" ? before : before - 1, (int)P(player).MentalStatus.CurrentStatus, "morale at the error");
        Lose(player, name == "Requests" ? "Duos" : "Requests");
        Same(before - 1, (int)P(player).MentalStatus.CurrentStatus, "one fall across an error and the next part");
        Days(1);
        SaveNow();
        var record = Read();
        Same(day, record[name]!["Before"]!.GetValue<int>(), "work lost before the error");
        Same(day, record[name]!["Day"]!.GetValue<int>(), "the failed part ran again");
        Others(name, five);
        yield break;
    }

    private static IEnumerable<Wait> Unread(string name, bool newer)
    {
        var five = Break();
        SaveNow();
        var record = Read();
        record[name]![newer ? "Version" : "Day"] = newer ? 99 : -1;
        record[name]!["Later"] = "keep this";
        var original = record[name]!.ToJsonString();
        foreach (var wait in Load(SlotController.CurrentSlot, () => File.WriteAllText(FileHere, record.ToJsonString()))) yield return wait;
        Days(1);
        SaveNow();
        Same(original, Read()[name]!.ToJsonString(), "the unread section changed");
        Others(name, five);
    }

    private static void Others(string name, string[] five)
    {
        var record = Read();
        Same(Today, record["Saved"]!.GetValue<int>(), "the save after a failure");
        foreach (var other in Parts.Where(n => n != name).Append("Words").Append("IglTalk"))
            Same(Today, record[other]!["Day"]!.GetValue<int>(), $"{other} stopped with {name}");
        Check(!Agreed(P(five[0])), "the IGL signed after a broken agreement");
        Check(Agreed(P(five[2])), "a team-mate refused too, so this proves nothing");

        static bool Agreed(DataPlayer player)
        {
            player.WantsTransfer = false;
            var offer = PlusOfferTests.Offer(player, player.ComputeWage(GlobalValues.TeamId, false) * 3) ?? throw new TestFailed("no renewal");
            ContractEngine.Instance.CreateSigningContractEmail(offer);
            return PlusPlaceTests.IsAgreed(offer);
        }
    }
}
