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

/// <summary>QP Personality: what a friendship does when one of the two leaves or plays elsewhere, by morale, money and letters in the game.</summary>
internal static class DuoTests
{
    internal const string Mod = PlusTests.Mod, Store = "PersonCharacter";
    // The subjects of the letters. None of them names anybody.
    internal const string Follow = ": I'd like to follow ", Join = ": I'd like to join ", MayBuy = " may now buy ";

    internal static void Register()
    {
        foreach (var (how, mood, letters) in new[] { ("sold", 6, 1), ("released", 6, 0), ("released for a buyout", 7, 0), ("released after a buyout", 6, 0), ("out of contract", 7, 0),
            ("on loan", 7, 0), ("sold with the part off", 7, 0) })
            Test($"one is {how}", () => Leaves(how, mood, letters));
        foreach (var starts in new[] { false, true }) Test($"a Competitor {(starts ? "in the five" : "on the bench")}", () => Competitor(starts));
        foreach (var aim in new[] { -1, 0, 1 })
            foreach (var clicked in new[] { false, true })
                Test($"{(clicked ? "a no" : "no answer")} with Aim {aim}", () => No(aim, clicked));
        Test("time, paid once", Time);
        foreach (var click in new[] { "Time", "No", "Talk" }) Test($"time in a file that is behind, then {click}", () => Behind(click));
        foreach (var agreed in new[] { false, true }) Test($"the friend leaves {(agreed ? "during the 26 weeks" : "before the answer")}", () => Gone(agreed));
        foreach (var paid in new[] { false, true }) Test($"the morning again{(paid ? " after paying" : "")}", () => Again(paid));
        foreach (var through in new[] { true, false }) Test($"a release clause{(through ? "" : " that fell through before a sale")}", () => Clause(through));
        Test("two pairs part on one day", TwoPairs);
        Test("no talk about the IGL while a letter is open", NoTalk);
        Test("a no to someone in the academy", InAcademy);
        Test("the inbox names nobody", Inbox);
        Test("the line before a sale and a release", Warned);
        foreach (var aim in new[] { -1, 0 }) Test($"wants to join, Aim {aim}", () => Joins(aim));
        Test("no letters with the part off", Off);
    }

    internal static void Test(string name, Func<IEnumerable<Wait>> run)
    {
        Tests.BuiltIn("person: duo, " + name, Mod, Run, opens: true);

        IEnumerable<Wait> Run()
        {
            foreach (var wait in Fresh(null)) yield return wait;
            foreach (var wait in LoanContractDateTests.WithCleanCareer(run)) yield return wait;
        }
    }

    /// <summary>Two best friends as the cheat makes them, also at two clubs. Or two friends.</summary>
    internal static void Friends(string one, string other, bool best = true) =>PersonStepsTests.In("Duos", sections =>
    {
        var duos = HarmonyLib.AccessTools.Field(sections.GetType(), "Duos").GetValue(sections)!;
        var list = (System.Collections.IList)duos.GetType().GetProperty("Friends")!.GetValue(duos)!;
        var friend = Activator.CreateInstance(list.GetType().GetGenericArguments()[0], true)!;
        void Put(string name, Func<Type, object> value) { var property = friend.GetType().GetProperty(name)!; property.SetValue(friend, value(property.PropertyType)); }
        Put("A", _ => one);
        Put("B", _ => other);
        Put("Tie", type => Enum.Parse(type, "Chosen"));
        Put("Level", type => Enum.Parse(type, best ? "Best" : "Friend"));
        Put("Since", _ => (int)(new DateTime(GlobalValues.CurrentDate.Ticks).Date.Ticks / TimeSpan.TicksPerDay));
        list.Add(friend);
    });

    /// <summary>The five, with the second and the third as friends. The third stays and has this Aim.</summary>
    internal static (string Left, string Stays) Two(int aim)
    {
        var five = Start();
        Friends(five[1], five[2]);
        Lean(P(five[2]), 1, aim);
        return (five[1], five[2]);
    }

