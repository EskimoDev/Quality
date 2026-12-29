using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine.UI;
using static QualityLib.TestTools.BondTests;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PersonTalkTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>The cheats "Choose partners" and "Set players to neutral", by the links and rows on the player's page.</summary>
internal static class PartnerCheatTests
{
    private const string Mod = PlusTests.Mod, Store = "PersonCharacter";
    private static readonly string[] Offered = { "Name a partner", "Change", "Remove", "Set to neutral" };

    internal static void Register()
    {
        Test("off, nothing is offered", Off);
        Test("name, change and remove on the page", OnPage);
        Test("a removed pair doesn't come back", Removed);
        Test("blocked by an open deal", Blocked);
        Test("four pairs, and nobody left", Four);
        Test("the row beside an open matter", WithMatter);

        static void Test(string name, Func<IEnumerable<Wait>> run) => Tests.BuiltIn("person: partner cheat, " + name, Mod, () => BondTests.Run(run), opens: true);
    }

    private static void Cheat(string name, bool on = true)
    {
        Set(Mod, "Cheats:Enabled", true);
        Set(Mod, name, on);
    }

    private static bool TryChoose(string one, string other) => (bool)Ask(Store, "ChoosePartner", P(one), P(other))!;

    internal static void Choose(string one, string other)
    {
        Cheat("ChoosePartners");
        Check(TryChoose(one, other), $"{one} and {other} can't be chosen");
    }

    private static TMP_Text[] Links() => PersonWordsTests.Words().Where(t => t.text.StartsWith("<u>") && GamePartsTests.IsSeen(t)).ToArray();
    private static bool Has(string link) => Links().Any(t => t.text == $"<u>{link}</u>");

    private static IEnumerable<Wait> Press(string link)
    {
        yield return Wait.Pause(.3f); // New words can only be clicked once a frame with them was drawn.
        NativeTests.Press(Links().Single(t => t.text == $"<u>{link}</u>").rectTransform);
        yield return Wait.Pause(.5f);
    }

    private static Button[] Buttons(string name) => Active<Button>().Where(b => b.name == name).ToArray();
    private static bool Says(string text) => Active<TMP_Text>().Any(t => t.text.Contains(text));

    private static IEnumerable<Wait> Off()
    {
        var two = Begin(2);
        foreach (var wait in PersonWordsTests.Page(P(two[0]))) yield return wait;
        Check(Has("Hide") && !Offered.Any(Has), "a link without cheats");
        Set(Mod, "ChoosePartners", true);
        Set(Mod, "SetNeutral", true);
        yield return Wait.Pause(.5f);
        Check(!Offered.Any(Has), "a link with Cheats off");
        Check(!TryChoose(two[0], two[1]), "a partner chosen with Cheats off");
        Same("", Row(two[0]), "the row with Cheats off");

        // From 0.21, where it was no cheat.
        Ask(Store, "SetNeutral", two[0], true);
        Ask("PersonTab", "Redraw");
        yield return Wait.Until(() => Has("Undo neutral"), "Undo neutral without cheats", 5f);
        foreach (var wait in Press("Undo neutral")) yield return wait;
        yield return Wait.Until(() => !Has("Undo neutral") && !Has("Set to neutral"), "an ordinary page after Undo neutral", 5f);
        Same(false, Ask(Store, "Neutral", two[0]), "still neutral");
    }

    private static IEnumerable<Wait> OnPage()
    {
        var three = Begin(3);
        Cheat("ChoosePartners");
        foreach (var wait in PersonWordsTests.Page(P(three[0]))) yield return wait;
        Check(Has("Name a partner") && !Has("Change") && !Has("Remove") && !Has("Set to neutral"), "the links without a partner");
        foreach (var wait in Press("Name a partner")) yield return wait;
        yield return Wait.Until(() => Buttons("Choose").Length > 0 && Says($"Name a partner for {P(three[0]).Nick}"), "the list", 5f);
        Buttons("Cancel").Single().onClick.Invoke();
        yield return Wait.Until(() => Buttons("Choose").Length == 0, "the list to close", 5f);
        Same("", Row(three[0]), "a partner after Cancel");
        foreach (var wait in Press("Name a partner")) yield return wait;
        Buttons("Choose")[0].onClick.Invoke();
        yield return Wait.Until(() => PersonWordsTests.Shows("Chosen by you") && Has("Change") && Has("Remove") && !Has("Name a partner"), "the row of the chosen partner", 5f);

        var before = Row(three[0]);
        foreach (var wait in Press("Change")) yield return wait;
        yield return Wait.Until(() => Buttons("Choose").Length > 0 && Says("are no longer friends."), "the list for another partner", 5f);
        Buttons("Choose")[0].onClick.Invoke();
        yield return Wait.Until(() => Row(three[0]) != before && PersonWordsTests.Shows("Chosen by you"), "the new partner", 5f);
        Same(2, GlobalValues.DataTeam.GetAllPlayersAndAcademy().Snapshot().Count(p => Row(p.Id) != ""), "players with a partner after a change");

        Set(Mod, "Cheats:Enabled", false);
        yield return Wait.Until(() => !Offered.Any(Has) && PersonWordsTests.Shows("Chosen by you"), "the pair without its links", 5f);
        Set(Mod, "Cheats:Enabled", true);
        yield return Wait.Until(() => Has("Remove"), "the links again", 5f);
        var question = PopupCreator.Instance._popupYesNo;
        try
        {
            foreach (var wait in Press("Remove")) yield return wait;
            yield return Wait.Until(() => question.gameObject.activeInHierarchy, "the question", 5f);
            question.Close();
            yield return Wait.Pause(.3f);
            Check(Row(three[0]) != "", "removed after Cancel");
            foreach (var wait in Press("Remove")) yield return wait;
            question.ClickButtonYes();
            yield return Wait.Until(() => !PersonWordsTests.Shows("Best friend") && Has("Name a partner"), "the page without a partner", 5f);
        }
        finally { if (question != null) question.gameObject.SetActive(false); }
    }

