using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusOfferTests;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Quality Plus's page for a roster buyout: opened with the game's button, and the result looked up in the game's own bid.</summary>
internal static partial class CorePageTests
{
    private const string Name = "eskimodev.quality.core";

    internal static void Register()
    {
        TestCommands.Register("corepage", "corepage [no|club|squad]: opens the page Buy a core for a club that fits. With no, a chosen player says no. With club or squad, only shows the button there. Changes the open career.", Command);
        CoreTests.Test("page, the ticks and the price reach the bid", Sends);
        CoreTests.Test("page, a no blocks Send and says why", SaysNo);
        CoreTests.Test("page, budgets", Budgets);
        CoreTests.Test("page, no room in the squad", NoRoom);
        CoreTests.Test("page, withdraw", Withdraws);
        CoreTests.Test("page, off opens the game's window", Off);
        CoreTests.Test("page, back", Back);
        CoreTests.Test("page, an error opens the game's window", Fails);
        CoreTests.Test("page, a bid nobody was asked about", NotAsked);
        CoreTests.Test("page, an open bid keeps the 24 months", () => KeepsLength(true));
        CoreTests.Test("page, an open bid keeps the months that were left", () => KeepsLength(false));
        CoreTests.Test("page, a player in the bid loses their place", Benched);
        CoreTests.Test("page, an error while the players are asked", NotSent);
        CoreTests.Test("page, a sponsor who can't follow any more", LostSponsor);
        CoreTests.Test("page, signing bonuses already offered", Offered);
    }

    private static IEnumerable<Wait> Command(string[] words)
    {
        Check(InCareer, "open a test career first");
        if (words.Length > 1 || words.Length == 1 && words[0] is not ("no" or "club" or "squad")) TestCommands.Fail("use corepage, corepage no, corepage club or corepage squad");
        Errors.Take(); // Only those of this command count.
        var steps = new Steps(() => ForPicture(words.FirstOrDefault()));
        while (!steps.Advance()) yield return Wait.Pause(0f);
        // A command that skips itself would say nothing.
        if ((steps.Failure ?? steps.Skipped) is { } why) TestCommands.Fail(string.Join(" | ", Errors.Take().Prepend($"the page isn't shown as it should be: {why}")));
    }

    private static IEnumerable<Wait> ForPicture(string? what)
    {
        var no = what == "no";
        ModMenu.Close();
        if (RosterBuyout.BuyerPlaying()) TestCommands.Print("Your club is at a tournament. The game takes a bid, but holds the answer and the sale back until it is over.");
        var (seller, five) = CoreTests.Target(toShow: true);
        if (what is "club" or "squad")
        {
            foreach (var wait in what == "club" ? ClubPage(seller) : Squad(seller)) yield return wait;
            Check(Ours() != null, "there is no button");
            yield return Wait.Pause(1f);
            yield break;
        }
        if (no) CoreTests.Weaken(seller);
        foreach (var wait in Open(seller)) yield return wait;
        foreach (var wait in Pick(five.Take(3))) yield return wait;
        if (Part("Notice") != null) TestCommands.Print($"The page says: {Text("Notice")}");
        if (no && Send.interactable) TestCommands.Print("Nobody says no here, as no star is among them.");
        yield return Wait.Pause(1f); // The photos load by themselves.
    }

    // The page

