using System.Collections.Generic;
using static QualityLib.TestTools.Tests;
using Saved = QualityLib.TestTools.SavedPlayersTests;

namespace QualityLib.TestTools;

internal static class ClubSavedPlayersTests
{
    internal static void Register()
    {
        Tests.BuiltIn("clubs change saved player news", PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(NewsAfterMove), fresh: true);
    }

    private static IEnumerable<Wait> NewsAfterMove()
    {
        JobsTests.Enable();
        Set(PlusTests.Mod, Saved.Option, true);
        var next = ClubMoveTests.Free();
        var players = Saved.Quiet(2, p => p.TeamId != next.Id);
        foreach (var player in players) DataSavedUsers.Toggle(player);
        players[0].Contract.EndDate = GlobalValues.CurrentDate.AddMonths(5);
        DayAdvance.HasBegun();
        Same(0, Saved.News().Count, "news when first saving the players");

        ClubMoveTests.Move(next);
        players[1].Contract.EndDate = GlobalValues.CurrentDate.AddMonths(5);
        DayAdvance.HasBegun();
        var news = Saved.News();
        Same(1, news.Count, "news after moving");
        Check(Saved.Names(news[0], players[1]) && !Saved.Names(news[0], players[0]) && news[0].Body.Contains("contract ends on"),
            $"expected only the newly expiring contract after moving: {news[0].Body}");

        Set(PlusTests.Mod, Saved.Option, false);
        players[0].Contract.EndDate = GlobalValues.CurrentDate.AddMonths(4);
        DayAdvance.HasBegun();
        Same(1, Saved.News().Count, "emails with saved player news off");
        yield break;
    }
}