    /// <summary>A club that could take both.</summary>
    internal static DataTeam Club(string left, string stays)
    {
        var (one, other) = (P(left), P(stays));
        var club = Experiments.Rivals().FirstOrDefault(t => !t.IsAcademy && !t.IsDisbanded && AiMarketRules.CommittedSquadSize(t, 2) <= AiMarketRules.MaxFullSquadSize
            && Ask("PlusClauses", "WhyNotBuy", t, one, 0) == null && Ask("PlusClauses", "WhyNotBuy", t, other, 0) == null
            && AiMarketTiers.IsSameRoleUpgrade(t, other) && MarketBook.MayAddAwper(t, other, true) == MarketVerdict.Allowed
            && MarketBook.MayDealWhilePlaying(t.Id) == MarketVerdict.Allowed) ?? throw new TestFailed("no club could take both");
        club.TransferBudget = 10 * other.TransferCost;
        return club;
    }

    internal static void Move(string id, DataTeam to)
    {
        ContractEngine.CreateNewContractPlayer(PlusTests.Offer(P(id), to.Id));
        Same(to.Id, P(id).TeamId, "the club after a sale");
    }

    internal static int Mood(string id) => (int)P(id).MentalStatus.CurrentStatus;
    internal static JsonNode Row()
    {
        SaveNow();
        return Read()["Duos"]!["Partings"]!.AsArray().Single()!;
    }

    internal static void Answer(string how, string stays) =>
        Ask(Store, "AnswerWish", Row()["Id"]!.GetValue<string>(), Choice(Store + "+FollowAnswer", how), P(stays).TransferCost, P(stays).Salary);

    private static IEnumerable<Wait> Leaves(string how, int mood, int letters)
    {
        var (left, stays) = Two(0);
        var before = PlusPlaceTests.Mails(Follow);
        if (how == "sold with the part off") Set(Mod, "QPPersonality", false);
        switch (how)
        {
            case "released": ContractEngine.Instance.FirePlayer(P(left)); break;
            case "released for a buyout" or "released after a buyout":
                // What runs before and after the game's own Confirm. A real buyout needs a full squad, see CoreTests.
                Ask(Store, "Buying");
                if (how == "released for a buyout") ContractEngine.Instance.FirePlayer(P(left));
                Ask(Store, "BuyingDone");
                if (how == "released after a buyout") ContractEngine.Instance.FirePlayer(P(left));
                break;
            case "out of contract": ContractEngine.Instance.EndContract(P(left), false, DepartureReason.ContractExpired); break;
            case "on loan": ComingUpTests.Lend(P(left), GlobalValues.DataTeam, Club(left, stays)); break;
            default: Move(left, Club(left, stays)); break;
        }
        yield return Wait.Pause(.3f);
        Same(7, Mood(stays), "morale before the day is over");
        Days(1);
        if (how == "sold with the part off") Enable();
        Same((mood, before + letters), (Mood(stays), PlusPlaceTests.Mails(Follow)), "morale and letters the morning after");
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        DayAdvance.HasBegun();
        Days(3);
        Same((mood, before + letters), (Mood(stays), PlusPlaceTests.Mails(Follow)), "morale and letters after loading");
    }

    private static IEnumerable<Wait> Competitor(bool starts)
    {
        var (left, stays) = Two(1);
        if (starts)
        {
            SaveNow();
            var record = Read();
            var today = record["Saved"]!.GetValue<int>();
            var series = new JsonArray();
            for (var i = 0; i < 5; i++) series.Add(new JsonObject { ["Id"] = $"quality-duo-{i}", ["Day"] = today, ["Chance"] = .5, ["Five"] = new JsonArray { stays } });
            record["IglFacts"]!["Series"] = series;
            foreach (var wait in Load(SlotController.CurrentSlot, () => File.WriteAllText(FileHere, record.ToJsonString()))) yield return wait;
        }
        var before = PlusPlaceTests.Mails(Follow);
        Move(left, Club(left, stays));
        Days(1);
        Same((6, before + (starts ? 0 : 1)), (Mood(stays), PlusPlaceTests.Mails(Follow)), "morale and letters the morning after");
    }