    private static RectTransform? Page => Active<RectTransform>().FirstOrDefault(r => r.name == Name);
    private static RectTransform? Part(string name) => Page?.GetComponentsInChildren<RectTransform>().FirstOrDefault(r => r.name == name);
    private static string Text(string name) => (Part(name) ?? throw new TestFailed($"the page has no {name}")).GetComponentInChildren<TMP_Text>().text;
    private static Button? ButtonOf(string caption) => Page?.GetComponentsInChildren<Button>().FirstOrDefault(b => Caption(b).Equals(caption, StringComparison.OrdinalIgnoreCase));
    private static Button Send => ButtonOf("Send") ?? throw new TestFailed("there is no button Send");
    private static Toggle Tick(DataPlayer player) => Part($"Core {player.Id}")?.GetComponentInChildren<Toggle>() ?? throw new TestFailed($"{player.Nick} isn't on the page");
    private static string Answer(DataPlayer player) => (Part($"Core {player.Id}")?.GetComponentsInChildren<RectTransform>().FirstOrDefault(r => r.name == "Answer")
        ?? throw new TestFailed($"{player.Nick} has no answer on the page")).GetComponentInChildren<TMP_Text>().text;
    private static bool IsDrawn => ModPages.IsShown && GamePages.Current == Name && Part("After Transfer budget") != null && !ModPages.All.Single(p => p.Name == Name).Stale;
    private static Wait Shown() => Wait.Until(() => IsDrawn, "the page Buy a core", 10f);

    private static Button? Ours() => Active<Button>().FirstOrDefault(b => b.name == "Buy core");

