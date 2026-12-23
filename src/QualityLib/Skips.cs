using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using HarmonyLib;

namespace QualityLib;

/// <summary>Something a mod did for the player.</summary>
public sealed record JournalEntry(DateTime Date, string ModId, string Text);

/// <summary>What happened between two days, from pressing skip until the game stopped.</summary>
public sealed class SkipReport
{
    public DateTime From { get; internal init; }
    public DateTime To { get; internal set; }
    public int Days => (To - From).Days;

    /// <summary>Everything mods answered or did, oldest first.</summary>
    public IReadOnlyList<JournalEntry> Done { get; internal set; } = Array.Empty<JournalEntry>();

    /// <summary>Every finished match of the main team and the academy.</summary>
    public IReadOnlyList<DataMatch> Matches { get; internal set; } = Array.Empty<DataMatch>();

    /// <summary>The club's budgets when the skip started and when it ended.</summary>
    public IReadOnlyDictionary<BudgetType, (int Before, int After)> Budgets { get; internal set; } = new Dictionary<BudgetType, (int, int)>();
}

/// <summary>Follows each skip and reports on it.</summary>
public static class Skips
{
    private static readonly BudgetType[] Kinds = { BudgetType.TRANSFER, BudgetType.WAGE, BudgetType.OPERATIONAL, BudgetType.MARKETING, BudgetType.UNALLOCATED };
    private static readonly List<JournalEntry> Entries = new();
    private static readonly List<DataMatch> Played = new();
    private static Dictionary<BudgetType, int> _budgets = new();
    private static DateTime _from;
    private static bool _skipping, _moving;
    private static int _begun;
    private static int _noted = -1;

    static Skips() => GameEvents.MatchFinished += match =>
    {
        if (_skipping && (IsOurs(match.Team1Id) || IsOurs(match.Team2Id))) Played.Add(match);
    };

    /// <summary>True from pressing skip until it has ended. Use it in <see cref="DayAdvance.Before"/> to leave Continue alone.</summary>
    public static bool IsSkipping => _skipping;

    /// <summary>The last skip in this career, or null.</summary>
    public static SkipReport? Last { get; internal set; }

    /// <summary>Raised when a skip of at least one day has ended.</summary>
    public static event Action<SkipReport>? Ended;

    /// <summary>Adds a line to the report. Call it when your mod has done something for the player, such as "Rested two tired players".</summary>
    public static void Note(string modId, string text)
    {
        Plugin.Logger.LogInfo($"{modId}: {Translations.EnglishOf(text)}");
        lock (Entries) Entries.Add(new(Today, modId, text));
    }

    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    private static bool IsOurs(string? team) => team != null && (team == GlobalValues.TeamId || team == GlobalValues.DataTeam?.GetAcademyTeam()?.Id);

    private static Dictionary<BudgetType, int> Budgets() => Kinds.ToDictionary(k => k, k => k == BudgetType.UNALLOCATED ? Money.Unallocated : DataFinances.Get(k));

    /// <summary>The first prompts can be answered just before the skip itself begins, so everything is remembered from here.</summary>
    internal static void AboutToAnswer()
    {
        if (_skipping || GlobalValues.DataTeam == null || DataFinances.Club == null) return;
        lock (Entries) Entries.Clear();
        Played.Clear();
        (_budgets, _from, _noted) = (Budgets(), Today, UnityEngine.Time.frameCount);
    }

    internal static void Begin()
    {
        if (_noted != UnityEngine.Time.frameCount)
        {
            _skipping = false; // The last one can have stopped before its first day, only a moment ago.
            AboutToAnswer();
        }
        (_skipping, _moving, _begun) = (_noted == UnityEngine.Time.frameCount, false, UnityEngine.Time.frameCount);
    }

    internal static void Tick()
    {
        if (!_skipping) return;
        if (!GameEvents.IsCareerOpen || CalendarController.Instance == null) { _skipping = false; return; }
        if (CalendarController.Instance.IsDayInProgress) { _moving = true; return; }
        // Something can stop a skip before its first day, and then no day ever passes.
        if (!_moving && UnityEngine.Time.frameCount - _begun < 30) return;
        _skipping = false;
        if (Today <= _from) return;
        var after = Budgets();
        lock (Entries)
            Last = new SkipReport { From = _from, To = Today, Done = Entries.ToList(), Matches = Played.ToList(), Budgets = Kinds.ToDictionary(k => k, k => (_budgets.GetValueOrDefault(k), after[k])) };
        foreach (var handler in Ended?.GetInvocationList().Cast<Action<SkipReport>>() ?? Enumerable.Empty<Action<SkipReport>>())
        {
            try { handler(Last); }
            catch (Exception e) { Plugin.Logger.LogError($"{handler.Method.DeclaringType?.FullName}: a skip report failed. {e}"); }
        }
    }

    internal static void Forget()
    {
        Last = null;
        _skipping = false;
        _noted = -1;
        Played.Clear();
        lock (Entries) Entries.Clear();
    }

    /// <summary>"five_star_hotel" becomes "five star hotel", and links in the game's texts lose their markup.</summary>
    internal static string Plain(string text) => Regex.Replace(text, "<[^>]+>", "").Replace('_', ' ').Trim();

    internal static string NameOf(DataUser? person) => person == null ? T("someone") : string.IsNullOrEmpty(person.Nick) ? $"{person.Name} {person.Surname}".Trim() : person.Nick;
}
