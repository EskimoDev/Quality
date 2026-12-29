using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.DuoTests;
using static QualityLib.TestTools.PersonMatterTests;
using static QualityLib.TestTools.PersonTalkTests;
using static QualityLib.TestTools.PersonTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

internal static class DuoRepairTests
{
    internal static void Register()
    {
        foreach (var on in new[] { true, false })
        {
            Test($"a hand release on buyout day, Personality {OnOff(on)}", () => Buyout(on));
            Test($"a hand release after a failed clause bid, Personality {OnOff(on)}", () => FailedClause(on));
            Test($"an IGL question comes first, Personality {OnOff(on)}", () => IglFirst(on));
            Test($"another club meets a clause during follow talks, Personality {OnOff(on)}", () => RivalClause(on));
        }
        Test("an ordinary renewal doesn't keep friends together", Fade);
        Test("a reunion after the deadline doesn't save a friendship", LateReunion);
        Test("the picker leaves sleeping friends out", Picker);
        Test("a starting pair's open letter survives switching the pair off", StartingOff);
        Test("the visible friend writes the follow letter", Sender);
    }

    private static string OnOff(bool on) => on ? "on" : "off";

    private static IEnumerable<Wait> Buyout(bool on)
    {
        var five = Start();
        var (seller, incoming) = CoreTests.Target();
        var three = incoming.Take(3).ToList();
        CoreTests.Fill(seller);
        Set(Mod, CoreTests.Core, false);
        Days(1);
        Friends(five[1], five[2]);
        if (!on) Set(Mod, "QPPersonality", false);
        ContractEngine.Instance.FirePlayer(P(five[1]));
        var (released, _) = CoreTests.Released(three);
        var toRelease = released.FirstOrDefault(p => !five.Contains(p.Id));
        Check(toRelease != null && released.All(p => p.Id != five[2] && p.Id != five[3]), "the buyout needs to release someone from the bench");
        if (on) Friends(toRelease!.Id, five[3]);
        var offer = RosterBuyouts.Send(seller, three, 1f) ?? throw new TestFailed("the game didn't send the buyout bid");
        CoreTests.Confirm(CoreTests.Letter(offer));
        CoreTests.Sold(offer, three);
        Check(!DataTeam.IsOwnedByUser(P(five[1]).TeamId) && !DataTeam.IsOwnedByUser(toRelease!.TeamId), "both releases need to happen today");
        yield return Wait.Pause(.3f);
        Days(1);
        Same((on ? 6 : 7, 7), (Mood(five[2]), Mood(five[3])), "morale after the hand release and the buyout release");
    }

    private static IEnumerable<Wait> FailedClause(bool on)
    {
        var (left, stays) = Two(0);
        PlusOfferTests.On(PlusClauseTests.Clauses);
        PlusClauseTests.Clause(P(left));
        var buyer = PlusClauseTests.Buyer();
        PlusClauseTests.Bid(P(left), buyer);
        Check(!DataOffers.HasActiveNegotiations(P(left)), "the clause bid stayed in ordinary talks");
        if (!on) Set(Mod, "QPPersonality", false);
        buyer.TransferBudget = 0;
        var before = PlusPlaceTests.Mails("The bid for " + P(left).Nick + " is closed");
        Days(7);
        Same(before + 1, PlusPlaceTests.Mails("The bid for " + P(left).Nick + " is closed"), "the buyer dropped out");
        Check(!DataOffers.ReturnIsUserInTransfers(P(left)), "the game booked a transfer without money");
        ContractEngine.Instance.FirePlayer(P(left));
        Check(!DataTeam.IsOwnedByUser(P(left).TeamId), "the player wasn't released");
        yield return Wait.Pause(.3f);
        Days(1);
        Same(on ? 6 : 7, Mood(stays), "morale after a hand release and no clause sale");
    }

