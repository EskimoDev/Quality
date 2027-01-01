using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusOfferTests;
using static QualityLib.TestTools.PlusPlaceTests;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>Quality Plus: loans with an option to buy, up to where the player ends up and who paid, and the message about Quality Plus.</summary>
internal static partial class PlusLoanTests
{
    private const string Options = "LoanOptions", NotBought = "was not bought", PlusTitle = "New: Quality Plus";
    internal const int Price = 40_000, Fee = 4_000, Wage = 5_000; // The wage is what ComingUpTests.Lend gives too.

    internal static void Register()
    {
        Test("an option to buy, used on the last day", Bought);
        Test("an option to buy without an answer", NoAnswer);
        Test("an option to buy the budget can't pay", TooExpensive);
        Test("an option nobody can pay the fee for", NoFee);
        Test("another club uses its option on your player", () => TheyBuy(true));
        Test("another club can't pay for your player", TheyCannot);
        Test("a yes to the loan alone gives no option", OnlyTheLoan);
        Test("a club answers with a price to buy", TheirPrice);
        Test("a loan bid with an option, through the page", BidPage);
        Test("the option on the page for a loan contract", Page);
        Tests.BuiltIn("welcome: Quality Plus, once", Mod, PlusOnce, fresh: true);
    }

    private static void Test(string name, Func<IEnumerable<Wait>> run) =>
        Tests.BuiltIn("plus: " + name, Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);

    /// <summary>Terms with an option, as the page and the letters make them.</summary>
    internal static object WithOption(int price, int asked, bool agreed)
    {
        var type = AccessTools.TypeByName("Quality.PlusContracts+LoanOption") ?? throw new TestFailed("Quality has no loan options");
        var terms = NewTerms(0, 0);
        terms.GetType().GetProperty("Option")!.SetValue(terms, Activator.CreateInstance(type, price, price / 10, asked, agreed, false));
        return terms;
    }

    /// <summary>A loan that starts today, after both clubs and the player agreed.</summary>
    internal static void Lend(DataPlayer player, DataTeam from, DataTeam to, int price, bool agreed = true)
    {
        var offer = new ContractOffer(GlobalValues.CurrentDate, 6, player, to.Id, Wage, 0, TypeContract.LOAN, 6) { TeamOutput = from.Id };
        DataOffers.ContractTransfers.Add(offer);
        Ask(Store, "Offered", offer, WithOption(price, price, agreed), null);
        Ask(Store, "Agreed", offer);
        ContractEngine.CreateNewContractPlayer(offer);
        DataOffers.ContractTransfers.Remove(offer);
        Check(ContractEngine.IsOnLoan(player) && player.TeamId == to.Id, "the loan didn't start");
    }

    private static DataPlayer Guest() => Experiments.Players().First(p => !p.Retired && !p.WillRetire && !ContractEngine.IsOnLoan(p) && !DataTeam.IsOwnedByUser(p.TeamId)
        && DataTeams.Get(p.TeamId) is { IsAcademy: false, IsDisbanded: false });

    /// <summary>A guest with an option, 20 days before the loan ends, when the letter is there.</summary>
    internal static (DataPlayer Player, DataTeam Owner, int Budget, int Theirs) Borrowed()
    {
        On(Options);
        SkipIf(AiMarketRules.CommittedSquadSize(GlobalValues.DataTeam, 1) > AiMarketRules.MaxFullSquadSize, "the squad has no room for a guest");
        DataFinances.TransferBudget = 100_000;
        var player = Guest();
        var owner = DataTeams.Get(player.TeamId);
        var theirs = owner.TransferBudget;
        Lend(player, owner, GlobalValues.DataTeam, Price);
        player.Contract.EndDate = GlobalValues.CurrentDate.AddDays(20);
        Days(1);
        Same(100_000 - Fee, DataFinances.TransferBudget, "the transfer budget after the fee for the option");
        Same(theirs + Fee, owner.TransferBudget, "the owner's budget after the fee");
        Same(1, Letters(player), "letters about the option");
        Days(1);
        Same((100_000 - Fee, 1), (DataFinances.TransferBudget, Letters(player)), "the budget and the letters a day later");
        return (player, owner, 100_000 - Fee, theirs + Fee);
    }

