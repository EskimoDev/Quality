using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusOfferTests;
using static QualityLib.TestTools.PlusPlaceTests;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>Quality Plus: which maps a warning and a new promise are judged by, and whom the rule for stars leaves alone.</summary>
internal static class PlusFairnessTests
{
    internal static void Register()
    {
        Test("a promise that is kept after the warning", KeptAfterWarning);
        Test("an injury after the warning", InjuredAfterWarning);
        Test("an old wish to leave", OldWish);
        Test("maps from before a higher promise", HigherPromise);
        Test("maps from before a promise was settled", Settled);
        Test("a warning from before a loan", WarnedBeforeLoan);
        Test("a renewal after a warning", RenewedAfterWarning);
        Test("a starter who was just benched", JustBenched);
        Test("a star on loan", StarOnLoan);
        Test("the scout's words for a loan", LoanWords);
        Test("a star without a club", FreeStar);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("plus: " + name, Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    /// <summary>Someone who has just warned you, on a Monday, after 0 of 12 maps.</summary>
    private static IEnumerable<Wait> Warned(DataPlayer player)
    {
        Play(12, Other(player));
        yield return Wait.Pause(0.3f);
        ToMonday();
        Same(1, Mails(Warning), "warnings after 0 of 12 maps");
    }

    private static void IsCalm(DataPlayer player, string when) => Check(!player.WantsTransfer && Mails(Broken) == 0, $"the promise counts as broken {when}");

    /// <summary>A renewal with this promise, on its first day.</summary>
    private static void Renew(DataPlayer player, string place)
    {
        var offer = PlusOfferTests.Offer(player, player.Salary) ?? throw new TestFailed("the game made no offer");
        Ask(Store, "Offered", offer, Promised(place, place, 0d), null);
        offer.Points = 100;
        ContractEngine.Instance.AddToTransfer(offer);
        SkipIf(!DataOffers.ContractTransfers.Contains(offer), "the game didn't book the renewal");
        GlobalValues.CurrentDate = offer.TransferDate;
        ContractEngine.CreateNewContractPlayer(offer);
        offer.IsActiveNegolations = false; // As the game does after signing.
    }

    private static IEnumerable<Wait> KeptAfterWarning()
    {
        var player = WithPromise("Starter");
        foreach (var wait in Warned(player)) yield return wait;
        Play(12, player);
        yield return Wait.Pause(0.3f);
        Days(28);
        IsCalm(player, "after 12 of 12 maps since the warning");
        Days(7);
        Same(1, Mails(Warning), "warnings a week after the promise was kept");
    }

    private static IEnumerable<Wait> InjuredAfterWarning()
    {
        var player = WithPromise("Starter");
        foreach (var wait in Warned(player)) yield return wait;
        player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Injured;
        Play(12, Other(player));
        yield return Wait.Pause(0.3f);
        Days(28);
        IsCalm(player, "after four weeks with an injury");
        player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        Play(12, Other(player));
        yield return Wait.Pause(0.3f);
        Days(7);
        Same(1, Mails(Broken), "letters about the broken promise, once there were enough maps after the injury");
    }

    private static IEnumerable<Wait> OldWish()
    {
        var player = WithPromise("Starter");
        (player.WantsTransfer, player.WantsTransferExpiry) = (true, GlobalValues.CurrentDate.Date.AddDays(-400));
        foreach (var wait in Warned(player)) yield return wait;
        Play(12, Other(player));
        yield return Wait.Pause(0.3f);
        Days(28);
        Same(1, Mails(Broken), "letters about the broken promise");
        Check(player.WantsTransferExpiry.Ticks > GlobalValues.CurrentDate.Ticks, "someone who once asked to leave doesn't ask again");
    }

    private static IEnumerable<Wait> HigherPromise()
    {
        var player = WithPromise("Rotation");
        Play(3, player);
        Play(9, Other(player)); // Enough for the rotation, too little for a start.
        yield return Wait.Pause(0.3f);
        Renew(player, "Starter");
        ToMonday();
        Same(0, Mails(Warning), "warnings about maps from before the promise");
        Play(12, Other(player));
        yield return Wait.Pause(0.3f);
        ToMonday();
        Same(1, Mails(Warning), "warnings about maps since the promise");
    }

    private static IEnumerable<Wait> Settled()
    {
        var player = WithPromise("Starter");
        foreach (var wait in Warned(player)) yield return wait;
        Play(12, Other(player));
        yield return Wait.Pause(0.3f);
        const int budget = 1_000_000_000;
        DataFinances.Club.OperationalBudget = budget;
        // They expect a start, so the rotation would have cost 25% more for the months left.
        var price = Math.Max(player.Salary, (int)Math.Round(player.Salary * 0.25 * ContractHelper.GetContractMonthsRemaining(player)));
        Ask("PlusPlaces", "Settle", player);
        Same(budget - price, Operating, "the operating budget after settling for the rotation");
        Days(35);
        Same(1, Mails(Warning), "warnings after settling, about maps from before it");
        IsCalm(player, "after settling");
    }

    private static IEnumerable<Wait> WarnedBeforeLoan()
    {
        var player = WithPromise("Starter");
        foreach (var wait in Warned(player)) yield return wait;
        ComingUpTests.Lend(player, GlobalValues.DataTeam, Experiments.Rivals().First(t => t.GetAllPlayers().Count <= 8));
        Days(35);
        player.Contract.EndDate = GlobalValues.CurrentDate;
        ContractEngine.Instance.EndContract(player, false, DepartureReason.ContractExpired);
        Same(GlobalValues.TeamId, player.TeamId, "the club after the loan");
        player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        Play(12, Other(player));
        yield return Wait.Pause(0.3f);
        ToMonday();
        IsCalm(player, "without a new warning after the loan");
        Same(2, Mails(Warning), "warnings, one before and one after the loan");
    }

    private static IEnumerable<Wait> RenewedAfterWarning()
    {
        var player = WithPromise("Starter");
        foreach (var wait in Warned(player)) yield return wait;
        Play(12, Other(player));
        yield return Wait.Pause(0.3f);
        Days(20);
        Renew(player, "Starter");
        IsCalm(player, "before the four weeks are over");
        Days(7);
        Same((1, 1), (Mails(Warning), Mails(Broken)), "warnings and letters about the broken promise, four weeks after the warning and with a renewal in between");
    }

    private static IEnumerable<Wait> JustBenched()
    {
        On(Places);
        var team = GlobalValues.DataTeam;
        var candidates = Experiments.Players().Where(p => p.Age > 18 && !p.Retired && !p.WillRetire
            && !ContractEngine.IsOnLoan(p) && !DataOffers.HasActiveNegotiations(p)).OrderBy(p => p.Rating).ToList();
        // Put five better players around the new signing even in a career that began short of players.
        var player = candidates.First();
        var better = team.GetAllPlayers().Snapshot().Count(p => p.Rating >= player.Rating);
        foreach (var other in candidates.AsEnumerable().Reverse().Take(5 - better))
            ContractEngine.CreateNewContractPlayer(PlusTests.Offer(other, team.Id));
        ContractEngine.CreateNewContractPlayer(PlusTests.Offer(player, team.Id));
        team.MainSquad.Remove(player.Id);
        Check(DataPlayer.IsOnBench(team, player), "the new signing isn't on the bench");
        foreach (var (joined, days, place) in new[] { (60, 1, 0), (60, 40, 1), (1, 1, 1), (1, 2, 1) }) // Starter, Rotation.
        {
            player.JoinDate = GlobalValues.CurrentDate.Date.AddDays(-joined);
            player.BenchedSinceDate = GlobalValues.CurrentDate.Date.AddDays(-days);
            PopupCreator.Instance.ShowOffer(player);
            yield return Opened();
            yield return Wait.Pause(0.5f);
            var places = Page!.GetComponentsInChildren<RectTransform>().FirstOrDefault(r => r.name == "Term place")?.GetComponentInChildren<TMP_Dropdown>() ?? throw new TestFailed("there is no choice of a place");
            Same(place, places.value, $"the place after {joined} days here and {days} days on the bench");
            MainWindows._instance.GoBack();
            yield return Left();
        }
    }

    private static IEnumerable<Wait> StarOnLoan()
    {
        Enable();
        var stars = Best(2);
        foreach (var (star, isOn) in new[] { (stars[0], false), (stars[1], true) })
        {
            Set(Mod, Stars, isOn);
            ContractEngine.Instance.CreateContractOffer(star, TypeContract.LOAN, 24, 0, star.ComputeWage(GlobalValues.TeamId, false) * 3, GlobalValues.CurrentDate.AddDays(1), 0, 0, 0, 0, false);
            var offer = Experiments.Newest(DataOffers.ContractOffers);
            Check(offer != null && offer.UserId == star.Id && offer.TypeContract == TypeContract.LOAN, "the game made no offer for a loan");
            ContractEngine.Instance.CreateSigningContractEmail(offer!);
            Check(IsAgreed(offer!), $"a star turned down a loan at three times the wage, with the switch {(isOn ? "on" : "off")}");
        }
        yield break;
    }

    private static IEnumerable<Wait> LoanWords()
    {
        SkipIf(DataStaffs.GetMyStaffByRole(StaffRole.Scout) == null, "the club has no scout");
        Enable();
        Set(Mod, Stars, true);
        PopupCreator.Instance.ShowTransferOffer(Best(1).Single(), null);
        yield return Wait.Pause(0.5f);
        var popup = OfferWindowTests.Popup;
        Check(Doubts(), "the scout has no doubts about a transfer, so this proves nothing");
        popup._contractType.value = (int)TypeContract.LOAN;
        yield return Wait.Pause(0.2f);
        Same(TypeContract.LOAN, popup._typeContract, "the kind of deal in the game's window");
        Check(!Doubts(), "the scout doubts a loan");
        popup.gameObject.SetActive(false);

        bool Doubts() => popup._scoutRecomendation._recomendationText is { } advice && advice.gameObject.activeSelf && advice.text?.Contains(Doubt) == true;
    }

    private static IEnumerable<Wait> FreeStar()
    {
        Enable();
        var stars = Best(2);
        var points = stars.Max(s => DataTeams.Get(s.TeamId).ERS);
        foreach (var star in stars) ContractEngine.Instance.EndContract(star, false, DepartureReason.ReleasedByClub);
        yield return Wait.Pause(0.3f);
        // The game asks for a third of its full bar on day 50, which is at most 27% of the last club's points.
        GlobalValues.DataTeam.ERS = points / 2;
        foreach (var (star, isOn) in new[] { (stars[0], false), (stars[1], true) })
        {
            Set(Mod, Stars, isOn);
            star.DaysAsFreeAgent = 50;
            Check(!PlayerPersonalWillingnessCalculator.FreeAgentRefusesBuyer(star, GlobalValues.DataTeam), "the game itself says no, so this proves nothing");
            var offer = PlusOfferTests.Offer(star, star.ComputeWage(GlobalValues.TeamId, false) * 3) ?? throw new TestFailed("the game made no offer");
            ContractEngine.Instance.CreateSigningContractEmail(offer);
            Check(IsAgreed(offer), $"a star without a club turned down three times the wage, with the switch {(isOn ? "on" : "off")}");
        }
    }
}
