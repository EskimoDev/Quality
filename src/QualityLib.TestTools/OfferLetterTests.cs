using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class OfferLetterTests
{
    internal static void Register()
    {
        BuiltIn("clubs plans: ask for cash in the letter", PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(() => Cash(false)), fresh: true);
        BuiltIn("clubs plans: switch off with the letter open", PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(() => Cash(true)), fresh: true);
    }

    private static RectTransform? ButtonNamed(string name) =>
        Active<Button>().FirstOrDefault(b => b.name == name)?.GetComponent<RectTransform>();

    // A page can have all its fields before the game lets a click through.
    internal static Wait Clickable(string name) => Wait.Until(() => ButtonNamed(name) is { } button
        && NativeTests.Hit(NativeTests.Middle(button, .5f)) is { } hit && hit.transform.IsChildOf(button), $"a click on {name}", 5f);

    private static IEnumerable<Wait> Cash(bool off)
    {
        var bid = ClubPlanTests.OpenLetter();
        var price = bid.Price;
        yield return Clickable("Accept plan");
        yield return Clickable("Decline plan");
        yield return Clickable("Ask for cash");
        if (off) Set(PlusTests.Mod, "ClubPaymentPlans", false);
        else NativeTests.Press(ButtonNamed("Ask for cash")!);
        yield return Wait.Until(() => ButtonNamed("Accept plan") == null && ButtonNamed("Decline plan") == null
            && ButtonNamed("Ask for cash") == null, "the plan to close", 5f);
        var cash = Offers.Pending.Single(o => o.Offer.Id == bid.Offer.Id);
        Same((OfferKind.BidForYours, price), (cash.Kind, cash.Price), "the bid still waiting in the game");
        Check(!cash.Email.BodyBeforeContent.Contains("in parts"), "the letter still offers a plan");
    }
}
