using System.Collections.Generic;
using System.Linq;
using static QualityLib.TestTools.PlayerCareerTests;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static partial class SponsorsPageTests
{
    internal static void RegisterRefusal() => Test("refused example and switch off", RefusedExample);

    private static IEnumerable<Wait> RefusedExample()
    {
        foreach (var wait in Command(new[] { "refused", "example" })) yield return wait;
        Check(Texts(Details).Any(t => t.Contains("points short")), "the example doesn't show a points shortfall");
        foreach (var wait in Press(InDetails("Tabs").GetChild(Mine))) yield return wait;
        Check(Chooser._shirtController.gameObject.activeSelf, "no shirt on My sponsors");
        Set(PlusTests.Mod, "QPFinances", false);
        yield return Wait.Pause(Calm);
        Check(ShowsGames() && Seen(Chooser.infoGo.transform) && !Chooser._shirtController.gameObject.activeSelf,
            "the game's selection didn't return without the shirt");
    }
}
