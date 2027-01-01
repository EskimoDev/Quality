using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlayerCareerTests;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Clicks through Transfers and checks the game's offers, saved players and transfer list.</summary>
internal static class TransfersPageTests
{
    private const string Mod = "eskimodev.quality", Option = "Transfers:TransfersPage";
    private const string Usage = "transferspage [my|world|list] [finished] [pick <nick>] or transferspage tab <1-3> or transferspage example";

    internal static void Register()
    {
        TestCommands.Register("transferspage", Usage + ". Example adds offers, deals and listings for pictures. Don't save afterwards.", Command);
        Test("the game's page with the option off and in the tutorial", Original);
        Test("a bid in the mail and a bid still with the other club", Offers);
        Test("finished deals and value order", Finished);
        Test("world, the scout, two picks and Save", World);
        Test("asking prices, removing a listing and past deals", Listings);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn($"transfers page: {name}", Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    private static TransfersWindow Window => MainWindows._instance._transfers.Cast<TransfersWindow>();
    private static Transform? Page => Window.transform.Find("QualityPart");
    private static RectTransform[] Parts() => Page == null ? Array.Empty<RectTransform>() : Page.GetComponentsInChildren<RectTransform>();
    private static RectTransform? Find(string name) => Parts().FirstOrDefault(r => r.name == name);
    private static RectTransform[] Deals() => Parts().Where(r => r.name.StartsWith("Deal ")).ToArray();
    private static string Row(ContractOffer offer) => $"Deal {offer.Id}";
    private static string Listing(DataPlayer player) => $"Deal End {player.Id}";

    private static IEnumerable<Wait> Press(string name)
    {
        var button = Find(name)?.GetComponentInChildren<Button>(true) ?? throw new TestFailed($"no button {name} on Transfers");
        button.onClick.Invoke();
        yield return Wait.Pause(0.4f);
    }

    private static IEnumerable<Wait> Visit()
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        GamePages.Open("transfers");
        yield return PageReady("transfers", 0.5f);
    }

    private static IEnumerable<Wait> Open(string tab = "My transfers", bool finished = false)
    {
        foreach (var wait in Visit()) yield return wait;
        yield return Wait.Until(() => Find($"Tab {tab}") != null, "Quality's Transfers page", 10f);
        // Switching clears the previous search and picks, even on a second command for the same tab.
        foreach (var wait in Press("Tab My transfers")) yield return wait;
        if (tab == "My transfers")
        {
            Page!.GetComponentInChildren<TMP_InputField>().text = "";
            foreach (var wait in Press(finished ? "Tab Open offers" : "Tab Finished deals")) yield return wait;
            foreach (var wait in Press(finished ? "Tab Finished deals" : "Tab Open offers")) yield return wait;
        }
        else
            foreach (var wait in Press($"Tab {tab}")) yield return wait;
        yield return Ready();
    }

    private static Wait Ready() => Wait.Until(() => Find("Title Player") != null && !Texts(Page).Contains("Reading transfers..."), "the transfers table", 60f);

    private static void InOrder(params string[] names) =>
        Same(string.Join(", ", names), string.Join(", ", Deals().Select(r => r.name)), "the rows from the top down");

    private static ContractOffer Move(DataPlayer player, string from, string to, int days, int fee, bool loan = false)
    {
        var offer = new ContractOffer(GlobalValues.CurrentDate.AddDays(days), 24, player, to, 9000, fee,
            loan ? TypeContract.LOAN : TypeContract.FULLTIME, loan ? 6 : 0) { TeamOutput = from, _isActiveNegolations = days > 0 };
        DataOffers.ContractTransfers.Add(offer);
        return offer;
    }

    private static ContractOffer Bid(DataPlayer player)
    {
        var bid = PlusTests.Offer(player, GlobalValues.TeamId, 10);
        bid.TransferPrice = 180_000;
        bid.CheckDate = GlobalValues.CurrentDate.AddDays(2);
        bid._isActiveNegolations = true;
        DataOffers.TransferOffers.Add(bid);
        return bid;
    }

    private static IEnumerable<DataTeam> Rivals() => DataTeams.ERSTable().Snapshot()
        .Where(t => !DataTeam.IsOwnedByUser(t.Id) && t.GetMainSquadPlayers().Count >= 5);

    private static IEnumerable<Wait> Original()
    {
        var deal = Move(PlusTests.Players(1).Single(), Rivals().First().Id, GlobalValues.TeamId, -1, 75_000);
        foreach (var wait in Open()) yield return wait;
        Check(Window._offers.Contains(deal), "the game didn't fill its own table behind Quality's");
        Check(!GamePartsTests.IsSeen(Window._recordsCounter), "the game's second counter is showing");
        Set(Mod, Option, false);
        yield return Wait.Pause(0.5f);
        CheckOriginal();
        foreach (var wait in Visit()) yield return wait;
        CheckOriginal();
        Set(Mod, Option, true);
        yield return Ready();
        try
        {
            GlobalValues.IsTutorial = true;
            GameParts.Refresh();
            yield return Wait.Pause(0.5f);
            CheckOriginal();
        }
        finally
        {
            GlobalValues.IsTutorial = false;
            GameParts.Refresh();
        }

        void CheckOriginal()
        {
            Check(Page == null && Window._recordsCounter.gameObject.activeInHierarchy && GamePartsTests.IsSeen(Window._recordsCounter),
                "the game's Transfers page didn't come back");
            Check(Window._offers.Contains(deal), "the game's table lost the deal");
        }
    }

    private static IEnumerable<Wait> Offers()
    {
        Set(Mod, "OfferPage", true);
        var incoming = OfferWindowTests.Incoming();
        var sent = Bid(Rivals().First().GetMainSquadPlayers().Snapshot()[0]);
        foreach (var wait in Open()) yield return wait;
        Check(Find(Row(sent)) != null && !Window._offers.Contains(sent), "the bid still with the club should only show on Quality's page");
        foreach (var wait in Press(Row(incoming.Offer))) yield return wait;
        yield return DealPageTests.Opened();
        Same(incoming.Offer.Id, OfferWindowTests.Popup._offer?.Id, "the offer in the game's form");
        Check(incoming.Email.IsActive, "opening the bid answered it");
    }

    private static IEnumerable<Wait> Finished()
    {
        DataOffers.ContractTransfers.Clear();
        var player = PlusTests.Players(1).Single();
        var club = Rivals().First().Id;
        var cheap = Row(Move(player, club, GlobalValues.TeamId, -2, 50_000));
        var dear = Row(Move(player, GlobalValues.TeamId, club, -6, 500_000));
        var free = Row(Move(player, "", GlobalValues.TeamId, -9, 0));
        Move(player, GlobalValues.TeamId, GlobalValues.TeamId, -1, 0);
        foreach (var wait in Open(finished: true)) yield return wait;
        InOrder(cheap, dear, free);
        foreach (var wait in Press("Title Date")) yield return wait;
        InOrder(cheap, dear, free);
        foreach (var wait in Press("Title Date")) yield return wait;
        InOrder(free, dear, cheap);
        foreach (var wait in Press("Title Amount")) yield return wait;
        InOrder(dear, cheap, free);
        // Both fees are for the same player, so the dearer deal is also further above today's value.
        yield return Wait.Until(() => Find("Title Value")?.GetComponent<Button>() != null, "VS VALUE to finish reading", 30f);
        foreach (var wait in Press("Title Value")) yield return wait;
        InOrder(dear, cheap, free);
        foreach (var wait in Press("Title Value")) yield return wait;
        InOrder(cheap, dear, free);
    }

    private static IEnumerable<Wait> World()
    {
        DataOffers.ContractTransfers.Clear();
        if (DataStaffs.GetMyStaffByRole(StaffRole.Scout) is { } scout) scout.Attributes.SetValue(AttributeType.Playerability, 0, false, false);
        var club = Rivals().First();
        var players = club.GetMainSquadPlayers().Snapshot();
        var player = players[0];
        var past = Row(Move(player, GlobalValues.TeamId, club.Id, -1, 80_000));
        Move(player, GlobalValues.TeamId, club.Id, -2, 100_000);
        var bought = Row(Move(PlusTests.Players(1).Single(), club.Id, GlobalValues.TeamId, -29, 120_000));
        Move(players[1], GlobalValues.TeamId, club.Id, -30, 300_000);
        var future = Row(Move(players[2], club.Id, GlobalValues.TeamId, 5, 40_000));
        foreach (var wait in Open("World transfers")) yield return wait;
        InOrder(future, past, bought);
        foreach (var wait in Press("Title Fee")) yield return wait;
        InOrder(future, bought, past);
        foreach (var wait in Press("Title Fee")) yield return wait;
        InOrder(future, past, bought);
        yield return Wait.Until(() => Find("Title Value")?.GetComponent<Button>() != null, "world values", 30f);
        Check(Texts(Find(past)).Contains("?"), "the scout gave a value for a player beyond their ability");
        foreach (var wait in Press("Title Value")) yield return wait;
        InOrder(future, bought, past);
        foreach (var wait in Press("Title Value")) yield return wait;
        InOrder(future, bought, past);
        foreach (var wait in Press(past)) yield return wait;
        Check(Find("Make an offer") != null, "there is no way to bid for a player of another club");
        foreach (var wait in Press("Save")) yield return wait;
        Check(DataSavedUsers.IsSaved(player), "the picked player isn't on the game's saved list");
        foreach (var wait in Press("Unsave")) yield return wait;
        Check(!DataSavedUsers.IsSaved(player), "the game kept the player saved");
        foreach (var wait in Press(bought)) yield return wait;
        Check(Texts(Page).Contains("Compare transfers", StringComparer.OrdinalIgnoreCase), "the second pick didn't open the comparison");
        foreach (var wait in Press("Tab Contracts")) yield return wait;
        Check(Texts(Find(past)).Contains("?"), "the scout showed the other club's wage");
        // Agreed on the same day, after the list was read.
        var later = Row(Move(players[3], club.Id, GlobalValues.TeamId, 3, 55_000));
        foreach (var wait in Open("World transfers")) yield return wait;
        yield return Wait.Until(() => Find(later) != null, "the deal agreed after the first look", 10f);
        yield return Wait.Until(() => Texts(Page).Contains("$95,000"), "both agreed fees under Already promised", 5f);
        foreach (var wait in Search($"{player.Nick} 80000")) yield return wait;
        InOrder(past);
        Check(Texts(Deals().Single()).Contains(LinkFormatter.DisplayName(player)), "the search returned the wrong player");
    }

    private static void List(DataPlayer player, int price)
    {
        Check(MarketBook.List(player), $"the game wouldn't list {player.Nick}");
        DataOffers.SetPricelistAskingPrice(player.Id, price);
    }

    private static IEnumerable<Wait> Listings()
    {
        var players = PlusTests.Players(2);
        var (first, second) = (players[0], players[1]);
        List(first, 75_000);
        List(second, 300_000);
        var past = Row(Move(first, Rivals().First().Id, GlobalValues.TeamId, -20, 45_000));
        foreach (var wait in Open("Transfer list")) yield return wait;
        foreach (var wait in Press("Title Price")) yield return wait;
        Same(Listing(second), Deals().First().name, "highest asking price first");
        foreach (var wait in Press("Title Price")) yield return wait;
        Same(Listing(first), Deals().First().name, "lowest asking price first");
        foreach (var wait in Press(Listing(second))) yield return wait;
        foreach (var wait in Press("Change price")) yield return wait;
        var popup = OfferWindowTests.Popup;
        Check(popup.gameObject.activeInHierarchy && popup._isListingMode && popup._user?.Id == second.Id, "the listing form didn't open for the second player");
        popup._feeTxt.text = "250000";
        popup._feeTxt.onEndEdit.Invoke("250000");
        popup.CompleteListing();
        Same(250_000, TransferListMemberRow.GetDisplayPrice(second), "the new price in the game's table");
        yield return Wait.Until(() => Texts(Find(Listing(second))).Contains($"${250_000:N0}"), "the new price on Transfers", 5f);
        var question = PopupCreator.Instance._popupYesNo;
        foreach (var wait in Press("Remove")) yield return wait;
        Check(question.gameObject.activeInHierarchy && DataOffers.IsInPriceList(second), "Remove didn't wait for an answer");
        question.Close();
        yield return Wait.Pause(0.5f);
        Check(DataOffers.IsInPriceList(second), "cancelling removed the listing");
        foreach (var wait in Press("Remove")) yield return wait;
        Check(question.gameObject.activeInHierarchy, "the second question didn't open");
        question.ClickButtonYes();
        Check(!DataOffers.IsInPriceList(second) && DataOffers.IsInPriceList(first), "the wrong listings remain in the game");
        yield return Wait.Until(() => Find(Listing(first)) != null && Texts(Page).Contains("1 player on your list"), "the remaining listing", 5f);
        TMP_Text? Link() => Page!.GetComponentsInChildren<TMP_Text>().SingleOrDefault(t => t.text == "All past deals");
        yield return Wait.Until(() => Link() != null, "the link to all past deals", 10f); // It comes once all offers are read.
        (Link()!.GetComponent<Button>() ?? Link()!.GetComponentInParent<Button>()).onClick.Invoke();
        yield return Wait.Until(() => Find("Title Date") != null && Find(past) != null, "the purchase in Finished deals", 5f);
    }

    private static IEnumerable<Wait> Search(string words)
    {
        Page!.GetComponentInChildren<TMP_InputField>().text = words;
        yield return Wait.Pause(0.4f);
        yield return Ready();
    }

    private static IEnumerable<Wait> Command(string[] words)
    {
        if (words.Length == 1 && words[0] == "example")
        {
            Example();
            yield break;
        }
        // By place, so it works in every language.
        if (words.Length == 2 && words[0] == "tab" && int.TryParse(words[1], out var place) && place is >= 1 and <= 3)
        {
            foreach (var wait in Visit()) yield return wait;
            var tabs = Parts().Where(r => r.name.StartsWith("Tab ")).ToArray();
            if (tabs.Length < place) throw new TestFailed("no tabs on Transfers");
            foreach (var wait in Press(tabs[place - 1].name)) yield return wait;
            yield break;
        }
        var tab = "My transfers";
        var finished = false;
        string? nick = null;
        for (var i = 0; i < words.Length; i++)
            switch (words[i])
            {
                case "my": tab = "My transfers"; break;
                case "world": tab = "World transfers"; break;
                case "list": tab = "Transfer list"; break;
                case "finished": finished = true; break;
                case "pick" when i + 1 < words.Length: nick = words[++i]; break;
                default: throw new TestFailed(Usage);
            }
        if (finished && tab != "My transfers") throw new TestFailed(Usage);
        foreach (var wait in Open(tab, finished)) yield return wait;
        if (nick == null) yield break;
        // Keep the rest of the table in the picture if the player is already on this page.
        RectTransform? Match() => Deals().FirstOrDefault(r => Texts(r).Contains(nick, StringComparer.OrdinalIgnoreCase));
        if (Match() == null)
            foreach (var wait in Search(nick)) yield return wait;
        var row = Match() ?? throw new TestFailed($"no row for {nick} on {tab}");
        foreach (var wait in Press(row.name)) yield return wait;
    }

    private static void Example()
    {
        var incoming = OfferWindowTests.Incoming();
        var ours = PlusTests.Players(8).Where(p => p.Id != incoming.Person.Id).ToArray();
        var rivals = Rivals().Take(8).ToArray();
        Check(ours.Length >= 3 && rivals.Length >= 8, "the example needs four contracted players and eight other clubs");
        var them = rivals.Select(t => t.GetMainSquadPlayers().Snapshot()[0]).ToArray();
        Bid(them[0]);
        Move(them[1], rivals[1].Id, GlobalValues.TeamId, 5, 220_000);
        Move(ours[0], GlobalValues.TeamId, rivals[2].Id, 12, 0, loan: true);
        for (var i = 0; i < Math.Min(6, ours.Length); i++)
            Move(ours[i], rivals[i].Id, GlobalValues.TeamId, -4 - i * 6, 50_000 + i * 65_000);
        for (var i = 2; i < them.Length; i++)
            Move(them[i], i < 5 ? GlobalValues.TeamId : rivals[i - 1].Id, rivals[i].Id, -2 - i * 2, i == 6 ? 0 : i * 85_000, loan: i == 7);
        List(ours[1], 175_000);
        List(ours[2], 320_000);
        DataOffers.SetPricelistLastSuitorDate(ours[2].Id, GlobalValues.CurrentDate.AddDays(-2));
        TestCommands.Print($"bid for {incoming.Person.Nick}, bid sent for {them[0].Nick}, bought {string.Join(" ", ours.Take(6).Select(p => p.Nick))}, sold {string.Join(" ", them.Skip(2).Take(3).Select(p => p.Nick))}, listed {ours[1].Nick} {ours[2].Nick}");
    }
}