    private static IEnumerable<Wait> No(int aim, bool clicked)
    {
        var (left, stays) = Two(aim);
        Move(left, Club(left, stays));
        Days(1);
        Same(6, Mood(stays), "morale the morning after");
        var before = PlusPlaceTests.Mails(P(stays).Nick + PersonMailTests.Notice);
        if (clicked) Answer("No", stays);
        else
        {
            Days(28);
            Same((6, before), (Mood(stays), PlusPlaceTests.Mails(P(stays).Nick + PersonMailTests.Notice)), "morale and notices on the last day");
        }
        Days(8);
        Same(aim == 0 ? 5 : 6, Mood(stays), "morale after the no");
        Same(before + (aim < 0 ? 1 : 0), PlusPlaceTests.Mails(P(stays).Nick + PersonMailTests.Notice), "notices after the no");
        Check(!DataOffers.ReturnIsUserInTransfers(P(stays)), "a sale after a no");
        yield break;
    }

    private static IEnumerable<Wait> Time()
    {
        var (left, stays) = Two(-1);
        var club = Club(left, stays);
        Move(left, club);
        Days(1);
        var wage = P(stays).Salary;
        DataFinances.Club.OperationalBudget = wage - 1;
        Answer("Time", stays);
        Same((wage - 1, 6), (PersonTalkTests.Money, Mood(stays)), "money and morale without enough of it");
        DataFinances.Club.OperationalBudget = Budget;
        Answer("Time", stays);
        Answer("Time", stays);
        Same((Budget - wage, 7), (PersonTalkTests.Money, Mood(stays)), "money and morale after the wage");
        club.TransferBudget = 0; // So that nothing is booked in the end.
        foreach (var wait in LoadHere()) yield return wait;
        Answer("Time", stays);
        Days(181);
        Same((0, Budget - wage), (PlusPlaceTests.Mails(MayBuy), PersonTalkTests.Money), "letters and money during the 26 weeks");
        Days(1);
        Same(1, PlusPlaceTests.Mails(MayBuy), "letters after 26 weeks");
        Check(!DataOffers.ReturnIsUserInTransfers(P(stays)), "a club without money bought");
        Days(28);
        Same(0, PlusPlaceTests.Mails(P(stays).Nick + " stays"), "the last letter before the last day is over");
        Days(1);
        Same(1, PlusPlaceTests.Mails(P(stays).Nick + " stays"), "the last letter");
        Check(DataTeam.IsOwnedByUser(P(stays).TeamId), "the player is gone");
    }

    internal static IEnumerable<Wait> LoadHere()
    {
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
    }