    private static IEnumerable<Wait> IglFirst(bool on)
    {
        var five = Start();
        Friends(five[3], five[4]);
        Lean(P(five[4]), 1, 0);
        var before = PlusPlaceTests.Mails(Follow);
        var igl = $"{P(five[0]).Nick}: let's settle this by ";
        var iglBefore = PlusPlaceTests.Mails(igl);
        if (!on) Set(Mod, "QPPersonality", false);
        Give(five[1]);
        Move(five[3], Club(five[3], five[4]));
        Days(1);
        Same(iglBefore + (on ? 1 : 0), PlusPlaceTests.Mails(igl), "the IGL question on the first morning");
        Same((on ? 6 : 7, before), (Mood(five[4]), PlusPlaceTests.Mails(Follow)), "only the IGL question can arrive this morning");
        Days(7);
        Same(before + (on ? 1 : 0), PlusPlaceTests.Mails(Follow), "the follow letter one week later");
        yield break;
    }

    private static IEnumerable<Wait> RivalClause(bool on)
    {
        var (left, stays) = Two(0);
        var club = Club(left, stays);
        Move(left, club);
        Days(1);
        club.TransferBudget = 0;
        Answer("Talk", stays);
        if (!on) Set(Mod, "QPPersonality", false);
        PlusOfferTests.On(PlusClauseTests.Clauses);
        PlusClauseTests.Clause(P(stays));
        var rival = PlusClauseTests.Buyer(club.Id);
        var before = PlusPlaceTests.Mails("The bid for " + P(stays).Nick + " is closed");
        PlusClauseTests.Bid(P(stays), rival);
        rival.TransferBudget = 0;
        Days(7);
        Same(before + (on ? 0 : 1), PlusPlaceTests.Mails("The bid for " + P(stays).Nick + " is closed"), "only with follow talks off can the rival enter a clause bid");
        yield break;
    }

    private static IEnumerable<Wait> Fade()
    {
        var two = BondTests.Friends();
        Move(two[1], Club(two[1], two[0]));
        // Advance the bond without leaving a live letter to follow.
        var letter = PlusPlaceTests.Mails(Follow);
        Ask(Store, "SetNeutral", two[0], true);
        Days(1);
        Same(letter, PlusPlaceTests.Mails(Follow), "no follow letter while neutral");
        Ask(Store, "SetNeutral", two[0], false);
        var tomorrow = new DateTime(GlobalValues.CurrentDate.AddDays(1).Ticks);
        foreach (var wait in BondTests.Apart(two[0], two[1], tomorrow.AddMonths(-24))) yield return wait;
        Check(BondTests.Row(two[0]).Contains("Apart since"), "the friendship should expire tomorrow");
        var player = P(two[0]);
        var renewal = PlusOfferTests.Offer(player, player.Salary) ?? throw new TestFailed("the renewal didn't go out");
        Check(renewal._isActiveNegolations, "the renewal isn't open");
        Days(1);
        Check(DataOffers.HasActiveNegotiations(player), "the renewal ended before the friendship");
        Same("", BondTests.Row(two[0]), "the ordinary renewal didn't keep the friend row");
    }

    private static IEnumerable<Wait> LateReunion()
    {
        var two = BondTests.Friends();
        // Only a best friend writes.
        foreach (var wait in RelationTests.Age(2, new DateTime(GlobalValues.CurrentDate.Ticks).Date)) yield return wait;
        Lean(P(two[0]), 1, 0);
        var before = PlusPlaceTests.Mails(Follow);
        Move(two[1], Club(two[1], two[0]));
        Days(1);
        Same(before + 1, PlusPlaceTests.Mails(Follow), "a live question about following");
        var tomorrow = new DateTime(GlobalValues.CurrentDate.AddDays(1).Ticks);
        foreach (var wait in BondTests.Apart(two[0], two[1], tomorrow.AddMonths(-24))) yield return wait;
        Days(1);
        Check(BondTests.Row(two[0]).Contains("Apart since"), "the question should keep the pair past the deadline");
        Move(two[1], GlobalValues.DataTeam);
        Days(1);
        Same(($"{two[1]} Friend", $"{two[0]} Friend"), (RelationTests.Kinds(two[0]), RelationTests.Kinds(two[1])), "the question closed after the deadline");
    }

