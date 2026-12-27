using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static partial class CorePageTests
{
    internal static void RegisterRepairs()
    {
        CoreTests.Test("page, a no before ticking the player", BeforeChoosing);
        CoreTests.Test("page, asking again after an error while drawing", AskAgain);
    }

    private static IEnumerable<Wait> BeforeChoosing()
    {
        var (seller, five) = CoreTests.Target();
        var star = five[0];
        SkipIf(CoreTests.Place(star) > 250, "no star at a club you can buy from");
        CoreTests.Weaken(seller);
        foreach (var wait in Open(seller)) yield return wait;
        foreach (var wait in Pick(five.Skip(1).Take(2))) yield return wait;
        RectTransform Row() => Part($"Core {star.Id}") ?? throw new TestFailed("the star is missing");
        yield return Reachable(Row, "the star's row");
        NativeTests.Hover(Row());
        var why = FormattableString.Invariant($"{star.Nick} doesn't want to join a club of our rank: {GlobalValues.DataTeam.ERS:N0} ranking points against {seller.ERS:N0}.");
        NativeTests.CheckTooltip(why);
        foreach (var wait in Pick(five.Take(3))) yield return wait;
        Check(Text("Notice").Contains(why), "the full reason isn't in the notice");
        Check(!RosterBuyout.HasPending(), "choosing the player sent a bid");

        MainWindows._instance.GoBack();
        yield return Wait.Until(() => TeamNavigationTests.Organization(seller) != null, "the club's page", 5f);
        Set(Mod, CoreTests.Core, false);
        CoreTests.MustSend(seller, five.Take(3)); // The same three can go in the game's own bid.
    }

    // Only during the drawing or the click. A star checks for team-mates lost in an earlier buyout.
    private static void WithUnreadableCore(Action action)
    {
        var cores = (System.Collections.IList)TrainingPageTests.Ask(Store, "get_Cores")!;
        var index = cores.Add(null);
        try { action(); }
        finally { cores.RemoveAt(index); }
    }

    private static IEnumerable<Wait> AskAgain()
    {
        var (seller, five) = CoreTests.Target();
        SkipIf(CoreTests.Place(five[0]) > 250, "no star to ask about ranking points");
        foreach (var wait in Open(seller)) yield return wait;
        foreach (var wait in Pick(five.Take(3))) yield return wait;
        var page = ModPages.All.Single(p => p.Name == Name);
        var draw = page.Draw;
        page.Draw = (p, panel) =>
        {
            page.Draw = draw;
            WithUnreadableCore(() => draw(p, panel));
        };
        try
        {
            page.Refresh();
            yield return Shown();
        }
        finally { page.Draw = draw; }
        var errors = Errors.Take();
        Check(errors.Count == 1 && errors[0].Contains("Could not ask the players"), $"unexpected errors: {string.Join(" | ", errors)}");
        Check(!Send.interactable && Text("Notice").Contains("could not be asked"), "the failed check didn't block the bid");
        Check(five.All(p => Answer(p) == "Not asked"), "the page kept partial answers");
        Check(!RosterBuyout.HasPending(), "a bid went out after a failed check");
        foreach (var wait in Pick(five.Take(2))) yield return wait;
        foreach (var wait in Pick(five.Take(3))) yield return wait;
        foreach (var wait in SendBid()) yield return wait;
        Same(seller.Id, RosterBuyout.Pending().SellerTeamId, "the seller after trying again");
    }
}
