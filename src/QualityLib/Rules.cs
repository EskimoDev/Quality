using System;
using System.Collections.Generic;
using System.Linq;

namespace QualityLib;

/// <summary>One kind of rule, for the page that shows and changes the order of the mods.</summary>
internal abstract class RuleList
{
    /// <summary>What these rules are about, in the player's words. Null if the order of the mods doesn't count here.</summary>
    internal string? About { get; private protected init; }
    /// <summary>True if every rule runs, instead of the first answer deciding.</summary>
    internal bool AllRun { get; private protected init; }

    internal abstract bool Has(string modId);
    internal abstract void Sort();
}

/// <summary>Rules registered by mods, asked in the player's order. A rule that throws is logged under its mod's name and skipped.</summary>
internal sealed class Rules<TRule> : RuleList
{
    private readonly string _kind;
    // Never changed, only replaced, so a check that is under way carries on with the rules it started with.
    private (string Mod, TRule Rule)[] _rules = Array.Empty<(string, TRule)>();

    /// <param name="about">See <see cref="RuleList.About"/>. Leave it out to keep the rules in the order they were registered.</param>
    internal Rules(string kind, string? about = null, bool allRun = false)
    {
        (_kind, About, AllRun) = (kind, about, allRun);
        if (about != null) ModOrder.Kinds.Add(this);
    }

    internal void Add(string modId, TRule rule)
    {
        if (string.IsNullOrEmpty(modId)) throw new ArgumentException("Pass your plugin's id.", nameof(modId));
        if (rule == null) throw new ArgumentNullException(nameof(rule));
        _rules = _rules.Append((modId, rule)).ToArray();
        if (About == null) return;
        ModOrder.Join(modId);
        Sort();
    }

    internal override bool Has(string modId) => _rules.Any(r => r.Mod == modId);

    /// <summary>Only needed when something changes. A mod's own rules stay in the order it registered them.</summary>
    internal override void Sort() => _rules = _rules.OrderBy(r => ModOrder.Place(r.Mod)).ToArray();

    /// <summary>The first answer that is not <paramref name="none"/>, with the mod that gave it.</summary>
    internal (TAnswer Answer, string Mod) First<TAnswer>(Func<TRule, TAnswer> ask, TAnswer none)
    {
        foreach (var (mod, rule) in _rules) // A rule added during this call starts with the next one.
        {
            try
            {
                var answer = ask(rule);
                if (!EqualityComparer<TAnswer>.Default.Equals(answer, none)) return (answer, mod);
            }
            catch (Exception e) { Plugin.Logger.LogError($"{mod}: {_kind} rule failed. {e}"); }
        }
        return (none, "");
    }

    internal void Each(Action<TRule> run) => First(rule => { run(rule); return false; }, false);
}
