using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using TMPro;
using static QualityLib.TestTools.BondTests;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.DuoTests;
using static QualityLib.TestTools.PersonMatterTests;
using static QualityLib.TestTools.PersonTalkTests;
using static QualityLib.TestTools.PersonTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>QP Personality: several friends and a best friend. What they change is read from morale, letters, the wage an offer asks and the game's willingness.</summary>
internal static class RelationTests
{
    private const string Mod = PlusTests.Mod, Store = "PersonCharacter", Benched = "On the bench: ";
    private const int Friend = 1, Best = 2; // As saved.

    internal static void Register()
    {
        Test("three friends at most, and a place free again", ThreeFriends);
        foreach (var (won, lost, early, taken) in new[] { (79, 1, 0, false), (80, 0, 1, false), (80, 0, 0, false), (80, 0, 0, true) })
            Test($"best friends after {won} more won and {lost} lost, {early} days early{(taken ? ", one taken" : "")}", () => BecomeBest(won, lost, early, taken));
        Test("the psychologist names new best friends", Letter);
        Test("from best friend to friend to nothing", Fading);
        Test("a file with one friend each", OneFriendFile);
        Test("the page names every friend", OnPage);
        foreach (var released in new[] { false, true }) Test($"one with three friends is {(released ? "released" : "sold")}", () => Leaves(released));
        foreach (var how in new[] { "the clubs agree on nothing", "retired" }) Test($"no step, {how}", () => NoStep(how));
        Test("the line about friends before a sale", Warned);
        foreach (var how in new[] { "back in time", "back too late", "back before the step", "ill on the day", "a new signing", "the part off" })
            Test($"benched, {how}", () => Bench(how));
        Test("the wage of a renewal", Renewal);
        Test("the wage of a signing", Signing);
        Test("the contract window with QP Contracts off", Window);
        Test("how willing the game says they are", Willing);
        Test("a friend lowers a star's bar less than a best friend", Bar);

        static void Test(string name, Func<IEnumerable<Wait>> run) => Tests.BuiltIn("person: relations, " + name, Mod, () => BondTests.Run(run), opens: true);
    }

    /// <summary>Everybody the pages name beside this player, with the kind.</summary>
    internal static string Kinds(string id) => string.Join(", ", ((System.Collections.IEnumerable)Ask(Store, "Relations", id)!).Cast<object>().Select(r =>
    {
        object Of(string name) => r.GetType().GetProperty(name)!.GetValue(r)!;
        return $"{((DataPlayer)Of("Player")).Id} {Of("Level")}";
    }));

    private static int Number(DateTime day) => (int)(day.Ticks / TimeSpan.TicksPerDay);
    private static DateTime Now => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    internal static IEnumerable<Wait> Edit(Action<JsonNode> change)
    {
        SaveNow();
        var record = Read();
        change(record);
        return Load(SlotController.CurrentSlot, () => File.WriteAllText(FileHere, record.ToJsonString()));
    }

    /// <summary>The one saved friendship of a career gets this level, and has had it since then.</summary>
    internal static IEnumerable<Wait> Age(int level, DateTime since) => Edit(record =>
    {
        var row = record["Duos"]!["Friends"]!.AsArray().Single()!;
        (row["Level"], row["Since"]) = (level, Number(since));
    });

    // Levels

    private static IEnumerable<Wait> ThreeFriends()
    {
        var ids = Begin(5);
        var yes = new[] { true };
        Luck(ids.Skip(1).Select(id => (ids[0], id, yes)).ToArray());
        for (var i = 1; i < 5; i++) Play(new[] { ids[0], ids[i] }, 44 - i);
        Days(7);
        Same($"{ids[1]} Friend, {ids[2]} Friend, {ids[3]} Friend", Kinds(ids[0]), "the friends of one with four to choose from");
        Same("", Kinds(ids[4]), "the fourth");
        RetirementRoll.ForceRetire(P(ids[1]));
        yield return Wait.Pause(.1f);
        Days(7);
        Same($"{ids[2]} Friend, {ids[3]} Friend, {ids[4]} Friend", Kinds(ids[0]), "the friends once a place is free");
    }

