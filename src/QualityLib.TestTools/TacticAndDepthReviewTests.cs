using System;
using System.Collections.Generic;
using System.Linq;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Cases found when the tactics page and the In depth tab were reviewed.</summary>
internal static class TacticAndDepthReviewTests
{
    private const string Mod = "eskimodev.quality";

    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    internal static void Register()
    {
        Tests.BuiltIn("tactic results: a new round shows when the game's list is full", Mod, () => TacticResultTests.WithRounds(Full));
        Tests.BuiltIn("player in depth: read back to a month that has begun", Mod, ReadBack);
    }

    /// <summary>The game drops the oldest round for each new one, so the list keeps its length. No match finishes here, as after a practice match.</summary>
    private static IEnumerable<Wait> Full(TacticsUsageStats stats)
    {
        const int most = 30000; // The game keeps no more.
        var tactic = StrategyPersistance.GetStrategyManager().GetAllTactics().Snapshot().First(t => !string.IsNullOrEmpty(t.name));
        TacticResultTests.AddMatch(TacticResultTests.Recent, Today, (MapType.Inferno, true));
        for (var i = 0; i < most; i++) stats.records.Add(Round("quality-test-tactics-elsewhere"));

        foreach (var wait in TacticResultTests.Open()) yield return wait;
        Same("", TacticResultTests.Rows(), "tactics on the page before the round");

        stats.Add(Round(TacticResultTests.Recent));
        Same(most, stats.records.Count, "rounds in the game's list");
        foreach (var wait in TacticResultTests.Open()) yield return wait;
        foreach (var wait in TacticResultTests.Press("Tab Attack")) yield return wait;
        Check(TacticResultTests.Rows().StartsWith($"{tactic.name} | Inferno | 1 |"), $"the page doesn't show the new round: {TacticResultTests.Rows()}");

        TacticUsageRecord Round(string match) => new()
        {
            tacticId = tactic.id, matchId = match, map = "inferno", side = TeamSide.Attack, opponentBuyType = BuyType.FullBuy, won = true,
        };
    }

    private static IEnumerable<Wait> ReadBack()
    {
        const int matches = 300;
        var names = Enumerable.Range(0, matches).Select(i => $"many-{i}").ToArray();
        var player = PlayerInDepthTests.Newcomer();
        try
        {
            foreach (var name in names) PlayerInDepthTests.AddMatch(name, Today, player, MapType.Inferno, new PlayerInDepthTests.Round[] { new(Side.T, RoundType.FullBuy, true) });
            InDepth.Forget();
            var read = InDepth.Of(wholeCareer: true).TryGetValue(player.Id, out var depth) ? depth.All.Maps : 0;
            SkipIf(read == matches, "this computer read the whole month in one go");
            Check(InDepth.ReadBackTo <= Today, $"it says it has read back to {InDepth.ReadBackTo:MMMM yyyy}, which hasn't begun");
        }
        finally
        {
            PlayerInDepthTests.RemoveMatches(names);
        }
        yield break;
    }
}