    private static int Letters(DataPlayer player) => Mails($"Do you want to buy {player.Nick}?");
    internal static void Buy(DataPlayer player) => Ask("PlusLoans", "Choose", player, true);

    /// <summary>What the game does with a loan that has run out.</summary>
    internal static void LastDay(DataPlayer player)
    {
        GlobalValues.CurrentDate = player.Contract.EndDate;
        ContractEngine.Instance.EndContract(player, false, DepartureReason.ContractExpired);
        DayAdvance.HasBegun();
    }

    internal static bool IsAt(DataPlayer player, DataTeam team) => player.TeamId == team.Id && !ContractEngine.IsOnLoan(player)
        && player.Contract is { IsContract: true, TypeContract: TypeContract.FULLTIME }
        && DataTeams.List.Cast<Il2CppSystem.Collections.Generic.List<DataTeam>>().Snapshot().Count(t => t.GetAllPlayers().Snapshot().Any(p => p.Id == player.Id)) == 1;

    private static IEnumerable<Wait> Bought()
    {
        var (player, owner, budget, theirs) = Borrowed();
        Buy(player);
        LastDay(player);
        Check(IsAt(player, GlobalValues.DataTeam), "the player isn't in your squad alone, with a normal contract");
        Same((int)Math.Round(Wage * 1.15), player.Contract.Salary, "the wage after buying");
        Same(GlobalValues.CurrentDate.AddMonths(24).Date.Ticks, player.Contract.EndDate.Date.Ticks, "the end of the new contract");
        Same((budget - Price, theirs + Price), (DataFinances.TransferBudget, owner.TransferBudget), "both transfer budgets after buying");
        Same(0, Mails(NotBought), "letters about a failed purchase");
        SaveNow();
        var id = player.Id;
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        Days(2);
        Check(IsAt(DataPlayers.Get(id), GlobalValues.DataTeam), "the player left after loading");
        Same(budget - Price, DataFinances.TransferBudget, "the transfer budget two days later");
    }

    private static IEnumerable<Wait> NoAnswer()
    {
        var (player, owner, budget, theirs) = Borrowed();
        LastDay(player);
        Check(IsAt(player, owner), "the player didn't go back");
        Same((budget, theirs), (DataFinances.TransferBudget, owner.TransferBudget), "both transfer budgets without an answer");
        yield break;
    }

    private static IEnumerable<Wait> TooExpensive()
    {
        var (player, owner, _, theirs) = Borrowed();
        Buy(player);
        DataFinances.TransferBudget = Price - 1;
        LastDay(player);
        Check(IsAt(player, owner), "the player didn't go back");
        Same((Price - 1, theirs), (DataFinances.TransferBudget, owner.TransferBudget), "both transfer budgets");
        Same(1, Mails(NotBought), "letters that say why");
        // The player can also end up without a club, so the letter mustn't say they go back.
        Check(DataEmails.Emails.Snapshot().Any(e => e.Subject?.Contains(NotBought) == true && e.BodyBeforeContent?.Contains("so the loan ends as usual") == true), "the letter promises more than the end of the loan");
        yield break;
    }

    private static IEnumerable<Wait> NoFee()
    {
        On(Options);
        DataFinances.TransferBudget = Fee - 1;
        var player = Guest();
        var owner = DataTeams.Get(player.TeamId);
        Lend(player, owner, GlobalValues.DataTeam, Price);
        Days(1);
        Same(Fee - 1, DataFinances.TransferBudget, "the transfer budget");
        Same(1, Mails("No option to buy"), "letters that say so");
        Check(ContractEngine.IsOnLoan(player), "the loan ended with the option");
        DataFinances.TransferBudget = 100_000;
        LastDay(player);
        Check(IsAt(player, owner), "the player didn't go back");
        Same(100_000, DataFinances.TransferBudget, "the transfer budget after the loan");
        yield break;
    }

