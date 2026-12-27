using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusOfferTests;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>Quality Plus: the wage for the terms on the page, promised places, and stars who choose their club.</summary>
internal static class PlusPlaceTests
{
    private const string Title = PlusOfferTests.Title;
    internal const string Places = "PromisedPlaces", Stars = "StarsChoose";
    internal const string Warning = "you promised me more maps", Broken = "you broke your promise", Doubt = "come to a club of our rank";

    internal static void Register()
    {
        Test("the named wage is enough after the ranking moved", NamedWage);
        Test("a renewal answered after a move to the academy", MovedBeforeReply);
        Test("a promised place in the asked wage", Asked);
        Test("an academy place for someone who expects more", AcademyRefused);
        Test("a promise that is broken", BrokenPromise);
        Test("a promise that is kept, and one of someone injured", NotBroken);
        Test("the way out of a promise, paid once", WayOut);
        Test("promised places switched off halfway", PlacesOff);
        Test("a star turns down a much weaker club", StarRefuses);
        Test("the scout's words before a bid", ScoutWords);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("plus: " + name, Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    private static ContractOffer Sent(string player) => DataOffers.ContractOffers.Snapshot().Single(o => o.UserId == player && o._isActiveNegolations);
    private static bool Says(string text) => Page!.GetComponentsInChildren<TMP_Text>().Any(t => (t.text ?? "").Contains(text));
    internal static int Mails(string subject) => DataEmails.Emails.Snapshot().Count(e => e.Subject?.Contains(subject) == true);
    /// <summary>The game asks you to confirm most of what a player agrees to before it books the deal.</summary>
    internal static bool IsAgreed(ContractOffer offer) => DataOffers.ContractTransfers.Contains(offer) || Offers.Pending.Any(o => o.Kind == OfferKind.TermsAgreed && o.Offer.Id == offer.Id);

    // The two repairs

    private static IEnumerable<Wait> NamedWage()
    {
        On(Title);
        // No player gives 10% for this bonus today, as after a fall in the ranking since the answer.
        var reply = Counter(NewTerms(0, 1_000, 0.1));
        var (player, without, months) = (reply.Person.Id, reply.Offer.CounterOffer, reply.Offer.DurationMonth);
        var named = (int)Math.Round(without * 0.9);
        reply.Email.Content.Actions.Confirm();
        yield return Opened();
        yield return Wait.Pause(0.5f);
        Field("Contract months").text = $"{months}";
        yield return Wait.Pause(0.1f);
        Check(Says($"${named:N0} a month"), "the page doesn't show the wage the player named");
        Field("Term title").text = "";
        yield return Wait.Pause(0.1f);
        Check(Says($"wants ${without:N0} a month"), "the page still shows the lower wage without the bonus");
        Field("Term title").text = "1000";
        Field("Contract wage").text = $"{named}";
        PlusOfferTests.Press("Send");
        yield return Left();
        var sent = Sent(player);
        Near(0.9, Share(sent), "the share for the same terms");
        Check((int)Math.Round(sent.CounterOffer * 0.9) <= sent.Salary, "the wage on the page isn't enough");
    }

    private static IEnumerable<Wait> MovedBeforeReply()
    {
        AcademyPromiseTests.Prepare(1); // Skips the test without room.
        On(Title);
        var reply = Counter(NewTerms(0, 1_000, 0.01));
        var player = reply.Person.Cast<DataPlayer>();
        (player.BirthDate, player.PhysicalStatus.CurrentStatus) = (GlobalValues.CurrentDate.AddMonths(-240), PhysicalStatusType.Active);
        foreach (var wait in AcademyPromiseTests.OpenSquad()) yield return wait;
        AcademyPromiseTests.Card(player).MovePlayerToAcademy();
        AcademyPromiseTests.Settle(player);
        reply.Email.Content.Actions.Confirm();
        yield return Opened();
        yield return Wait.Pause(0.5f);
        Field("Contract wage").text = $"{reply.Offer.CounterOffer}";
        Field("Contract months").text = "24";
        PlusOfferTests.Press("Send");
        yield return Left();
        var sent = Sent(player.Id);
        var terms = Ask(Store, "OpenTerms", sent) ?? throw new TestFailed("the reply lost its terms");
        Same(MemberContract.ResolveDestinationTeamId(sent) != GlobalValues.TeamId, Read<bool>(terms, "Academy"), "whether the title bonus is for the academy, where the game sends the player");
    }

    // Promised places

    private static object Promise(string place, string expected, double less)
    {
        var type = AccessTools.TypeByName("Quality.PlusContracts+Promise") ?? throw new TestFailed("Quality has no promises");
        var places = AccessTools.TypeByName("Quality.PlusPlace") ?? throw new TestFailed("Quality has no places");
        return Activator.CreateInstance(type, Enum.Parse(places, place), Enum.Parse(places, expected), less)!;
    }

    internal static object Promised(string place, string expected, double less)
    {
        var terms = NewTerms(0, 0);
        terms.GetType().GetProperty("Promise")!.SetValue(terms, Promise(place, expected, less));
        return terms;
    }

    /// <summary>One of your players whose contract promises a place, on a day that is already counted.</summary>
    internal static DataPlayer WithPromise(string place)
    {
        On(Places);
        var player = Players(20).First(p => !p.WantsTransfer && !p.WillRetire);
        player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        Add(player);
        var terms = Terms(player)!;
        AccessTools.Method(terms.GetType(), "Take").Invoke(terms, new[] { Promised(place, place, 0d) });
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(3); // Past the matches the career really played, which would count too.
        DayAdvance.HasBegun();
        return player;
    }

    /// <summary>The main team plays one map in each match, with only this player in the records. The game tells mods about each match twice.</summary>
    internal static void Play(int matches, DataPlayer who)
    {
        var rival = Experiments.Rivals().First();
        for (var i = 0; i < matches; i++)
        {
            var map = new MapOverallRecord(MapType.Mirage, GlobalValues.CurrentDate) { Id = $"quality-place-{Guid.NewGuid():N}" };
            map._playerStats[who.Id] = new MapRecord(MapType.Mirage, map.Id, false);
            MapStatsStorage.Add(map);
            var match = new DataMatch
            {
                Id = $"quality-place-{Guid.NewGuid():N}", TournamentId = "", Date = GlobalValues.CurrentDate, Team1Id = GlobalValues.TeamId, Team2Id = rival.Id,
                SeriesType = SeriesType.Bo1, Type = TypeMatch.GROUP, IsMatchOver = true,
            };
            match.AddMapStats(map);
            MatchStorage.Add(match);
            GameEvents.Finished(match);
            GameEvents.Finished(match);
        }
    }

    internal static void Days(int count)
    {
        for (var i = 0; i < count; i++)
        {
            GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
            DayAdvance.HasBegun();
        }
    }

    internal static void ToMonday()
    {
        do Days(1);
        while (new DateTime(GlobalValues.CurrentDate.Ticks).DayOfWeek != DayOfWeek.Monday);
    }

    internal static DataPlayer Other(DataPlayer player) => Players(20).First(p => p.Id != player.Id);

    private static IEnumerable<Wait> Asked()
    {
        On(Places);
        var player = Players(20).First(p => GlobalValues.DataTeam.MainSquad.Contains(p.Id) && !p.WillRetire && !DataOffers.HasActiveNegotiations(p));
        PopupCreator.Instance.ShowOffer(player);
        yield return Opened();
        yield return Wait.Pause(0.5f);
        var places = Page!.GetComponentsInChildren<RectTransform>().FirstOrDefault(r => r.name == "Term place")?.GetComponentInChildren<TMP_Dropdown>() ?? throw new TestFailed("there is no choice of a place");
        Same(0, places.value, "the place offered to someone who starts today");
        places.value = 1; // Rotation.
        yield return Wait.Pause(0.1f);
        Field("Contract wage").text = $"{player.Salary}";
        Field("Contract months").text = "24";
        PlusOfferTests.Press("Send");
        yield return Left();
        var sent = Sent(player.Id);
        Near(1.25, Share(sent), "the share of the usual wage for the rotation instead of a start");
        Set(Mod, Places, false);
        Near(1d, Share(sent), "the share with promised places off");
        Set(Mod, Places, true);
        Ask(Store, "Offered", sent, Promised("Starter", "Rotation", 0.1), null);
        Near(0.9, Share(sent), "the share of the usual wage for a start nobody expected");
    }

    private static IEnumerable<Wait> AcademyRefused()
    {
        On(Places);
        foreach (var isOn in new[] { false, true })
        {
            Set(Mod, Places, isOn);
            var player = Renewing();
            var offer = Offer(player, player.ComputeWage(GlobalValues.TeamId, false) * 3) ?? throw new TestFailed("the game made no offer");
            Ask(Store, "Offered", offer, Promised("Academy", "Starter", 0d), null);
            ContractEngine.Instance.CreateSigningContractEmail(offer);
            Same(!isOn, IsAgreed(offer), $"a contract agreed at three times the wage, with promised places {(isOn ? "on" : "off")}");
        }
        yield break;
    }

    private static IEnumerable<Wait> BrokenPromise()
    {
        var player = WithPromise("Starter");
        var id = player.Id;
        Play(12, Other(player));
        yield return Wait.Pause(0.3f);
        ToMonday();
        Same(1, Mails(Warning), "warnings after 0 of 12 maps");
        Check(!player.WantsTransfer, "the player asks to leave with the warning");
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        player = DataPlayers.Get(id);
        Play(12, Other(player)); // Only maps after the warning count for the judgement.
        yield return Wait.Pause(0.3f);
        Days(27);
        Check(!player.WantsTransfer && Mails(Warning) == 1, "something happened before the four weeks were over");
        var steps = Drops();
        Days(1);
        Check(player.WantsTransfer, "the player doesn't ask to leave after a broken promise");
        Same(1, Mails(Broken), "letters about the broken promise");
        Days(35);
        Same((1, 1), (Mails(Warning), Mails(Broken)), "letters five weeks later");
        Check(Drops() - steps is 0 or 1, "morale fell more than once"); // The game can spare a player the drop.

        int Drops() => player.MentalStatus._history.Snapshot().Count(c => c.Reason == MentalChangeReason.PromiseFailed);
    }

    private static IEnumerable<Wait> NotBroken()
    {
        var player = WithPromise("Starter");
        Play(8, player);
        Play(4, Other(player)); // 8 of 12 is more than 60%.
        yield return Wait.Pause(0.3f);
        ToMonday();
        Same(0, Mails(Warning), "warnings after 8 of 12 maps");
        player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Injured;
        Play(20, Other(player));
        yield return Wait.Pause(0.3f);
        ToMonday();
        Same(0, Mails(Warning), "warnings after 20 maps with an injury");
    }

    private static IEnumerable<Wait> WayOut()
    {
        var player = WithPromise("Rotation");
        DataFinances.Club.OperationalBudget = 1_000_000;
        Play(12, Other(player));
        yield return Wait.Pause(0.3f);
        Ask("PlusPlaces", "Settle", player);
        Same(1_000_000, Operating, "the operating budget without a warning");
        ToMonday();
        Same(1, Mails(Warning), "warnings after 0 of 12 maps");
        Ask("PlusPlaces", "Settle", player);
        Same(1_000_000 - player.Salary, Operating, "the operating budget after the way out");
        Ask("PlusPlaces", "Settle", player);
        Same(1_000_000 - player.Salary, Operating, "the operating budget after a second try");
        Days(35);
        Check(!player.WantsTransfer && Mails(Broken) == 0, "a promise that was settled still counted as broken");
    }

    private static IEnumerable<Wait> PlacesOff()
    {
        var player = WithPromise("Starter");
        Play(12, Other(player));
        yield return Wait.Pause(0.3f);
        ToMonday();
        Same(1, Mails(Warning), "warnings before switching off");
        Set(Mod, Places, false);
        Play(12, Other(player));
        yield return Wait.Pause(0.3f);
        Days(35);
        Check(!player.WantsTransfer && Mails(Broken) == 0, "a promise was broken while promised places were off");
        Set(Mod, Places, true);
        Days(14);
        Check(!player.WantsTransfer && Mails(Warning) == 1 && Mails(Broken) == 0, "maps from before or during the break still count");
    }

    // Stars

    /// <summary>The best players of other clubs who have no reason to leave, each from another club, with your club far below theirs.</summary>
    internal static List<DataPlayer> Best(int count)
    {
        GlobalValues.DataTeam.ERS = DataTeam.MinERS;
        var stars = OfferWindowTests.Targets().Where(p => !p.WantsTransfer && !p.WillRetire && ContractHelper.GetContractMonthsRemaining(p) > 6
                && DataTeams.Get(p.TeamId) is { IsAcademy: false } club && club.MainSquad.Contains(p.Id) && club.ERS > 3 * GlobalValues.DataTeam.ERS)
            .OrderByDescending(p => p.Rating).GroupBy(p => p.TeamId).Select(g => g.First()).Take(count).ToList();
        SkipIf(stars.Count < count, "too few stars at much better clubs");
        return stars;
    }

    private static IEnumerable<Wait> StarRefuses()
    {
        Enable();
        var stars = Best(2);
        foreach (var (star, isOn) in new[] { (stars[0], false), (stars[1], true) })
        {
            Set(Mod, Stars, isOn);
            var offer = Offer(star, star.ComputeWage(GlobalValues.TeamId, false) * 3) ?? throw new TestFailed("the game made no offer");
            ContractEngine.Instance.CreateSigningContractEmail(offer);
            Same(!isOn, IsAgreed(offer), $"a star who agreed at three times the wage, with the switch {(isOn ? "on" : "off")}");
            if (isOn) Check(!offer._isActiveNegolations, "the talks go on after the refusal");
        }
        yield break;
    }

    private static IEnumerable<Wait> ScoutWords()
    {
        SkipIf(DataStaffs.GetMyStaffByRole(StaffRole.Scout) == null, "the club has no scout");
        Enable();
        var star = Best(1).Single();
        foreach (var isOn in new[] { false, true })
        {
            Set(Mod, Stars, isOn);
            PopupCreator.Instance.ShowTransferOffer(star, null);
            yield return Wait.Pause(0.5f);
            Same(isOn, OfferWindowTests.Popup._scoutRecomendation._recomendationText.text?.Contains(Doubt) == true, $"whether the scout doubts it, with the switch {(isOn ? "on" : "off")}");
            OfferWindowTests.Popup.gameObject.SetActive(false);
        }
    }
}