    private static IEnumerable<Wait> BecomeBest(int won, int lost, int early, bool taken)
    {
        var two = Begin(3);
        Luck((two[0], two[1], new[] { true }));
        Play(new[] { two[0], two[1] }, 40);
        Days(7);
        Play(new[] { two[0], two[1] }, won, lost);
        // The count is in a week, and the year is judged then.
        foreach (var wait in Age(Friend, Now.AddDays(7).AddMonths(-12).AddDays(early))) yield return wait;
        if (taken) DuoTests.Friends(two[0], two[2]);
        Days(7);
        var best = 2 * won + lost >= 160 && early == 0 && !taken;
        Same(taken ? $"{two[2]} Best, {two[1]} Friend" : $"{two[1]} {(best ? "Best" : "Friend")}", Kinds(two[0]), "the friends after the week");
    }

    private static IEnumerable<Wait> Letter()
    {
        var two = Begin(2);
        PersonWordsTests.Level(18);
        foreach (var id in two) for (var trait = 0; trait < 2; trait++) Lean(P(id), trait, trait + 1); // Enough for a word in each letter.
        Luck((two[0], two[1], new[] { true }));
        Play(two, 40);
        Days(7);
        Play(two, 80);
        foreach (var wait in Age(Friend, Now.AddMonths(-13))) yield return wait;
        Days(48);
        var names = string.Join(" and ", two.OrderBy(id => id, StringComparer.Ordinal).Select(id => P(id).Nick));
        Ask("AgreedPage", "OpenEmail", PersonWordsTests.Reports().OrderBy(e => e.Date.Ticks).Last());
        yield return Wait.Until(() => PersonWordsTests.OnCard($"New best friends: {names}."), "the line about new best friends", 10f);
    }

    private static IEnumerable<Wait> Fading()
    {
        var two = BondTests.Friends();
        RosterTests.Sign(P(two[1]), DataTeams.Get(Experiments.Rivals().First(t => !t.IsAcademy && !t.IsDisbanded && !DataTeam.IsOwnedByUser(t)).Id));
        Days(1);
        var tomorrow = Now.AddDays(1);
        foreach (var longApart in new[] { false, true })
        {
            // Worked out each time, as a day passes in between.
            var (shortOf, past) = (tomorrow.AddMonths(-12).AddDays(1), tomorrow.AddMonths(-13));
            var (apart, held) = longApart ? (past, shortOf) : (shortOf, past);
            foreach (var wait in Apart(two[0], two[1], apart)) yield return wait;
            foreach (var wait in Age(Best, held)) yield return wait;
            Days(1);
            Same($"{two[1]} Best", Kinds(two[0]), "a day short of a year apart, or of a year as best friends");
            tomorrow = Now.AddDays(1);
        }
        foreach (var wait in Apart(two[0], two[1], tomorrow.AddMonths(-12))) yield return wait;
        foreach (var wait in Age(Best, tomorrow.AddMonths(-12))) yield return wait;
        Days(1);
        Same($"{two[1]} Friend", Kinds(two[0]), "after a year apart");
        Days(1);
        Same($"{two[1]} Friend", Kinds(two[0]), "the day after, still apart");
        foreach (var wait in Age(Friend, Now.AddDays(1).AddMonths(-12))) yield return wait;
        Days(1);
        Same("", Kinds(two[0]), "after a second year");
    }

    private static IEnumerable<Wait> OneFriendFile()
    {
        var two = BondTests.Friends();
        foreach (var wait in Edit(record => record["Duos"]!["Friends"]!.AsArray().Single()!.AsObject().Remove("Level"))) yield return wait;
        Same($"{two[1]} Best", Kinds(two[0]), "a record without a level");
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        Same($"{two[1]} Best", Kinds(two[0]), "after saving and loading");
    }

    private static IEnumerable<Wait> OnPage()
    {
        var three = Begin(3);
        DuoTests.Friends(three[0], three[1]);
        DuoTests.Friends(three[0], three[2], best: false);
        Set(Mod, "Cheats:Enabled", true);
        Set(Mod, "ChoosePartners", true);
        foreach (var wait in PersonWordsTests.Page(P(three[0]))) yield return wait;
        int Count(string text) => PersonWordsTests.Words().Count(t => GamePartsTests.IsSeen(t) && t.text == text);
        Same((1, 1, 2, 1), (Count("Best friend"), Count("Friend"), Count("<u>Remove</u>"), Count("<u>Change</u>")), "the rows and their links");
        Same(true, Ask(Store, "RemoveFriend", three[0], three[2]), "a friend removed");
        Same(($"{three[1]} Best", ""), (Kinds(three[0]), Kinds(three[2])), "what is left");
        Set(Mod, "QPPersonality", false);
        Same("", Kinds(three[0]), "friends with Personality off");
    }