    /// <summary>Presses the button for a buyout on the club's page: the game's, or Quality's where it stands in for that one.</summary>
    private static IEnumerable<Wait> Click(DataTeam seller)
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        foreach (var wait in TeamNavigationTests.OpenOrganization(seller)) yield return wait;
        yield return Wait.Pause(0.3f);
        var button = TeamNavigationTests.Organization(seller)!._buyoutBtn;
        if (button == null || !button.gameObject.activeInHierarchy) button = Ours();
        SkipIf(button == null, "neither the game nor Quality has a buyout button for this club today");
        button!.onClick.Invoke();
    }

    private static IEnumerable<Wait> Open(DataTeam seller)
    {
        foreach (var wait in Click(seller)) yield return wait;
        yield return Shown();
        Check(!RosterBuyoutWindow.IsOpen, "the game's window is open as well");
    }

    // A redraw can replace the control before the next frame the tests render.
    private static Wait Reachable(Func<RectTransform> find, string what) => Wait.Until(() =>
    {
        if (!IsDrawn) return false;
        var rect = find();
        return NativeTests.Hit(NativeTests.Middle(rect, 0.5f)) is { } hit && hit.transform.IsChildOf(rect);
    }, what, 5f);

    /// <summary>Ticks exactly these, with the mouse.</summary>
    private static IEnumerable<Wait> Pick(IEnumerable<DataPlayer> players)
    {
        var wanted = players.Select(p => p.Id).ToHashSet();
        foreach (var player in RosterBuyout.GetStarters(ModPages.All.Single(p => p.Name == Name).Team!).Snapshot())
        {
            if (Tick(player).isOn == wanted.Contains(player.Id)) continue;
            RectTransform Box() => Tick(player).GetComponent<RectTransform>();
            yield return Reachable(Box, $"the mouse to reach the tick of {player.Nick}");
            NativeTests.Press(Box());
            yield return Wait.Until(() => IsDrawn && Tick(player).isOn == wanted.Contains(player.Id), $"the tick of {player.Nick}", 5f);
        }
    }

    private static IEnumerable<Wait> PressButton(string caption)
    {
        RectTransform ButtonRect() => (ButtonOf(caption) ?? throw new TestFailed($"there is no button {caption}")).GetComponent<RectTransform>();
        yield return Reachable(ButtonRect, caption);
        NativeTests.Press(ButtonRect());
    }

    private static IEnumerable<Wait> SendBid()
    {
        foreach (var wait in PressButton("Send")) yield return wait;
        yield return Wait.Until(() => RosterBuyout.Pending() != null, "the bid", 5f);
        yield return Wait.Pause(0.3f);
        PopupCreator.Instance._offerSendedPopup.gameObject.SetActive(false);
        yield return Wait.Until(() => IsDrawn && Part("State") != null, "the state of the bid on the page", 5f);
    }

    // The tests

    private static IEnumerable<Wait> Sends()
    {
        var (seller, five) = CoreTests.Target();
        foreach (var wait in Open(seller)) yield return wait;
        foreach (var wait in Pick(five.Take(3))) yield return wait;
        foreach (var wait in PutPrice(1.5f)) yield return wait;
        var list = new Il2CppSystem.Collections.Generic.List<DataPlayer>();
        foreach (var player in five.Take(3)) list.Add(player);
        var price = RosterBuyout.CalculatePrice(list.Cast<Il2CppSystem.Collections.Generic.IEnumerable<DataPlayer>>(), 1.5f);
        Check(Text("Price").Contains($"${price:N0}"), $"the page says {Text("Price")} and not ${price:N0}");
        var budget = DataFinances.TransferBudget;
        foreach (var wait in SendBid()) yield return wait;

        var offer = RosterBuyout.Pending();
        Same(seller.Id, offer.SellerTeamId, "the seller in the game's bid");
        Same(string.Join(",", five.Take(3).Select(p => p.Id).OrderBy(id => id)), string.Join(",", offer.PlayerIds.Snapshot().OrderBy(id => id)), "the players in the game's bid");
        Same(price, offer.Price, "the price in the game's bid");
        Same(budget, DataFinances.TransferBudget, "the transfer budget before the answer");
        Check(five.All(p => p.TeamId == seller.Id), "someone moved with the bid");
    }

    private static IEnumerable<Wait> SaysNo()
    {
        var (seller, five) = CoreTests.Target();
        SkipIf(CoreTests.Place(five[0]) > 250, "no star at a club you can buy from");
        CoreTests.Weaken(seller);
        foreach (var wait in Open(seller)) yield return wait;
        foreach (var wait in Pick(five.Take(3))) yield return wait;
        Check(!Send.interactable, "the bid can be sent although a star says no");
        Same("<b>No</b>\ntoo few points", Answer(five[0]), "the short answer");
        Check(Text("Notice").Contains(five[0].Nick), $"the page doesn't say who: {Text("Notice")}");
        foreach (var wait in PressButton("Send")) yield return wait;
        yield return Wait.Pause(0.3f);
        Check(!RosterBuyout.HasPending(), "a bid went out");
    }

    private static IEnumerable<Wait> Budgets()
    {
        var (seller, five) = CoreTests.Target();
        DataFinances.Club.OperationalBudget = 0;
        foreach (var wait in Open(seller)) yield return wait;
        foreach (var wait in Pick(five.Take(3))) yield return wait;
        Check(!Send.interactable && Text("Notice").Contains("moving bonuses"), "the page doesn't stop a bid without money for the bonuses");
        MainWindows._instance.GoBack();
        yield return Wait.Pause(0.3f);

        // The game would send a bid you can't pay yet. This page doesn't.
        DataFinances.Club.OperationalBudget = 10_000_000;
        var list = new Il2CppSystem.Collections.Generic.List<DataPlayer>();
        foreach (var player in five.Take(3)) list.Add(player);
        var (own, twice) = (Price(1f), Price(2f));
        Check(twice > own, "the slider doesn't change the price");
        DataFinances.TransferBudget = own;
        foreach (var wait in Open(seller)) yield return wait;
        foreach (var wait in Pick(five.Take(3))) yield return wait;
        foreach (var (at, fits) in new[] { (1f, true), (2f, false), (1f, true), (2f, false) })
        {
            foreach (var wait in PutPrice(at)) yield return wait;
            Same(fits, Send.interactable, $"whether the bid can be sent at {at} times their value");
            if (!fits) Check(Text("Notice").Contains($"${twice:N0}") && Text("Notice").Contains($"${own:N0}"), $"the page doesn't give the price and the budget: {Text("Notice")}");
        }

        // The budget can shrink while the page is open.
        foreach (var wait in PutPrice(1f)) yield return wait;
        yield return Reachable(() => Send.GetComponent<RectTransform>(), "Send");
        DataFinances.TransferBudget = own - 1;
        NativeTests.Press(Send.GetComponent<RectTransform>());
        yield return Wait.Pause(0.5f);
        Check(!RosterBuyout.HasPending(), "a bid went out above the budget");
        yield return Wait.Until(() => IsDrawn && !Send.interactable, "Send turning grey", 5f);
        MainWindows._instance.GoBack();
        yield return Wait.Pause(0.3f);

        // The game's own window stays as it was.
        DataFinances.TransferBudget = 0;
        Set(Mod, CoreTests.Core, false);
        Bid(seller, five.Take(3));
        Check(RosterBuyout.HasPending(), "the game's own bid was stopped with the option off");

        int Price(float times) => RosterBuyout.CalculatePrice(list.Cast<Il2CppSystem.Collections.Generic.IEnumerable<DataPlayer>>(), times);
    }

    private static IEnumerable<Wait> NoRoom()
    {
        var (seller, five) = CoreTests.Target();
        CoreTests.Fill(seller);
        var rival = Experiments.Rivals().First(t => t.Id != seller.Id && !t.IsAcademy);
        foreach (var id in GlobalValues.DataTeam.FullSquad.Snapshot()) DataOffers.ContractTransfers.Add(PlusTests.Offer(DataPlayers.Get(id), rival.Id, 5)); // The game releases nobody with a deal.
        SkipIf(RosterBuyouts.Quote(five.Take(3).ToList(), 1f).SeatsShort == 0, "the game still finds room");
        foreach (var wait in Open(seller)) yield return wait;
        foreach (var wait in Pick(five.Take(3))) yield return wait;
        Check(!Send.interactable && Text("Notice") == CreatorDataEmails.Emails.RosterBuyoutWindowWarnSeats, "the page doesn't stop a bid without room, in the game's words");
    }

    private static IEnumerable<Wait> Withdraws()
    {
        var (seller, five) = CoreTests.Target();
        foreach (var wait in Open(seller)) yield return wait;
        foreach (var wait in Pick(five.Take(3))) yield return wait;
        foreach (var wait in SendBid()) yield return wait;
        foreach (var wait in Open(seller)) yield return wait; // The game's button says Withdraw now.
        Check(Part("State") != null && ButtonOf("Send") == null, "the page doesn't show the open bid");
        yield return Wait.Pause(0.2f);
        NativeTests.Press(Part("Withdraw") ?? throw new TestFailed("there is no button to withdraw"));
        var question = PopupCreator.Instance._popupYesNo;
        yield return Wait.Until(() => question.gameObject.activeInHierarchy, "the game's question", 5f);
        Check(RosterBuyout.HasPending(), "the bid ended before the answer");
        question.ClickButtonYes();
        yield return Wait.Until(() => !RosterBuyout.HasPending(), "the end of the bid", 5f);
        yield return Wait.Until(() => IsDrawn && ButtonOf("Send") != null, "the page for a new bid", 5f);
    }

    private static IEnumerable<Wait> Off()
    {
        var (seller, _) = CoreTests.Target();
        Set(Mod, CoreTests.Core, false);
        foreach (var wait in Click(seller)) yield return wait;
        yield return Wait.Until(() => RosterBuyoutWindow.IsOpen, "the game's window", 5f);
        Check(GamePages.Current != Name, "the page opened with the switch off");
        RosterBuyoutWindow.Close();
    }

    private static IEnumerable<Wait> Back()
    {
        var (seller, _) = CoreTests.Target();
        foreach (var wait in Open(seller)) yield return wait;
        MainWindows._instance.GoBack();
        yield return Wait.Until(() => TeamNavigationTests.Organization(seller) != null, "the club's page after Back", 5f);
        Check(!RosterBuyout.HasPending() && !RosterBuyoutWindow.IsOpen, "only looking left a bid or a window");
    }

    private static IEnumerable<Wait> Fails()
    {
        var (seller, _) = CoreTests.Target();
        var page = ModPages.All.Single(p => p.Name == Name);
        var draw = page.Draw;
        page.Draw = (_, _) => throw new InvalidOperationException("on purpose");
        try
        {
            foreach (var wait in Click(seller)) yield return wait;
            yield return Wait.Until(() => GamePages.Current != Name && RosterBuyoutWindow.IsOpen, "the game's window in place of the page", 5f);
            yield return Wait.Until(() => TeamNavigationTests.Organization(seller)?._buyoutBtn.gameObject.activeSelf == true && Ours() == null,
                "the game's button in place of ours after the error", 5f);
        }
        finally { page.Draw = draw; }
        Check(Errors.Take().Any(e => e.Contains("on purpose")), "the log doesn't say why"); // Also keeps this one from failing the test.
        Same(seller.Id, RosterBuyoutWindow._seller?.Id, "the club in the game's window");
        RosterBuyoutWindow.Close();
    }

    // A bid that is out

    /// <summary>Sent from the game's window. Its message would cover the pages.</summary>
    private static RosterBuyoutOffer Bid(DataTeam seller, IEnumerable<DataPlayer> players)
    {
        var offer = CoreTests.MustSend(seller, players);
        PopupCreator.Instance._offerSendedPopup.gameObject.SetActive(false);
        return offer;
    }

    private static IEnumerable<Wait> NotAsked()
    {
        var (seller, five) = CoreTests.Target();
        var three = five.Take(3).ToList();
        Set(Mod, CoreTests.Core, false);
        var offer = Bid(seller, three);
        Set(Mod, CoreTests.Core, true);
        foreach (var wait in Open(seller)) yield return wait;
        Check(three.All(p => Answer(p) == "Not asked"), $"the page shows an answer of someone who wasn't asked: {Answer(three[0])}");
        Check(Part("Bonuses") == null && Part("Game's own") != null, "the page doesn't say that this bid is the game's own");
        var shown = Text("After Operating budget");

        CoreTests.Confirm(CoreTests.Letter(offer));
        CoreTests.Sold(offer, three);
        Same($"${Operating:N0}", shown, "the operating budget after the deal, on the page before it");
    }

    /// <summary>What the player would ask for changes after the bid. The page and the contract stay with what was shown then.</summary>
    private static IEnumerable<Wait> KeepsLength(bool longer)
    {
        var (seller, five) = CoreTests.Target(true);
        var (player, three) = (five[0], five.Take(3).ToList());
        var soon = GlobalValues.CurrentDate.AddMonths(9).AddDays(5);
        player.JoinDate = GlobalValues.CurrentDate;
        PersonOfferTests.Character(player, 0, 1);
        if (longer) player.Contract.EndDate = soon;
        var offer = Bid(seller, three);
        if (longer) Set(Mod, "QPPersonality", false);
        else player.Contract.EndDate = soon; // Would ask for 24 months now.
        foreach (var wait in Open(seller)) yield return wait;
        Same(longer ? "Yes, with a contract of 24 months" : "Yes", Answer(player), "the answer on the page");

        CoreTests.Confirm(CoreTests.Letter(offer));
        CoreTests.Sold(offer, three);
        var end = CoreTests.Date(player.Contract.EndDate);
        if (longer) Same(CoreTests.Today.AddMonths(24), end, "the end of the contract");
        else Check(end < CoreTests.Today.AddMonths(11), "the contract got longer than the page said");
    }

    private static IEnumerable<Wait> Benched()
    {
        var (seller, five) = CoreTests.Target();
        var three = five.Take(3).ToList();
        var offer = Bid(seller, three);
        foreach (var wait in Open(seller)) yield return wait;
        seller.MainSquad.Remove(three[2].Id);
        Check(RosterBuyout.GetStarters(seller).Snapshot().All(p => p.Id != three[2].Id), "the player still starts");
        ModPages.All.Single(p => p.Name == Name).Refresh();
        yield return Shown();
        Check(three.All(p => Tick(p).isOn), "someone in the bid isn't ticked");
        Same($"${three.Sum(p => 2L * p.Salary):N0}", Text("Bonuses"), "the bonuses for all three");
        var refusal = RosterBuyout.GetRefusal(offer);
        Check(refusal != RosterBuyoutRefusal.None, "the game would still take this bid");
        var words = refusal == RosterBuyoutRefusal.IncompleteSquad ? CreatorDataEmails.Emails.RosterBuyoutWindowIncomplete : RosterBuyout.RefusalNotice(refusal, seller);
        Check(Text("Notice").Contains(words), $"the page doesn't say why the game will refuse ({refusal}): {Text("Notice")}");
    }

    private static IEnumerable<Wait> NotSent()
    {
        var (seller, five) = CoreTests.Target();
        foreach (var wait in Open(seller)) yield return wait;
        foreach (var wait in Pick(five.Take(3))) yield return wait;
        yield return Reachable(() => Send.GetComponent<RectTransform>(), "Send");
        Check(Send.interactable, "the bid can't be sent to begin with");
        var button = Send.GetComponent<RectTransform>();
        try
        {
            WithUnreadableCore(() => NativeTests.Press(button));
            yield return Wait.Until(() => Page != null && ButtonOf("Send") == null, "the page after Quality Plus stopped", 5f);
            var errors = Errors.Take();
            Check(errors.Count == 1 && errors[0].Contains("Quality Plus stopped"), $"unexpected errors: {string.Join(" | ", errors)}");
            Check(!RosterBuyout.HasPending(), "a bid went out although the players couldn't be asked");
            Check(!RosterBuyoutWindow.IsOpen, "the game's window opened after the failed click");
        }
        finally { CoreTests.Restart(); }
    }

    private static IEnumerable<Wait> LostSponsor()
    {
        var (seller, five) = CoreTests.Target();
        var buyer = GlobalValues.DataTeam;
        var (ours, theirs) = (buyer.SponsorList, seller.SponsorList);
        var sponsor = DataSponsors.List.Cast<Il2CppSystem.Collections.Generic.List<DataSponsor>>().Snapshot().First(s => s.Status == SponsorStatus.Available);
        try
        {
            buyer.SponsorList = new();
            seller.SponsorList = new();
            seller.SponsorList.Add(sponsor.Id);
            var offer = Bid(seller, five.Take(3));
            offer.FollowingSponsorIds = new();
            offer.FollowingSponsorIds.Add(sponsor.Id); // Give this sponsor a winning roll.
            bool Follows() => RosterBuyoutSponsors.StillFollowing(offer.FollowingSponsorIds.Cast<Il2CppSystem.Collections.Generic.IReadOnlyList<string>>(), seller, buyer)
                .Snapshot().Contains(sponsor.Id);
            Check(Follows(), "the game wouldn't bring the sponsor to begin with");
            foreach (var wait in Open(seller)) yield return wait;
            Same(CreatorDataEmails.Emails.RosterBuyoutWindowSponsorFollows, Text($"Sponsor {sponsor.Id}"), "before signing the sponsor ourselves");

            buyer.SponsorList.Add(sponsor.Id);
            Check(!Follows(), "the game would still bring this sponsor");
            ModPages.All.Single(p => p.Name == Name).Refresh();
            yield return Shown();
            Same(CreatorDataEmails.Emails.RosterBuyoutWindowSponsorYours, Text($"Sponsor {sponsor.Id}"), "after signing the sponsor ourselves");
        }
        finally { (buyer.SponsorList, seller.SponsorList) = (ours, theirs); }
    }

    private static IEnumerable<Wait> Offered()
    {
        const int signing = 60_000;
        var (seller, five) = CoreTests.Target();
        var three = five.Take(3).ToList();
        var talks = PlusOfferTests.Offer(Renewing(), 10_000) ?? throw new TestFailed("the game made no offer");
        TrainingPageTests.Ask(Store, "Offered", talks, NewTerms(signing, 0), null);
        var needed = three.Sum(p => 2 * p.Salary) + CoreTests.Released(three).Sum + signing;
        foreach (var missing in new[] { 1, 0 })
        {
            DataFinances.Club.OperationalBudget = needed - missing;
            foreach (var wait in Open(seller)) yield return wait;
            foreach (var wait in Pick(three)) yield return wait;
            Same(missing == 0 ? "$0" : "-$1", Text("After Operating budget"), "the operating budget with them");
            Same(missing == 0, Send.interactable, "whether the bid can be sent");
        }
        foreach (var wait in SendBid()) yield return wait;
    }
}
