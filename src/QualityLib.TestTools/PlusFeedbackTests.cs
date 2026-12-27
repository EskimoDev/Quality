using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Quality's button for a roster buyout, on another club's page and Squad page.</summary>
internal static partial class CorePageTests
{
    internal static void RegisterButton()
    {
        CoreTests.Test("page, the button on a club's page and Squad", Buttons);
        CoreTests.Test("page, the button while a bid is out, from Squad", ButtonsWithBid);
    }

    private static Button? Theirs(DataTeam club) => TeamNavigationTests.Organization(club)?._buyoutBtn;

    private static IEnumerable<Wait> Home()
    {
        ModMenu.Close();
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
    }

    private static IEnumerable<Wait> Squad(DataTeam club)
    {
        foreach (var wait in Home()) yield return wait;
        GamePages.OpenTeam(club);
        yield return Wait.Until(() => GamePages.Current == "squad" && MainWindows._instance._currentWindow.TryCast<SquadWindow>()?._team?.Id == club.Id, $"the Squad of {club.Name}", 10f);
        yield return Wait.Pause(0.5f);
    }

    private static IEnumerable<Wait> ClubPage(DataTeam club)
    {
        foreach (var wait in Home()) yield return wait;
        foreach (var wait in TeamNavigationTests.OpenOrganization(club)) yield return wait;
        yield return Wait.Pause(0.5f);
    }

    private static IEnumerable<Wait> Buttons()
    {
        var (seller, _) = CoreTests.Target();
        foreach (var wait in ClubPage(seller)) yield return wait;
        Check(Ours() != null, "no button on the club's page");
        Check(Theirs(seller)?.gameObject.activeSelf == false, "the game's button is there as well");

        // Off and on again, with the page open.
        Set(Mod, CoreTests.Core, false);
        yield return Wait.Until(() => Ours() == null && Theirs(seller)!.gameObject.activeSelf, "the game's button alone with the option off", 5f);
        Set(Mod, CoreTests.Core, true);
        yield return Wait.Until(() => Ours() != null && !Theirs(seller)!.gameObject.activeSelf, "our button alone with the option on again", 5f);

        foreach (var wait in Squad(seller)) yield return wait;
        Check(Ours() != null, "no button on the club's Squad page");
        Set(Mod, CoreTests.Core, false);
        yield return Wait.Until(() => Ours() == null, "no button on Squad with the option off", 5f);
        foreach (var wait in ClubPage(seller)) yield return wait;
        Check(Ours() == null && Theirs(seller)!.gameObject.activeSelf, "the club's page isn't the game's own with the option off");
        Set(Mod, CoreTests.Core, true);

        var own = GlobalValues.DataTeam;
        foreach (var wait in ClubPage(own)) yield return wait;
        Check(Ours() == null && !Theirs(own)!.gameObject.activeSelf, "a buyout button on your own club's page");
        foreach (var wait in Squad(own)) yield return wait;
        Check(Ours() == null, "a buyout button on your own Squad page");

        foreach (var wait in Squad(seller)) yield return wait;
        Ours()!.onClick.Invoke();
        yield return Shown();
        Same(seller.Id, ModPages.All.Single(p => p.Name == Name).Team?.Id, "the club the page is about");
        Check(!RosterBuyoutWindow.IsOpen, "the game's window is open as well");
    }

    private static IEnumerable<Wait> ButtonsWithBid()
    {
        var (seller, five) = CoreTests.Target();
        var (other, _) = CoreTests.Target(except: seller.Id);
        foreach (var wait in Squad(seller)) yield return wait;
        (Ours() ?? throw new TestFailed("no button on the club's Squad page")).onClick.Invoke();
        yield return Shown();
        foreach (var wait in Pick(five.Take(3))) yield return wait;
        foreach (var wait in SendBid()) yield return wait;

        // Another club says why, and nothing opens.
        foreach (var wait in ClubPage(other)) yield return wait;
        Check(Theirs(other)!.gameObject.activeSelf == false, "the game's button is there as well");
        (Ours() ?? throw new TestFailed("no button while a bid for another club is out")).onClick.Invoke();
        yield return Wait.Pause(0.3f);
        Check(GamePages.Current != Name && !RosterBuyoutWindow.IsOpen, "something opened while a bid for another club is out");
        Check(PlusTests.Visible(seller.Name) > 0, "no message says which club the bid is for");

        // The page's Withdraw has to work when it was opened from Squad.
        foreach (var wait in Squad(seller)) yield return wait;
        (Ours() ?? throw new TestFailed("no button on Squad while the bid for this club is out")).onClick.Invoke();
        yield return Shown();
        yield return Wait.Pause(0.2f);
        NativeTests.Press(Part("Withdraw") ?? throw new TestFailed("there is no button to withdraw"));
        var question = PopupCreator.Instance._popupYesNo;
        yield return Wait.Until(() => question.gameObject.activeInHierarchy, "the game's question", 5f);
        question.ClickButtonYes();
        yield return Wait.Until(() => !RosterBuyout.HasPending(), "the end of the bid", 5f);
    }
}

