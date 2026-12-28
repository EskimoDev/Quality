using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class OfferWindowTests
{
    private static ModPage? _page;
    internal static TransferOfferPopup Popup => PopupCreator.Instance._popupTransferOffer;

    internal static void Register()
    {
        TestCommands.Register("offerfacts", "offerfacts <player>: prices and hidden figures on the player's tabs and in Scouting.", OfferFacts.Run);
        Add("new bid", () => Buy(false));
        Add("reply to their price", () => Buy(true));
        Add("counter as seller", () => Sell(false));
        Add("accept as seller", () => Sell(true));
        Add("decline", Decline);
        Add("refused send", Refused);
        Add("leave and reopen", Leave);
        Add("loan terms and Back", Loan);
        Add("day passes", NextDay);

        static void Add(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("native: offer window " + name, QualityLib.Plugin.Id, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    private static ModPage OpenPage(DataPlayer player)
    {
        _page ??= ModPages.Add(Plugin.Id, "offer-test", p => p.Player?.Nick ?? "", (_, _) => { });
        _page.Open(player);
        return _page;
    }

    internal static IEnumerable<DataPlayer> Targets() => Experiments.Players().Where(p =>
        !p.Retired && p.Contract.IsContract && !DataOffers.HasActiveNegotiations(p) && !ContractEngine.RefusesBidWindow(p)
        && !DataOffers.BanTeams.Snapshot().Any(b => b.EntityId == p.TeamId)
        && !DataOffers.BanPlayers.Snapshot().Any(b => b.EntityId == p.Id));

    private static Wait Opened(OfferWindow form) => Wait.Until(() => ModPages.IsShown && form.Ready
        && !string.IsNullOrEmpty(form.Title), "the page and the game's transfer form", 5f);

    /// <summary>Bids for one player after another, with less each time, until a club names a price. The bids before that leave nothing behind.</summary>
    internal static PendingOffer TheirPrice() => TheirPrice(0, null);

    /// <param name="least">What the player has to be worth to their club.</param>
    /// <param name="sent">Gets each bid before the club answers.</param>
    internal static PendingOffer TheirPrice(int least, Action<ContractOffer>? sent)
    {
        var engine = ContractEngine.Instance;
        var offers = DataOffers.TransferOffers.Snapshot().Select(o => o.Id).ToHashSet();
        var emails = DataEmails.Emails.Snapshot().Select(e => e.Pointer).ToHashSet();
        var bans = DataOffers.BanTeams.Snapshot().Concat(DataOffers.BanPlayers.Snapshot()).Select(b => b.Pointer).ToHashSet();
        foreach (var player in Targets().Where(p => least <= 0 || SellingTeamWillingnessCalculator.GetEffectiveMarketRate(p, DataTeams.Get(p.TeamId)) >= least).Take(80))
        {
            var market = SellingTeamWillingnessCalculator.GetEffectiveMarketRate(player, DataTeams.Get(player.TeamId));
            foreach (var percent in new[] { 100, 95, 90, 85 })
            {
                engine.CreateTransferOffer(player, TypeContract.FULLTIME, 0, (int)(market * (long)percent / 100), GlobalValues.CurrentDate.AddDays(20), false);
                if (Experiments.Newest(DataOffers.TransferOffers) is { } bid && bid.UserId == player.Id && !offers.Contains(bid.Id))
                {
                    sent?.Invoke(bid);
                    engine.CreateSigningTransferEmail(bid);
                    if (Offers.Pending.FirstOrDefault(o => o.Kind == OfferKind.Haggling && o.Offer.Id == bid.Id
                        && o.Offer.CounterOffer > 0) is { } reply) return reply;
                }
                Undo();
            }
        }
        throw new TestFailed("no club answered with a price");

        // The bid, the emails about it, and the club's or player's refusal to talk again.
        void Undo()
        {
            foreach (var offer in DataOffers.TransferOffers.Snapshot().Where(o => !offers.Contains(o.Id))) DataOffers.TransferOffers.Remove(offer);
            DataOffers.BumpOfferActivityVersion(); // The game keeps a list of who is in talks.
            foreach (var email in DataEmails.Emails.Snapshot().Where(e => e.IsActive && !emails.Contains(e.Pointer))) DataEmails.Deactivate(email);
            Emails.Delete(e => !emails.Contains(e.Pointer));
            foreach (var list in new[] { DataOffers.BanTeams, DataOffers.BanPlayers })
                foreach (var ban in list.Snapshot().Where(b => !bans.Contains(b.Pointer))) list.Remove(ban);
        }
    }

    /// <param name="days">How far off the day in the bid is.</param>
    /// <param name="team">Whose player it is for. The main team without one.</param>
    internal static PendingOffer Incoming(int days = 15, DataTeam? team = null)
    {
        var buyers = Experiments.Rivals().Take(40).ToArray();
        foreach (var player in (team ?? GlobalValues.DataTeam).GetAllPlayers().Snapshot().Where(p => !p.Retired && !ContractEngine.IsOnLoan(p)).OrderBy(p => DataOffers.HasActiveNegotiations(p)))
        foreach (var buyer in buyers)
        {
            ContractEngine.Instance.CreateAIOfferToUserPlayer(buyer, player, 50_000, 12, TypeContract.FULLTIME, 0,
                GlobalValues.CurrentDate.AddDays(days), BuyerUrgency.Low, 1000);
            if (Offers.Pending.FirstOrDefault(o => o.Kind == OfferKind.BidForYours && o.Offer.UserId == player.Id) is { } bid) return bid;
        }
        throw new TestFailed("no club made a bid");
    }

    private static void Sent(OfferWindow form)
    {
        var result = form.Send();
        if (result == OfferWindow.Result.Question)
        {
            Check(CoreBreakWarning.IsOpen && GamePages.IsCovered(), "no question over the page");
            Canvas.ForceUpdateCanvases();
            NativeTests.Press(CoreBreakWarning._confirm.GetComponent<RectTransform>());
        }
        else Same(OfferWindow.Result.Sent, result, "Send");
        Check(!Popup.gameObject.activeSelf, "the transfer window stayed open");
    }

    internal static void CheckBid(DataPlayer player, string buyer, int fee, DateTime date, ContractOffer? previous)
    {
        var bid = DataOffers.TransferOffers.Snapshot().Single(o => o.UserId == player.Id && o._isActiveNegolations);
        Same(buyer, bid.TeamInput, "buyer");
        Same(player.TeamId, bid.TeamOutput, "seller");
        Same(fee, bid.TransferPrice, "sent fee");
        Same(date, new DateTime(bid.TransferDate.Ticks).Date, "move");
        Same(TypeContract.FULLTIME, bid.TypeContract, "sent type");
        Check(!bid.ToAcademy, "sent to the academy");
        if (previous != null)
        {
            Check(!previous._isActiveNegolations && previous.Id != bid.Id, "the first bid wasn't replaced");
            Same(previous.TransferPrice, bid.PrevTransferPrice, "previous fee");
        }
        Check(DataEmails.Emails.Snapshot().Any(e => !e.IsActive && e.Content?.TryCast<TransferOfferContent>()?.ContractData?.Id == bid.Id),
            "no email for the sent bid");
    }

    private static IEnumerable<Wait> Buy(bool answer)
    {
        var reply = answer ? TheirPrice() : null;
        var player = reply == null ? Targets().First() : reply.Person.Cast<DataPlayer>();
        var fee = reply?.Offer.CounterOffer ?? 50_000;
        if (DataFinances.TransferBudget < fee) DataFinances.TransferBudget = fee + 10_000;
        var page = OpenPage(player);
        using var form = (reply == null ? OfferWindow.Open(page, player) : OfferWindow.Open(page, reply.Email))
            ?? throw new TestFailed("could not open the bid");
        yield return Opened(form);
        if (reply != null) Same(fee.ToString(), form.Fee, "their price on opening");
        var move = form.MinDate.AddDays(3);
        form.Date = move;
        form.Fee = fee.ToString();
        yield return Wait.Pause(0f);
        Sent(form);
        CheckBid(player, GlobalValues.TeamId, fee, move, reply?.Offer);
        if (reply != null) Check(!reply.Email.IsActive, "their answer is still waiting");
    }

    private static OfferWindow Open(PendingOffer bid) => OfferWindow.Open(OpenPage(bid.Person.Cast<DataPlayer>()), bid.Email)
        ?? throw new TestFailed("could not open their bid");

    private static IEnumerable<Wait> Sell(bool accept)
    {
        var bid = Incoming();
        var original = new DateTime(bid.Offer.TransferDate.Ticks).Date;
        var price = bid.Price;
        using var form = Open(bid);
        yield return Opened(form);
        var move = form.MaxDate.AddDays(-2);
        form.Date = move;
        if (!accept) form.Fee = (price + 10_000).ToString();
        Sent(form);
        Check(!bid.Email.IsActive, "their email is still waiting");
        var agreed = DataOffers.ContractTransfers.Snapshot().SingleOrDefault(o => o.UserId == bid.Offer.UserId);
        if (accept)
        {
            Same(bid.Offer.Id, agreed?.Id, "the accepted bid");
            Same(price, agreed!.TransferPrice, "accepted fee");
            Same(original, new DateTime(agreed.TransferDate.Ticks).Date, "accepting keeps the original date");
        }
        else
        {
            Check(agreed == null, "a counter sold the player");
            CheckBid(bid.Person.Cast<DataPlayer>(), bid.Offer.TeamInput, price + 10_000, move, bid.Offer);
        }
    }

    private static IEnumerable<Wait> Decline()
    {
        var bid = Incoming();
        using var form = Open(bid);
        yield return Opened(form);
        var bans = DataOffers.BanTeams.Count;
        Check(form.Decline(), "Decline wasn't available");
        Check(!bid.Email.IsActive && !bid.Offer._isActiveNegolations && !Popup.gameObject.activeSelf, "the bid stayed open");
        Same(bans + 1, DataOffers.BanTeams.Count, "negotiation bans");
        Check(DataOffers.BanTeams.Snapshot().Any(b => b.EntityId == bid.Offer.TeamInput), "the buyer wasn't blocked");
        Check(!DataOffers.ContractTransfers.Contains(bid.Offer), "declining sold the player");
    }

    internal static string State()
    {
        static string Bid(ContractOffer o) => $"{o.Id} {o.TransferPrice} {o.TransferDate.Ticks} {o.TypeContract} {o.LoanDuration} {o.ToAcademy} {o._isActiveNegolations}";
        return string.Join("|", DataOffers.TransferOffers.Snapshot().Select(Bid)) + "/" +
            string.Join("|", DataOffers.ContractOffers.Snapshot().Select(Bid)) + "/" +
            string.Join("|", DataOffers.ContractTransfers.Snapshot().Select(Bid)) + "/" +
            string.Join("|", DataEmails.Emails.Snapshot().Select(e => $"{e.Pointer} {e.IsActive} {e.IsRead}")) + "/" +
            $"{DataFinances.TransferBudget} {DataFinances.WageBudget} {DataFinances.OperationalBudget} {DataFinances.MarketingBudget} {DataFinances.UnlocatedBudget}";
    }

    private static IEnumerable<Wait> Refused()
    {
        var bid = Incoming();
        var before = State();
        using var form = Open(bid);
        yield return Opened(form);
        form.Fee = "";
        Same(OfferWindow.Result.Refused, form.Send(), "empty fee");
        var notice = PopupCreator.Instance._notification;
        Check(notice.gameObject.activeInHierarchy && GamePages.IsCovered(), "the refusal isn't over the page");
        Hotkeys.Run(key => key == KeyCode.Escape);
        Check(Popup.gameObject.activeInHierarchy && ModPages.IsShown, "Escape left the offer behind the refusal");
        notice.Close();
        Check(form.Ready, "can't correct the fee");
        Same(before, State(), "refused offer, mail and money");
    }

    private static IEnumerable<Wait> Leave()
    {
        var bid = Incoming();
        var before = State();
        var previous = GamePages.Current;
        using (var form = Open(bid))
        {
            yield return Opened(form);
            Check(Popup.gameObject.activeInHierarchy && !Popup._feeTxt.IsInteractable(), "hidden fee can still take input");
            Check(Popup.GetComponent<CanvasGroup>().alpha == 0f, "the form isn't hidden");
            form.Fee = "123456";
            Hotkeys.Run(key => key == KeyCode.Escape);
            Same(previous, GamePages.Current, "Escape");
            Check(!Popup.gameObject.activeSelf, "the window survived Escape");
        }
        using (var form = Open(bid))
        {
            yield return Opened(form);
            Check(GamePages.Open("finances"), "the hidden window blocked navigation");
            Check(!Popup.gameObject.activeSelf, "the window survived a page switch");
        }
        Same(before, State(), "unsent offers, mail and money");
        OfferPages.WithGameWindow(() => bid.Email.Content.Actions.Confirm()); // Not on Quality's page.
        yield return Wait.Pause(0.3f);
        var fee = Popup._feeTxt.GetComponent<RectTransform>();
        var hit = NativeTests.Hit(NativeTests.Middle(fee, 0.5f));
        Check(Popup.gameObject.activeInHierarchy && Popup.GetComponent<CanvasGroup>() is not { alpha: 0f }
            && Popup._feeTxt.IsInteractable() && hit != null && hit.transform.IsChildOf(fee), "normal window invisible or blocked");
        Same(bid.Price.ToString(), Popup._feeTxt.text, "fee on reopening normally");
        Popup.gameObject.SetActive(false);
    }

    private static IEnumerable<Wait> Loan()
    {
        var player = Targets().First(p => p.Contract.EndDate.Ticks > GlobalValues.CurrentDate.AddYears(1).Ticks);
        var before = State();
        using var form = OfferWindow.Open(OpenPage(player), player) ?? throw new TestFailed("no loan form");
        yield return Opened(form);
        Check(form.Allows(TypeContract.LOAN), "no loan option");
        form.Type = TypeContract.LOAN;
        Check(form.CanSetLength && Popup._loanDurationContainer.activeInHierarchy, "choosing Loan didn't show the months");
        Same($"{Popup._loanDuration}", Popup._loanDurationTxt.text, "months in the game's field after choosing Loan");
        form.LoanMonths = "6";
        var months = Math.Clamp(Popup.MaxLoanTermForThisDeal(), 3, 6);
        Same(months, Popup._loanDuration, $"months the game's listener used for advice (most {Popup.MaxLoanTermForThisDeal()}, text {Popup._loanDurationTxt.text})");
        form.Date = form.MaxDate.AddDays(1);
        Same(form.MaxDate, new DateTime(Popup._transferDate.GetDateFromOutput().Ticks).Date, "date the picker allowed");
        if (form.CanChooseDestination)
        {
            form.Academy = true;
            Check(Popup.IsAcademyDestinationChosen(), "the window still points to the main team");
        }
        Check(form.Scout.Summary.Length + form.Scout.Advice.Length + form.Scout.NoStaff.Length > 0, "empty scout card");
        Check(form.Cfo.Summary.Length + form.Cfo.Advice.Length + form.Cfo.NoStaff.Length > 0, "empty CFO card");
        MainWindows._instance.GoBack();
        Check(!Popup.gameObject.activeSelf, "Back left a hidden loan open");
        Same(before, State(), "a loan left without sending");
    }

    private static IEnumerable<Wait> NextDay()
    {
        var player = Targets().First();
        var day = GlobalValues.CurrentDate.Date.Ticks;
        using var form = OfferWindow.Open(OpenPage(player), player) ?? throw new TestFailed("no bid form");
        yield return Opened(form);
        form.Fee = "12345";
        foreach (var wait in BuiltInCommands.Advance(skip: false)) yield return wait;
        Check(GlobalValues.CurrentDate.Date.Ticks > day && !Popup.gameObject.activeSelf, "Continue didn't leave the offer");
        Check(!DataOffers.TransferOffers.Snapshot().Any(o => o.UserId == player.Id && o.TeamInput == GlobalValues.TeamId), "Continue sent the bid");
    }
}