    private static IEnumerable<Wait> Picker()
    {
        var five = Start();
        PartnerCheatTests.Choose(five[1], five[2]);
        foreach (var (method, words) in new[] { ("SetNeutral", "neutral"), ("Hide", "hidden") })
        {
            Ask(Store, method, five[2], true);
            Ask("PersonDuoWindow", "Choose", P(five[3]));
            yield return Wait.Until(() => Active<Button>().Any(b => b.name == "Choose"), "free players in the picker", 5f);
            Check(!Active<TMP_Text>().Any(t => t.text.Contains("Has a partner: " + P(five[2]).Nick) || t.text == $"<b>{P(five[1]).Nick}</b>"), $"a row reveals the {words} friend");
            Active<Button>().Single(b => b.name == "Cancel").onClick.Invoke();
            Ask(Store, method, five[2], false);
            Check(BondTests.Row(five[1]).Contains(P(five[2]).Nick), $"the pair was lost while {words}");
        }
        Set(Mod, "ChoosePartners", false);
        foreach (var wait in PersonWordsTests.Page(P(five[3]))) yield return wait;
        Check(!PersonWordsTests.Shows("Name a partner"), "a way to open the picker with the cheat off");
    }

    private static IEnumerable<Wait> StartingOff()
    {
        Start();
        Set(Mod, "PersonPairs", false);
        var friend = OfferWindowTests.Targets().FirstOrDefault(p => !p.WillRetire && !ContractEngine.IsOnLoan(p)
            && MarketBook.MayManagerBuy(p) == MarketVerdict.Allowed && Ask("PersonDuoList", "PartnerOf", p.Id) is string);
        SkipIf(friend == null, "needs one of the starting pairs in this career");
        var mine = (string)Ask("PersonDuoList", "PartnerOf", friend!.Id)!;
        if (!DataTeam.IsOwnedByUser(P(mine).TeamId)) Move(mine, GlobalValues.DataTeam);
        Lean(friend, 1, -1);
        var subject = $"{friend.Nick}{Join}{P(mine).Nick}";
        var before = PlusPlaceTests.Mails(subject);
        Days(16);
        Same(before, PlusPlaceTests.Mails(subject), "letters with starting pairs off");
        Set(Mod, "PersonPairs", true);
        Days(16);
        Same(before + 1, PlusPlaceTests.Mails(subject), "one letter from the starting pair");
        Set(Mod, "PersonPairs", false);
        Days(1);
        var mail = DataEmails.Emails.Snapshot().Last(e => e.Subject == subject);
        Ask(Store, "OpenMail", mail);
        yield return Wait.Until(() => PersonWordsTests.OnCard("Easier to convince until"), "the open offer on the old letter", 5f);
        Days(56);
        Ask(Store, "OpenMail", mail);
        yield return Wait.Until(() => PersonWordsTests.OnCard("The deadline has passed."), "the deadline of the old letter", 5f);
    }

    private static IEnumerable<Wait> Sender()
    {
        var (left, stays) = Two(0);
        Move(left, Club(left, stays));
        Days(1);
        var mail = DataEmails.Emails.Snapshot().Single(e => e.Subject == $"{P(stays).Nick}{Follow}{P(left).Nick}");
        Same(stays, mail.Author.AuthorId, "the player sent the letter");
        Ask(Store, "OpenMail", mail);
        yield return Wait.Until(() => PersonWordsTests.OnCard($"I'd like to follow {P(left).Nick} to"), "the explanation from the player", 5f);
        Ask(Store, "Hide", left, true);
        yield return Wait.Until(() => !PersonWordsTests.OnCard($"I'd like to follow {P(left).Nick} to"), "the explanation leaves out the hidden friend", 5f);
    }
}
