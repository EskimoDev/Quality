using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Logging;
using DG.Tweening.Core;
using HarmonyLib;
using UnityEngine;

namespace QualityLib.TestTools;

/// <summary>
/// Reads test-commands.txt on the game's main thread and runs its lines in order, waiting for each to finish. Everything is written to
/// test-output.txt, which always ends with a line starting "DONE". DOTween's own updater is always running, so it does the ticking.
/// </summary>
[HarmonyPatch(typeof(DOTweenComponent), "Update")]
internal static class Runner
{
    private static readonly string Input = Path.Combine(Paths.BepInExRootPath, "test-commands.txt"), Output = Path.Combine(Paths.BepInExRootPath, "test-output.txt");
    private static readonly Queue<string> Lines = new();
    private static Steps? _now;
    private static string _line = "";
    private static float _started, _lineStarted;
    private static int _frame, _ok, _failed;
    private static bool _busy;

    // Timing goes to test-output.txt only, never the game log or a manual benchmark.
    internal static string? TestName;
    internal static void Timing(FormattableString detail)
    {
        if (_busy && TestName != null)
            File.AppendAllText(Output, $"TIME {FormattableString.Invariant(detail)} {TestName}\n");
    }

    internal static void Write(string line)
    {
        Plugin.Logger.LogInfo(line);
        if (_busy) File.AppendAllText(Output, line + "\n");
    }

    private static void Postfix()
    {
        Bench.Frame();
        GuideCommands.Frame();
        if (!_busy)
        {
            if (++_frame % 10 != 0 || !File.Exists(Input)) return;
            string[] lines;
            try { lines = File.ReadAllLines(Input); File.Delete(Input); }
            catch (IOException) { return; } // Still being written. Picked up on a later frame.
            foreach (var line in lines.Select(l => l.Trim()).Where(l => l != "" && l[0] != '#')) Lines.Enqueue(line);
            File.WriteAllText(Output, "");
            (_busy, _ok, _failed, _started) = (true, 0, 0, Time.realtimeSinceStartup);
            WelcomeTests.Skip();
            AudioListener.volume = 0f; // Until the game closes. The sound settings stay as they are.
            (QualitySettings.vSyncCount,Application.targetFrameRate) = (0, 240); // Much of the game moves on one step per frame.
        }

        // Quick commands run in the same frame, but never so many that the game stands still.
        var frameEnds = Time.realtimeSinceStartup + 0.05f;
        while (_busy && Time.realtimeSinceStartup < frameEnds)
        {
            if (_now == null)
            {
                if (Lines.Count == 0)
                {
                    Write($"DONE {_ok} ok, {_failed} failed, {Time.realtimeSinceStartup - _started:0.0}s");
                    _busy = false;
                    return;
                }
                _line = Lines.Dequeue();
                Write("> " + _line);
                _lineStarted = Time.realtimeSinceStartup;
                var line = _line;
                _now = new Steps(() => TestCommands.Run(line));
            }
            if (!_now.Advance()) return;

            var failure = _now.Failure;
            _now = null;
            if (failure == null) _ok++; else _failed++;
            Write(failure == null ? $"= ok, {Time.realtimeSinceStartup - _lineStarted:0.0}s" : $"= FAILED: {failure}");
        }
    }
}

/// <summary>Runs steps that wait for the game, a frame at a time.</summary>
internal sealed class Steps
{
    private readonly Func<IEnumerable<Wait>> _make;
    private IEnumerator<Wait>? _steps;
    private Wait _wait;
    private float _since;
    private int _sinceFrame;
    private bool _waiting;

    internal Steps(Func<IEnumerable<Wait>> make) => _make = make;

    internal string? Failure { get; private set; }
    internal string? Skipped { get; private set; }

    /// <summary>Goes as far as it can without waiting. Returns true once finished, with Failure set if it went wrong.</summary>
    internal bool Advance()
    {
        try
        {
            _steps ??= _make().GetEnumerator();
            while (true)
            {
                if (_waiting)
                {
                    var waited = Time.realtimeSinceStartup - _since;
                    if (_wait.Done == null) { if (waited < _wait.Seconds || Time.frameCount == _sinceFrame) return false; }
                    else if (!_wait.Done())
                    {
                        if (waited < _wait.Seconds) return false;
                        throw new TestFailed($"waited {_wait.Seconds:0}s for {_wait.For}");
                    }
                    _waiting = false;
                }
                if (!_steps.MoveNext()) { _steps.Dispose(); return true; }
                (_wait, _waiting, _since, _sinceFrame) = (_steps.Current, true, Time.realtimeSinceStartup, Time.frameCount);
            }
        }
        catch (TestSkipped e) { Skipped = e.Message; }
        catch (TestFailed e) { Failure = e.Message; }
        catch (Exception e) { Failure = e.ToString(); }
        try { _steps?.Dispose(); } // Runs the test's own finally blocks.
        catch (Exception e) { Failure += $"\nand cleaning up failed: {e.Message}"; }
        return true;
    }
}

/// <summary>Collects errors that would otherwise only be in a log: the game's own, and Quality's.</summary>
internal static class Errors
{
    private static readonly List<string> Seen = new();

    internal static void Watch()
    {
        BepInEx.Logging.Logger.Listeners.Add(new Listener());
        Application.add_logMessageReceived((Application.LogCallback)(Action<string, string, LogType>)((message, stack, type) =>
        {
            var where = type == LogType.Exception && !string.IsNullOrWhiteSpace(stack) ? " / " + stack.Trim().Split('\n')[0].Trim() : "";
            if (type is LogType.Exception or LogType.Assert || (type == LogType.Error && (message.Contains("[Event Error]") || message.Contains("[AutoSave]")))) Add("game: " + message.Split('\n')[0] + where);
        }));
    }

    internal static List<string> Take()
    {
        lock (Seen)
        {
            var taken = Seen.Distinct().ToList();
            Seen.Clear();
            return taken;
        }
    }

    private static void Add(string error)
    {
        lock (Seen) Seen.Add(error);
    }

    private sealed class Listener : ILogListener
    {
        public LogLevel LogLevelFilter => LogLevel.Error | LogLevel.Fatal;
        public void LogEvent(object sender, LogEventArgs e)
        {
            if ((e.Level & LogLevelFilter) == 0 || e.Source.SourceName == "QualityLib.TestTools") return;
            var lines = $"{e.Source.SourceName}: {e.Data}".Split('\n');
            // For an error inside a patched game function, what went wrong and where is only on the lines below the message.
            var keep = lines.Length > 1 && lines[1].StartsWith("Exception:") ? 6 : 1;
            Add(string.Join(" / ", lines.Take(keep).Select(l => l.Trim())));
        }
        public void Dispose() { }
    }
}
