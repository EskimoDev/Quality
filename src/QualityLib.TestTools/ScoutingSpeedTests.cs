using System.Collections.Generic;
using System.Linq;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Scouting has to show exactly the same prices with and without its speed-up, whatever happened since it was last open.</summary>
internal static class ScoutingSpeedTests
{
    private const string Mod = "eskimodev.quality", Option = "FasterScouting";

    internal static void Register() => Tests.Register("speed: Scouting shows the same prices", Mod, SamePrices, fresh: true);

    private static IEnumerable<Wait> SamePrices()
    {
        SkipIf(GameCheck.PartsOff.Contains("faster Scouting"), "another mod changes the same thing");
        var club = GlobalValues.DataTeam;
        var seen = new List<string>();
        foreach (var wait in Compare("at the start", seen)) yield return wait;

        var newcomer = Experiments.Players().OrderByDescending(p => p.Rating).First();
        ContractEngine.CreateNewContractPlayer(new ContractOffer(GlobalValues.CurrentDate, 24, newcomer, club.Id, 9000, 0, TypeContract.FULLTIME, 0));
        Same(club.Id, newcomer.TeamId, "the new player's team");
        foreach (var wait in Compare("after a signing", seen)) yield return wait;
        Check(seen[0] != seen[1], "the signing changed no price, so this proves nothing");

        foreach (var wait in ComingUpTests.NextDay()) yield return wait;
        foreach (var wait in Compare("a day later", seen)) yield return wait;

        // The line-up only decides who comes first of two who are equally good, so make two equally good.
        var (first, second) = (club.GetMainSquadPlayers()[0], club.GetMainSquadPlayers()[1]);
        second.Attributes = first.Attributes;
        (second.MainRole, second.SecondaryRole, second.IsIGL) = (first.MainRole, first.SecondaryRole, first.IsIGL);
        foreach (var wait in Compare("with two equal players", seen)) yield return wait;
        var rank = SellingTeamWillingnessCalculator.GetPlayerRankOnTeam(first, club);
        (club.MainSquad[0], club.MainSquad[1]) = (second.Id, first.Id);
        Check(rank != SellingTeamWillingnessCalculator.GetPlayerRankOnTeam(first, club), "the line-up didn't change the rank, so this proves nothing");
        foreach (var wait in Compare("after a change in the line-up", seen)) yield return wait;

        // Once more while everything remembered is worked out again.
        try
        {
            (Speed.Checking, Speed.Remembered, Speed.Different) = (true, 0, 0);
            foreach (var wait in Open(true)) yield return wait;
            Check(Speed.Remembered > 0, "nothing was checked");
            Same(0, Speed.Different, "wrong answers");
        }
        finally { Speed.Checking = false; }
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> Compare(string when, List<string> seen)
    {
        var (prices, rows) = (new Dictionary<string, (int Listed, int Asked)>(), "");
        foreach (var on in new[] { false, true })
        {
            var kept = ScoutingPrices.Kept;
            foreach (var wait in Open(on)) yield return wait;
            Check(on == ScoutingPrices.Kept > kept, on ? "the shortcut was never used" : "the shortcut was used while off");
            var (now, shown) = (Prices(), Rows());
            if (!on)
            {
                (prices, rows) = (now, shown);
                continue;
            }
            Same(prices.Count, now.Count, $"players with a price {when}");
            foreach (var (id, price) in prices) Same(price, now.GetValueOrDefault(id), $"the price on the list and in a deal {when} for {id}");
            Same(rows, shown, $"the rows {when}");
        }
        Check(prices.Count > 100, $"only {prices.Count} players have a price");
        seen.Add(string.Join(" ", prices.OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value}")));
    }

    private static IEnumerable<Wait> Open(bool on)
    {
        Set(Mod, "ScoutingPage", false); // The rows are read from the game's own page.
        Set(Mod, Option, on);
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        GamePages.Open("scouting");
        yield return PageReady("scouting", 0.5f);
        Same("scouting", GamePages.Current, "the open page");
    }

    /// <summary>What the page worked out for its list, and what the club would ask in a deal. The game's uncached function has to agree with the list.</summary>
    private static Dictionary<string, (int Listed, int Asked)> Prices()
    {
        var listed = Active<PlayerScouting>()[0]._priceCache;
        var prices = new Dictionary<string, (int, int)>();
        foreach (var player in DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot())
        {
            if (!listed.ContainsKey(player.Id)) continue;
            Same(PlayerScouting.GetDisplayPrice(player), listed[player.Id], $"the listed price of {player.Id}");
            var team = string.IsNullOrEmpty(player.TeamId) ? null : DataTeams.Get(player.TeamId);
            prices[player.Id] = (listed[player.Id], team == null ? 0 : SellingTeamWillingnessCalculator.GetMinAskingPrice(player, team));
        }
        return prices;
    }

    private static string Rows() => string.Join("\n", Active<ScoutingRow>().Select(r => $"{r._nick.text} {r._transferValue.text}").OrderBy(r => r));
}
