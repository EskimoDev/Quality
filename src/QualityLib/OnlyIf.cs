using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BepInEx.Configuration;

namespace QualityLib;

/// <summary>A number a condition can look at, such as a budget or the size of a fine.</summary>
public sealed record Fact<T>(string Name, Func<T, long> Value);

/// <summary>Facts that don't depend on what is being decided.</summary>
public static class Facts
{
    /// <summary>Each of the club's budgets.</summary>
    public static IEnumerable<Fact<T>> Budgets<T>() => new[]
    {
        new Fact<T>("Transfer budget", _ => DataFinances.Get(BudgetType.TRANSFER)),
        new Fact<T>("Wage budget", _ => DataFinances.Get(BudgetType.WAGE)),
        new Fact<T>("Operating budget", _ => DataFinances.Get(BudgetType.OPERATIONAL)),
        new Fact<T>("Marketing budget", _ => DataFinances.Get(BudgetType.MARKETING)),
    };
}

/// <summary>
/// Lets the player limit an answer, such as "only if the operating budget is above $200K". Saved in your mod's settings.
/// Put it on a page with <see cref="MenuPage.OnlyIf{T}"/> and ask <see cref="Holds"/> in your rule.
/// </summary>
/// <typeparam name="T">What is being decided about, such as an email or an offer.</typeparam>
public sealed class OnlyIf<T>
{
    internal const string Always = "Always";
    private readonly IReadOnlyList<Fact<T>> _facts;

    /// <param name="key">Name of the setting. It is followed by "If", "Is" and "Amount" in the file.</param>
    /// <param name="atLeast">Whether it starts as "at least" or "at most".</param>
    public OnlyIf(ConfigFile file, string section, string key, IEnumerable<Fact<T>> facts, bool atLeast = true)
    {
        _facts = facts.ToList();
        Fact = file.Bind(section, key + "If", Always, new ConfigDescription("What to look at first. Always gives the answer every time.", new AcceptableValueList<string>(_facts.Select(f => f.Name).Prepend(Always).ToArray())));
        Above = file.Bind(section, key + "Is", atLeast, "True: only when it is at least the amount. False: only when it is at most the amount.");
        Amount = file.Bind(section, key + "Amount", "100K", "The amount, such as 50000, 200K or 1.5M.");
    }

    internal ConfigEntry<string> Fact { get; }
    internal ConfigEntry<bool> Above { get; }
    internal ConfigEntry<string> Amount { get; }

    public bool IsSet => Fact.Value != Always;

    /// <summary>Whether the answer may be given. An amount that can't be read never holds, so the player is asked instead of money being spent.</summary>
    public bool Holds(T about)
    {
        var fact = _facts.FirstOrDefault(f => f.Name == Fact.Value);
        if (fact == null) return true;
        if (Conditions.Read(Amount.Value) is not { } amount) return false;
        var now = fact.Value(about);
        return Above.Value ? now >= amount : now <= amount;
    }
}

public static class Conditions
{
    /// <summary>Reads "50000", "$50,000", "200K" or "1.5M". Null if it isn't an amount.</summary>
    public static long? Read(string? text)
    {
        var t = (text ?? "").Replace("$", "").Replace(",", "").Replace(" ", "").ToUpperInvariant();
        var times = t.EndsWith('K') ? 1_000 : t.EndsWith('M') ? 1_000_000 : 1;
        if (times > 1) t = t[..^1];
        return decimal.TryParse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) && number * times <= long.MaxValue / 2 ? (long)(number * times) : null;
    }
}
