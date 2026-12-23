using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>The part of the match report that compares the game's win chance with the results. The game works out the chances and records the matches.</summary>
internal static class WinRecordTests
{
    private const string Mod = "eskimodev.quality", Title = "How often you really win";

    internal static void Register() => Tests.BuiltIn("win record: counts each match at its chance", Mod, Record, fresh: true,
        applies: () => SkipIf(OtherMods.Setting("com.gri.emskin", "GameplayChanges") == "true", "the Realism Pack's invitations hold up the day"));

    private static PopupStartDebugMatch Window => PopupCreator.Instance._debugMatch;

    private static IEnumerable<string> Shown() => Active<TMP_Text>().Where(t => t.transform.IsChildOf(Overlay.Root)).Select(t => t.text);

    private static bool Says(int matches) => Shown().Any(t => t.StartsWith($"{matches} of the 10 matches needed"));

    /// <summary>The rows of the table, or nothing if it isn't there. Unity finds them in any order.</summary>
    private static string Table() => Sorted(MatchReportTests.Texts("Row").Where(r => r.Length == 4 && (r[0].Contains("% to ") || r[0] == "All")).Select(r => string.Join(" ", r)));

    private static string Sorted(IEnumerable<string> rows) => string.Join("; ", rows.OrderBy(r => r, StringComparer.Ordinal));

