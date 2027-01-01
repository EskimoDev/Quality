using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class PlanLetterTests
{
    internal static void Register() => BuiltIn("clubs plans: the whole price and the cash buttons", PlusTests.Mod,
        () => LoanContractDateTests.WithCleanCareer(Letter), fresh: true);

    private static IEnumerable<Wait> Letter()
    {
        var bid = ClubPlanTests.OpenLetter();
        var cash = bid.Price;
        yield return OfferLetterTests.Clickable("Ask for cash");
        var view = Active<EmailView>().Single(v => v.GetEmail()?.Pointer == bid.Email.Pointer);
        Check(!view._confirmBtn.gameObject.activeInHierarchy && !view._cancelBtn.gameObject.activeInHierarchy, "cash buttons beside the plan");

        // Read the amounts in the letter, including the last payment if it differs.
        var words = view.GetComponentsInChildren<TMP_Text>().Select(t => t.text).ToList();
        var sums = words.Where(s => s.StartsWith("$")).Select(s => int.Parse(s[1..], NumberStyles.Number, Translations.Culture)).ToList();
        var months = words.Contains("OVER 1 YEAR") ? 12 : 24;
        var last = words.Contains("Last payment");
        var times = last ? months - 1 : months;
        Same(last ? 4 : 3, sums.Count, "amounts in the plan");
        Check(words.Contains($"a month, {times} times"), "wrong number of monthly payments");
        Same(sums[0], sums[1] + times * sums[2] + (last ? sums[3] : 0), "the whole price in the letter");

        Set(PlusTests.Mod, "ClubPaymentPlans", false);
        yield return Wait.Until(() => view._confirmBtn.isActiveAndEnabled && view._cancelBtn.isActiveAndEnabled, "the cash buttons", 5f);
        var confirm = view._confirmBtn.GetComponent<RectTransform>();
        yield return Wait.Until(() => NativeTests.Hit(NativeTests.Middle(confirm, .5f)) is { } hit && hit.transform.IsChildOf(confirm), "a click on the cash button", 5f);
        NativeTests.Press(confirm);
        yield return DealPageTests.Opened();
        Same(cash, OfferWindow.Current!.Offer!.Price, "the cash bid opened by Edit with plans off");
    }
}
