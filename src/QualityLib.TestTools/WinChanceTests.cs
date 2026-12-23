using System;
using System.Collections.Generic;
using System.Linq;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.MatchReportTests;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>The part of the match report that explains the game's win chance.</summary>
internal static class WinChanceTests
{
    private const string Mod = "eskimodev.quality", Power = "Team power";

    internal static void Register() => Tests.BuiltIn("win chance: the parts add up to the game's odds", Mod, Explain,
        applies: () => SkipIf(OtherMods.Setting("com.gri.emskin", "GameplayChanges") == "true", "the Realism Pack's invitations hold up the day"));

    private static IEnumerable<Wait> Explain()
    {
        DataTournament tournament = null!;
        foreach (var wait in StatsTests.Played(t => tournament = t)) yield return wait;
        var ours = GlobalValues.DataTeam;
        var rival = Finished(tournament).SelectMany(m => new[] { m.Team1, m.Team2 }).First(t => t != null && !DataTeam.IsOwnedByUser(t));
        var window = PopupCreator.Instance._debugMatch;
        var (current, before) = (GlobalValues.CurrentMatch, Bench.Fingerprint());
        try
        {
            Set(Mod, "MatchReport", true);
            foreach (var first in new[] { true, false }) // The game counts from the first team's side, and the report from ours.
            {
                // With one map, the chance of the match is the chance on that map.
                var match = new DataMatch
                {
                    Id = $"quality-chance-{first}", Team1Id = first ? ours.Id : rival.Id, Team2Id = first ? rival.Id : ours.Id, TournamentId = tournament.Id, SeriesType = SeriesType.Bo1, Type = TypeMatch.GROUP, Date = GlobalValues.CurrentDate,
                };
                GlobalValues.CurrentMatch = match;
                SkipIf(Matches.OddsAreChanged(match), "another mod changes the odds");

                Set(Mod, "WhyThisWinChance", false);
                foreach (var wait in OpenReport(window)) yield return wait;
                Check(Row(Power) == null, "the parts are in the report with the option off");

                Set(Mod, "WhyThisWinChance", true);
                foreach (var wait in OpenReport(window)) yield return wait;
                CheckParts(match, tournament, ours, rival, first);
            }

            Set(Mod, "Cheats:Enabled", true);
            Set(Mod, "MainTeamMatches", "Lose");
            foreach (var wait in OpenReport(window)) yield return wait;
            Check(Row(Power) == null, "the parts are shown for a match that a cheat decides");
            Same(before, Bench.Fingerprint(), "the career after looking at the parts");
        }
        finally
        {
            ModMenu.Close();
            window.Close();
            GlobalValues.CurrentMatch = current;
        }
    }

    internal static IEnumerable<Wait> OpenReport(PopupStartDebugMatch window)
    {
        ModMenu.Close();
        window.Init();
        yield return Wait.Pause(0.1f);
        (ReportButton() ?? throw new TestFailed("there is no Report button")).onClick.Invoke();
        yield return Ready(() => IsReportOpen, 0.1f);
        Check(IsReportOpen, "the button didn't open the report");
    }

    /// <summary>The texts of a row in this part of the report. Its rows have four cells, and those of the report's own table of maps five.</summary>
    private static string[]? Row(string name) => Texts("Row").FirstOrDefault(r => r.Length == 4 && r[0] == name);

    private static string[] Shown(string name) => Row(name) ?? throw new TestFailed($"{name} isn't in the report");

    private static string Points(double points) => $"{points:+0.0;-0.0;0.0}";

    /// <summary>Compares each part with the game's function for it, and what they add up to with the totals the game works out itself.</summary>
    private static void CheckParts(DataMatch match, DataTournament tournament, DataTeam ours, DataTeam rival, bool first)
    {
        Part("Form", MatchOddsCalculator.FormPoints(ours), MatchOddsCalculator.FormPoints(rival));
        Part("Language cohesion", MatchOddsCalculator.CohesionPoints(ours), MatchOddsCalculator.CohesionPoints(rival));
        Part("Recent results", MatchOddsCalculator.SeriesPoints(ours), MatchOddsCalculator.SeriesPoints(rival));

        // Every number shown is rounded to one decimal, so each can be off by 0.05.
        double Last(string name) => double.Parse(Shown(name)[3]);
        var squads = Last("Form") + Last("Language cohesion") + Last("Recent results") + Last("Prestige");
        Near(MatchOddsCalculator.SquadWideAdjustment(ours, rival, ours.GetMainSquadPlayers(), rival.GetMainSquadPlayers(), match, tournament), squads, 0.25, "form, cohesion, results and prestige together");

        var side = first ? 1 : -1;
        var limit = MatchOddsConfig.MaxAdjustmentDiff;
        foreach (var map in GlobalValues.MapPool)
        {
            var row = Shown($"{map}");
            var total = Math.Clamp(squads + double.Parse(row[1]) + double.Parse(row[2]), -limit, limit);
            Near(side * MatchOddsCalculator.LiveSimAdjustment(match, map), total, 0.35, $"everything together on {map}");
        }

        var power = (float)(side * (Last(Power) + Last("Home advantage")));
        var chance = MatchOddsCalculator.BuildPlan(match).Team1SeriesChance;
        Check(GlobalValues.MapPool.Any(map => Math.Abs(MatchOddsCalculator.MapChance(power + MatchOddsCalculator.LiveSimAdjustment(match, map), SeriesType.Bo1) - chance) < 0.005),
            $"with the team power and home advantage shown, no map gives the game's chance of {chance:P1}");

        void Part(string name, double us, double them) =>
            Same(string.Join(" ", name, Points(us), Points(them), Points(us - them)), string.Join(" ", Shown(name)), "the row in the report");

        static void Near(double expected, double shown, double off, string what) =>
            Check(Math.Abs(expected - shown) <= off, $"{what} should be {expected:0.00} but the report adds up to {shown:0.00}");
    }
}
