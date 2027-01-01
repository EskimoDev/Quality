using System;
using System.Collections.Generic;
using System.Linq;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class ToolTests
{
    internal static void Register()
    {
        Tests.Register("test tools: shared names", QualityLib.Plugin.Id, SharedNames);
        Tests.Register("test tools: another mod's settings", QualityLib.Plugin.Id, OtherSettings);
        Tests.Register("test tools: bench and matches", QualityLib.Plugin.Id, Commands);
        Tests.Register("test tools: a training request names a player", PlusTests.Mod, TrainingRequests);
    }

    /// <summary>A promise about training that names nobody makes the game's check of all promises fail, every day.</summary>
    private static IEnumerable<Wait> TrainingRequests()
    {
        foreach (var subject in new[] { DialogSubject.technical_training_of_the_team, DialogSubject.psychology_training_of_the_team, DialogSubject.physio_training_of_the_team })
        {
            Situation.Clear();
            Set(PlusTests.Mod, "StaffRequests", "Accept");
            BuiltInCommands.Chat(subject, StaffRole.CEO);
            Situation.DayIsHeld();
            var promise = DataTalks.Promises.Snapshot().FirstOrDefault(p => p.Subject == subject) ?? throw new TestFailed($"no promise about {subject} to test with");
            Check(promise.DataForCheck[0]?.ToString() is { Length: > 0 } id && DataPlayers.Get(id) != null, $"the promise about {subject} names no player");
            TalkEventEngine.Instance.CheckPromises(); // Throws if it can't check them.
            Check(DataTalks.Promises.Snapshot().Any(p => p.Subject == subject), $"the promise about {subject} is gone before its time");
        }
        Situation.Clear();
        yield break;
    }

    private static IEnumerable<Wait> SharedNames()
    {
        Check(!FileOf("shared", "a: b").Equals(FileOf("shared", "a, b"), StringComparison.OrdinalIgnoreCase), "two tests share a file");
        yield break;
    }

    private static IEnumerable<Wait> OtherSettings()
    {
        var config = ConfigOf(Plugin.Id);
        var setting = config.Single(p => p.Key.Key == "ShowDemoPage").Value;
        var original = (bool)setting.BoxedValue;
        var save = config.SaveOnConfigSet;
        using (new Tests.Settings())
        {
            Set(Plugin.Id, "ShowDemoPage", !original);
            Same(!original, (bool)setting.BoxedValue, "the changed value");
            Check(!config.SaveOnConfigSet, "the change was saved");
            Set(Plugin.Id, "ShowDemoPage", !original);
        }
        Same(original, (bool)setting.BoxedValue, "the restored value");
        Same(save, config.SaveOnConfigSet, "saving changes afterwards");
        yield break;
    }

    private static IEnumerable<Wait> Commands()
    {
        Check(TestCommands.All.ContainsKey("benchchat"), "no command for the playing time chat");
        // Catch the expected error here so a passing test leaves the log clean.
        string? error = null;
        TestCommands.Add("BENCH", "", _ => Enumerable.Empty<Wait>(), message => error = message);
        Check(error?.Contains("BENCH") == true, "the duplicate command was not reported");
        using var bench = TestCommands.Run("bench").GetEnumerator();
        Check(bench.MoveNext() && bench.Current.Seconds == 1f, "bench did not start measuring frames");
        var rivals = Enumerable.Repeat(GlobalValues.DataTeam, 8).ToList();
        foreach (var count in new[] { 0, 1, 3, 4, 5 })
            Same(count, Experiments.Opponents(rivals, count).Count(), "matches played");
        yield break;
    }
}
