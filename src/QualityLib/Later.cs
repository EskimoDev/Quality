using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace QualityLib;

/// <summary>A call waiting in this career, with its date and the text passed to the handler.</summary>
public sealed record LaterCall(Guid Id, string Name, string? Data, DateTime Date);

/// <summary>Runs a mod's named handlers on future days in the current career. Use from the game's main thread.</summary>
public static class Later
{
    private const int KeepMissingForDays = 60;

    private sealed class Queue
    {
        public Queue() { }
        public List<Entry> Calls { get; set; } = new();
    }

    private sealed record Entry(string ModId, LaterCall Call)
    {
        public DateTime? MissingSince { get; set; }
    }

    private static readonly CareerData<Queue> Saved = new(Plugin.Id + ".later");
    private static readonly Dictionary<(string ModId, string Name), Action<string?>> Handlers = new();
    private static int _withQueue = -1;

    /// <summary>Registers one handler per mod id and name. Do this when your mod loads.</summary>
    public static void Register(string modId, string name, Action<string?> run)
    {
        ArgumentNullException.ThrowIfNull(run);
        Handlers.Add(Key(modId, name), run);
    }

    /// <summary>Calls the named handler after at least one in-game day. Returns the existing id if a call with the same name and data is waiting.</summary>
    public static Guid In(string modId, int days, string name, string? data = null, bool allowDuplicate = false) =>
        On(modId, Today.AddDays(days), name, data, allowDuplicate);

    /// <summary>Calls the named handler on a future date, or the next day played after it. Pass allowDuplicate to keep separate calls.</summary>
    public static Guid On(string modId, DateTime date, string name, string? data = null, bool allowDuplicate = false)
    {
        Key(modId, name);
        var calls = Saved.Value.Calls;
        date = date.Date;
        if (date <= Today) throw new ArgumentOutOfRangeException(nameof(date), "Choose a future in-game date.");
        if (!allowDuplicate && calls.Find(entry => entry.ModId == modId && entry.Call.Name == name && entry.Call.Data == data) is { } waiting)
            return waiting.Call.Id;

        var call = new LaterCall(Guid.NewGuid(), name, data, date);
        calls.Add(new Entry(modId, call));
        _withQueue = GameEvents.Career;
        return call.Id;
    }

    /// <summary>Cancels a waiting call for this mod in this career. Returns true if it was still waiting.</summary>
    public static bool Cancel(string modId, Guid id) => Current()?.RemoveAll(entry => entry.ModId == modId && entry.Call.Id == id) > 0;

    /// <summary>Copies this mod's waiting calls in this career, earliest first.</summary>
    public static IReadOnlyList<LaterCall> Pending(string modId) => Current()?.Where(entry => entry.ModId == modId)
        .Select(entry => entry.Call).OrderBy(call => call.Date).ToArray() ?? Array.Empty<LaterCall>();

    private static List<Entry>? Current()
    {
        if (!GameEvents.IsCareerOpen) throw new InvalidOperationException("No career is open. Wait for GameEvents.CareerOpened.");
        return _withQueue == GameEvents.Career ? Saved.Value.Calls : null;
    }

    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    private static (string, string) Key(string modId, string name)
    {
        if (string.IsNullOrWhiteSpace(modId)) throw new ArgumentException("Pass your plugin's id.", nameof(modId));
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Pass a handler name.", nameof(name));
        return (modId, name);
    }

    internal static void FindQueue()
    {
        if (File.Exists(Saved.FilePath)) _withQueue = GameEvents.Career;
    }

    internal static void RunDue()
    {
        var career = GameEvents.Career;
        if (!GameEvents.IsCareerOpen || _withQueue != career) return;
        var calls = Saved.Value.Calls;
        if (calls.Count == 0) return;
        var today = Today;
        foreach (var entry in calls.OrderBy(entry => entry.Call.Date).ToArray())
        {
            if (career != GameEvents.Career) return;
            var call = entry.Call;
            if (!Handlers.TryGetValue((entry.ModId, call.Name), out var run))
            {
                entry.MissingSince ??= today;
                if ((today - entry.MissingSince.Value).Days >= KeepMissingForDays) calls.Remove(entry);
                continue;
            }

            entry.MissingSince = null;
            // A handler can cancel another call or schedule the same work again. Take this one out before calling it.
            if (call.Date <= today && calls.Remove(entry))
                Ui.Safely($"{entry.ModId}'s scheduled call {call.Name}", () => run(call.Data));
        }
    }
}
