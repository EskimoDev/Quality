using System;
using System.Collections.Generic;

namespace QualityLib;

/// <summary>Rules registered by mods, asked in order. A rule that throws is logged under its mod's name and skipped.</summary>
internal sealed class Rules<TRule>
{
    private readonly string _kind;
    private readonly List<(string Mod, TRule Rule)> _rules = new();

    internal Rules(string kind) => _kind = kind;

    internal void Add(string modId, TRule rule)
    {
        if (string.IsNullOrEmpty(modId)) throw new ArgumentException("Pass your plugin's id.", nameof(modId));
        if (rule == null) throw new ArgumentNullException(nameof(rule));
        _rules.Add((modId, rule));
    }

    /// <summary>The first answer that is not <paramref name="none"/>, with the mod that gave it.</summary>
    internal (TAnswer Answer, string Mod) First<TAnswer>(Func<TRule, TAnswer> ask, TAnswer none)
    {
        var count = _rules.Count; // A rule added during this call starts with the next one.
        for (var i = 0; i < count; i++)
        {
            var (mod, rule) = _rules[i];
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
