using System;
using System.Linq;
using static QualityLib.TestTools.Situation;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>What the game's tooltip on Continue and skip says when something waits because a budget is too small.</summary>
internal static class ContinueTooltipTests
{
    private const string Mod = "eskimodev.quality";
    private const string Flights = "Business-class flights left to you: not enough in Operating";

    internal static void Register()
    {
        // For a look by hand: a club that can't pay, and the tooltip that stays up for a screenshot.
        TestCommands.Register("operating", "operating <amount>: sets the operating budget.", a => DataFinances.OperationalBudget = int.Parse(a[0]));
        TestCommands.Register("continuetip", "Shows the tooltip of Continue, as the mouse on it would.", _ =>
            BuiltInCommands.Active<ToolTip.TooltipHower>().First(h => h.TextGetter?.TryCast<ToolTip.ContinueBtnGetter>() != null).OnPointerEnter(null!));

        Test("flights without money", NoMoney);
        Test("nothing to say with enough money", EnoughMoney);
        Test("pay raise without wages", Raise);
        Test("agreed contract without transfer money", Contract);

        static void Test(string name, Action run) =>
            Tests.BuiltIn($"continue tooltip: {name}", Mod, () => { run(); return Enumerable.Empty<Wait>(); }, fresh: true);
    }

    /// <summary>Puts the mouse on the button and reads what the game's own tooltip box then says.</summary>
    private static string Hover<T>() where T : ToolTip.TextGetter
    {
        var button = BuiltInCommands.Active<ToolTip.TooltipHower>().FirstOrDefault(h => h.TextGetter?.TryCast<T>() != null)
            ?? throw new TestFailed($"no button on screen has a {typeof(T).Name}");
        var box = TooltipController.Instance;
        box.tooltipText.text = "";
        button.OnPointerEnter(null!);
        var text = box.tooltipText.text;
        button.OnPointerExit(null!);
        return text;
    }

    private static string Continue() => Hover<ToolTip.ContinueBtnGetter>();
    private static string Skip() => Hover<ToolTip.ContLoopBtnGetter>();

    private static void NoMoney()
    {
        DataFinances.OperationalBudget = -1;
        BuiltInCommands.Chat(DialogSubject.business_class_tickets, StaffRole.EventManager);
        Set(Mod, "BusinessClassFlights", "AskMe");
        var (usual, skip) = (Continue(), Skip());
        Check(!ContinueIsUsable && usual.Length > 0, "Continue wasn't greyed out with a tooltip on Ask me");
        Check(!usual.Contains("left to you") && !skip.Contains("left to you"), $"a line on Ask me: {usual} / {skip}");

        Set(Mod, "BusinessClassFlights", "Accept");
        Check(!ContinueIsUsable, "Continue could be pressed without money for the flights");
        Same($"{usual}\n\n{Flights}", Continue(), "the tooltip on Continue");
        Same($"{skip}\n\n{Flights}", Skip(), "the tooltip on skip");
        Check(DayIsHeld() && OpenChats == 1, "the flights were answered without money");

        // The player's own condition isn't met, so money is not what stops it.
        Set(Mod, "BusinessClassFlightsIf", "Operating budget");
        Set(Mod, "BusinessClassFlightsAmount", "900M");
        Same(usual, Continue(), "the tooltip with a condition that isn't met");
    }

    private static void EnoughMoney()
    {
        DataFinances.OperationalBudget = 10_000_000;
        // Something else keeps Continue greyed out, so that there is a tooltip to look at.
        TalkEventEngine.Instance.CreateDialogBySubject(DialogSubject.bench_sitting, BuiltInCommands.Player(), "");
        BuiltInCommands.Chat(DialogSubject.business_class_tickets, StaffRole.EventManager);
        Set(Mod, "BusinessClassFlights", "AskMe");
        var usual = Continue();

        Set(Mod, "BusinessClassFlights", "Accept");
        Check(!ContinueIsUsable, "Continue could be pressed with a chat on Ask me");
        Same(usual, Continue(), "the tooltip with money for the flights");

        DataFinances.OperationalBudget = -1;
        Same($"{usual}\n\n{Flights}", Continue(), "the tooltip once the money is gone");

        DataFinances.OperationalBudget = 10_000_000;
        Set(Mod, "BenchedPlayers", "Decline");
        Check(ContinueIsUsable, "Continue was greyed out with money and every chat answered");
        Check(!Continue().Contains("left to you"), "a line on a usable Continue");
    }

    private static void Raise()
    {
        var player = GlobalValues.DataTeam.GetAllPlayers().Snapshot().First(p => !ContractEngine.IsOnLoan(p));
        var payroll = UserEventEngine.GetFirstTeamPayroll(GlobalValues.DataTeam).Snapshot().Sum(m => m.Contract.Salary);
        DataFinances.WageBudget = payroll + 499;
        TalkEventEngine.Instance.CreateDialogBySubject(DialogSubject.wage_demand, player, (player.Contract.Salary + 500).ToString());
        Set(Mod, "WageDemands", "AskMe");
        var usual = Continue();

        Set(Mod, "WageDemands", "Accept");
        Check(!ContinueIsUsable, "Continue could be pressed with a raise a dollar short");
        Same($"{usual}\n\nPay raise for {LinkFormatter.DisplayName(player)} left to you: not enough in Wages", Continue(), "the tooltip with a raise a dollar short");

        DataFinances.WageBudget++;
        DayAdvance.Refresh();
        Check(ContinueIsUsable, "Continue stayed greyed out with wages for the raise");
        Check(!Continue().Contains("left to you"), "a line with wages for the raise");
    }

    private static void Contract()
    {
        var player = Experiments.Players().First(p => MarketBook.MayAcquire(p) == MarketVerdict.Allowed && MarketBook.MayManagerSignForeigner(p) == MarketVerdict.Allowed);
        DataFinances.WageBudget = 10_000_000;
        DataFinances.TransferBudget = 4999;
        var offer = new ContractOffer(GlobalValues.CurrentDate.AddDays(3), 24, player, GlobalValues.TeamId, 20_000, 5000, TypeContract.FULLTIME, 0) { Points = 5 };
        DataOffers.ContractOffers.Add(offer);
        var author = EmailAuthorFactory.CreateBoardOfDirectorsAuthor(GlobalValues.DataTeam);
        DataEmails.Add(new DataEmail(author, true, new ContractOfferContent(offer)) { IsActive = true, Subject = "Agreed terms" });
        Set(Mod, "AgreedTerms", "AskMe");
        var usual = Continue();

        Set(Mod, "AgreedTerms", "Confirm");
        Check(!ContinueIsUsable, "Continue could be pressed with a fee a dollar short");
        Same($"{usual}\n\n{LinkFormatter.DisplayName(player)}'s contract left to you: not enough in Transfers", Continue(), "the tooltip with a fee a dollar short");

        DataFinances.TransferBudget++;
        DayAdvance.Refresh();
        Check(ContinueIsUsable, "Continue stayed greyed out with money for the fee");
        Check(!Continue().Contains("left to you"), "a line with money for the fee");
    }
}
