using System;
using System.Collections.Generic;
using System.Linq;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>The scout's regular report, limited to what the player asked for. Each test looks at who is in the email the game sends.</summary>
internal static class ScoutReportTests
{
    private const string Mod = "eskimodev.quality", Option = "ScoutWishes", UsualList = "this is my usual list";

    internal static void Register()
    {
        Now("scout report: only the regions you pick", OnlyRegions);
        Now("scout report: ages and roles", AgesAndRoles);
        Now("scout report: nobody fits", NobodyFits);
        Now("scout report: with the option off", Off);
        Now("scout report: comes on the same day", SameDay);

        static void Now(string name, Action run) => Tests.BuiltIn(name, Mod, () =>
        {
            var team = GlobalValues.DataTeam;
            var (rating, compatriots) = (team.Rating, GlobalValues.CompatriotsOnly);
            try
            {
                Prepare(team);
                run();
            }
            finally { (team.Rating, GlobalValues.CompatriotsOnly) = (rating, compatriots); }
            return Enumerable.Empty<Wait>();
        }, fresh: true);
    }

    /// <summary>
    /// Meets everything the game asks for before it sends a report. Without it a strong club often gets none: only free agents and players in the last
    /// 14 days of their contract count, and only if their rating is close to the club's.
    /// </summary>
    private static void Prepare(DataTeam team)
    {
        var scout = DataStaffs.GetMyStaffByRole(StaffRole.Scout);
        SkipIf(scout == null, "the club has no scout");
        Career.MakeAvailable(team);
        Career.MaxMorale(team);
        scout!.Attributes.SetValue(AttributeType.Evaluation, 5, false, false); // How many players a report has.
        GlobalValues.CompatriotsOnly = false;

        // The game works out the club's rating from its place in the ranking. Take the place that gives the scout the most to choose from.
        var teams = DataTeams.List.Cast<Il2CppSystem.Collections.Generic.List<DataTeam>>().Count;
        var best = Enumerable.Range(0, 20).Select(i => 1 + i * (teams - 1) / 19).OrderByDescending(place =>
        {
            RateAs(place);
            var players = Candidates();
            return (players.Select(RegionOf).Distinct().Count(), players.Count);
        }).First();
        RateAs(best);
        Check(Candidates().Count > 0, "the scout has nobody to report on, whatever the club's rating");

        void RateAs(int place)
        {
            TeamRatingDrift.RaiseToTargetNow(team, place, teams);
            TeamRatingDrift.LowerToTargetNow(team, place, teams);
        }
    }

    private static List<DataEmail> Reports() => DataEmails.Emails.Snapshot().Where(e => e.Content?.TryCast<ScoutRecomendationContent>() != null).ToList();

    private static List<DataPlayer> PlayersIn(DataEmail email) =>
        email.Content.Cast<ScoutRecomendationContent>()._playersId.Snapshot().Select(id => DataPlayers.Get(id)).ToList();

    /// <summary>Everyone the game would pick from now.</summary>
    private static List<DataPlayer> Candidates() => ScoutEventEngine.CollectReportCandidates(GlobalValues.DataTeam).Snapshot();

    private static (List<DataPlayer> Players, string Text) Report()
    {
        // A full inbox drops an old email for each new one, which could be an earlier report.
        foreach (var old in Reports()) DataEmails.Delete(old);
        Check(Trigger.ScoutReport(), "there is no scout to send a report");
        var sent = Reports();
        Same(1, sent.Count, "scout reports in the inbox");
        return (PlayersIn(sent[^1]), sent[^1].Body);
    }

    private static NationalityBarrier.ERegion RegionOf(DataPlayer player) => NationalityBarrier.GetRegion(player.Country);

    private static string Ids(IEnumerable<DataPlayer> players) => string.Join(",", players.Select(p => p.Id));

    /// <summary>The game picks at random, so one report could fit by luck.</summary>
    private static void EveryReport(Func<DataPlayer, bool> fits, int size, string what)
    {
        for (var i = 0; i < 5; i++)
        {
            var (players, text) = Report();
            Same(size, players.Count, $"players in a report about {what}");
            foreach (var player in players) Check(fits(player), $"a report about {what} has {player.Nick}, {player.Country}, {player.Age}");
            Check(!text.Contains(UsualList), $"the report about {what} says that nobody fits");
        }
    }