    // One leaves

    private static (string Left, string Best, string[] Others) Four()
    {
        var five = Start();
        foreach (var id in five) Lean(P(id), 1, 0);
        DuoTests.Friends(five[1], five[2]);
        DuoTests.Friends(five[1], five[3], best: false);
        DuoTests.Friends(five[1], five[4], best: false);
        return (five[1], five[2], new[] { five[3], five[4] });
    }

    private static IEnumerable<Wait> Leaves(bool released)
    {
        var (left, best, others) = Four();
        var before = PlusPlaceTests.Mails(Follow);
        if (released) ContractEngine.Instance.FirePlayer(P(left));
        else Move(left, Club(left, best));
        yield return Wait.Pause(.3f);
        Days(1);
        Same((6, 6, 6), (Mood(best), Mood(others[0]), Mood(others[1])), "one step each");
        Same(before + (released ? 0 : 1), PlusPlaceTests.Mails(Follow), "only the best friend writes");
        // A friend's step is held for 14 days and a best friend's for 28. The game's own daily lift shows which is over.
        Days(15);
        foreach (var id in new[] { best, others[0] }) P(id).MentalStatus.ShiftStatus(1, MentalChangeReason.MoraleRecovery);
        Same((6, 7), (Mood(best), Mood(others[0])), "morale after the game's lift two weeks on");
    }

    private static IEnumerable<Wait> NoStep(string how)
    {
        var (left, best, others) = Four();
        if (how == "retired") RetirementRoll.ForceRetire(P(left));
        else ContractEngine.Instance.EndContract(P(left), false, DepartureReason.ContractExpired);
        yield return Wait.Pause(.3f);
        Days(1);
        Same((7, 7, 7), (Mood(best), Mood(others[0]), Mood(others[1])), $"morale, {how}");
    }

    private static IEnumerable<Wait> Warned()
    {
        var (left, best, others) = Four();
        var names = string.Join(", ", others.Select(id => P(id).Nick));
        string Asked() => Caption(PersonRoleTests.Question);
        PlusClauseTests.Bid(P(left), Club(left, best), P(left).TransferCost);
        var bid = Offers.Pending.Single(o => o.Kind == OfferKind.BidForYours && o.Person.Id == left);
        bid.Email.Content.Actions.Confirm();
        yield return Wait.Until(() => PersonRoleTests.Question.gameObject.activeInHierarchy && Asked().Contains("Friends who stay: ")
            && others.All(id => Asked().Contains(P(id).Nick)), $"the line about {names}", 5f);
        PersonRoleTests.Question.Close();
        Check(!DataOffers.ReturnIsUserInTransfers(P(left)), "Cancel changed the bid");
    }

    // One is benched

    private static IEnumerable<Wait> Bench(string how)
    {
        var five = Start();
        var (id, best, other) = (five[1], five[2], five[3]);
        DuoTests.Friends(id, best);
        DuoTests.Friends(id, other, best: false);
        var player = P(id);
        GlobalValues.DataTeam.MainSquad.Remove(id);
        player.JoinDate = GlobalValues.CurrentDate.Date.AddDays(how == "a new signing" ? 0 : -60);
        player.BenchedSinceDate = GlobalValues.CurrentDate.Date;
        if (how == "the part off") Set(Mod, "QPPersonality", false);
        var before = PlusPlaceTests.Mails(Benched + player.Nick);
        int Letters() => PlusPlaceTests.Mails(Benched + player.Nick) - before;
        (int, int) Moods() => (Mood(best), Mood(other));

        Days(6);
        Same(0, Letters(), "letters on day 6");
        Days(1);
        var written = how is "a new signing" or "the part off" ? 0 : 1;
        Same(written, Letters(), "letters on day 7");
        if (how == "back before the step")
        {
            GlobalValues.DataTeam.MainSquad.Add(id);
            Days(14);
            Same((7, 7), Moods(), "morale after coming back before day 14");
            yield break;
        }
        Days(6);
        Same((7, 7), Moods(), "morale on day 13");
        if (how == "ill on the day") player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Sick;
        Days(1);
        if (how == "ill on the day")
        {
            Same((7, 7), Moods(), "morale while ill");
            player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
            Days(1);
        }
        Same(written == 0 ? (7, 7) : (6, 6), Moods(), "morale on day 14");
        Same(written, Letters(), "one letter");
        if (how == "back in time")
        {
            GlobalValues.DataTeam.MainSquad.Add(id);
            Days(1);
            Same((7, 7), Moods(), "morale after coming back");
        }
        else if (how == "back too late")
        {
            Days(29);
            GlobalValues.DataTeam.MainSquad.Add(id);
            Days(1);
            Same((6, 6), Moods(), "morale after coming back too late");
        }
    }

