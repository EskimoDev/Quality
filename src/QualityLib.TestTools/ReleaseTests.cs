using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json.Nodes;
using UnityEngine;
using static QualityLib.TestTools.PersonMatterTests;
using static QualityLib.TestTools.PersonTalkTests;
using static QualityLib.TestTools.RequestTests;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>QP Personality: a release at half the price, by the club's money, its transactions and where the player is.</summary>
internal static class ReleaseTests
{
    private const string Mod = PlusTests.Mod, Store = "PersonCharacter", Early = "I'd like to go early";

    internal static void Register()
    {
        Test("half the price, once", Half);
        Test("without the hook", NoHook);
        Test("cancel, no money and another price", Nothing);
        Test("nothing with Personality off", Off);
        foreach (var silent in new[] { false, true }) Test($"the contract stands{(silent ? " without an answer" : "")}", () => Stands(silent));
        foreach (var gone in new[] { false, true }) Test($"stopped halfway, the player is {(gone ? "gone" : "still there")}", () => Halfway(gone));
        Test("no contract for twelve months", Refusal);

        static void Test(string name, Func<IEnumerable<Wait>> run) => Tests.BuiltIn("person: release, " + name, Mod, () => RequestTests.Run(() => Closing(run)), opens: true);

        static IEnumerable<Wait> Closing(Func<IEnumerable<Wait>> run)
        {
            try
            {
                foreach (var wait in run()) yield return wait;
            }
            finally
            {
                PersonRoleTests.CloseQuestions();
                if (CoreBreakWarning.IsOpen) CoreBreakWarning.Close();
            }
        }
    }

    private static int Letters => PlusPlaceTests.Mails(Early);
    private static int Mood(string id) => (int)P(id).MentalStatus.CurrentStatus;
    private static bool IsOurs(string id) => DataTeam.IsOwnedByUser(P(id).TeamId ?? "");
    /// <summary>All the club's money, and how many contract costs it has booked.</summary>
    private static (int Money, int Booked) Club => (DataFinances.Club.TotalBudget, DataFinances.Club.Transactions.Snapshot().Count(t => t.TypeTransaction == FinanceType.CONTRACT));

    private static string _player = "", _exit = "";

    /// <summary>A lost bet, and the letter of the fourth of the five, who likes short contracts and has five months left.</summary>
    private static IEnumerable<Wait> Letter()
    {
        var five = Team();
        _player = five[3];
        Lean(P(_player), 0, -1);
        P(_player).Contract.EndDate = GlobalValues.CurrentDate.AddMonths(5);
        foreach (var wait in Bad(five)) yield return wait;
        Days(1);
        Answer(back: true);
        Days(1);
        for (var i = 0; i < 3; i++) Play(false);
        Same(0, Letters, "letters on the day the bet was lost");
        Days(15);
        Same(1, Letters, "letters about going early");
        _exit = Saved("Exits")["Id"]!.GetValue<string>();
        DataFinances.Club.OperationalBudget = Budget;
        Check(Price(_player) > 1, "the release costs nothing, so this proves nothing");
    }

    private static int Price(string id) => P(id).Contract.ReturnPenaltyAmountSum();

    private static IEnumerable<Wait> Click(string button)
    {
        yield return Wait.Pause(.3f);
        NativeTests.Press(PersonRoleTests.IglWindow?.Content.GetComponentsInChildren<RectTransform>().FirstOrDefault(r => r.name == button) ?? throw new TestFailed($"no button {button}"));
        yield return Wait.Pause(.3f);
    }

    private static IEnumerable<Wait> Go()
    {
        Ask(Store, "AskRelease", _exit);
        foreach (var wait in Click("Release")) yield return wait;
        if (CoreBreakWarning.IsOpen) CoreBreakWarning.Confirm(); // The game's own warning about ranking points.
        yield return Wait.Pause(.3f);
    }

    private static IEnumerable<Wait> Half()
    {
        foreach (var wait in Letter()) yield return wait;
        var (before, half) = (Club, Price(_player) / 2);
        foreach (var wait in Go()) yield return wait;
        var after = (before.Money - half, before.Booked + 1);
        Same((false, after), (IsOurs(_player), Club), "the player, the money and the entries after the release");
        Ask(Store, "Release", _exit, half);
        Ask(Store, "StandBy", _exit);
        Same(after, Club, "money after a second click");
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        Days(1);
        Same((false, after), (IsOurs(_player), Club), "the player and the money after loading");

        var other = GlobalValues.DataTeam.GetAllPlayers().Snapshot().First(p => !ContractEngine.IsOnLoan(p) && p.Contract.ReturnPenaltyAmountSum() > 1);
        var (money, full) = (Club.Money, Price(other.Id));
        ContractEngine.Instance.FirePlayer(other);
        yield return Wait.Pause(.3f);
        Same(money - full, Club.Money, "money after an ordinary release");
    }

