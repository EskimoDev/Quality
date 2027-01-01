using System.Collections.Generic;
using System.Linq;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

internal static class JobsChoiceTests
{
    internal static void Register() =>
        Tests.BuiltIn("clubs page resign on match day", PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(MatchDay), fresh: true);

    private static IEnumerable<Wait> MatchDay()
    {
        Situation.Clear();
        var old = GlobalValues.TeamId;
        Ask("Jobs", "Resign");
        yield return Wait.Pause(0.1f);
        Same(old, GlobalValues.TeamId, "club with Switch clubs off");
        Check(!Active<Button>().Any(b => b.name == "Choose job"), "choice with Switch clubs off");

        JobsRoundTests.StartWithQuietChoice();
        Ask("Jobs", "Resign");
        yield return JobsPageTests.Ready();
        var next = JobsPageTests.QuietChoice();
        foreach (var wait in JobsTests.AfterFixture(next, JobsPageTests.ClickChoice(next))) yield return wait;
        Check(!Situation.DayIsHeld(), "Continue still held after the move");
    }
}