    // Contracts

    /// <summary>The wage the game asks for an offer whose usual wage is 10,000.</summary>
    internal static int Asked(ContractOffer offer) =>
        (int)Math.Round(P(offer.UserId).ComputeWage(offer.TeamInput, false) * NegotiationEngine.GetDurationWageMult(offer));

    /// <summary>The same without anything of ours: the game's own wage, which counts with Personality off.</summary>
    private static int Usual(ContractOffer offer) =>
        (int)Math.Round(P(offer.UserId).ComputeWage(offer.TeamInput, false) * NegotiationEngine.GetDurationWageMult(offer.DurationMonth));

    internal static ContractOffer Sent(DataPlayer player, object terms)
    {
        var offer = PlusOfferTests.Offer(player, 10_000) ?? throw new TestFailed("the game made no offer");
        terms.GetType().GetProperty("Reference")!.SetValue(terms, 10_000);
        Ask("PlusContracts", "Offered", offer, terms, null);
        return offer;
    }

    private static IEnumerable<Wait> Renewal()
    {
        PlusOfferTests.On("SigningBonus", "TitleBonus");
        Enable();
        var three = Begin(3);
        var player = P(three[0]);
        PersonOfferTests.Character(player, 0, 0);
        var offer = Sent(player, PlusOfferTests.NewTerms(0, 0));
        Same(10_000, Asked(offer), "without a friend");
        DuoTests.Friends(three[0], three[1], best: false);
        Same(10_000, Asked(offer), "a friend saves nothing at a renewal");
        DuoTests.Friends(three[0], three[2]);
        Same(9_500, Asked(offer), "with the best friend");
        Set(Mod, "QPPersonality", false);
        Same(Usual(offer), Asked(offer), "with Personality off");
        Enable();
        Ask("PlusContracts", "Offered", offer, Referenced(PlusOfferTests.NewTerms(500, 500, .1)), null);
        Same(8_000, Asked(offer), "all savings together");
        yield break;

        static object Referenced(object terms)
        {
            terms.GetType().GetProperty("Reference")!.SetValue(terms, 10_000);
            return terms;
        }
    }

    internal static DataPlayer FreeAgent(string except = "") => DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot()
        .FirstOrDefault(p => p.Id != except && !p.Retired && !p.WillRetire && string.IsNullOrEmpty(p.TeamId) && !DataOffers.HasActiveNegotiations(p))
        ?? throw new TestFailed("needs a free agent");

    private static IEnumerable<Wait> Signing()
    {
        PlusOfferTests.On("SigningBonus");
        Enable();
        var two = Begin(2);
        var target = FreeAgent();
        PersonOfferTests.Character(target, 0, 0);
        var offer = Sent(target, PlusOfferTests.NewTerms(0, 0));
        Same(10_000, Asked(offer), "without a friend");
        DuoTests.Friends(two[0], target.Id, best: false);
        Same(9_500, Asked(offer), "with a friend here");
        DuoTests.Friends(two[1], target.Id);
        Same(9_000, Asked(offer), "with the best friend here, and nothing adds up");
        ContractEngine.Instance.FirePlayer(P(two[1]));
        yield return Wait.Pause(.3f);
        Same(9_500, Asked(offer), "the best friend gone before the answer");
        Set(Mod, "QPPersonality", false);
        Same(Usual(offer), Asked(offer), "with Personality off");
    }