    private static IEnumerable<Wait> NoHook()
    {
        foreach (var wait in Letter()) yield return wait;
        var hook = Choice(Store + "+Cause", "Request").GetType().DeclaringType!.GetField("_halves", BindingFlags.Static | BindingFlags.NonPublic) ?? throw new TestFailed("the field is gone");
        var before = Club;
        var popup = PopupCreator.Instance._contractFirePopup;
        hook.SetValue(null, false);
        try
        {
            Ask(Store, "AskRelease", _exit);
            yield return Wait.Pause(.5f);
            Check(PersonRoleTests.IglWindow == null && popup.gameObject.activeInHierarchy, "the game's own release window didn't open");
            Same((true, before), (IsOurs(_player), Club), "the player and the money before the game's own question is answered");
        }
        finally
        {
            hook.SetValue(null, true);
            popup.gameObject.SetActive(false);
        }
    }

    private static IEnumerable<Wait> Nothing()
    {
        foreach (var wait in Letter()) yield return wait;
        var before = Club;
        Ask(Store, "AskRelease", _exit);
        foreach (var wait in Click("Cancel")) yield return wait;
        Check(PersonRoleTests.IglWindow == null, "Cancel left the question open");
        Ask(Store, "Release", _exit, Price(_player) / 2 + 1);
        Same((true, before), (IsOurs(_player), Club), "the player and the money after Cancel and another price");

        DataFinances.Club.OperationalBudget = 0;
        before = Club;
        Ask(Store, "AskRelease", _exit);
        Check(PersonRoleTests.IglWindow == null, "the question opened without the money");
        Ask(Store, "Release", _exit, Price(_player) / 2);
        Same((true, before), (IsOurs(_player), Club), "the player and the money without enough of it");
    }

    private static IEnumerable<Wait> Off()
    {
        foreach (var wait in Letter()) yield return wait;
        var (before, mood) = (Club, Mood(_player));
        Set(Mod, "QPPersonality", false);
        Ask(Store, "AskRelease", _exit);
        Ask(Store, "Release", _exit, Price(_player) / 2);
        Ask(Store, "StandBy", _exit);
        Days(40);
        Same((true, before, mood), (IsOurs(_player), Club, Mood(_player)), "the player, the money and morale with the part off");
    }

    private static IEnumerable<Wait> Stands(bool silent)
    {
        foreach (var wait in Letter()) yield return wait;
        var before = Club;
        Same(7, Mood(_player), "morale before the answer");
        if (!silent)
        {
            Ask(Store, "StandBy", _exit);
            Ask(Store, "StandBy", _exit);
            Same(6, Mood(_player), "morale after the answer");
        }
        Days(30);
        Ask(Store, "Release", _exit, Price(_player) / 2);
        Same((6, true, before), (Mood(_player), IsOurs(_player), Club), "morale, the player and the money a month later");
    }

    /// <summary>The file says that a release was begun. The game either has it or not.</summary>
    private static IEnumerable<Wait> Halfway(bool gone)
    {
        foreach (var wait in Letter()) yield return wait;
        SaveNow();
        var record = Read();
        var half = Price(_player) / 2;
        record["Requests"]!["Refusals"]!.AsArray().Add(new JsonObject { ["Person"] = _player, ["Day"] = Today, ["End"] = Today + 365, ["Sum"] = half, ["Done"] = false });
        if (gone)
        {
            foreach (var wait in Go()) yield return wait;
            SaveNow();
        }
        var before = Club;
        foreach (var wait in RequestTests.Open(record)) yield return wait;
        Ask(Store, "Release", _exit, half);
        Same((false, gone ? before : (before.Money - half, before.Booked + 1)), (IsOurs(_player), Club), "the player and the money after loading");
        yield return Wait.Pause(.3f);
    }

    private static IEnumerable<Wait> Refusal()
    {
        foreach (var wait in Letter()) yield return wait;
        foreach (var wait in Go()) yield return wait;
        Check(!IsOurs(_player), "the player is still there");
        P(_player).DaysAsFreeAgent = 60;
        DataOffers.ReleasedByUserBans.Clear(); // The game's own ban would hide ours.
        var offer = PlusOfferTests.Offer(P(_player), P(_player).ComputeWage(GlobalValues.TeamId, false) * 3) ?? throw new TestFailed("the game made no offer");
        Check(Negotiations.IsRefused(offer), "the player would sign again at once");
        Set(Mod, "QPPersonality", false);
        Check(!Negotiations.IsRefused(offer), "a refusal with the part off");
        PersonTests.Enable();
        Days(360);
        Check(Negotiations.IsRefused(offer), "the player would sign again before twelve months are over");
        Days(8);
        Check(!Negotiations.IsRefused(offer), "the player still refuses after twelve months");
    }
}