    /// <summary>One of your players at a club, for a little less than their value under a full contract. On a loan's last day TransferCost is far lower.</summary>
    internal static (DataPlayer Player, DataTeam Borrower, int Price) LentOut()
    {
        On(Options);
        var borrower = Experiments.Rivals().First(t => !t.IsAcademy && !t.IsDisbanded && t.GetAllPlayers().Count <= 8);
        var player = Players(20).Where(p => !p.WillRetire).MinBy(p => p.TransferCost)!;
        var price = player.GetTransferCost(borrower, true, true) / 100 * 95;
        SkipIf(price < 10, "nobody in the squad is worth anything");
        borrower.TransferBudget = price * 2;
        DataFinances.TransferBudget = 0;
        Lend(player, GlobalValues.DataTeam, borrower, price);
        Days(1);
        Same((price / 10, price * 2 - price / 10), (DataFinances.TransferBudget, borrower.TransferBudget), "both transfer budgets after the fee");
        player.Contract.EndDate = GlobalValues.CurrentDate.AddDays(1);
        return (player, borrower, price);
    }

    private static IEnumerable<Wait> TheyBuy(bool isOn)
    {
        var (player, borrower, price) = LentOut();
        Set(Mod, Options, isOn);
        LastDay(player);
        Check(IsAt(player, borrower), "the borrower didn't buy the player");
        Same((price / 10 + price, price - price / 10), (DataFinances.TransferBudget, borrower.TransferBudget), "both transfer budgets after the sale");
        Days(2);
        Same(price / 10 + price, DataFinances.TransferBudget, "the transfer budget two days later");
        yield break;
    }

    private static IEnumerable<Wait> TheyCannot()
    {
        var (player, borrower, price) = LentOut();
        borrower.TransferBudget = price - 1;
        LastDay(player);
        Check(IsAt(player, GlobalValues.DataTeam), "the player didn't come home");
        Same((price / 10, price - 1), (DataFinances.TransferBudget, borrower.TransferBudget), "both transfer budgets");
        Same(1, Mails(NotBought), "letters that say why");
        yield break;
    }

    private static IEnumerable<Wait> OnlyTheLoan()
    {
        On(Options);
        DataFinances.TransferBudget = 0;
        var borrower = Experiments.Rivals().First(t => !t.IsAcademy && t.GetAllPlayers().Count <= 8);
        borrower.TransferBudget = 10_000_000;
        var player = Players(20).First(p => !p.WillRetire);
        Lend(player, GlobalValues.DataTeam, borrower, 1_000, agreed: false);
        Days(1);
        LastDay(player);
        Check(IsAt(player, GlobalValues.DataTeam), "the borrower bought a player without an option");
        Same((0, 10_000_000), (DataFinances.TransferBudget, borrower.TransferBudget), "both transfer budgets");
        yield break;
    }

    /// <summary>Players a club would lend, who aren't among its two best.</summary>
    internal static IEnumerable<DataPlayer> Targets() => OfferWindowTests.Targets().Where(p => !p.WillRetire && p.Contract.EndDate.Ticks > GlobalValues.CurrentDate.AddYears(1).Ticks
        && DataTeams.Get(p.TeamId) is { IsAcademy: false } team && team.GetAllPlayers().Snapshot().Count(o => o.Rating > p.Rating) >= 2);

    /// <summary>The club agrees to this bid, or null if the game still says no.</summary>
    private static PendingOffer? Agree(ContractOffer bid)
    {
        Func<ContractOffer, bool> yes = _ => true;
        Negotiations.AlwaysAccepted += yes;
        try { ContractEngine.Instance.CreateSigningTransferEmail(bid); }
        finally { Negotiations.AlwaysAccepted -= yes; }
        return Offers.Pending.FirstOrDefault(o => o.Kind == OfferKind.BidAgreed && o.Offer.Id == bid.Id);
    }

    /// <summary>A loan bid of yours that the club agrees to.</summary>
    internal static PendingOffer AgreedLoan(int price)
    {
        foreach (var player in Targets().Take(20))
        {
            ContractEngine.Instance.CreateTransferOffer(player, TypeContract.LOAN, 6, 1_000, GlobalValues.CurrentDate.AddDays(20), false);
            if (Experiments.Newest(DataOffers.TransferOffers) is not { } bid || bid.UserId != player.Id) continue;
            if (price > 0) Ask(Store, "Offered", bid, WithOption(price, 0, false), null);
            if (Agree(bid) is { } agreed) return agreed;
        }
        throw new TestFailed("no club agreed to a loan");
    }