    private static IEnumerable<Wait> Behind(string click)
    {
        var (left, stays) = Two(0);
        var club = Club(left, stays).Id;
        Move(left, DataTeams.Get(club));
        Days(1);
        SaveNow();
        var earlier = Read().ToJsonString();
        var wage = P(stays).Salary;
        Answer("Time", stays);
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot, () => File.WriteAllText(FileHere, earlier))) yield return wait;
        Answer(click, stays);
        Check(!DataOffers.ReturnIsUserInTransfers(P(stays)), "a sale although more time was paid for");
        Days(2);
        Same((Budget - wage, 7), (PersonTalkTests.Money, Mood(stays)), "money and morale, paid before the file knew");
        DataTeams.Get(club).TransferBudget = 0; // So that nothing is booked in the end.
        Days(179);
        Same(0, PlusPlaceTests.Mails(MayBuy), "letters during the 26 weeks");
        Days(1);
        Same(1, PlusPlaceTests.Mails(MayBuy), "letters 26 weeks after the wage");
    }

    /// <summary>The friend moves on. Nothing may be paid or sold for that any more, also if the friend comes back.</summary>
    private static IEnumerable<Wait> Gone(bool agreed)
    {
        var (left, stays) = Two(0);
        var club = Club(left, stays);
        Move(left, club);
        Days(1);
        var wage = P(stays).Salary;
        if (agreed) Answer("Time", stays);
        ContractEngine.Instance.EndContract(P(left), false, DepartureReason.ReleasedByClub);
        if (!agreed) Answer("Time", stays);
        Days(1);
        Same((agreed ? Budget - wage : Budget, 7, 1), (PersonTalkTests.Money, Mood(stays), PlusPlaceTests.Mails(P(stays).Nick + " stays")), "money, morale and letters once the friend has gone");
        Move(left, club);
        Days(190);
        Same((0, 1), (PlusPlaceTests.Mails(MayBuy), PlusPlaceTests.Mails(P(stays).Nick + " stays")), "letters after the friend came back");
        Check(!DataOffers.ReturnIsUserInTransfers(P(stays)), "a sale after the friend had left");
        yield break;
    }

    /// <summary>The game was saved after the morning, but our file is from just before it.</summary>
    private static IEnumerable<Wait> Again(bool paid)
    {
        var (left, stays) = Two(0);
        var before = PlusPlaceTests.Mails(Follow);
        Move(left, Club(left, stays));
        DayAdvance.ShouldStop();
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        SaveNow();
        var earlier = Read().ToJsonString();
        DayAdvance.HasBegun();
        Same((6, before + 1), (Mood(stays), PlusPlaceTests.Mails(Follow)), "morale and letters in the morning");
        var wage = P(stays).Salary;
        if (paid) Answer("Time", stays);
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot, () => File.WriteAllText(FileHere, earlier))) yield return wait;
        Same((paid ? 7 : 6, before + 1), (Mood(stays), PlusPlaceTests.Mails(Follow)), "morale and letters after the same morning again");
        Answer("Time", stays);
        Days(1);
        Same((Budget - wage, 7, before + 1), (PersonTalkTests.Money, Mood(stays), PlusPlaceTests.Mails(Follow)), "money, morale and letters after paying");
    }

    /// <summary>Only the sale through the clause itself is free, not a later one of the same player.</summary>
    private static IEnumerable<Wait> Clause(bool through)
    {
        var (left, stays) = Two(0);
        PlusOfferTests.On(PlusClauseTests.Clauses);
        PlusClauseTests.Clause(P(left));
        PlusClauseTests.Bid(P(left), PlusClauseTests.Buyer());
        Days(7);
        var deal = DataOffers.ContractTransfers.Snapshot().SingleOrDefault(o => o.UserId == left && o._isActiveNegolations) ?? throw new TestFailed("the clause sold nobody");
        if (through) PlusClauseTests.Finish(P(left));
        else
        {
            deal.IsActiveNegolations = false;
            DataOffers.ContractTransfers.Remove(deal);
            Move(left, Club(left, stays));
        }
        Check(!DataTeam.IsOwnedByUser(P(left).TeamId), "the friend is still here");
        Days(1);
        Same(through ? 7 : 6, Mood(stays), "morale the morning after");
        yield break;
    }

    private static IEnumerable<Wait> TwoPairs()
    {
        var five = Start();
        foreach (var first in new[] { 1, 3 })
        {
            Friends(five[first], five[first + 1]);
            Lean(P(five[first + 1]), 1, 0);
        }
        var before = PlusPlaceTests.Mails(Follow);
        foreach (var first in new[] { 1, 3 }) Move(five[first], Club(five[first], five[first + 1]));
        Days(1);
        Same((6, 6, before + 1), (Mood(five[2]), Mood(five[4]), PlusPlaceTests.Mails(Follow)), "morale and letters the morning after");
        Days(6);
        Same(before + 1, PlusPlaceTests.Mails(Follow), "two questions within a week");
        Days(1);
        Same(before + 2, PlusPlaceTests.Mails(Follow), "the second question a week later");
        yield break;
    }

    private static IEnumerable<Wait> NoTalk()
    {
        var (left, stays) = Two(0);
        Check(Ask(Store, "TalkIgl", P(stays)) != null, "no talk before, so this proves nothing");
        Move(left, Club(left, stays));
        Days(1);
        Check(Ask(Store, "TalkIgl", P(stays)) == null, "a talk about the IGL with someone who may leave");
        Answer("No", stays);
        Check(Ask(Store, "TalkIgl", P(stays)) != null, "no talk after the answer");
        yield break;
    }

    private static IEnumerable<Wait> InAcademy()
    {
        var (left, stays) = Two(-1);
        Experiments.Academy();
        Move(left, Club(left, stays));
        Days(1);
        var before = PlusPlaceTests.Mails(P(stays).Nick + PersonMailTests.Notice);
        Answer("No", stays);
        GlobalValues.DataTeam.RemoveUser(P(stays));
        GlobalValues.DataTeam.GetAcademyTeam().AddUser(P(stays));
        Days(8);
        Same(before + 1, PlusPlaceTests.Mails(P(stays).Nick + PersonMailTests.Notice), "notices after the no");
        yield break;
    }

    /// <summary>The game keeps the subject and the sender, so a player who is hidden as the letter is sent is in neither.</summary>
    private static IEnumerable<Wait> Inbox()
    {
        var (left, stays) = Two(0);
        Ask(Store, "Hide", stays, true);
        Move(left, Club(left, stays));
        Days(1);
        var mail = DataEmails.Emails.Snapshot().Last(e => e.Subject?.StartsWith("A player wants to follow a friend") == true);
        var kept = $"{mail.Subject} {mail.Author.Name} {mail.BodyBeforeContent} {mail.BodyAfterContent}";
        Check(!kept.Contains(P(stays).Nick) && !kept.Contains(P(left).Nick) && mail.Author.AuthorId != stays, $"the inbox names a player: {kept}");
        var words = $"{P(stays).Nick}: I'd like to follow {P(left).Nick}";
        Ask(Store, "OpenMail", mail);
        yield return Wait.Pause(1f);
        Check(!PersonWordsTests.OnCard(words), "the card names a hidden player");
        Ask(Store, "Hide", stays, false);
        yield return Wait.Until(() => PersonWordsTests.OnCard(words), "the names on the card once shown", 10f);
    }

    private static IEnumerable<Wait> Warned()
    {
        var (left, stays) = Two(0);
        var line = $"{P(stays).Nick} stays without {P(left).Nick}: down one step";
        string Asked() => Caption(PersonRoleTests.Question);
        PlusClauseTests.Bid(P(left), Club(left, stays), P(left).TransferCost);
        var bid = Offers.Pending.Single(o => o.Kind == OfferKind.BidForYours && o.Person.Id == left);
        bid.Email.Content.Actions.Confirm();
        yield return Wait.Until(() => PersonRoleTests.Question.gameObject.activeInHierarchy && Asked().Contains(line), "the line before a sale", 5f);
        PersonRoleTests.Question.Close();
        Check(!DataOffers.ReturnIsUserInTransfers(P(left)) && bid.Offer._isActiveNegolations, "Cancel changed the bid");

        PopupCreator.Instance.ShowFirePopup(P(left));
        yield return Wait.Pause(.5f);
        var popup = PopupCreator.Instance._contractFirePopup;
        Check(Caption(popup).Contains(line), $"no line before a release: {Caption(popup)}");
        popup.gameObject.SetActive(false);
        Same(7, Mood(stays), "morale after looking");

        Set(Mod, "PersonTexts", false);
        bid.Email.Content.Actions.Confirm();
        yield return Wait.Pause(.3f);
        Check(!PersonRoleTests.Question.gameObject.activeInHierarchy || !Asked().Contains(line), "the line is there although texts are hidden");
        PersonRoleTests.Question.Close();
    }

    private static IEnumerable<Wait> Joins(int aim)
    {
        var five = Start();
        Days(1);
        var star = OfferWindowTests.Targets().FirstOrDefault(p => !p.WillRetire && !ContractEngine.IsOnLoan(p)
            && DataTeams.Get(p.TeamId) is { IsAcademy: false } team && !DataPlayer.IsOnBench(team, p)
            && MarketBook.MayManagerBuy(p) == MarketVerdict.Allowed && Ask("PlusCharacter", "Standing", p) != null)
            ?? throw new TestFailed("no eligible starter among the stars");
        (star.WantsTransfer, star.Contract.EndDate) = (false, GlobalValues.CurrentDate.AddMonths(36));
        // Keep the share short of the ordinary answer by less than the letter gives.
        var club = DataTeams.Get(star.TeamId);
        club.ERS = Math.Max(club.ERS, 4 * DataTeam.MinERS);
        var (normal, _, _) = ((double, double, double))Ask("PlusCharacter", "Standing", star)!;
        // A best friend takes .10 off and the letter .20.
        GlobalValues.DataTeam.ERS = (int)Math.Ceiling((normal - .15) * club.ERS);
        Lean(star, 1, aim);
        var offer = PlusTests.Offer(star, GlobalValues.TeamId);
        bool Comes() => !Negotiations.IsRefused(offer);
        Set(Mod, "QPContracts", true); // Stars choose their club is part of it.
        Set(Mod, PlusPlaceTests.Stars, false);
        Check(Comes(), "the star refuses with Stars choose their club off");
        Set(Mod, PlusPlaceTests.Stars, true);
        Check(!Comes(), "the club is already strong enough without a letter");
        Friends(five[1], star.Id);
        Check(!Comes(), "a best friend alone is enough");
        var (price, wage, before) = (star.TransferCost, star.ComputeWage(GlobalValues.TeamId, true), PlusPlaceTests.Mails(Join));
        var wait = aim < 0 ? 14 : 90;
        Days(wait);
        Same(before, PlusPlaceTests.Mails(Join), "letters a day early");
        Days(1);
        Same(before + 1, PlusPlaceTests.Mails(Join), "letters on the day");
        Check(Comes(), "the letter doesn't make the player easier to convince");
        if (aim < 0) Same((price, wage), (star.TransferCost, star.ComputeWage(GlobalValues.TeamId, true)), "price and wage after the letter");
        Ask(Store, "SetNeutral", five[1], true);
        Days(1);
        Check(Comes(), "a letter that is out lost its terms");
        Ask(Store, "SetNeutral", five[1], false);
        Days(56);
        Check(!Comes(), "still easier to convince after 56 days");
        Days(200);
        Same(before + 1, PlusPlaceTests.Mails(Join), "a second letter within a year");
        yield break;
    }

    private static IEnumerable<Wait> Off()
    {
        var (left, stays) = Two(0);
        Move(left, Club(left, stays));
        Days(1);
        var id = Row()["Id"]!.GetValue<string>();
        var mails = PlusPlaceTests.Mails(P(stays).Nick);
        Set(Mod, "QPPersonality", false);
        foreach (var how in new[] { "Talk", "Time", "No" }) Ask(Store, "AnswerWish", id, Choice(Store + "+FollowAnswer", how), P(stays).TransferCost, P(stays).Salary);
        Days(40);
        Same((Budget, 6, mails), (PersonTalkTests.Money, Mood(stays), PlusPlaceTests.Mails(P(stays).Nick)), "money, morale and letters with the part off");
        Check(!DataOffers.ReturnIsUserInTransfers(P(stays)), "a sale with the part off");
        Enable();
        Days(27);
        Same(6, Mood(stays), "the days with the part off counted");
        Days(3);
        Same(5, Mood(stays), "morale after the last day");
        yield break;
    }
}