/// <summary>What the first players of Quality Plus asked to be changed.</summary>
internal static class PlusFeedbackTests
{
    // The switches in the order of the pages of Quality Plus.
    private static readonly string[] Keys = { "QualityPlus", "QPContracts", "QPPersonality" };
    private static readonly string[] Orders = { "012", "021", "102", "120", "201", "210" };

    internal static void Register()
    {
        CorePageTests.RegisterButton();
        Test("switches warn once, in every order", Switches);
        Test("Reset page and the mode Off warn only about what stops", ResetAndOff);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("plus feedback: " + name, Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    private static MenuPage SwitchPage(int at) => ModMenu.Pages.Single(p => p.ModId == Plus).SubPages[at];
    private static bool IsOn(int at) => ConfigOf(Mod).Single(s => s.Key.Key == Keys[at]).Value.BoxedValue is true;

    private static IEnumerable<Wait> Switches()
    {
        foreach (var on in new[] { true, false })
        foreach (var order in Orders)
        {
            ModMenu.Close();
            foreach (var key in Keys) Set(Mod, key, !on);
            foreach (var at in order.Select(c => c - '0'))
            {
                var (contracts, person) = (IsOn(0) && IsOn(1), IsOn(0) && IsOn(2));
                bool After(int one) => one == at ? on : IsOn(one);
                var (startsContracts, startsPerson) = (contracts != (After(0) && After(1)), person != (After(0) && After(2)));
                var what = $"{Keys[at]} {(on ? "on" : "off")} in the order {order}";

                SwitchPage(at).Rows.OfType<ToggleRow>().First().Set(on);
                yield return Wait.Pause(0.1f);
                Same(startsContracts || startsPerson, ModMenu.IsOpen, $"whether {what} asks");
                Same(startsContracts && on ? 1 : 0, Visible("From today, new contracts"), $"the notes that contracts start, {what}");
                Same(startsContracts && !on ? 1 : 0, Visible("with terms will rest"), $"the notes that contracts rest, {what}");
                Same(startsPerson && on ? 1 : 0, Visible("QP Personality keeps the same characters"), $"the notes that characters start, {what}");
                Same(startsPerson && !on ? 1 : 0, Visible("QP Personality will rest"), $"the notes that characters rest, {what}");
                if (ModMenu.IsOpen)
                {
                    Same(!on, IsOn(at), $"{what} before the answer");
                    ModesTests.Click(on ? "Switch on" : "Switch off");
                }
                Same(on, IsOn(at), what);
                ModMenu.Close();
                yield return Wait.Pause(0.1f);
            }
        }
    }

    private static IEnumerable<Wait> ResetAndOff()
    {
        // QP Contracts alone rests already, so Reset has nothing to warn about.
        Set(Mod, Keys[1], true);
        ModMenu.Open(SwitchPage(1));
        ModesTests.Click("Reset");
        Check(!IsOn(1) && Visible("with terms will rest") == 0, "Reset page asked, or left the switch on, although Quality Plus is off");
        ModMenu.Close();
        yield return Wait.Pause(0.1f);

        // Quality Plus without a part changes nothing either.
        var modes = ModMenu.Page(Mod, "Quality").SubPage("Modes");
        Set(Mod, Keys[0], true);
        ModMenu.Open(modes);
        ModesTests.Click("Off");
        ModesTests.Click("Apply");
        Check(!IsOn(0) && MenuWindow.Current?.Page == modes, "the mode Off asked although no part stops");
        ModMenu.Close();
        yield return Wait.Pause(0.1f);

        // With both parts on, one window says both.
        foreach (var key in Keys) Set(Mod, key, true);
        ModMenu.Open(modes);
        ModesTests.Click("Off");
        ModesTests.Click("Apply");
        yield return Wait.Pause(0.1f);
        Check(IsOn(0), "the mode Off didn't wait for the answer");
        Same(1, Visible("with terms will rest"), "notes about the contracts");
        Same(1, Visible("QP Personality will rest"), "notes about the characters");
        ModesTests.Click("Switch off");
        Check(!IsOn(0) && IsOn(1) && IsOn(2), "the mode Off didn't switch off Quality Plus alone");
        ModMenu.Close();
    }
}