    private static IEnumerable<Wait> Record()
    {
        var opened = new DateTime(GlobalValues.CurrentDate.Ticks);
        DataTournament tournament = null!;
        foreach (var wait in StatsTests.Played(t => tournament = t)) yield return wait;
        var place = tournament.Id; // The objects are others after loading.
        var rivals = DataTeams.ERSTable().Snapshot().Where(t => !DataTeam.IsOwnedByUser(t) && !MatchesEngine.CannotFieldFive(t)).ToList();
        var (best, weakest) = (rivals[0].Id, rivals[^1].Id);
        var current = GlobalValues.CurrentMatch;
        var steps = new SortedDictionary<int, (int Played, int Won, double Expected)>();
        try
        {
            Set(Mod, "MatchReport", true);
            Set(Mod, "WhyThisWinChance", true);
            var first = Open(best, true);
            SkipIf(Matches.ResultIsChanged(first), "another mod changes the odds or the results");
            foreach (var wait in WinChanceTests.OpenReport(Window)) yield return wait;
            Check(Says(0), "a match that hasn't been played is counted, or the clean career already has some");
            Check(Shown().Any(t => t.EndsWith($"counted since {opened:d MMMM yyyy}.")), "the report doesn't say from which day it counts");
            Same("", Table(), "the table before any match");
            ModMenu.Close();

            // None of these count: always on, turned on after the chance was shown, a walkover and a scrim.
            Set(Mod, "MainTeamMatches", "Win");
            Set(Mod, "Cheats:Enabled", true);
            Play(Open(best, true), won: false);
            yield return Wait.Pause(0.1f);
            Set(Mod, "Cheats:Enabled", false);
            var late = Open(best, true);
            Set(Mod, "Cheats:Enabled", true);
            Play(late, won: false);
            Same(GlobalValues.TeamId, late.WinnerId, "the winner with the cheat on");
            yield return Wait.Pause(0.1f);
            Set(Mod, "Cheats:Enabled", false);
            Set(Mod, "MainTeamMatches", "Normal");
            Play(Open(best, true), won: false, walkover: true);
            yield return Wait.Pause(0.1f);
            var scrim = Open(best, true);
            scrim.Type = TypeMatch.TRAINING;
            Play(scrim, won: true);
            yield return Wait.Pause(0.1f);
            Open(best, true);
            foreach (var wait in WinChanceTests.OpenReport(Window)) yield return wait;
            Check(Says(0), "a changed match, a walkover or a scrim is counted");
            ModMenu.Close();

            for (var i = 0; i < 9; i++)
            {
                PlayAndNote(i);
                yield return Wait.Pause(0.1f);
            }
            Open(best, true);
            foreach (var wait in WinChanceTests.OpenReport(Window)) yield return wait;
            Check(Says(9), "the report doesn't say that nine matches are counted");
            Same("", Table(), "the table after nine matches");
            ModMenu.Close();

            // Saved in the same frame, as the game does at the end of a match. It still has to be counted after loading.
            PlayAndNote(9);
            SaveNow();
            SkipIf(steps.Count < 2, "both rivals are in the same step");
            var expected = Sorted(steps.Select(s => Row($"{s.Key * 10}% to {s.Key * 10 + 10}%", s.Value))
                .Append(Row("All", (10, steps.Values.Sum(s => s.Won), steps.Values.Sum(s => s.Expected)))));
            yield return Wait.Pause(0.1f);
            foreach (var wait in Compare("after ten matches")) yield return wait;
            foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
            foreach (var wait in Compare("when the career was saved right after a match")) yield return wait;
            SaveNow();
            foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
            foreach (var wait in Compare("after saving and loading")) yield return wait;

            Set(Mod, "WhyThisWinChance", false);
            Open(best, true);
            foreach (var wait in WinChanceTests.OpenReport(Window)) yield return wait;
            Same("", Table(), "the table with the option off");
            Check(!Shown().Any(t => t.Equals(Title, StringComparison.OrdinalIgnoreCase)), "the title is there with the option off");

            IEnumerable<Wait> Compare(string when)
            {
                current = GlobalValues.CurrentMatch;
                Open(best, true);
                foreach (var wait in WinChanceTests.OpenReport(Window)) yield return wait;
                Same(expected, Table(), $"the table {when}");
                ModMenu.Close();
                Window.Close();
                GlobalValues.CurrentMatch = current;
            }
        }
        finally
        {
            ModMenu.Close();
            if (InCareer)
            {
                Window.Close();
                GlobalValues.CurrentMatch = current;
            }
        }

        static string Row(string name, (int Played, int Won, double Expected) step) => $"{name} {step.Played} {step.Won} {step.Expected:0.0}";

        // Shows the window before a match, where the game works out the chance.
        DataMatch Open(string rival, bool first)
        {
            var match = new DataMatch
            {
                Id = $"quality-record-{Guid.NewGuid():N}", TournamentId = place, Team1Id = first ? GlobalValues.TeamId : rival, Team2Id = first ? rival : GlobalValues.TeamId,
                SeriesType = SeriesType.Bo3, Type = TypeMatch.GROUP, Date = GlobalValues.CurrentDate,
            };
            GlobalValues.CurrentMatch = match;
            Window.Init();
            return match;
        }

        void PlayAndNote(int number)
        {
            var (first, won) = (number % 4 < 2, number % 3 == 0);
            var match = Open(number % 2 == 0 ? best : weakest, first);
            var chance = MatchOddsCalculator.BuildPlan(match).Team1SeriesChance;
            var percent = Math.Round((first ? chance : 1.0 - chance) * 100, 1);
            var step = Math.Min(9, (int)(percent / 10));
            var before = steps.GetValueOrDefault(step);
            Play(match, won);
            Same(won, match.WinnerId == GlobalValues.TeamId, "whether we won the match");
            steps[step] = (before.Played + 1, before.Won + (won ? 1 : 0), before.Expected + percent / 100);
        }

        // Has the game make the maps and record the match, with a result picked here.
        static void Play(DataMatch match, bool won, bool walkover = false)
        {
            Window.Close();
            MatchStorage.Add(match);
            MatchesEngine.Instance.AutoGenerateMatch(match, MatchesEngine.ForceSeries(match, won == (match.Team1Id == GlobalValues.TeamId)));
            (match.IsMatchOver, match.ByTechicalIssue) = (true, walkover);
            MatchesEngine.Instance.RecordMatchResults(match);
            GlobalValues.CurrentMatch = null; // As the game does, or it would end the match again after loading.
        }
    }
}
