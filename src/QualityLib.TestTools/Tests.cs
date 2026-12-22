using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace QualityLib.TestTools;

/// <summary>
/// Automatic tests that play through a situation in the game and report pass or fail. Each one starts with every tested mod on its
/// default settings and no prompts waiting. A test also fails if the game or a mod logs an error while it runs.
/// </summary>
public static class Tests
{
    private sealed record Test(string Name, string ModId, bool Fresh, Func<IEnumerable<Wait>> Run);

    private static readonly List<Test> All = new();

    /// <summary>Adds a test. Run it with "test" followed by the start of its name.</summary>
    /// <param name="modId">Your plugin's id. Its settings go back to their defaults before the test, and to what they were afterwards.</param>
    /// <param name="fresh">Reload the clean career first. It takes a few seconds, so only ask for it if earlier tests could get in the way.</param>
    public static void Register(string name, string modId, Func<IEnumerable<Wait>> run, bool fresh = false) => All.Add(new(name, modId, fresh, run));

    /// <summary>Fails the test unless this is true.</summary>
    public static void Check(bool condition, string otherwise)
    {
        if (!condition) throw new TestFailed(otherwise);
    }

    /// <summary>Fails the test unless both are the same.</summary>
    public static void Same<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new TestFailed($"{what} should be {expected} but is {actual}");
    }

    /// <summary>Ends the test without a pass or fail if this is true. Say why it can't be tested here.</summary>
    public static void SkipIf(bool condition, string reason)
    {
        if (condition) throw new TestSkipped(reason);
    }

    /// <summary>Changes a mod's setting for the rest of the test. Name it Key, or Section:Key if sections share a key.</summary>
    public static void Set(string modId, string setting, object value)
    {
        var name = setting.Split(':');
        var config = ConfigOf(modId);
        var keys = config.Keys.Where(k => k.Key == name[^1] && (name.Length == 1 || k.Section.StartsWith(name[0]))).ToList();
        if (keys.Count == 0) throw new TestFailed($"{modId} has no setting called {setting}");
        foreach (var key in keys) config[key].SetSerializedValue(value.ToString());
        DayAdvance.Refresh();
        if (CalendarController.Instance != null && !CalendarController.Instance.IsDayInProgress && ContinueLockPatch.SomethingIsWaiting()) CalendarController.Instance.SetButtonActive(false); // As the game does.
    }

    internal static IEnumerable<Wait> RunAll(string[] words)
    {
        // "test shared <folder>" lets several games work through one list: whoever creates a test's file in that folder first runs it.
        var shared = words.Length > 1 && words[0] == "shared" ? words[1].Replace('?', ' ') : null;
        var wanted = string.Join(' ', shared == null ? words : words[2..]);
        var chosen = All.Where(t => wanted is "" or "all" || t.Name.StartsWith(wanted, StringComparison.OrdinalIgnoreCase)).ToList();
        if (chosen.Count == 0) throw new TestFailed($"no test starts with \"{wanted}\". There are: {string.Join(", ", All.Select(t => t.Name))}");

        // The slowest last time go first, so no game is left with a long one at the end.
        var times = shared == null ? new() : ReadTimes(shared);
        if (shared != null) chosen = chosen.OrderByDescending(t => times.GetValueOrDefault(t.Name)).ToList();

        var before = chosen.Select(t => t.ModId).Distinct().Select(ConfigOf).Distinct().ToDictionary(c => c, c => c.Values().ToDictionary(e => e, e => e.BoxedValue));
        foreach (var config in before.Keys) config.SaveOnConfigSet = false;
        // Everything still happens every frame, but only one in six is drawn. Nobody is looking, and other games may be testing too.
        UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = 6;
        var failed = new List<string>();
        var skipped = 0;
        try
        {
            var first = true;
            var run = 0;
            foreach (var test in chosen)
            {
                if (shared != null && !Claim(shared, test.Name)) continue;
                run++;
                var began = Time.realtimeSinceStartup;
                if (first || test.Fresh) foreach (var wait in BuiltInCommands.Fresh(null)) yield return wait;
                first = false;
                Reset(before.Keys);
                Errors.Take();

                var started = Time.realtimeSinceStartup;
                var steps = new Steps(test.Run);
                while (!steps.Advance()) yield return Wait.Pause(0f);
                var failure = steps.Failure;
                var errors = Errors.Take();
                if (failure == null && errors.Count > 0) failure = "errors were logged: " + string.Join(" | ", errors);
                if (failure != null) failed.Add(test.Name);
                else if (steps.Skipped != null) skipped++;
                Runner.Write($"{(failure != null ? "FAIL" : steps.Skipped != null ? "SKIP" : "PASS")} {test.Name}, {Time.realtimeSinceStartup - started:0.0}s{((failure ?? steps.Skipped) is { } reason ? ": " + reason : "")}");
                if (shared != null) File.WriteAllText(FileOf(shared, test.Name), (Time.realtimeSinceStartup - began).ToString("0.0", CultureInfo.InvariantCulture));
            }
            if (shared != null) chosen = chosen.Take(run).ToList(); // Only for the count below.
        }
        finally
        {
            UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = 1;
            foreach (var (config, values) in before)
            {
                foreach (var (entry, value) in values) entry.BoxedValue = value;
                config.SaveOnConfigSet = true;
            }
        }
        Runner.Write($"{chosen.Count - failed.Count - skipped} of {chosen.Count} tests passed{(skipped > 0 ? $", {skipped} skipped" : "")}");
        if (failed.Count > 0) throw new TestFailed(string.Join(", ", failed));
    }

    private static string FileOf(string folder, string test) => Path.Combine(folder, string.Concat(test.Select(c => char.IsLetterOrDigit(c) ? c : '-')) + ".txt");

    private static bool Claim(string folder, string test)
    {
        try { using var file = new FileStream(FileOf(folder, test), FileMode.CreateNew); return true; }
        catch (IOException) { return false; }
    }

    /// <summary>How long each test took last time, loading included. Kept beside the shared folder.</summary>
    private static Dictionary<string, double> ReadTimes(string folder)
    {
        var last = folder.TrimEnd('/', '\\') + "-last";
        return All.ToDictionary(t => t.Name, t => File.Exists(FileOf(last, t.Name)) && double.TryParse(File.ReadAllText(FileOf(last, t.Name)), NumberStyles.Float, CultureInfo.InvariantCulture, out var s) ? s : t.Fresh ? 10 : 1);
    }

    internal static IEnumerable<string> Names => All.Select(t => t.Name);

    /// <summary>Defaults everywhere, nothing waiting, and no window open.</summary>
    private static void Reset(IEnumerable<ConfigFile> configs)
    {
        ModMenu.Close();
        foreach (var config in configs)
            foreach (var entry in config.Values()) entry.BoxedValue = entry.DefaultValue;
        Situation.Clear();
    }

    internal static ConfigFile ConfigOf(string modId) =>
        IL2CPPChainloader.Instance.Plugins.TryGetValue(modId, out var plugin) ? ((BasePlugin)plugin.Instance).Config : throw new TestFailed($"{modId} is not installed");

    private static IEnumerable<ConfigEntryBase> Values(this ConfigFile config) => config.Keys.Select(k => config[k]).ToList();
}
