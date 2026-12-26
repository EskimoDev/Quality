using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.OfferWindowTests;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Quality's page for an offer, through its own buttons, with the result looked up in the game. Also the market value on the player's page.</summary>
internal static class DealPageTests
{
    private const string Mod = "eskimodev.quality", PageName = "eskimodev.quality.offer";

    internal static void Register()
    {
        Add("a bid opens from its email, and leaving changes nothing", FromEmail);
        Add("their price opens from its email", TheirAnswer);
        Add("a bid on the new Mail page", () => OnNewMail(() => Incoming()));
        Add("their price on the new Mail page", () => OnNewMail(TheirPrice));
        Add("a chat that a rule answers behind the page", ChatBehind);
        Add("a new bid from the player's page", NewBid);
        Add("accept", () => Sell(accept: true));
        Add("counter-offer", () => Sell(accept: false));
        Add("accept a bid for a move in 8 days", () => AcceptSoon(isAnswer: false));
        Add("accept a buyer's answer for a move in 4 days", () => AcceptSoon(isAnswer: true));
        Add("a sold player leaves on the day on the page", Leaves);
        Add("deals already agreed", Agreed);
        Add("a bid for an academy player", ForAcademyPlayer);
        Add("a new bid for the academy", ToAcademy);
        Add("another club's wage", Wage);
        Add("the same club's bid to another club", OthersTalks);
        Add("Send while typing the months", SendWhileTyping);
        Add("a page that can't be drawn", CannotDraw);
        Add("decline", Decline);
        Add("a refusal stays on the page", Refused);
        Add("the numbers", Numbers);
        Add("option off", Off);
        Add("loan", Loan);
        Add("no scout", NoScout);
        Add("nobody else in the role", NobodyElse);
        Add("market value on the player's pages", Value);
        Add("a second offer from its email", SecondEmail);
        Add("a second offer from the right-click menu", SecondRightClick);
        Add("the command twice", CommandTwice);
        Add("a form filled in for someone else", OtherContents);
        TestCommands.Register("dealpage", "dealpage bid|offer|loan: has a club bid for one of your players, answer a bid of yours with a price, or starts a loan offer, and opens the page for it twice. Writes down how many milliseconds each time took, and how many of them went into the other club's last deals. dealpage mail bid|offer opens the email instead. Changes the open career.", a => Command(a));

        static void Add(string name, Func<IEnumerable<Wait>> run) => Tests.BuiltIn("deal page: " + name, Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    private static IEnumerable<Wait> Command(string[] words)
    {
        // The game's own window may still be open from before.
        if (OfferWindow.Current == null) Popup.gameObject.SetActive(false);
        return string.Join(" ", words) switch
        {
            "bid" => Timed(Incoming()),
            "offer" => Timed(TheirPrice()),
            "loan" => TimedLoan(LoanTarget()),
            "mail bid" => InMail(Incoming().Email),
            "mail offer" => InMail(TheirPrice().Email),
            _ => throw new TestFailed("give bid, offer, loan, mail bid or mail offer"),
        };
    }

    private static IEnumerable<Wait> Timed(PendingOffer offer)
    {
        return Twice(Press);

        IEnumerable<Wait> Press()
        {
            offer.Email.Content.Actions.Confirm();
            yield break;
        }
    }

    private static IEnumerable<Wait> TimedLoan(DataPlayer player) => Twice(() => FromProfile(player)).Concat(ChooseLoan());

    /// <summary>Opens the page, goes back and opens it again. Counts from the last click until the page can be used.</summary>
    private static IEnumerable<Wait> Twice(Func<IEnumerable<Wait>> click)
    {
        var deal = AccessTools.TypeByName("Quality.Deal") ?? throw new TestFailed("Quality has no Deal");
        var search = AccessTools.Field(deal, "SearchTime") ?? throw new TestFailed("Quality doesn't measure the search");
        AccessTools.Method(deal, "Forget").Invoke(null, null); // An earlier page of today may have found the same deals.
        foreach (var isFirst in new[] { true, false })
        {
            if (!isFirst)
            {
                MainWindows._instance.GoBack();
                yield return Left();
                yield return Wait.Pause(0.5f);
            }
            var (clock, before) = (Stopwatch.StartNew(), (double)search.GetValue(null)!);
            foreach (var wait in click())
            {
                yield return wait;
                clock.Restart();
            }
            yield return Opened();
            var (all, part) = (clock.Elapsed.TotalMilliseconds, (double)search.GetValue(null)! - before);
            TestCommands.Print($"{(isFirst ? "first" : "second")} time: {all:0} ms until the page was open, {part:0.0} ms of it for the other club's last deals");
            Check(!isFirst || part > 0d, "the search for the last deals wasn't measured");
            yield return Wait.Pause(0.5f); // The game fills in its cards a moment later.
        }
    }

    // The page

    private static RectTransform? Page => Active<RectTransform>().FirstOrDefault(r => r.name == PageName);
    private static string[] Texts(Component? of) => of == null ? Array.Empty<string>() : of.GetComponentsInChildren<TMP_Text>().Select(t => Regex.Replace(t.text ?? "", "<[^>]+>", "")).ToArray();
    private static bool Says(string text) => Texts(Page).Any(t => t.Contains(text));
    private static void MustSay(string text, string what) => Check(Says(text), $"{what} isn't on the page as \"{text}\": {string.Join(" | ", Texts(Page))}");
    private static RectTransform? Part(string name) => Page?.GetComponentsInChildren<RectTransform>().FirstOrDefault(r => r.name == name);
    private static TMP_InputField Fee => Part("Offer fee")?.GetComponent<TMP_InputField>() ?? throw new TestFailed("there is no field for the fee");
    private static OfferWindow Form => OfferWindow.Current ?? throw new TestFailed("no form is open behind the page");
    private static string Money(long sum) => "$" + sum.ToString("N0", Translations.Culture);
    private static TransferOfferPopup Popup => OfferWindowTests.Popup; // The game has a type of this name.

    private static void Click(string caption) => NativeTests.Press(ButtonOf(caption));

    private static RectTransform ButtonOf(string caption)
    {
        Canvas.ForceUpdateCanvases();
        var button = Page?.GetComponentsInChildren<Button>().FirstOrDefault(b => Caption(b).Equals(caption, StringComparison.OrdinalIgnoreCase)) ?? throw new TestFailed($"there is no button {caption}");
        return button.GetComponent<RectTransform>();
    }

    private static TMP_Dropdown Dates => Part("Offer date")?.GetComponentInChildren<TMP_Dropdown>() ?? throw new TestFailed("there is no list of dates");
    private static DateTime DayOf(ContractOffer offer) => new DateTime(offer.TransferDate.Ticks).Date;

    /// <summary>The text that follows this one, or null if it isn't there.</summary>
    private static string? After(string[] texts, string label, int steps = 1) => Array.IndexOf(texts, label) is >= 0 and var at && at + steps < texts.Length ? texts[at + steps] : null;

    /// <summary>How many there are in the role and who, with the deal and without it.</summary>
    private static (string? Count, string? Names, string? CountNow, string? NamesNow) Role(string title)
    {
        var texts = Texts(Page);
        return (After(texts, title), After(texts, title, 2), After(texts, title, 3), After(texts, title, 4));
    }

    private static bool Has(string? names, DataPlayer player) => names?.Split(", ").Contains(player.Nick) == true;

    private static Wait Opened() => Wait.Until(() => ModPages.IsShown && GamePages.Current == PageName && OfferWindow.Current is { Ready: true } && Part("Offer fee") != null, "the page for the offer", 10f);

    /// <summary>What the green button of the email does.</summary>
    private static IEnumerable<Wait> Show(PendingOffer offer)
    {
        offer.Email.Content.Actions.Confirm();
        yield return Opened();
        yield return Wait.Pause(0.5f); // The game fills in its cards a moment later.
    }

    /// <summary>Presses Send, and Yes if the game asks about breaking up the main team.</summary>
    private static IEnumerable<Wait> Send()
    {
        Click("Send");
        if (CoreBreakWarning.IsOpen)
        {
            Canvas.ForceUpdateCanvases();
            NativeTests.Press(CoreBreakWarning._confirm.GetComponent<RectTransform>());
        }
        yield return Wait.Pause(0.3f);
        var notice = PopupCreator.Instance._notification;
        Check(GamePages.Current != PageName || notice == null || !notice.gameObject.activeInHierarchy, $"the game refused: {string.Join(" | ", Texts(notice))}. Page: {string.Join(" | ", Texts(Page))}");
        yield return Left();
    }

    private static Wait Left() => Wait.Until(() => GamePages.Current != PageName && !Popup.gameObject.activeSelf, "the page to close", 5f);

    // The tests

    private static IEnumerable<Wait> FromEmail()
    {
        var bid = Incoming();
        foreach (var wait in FromInbox(bid)) yield return wait;
        MustSay(Money(bid.Price), "their offer");
        MustSay(bid.Person.Nick, "the player");
        MustSay("won't deal with you for a while", "what declining does");
    }

    private static IEnumerable<Wait> TheirAnswer()
    {
        var reply = TheirPrice();
        foreach (var wait in FromInbox(reply)) yield return wait;
        MustSay(Money(reply.Offer.CounterOffer), "their price");
        MustSay(Money(reply.Price), "your last offer");
        Same(reply.Offer.CounterOffer.ToString(), Popup._feeTxt.text, "the fee in the game's form");

        // Another bid for the same player, through the page.
        var fee = reply.Offer.CounterOffer - 1_000;
        if (DataFinances.TransferBudget < fee) DataFinances.TransferBudget = fee + 10_000;
        Fee.text = $"{fee}";
        MustSay($"{Money(1_000)} below their price", "the difference while typing");
        var day = Form.Date.Date;
        foreach (var wait in Send()) yield return wait;
        CheckBid(reply.Person.Cast<DataPlayer>(), GlobalValues.TeamId, fee, day, reply.Offer);
        Check(!reply.Email.IsActive, "their answer is still waiting");
    }

    /// <summary>Opens the email, looks at its card, goes to the page with the email's own button, leaves, and comes back.</summary>
    private static IEnumerable<Wait> FromInbox(PendingOffer offer)
    {
        var sum = offer.Kind == OfferKind.BidForYours ? offer.Price : offer.Offer.CounterOffer;
        foreach (var wait in MvpEmailTests.Open(offer.Email)) yield return wait;
        var card = Texts(MvpEmailTests.Card());
        foreach (var text in new[] { offer.Person.Nick, Money(sum) }) Check(card.Any(t => t.Contains(text)), $"the card in the email has no {text}: {string.Join(" | ", card)}");
        if (MarketValue.Of(offer.Person.Cast<DataPlayer>()) is { } value) Check(card.Contains(Money(value)), $"the card in the email has no market value: {string.Join(" | ", card)}");
        MvpEmailTests.CheckTexts(MvpEmailTests.Card(), "transfer offer");

        var (from, before) = (GamePages.Current, State());
        foreach (var wait in Confirm()) yield return wait;
        Check(Popup.GetComponent<CanvasGroup>() is { alpha: 0f }, "the game's window is visible");
        var estimate = After(card, "Our scout's estimate");
        Same(After(Texts(Page), "Scout's estimate"), estimate, "the scout's estimate in the email, which should be the one on the page");
        Check(estimate == null || Regex.Replace(Form.Scout.Summary, "<[^>]+>", "").Contains(estimate), $"the game's window says something else than {estimate}: {Form.Scout.Summary}");
        Fee.text = "123456";
        MainWindows._instance.GoBack();
        yield return Left();
        Same(from, GamePages.Current, "the page after going back");
        Same(before, State(), "offers, mail and money after leaving");

        foreach (var wait in MvpEmailTests.Open(offer.Email)) yield return wait;
        foreach (var wait in Confirm()) yield return wait;

        IEnumerable<Wait> Confirm()
        {
            Active<EmailView>().Single(v => v._email?.Pointer == offer.Email.Pointer)._confirmBtn.onClick.Invoke();
            yield return Opened();
            yield return Wait.Pause(0.5f);
        }
    }

    /// <summary>Opens an email on the Mail page that is on, the new one or the game's.</summary>
    private static IEnumerable<Wait> InMail(DataEmail email)
    {
        if (!MailPage.NewPage)
        {
            foreach (var wait in MvpEmailTests.Open(email)) yield return wait;
            yield break;
        }
        foreach (var wait in MailPageTests.OpenMail()) yield return wait;
        MailWindow.Open(email);
        yield return Wait.Until(() => MvpEmailTests.Hosts().Length == 1, "one card", 5f);
        yield return Wait.Pause(0.5f);
    }

    /// <summary>The card in the new Mail page's reader, the way to the offer and back, and what is left after Decline.</summary>
    private static IEnumerable<Wait> OnNewMail(Func<PendingOffer> make)
    {
        Set(Mod, "NewMailPage", true);
        var offer = make();
        var (email, isTheirs) = (offer.Email, offer.Kind == OfferKind.Haggling);
        var sum = Money(isTheirs ? offer.Offer.CounterOffer : offer.Price);
        Same(isTheirs ? sum : $"{sum} offered", MailWindow.Fact(email, true), "the sum on the overview");
        foreach (var wait in InMail(email)) yield return wait;
        LooksRight("on opening");

        foreach (var wait in Confirm()) yield return wait;
        MainWindows._instance.GoBack();
        yield return Left();
        yield return Wait.Pause(0.5f);
        LooksRight("after going back");

        foreach (var wait in Confirm()) yield return wait;
        Check(Form.Decline(), "the offer couldn't be declined");
        yield return Left();
        yield return Wait.Pause(0.5f);
        Same("inbox", GamePages.Current, "the page after declining");
        Check(!email.IsActive && new MailPage().Waiting.All(i => i.Email.Pointer != email.Pointer), "the declined offer is still under To answer");
        Same(0, MvpEmailTests.Hosts().Length, "cards after declining");
        Check(!Active<EmailView>().Single()._btnContainer.activeInHierarchy, "the declined offer still has buttons");

        void LooksRight(string when)
        {
            Check(MailWindow.OpenEmail?.Pointer == email.Pointer, $"the offer isn't the open email {when}");
            var card = MvpEmailTests.Card(); // Fails if there isn't exactly one.
            Check(Texts(card).Any(t => t.Contains(sum)), $"the card has no {sum} {when}");
            Check(TopPlayerEmailTests.Inside(card, card.parent.GetComponent<RectTransform>()), $"the card is wider than the email {when}");
        }

        static IEnumerable<Wait> Confirm()
        {
            Active<EmailView>().Single()._confirmBtn.onClick.Invoke();
            yield return Opened();
            yield return Wait.Pause(0.5f);
        }
    }

    /// <summary>The form behind the page isn't an offer that the chat opened, so the day goes on.</summary>
    private static IEnumerable<Wait> ChatBehind()
    {
        Situation.Clear();
        SkipIf(Situation.DayIsHeld(), "something else holds the day");
        foreach (var wait in FromProfile(Targets().First())) yield return wait;
        yield return Opened();
        Set(Mod, "FiveStarHotels", "Decline");
        Chat(DialogSubject.five_star_hotel, StaffRole.EventManager);
        Same(1, Situation.OpenChats, "open chats");
        Check(!Situation.DayIsHeld(), "the form behind the page stopped the day");
        Same(0, Situation.OpenChats, "open chats after the rule");
    }

    private static IEnumerable<Wait> FromProfile(DataPlayer player)
    {
        foreach (var wait in PlayerCareerTests.OpenProfile(player)) yield return wait;
        var page = Active<Player>().First(p => p._player?.Id == player.Id);
        page._transferButton.GetComponentInChildren<Button>(true).onClick.Invoke();
        yield return Wait.Pause(0.2f);
        page._transfer.Cast<PlayerTransferWindow>()._buyBtn.GetComponentInChildren<Button>(true).onClick.Invoke();
    }

    private static IEnumerable<Wait> NewBid()
    {
        const int fee = 50_000;
        var player = Targets().First();
        if (DataFinances.TransferBudget < fee) DataFinances.TransferBudget = fee + 10_000;
        foreach (var wait in FromProfile(player)) yield return wait;
        yield return Opened();
        yield return Wait.Pause(0.5f);
        MustSay(player.Nick, "the player");
        MustSay("None yet", "that there are no offers so far");
        Fee.text = $"{fee}";
        Same($"{fee}", Popup._feeTxt.text, "the fee in the game's form");
        MustSay(Money(DataFinances.TransferBudget - fee), "the transfer budget after the bid");
        var day = Form.Date.Date;
        foreach (var wait in Send()) yield return wait;
        CheckBid(player, GlobalValues.TeamId, fee, day, null);
    }

    private static IEnumerable<Wait> Sell(bool accept)
    {
        var bid = Incoming();
        var (player, price, original) = (bid.Person.Cast<DataPlayer>(), bid.Price, DayOf(bid.Offer));
        foreach (var wait in Show(bid)) yield return wait;
        var dates = Dates;
        Check(!dates.interactable, "the date can be changed although the game would keep theirs");
        if (!accept)
        {
            Fee.text = $"{price + 10_000}";
            Check(dates.interactable, "the date can't be changed for a counter-offer");
            dates.value = dates.value > 0 ? dates.value - 1 : 1;
        }
        var day = Form.Date.Date;
        if (!accept) Check(day != original, "the list didn't change the date in the game's form");
        foreach (var wait in Send()) yield return wait;

        Check(!bid.Email.IsActive, "their email is still waiting");
        var agreed = DataOffers.ContractTransfers.Snapshot().SingleOrDefault(o => o.UserId == player.Id);
        if (accept)
        {
            Same(bid.Offer.Id, agreed?.Id, "the accepted bid");
            Same(price, agreed!.TransferPrice, "the accepted fee");
            Same(original, DayOf(agreed), "the day of the move");
        }
        else
        {
            Check(agreed == null, "a counter-offer sold the player");
            CheckBid(player, bid.Offer.TeamInput, price + 10_000, day, bid.Offer);
        }
    }

    /// <summary>The form only allows days from the tenth on, and the game books the one in the bid anyway.</summary>
    /// <param name="isAnswer">Their answer to a counter-offer of yours, instead of a first bid.</param>
    private static IEnumerable<Wait> AcceptSoon(bool isAnswer)
    {
        var delay = ContractEngine.UserDealTransferDelayDays;
        var bid = Incoming(isAnswer ? 4 : 8);
        var (player, sum, day) = (bid.Person.Cast<DataPlayer>(), bid.Price, DayOf(bid.Offer));
        if (isAnswer)
        {
            var offer = bid.Offer;
            (offer.RoundNumber, offer.PrevTransferPrice, offer.TransferPrice, offer.CounterOffer, offer.CounterOfferDate) = (1, sum, sum * 2, sum += 5_000, GlobalValues.CurrentDate);
        }

        // The tournament starts after the player leaves with their date, and before that with the first date in the form.
        var start = day.AddDays(delay + 1);
        foreach (var wait in WithTournament(start, OnPage)) yield return wait;

        foreach (var wait in Send()) yield return wait;
        var agreed = DataOffers.ContractTransfers.Snapshot().SingleOrDefault(o => o.UserId == player.Id) ?? throw new TestFailed("the game booked nothing");
        Same(day, DayOf(agreed), "the day the game booked, which should be the one on the page");
        Same(sum, agreed.TransferPrice, "the accepted fee");

        IEnumerable<Wait> OnPage()
        {
            foreach (var wait in Show(bid)) yield return wait;
            var first = Form.Date.Date;
            Check(first.AddDays(delay) > start, "the form allows their day, so the test shows nothing");
            Theirs("on opening");

            Fee.text = $"{sum + 10_000}";
            Check(Dates.interactable, "the date can't be changed for a counter-offer");
            Same(Listed(first), Dates.captionText.text, "the date of a counter-offer");
            MustSay($"leaves around {Long(first.AddDays(delay))}", "the day the player leaves with a counter-offer");
            MustSay($"from {Long(first)}", "the day the contract talks start with a counter-offer");
            Check(!Says($"Without {player.Nick}"), "the tournament is without the player although they'd still be there");

            Fee.text = $"{sum}";
            Theirs("with their fee again");

            void Theirs(string when)
            {
                Same(Listed(day), Dates.captionText.text, $"the date {when}");
                Check(!Dates.interactable, $"the date can be changed {when}");
                MustSay($"leaves around {Long(day.AddDays(delay))}", $"the day the player leaves {when}");
                MustSay($"from {Long(day)}", $"the day the contract talks start {when}");
                MustSay($"Without {player.Nick}", $"the tournament that starts after that {when}");
                Same(first, Form.Date.Date, $"the date in the game's form {when}");
            }
        }

        static string Listed(DateTime date) => date.ToString("d MMM yyyy", Translations.Culture);
    }

    private static string Long(DateTime date) => date.ToString("d MMMM", Translations.Culture);

    /// <summary>For as long as this runs, your team is in one tournament only, which starts on this day.</summary>
    private static IEnumerable<Wait> WithTournament(DateTime start, Func<IEnumerable<Wait>> run)
    {
        var own = GlobalValues.TeamId;
        var cup = Invitations.Scheduled.FirstOrDefault(t => t.State is TournamentState.Upcoming or TournamentState.Registration) ?? throw new TestFailed("no tournament is still to come");
        var others = Invitations.Scheduled.Where(t => t.Id != cup.Id && t.Participants.ContainsKey(own)).Select(t => (Cup: t, State: t.Participants[own])).ToList();
        var (joins, end) = (!cup.Participants.ContainsKey(own), cup.DateEnd);
        try
        {
            if (joins) cup.Participants[own] = new TeamTournamentState { TeamId = own, IsActive = true };
            foreach (var (other, _) in others) other.Participants.Remove(own);
            // The game counts the days of the stages back from the end to get the start.
            cup.DateEnd = end.AddDays((start - StartOf(cup)).Days);
            Same(start, StartOf(cup), "the start of the tournament");
            foreach (var wait in run()) yield return wait;
        }
        finally
        {
            cup.DateEnd = end;
            foreach (var (other, was) in others) other.Participants[own] = was;
            if (joins) cup.Participants.Remove(own);
        }

        static DateTime StartOf(DataTournament cup) => new DateTime(cup.DateStart.Ticks).Date;
    }

    /// <summary>Follows an accepted bid until the player is gone. Only a tournament of either club may make that later than the page said.</summary>
    private static IEnumerable<Wait> Leaves()
    {
        const string around = "leaves around ";
        var bid = Incoming(3);
        var (player, buyer, said) = (bid.Person.Cast<DataPlayer>(), bid.Offer.TeamInput, "");
        foreach (var wait in WithTournament(DayOf(bid.Offer).AddDays(30), OnPage)) yield return wait;
        foreach (var wait in Send()) yield return wait;
        var agreed = DataOffers.ContractTransfers.Snapshot().SingleOrDefault(o => o.UserId == player.Id) ?? throw new TestFailed("the game booked nothing");

        // Otherwise the player could turn the new club down or ask for more.
        Set(Mod, "Cheats:Enabled", true);
        Set(Mod, "OffersAccepted", true);
        var held = 0;
        for (var days = 0; days < 60 && player.TeamId == GlobalValues.TeamId; days++)
        {
            var wasPlaying = IsPlaying();
            foreach (var wait in ComingUpTests.NextDay()) yield return wait;
            if (player.TeamId != GlobalValues.TeamId) break;
            Check(DataOffers.ContractTransfers.Contains(agreed), "the deal fell through");
            if (DayOf(agreed) > Today()) continue; // The game sets a new date when the talks are done.
            Check(wasPlaying || IsPlaying(), $"the game did nothing on {Long(Today())} although the deal was due and neither club is in a tournament");
            held++;
        }
        Same(buyer, player.TeamId, "the player's club in the end");
        Same(Long(Today().AddDays(-held)), said, $"the day on the page, for a player who left on {Long(Today())} after {held} days of waiting for a tournament,");

        IEnumerable<Wait> OnPage()
        {
            foreach (var wait in Show(bid)) yield return wait;
            said = Texts(Page).FirstOrDefault(t => t.StartsWith(around))?[around.Length..] ?? throw new TestFailed("the page doesn't say when the player leaves");
        }

        bool IsPlaying() => new[] { GlobalValues.TeamId, buyer }.Any(id => MarketBook.MayDealWhilePlaying(id) != MarketVerdict.Allowed);

        static DateTime Today() => new DateTime(GlobalValues.CurrentDate.Ticks).Date;
    }

    private static IEnumerable<Wait> Agreed()
    {
        const int fee = 12_000, wage = 7_000;
        var academy = Experiments.Academy();
        DataFinances.TransferBudget = 500_000;
        var (bid, club) = (Incoming(), GlobalValues.DataTeam);
        var player = bid.Person.Cast<DataPlayer>();
        var free = club.GetAllPlayers().Snapshot().Where(p => p.Id != player.Id && p.Contract is { IsContract: true, Salary: > 0 } && !ContractEngine.IsOnLoan(p) && !DataOffers.HasActiveNegotiations(p)).Take(2).ToList();
        var young = academy.GetAllPlayers().Snapshot().Where(p => !DataOffers.HasActiveNegotiations(p)).Take(2).ToList();
        Check(free.Count == 2 && young.Count == 2, "there aren't two players without a deal in the main team and in the academy");
        var (sold, bought, target) = (free[0], Targets().First(), Targets().First());
        if (target.Id == bought.Id) target = Targets().First(p => p.Id != bought.Id);
        // One rifler stays and one is sold, both on the bench and in the academy. With nobody else in the role, the table has room for all of them.
        foreach (var other in club.GetAllPlayers().Snapshot().Concat(academy.GetAllPlayers().Snapshot())) other.MainRole = PlayerMainRole.AWPer;
        foreach (var rifler in free.Concat(young).Concat(new[] { player, bought, target })) rifler.MainRole = PlayerMainRole.Rifler;
        foreach (var one in free) club.MainSquad.Remove(one.Id);
        DataOffers.ContractTransfers.Add(new ContractOffer(GlobalValues.CurrentDate.AddDays(12), 24, young[0], bid.Offer.TeamInput, wage, 90_000, TypeContract.FULLTIME, 0) { TeamOutput = academy.Id });
        DataOffers.ContractTransfers.Add(new ContractOffer(GlobalValues.CurrentDate.AddDays(12), 24, bought, club.Id, wage, fee, TypeContract.FULLTIME, 0) { TeamOutput = bought.TeamId });
        DataOffers.ContractTransfers.Add(new ContractOffer(GlobalValues.CurrentDate.AddDays(12), 24, sold, bid.Offer.TeamInput, wage, 90_000, TypeContract.FULLTIME, 0) { TeamOutput = club.Id });

        foreach (var wait in Show(bid)) yield return wait;
        MustSay("with the deals already agreed", "that agreed deals are counted");
        var budget = DataFinances.TransferBudget - fee;
        MustSay(Money(budget), "the transfer budget without the sale");
        MustSay(Money(budget + bid.Price), "the transfer budget with the sale");
        var wages = UserEventEngine.GetFirstTeamPayroll(club).Snapshot().Sum(p => (long)(p.Contract?.Salary ?? 0)) + wage - sold.Contract.Salary;
        MustSay(Money(wages), "the wages without the sale");
        MustSay(Money(wages - player.Salary), "the wages with the sale");
        var role = Role("Riflers in the squad");
        Check(Has(role.Names, bought) && !Has(role.Names, sold) && !Has(role.Names, player), $"with the sale the riflers are {role.Names}");
        Check(Has(role.NamesNow, bought) && !Has(role.NamesNow, sold) && Has(role.NamesNow, player), $"without the sale the riflers are {role.NamesNow}");
        Same((role.Names!.Split(", ").Length, role.NamesNow!.Split(", ").Length), (int.Parse(role.Count!), int.Parse(role.CountNow!)), "the numbers of riflers");
        OnlyThoseWhoStay("on the bench");
        MainWindows._instance.GoBack();
        yield return Left();

        // A bid of your own lists the main team too.
        player.MainRole = PlayerMainRole.AWPer;
        club.MainSquad.Add(sold.Id);
        foreach (var wait in FromProfile(target)) yield return wait;
        yield return Opened();
        yield return Wait.Pause(0.5f);
        OnlyThoseWhoStay("in the main team");

        // The table has each name in a text of its own.
        void OnlyThoseWhoStay(string where)
        {
            var texts = Texts(Page);
            foreach (var one in new[] { free[1], young[1] }) Check(texts.Contains(one.Nick), $"{one.Nick} isn't in the table of riflers: {string.Join(" | ", texts)}");
            Check(!texts.Contains(sold.Nick), $"{sold.Nick} {where} is in the table of riflers although they are sold");
            Check(!texts.Contains(young[0].Nick), $"{young[0].Nick} in the academy is in the table of riflers although they are sold");
        }
    }

    /// <summary>An academy where everyone is a rifler under contract.</summary>
    private static (DataTeam Team, List<DataPlayer> Players) Riflers()
    {
        var team = Experiments.Academy();
        var players = team.GetAllPlayers().Snapshot();
        foreach (var player in players)
        {
            if (player.Contract is not { IsContract: true }) ComingUpTests.Hire(player);
            player.MainRole = PlayerMainRole.Rifler;
        }
        (DataFinances.LedgerOfUserSquad(team) ?? throw new TestFailed("the academy has no budgets")).TransferBudget = 345_678;
        return (team, players);
    }

    private static IEnumerable<Wait> ForAcademyPlayer()
    {
        var (academy, players) = Riflers();
        var bid = Incoming(team: academy);
        var player = bid.Person.Cast<DataPlayer>();
        foreach (var wait in Show(bid)) yield return wait;
        var role = Role("Riflers in the academy");
        Same(($"{players.Count - 1}", $"{players.Count}"), (role.Count, role.CountNow), "the riflers in the academy with the sale and without it");
        Check(!Has(role.Names, player) && Has(role.NamesNow, player), $"the riflers are {role.Names} and {role.NamesNow}");
        foreach (var other in GlobalValues.DataTeam.GetAllPlayers().Snapshot()) Check(!Has(role.NamesNow, other), $"{other.Nick} of the main team is among the academy's riflers");
        MustSay(Money(345_678), "the academy's transfer budget");
        MustSay(Money(345_678 + bid.Price), "the academy's transfer budget after the sale");
    }

    private static IEnumerable<Wait> ToAcademy()
    {
        var (_, players) = Riflers();
        var player = Targets().First();
        player.MainRole = PlayerMainRole.Rifler;
        foreach (var wait in FromProfile(player)) yield return wait;
        yield return Opened();
        yield return Wait.Pause(0.5f);
        MustSay("Riflers in the squad", "the role in the main team");
        var joins = Part("Offer destination")?.GetComponentInChildren<TMP_Dropdown>() ?? throw new TestFailed("there is no choice of the academy");
        joins.value = 1;
        yield return Wait.Pause(0.5f);
        Check(Popup.IsAcademyDestinationChosen(), "the game's form isn't set to the academy");
        var role = Role("Riflers in the academy");
        Same(($"{players.Count + 1}", $"{players.Count}"), (role.Count, role.CountNow), "the riflers in the academy with the player and without");
        Check(Has(role.Names, player) && !Has(role.NamesNow, player), $"the riflers are {role.Names} and {role.NamesNow}");
        MustSay(Money(345_678), "the academy's transfer budget");
    }

    /// <summary>The page and the game's Contract tab show the same.</summary>
    private static IEnumerable<Wait> Wage()
    {
        var targets = Targets().ToList();
        var known = targets.FirstOrDefault(p => MarketValue.Of(p) != null);
        var hidden = targets.FirstOrDefault(p => MarketValue.Of(p) == null);
        SkipIf(known == null, "the scout can't judge anyone");
        foreach (var player in new[] { known, hidden }.Where(p => p != null).Select(p => p!))
        {
            var wage = player.Salary.ToString("N0", Translations.Culture);
            foreach (var wait in PlayerCareerTests.OpenProfile(player)) yield return wait;
            var page = Active<Player>().First(p => p._player?.Id == player.Id);
            page._contractButton.GetComponentInChildren<Button>(true).onClick.Invoke();
            yield return Wait.Pause(0.3f);
            var tab = page._contract.Cast<UserContractWindow>()._wage;
            var isShown = tab.isActiveAndEnabled && string.Concat(tab.text.Where(char.IsDigit)).Contains($"{player.Salary}");
            Same(player.Id == known!.Id, isShown, $"whether the Contract tab shows the wage. It says \"{tab.text}\"");

            foreach (var wait in FromProfile(player)) yield return wait;
            yield return Opened();
            yield return Wait.Pause(0.5f);
            Same(isShown ? $"${wage} a month" : "not known to you", After(Texts(Page), "Wage"), "the wage on the page");
            MainWindows._instance.GoBack();
            yield return Left();
        }
    }

    /// <summary>What the bidder once offered another club for the player is none of your business.</summary>
    private static IEnumerable<Wait> OthersTalks()
    {
        var bid = Incoming();
        var seller = Experiments.Rivals().First(t => t.Id != bid.Offer.TeamInput);
        var old = new ContractOffer(GlobalValues.CurrentDate.AddDays(-100), 24, bid.Person, bid.Offer.TeamInput, 0, 77_777, TypeContract.FULLTIME, 0) { TeamOutput = seller.Id };
        old._isActiveNegolations = false;
        DataOffers.TransferOffers.Add(old);
        foreach (var wait in Show(bid)) yield return wait;
        MustSay(Money(bid.Price), "their offer");
        Check(!Says(Money(77_777)), "the page lists an offer to another club");
    }

    private static IEnumerable<Wait> SendWhileTyping()
    {
        const int fee = 20_000;
        var player = LoanTarget();
        if (DataFinances.TransferBudget < fee) DataFinances.TransferBudget = fee + 10_000;
        foreach (var wait in ShowLoan(player)) yield return wait;
        Fee.text = $"{fee}";
        // The staff's cards only grow, so after this neither number moves what is below them.
        foreach (var months in new[] { "5", "3" })
            foreach (var wait in TypeMonths(months)) yield return wait;

        var input = Months;
        input.ActivateInputField();
        yield return Wait.Until(() => input.isFocused, "focus on the months", 3f);
        input.text = "5";
        // A mouse button that goes down first ends the typing, and then presses what is under it.
        EventSystem.current.SetSelectedGameObject(null);
        input.onEndEdit.Invoke(input.text);
        var press = NativeTests.Hold(ButtonOf("Send"));
        yield return Wait.Pause(0.3f);
        NativeTests.LetGo(press);
        yield return Left();
        var bid = DataOffers.TransferOffers.Snapshot().Single(o => o.UserId == player.Id && o._isActiveNegolations);
        Same((fee, 5), (bid.TransferPrice, bid.LoanDuration), "the loan fee and the months that were sent");
    }

    private static IEnumerable<Wait> CannotDraw()
    {
        var bid = Incoming();
        var page = ModPages.All.Single(p => p.Name == PageName);
        var (draw, before) = (page.Draw, State());
        page.Draw = (_, _) => throw new InvalidOperationException("on purpose");
        try
        {
            bid.Email.Content.Actions.Confirm();
            yield return Wait.Until(() => GamePages.Current != PageName && Popup.gameObject.activeInHierarchy, "the game's window in place of the page", 5f);
            yield return Wait.Pause(0.3f);
        }
        finally { page.Draw = draw; }
        Check(Errors.Take().Any(e => e.Contains("on purpose")), "the log doesn't say why"); // Also keeps this one from failing the test.
        IsLetGo("a page that can't be drawn");
        Same((bid.Offer.Id, bid.Person.Id), (Popup._offer?.Id, Popup._user?.Id), "the offer and the player in the game's window");
        Same($"{bid.Price}", Popup._feeTxt.text, "the fee in the game's window");
        Same(before, State(), "offers, mail and money");
        Popup.gameObject.SetActive(false);
    }

    private static IEnumerable<Wait> Decline()
    {
        var bid = Incoming();
        foreach (var wait in Show(bid)) yield return wait;
        Click("Decline");
        yield return Left();
        Check(!bid.Email.IsActive && !bid.Offer._isActiveNegolations, "the bid stayed open");
        Check(DataOffers.BanTeams.Snapshot().Any(b => b.EntityId == bid.Offer.TeamInput), "the club still deals with you, but the page says it won't");
        Check(!DataOffers.ContractTransfers.Contains(bid.Offer), "declining sold the player");
    }

    private static IEnumerable<Wait> Refused()
    {
        var bid = Incoming();
        foreach (var wait in Show(bid)) yield return wait;
        var before = State();
        Fee.text = "";
        Click("Send");
        var notice = PopupCreator.Instance._notification;
        Check(notice.gameObject.activeInHierarchy, "the game said nothing about the empty fee");
        Same(PageName, GamePages.Current, "the page after a refusal");
        notice.Close();
        yield return Wait.Pause(0.2f);
        Check(Form.Ready, "the fee can't be corrected");
        Same(before, State(), "offers, mail and money after a refusal");
    }

    private static IEnumerable<Wait> Numbers()
    {
        var bid = Incoming();
        var player = bid.Person.Cast<DataPlayer>();
        foreach (var wait in Show(bid)) yield return wait;
        MustSay(Money(bid.Price), "their offer");
        MustSay(Money(player.TransferCost), "the market value of your own player");
        MustSay(Money(DataFinances.TransferBudget), "the transfer budget");
        MustSay(Money(DataFinances.TransferBudget + bid.Price), "the transfer budget after the sale");
        if (DataOffers.ContractTransfers.Count == 0) Check(!Says("already agreed") && Says("as today"), "the page counts agreed deals although there are none");
        MustSay(Money(player.Salary), "the wage");
        MustSay(new DateTime(player.Contract.EndDate.Ticks).ToString("d MMM yyyy", Translations.Culture), "the end of the contract");
        MustSay(DataTeams.Get(bid.Offer.TeamInput).Name, "the club");
        if (Popup._scoutRecomendation._summaryText is { isActiveAndEnabled: true } summary) MustSay(Regex.Replace(summary.text, "<[^>]+>", ""), "what the scout says in the game's window");

        const int more = 12_345;
        Fee.text = $"{bid.Price + more}";
        MustSay(Money(DataFinances.TransferBudget + bid.Price + more), "the transfer budget for another fee");
        MustSay(Money(more), "the difference to their offer");
    }

    private static IEnumerable<Wait> Off()
    {
        Set(Mod, "OfferPage", false);
        var bid = Incoming();
        bid.Email.Content.Actions.Confirm();
        yield return Wait.Pause(0.5f);
        IsGames("a bid");
        Same($"{bid.Price}", Popup._feeTxt.text, "the fee in the game's window");
        Popup.gameObject.SetActive(false);

        foreach (var wait in FromProfile(Targets().First())) yield return wait;
        yield return Wait.Pause(0.5f);
        IsGames("a new bid");
        Popup.gameObject.SetActive(false);

        static void IsGames(string what)
        {
            Check(GamePages.Current != PageName, $"the page opened for {what} with the option off");
            Check(Popup.gameObject.activeInHierarchy && Popup.GetComponent<CanvasGroup>() is not { alpha: 0f }, $"the game's window didn't open for {what}");
        }
    }

    private static DataPlayer LoanTarget() => Targets().First(p => p.Contract.EndDate.Ticks > GlobalValues.CurrentDate.AddYears(1).Ticks);

    /// <summary>A new offer from the player's page, with Loan chosen.</summary>
    private static IEnumerable<Wait> ShowLoan(DataPlayer player)
    {
        foreach (var wait in FromProfile(player)) yield return wait;
        yield return Opened();
        foreach (var wait in ChooseLoan()) yield return wait;
    }

    private static IEnumerable<Wait> ChooseLoan()
    {
        var types =Part("Offer type")?.GetComponentInChildren<TMP_Dropdown>() ?? throw new TestFailed("there is no choice of a loan");
        types.value = 1;
        yield return Wait.Until(() => Part("Offer months") != null, "the field for the months", 5f);
        yield return Wait.Pause(0.5f);
    }

    private static TMP_InputField Months => Part("Offer months")?.GetComponent<TMP_InputField>() ?? throw new TestFailed("there is no field for the months");

    /// <summary>What leaving the field does.</summary>
    private static IEnumerable<Wait> TypeMonths(string text)
    {
        var input = Months;
        input.text = text;
        input.onEndEdit.Invoke(text);
        yield return Wait.Pause(0.3f);
    }

    private static IEnumerable<Wait> Loan()
    {
        var player = LoanTarget();
        const int fee = 20_000, months = 5;
        if (DataFinances.TransferBudget < fee) DataFinances.TransferBudget = fee + 10_000;
        foreach (var wait in ShowLoan(player)) yield return wait;
        Same(TypeContract.LOAN, Popup._typeContract, "the kind of deal in the game's form");
        MustSay("Loan fee", "the name of the fee");
        Check(!Says("Market value"), "a loan fee is compared with the market value");
        Same("3", Popup._loanDurationTxt.text, "the months the game's form starts with");
        Same("3", Months.text, "the months on the page");
        MustSay($"3 to {Popup.MaxLoanTermForThisDeal()}", "how long the loan can be");
        MustSay(Return(3), "the day the loan ends");

        foreach (var wait in TypeMonths("")) yield return wait;
        Check(!Texts(Page).Any(t => t.StartsWith("until ")), "the page names a day of return without months");
        foreach (var wait in TypeMonths($"{months}")) yield return wait;
        MustSay(Return(months), "the day a longer loan ends");
        Fee.text = $"{fee}";
        foreach (var wait in Send()) yield return wait;
        var bid = DataOffers.TransferOffers.Snapshot().Single(o => o.UserId == player.Id && o._isActiveNegolations);
        Same(TypeContract.LOAN, bid.TypeContract, "the kind of deal that was sent");
        Same(fee, bid.TransferPrice, "the loan fee that was sent");
        Same(months, bid.LoanDuration, "the months that were sent");

        static string Return(int after) => "until " + Form.Date.Date.AddMonths(after).ToString("d MMMM yyyy", Translations.Culture);
    }

    // A second offer while the page is open

    /// <summary>The page, the form behind it and the game's own fields are about the same offer.</summary>
    private static void CheckTogether(PendingOffer offer)
    {
        var sum = offer.Kind == OfferKind.BidForYours ? offer.Price : offer.Offer.CounterOffer;
        Same(offer.Offer.Id, Form.Offer?.Offer.Id, "the offer of the form");
        Same(offer.Offer.Id, Popup._offer?.Id, "the offer in the game's window");
        Same(offer.Person.Id, Popup._user?.Id, "the player in the game's window");
        Same($"{sum}", Popup._feeTxt.text, "the fee in the game's window");
        Same(sum.ToString("N0", Translations.Culture), Fee.text, "the fee on the page");
        Check(MainWindows._instance._nameWindow.text.EndsWith($"for {offer.Person.Nick}"), $"the title is \"{MainWindows._instance._nameWindow.text}\"");
        MustSay(offer.Person.Nick, "the player");
        MustSay(Money(sum), "the sum");
    }

    /// <summary>What must not change about an offer that nobody answered.</summary>
    private static string StateOf(PendingOffer offer) =>
        $"{offer.Email.IsActive} {offer.Offer._isActiveNegolations} {offer.Offer.TransferPrice} {offer.Offer.CounterOffer} {DataOffers.TransferOffers.Snapshot().Count(o => o.UserId == offer.Offer.UserId)} {DataOffers.ContractTransfers.Contains(offer.Offer)}";

    /// <summary>Sends another price for the second offer, and looks at both.</summary>
    private static IEnumerable<Wait> SendSecond(PendingOffer first, PendingOffer second)
    {
        var before = StateOf(first);
        CheckTogether(second);
        var fee = second.Offer.CounterOffer - 1_000;
        if (DataFinances.TransferBudget < fee) DataFinances.TransferBudget = fee + 10_000;
        Fee.text = $"{fee}";
        MustSay($"{Money(1_000)} below their price", "the difference to the second offer");
        var day = Form.Date.Date;
        foreach (var wait in Send()) yield return wait;
        CheckBid(second.Person.Cast<DataPlayer>(), GlobalValues.TeamId, fee, day, second.Offer);
        Same(before, StateOf(first), "the first offer");
    }

    private static IEnumerable<Wait> SecondEmail()
    {
        var (first, second) = (Incoming(), TheirPrice());
        foreach (var wait in Show(first)) yield return wait;
        CheckTogether(first);
        Fee.text = "123456";
        foreach (var wait in Show(second)) yield return wait;
        foreach (var wait in SendSecond(first, second)) yield return wait;
    }

    private static IEnumerable<Wait> CommandTwice()
    {
        foreach (var wait in Command(new[] { "bid" })) yield return wait;
        var first = Form.Offer ?? throw new TestFailed("the page has no offer");
        CheckTogether(first);
        foreach (var wait in Command(new[] { "offer" })) yield return wait;
        foreach (var wait in SendSecond(first, Form.Offer ?? throw new TestFailed("the page has no second offer"))) yield return wait;
    }

    /// <summary>The menu calls the game's method without the player's page, as here, and gets the game's own window.</summary>
    private static IEnumerable<Wait> SecondRightClick()
    {
        const int fee = 50_000;
        var (first, player) = (Incoming(), Targets().First());
        if (DataFinances.TransferBudget < fee) DataFinances.TransferBudget = fee + 10_000;
        foreach (var wait in Show(first)) yield return wait;
        var before = StateOf(first);
        PopupCreator.Instance.ShowTransferOffer(player, null);
        yield return Wait.Pause(0.5f);
        IsLetGo("a bid from the menu");
        Same(player.Id, Popup._user?.Id, "the player in the game's window");
        Popup._feeTxt.text = $"{fee}";
        Popup._feeTxt.onEndEdit.Invoke($"{fee}");
        var day = new DateTime(Popup._transferDate.GetSelectedDate().Ticks).Date;
        Popup.CreateOffer();
        CheckBid(player, GlobalValues.TeamId, fee, day, null);
        Same(before, StateOf(first), "the first offer");
        Popup.gameObject.SetActive(false);
        // It covers the page and has no button. The game closes it after two seconds.
        yield return Wait.Until(() => !PopupCreator.Instance._offerSendedPopup.gameObject.activeInHierarchy, "the game's note that the offer was sent to close", 5f);

        // Something that fills in the window without the game's way to it.
        foreach (var wait in Show(first)) yield return wait;
        CheckTogether(first);
        Popup.InitForListing(first.Person, null);
        yield return Wait.Pause(0.5f);
        IsLetGo("a listing");
        Same(before, StateOf(first), "the first offer after a listing");
        Popup.gameObject.SetActive(false);
    }

    private static void IsLetGo(string what)
    {
        Check(OfferWindow.Current == null, $"the page still holds the window after {what}");
        Check(GamePages.Current != PageName, $"the page is still open after {what}");
        Check(Popup.gameObject.activeInHierarchy && Popup.GetComponent<CanvasGroup>() is not { alpha: 0f }, $"the game's window can't be seen after {what}");
    }

    /// <summary>Changes the game's window behind the back of every hook.</summary>
    private static IEnumerable<Wait> OtherContents()
    {
        var (first, second) = (Incoming(), TheirPrice());
        foreach (var wait in Show(first)) yield return wait;
        var (form, before) = (Form, State());
        (Popup._user, Popup._offer, Popup._email) = (second.Person, second.Offer, second.Email);
        Check(!form.IsOpen && !form.Ready, "the form is ready although the window is about someone else");
        Click("Send");
        Click("Decline");
        Check(!form.Decline(), "the form declined");
        Same(before, State(), "offers, mail and money after pressing both buttons");
        yield return Wait.Pause(0.3f);
        IsLetGo("other contents");
        Same(before, State(), "offers, mail and money afterwards");
        Popup.gameObject.SetActive(false);
    }

    private static IEnumerable<Wait> NoScout()
    {
        for (var tries = 0; tries < 5 && DataStaffs.GetMyStaffByRole(StaffRole.Scout) is { } person; tries++) GlobalValues.DataTeam.RemoveUser(person);
        Check(DataStaffs.GetMyStaffByRole(StaffRole.Scout) == null, "the scout couldn't be let go");
        foreach (var wait in Show(Incoming())) yield return wait;
        var text = Popup._scoutRecomendation._noStaffText.text;
        Check(!string.IsNullOrEmpty(text), "the game says nothing about the missing scout");
        MustSay(Regex.Replace(text, "<[^>]+>", ""), "the game's text without a scout");
        Check(!Says("Scout's estimate"), "there is an estimate without a scout");
    }

    private static IEnumerable<Wait> NobodyElse()
    {
        var bid = Incoming();
        var player = bid.Person.Cast<DataPlayer>();
        var mine = GlobalValues.DataTeam.GetAllPlayers().Snapshot().Concat(GlobalValues.DataTeam.GetAcademyTeam()?.GetAllPlayers().Snapshot() ?? new());
        foreach (var other in mine) other.MainRole = other.Id == player.Id ? PlayerMainRole.Rifler : PlayerMainRole.AWPer;
        foreach (var wait in Show(bid)) yield return wait;
        MustSay("You have no other rifler on the bench or in the academy.", "that nobody else plays the role");
    }

    // The market value on the player's own pages

    private static IEnumerable<Wait> Value()
    {
        // Your own, one the scout can judge, and one they can't, if there is one.
        var others = Experiments.Players().Where(p => !p.Retired && !p.WillRetire).ToList();
        var players = new[] { GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().First(), others.FirstOrDefault(p => MarketValue.Of(p) != null), others.FirstOrDefault(p => MarketValue.Of(p) == null) };
        foreach (var player in players.Where(p => p != null).Select(p => p!))
        {
            foreach (var wait in PlayerCareerTests.OpenProfile(player)) yield return wait;
            var line = Line(player);
            var page = PageOf(player);
            page._transferButton.GetComponentInChildren<Button>(true).onClick.Invoke();
            yield return Wait.Pause(0.3f);
            var price = page._transfer.Cast<PlayerTransferWindow>()._priceTxt.text;
            var expected = price.Contains('?') ? "?" : $"${price}";
            Same($"Market value  {expected}", line, $"the line on the page of {player.Nick}, whose Transfer tab says {price}");
            foreach (var wait in PlayerCareerTests.OpenCareer(player, "Rating")) yield return wait;
            Same(expected, After(PlayerCareerTests.Texts(PlayerCareerTests.Parts("Profile").FirstOrDefault()), "Market value"), $"the market value at the top of the career of {player.Nick}");
        }

        // Players outside every academy, under contract, whose trophies can be made up. One the scout can judge has the longer line.
        var fitting = others.Where(p => p.Contract is { IsContract: true } && DataTeams.Get(p.TeamId) is { IsAcademy: false } && PlayerStatsDatabase.Get(p.Id) != null).ToList();
        SkipIf(fitting.Count == 0, "the game has no trophies of any player");
        var late = fitting.FirstOrDefault(p => MarketValue.Of(p) != null) ?? fitting[0];
        var farAway = fitting.OrderByDescending(p => p.Country?.Length ?? 0).First();

        // The page shows the Academy badge for a player under contract whose team is an academy.
        var cases = (from academy in new[] { false, true }
                     from retires in new[] { false, true }
                     from honoured in new[] { false, true }
                     select (Player: late, academy, retires, honoured)).Append((Player: farAway, academy: true, retires: true, honoured: true));
        foreach (var (player, academy, retires, honoured) in cases)
        {
            var (team, stats) = (DataTeams.Get(player.TeamId), PlayerStatsDatabase.Get(player.Id));
            var (wasRetiring, honours) = (player.WillRetire, stats._careerHonours);
            try
            {
                team.IsAcademy = academy;
                player.WillRetire = retires;
                stats._careerHonours = new();
                if (honoured) stats._careerHonours.Add(new CareerHonour { TournamentId = "test", TournamentName = "Test Major", LogoKey = "", Year = Seasons.ThisYear, Tier = TournamentType.Major, Place = 1 });
                foreach (var wait in PlayerCareerTests.OpenProfile(player)) yield return wait;
                yield return Wait.Pause(0.5f);
                CheckPlace(player, academy, retires, honoured);
            }
            finally
            {
                team.IsAcademy = false;
                player.WillRetire = wasRetiring;
                stats._careerHonours = honours;
            }
        }

        Set(Mod, "MarketValue", false);
        foreach (var wait in PlayerCareerTests.OpenProfile(late)) yield return wait;
        Same("", Line(late), "the line with the option off");

        static void CheckPlace(DataPlayer player, bool academy, bool retires, bool honoured)
        {
            var (tab, when) = (Tab(player), $"{(retires ? "with" : "without")} the line about retiring, {(honoured ? "with" : "without")} a trophy and {(academy ? "with" : "without")} the Academy badge, for {player.Nick} from {player.Country}");
            Same(academy, tab._academy.activeInHierarchy, $"whether the game shows the Academy badge {when}");
            Check(!honoured || tab._honours.gameObject.activeInHierarchy, $"the game shows no trophies {when}");
            var notice = tab._nowStaffText;
            var says = notice.isActiveAndEnabled ? notice.text : "";
            Check(retires ? says.StartsWith("Has announced retirement") && !says.Contains('\n') : says == "", $"the game's label on the page {when} says \"{says}\"");
            var labels = tab.GetComponentsInChildren<TMP_Text>(true).Where(t => t.name == MarketValue.Name).ToList();
            Same(1, labels.Count, $"labels for the market value {when}");
            var words = Written(labels[0]);
            Check(labels[0].isActiveAndEnabled && words.width > 0f, $"the market value isn't shown {when}");
            foreach (var other in tab.GetComponentsInChildren<TMP_Text>().Where(t => t.Pointer != labels[0].Pointer && !string.IsNullOrWhiteSpace(t.text)))
                Check(!words.Overlaps(Written(other)), $"the market value is over \"{other.text}\" {when}");
            foreach (var gauge in new[] { tab._formImage, tab._healthImage, tab._prImage })
            {
                var (low, high) = (gauge.transform.TransformPoint(gauge.rectTransform.rect.min).y, gauge.transform.TransformPoint(gauge.rectTransform.rect.max).y);
                Check(words.yMax <= low || words.yMin >= high, $"the market value is over {gauge.name} {when}");
            }
            // The line across the page is 69 above the middle of the list with the roles, on a screen 1920 wide.
            var roles = tab._mainRoleDropdown.GetComponent<RectTransform>();
            Check(words.yMin > roles.TransformPoint(roles.rect.center).y + 72f * roles.lossyScale.y, $"the market value is on the line below it {when}");
        }

        static Player PageOf(DataPlayer player) => Active<Player>().First(p => p._player?.Id == player.Id);

        static PlayerOverview Tab(DataPlayer player) => PageOf(player)._overview.Cast<PlayerOverview>();

        // Where the letters are on the screen, not the box around them.
        static Rect Written(TMP_Text text)
        {
            text.ForceMeshUpdate();
            var bounds = text.textBounds;
            var (low, high) = (text.transform.TransformPoint(bounds.min), text.transform.TransformPoint(bounds.max));
            return Rect.MinMaxRect(low.x, low.y, high.x, high.y);
        }

        static string Line(DataPlayer player) => string.Join(" | ", Tab(player).GetComponentsInChildren<TMP_Text>().Where(t => t.name == MarketValue.Name).Select(t => Regex.Replace(t.text, "<[^>]+>", "")));
    }
}