    private static void OnlyRegions()
    {
        var usual = Report().Players.Count;
        var regions = Candidates().GroupBy(RegionOf).OrderBy(g => g.Count()).Select(g => (Region: g.Key, Count: g.Count())).ToList();
        SkipIf(regions.Count < 3, "the scout's candidates come from fewer than three regions");
        var (rare, common) = (regions[0], regions[^1]);

        Set(Mod, Option, true);
        Set(Mod, $"ScoutRegion{rare.Region}", true);
        EveryReport(p => RegionOf(p) == rare.Region, Math.Min(usual, rare.Count), $"{rare.Region}");

        Set(Mod, $"ScoutRegion{common.Region}", true);
        Same(rare.Count + common.Count, Candidates().Count, "players to pick from in two regions");
        EveryReport(p => RegionOf(p) == rare.Region || RegionOf(p) == common.Region, Math.Min(usual, rare.Count + common.Count), $"{rare.Region} and {common.Region}");
    }

    private static void AgesAndRoles()
    {
        var usual = Report().Players.Count;
        var everyone = Candidates();
        var awpers = everyone.Where(p => p.MainRole == PlayerMainRole.AWPer).ToList();
        SkipIf(awpers.Count == 0 || awpers.Count == everyone.Count, "the scout's candidates all have the same role");

        Set(Mod, Option, true);
        Set(Mod, "ScoutRoleAWPer", true);
        EveryReport(p => p.MainRole == PlayerMainRole.AWPer, Math.Min(usual, awpers.Count), "AWPers");
        Set(Mod, "ScoutRoleAWPer", false);

        var age = everyone.Select(p => p.Age).Where(a => a is > 15 and < 40).GroupBy(a => a).OrderByDescending(g => g.Count()).First();
        SkipIf(age.Count() == everyone.Count, "the scout's candidates all have the same age");
        Set(Mod, "ScoutAgeFrom", age.Key);
        Set(Mod, "ScoutAgeTo", age.Key);
        EveryReport(p => p.Age == age.Key, Math.Min(usual, age.Count()), $"players aged {age.Key}");
    }

    private static void NobodyFits()
    {
        var (before, _) = Report();
        var everyone = Ids(Candidates());

        Set(Mod, Option, true);
        Set(Mod, "ScoutAgeFrom", 30);
        Set(Mod, "ScoutAgeTo", 20);
        Same(everyone, Ids(Candidates()), "the players to pick from when nobody fits");
        var (players, text) = Report();
        Same(before.Count, players.Count, "players in the report when nobody fits");
        Same(1, text.Split(UsualList).Length - 1, "times the email says that nobody fits");

        Set(Mod, "ScoutAgeFrom", 15);
        Set(Mod, "ScoutAgeTo", 40);
        Check(!Report().Text.Contains(UsualList), "the next report still says that nobody fits");
    }

    private static void Off()
    {
        var before = Report().Players.Count;
        var everyone = Candidates();
        var rare = everyone.GroupBy(RegionOf).OrderBy(g => g.Count()).First();
        SkipIf(rare.Count() == everyone.Count, "the scout's candidates all come from one region");

        Set(Mod, $"ScoutRegion{rare.Key}", true);
        Same(Ids(everyone), Ids(Candidates()), "the players to pick from with the option off");
        var (players, text) = Report();
        Same(before, players.Count, "players in the report with the option off");
        Check(!text.Contains(UsualList), "the report says that nobody fits with the option off");

        Set(Mod, Option, true);
        Same(rare.Count(), Candidates().Count, "the players to pick from with the option on");
        Set(Mod, Option, false);
        Same(Ids(everyone), Ids(Candidates()), "the players to pick from after turning the option off again");

        Set(Mod, $"ScoutRegion{rare.Key}", false);
        Set(Mod, Option, true);
        Same(Ids(everyone), Ids(Candidates()), "the players to pick from with nothing chosen");
    }

    private static void SameDay()
    {
        var engine = ScoutEventEngine.Instance;
        var region = Candidates().GroupBy(RegionOf).OrderBy(g => g.Count()).First().Key;
        foreach (var on in new[] { false, true })
        {
            Set(Mod, $"ScoutRegion{region}", true);
            Set(Mod, Option, on);
            Report(); // The game counts the days from here.
            var before = Reports().Count;
            for (var day = 1; day < 14; day++) engine.TryScoutReport();
            Same(before, Reports().Count, $"reports before the 14th day with the option {(on ? "on" : "off")}");
            engine.TryScoutReport();
            Same(before + 1, Reports().Count, $"reports on the 14th day with the option {(on ? "on" : "off")}");
        }
    }
}
