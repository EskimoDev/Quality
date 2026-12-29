using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusOfferTests;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>Ways around the price of a term in Quality Plus: a wage far too high, a switch between two rounds, a renewal before the final.</summary>
internal static class PlusRuleTests
{
    private const string Signing = PlusOfferTests.Signing, Title = PlusOfferTests.Title; // QualityLib has a class called Signing.
    private static ContractOfferPopup Popup => PlusOfferTests.Popup; // The game has a class called Popup.

    internal static void Register()
    {
        Test("a share that is too high, saved and loaded", TooHigh);
        Test("QP Contracts off between the answer and the reply", OffBeforeReply);
        Test("QP Contracts off while the player answers", OffDuringAnswer);
        Test("the signing bonus off between the answer and the reply", TermOffBeforeReply);
        Test("a counter-offer over a day, a save and a load", Kept);
        Test("a renewal, a sale and a loan before the final", BeforeFinal);
        Test("titles of the main team and of the academy", TwoTeams);
        Test("switched on while a day passes", OnDuringDay);
        Test("no message about a renewal that ends with a release", Released);
        Test("an operating budget below zero on the page", BelowZero);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("plus: " + name, Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    private static ContractOffer Sent(string player) => DataOffers.ContractOffers.Snapshot().Single(o => o.UserId == player && o._isActiveNegolations);

    /// <summary>Opens the reply in the game's own window and sends this wage.</summary>
    private static IEnumerable<Wait> ReplyInGamesWindow(PendingOffer reply, int wage)
    {
        Set(Mod, "OfferPage", false);
        reply.Email.Content.Actions.Confirm();
        yield return Wait.Until(() => Popup.gameObject.activeInHierarchy, "the game's window", 5f);
        Check(GamePages.Current != PageName, "the page opened with QP Contracts off");
        (Popup._wageTxt.text, Popup._durationTxt.text) = ($"{wage}", "24");
        Popup.CreateOffer();
        Check(!Popup.gameObject.activeSelf, "the game didn't send the reply");
    }

    private static IEnumerable<Wait> TooHigh()
    {
        On(Title);
        // 20 months of the real wage at a club in the top 10, as after a wage typed far too high.
        var term = ((IEnumerable)Ask("PlusTerms", "get_All")!).Cast<object>().Last();
        var less = (double)AccessTools.Method(term.GetType(), "Less").Invoke(term, new object[] { 20_000, 1_000d, 24, 1 })!;
        Near(0.2, less, "the share for an oversized title bonus");

        // A file from before that limit.
        var player = Renewing();
        var offer = Offer(player, player.Salary) ?? throw new TestFailed("the game made no offer");
        Ask(Store, "Offered", offer, NewTerms(0, 20_000, 1.8), null);
        var id = offer.Id;
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        Same(0, Visible("extra terms in this career are damaged"), "messages about a damaged file");
        Near(0.8, Share(DataOffers.ContractOffers.Snapshot().Single(o => o.Id == id)), "the share of the usual wage after loading");
    }

    private static IEnumerable<Wait> OffBeforeReply()
    {
        On(Signing);
        var reply = Counter(NewTerms(1_200, 0, 0.1));
        var (player, without) = (reply.Person.Id, reply.Offer.CounterOffer);
        var named = (int)Math.Round(without * 0.9);
        Set(Mod, "QPContracts", false);
        foreach (var wait in ReplyInGamesWindow(reply, named)) yield return wait;
        var sent = Sent(player);
        Same(named, sent.Salary, "the wage that was sent");
        Check(sent.CounterOffer > named, $"the wage named with the bonus, ${named}, is still enough without it");
        Same(without, sent.CounterOffer, "the wage that has to be met without the bonus");
        Near(1d, Share(sent), "the share with QP Contracts off");
    }

    private static IEnumerable<Wait> OffDuringAnswer()
    {
        On(Signing);
        DataFinances.Club.OperationalBudget = 1_000_000;
        var reply = Counter(NewTerms(1_200, 0, 0.1), off: true);
        var (player, named) = (reply.Person.Id, reply.Offer.CounterOffer);
        reply.Email.Content.Actions.Confirm();
        yield return Opened();
        yield return Wait.Pause(0.5f);
        Field("Contract wage").text = $"{named}";
        Field("Contract months").text = "24";
        Field("Term signing").text = "";
        PlusOfferTests.Press("Send");
        yield return Left();
        Same(named, Sent(player).CounterOffer, "the wage to meet, named while the bonus didn't count");
    }

    private static IEnumerable<Wait> TermOffBeforeReply()
    {
        On(Signing);
        DataFinances.Club.OperationalBudget = 1_000_000;
        var reply = Counter(NewTerms(1_200, 0, 0.1));
        var (player, without) = (reply.Person.Id, reply.Offer.CounterOffer);
        Set(Mod, Signing, false);
        Near(0.9, Share(reply.Offer), "the share of the offer that had the bonus");
        reply.Email.Content.Actions.Confirm();
        yield return Opened();
        yield return Wait.Pause(0.5f);
        Check(Find("Term signing") == null, "a new offer can have the bonus with its switch off");
        var named = (int)Math.Round(without * 0.9);
        Field("Contract wage").text = $"{named}";
        Field("Contract months").text = "24";
        PlusOfferTests.Press("Send");
        yield return Left();
        var sent = Sent(player);
        Same(named, sent.Salary, "the wage that was sent");
        Same(without, sent.CounterOffer, "the wage that has to be met without the bonus");
        Near(1d, Share(sent), "the share of the new offer");
    }

    private static IEnumerable<Wait> Kept()
    {
        On(Signing);
        DataFinances.Club.OperationalBudget = 1_000_000;
        var reply = Counter(NewTerms(1_200, 0, 0.1));
        var (id, without) = (reply.Offer.Id, reply.Offer.CounterOffer);
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        DayAdvance.HasBegun();
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        DayAdvance.HasBegun();
        reply = Offers.Pending.Single(o => o.Offer.Id == id);
        Near(0.9, Share(reply.Offer), "the share after a day and loading");
        reply.Email.Content.Actions.Confirm();
        yield return Opened();
        yield return Wait.Pause(0.5f);
        Same("1,200", Field("Term signing").text, "the signing bonus after a day and loading");
        Same((int)Math.Round(without * 0.9), Form.NamedWage, "the wage the player named, after a day and loading");
    }

    private static IEnumerable<Wait> BeforeFinal()
    {
        On(Title);
        var players = Players(3);
        foreach (var player in players) AddTitle(player, 1_000);
        var rivals = Experiments.Rivals().Where(t => t.GetAllPlayers().Count <= 8).Take(2).ToArray();
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        ContractEngine.CreateNewContractPlayer(PlusTests.Offer(players[0], GlobalValues.TeamId));
        ContractEngine.CreateNewContractPlayer(PlusTests.Offer(players[1], rivals[0].Id));
        ComingUpTests.Lend(players[2], GlobalValues.DataTeam, rivals[1]);
        Same((rivals[0].Id, rivals[1].Id), (players[1].TeamId, players[2].TeamId), "the clubs after the sale and the loan");
        AddTitle(players[0], 5_000);
        yield return Wait.Pause(0.3f);

        var before = Operating;
        var early = Win(TournamentType.T1, days: 1);
        yield return Wait.Pause(0.3f);
        Same(before - 3_000, Operating, "the operating budget after a tournament that started before the three moves");
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        GameEvents.HasFinished(early);
        yield return Wait.Pause(0.3f);
        Same(before - 3_000, Operating, "the operating budget after the same tournament again");
        Win(TournamentType.T1);
        yield return Wait.Pause(0.3f);
        Same(before - 8_000, Operating, "the operating budget after a tournament that started on the day of the moves");
    }

    private static IEnumerable<Wait> TwoTeams()
    {
        On(Title);
        var academy = Experiments.Academy().Id;
        var players = AcademyPromiseTests.Prepare(2);
        AddTitle(players[0], 1_000);
        AddTitle(players[1], 300, academy: true);
        foreach (var wait in AcademyPromiseTests.OpenSquad()) yield return wait;
        AcademyPromiseTests.Card(players[0]).MovePlayerToAcademy();
        AcademyPromiseTests.Settle(players[0]);
        var before = Operating;
        Win(TournamentType.T1);
        yield return Wait.Pause(0.3f);
        Same(before - 1_000, Operating, "the operating budget after a title of the main team, with the player at the academy");
        Win(TournamentType.T1, team: academy);
        yield return Wait.Pause(0.3f);
        Same(before - 1_300, Operating, "the operating budget after a title of the academy");
        Win(TournamentType.T1, team: Experiments.Rivals().First().Id);
        yield return Wait.Pause(0.3f);
        Same(before - 1_300, Operating, "the operating budget after another club's title");
    }

    private static IEnumerable<Wait> OnDuringDay()
    {
        Enable();
        var player = Players(1).Single();
        Add(player);
        var terms = Terms(player);
        var (start, calendar) = (player.Contract.StartDate, CalendarController.Instance);
        Set(Mod, "QPContracts", false);
        calendar._dayInProgress = true;
        try
        {
            player.Contract.StartDate = start.AddDays(1); // Like someone the day has only half moved.
            Set(Mod, "QPContracts", true);
            player.Contract.StartDate = start;
        }
        finally { calendar._dayInProgress = false; }
        DayAdvance.HasBegun();
        Check(terms != null && Terms(player) == terms, "switching on during a day ended the terms");
        player.Contract.StartDate = start.AddDays(1);
        DayAdvance.HasBegun();
        player.Contract.StartDate = start;
        Check(Terms(player) == null, "the check after the day didn't run");
        yield break;
    }

    private static IEnumerable<Wait> Released()
    {
        const string message = "Extra terms ended";
        Enable();
        var players = Players(2);
        var deals = players.Select(p => PlusTests.Offer(p, p.TeamId, 5)).ToArray();
        foreach (var deal in deals)
        {
            DataOffers.ContractTransfers.Add(deal);
            Check(Ask(Store, "Agree", deal) != null, "couldn't agree terms for a renewal");
        }
        ContractEngine.Instance.FirePlayer(players[0]);
        DataOffers.ContractTransfers.Remove(deals[0]);
        DayAdvance.HasBegun();
        yield return Wait.Pause(0.5f);
        Same(0, Visible(message), "messages after a release by the player");
        DataOffers.ContractTransfers.Remove(deals[1]);
        DayAdvance.HasBegun();
        yield return Wait.Until(() => Visible(message) == 1, "the message about a renewal that fell through", 4f);
    }

    private static IEnumerable<Wait> BelowZero()
    {
        On();
        DataFinances.Club.OperationalBudget = -366_000;
        PopupCreator.Instance.ShowOffer(Renewing());
        yield return Opened();
        var texts = Page!.GetComponentsInChildren<TMP_Text>().Select(t => t.text ?? "").ToList();
        Check(texts.Contains("-$366,000") && !texts.Any(t => t.Contains("$-")), "a sum below zero is written wrongly");
    }
}