    private static IEnumerable<Wait> BidPage()
    {
        var player = Targets().First();
        DataFinances.TransferBudget = 1_000_000;
        foreach (var wait in DealPageTests.ShowLoan(player)) yield return wait;
        Check(DealPageTests.Part("Offer option") == null, "the page offers an option with Quality Plus off");
        MainWindows._instance.GoBack();
        yield return Wait.Pause(0.5f);

        On(Options);
        foreach (var wait in DealPageTests.ShowLoan(player)) yield return wait;
        var choice = DealPageTests.Part("Offer option")?.GetComponentInChildren<TMP_Dropdown>() ?? throw new TestFailed("there is no choice of an option");
        Same(0, choice.value, "an option nobody asked for");
        choice.value = 1;
        yield return Wait.Until(() => DealPageTests.Part("Offer option price") != null, "the field for the price to buy", 5f);
        yield return Wait.Pause(0.5f);
        var price = (int)(player.TransferCost * 1.4);
        var field = DealPageTests.Part("Offer option price")!.GetComponent<TMP_InputField>();
        field.text = $"{price}";
        field.onEndEdit.Invoke(field.text);
        DealPageTests.Part("Offer fee")!.GetComponent<TMP_InputField>().text = "1000";
        yield return Wait.Pause(0.3f);
        foreach (var wait in DealPageTests.Send()) yield return wait;
        var bid = DataOffers.TransferOffers.Snapshot().Single(o => o.UserId == player.Id && o._isActiveNegolations);
        var answer = Agree(bid);
        SkipIf(answer == null, "the club didn't agree to the loan");
        Check(answer!.Email.BodyBeforeContent?.Contains($"option to buy for ${price:N0}") == true, "the club didn't agree to the price typed on the page");
    }

    private static IEnumerable<Wait> TheirPrice()
    {
        const string words = "For an option to buy they want";
        DataFinances.TransferBudget = 1_000_000;
        Check(AgreedLoan(0).Email.BodyBeforeContent?.Contains("option to buy") != true, "a club talks about an option with Quality Plus off");
        On(Options);
        Check(AgreedLoan(1).Email.BodyBeforeContent?.Contains(words) == true, "the club didn't name a price");
        Check(AgreedLoan(int.MaxValue / 10).Email.BodyBeforeContent?.Contains("They agree to an option") == true, "the club turned down more than it wants");
        yield break;
    }

    private static IEnumerable<Wait> Page()
    {
        On(Options);
        DataFinances.TransferBudget = 1_000_000;
        var bid = AgreedLoan(1);
        var player = bid.Person.Cast<DataPlayer>();
        DataFinances.TransferBudget = bid.Price; // Enough for the loan alone.
        bid.Email.Content.Actions.Confirm();
        yield return Opened();
        yield return Wait.Pause(0.5f);
        var choice = PlusOfferTests.Page!.GetComponentsInChildren<RectTransform>().FirstOrDefault(r => r.name == "Term option")?.GetComponentInChildren<TMP_Dropdown>() ?? throw new TestFailed("there is no choice of an option");
        Same(0, choice.value, "an option you haven't agreed to");
        Field("Contract wage").text = $"{player.Salary * 2}";
        choice.value = 1;
        yield return Wait.Pause(0.1f);
        PlusOfferTests.Press("Send");
        yield return Wait.Pause(0.3f);
        Check(GamePages.Current == PlusOfferTests.PageName && !Sent(), "an offer went out that the budget can't pay");
        DataFinances.TransferBudget = 10_000_000;
        PlusOfferTests.Press("Send");
        yield return Left();
        Check(Sent(), "the offer didn't go out");

        bool Sent() => DataOffers.ContractOffers.Snapshot().Any(o => o.UserId == player.Id && o._isActiveNegolations);
    }

    private static IEnumerable<Wait> PlusOnce()
    {
        Set(Mod, WelcomeTests.PlusSeen, false);
        foreach (var wait in Fresh(null)) yield return wait;
        yield return Wait.Until(() => MenuWindow.Current?.Page.Title == PlusTitle, "the message about Quality Plus", 10f);
        ModesTests.Click("Close"); // The last button of a window always has this name, whatever it says.
        Check(!ModMenu.IsOpen, "the message stayed open");
        foreach (var wait in Fresh(null)) yield return wait;
        yield return Wait.Pause(1.6f);
        Check(!ModMenu.IsOpen, "the message came twice");
        ModMenu.Close();
    }
}
