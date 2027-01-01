using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class JobsButtonTests
{
    internal static void Register() =>
        Tests.BuiltIn("clubs jobs answer without scrolling", PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(Answer), fresh: true);

    private static IEnumerable<Wait> Answer()
    {
        var team = JobsTests.OfferClubs().First();
        foreach (var wait in TestCommands.Run("clubjobs offer " + team.Id)) yield return wait;
        foreach (var name in new[] { "Accept job", "Decline job", "View job club" })
            yield return InView(name);

        var view = Active<EmailView>().Single(v => v._email != null && EmailCards.NeedsAnswer(v._email));
        var letter = view._email;
        Set(PlusTests.Mod, "SwitchClubs", false);
        yield return Wait.Until(() => view._bodyBeforeContent.gameObject.activeInHierarchy, "the plain letter", 3f);
        Check(!EmailCards.NeedsAnswer(letter) && !Active<Button>().Any(b => b.name == "Decline job"), "can still answer with Switch clubs off");

        Set(PlusTests.Mod, "SwitchClubs", true);
        yield return InView("Decline job");
        NativeTests.Press(Active<Button>().Single(b => b.name == "Decline job").GetComponent<RectTransform>());
        yield return Wait.Until(() => !EmailCards.NeedsAnswer(letter) && view._bodyBeforeContent.gameObject.activeInHierarchy,
            "the letter after declining", 3f);
    }

    private static Wait InView(string name) => Wait.Until(() =>
    {
        var button = Active<Button>().SingleOrDefault(b => b.name == name);
        if (button == null || !CanClick(button)) return false;
        var part = button.GetComponent<RectTransform>();
        foreach (var scroll in part.GetComponentsInParent<ScrollRect>())
        {
            var pane = scroll.viewport ?? scroll.GetComponent<RectTransform>();
            float Y(float y) => pane.InverseTransformPoint(part.TransformPoint(new Vector3(0f, y, 0f))).y;
            if (!TopPlayerEmailTests.Inside(part, pane) || Y(part.rect.yMin) < pane.rect.yMin - 1f || Y(part.rect.yMax) > pane.rect.yMax + 1f)
                return false;
        }
        return true;
    }, name + " fully in view without scrolling", 3f);
}
