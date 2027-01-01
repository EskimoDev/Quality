using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>Quality Plus's page Agreed terms: its numbers next to the career, what its buttons lead to, and the limit of five promised starts.</summary>
internal static class PlusAgreedTests
{
    private const string PageName = "eskimodev.quality.agreed", Caption = "Agreed terms", Nobody = "Nobody at your club has extra terms";

    internal static void Register()
    {
        TestCommands.Register("plusterms", "plusterms [empty]: opens the page Agreed terms with made-up terms: a warning, a bid, a low clause and an option to buy. With empty, nobody has terms. Changes the open career.", Command);
        Test("the numbers", Numbers);
        Test("a part switched off", PartOff);
        Test("a promise settled from the page", SettleIt);
        Test("a new contract from the page, and back", NewContract);
        Test("an option used from the page", () => Option(true));
        Test("an option turned down again on the page", () => Option(false));
        Test("the email of a bid", () => BidEmail(true));
        Test("the email of a bid, on the game's own Mail page", () => BidEmail(false));
        Test("nobody with terms, and the ways to the page", Empty);
        Test("a very long name", LongName);
        Test("someone at the academy", Academy);
        Test("no more than five promised starts", Limit);
        Test("a renewal keeps a promised start over the limit", () => KeepsStart(false));
        Test("a reply keeps a promised start over the limit", () => KeepsStart(true));
        Test("a new contract for someone you promised one", PromisedContract);
        Test("a warning comes before loan requests", WarningFirst);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("plus: agreed terms, " + name, Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    internal static void RegisterPlans()
    {
        Test("agreed terms without other terms", PlanAlone);
        Test("agreed terms after the player is gone", PlanWithoutPlayer);
        Test("three plans and one chosen player", ThreePlans);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("plus: payment plans, " + name, Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    private static IEnumerable<Wait> Command(string[] words)
    {
        Check(InCareer, "open a test career first");
        if (words.Length > 0 && words[0] != "empty") TestCommands.Fail("use plusterms or plusterms empty");
        ModMenu.Close();
        PlusOfferTests.On(PlusPlaceTests.Places, PlusClauseTests.Clauses, "LoanOptions", PlusOfferTests.Signing, PlusOfferTests.Title);
        var book = Read<object>(Ask(Store, "get_Data")!, "Value");
        Read<IList>(book, "Entries").Clear();
        Read<IDictionary>(book, "Offers").Clear();
        if (words.Length == 0)
        {
            // The loan first, as two days pass for its letter.
            if (AiMarketRules.CommittedSquadSize(GlobalValues.DataTeam, 1) > AiMarketRules.MaxFullSquadSize) TestCommands.Print("The squad has no room for a borrowed player, so there is no option.");
            else PlusLoanTests.Borrowed();
            var players = Players(20);
            Check(players.Length >= 4, "the main team needs four players of its own");
            for (var i = 0; i < players.Length; i++)
            {
                Add(players[i]);
                var terms = PlusPlaceTests.Promised(i is 0 or 3 ? "Rotation" : "Starter", "Rotation", 0d);
                foreach (var (name, months) in new[] { ("Signing", 2), ("Title", 1) }) Put(terms, name, players[i].Salary * months);
                AccessTools.Method(terms.GetType(), "Take").Invoke(Terms(players[i]), new[] { terms });
            }
            PlusPlaceTests.Play(12, players[1]);
            yield return Wait.Pause(0.3f); // Quality hears of the matches a frame later.

            var today = new DateTime(GlobalValues.CurrentDate.Date.Ticks);
            var monday = today.AddDays(-((int)today.DayOfWeek + 6) % 7);
            Terms(players[0])!.GetType().GetProperty("Warned")!.SetValue(Terms(players[0]), monday);
            PlusClauseTests.Clause(players[0], players[0].TransferCost * 2, 30);
            var (price, buyer) = (players[1].TransferCost, PlusClauseTests.Buyer());
            PlusClauseTests.Clause(players[1], price);
            buyer.TransferBudget = price * 2;
            PlusClauseTests.Bid(players[1], buyer, price);
            if (Bid(players[1]) == null) TestCommands.Print("The game allows no bid today, so there is none.");
            PlusClauseTests.Clause(players[2], players[2].TransferCost * 9 / 10);
        }
        foreach (var wait in Open(null)) yield return wait;
        yield return Wait.Pause(1f); // The photos load by themselves.
    }

    private static object? Bid(DataPlayer player) => Ask("PlusClauses", "BidFor", player);

    /// <summary>Gives terms that aren't in use yet a sum.</summary>
    internal static void Put(object terms, string name, int amount)
    {
        var property = terms.GetType().GetProperty(name)!;
        property.SetValue(terms, Activator.CreateInstance(property.PropertyType, amount, 0d));
    }

    // The page

    private static RectTransform? Page => Active<RectTransform>().FirstOrDefault(r => r.name == PageName);
    private static TMP_Text[] Texts() => Page?.GetComponentsInChildren<TMP_Text>() ?? throw new TestFailed("the page isn't open");
    private static bool Says(string text) => Texts().Any(t => (t.text ?? "").Contains(text));

    private static IEnumerable<Wait> Open(DataPlayer? player)
    {
        Ask("AgreedPage", "Show", new object?[] { player });
        yield return Shown();
    }

    private static Wait Shown() => Wait.Until(() => ModPages.IsShown && GamePages.Current == PageName && Page?.GetComponentsInChildren<TMP_Text>().Length > 0 && !ModPages.All.Single(p => p.Name == PageName).Stale, "the page Agreed terms", 10f);

    /// <summary>What stands beside a label in the right column, or null. That column is drawn last.</summary>
    private static string? Value(string label)
    {
        var row = Texts().LastOrDefault(t => t.text == label && t.transform.parent.name == "Row")?.transform.parent;
        return row == null ? null : row.GetComponentsInChildren<TMP_Text>().Last().text;
    }

    private static Button? Find(string caption, Component? on) =>
        on?.GetComponentsInChildren<Button>().FirstOrDefault(b => BuiltInCommands.Caption(b).Equals(caption, StringComparison.OrdinalIgnoreCase));

    /// <summary>A click as the mouse makes it. What was drawn in this frame can't be hit before the game has shown it once.</summary>
    private static IEnumerable<Wait> Click(string caption)
    {
        yield return Wait.Pause(0.2f);
        NativeTests.Press((Find(caption, Page) ?? throw new TestFailed($"there is no button {caption}")).GetComponent<RectTransform>());
    }

    private static string Date(Il2CppSystem.DateTime date) => $"{new DateTime(date.Ticks):d MMM yyyy}";

    // Payment plans

    private static DataTeam PreparePlans(int transfer, int unallocated)
    {
        Enable();
        Set(Mod, "PaymentPlans", false); // Existing plans continue.
        (DataFinances.TransferBudget, DataFinances.UnlocatedBudget, DataFinances.Club.OperationalBudget) = (transfer, unallocated, 1_000_000);
        return Experiments.Rivals().First(t => !t.IsAcademy && !t.IsDisbanded && !DataTeam.IsOwnedByUser(t));
    }

    private static void AddPlan(DataTeam seller, string id, string offer, int left, bool late = false)
    {
        var plan = MadeUpPlan(offer);
        plan["Players"]![0]!["Id"] = id;
        (plan["Seller"], plan["Left"], plan["Sales"]) = (seller.Id, left, new JsonObject());
        var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
        (plan["Started"], plan["Seen"], plan["Next"]) = (today.AddMonths(-12), today, today.AddDays(18));
        if (!late) plan["Late"] = new JsonArray();
        if (left == 0) plan["Next"] = null;
        var real = Real(plan);
        Check(Read<bool>(real, "Valid"), "invalid plan for the page");
        Plans().Add(real);
    }

    private static IEnumerable<Wait> PlanAlone()
    {
        var seller = PreparePlans(41_000, 12_000);
        var player = Players(1).Single();
        AddPlan(seller, player.Id, "only", 900_000, late: true);
        var next = GlobalValues.CurrentDate.AddDays(18);
        foreach (var wait in Open(null)) yield return wait;
        Check(!Says(Nobody) && Says("Payment plans") && Says("Needs attention"), "the plan or its warning is missing");
        Check(Says("Late payment") && Says("5% more"), "no notice of the late payment and its fee");
        Same(Date(GlobalValues.CurrentDate.AddDays(1)), Value($"Late fee for {player.Nick}"), "the day of the fee");
        Same(Date(next), Value("Payments, $75,000"), "the next payment");
        Same(seller.Name, Value("Bought from"), "the seller");
        Same(("$2,400,000", "$1,425,000", "$975,000"), (Value("Total price"), Value("Paid towards price"), Value("Still owed")), "the price, paid and owed");
        Same(("$75,000", "$22,000", "$885,000"), (Value("Late"), Value("Short by"), Value("Pay off now")), "the late payment, shortage and payoff");
        Same(Date(next.AddMonths(11)), Value("Last payment"), "the last of twelve payments");
        Check(Find("Pay off", Page) is { interactable: false }, "can pay off with too little");
        foreach (var (label, sum) in new[] { ("Transfer budget", "$41,000"), ("Unallocated", "$12,000"), ("Available", "$53,000") })
            Check(Texts().Any(t => t.text == label) && Texts().Any(t => t.text == sum), $"no box for {label} with {sum}");
        PlusPlaceTests.Days(1);
        yield return Wait.Until(() => Value("Pay off now") == "$888,750", "the fee on the page", 5f);
        Same(("$978,750", "$25,750"), (Value("Still owed"), Value("Short by")), "the debt and shortage with the fee");
        Check(!Says("5% more"), "the notice still promises a fee in the future");
    }

    private static IEnumerable<Wait> PlanWithoutPlayer()
    {
        var seller = PreparePlans(900_000, 0);
        var theirs = seller.TransferBudget;
        AddPlan(seller, "no-such-player", "gone", 900_000, late: true);
        foreach (var wait in Open(null)) yield return wait;
        Check(Says("Former player") && Says(seller.Name) && Says("$975,000") && !Says(Nobody), "the row for a former player is missing");
        Same(null, Value("Wage a month"), "a contract for a missing player");
        foreach (var wait in Click("Pay off")) yield return wait;
        Check(ModMenu.IsOpen && Visible("Pay $885,000 now") == 1 && Visible("You save $90,000") == 1, "the question doesn't show price and saving");
        ModesTests.Click("Close"); // Cancel.
        Same((1, 900_000, theirs), (Plans().Count, DataFinances.TransferBudget, seller.TransferBudget), "plans and budgets after Cancel");
        foreach (var wait in Click("Pay off")) yield return wait;
        ModesTests.Click("Pay off");
        yield return Wait.Until(() => Says(Nobody), "the empty page after paying off", 5f);
        Same((0, 15_000, theirs + 885_000), (Plans().Count, DataFinances.TransferBudget, seller.TransferBudget), "plans and budgets after confirming");
        Same(1, PlusPlaceTests.Mails($"Paid off: {seller.Name}"), "letters about the former player");
        Check(!Says("Payment plans") && Find("Pay off", Page) == null, "the old plan is still on the page");
    }

    private static IEnumerable<Wait> ThreePlans()
    {
        var seller = PreparePlans(1_000_000, 0);
        var players = Players(3);
        AddPlan(seller, players[0].Id, "first", 900_000);
        AddPlan(seller, players[1].Id, "last", 75_020);
        AddPlan(seller, players[2].Id, "late", 0, late: true);
        foreach (var wait in Open(players[1])) yield return wait;
        Same(3, Page!.GetComponentsInChildren<Button>().Count(b => b.name == "Pay off"), "buttons in the table");
        Same(Date(GlobalValues.CurrentDate.AddDays(18)), Value("Payments, $150,020"), "both payments with the remainder");
        Same(("$75,020", "$75,020"), (Value("Still owed"), Value("Pay off now")), "the chosen player alone");
        Check(!Says("Late payment") && Says("On time") && Says("Due now"), "the warning is for someone else, or a state is missing");
        foreach (var wait in Open(players[2])) yield return wait;
        Same(("Due now", "$75,000"), (Value("Last payment"), Value("Pay off now")), "a plan with only a late payment");
        Check(Says("Late payment"), "no notice after changing player");
    }

    // The numbers

    /// <summary>A player with a start promised, a clause that rests for 60 more days and a title bonus, who played 4 of 14 maps.</summary>
    private static IEnumerable<Wait> Prepare(Action<DataPlayer> use)
    {
        var player = PlusPlaceTests.WithPromise("Starter");
        PlusOfferTests.On(PlusClauseTests.Clauses);
        PlusClauseTests.Clause(player, player.TransferCost * 2, 60);
        Put(Terms(player)!, "Title", 1_234);
        PlusPlaceTests.Play(10, PlusPlaceTests.Other(player));
        PlusPlaceTests.Play(4, player);
        yield return Wait.Pause(0.3f);
        foreach (var wait in Open(player)) yield return wait;
        use(player);
    }

    private static IEnumerable<Wait> Numbers()
    {
        DataPlayer player = null!;
        foreach (var wait in Prepare(p => player = p)) yield return wait;
        Check(Says(player.Nick), "the player isn't on the page");
        Same(Date(player.Contract.EndDate), Value("Contract until"), "the end of the contract");
        Same($"${player.Contract.Salary:N0}", Value("Wage a month"), "the wage");
        Same("$1,234", Value("Title bonus, tier 1 win"), "the title bonus");
        Same($"${player.TransferCost * 2:N0}", Value("Release clause"), "the release clause");
        Same($"${player.TransferCost:N0}", Value("Market value"), "the market value");
        Same(Date(GlobalValues.CurrentDate.AddDays(60)), Value("Usable from"), "the first day of the clause");
        Same("4 of 14", Value("Maps, last 8 weeks"), "the maps played");
        Same("9 of 14", Value("Maps promised"), "the maps promised, 60% of 14");
        Same($"${PlusOfferTests.Operating:N0}", Value("Operating budget"), "the operating budget");
        Same(null, Value("Signing bonus"), "a signing bonus nobody agreed on");
        Same(null, Value("Price to buy"), "an option nobody agreed on");
        Check(!Says("Needs attention"), "something needs attention");

        // A day later the page has the new number by itself.
        DataFinances.Club.OperationalBudget = 4_321;
        PlusPlaceTests.Days(1);
        yield return Wait.Until(() => Value("Operating budget") == "$4,321", "the new operating budget on the page", 5f);
    }

    private static IEnumerable<Wait> PartOff()
    {
        DataPlayer player = null!;
        foreach (var wait in Prepare(p => player = p)) yield return wait;
        Set(Mod, PlusClauseTests.Clauses, false);
        yield return Wait.Until(() => Says("Switched off and resting: Release clauses"), "the line about the part that is off", 5f);
        Same((null, null), (Value("Usable from"), Value("Market value")), "rows of the clause that rests");
        Same("4 of 14", Value("Maps, last 8 weeks"), "the maps played, which still count");
        Set(Mod, PlusPlaceTests.Places, false);
        yield return Wait.Until(() => Says("Switched off and resting: Promised places, Release clauses"), "the line about both", 5f);
        Same(null, Value("Maps promised"), "the maps of a promise that rests");
        Same($"${player.Contract.Salary:N0}", Value("Wage a month"), "the wage");
        Set(Mod, "QPContracts", false);
        yield return Wait.Until(() => Says("QP Contracts is off"), "the words with QP Contracts off", 5f);
        Same(null, Value("Wage a month"), "rows with QP Contracts off");
    }

    // The buttons

    private static IEnumerable<Wait> SettleIt()
    {
        var player = PlusPlaceTests.WithPromise("Starter");
        PlusPlaceTests.Play(12, PlusPlaceTests.Other(player));
        yield return Wait.Pause(0.3f);
        PlusPlaceTests.ToMonday();
        Same(1, PlusPlaceTests.Mails(PlusPlaceTests.Warning), "warnings");
        DataFinances.Club.OperationalBudget = 10_000_000;
        foreach (var wait in Open(player)) yield return wait;
        Check(Says("Needs attention"), "the warning isn't among what needs attention");
        Same(Date(GlobalValues.CurrentDate.AddDays(28)), Value("Time until"), "the last day of the warning");
        var before = PlusOfferTests.Operating;
        foreach (var wait in Click("Settle it")) yield return wait;
        Check(ModMenu.IsOpen, "there was no question");
        Same(before, PlusOfferTests.Operating, "the budget before the answer");
        ModesTests.Click("Pay");
        Check(PlusOfferTests.Operating <= before - player.Salary, "less than a month's wage was paid");
        yield return Wait.Until(() => Value("Promised place") == "Rotation", "the new place on the page", 5f);
        Same(null, Value("Time until"), "the end of a warning that is over");
        var after = PlusOfferTests.Operating;
        PlusPlaceTests.Days(35);
        Check(PlusPlaceTests.Mails(PlusPlaceTests.Broken) == 0 && !player.WantsTransfer, "the settled promise was broken");
        Same(after, PlusOfferTests.Operating, "the operating budget five weeks later");
    }

    private static IEnumerable<Wait> NewContract()
    {
        PlusOfferTests.On(PlusOfferTests.Title);
        var player = PlusOfferTests.Renewing();
        PlusOfferTests.AddTitle(player, 1_000);
        foreach (var wait in Open(player)) yield return wait;
        var before = OfferWindowTests.State();
        foreach (var wait in Click("New contract")) yield return wait;
        yield return PlusOfferTests.Opened();
        Same("1,000", PlusOfferTests.Field("Term title").text, "the title bonus in use, on the page for a contract");
        MainWindows._instance.GoBack();
        yield return PlusOfferTests.Left();
        yield return Shown();
        Same(before, OfferWindowTests.State(), "offers, mail and money after only looking");
        Same("$1,000", Value("Title bonus, tier 1 win"), "the title bonus of the same player after going back");

        Check(PlusOfferTests.Offer(player, player.Salary) != null, "the game made no offer");
        foreach (var wait in Open(player)) yield return wait;
        yield return Wait.Pause(0.2f);
        Check(Find("New contract", Page) is { interactable: false }, "a new contract can be offered to someone already in talks");
    }

    private static IEnumerable<Wait> Option(bool buys)
    {
        var (player, owner, budget, _) = PlusLoanTests.Borrowed();
        foreach (var wait in Open(player)) yield return wait;
        Same("$40,000", Value("Price to buy"), "the price to buy");
        Same(Date(player.Contract.EndDate), Value("Last day"), "the last day of the option");
        foreach (var wait in Click("Buy")) yield return wait;
        Same(budget, DataFinances.TransferBudget, "the transfer budget before the last day");
        ModesTests.Click("Buy");
        yield return Wait.Until(() => Value("Your choice") == "Buy", "the choice on the page", 5f);
        if (!buys)
        {
            foreach (var wait in Click("Don't buy")) yield return wait;
            yield return Wait.Until(() => Find("Buy", Page) != null, "the button Buy again", 5f);
        }
        PlusLoanTests.LastDay(player);
        Check(PlusLoanTests.IsAt(player, buys ? GlobalValues.DataTeam : owner), buys ? "the player wasn't bought" : "the player didn't go back");
        Same(buys ? budget - 40_000 : budget, DataFinances.TransferBudget, "the transfer budget after the loan");
    }

    private static IEnumerable<Wait> BidEmail(bool isNew)
    {
        Set(Mod, "NewMailPage", isNew);
        PlusOfferTests.On(PlusClauseTests.Clauses);
        var player = Players(20).First(p => !p.WillRetire && !DataOffers.HasActiveNegotiations(p));
        player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        PlusClauseTests.Clause(player);
        var buyer = PlusClauseTests.Buyer();
        PlusClauseTests.Bid(player, buyer);
        Check(Bid(player) != null, "the bid didn't meet the clause");
        foreach (var wait in Open(player)) yield return wait;
        Check(Says(buyer.Name) && Says("met the clause"), "the page doesn't name the bid");
        Same("$60,000", Value("Bid"), "the fee");
        Same(Date(GlobalValues.CurrentDate.AddDays(7)), Value("Decision"), "the day of the decision");
        foreach (var wait in Click("Open email")) yield return wait;
        yield return Wait.Until(() => GamePages.Current == "inbox" && Active<EmailView>().Any(v => v.GetEmail()?.Content?.TryCast<TransferOfferContent>()?.ContractData?.UserId == player.Id), "the email of the bid", 10f);
    }

    // Who is on it

    private static IEnumerable<Wait> Empty()
    {
        Enable();
        Set(Mod, "SquadPage", false); // Quality's page has a button of its own instead.
        foreach (var wait in AcademyPromiseTests.OpenSquad()) yield return wait;
        yield return Wait.Until(() => SquadButton() != null, "the button on Squad", 5f);
        NativeTests.Press(SquadButton()!.GetComponent<RectTransform>());
        yield return Shown();
        Check(Says(Nobody), "the page doesn't say that nobody has terms");
        Check(!Says("Coming up") && !Says("Needs attention"), "an empty page has sections");
        MainWindows._instance.GoBack();
        yield return PageReady("squad", 0.5f);

        var player = Players(1).Single();
        Check(!InMenu(player), "the entry is there for someone without terms");
        PlusOfferTests.AddTitle(player, 1_000);
        Check(InMenu(player), "the entry isn't there for someone with terms");
        Set(Mod, "QPContracts", false);
        Check(!InMenu(player), "the entry is there with QP Contracts off");
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        foreach (var wait in AcademyPromiseTests.OpenSquad()) yield return wait;
        yield return Wait.Pause(0.5f);
        Check(SquadButton() == null, "the button is on Squad with QP Contracts off");

        static Button? SquadButton() => Active<Button>().FirstOrDefault(b => b.name == Caption);
        static bool InMenu(DataPlayer player)
        {
            try
            {
                UserContextMenuBuilder.ShowFor(player, new Vector2(Screen.width / 2f, Screen.height / 2f), Ui.Font, null);
                return UserContextMenu._rows.Snapshot().Any(r => r.Go.activeSelf && r.Label.text == Caption);
            }
            finally { UserContextMenu.Hide(); }
        }
    }

    private static IEnumerable<Wait> LongName()
    {
        PlusOfferTests.On(PlusClauseTests.Clauses, PlusOfferTests.Title);
        var players = Players(2);
        Same(2, players.Length, "players of your own");
        foreach (var player in players)
        {
            player.Nick = new string('W', 60);
            PlusOfferTests.AddTitle(player, 1_000);
        }
        PlusClauseTests.Clause(players[0], Math.Max(1, players[0].TransferCost / 2)); // Low, so that one of them has a card and the other a row.
        foreach (var wait in Open(players[0])) yield return wait;
        Canvas.ForceUpdateCanvases();
        var names = Texts().Where(t => (t.text ?? "").Contains(players[0].Nick)).ToList();
        Check(names.Count >= 2, "the name isn't in the table and on the right");
        foreach (var name in names)
        {
            Check(name.overflowMode != TextOverflowModes.Overflow || name.preferredWidth <= name.rectTransform.rect.width + 1f, $"the long name runs out of its place in {name.transform.parent.name}");
            name.ForceMeshUpdate();
            Check(name.textBounds.size.x > 20f, $"nothing of the long name is drawn in {name.transform.parent.name}");
        }
    }

    /// <summary>A promise from Talk to renew keeps someone out of the window Contracts, but not from an offer of their own.</summary>
    private static IEnumerable<Wait> PromisedContract()
    {
        PlusOfferTests.On(PlusOfferTests.Title);
        var player = PlusOfferTests.Renewing();
        ComingUpTests.Promise(player); // Moves the start of the contract, so the terms come after it.
        PlusOfferTests.AddTitle(player, 100);
        Same("Contract promise", (ContractRenewals.Read() ?? throw new TestFailed("could not read the club")).Members.Single(m => m.Id == player.Id).Blocked, "the reason in the window Contracts");
        foreach (var wait in Open(player)) yield return wait;
        foreach (var wait in Click("New contract")) yield return wait;
        yield return PlusOfferTests.Opened();
        yield return Wait.Pause(0.5f);
        PlusOfferTests.Field("Contract wage").text = $"{player.Salary}";
        PlusOfferTests.Field("Contract months").text = "24";
        PlusOfferTests.Press("Send");
        yield return PlusOfferTests.Left();
        Same(1, DataOffers.ContractOffers.Snapshot().Count(o => o.UserId == player.Id && o._isActiveNegolations), "open offers to the player");
    }

    private static IEnumerable<Wait> WarningFirst()
    {
        const string options = "LoanOptions";
        var warned = PlusPlaceTests.WithPromise("Starter");
        PlusPlaceTests.Play(12, PlusPlaceTests.Other(warned));
        yield return Wait.Pause(0.3f);
        PlusPlaceTests.ToMonday();
        Same(1, PlusPlaceTests.Mails(PlusPlaceTests.Warning), "warnings");
        PlusOfferTests.On(options);
        // Three others are enough to fill every card.
        var others = Players(20).Where(p => p.Id != warned.Id && IsAskedFor(p)).Take(3).ToList();
        SkipIf(others.Count < 3 || !IsAskedFor(warned), "the game allows too few loan bids today");

        foreach (var wait in Open(warned)) yield return wait;
        var cards = Cards();
        Same(3, cards.Count, "cards");
        var first = cards[0].GetComponentsInChildren<TMP_Text>().Select(t => t.text).ToList();
        Check(first.Contains(warned.Nick) && first.Contains("Warned"), $"the first card isn't the warning: {string.Join(" | ", first)}");
        foreach (var wait in Click("Settle it")) yield return wait;
        Check(ModMenu.IsOpen, "there was no question");
        ModMenu.Close();
        Set(Mod, options, false);
        yield return Wait.Until(() => Cards().Count == 1, "only the warning with loan options off", 5f);

        static List<RectTransform> Cards() => Page?.GetComponentsInChildren<RectTransform>().Where(r => r.name == "PlayerCard").OrderBy(r => r.position.x).ToList() ?? new();

        // A club wants to borrow the player, with an option to buy.
        static bool IsAskedFor(DataPlayer player)
        {
            foreach (var club in Experiments.Rivals().Take(40).ToList())
            {
                ContractEngine.Instance.CreateAIOfferToUserPlayer(club, player, 1_000, 24, TypeContract.LOAN, 6, GlobalValues.CurrentDate.AddDays(14), BuyerUrgency.Medium, player.Salary);
                if (Offers.Pending.FirstOrDefault(o => o.Kind == OfferKind.BidForYours && o.IsLoan && o.Offer.UserId == player.Id) is not { } bid) continue;
                Ask(Store, "Offered", bid.Offer, PlusLoanTests.WithOption(1_000, 1_000, false), null);
                return true;
            }
            return false;
        }
    }

    private static IEnumerable<Wait> Academy()
    {
        var player = AcademyPromiseTests.Prepare(1).Single();
        PlusOfferTests.On(PlusOfferTests.Title);
        PlusOfferTests.AddTitle(player, 1_000);
        foreach (var wait in AcademyPromiseTests.OpenSquad()) yield return wait;
        AcademyPromiseTests.Card(player).MovePlayerToAcademy();
        AcademyPromiseTests.Settle(player);
        foreach (var wait in Open(player)) yield return wait;
        Check(Says(", academy"), "the table doesn't say who is at the academy");
        Same("$1,000", Value("Title bonus, tier 1 win"), "the title bonus of someone at the academy");
        Check(Find("New contract", Page) != null, "there is no button for a new contract");
    }

    // The limit

    private static IEnumerable<Wait> Limit()
    {
        PlusOfferTests.On(PlusPlaceTests.Places);
        DataFinances.Club.OperationalBudget = 1_000_000;
        var player = PlusOfferTests.Renewing();
        var others = FiveStarters(player);
        Same(5, Starters(), "promised starts");

        PopupCreator.Instance.ShowOffer(player);
        yield return PlusOfferTests.Opened();
        yield return Wait.Pause(0.5f);
        var places = PlusOfferTests.Page!.GetComponentsInChildren<RectTransform>().FirstOrDefault(r => r.name == "Term place")?.GetComponentInChildren<TMP_Dropdown>() ?? throw new TestFailed("there is no choice of a place");
        places.value = 0; // Starter.
        PlusOfferTests.Field("Contract wage").text = $"{player.Salary}";
        PlusOfferTests.Field("Contract months").text = "24";
        yield return Wait.Pause(0.2f);
        Check(PlusOfferTests.Page!.GetComponentsInChildren<TMP_Text>().Any(t => t.text == "Starter isn't possible: 5 others are promised a start."), "the page doesn't say why");
        var before = OfferWindowTests.State();
        PlusOfferTests.Press("Send");
        yield return Wait.Pause(0.3f);
        Same(PlusOfferTests.PageName, GamePages.Current, "the page after a sixth promise");
        Same(before, OfferWindowTests.State(), "offers, mail and money after a sixth promise");

        // Without one of the promises, as after it was broken, there is room.
        Give(others[0], PlusOfferTests.NewTerms(0, 0));
        Same(4, Starters(), "promised starts after one was broken");
        PlusOfferTests.Press("Send");
        yield return PlusOfferTests.Left();
        var sent = DataOffers.ContractOffers.Snapshot().Single(o => o.UserId == player.Id && o._isActiveNegolations);
        Same("Starter", PlaceIn(sent), "the place in the offer");
        Same(5, Starters(), "promised starts with the open offer");

        // Someone with a booked move away no longer counts, and neither does an offer that has ended.
        var rival = Experiments.Rivals().First(t => t.Id != others[1].TeamId);
        DataOffers.ContractTransfers.Add(new ContractOffer(GlobalValues.CurrentDate.AddDays(10), 24, others[1], rival.Id, 1_000, 1_000, TypeContract.FULLTIME, 0) { _isActiveNegolations = true });
        Same(4, Starters(), "promised starts with one player leaving");
        ContractEngine.Instance.DeactivatedOffer(sent);
        Same(3, Starters(), "promised starts after the talks ended");
    }

    /// <summary>With five others promised a start, someone who has that promise already can still be offered one.</summary>
    /// <param name="isReply">The promise is in your last offer, and not in the contract.</param>
    private static IEnumerable<Wait> KeepsStart(bool isReply)
    {
        PlusOfferTests.On(PlusPlaceTests.Places);
        var start = PlusPlaceTests.Promised("Starter", "Starter", 0d);
        var reply = isReply ? PlusOfferTests.Counter(start) : null;
        var player = reply?.Person.Cast<DataPlayer>() ?? PlusOfferTests.Renewing();
        if (!isReply) Give(player, start);
        FiveStarters(player);
        var before = Starters();
        Check(Starters(player.Id) >= 5 && before > Starters(player.Id), "the limit isn't reached without the player, so this proves nothing");

        if (reply != null) reply.Email.Content.Actions.Confirm();
        else PopupCreator.Instance.ShowOffer(player);
        yield return PlusOfferTests.Opened();
        yield return Wait.Pause(0.5f);
        PlusOfferTests.Field("Contract wage").text = $"{reply?.Offer.CounterOffer ?? player.Salary}";
        PlusOfferTests.Field("Contract months").text = $"{reply?.Offer.DurationMonth ?? 24}";
        yield return Wait.Pause(0.2f);
        PlusOfferTests.Press("Send");
        yield return PlusOfferTests.Left();
        var sent = DataOffers.ContractOffers.Snapshot().Single(o => o.UserId == player.Id && o._isActiveNegolations);
        Same("Starter", PlaceIn(sent), "the place in the offer");
        Same(before, Starters(), "promised starts after the offer");
    }

    private static void Give(DataPlayer person, object terms)
    {
        Add(person);
        AccessTools.Method(terms.GetType(), "Take").Invoke(Terms(person), new[] { terms });
    }

    /// <summary>Promises five others a start. A squad can be smaller than six, so the rest are players of other clubs. Only the promises count here.</summary>
    private static List<DataPlayer> FiveStarters(DataPlayer except)
    {
        var others = Players(20).Where(p => p.Id != except.Id).Concat(Experiments.Players().Where(p => !p.Retired && p.Contract is { IsContract: true, TypeContract: TypeContract.FULLTIME }
            && !string.IsNullOrEmpty(p.TeamId) && !DataTeam.IsOwnedByUser(p.TeamId))).Take(5).ToList();
        foreach (var other in others) Give(other, PlusPlaceTests.Promised("Starter", "Starter", 0d));
        return others;
    }

    private static int Starters(string except = "") => (int)Ask(Store, "Starters", except)!;

    private static string? PlaceIn(ContractOffer sent) =>
        Read<object>(Read<object>(Ask(Store, "OpenTerms", sent) ?? throw new TestFailed("the offer has no terms"), "Promise"), "Place").ToString();
}
