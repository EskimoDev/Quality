using System;
using System.Collections.Generic;
using System.Linq;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>The search for mods. Each test compares the answer with what the game says about every player.</summary>
internal static class PlayerSearchTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Now("find players: at each scout level", EachLevel);
        Now("find players: without a scout", NoScout);
        Now("find players: a free agent", FreeAgent);
        Now("find players: the own club", OwnClub);
        Now("find players: limits and order", Limits);
        Now("find players: answers are kept for the day", KeptForTheDay);

        static void Now(string name, Action run) => Tests.BuiltIn(name, Mod, () =>
        {
            var scout = DataStaffs.GetMyStaffByRole(StaffRole.Scout);
            try { run(); }
            finally { if (scout != null) scout.Role = StaffRole.Scout; } // Later tests in the same career need one.
            return Enumerable.Empty<Wait>();
        }, fresh: true);
    }

    private static readonly PlayerQuestion Everyone = new(), AnyPriceAndWage = new() { PriceFrom = 0, WageFrom = 0 };

    private static List<DataPlayer> Active() =>
        DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot().Where(p => !p.Retired).ToList();

    private static DataStaff Scout()
    {
        var scout = DataStaffs.GetMyStaffByRole(StaffRole.Scout);
        SkipIf(scout == null, "the club has no scout");
        return scout!;
    }

    private static string Ids(IEnumerable<DataPlayer> players) => string.Join(",", players.Select(p => p.Id).OrderBy(id => id, StringComparer.Ordinal));

    private static string Ids(PlayersFound found) => Ids(found.Players.Select(p => p.Player));

    /// <summary>Checks an answer about everyone, and one that needs the price and the wage. Returns how many players are hidden.</summary>
    private static int Compare(int level)
    {
        var everyone = Active();
        // Worked out by hand, so a mistake in what the search asks the game shows up.
        var hidden = everyone.Where(p => !string.IsNullOrEmpty(p.TeamId) && !DataTeam.IsOwnedByUser(p.TeamId) && (int)p.Rating > level).Select(p => p.Id).ToHashSet();

        var all = PlayerSearch.Find(Everyone);
        Same(Ids(everyone), Ids(all), $"the players at scout level {level}");
        Same(0, all.LeftOut, $"players left out at scout level {level} without a limit on money");
        foreach (var player in all.Players)
        {
            Same(hidden.Contains(player.Player.Id), player.IsHidden, $"hidden at scout level {level}, for a player rated {player.Rating:0.0}");
            Check(player.IsHidden == (player.Wage == null), $"the wage of a player rated {player.Rating:0.0} is wrong at scout level {level}: {player.Wage}");
            if (player.IsHidden) Check(player.Price == null, $"the answer gives away a price at scout level {level}");
        }

        var priced = PlayerSearch.Find(AnyPriceAndWage);
        Same(Ids(everyone.Where(p => !hidden.Contains(p.Id))), Ids(priced), $"the players with a price at scout level {level}");
        Same(hidden.Count, priced.LeftOut, $"players left out at scout level {level}");
        return hidden.Count;
    }

    private static void EachLevel()
    {
        var scout = Scout();
        var seen = new Dictionary<int, int>();
        for (var skill = 0; skill <= 20; skill++)
        {
            scout.Attributes.SetValue(AttributeType.Playerability, skill, false, false);
            var level = ScoutingRow.GetScoutAbilityLevel(); // Mood and health count too, so it can be lower.
            if (!seen.ContainsKey(level)) seen[level] = Compare(level);
        }
        Check(seen.Count > 1, "the scout's level didn't change");
        Check(seen[seen.Keys.Min()] > seen[seen.Keys.Max()], "a better scout doesn't see more players");

        scout.Attributes.SetValue(AttributeType.Playerability, 0, false, false);
        Check(PlayerSearch.Find(Everyone).Players.Any(p => p.IsHidden), "nobody is hidden from the worst scout");
        Set(Mod, "Cheats:Enabled", true);
        Set(Mod, "FullyScouted", true);
        Check(!PlayerSearch.Find(Everyone).Players.Any(p => p.IsHidden), "someone is still hidden with every player scouted");
    }

    private static void NoScout()
    {
        var scout = Scout();
        scout.Role = StaffRole.None;
        try
        {
            Same(-1, ScoutingRow.GetScoutAbilityLevel(), "the level without a scout");
            Check(Compare(-1) > 0, "nobody is hidden without a scout");
        }
        finally { scout.Role = StaffRole.Scout; }
    }

    private static void FreeAgent()
    {
        Scout().Role = StaffRole.None;
        var free = Active().Where(p => string.IsNullOrEmpty(p.TeamId)).ToList();
        SkipIf(free.Count == 0, "this career has no free agents");
        Same(Ids(free), Ids(PlayerSearch.Find(new() { FreeAgentsOnly = true })), "the free agents");

        var player = free.FirstOrDefault(p => p.Contract is { IsContract: false });
        SkipIf(player == null, "every free agent still has a contract");
        var found = PlayerSearch.Find(new() { FreeAgentsOnly = true, PriceTo = 0, WageTo = 0, MonthsTo = 0 });
        var one = found.Players.FirstOrDefault(p => p.Player.Id == player!.Id);
        Check(one != null, "a free agent without a contract costs something");
        Check(one is { IsHidden: false, TeamId: null, Price: 0, Wage: 0, MonthsLeft: 0 }, "a free agent is hidden, or has a club, a price, a wage or a contract");
        Same(0, found.LeftOut, "free agents left out without a scout");
    }

    private static void OwnClub()
    {
        Scout().Role = StaffRole.None;
        var own = Active().Where(p => p.TeamId == GlobalValues.TeamId).ToList();
        Check(own.Count > 0, "the club has no players");
        var found = PlayerSearch.Find(new() { TeamId = GlobalValues.TeamId, PriceFrom = 0, WageFrom = 0 });
        Same(Ids(own), Ids(found), "the club's own players");
        Same(0, found.LeftOut, "own players left out without a scout");
        foreach (var player in found.Players.Where(p => p.Player.Contract is { IsContract: true }))
        {
            Same<int?>(player.Player.Contract.Salary, player.Wage, "the wage of an own player");
            Same<int?>(PlayerScouting.GetDisplayPrice(player.Player), player.Price, "the price of an own player");
        }
    }

    private static void Limits()
    {
        Scout().Attributes.SetValue(AttributeType.Playerability, 10, false, false);
        var everyone = Active();
        Fits("aged 20 to 22", new() { AgeFrom = 20, AgeTo = 22 }, p => p.Age is >= 20 and <= 22);
        Fits("who are AWPers", new() { Roles = PlayerRoles.AWPer }, p => p.MainRole == PlayerMainRole.AWPer);
        Fits("who lead or support", new() { Roles = PlayerRoles.Leader | PlayerRoles.Support },
            p => p.IsIGL || (p.MainRole != PlayerMainRole.AWPer && (p.SecondaryRole & PlayerSecondaryRole.Support) != 0));
        Fits("from two regions", new() { Regions = new[] { NationalityBarrier.ERegion.EU, NationalityBarrier.ERegion.BR } },
            p => NationalityBarrier.GetRegion(p.Country) is NationalityBarrier.ERegion.EU or NationalityBarrier.ERegion.BR);
        // How long most contracts still run depends on the day the career is on.
        var months = everyone.Select(ContractHelper.GetContractMonthsRemaining).Where(m => m >= 1).OrderBy(m => m).ToList();
        SkipIf(months.Count == 0, "nobody in this career has a contract for another month");
        var most = months[months.Count / 2];
        Fits($"with 1 to {most} months left", new() { MonthsFrom = 1, MonthsTo = most }, p => ContractHelper.GetContractMonthsRemaining(p) is var m && m >= 1 && m <= most);

        var known = PlayerSearch.Find(new() { WageFrom = 1, SortBy = PlayerOrder.Wage }).Players;
        SkipIf(known.Count < 3, "the scout sees too few wages");
        var middle = known[known.Count / 2].Wage;
        var cheap = PlayerSearch.Find(new() { WageTo = middle });
        Check(cheap.Players.Count > 0 && cheap.Players.All(p => p.Wage <= middle), "a player has a higher wage than asked for");
        Same(known.Count(p => p.Wage <= middle), cheap.Players.Count(p => p.Wage > 0), "players up to that wage");

        var byPrice = PlayerSearch.Find(new() { SortBy = PlayerOrder.Price, Descending = true }).Players;
        Same(everyone.Count, byPrice.Count, "players sorted by price");
        for (var i = 1; i < byPrice.Count; i++)
            Check(byPrice[i].Price == null || byPrice[i - 1].Price >= byPrice[i].Price, "the highest price isn't first, or a hidden one isn't last");

        void Fits(string who, PlayerQuestion question, Func<DataPlayer, bool> fits)
        {
            var expected = everyone.Where(fits).ToList();
            Check(expected.Count > 0 && expected.Count < everyone.Count, $"this career has no players, or only players, {who}");
            Same(Ids(expected), Ids(PlayerSearch.Find(question)), $"the players {who}");
        }
    }

    private static void KeptForTheDay()
    {
        var scout = Scout();
        scout.Attributes.SetValue(AttributeType.Playerability, 20, false, false);
        var first = Ask();
        Check(ReferenceEquals(first, Ask()), "the same question was worked out twice");
        Check(!ReferenceEquals(first, PlayerSearch.Find(new() { AgeTo = 21 })), "another question got the same answer");
        Check(ReferenceEquals(first, Ask()), "another question made the search forget the first");

        scout.Role = StaffRole.None;
        var without = Ask();
        Check(!ReferenceEquals(first, without), "the answer is still the one from before the scout left");

        var today = GlobalValues.CurrentDate;
        GlobalValues.CurrentDate = today.AddDays(1);
        try { Check(!ReferenceEquals(without, Ask()), "the answer is still the one from the day before"); }
        finally { GlobalValues.CurrentDate = today; }

        // A new question each time, as a mod would write it.
        static PlayersFound Ask() => PlayerSearch.Find(new() { AgeTo = 20, Regions = new[] { NationalityBarrier.ERegion.EU } });
    }
}