    private static IEnumerable<Wait> Window()
    {
        var two = Begin(2);
        Set(Mod, "QPContracts", false);
        var player = P(two[0]);
        PersonOfferTests.Character(player, 0, 0);
        DuoTests.Friends(two[0], two[1]);
        var words = $"Best friend here: {P(two[1]).Nick}";
        bool Says() => Active<TMP_Text>().Any(t => t.text.Contains(words));
        DataFinances.Club.OperationalBudget = 1_000_000;
        PopupCreator.Instance.ShowOffer(player);
        yield return Wait.Pause(2f);
        // The line needs a text in that window with room below it. If none had it, this says what was there.
        Check(Says(), $"the friend in the game's window, at {PlusOfferTests.Popup._durationTxt.text} months beside " + string.Join("; ",
            PlusOfferTests.Popup.GetComponentsInChildren<TMP_Text>().Select(t => $"{t.name} {t.rectTransform.rect.width:0}x{t.rectTransform.rect.height:0} '{t.text}'")));
        PlusOfferTests.Popup.gameObject.SetActive(false);
        Set(Mod, "QPPersonality", false);
        PopupCreator.Instance.ShowOffer(player);
        yield return Wait.Pause(1f);
        Check(!Says(), "the friend with Personality off");
        PlusOfferTests.Popup.gameObject.SetActive(false);
    }

    private static IEnumerable<Wait> Willing()
    {
        var two = Begin(2);
        var target = FreeAgent();
        PersonOfferTests.Character(target, 0, 0);
        float Here() => WillingnessCalculator.Calculate(target, GlobalValues.DataTeam, TypeContract.FULLTIME, false);
        var elsewhere = Experiments.Rivals().First(t => !t.IsAcademy && !DataTeam.IsOwnedByUser(t));
        float There() => WillingnessCalculator.Calculate(target, elsewhere, TypeContract.FULLTIME, false);
        var (alone, other) = (Here(), There());
        SkipIf(alone <= 0f || alone >= .8f, "needs a willingness with room to rise");
        DuoTests.Friends(two[0], target.Id, best: false);
        var friend = Here();
        DuoTests.Friends(two[1], target.Id);
        var best = Here();
        Check(friend > alone + .05f && best > friend + .05f, $"willingness {alone} alone, {friend} with a friend, {best} with a best friend");
        Same(other, There(), "willingness to join another club");
        Set(Mod, "QPPersonality", false);
        Same(alone, Here(), "willingness with Personality off");
        yield break;
    }

    private static IEnumerable<Wait> Bar()
    {
        var five = Start();
        var star = OfferWindowTests.Targets().FirstOrDefault(p => !p.WillRetire && !ContractEngine.IsOnLoan(p)
            && DataTeams.Get(p.TeamId) is { IsAcademy: false } team && !DataPlayer.IsOnBench(team, p) && Ask("PlusCharacter", "Standing", p) != null)
            ?? throw new TestFailed("no eligible starter among the stars");
        (star.WantsTransfer, star.Contract.EndDate) = (false, GlobalValues.CurrentDate.AddMonths(36));
        var club = DataTeams.Get(star.TeamId);
        club.ERS = Math.Max(club.ERS, 4 * DataTeam.MinERS);
        var (normal, _, _) = ((double, double, double))Ask("PlusCharacter", "Standing", star)!;
        PersonOfferTests.Character(star, 0, 0);
        var offer = PlusTests.Offer(star, GlobalValues.TeamId);
        bool Comes(double shortBy)
        {
            GlobalValues.DataTeam.ERS = (int)Math.Ceiling((normal - shortBy) * club.ERS);
            return !Negotiations.IsRefused(offer);
        }
        Set(Mod, "QPContracts", true);
        Set(Mod, PlusPlaceTests.Stars, true);
        Check(!Comes(.03), "comes without a friend");
        DuoTests.Friends(five[1], star.Id, best: false);
        Check(Comes(.03), "a friend doesn't lower the bar");
        Check(!Comes(.07), "a friend lowers it as far as a best friend");
        DuoTests.Friends(five[2], star.Id);
        Check(Comes(.07), "a best friend doesn't lower the bar further");
        yield break;
    }
}
