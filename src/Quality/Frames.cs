using System;
using System.Diagnostics;
using HarmonyLib;
using QualityLib;
using UnityEngine;

namespace Quality;

/// <summary>What everything that spreads its reading over several frames has in common. Main thread only.</summary>
internal static class Frames
{
    /// <summary>The tests stop the stickers and the trophy room here, or let them make one card at a time.</summary>
    internal static bool HoldForTests { get; set; }
    internal static bool SingleForTests { get; set; }

    internal static bool InCareer => GameEvents.IsCareerOpen && SceneController.Instance?.CurrentState == GameState.Managing;

    /// <summary>True while nothing may be read. During a save, a read from disk would wait until the whole save is written.</summary>
    internal static bool IsBusy => WorldHandover.InProgress || CalendarController.IsDayBeingComputed || SaveWriter._writer is { IsAlive: true };

    /// <summary>Until when a frame's work may start something new. A single game call can take longer.</summary>
    internal static long Budget => Stopwatch.GetTimestamp() + 2 * Stopwatch.Frequency / 1000;

    /// <summary>Calls it in every frame after input, animations and the pages' own Update.</summary>
    internal static void Attach(Harmony harmony, Type type, string tick) =>
        harmony.Patch(AccessTools.Method(typeof(DG.Tweening.Core.DOTweenComponent), "LateUpdate"), postfix: new HarmonyMethod(type, tick));

    /// <summary>The day and the career that something was read in. The date is also a clock, so only its day counts.</summary>
    internal readonly record struct World(long Day, IntPtr Teams)
    {
        internal static World Now => new(new DateTime(GlobalValues.CurrentDate.Ticks).Date.Ticks, DataTeams.List?.Pointer ?? IntPtr.Zero);
    }

    /// <summary>Lets one piece of work through per frame, the first only after what is there now has been on screen.</summary>
    internal sealed class Turn
    {
        private int? _render, _tick;

        internal bool Comes()
        {
            var rendered = Time.renderedFrameCount;
            _render ??= rendered;
            if (_render == rendered || _tick == Time.frameCount) return false;
            (_render, _tick) = (rendered, Time.frameCount);
            return true;
        }
    }
}