    private static IEnumerable<Wait> Removed()
    {
        var two = Begin(2);
        Luck((two[0], two[1], new[] { true, true }));
        Play(two, 40);
        Days(7);
        Check(Row(two[0]) != "", "no friends, so this proves nothing");
        Cheat("ChoosePartners");
        Check((bool)Ask(Store, "RemoveFriend", two[0], two[1])!, "the partner can't be removed");
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        Play(two, 10);
        Days(14);
        Same("", Row(two[0]), "a removed pair came back by itself");
        Choose(two[0], two[1]);
        Check(Row(two[0]).Contains("Chosen by you"), "the same two chosen again");
    }

    private static IEnumerable<Wait> Blocked()
    {
        var three = Begin(3);
        Choose(three[0], three[1]);
        PlusClauseTests.Bid(P(three[1]), PlusClauseTests.Buyer(), P(three[1]).TransferCost);
        SkipIf(!DataOffers.HasActiveNegotiations(P(three[1])) && !DataOffers.ReturnIsUserInTransfers(P(three[1])), "the bid opened no deal");
        var before = Row(three[0]);
        Check(!TryChoose(three[0], three[2]) && !(bool)Ask(Store, "RemoveFriend", three[0], three[1])!, "changed during a deal of the partner");
        Same(before, Row(three[0]), "the partner during a deal");
        foreach (var wait in PersonWordsTests.Page(P(three[0]))) yield return wait;
        foreach (var wait in Press("Change")) yield return wait;
        yield return Wait.Until(() => Says("A deal or letter about one of them is open."), "why nothing can be changed", 5f);
        Same(0, Buttons("Choose").Length, "a list during a deal");
    }

    private static IEnumerable<Wait> Four()
    {
        Begin(2);
        Cheat("ChoosePartners");
        var team = GlobalValues.DataTeam.GetAllPlayersAndAcademy().Snapshot().Where(p => !p.Retired && !DataOffers.HasActiveNegotiations(p) && !DataOffers.ReturnIsUserInTransfers(p)).Select(p => p.Id).ToList();
        SkipIf(team.Count < 9, "needs nine players in the squad and academy");
        for (var i = 0; i < 8; i += 2) Check(TryChoose(team[i], team[i + 1]), $"pair {i / 2 + 1} can't be chosen");
        Check(!TryChoose(team[8], team[0]), "a second partner");
        Same(8, team.Count(id => Row(id) != ""), "players with a partner");
        Set(Mod, "ChoosePartners", false);
        Same(8, team.Count(id => Row(id) != ""), "players with a partner once the cheat is off");
        yield break;
    }

    private static IEnumerable<Wait> WithMatter()
    {
        var two = Begin(2);
        Choose(two[0], two[1]);
        Set(Mod, "Cheats:Enabled", false);
        Days(1);
        Check(Ask(Store, "Notify", P(two[0])) != null, "no matter could be opened");
        foreach (var wait in PersonWordsTests.Page(P(two[0]))) yield return wait;
        Check(PersonWordsTests.Shows("Something to settle") && PersonWordsTests.Shows("Best friend") && PersonWordsTests.Shows(P(two[1]).Nick), "the friend beside an open matter");
        var rival = Experiments.Rivals().First(t => !t.IsAcademy).GetAllPlayers().Snapshot().Where(p => !p.Retired && !DataOffers.HasActiveNegotiations(p) && !DataOffers.ReturnIsUserInTransfers(p)).Take(2).Select(p => p.Id).ToArray();
        Choose(rival[0], rival[1]);
        foreach (var wait in PersonWordsTests.Page(P(rival[0]))) yield return wait;
        Check(PersonWordsTests.Shows("Best friend") && PersonWordsTests.Shows(P(rival[1]).Nick), "the row at another club");
    }
}
