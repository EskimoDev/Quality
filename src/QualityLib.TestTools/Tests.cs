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
    private sealed record Test(string Name, string ModId, bool Fresh, Func<IEnumerable<Wait>> Run, Action? Applies = null, bool Opens = false,
        Func<IEnumerable<Wait>>? After = null);

    internal static void BuiltIn(string name, string modId, Func<IEnumerable<Wait>> run, bool fresh = false, Action? applies = null, bool opens = false,
        Func<IEnumerable<Wait>>? after = null) =>
        All.Add(new(name, modId, fresh, run, applies, opens, after));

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
        _settings?.Remember(config);
        foreach (var key in keys) config[key].SetSerializedValue(value.ToString());
        DayAdvance.Refresh();
        if (CalendarController.Instance != null && !CalendarController.Instance.IsDayInProgress && ContinueLockPatch.SomethingIsWaiting()) CalendarController.Instance.SetButtonActive(false); // As the game does.
    }

    // Keep the tested mods for the whole run. Put any other mod back as soon as the test ends.
    private static Settings? _settings;

    internal sealed class Settings : IDisposable
    {
        private readonly Settings? _previous = _settings;
        private readonly Dictionary<ConfigFile, (bool Save, Dictionary<ConfigEntryBase, object> Values)> _before = new();

        internal Settings() => _settings = this;
        internal IEnumerable<ConfigFile> Configs => _before.Keys;

        internal void Remember(ConfigFile config)
        {
            if (_before.ContainsKey(config) || _previous?._before.ContainsKey(config) == true) return;
            _before.Add(config, (config.SaveOnConfigSet, config.Values().ToDictionary(e => e, e => e.BoxedValue)));
            config.SaveOnConfigSet = false;
        }

        public void Dispose()
        {
            _settings = _previous;
            foreach (var (config, (save, values)) in _before)
            {
                try { foreach (var (entry, value) in values) entry.BoxedValue = value; }
                finally { config.SaveOnConfigSet = save; }
            }
        }
    }

    // Only the last load of the two paired tests may be passed on. The only work
    // after this load is a read-only assertion, in the same frame.
    private sealed record Baseline(int Frame, int Career, int Changes, string Slot, long Date);
    private static Baseline? _clean;
    private static Baseline Current() => new(Time.frameCount, GameEvents.Career, GameEvents.Changes, SlotController.CurrentSlot, GlobalValues.CurrentDate.Ticks);

    internal static IEnumerable<Wait> FinishClean(Action verify, Action? inMenu = null)
    {
        foreach (var wait in BuiltInCommands.Fresh(null, inMenu)) yield return wait;
        SaveWriter.WaitForPendingSave();
        var loaded = Current();
        verify();
        _clean = loaded;
    }

    private static IEnumerable<Test> Claimed(List<Test> chosen, string? shared)
    {
        if (shared == null) return chosen;
        var times = ReadTimes(shared);
        // Reserve each pair together. Still claim each test separately because
        // earlier commands in the same batch may have selected just one of them.
        return chosen.GroupBy(t => t.After == null ? t : chosen.FirstOrDefault(p => p.Run == t.After) ?? t)
            .OrderByDescending(group => group.Sum(t => times[t.Name]))
            .Where(group => group.Count() == 1 || Claim(FileOf(shared, group.Key.Name) + ".pair"))
            .SelectMany(group => group)
            .Where(t => Claim(FileOf(shared, t.Name)));
    }

    internal static IEnumerable<Wait> RunAll(string[] words)
    {
        // "test shared <folder>" lets several games work through one list: whoever creates a test's file in that folder first runs it.
        var shared = words.Length > 1 && words[0] == "shared" ? Path.GetFullPath(words[1].Replace('?', ' '), BepInEx.Paths.GameRootPath) : null;
        var wanted = string.Join(' ', shared == null ? words : words[2..]);
        var chosen = All.Where(t => wanted is "" or "all" || t.Name.StartsWith(wanted, StringComparison.OrdinalIgnoreCase)).ToList();
        if (chosen.Count == 0) throw new TestFailed($"no test starts with \"{wanted}\". There are: {string.Join(", ", All.Select(t => t.Name))}");

        using var before = new Settings();
        using var answer = new PlusAnswer();
        foreach (var id in chosen.Select(t => t.ModId).Distinct()) before.Remember(ConfigOf(id));
        // Everything still happens every frame, but only one in six is drawn. Nobody is looking, and other games may be testing too.
        UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = 6;
        var failed = new List<string>();
        var skipped = 0;
        try
        {
            var haveCareer = false;
            var run = 0;
            Test? previous = null;
            _clean = null;
            foreach (var test in Claimed(chosen, shared))
            {
                var baseline = _clean;
                _clean = null;
                run++;
                var began = Time.realtimeSinceStartup;
                Runner.TestName = test.Name;
                var started = began;
                var prepared = false;
                if (Errors.Take().Count > 0) baseline = null;
                var errors = new List<string>();
                var steps = new Steps(PrepareAndRun);
                while (!steps.Advance()) yield return Wait.Pause(0f);
                if (!prepared) started = Time.realtimeSinceStartup;

                IEnumerable<Wait> PrepareAndRun()
                {
                    using var others = new Settings();
                    // Only checks independent of a career. Check again after loading in case a mod reloaded.
                    test.Applies?.Invoke();
                    if (!test.Opens)
                    {
                        var ready = haveCareer && BuiltInCommands.InCareer && GameEvents.IsCareerOpen;
                        var reuse = ready && baseline != null && test.After != null && test.After == previous?.Run && baseline == Current();
                        if (!ready || (test.Fresh && !reuse))
                            foreach (var wait in BuiltInCommands.Fresh(null)) yield return wait;
                    }
                    ResetSettings(before.Configs);
                    if (!test.Opens) Situation.Clear();
                    // Some tests count their own expected errors. Keep preparation errors separate.
                    errors.AddRange(Errors.Take());
                    started = Time.realtimeSinceStartup;
                    prepared = true;
                    test.Applies?.Invoke();
                    foreach (var wait in test.Run()) yield return wait;
                }
                Runner.Timing($"test prep={started - began:F2} body={Time.realtimeSinceStartup - started:F2}");
                var failure = steps.Failure;
                errors.AddRange(Errors.Take());
                if (errors.Count > 0) failure = (failure == null ? "" : failure + "; ") + "errors were logged: " + string.Join(" | ", errors);
                previous = failure == null && steps.Skipped == null ? test : null;
                if (failure != null || (prepared && test.Opens && steps.Skipped != null)) haveCareer = false;
                else if (prepared) haveCareer = BuiltInCommands.InCareer && GameEvents.IsCareerOpen;
                if (failure != null) failed.Add(test.Name);
                else if (steps.Skipped != null) skipped++;
                Runner.Write($"{(failure != null ? "FAIL" : steps.Skipped != null ? "SKIP" : "PASS")} {test.Name}, {Time.realtimeSinceStartup - started:0.0}s{((failure ?? steps.Skipped) is { } reason ? ": " + reason : "")}");
                if (shared != null) File.WriteAllText(FileOf(shared, test.Name), (Time.realtimeSinceStartup - began).ToString("0.0", CultureInfo.InvariantCulture));
            }
            if (shared != null) chosen = chosen.Take(run).ToList(); // Only for the count below.
        }
        finally
        {
            _clean = null;
            Runner.TestName = null;
            UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = 1;
        }
        Runner.Write($"{chosen.Count - failed.Count - skipped} of {chosen.Count} tests passed{(skipped > 0 ? $", {skipped} skipped" : "")}");
        if (failed.Count > 0) throw new TestFailed(string.Join(", ", failed));
    }

    internal static string FileOf(string folder, string test) =>
        Path.Combine(folder, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(test))) + ".txt");

    private static bool Claim(string path)
    {
        try { using var file = new FileStream(path, FileMode.CreateNew); return true; }
        catch (IOException) when (File.Exists(path)) { return false; }
    }

    /// <summary>How long each test took last time, loading included. Kept beside the shared folder.</summary>
    private static Dictionary<string, double> ReadTimes(string folder)
    {
        var last = folder.TrimEnd('/', '\\') + "-last";
        return All.ToDictionary(t => t.Name, t => File.Exists(FileOf(last, t.Name)) && double.TryParse(File.ReadAllText(FileOf(last, t.Name)), NumberStyles.Float, CultureInfo.InvariantCulture, out var s) ? s : t.Opens ? 20 : t.Fresh ? 10 : 1);
    }

    internal static IEnumerable<string> Names => All.Select(t => t.Name);

    private static void ResetSettings(IEnumerable<ConfigFile> configs)
    {
        ModMenu.Close();
        foreach (var config in configs)
            // Most tests look for panels in the page's own columns. Those about an arranged Home turn it on.
            foreach (var entry in config.Values()) entry.BoxedValue = entry.Definition is { Section: "Home", Key: "Arranged" } ? false : entry.DefaultValue;
    }

    internal static ConfigFile ConfigOf(string modId) =>
        IL2CPPChainloader.Instance.Plugins.TryGetValue(modId, out var plugin) ? ((BasePlugin)plugin.Instance).Config : throw new TestFailed($"{modId} is not installed");

    private static IEnumerable<ConfigEntryBase> Values(this ConfigFile config) => config.Keys.Select(k => config[k]).ToList();
}
