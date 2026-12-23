using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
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
        new Fact<T>(Mark("Transfer budget"), _ => DataFinances.Get(BudgetType.TRANSFER)),
        new Fact<T>(Mark("Wage budget"), _ => DataFinances.Get(BudgetType.WAGE)),
        new Fact<T>(Mark("Operating budget"), _ => DataFinances.Get(BudgetType.OPERATIONAL)),
        new Fact<T>(Mark("Marketing budget"), _ => DataFinances.Get(BudgetType.MARKETING)),
    };
}

/// <summary>
/// Lets the player limit an answer, such as "only if the operating budget is above $200K". Saved in your mod's settings.
/// Put it on a page with <see cref="MenuPage.OnlyIf{T}"/> and use <see cref="Decide{TAnswer}"/> in your rule.
/// </summary>
/// <typeparam name="T">What is being decided about, such as an email or an offer.</typeparam>
public sealed class OnlyIf<T>
{
    internal static readonly string Always = Mark("Always");
    private readonly IReadOnlyList<Fact<T>> _facts;

    /// <param name="key">Name of the setting. It is followed by "If", "Is" and "Amount" in the file.</param>
    /// <param name="atLeast">Whether it starts as "at least" or "at most".</param>
    public OnlyIf(ConfigFile file, string section, string key, IEnumerable<Fact<T>> facts, bool atLeast = true)
    {
        _facts = facts.ToList();
        // Not an AcceptableValueList: that quietly turns a misspelled name into Always, which gives the answer every time.
        Fact = file.Bind(section, key + "If", Always, $"What to look at first: {string.Join(", ", Choices)}. Always gives the answer every time.");
        Above = file.Bind(section, key + "Is", atLeast, "True: only when it is at least the amount. False: only when it is at most the amount.");
        Amount = file.Bind(section, key + "Amount", "100K", "The amount, such as 50000, 200K or 1.5M.");
    }

    internal ConfigEntry<string> Fact { get; }
    internal ConfigEntry<bool> Above { get; }
    internal ConfigEntry<string> Amount { get; }

    internal string[] Choices => _facts.Select(f => f.Name).Prepend(Always).ToArray();

    public bool IsSet => Fact.Value != Always;

    /// <summary>False if the player made a mistake in the condition, such as an amount of "50KK". Nobody knows then what they want, so ask them.</summary>
    public bool IsReadable => !IsSet || Chosen != null && Conditions.Read(Amount.Value) != null;

    private Fact<T>? Chosen => _facts.FirstOrDefault(f => f.Name == Fact.Value);

    /// <summary>Picks an answer: one if the condition is met, another if it isn't, and a third if it has a mistake in it.</summary>
    /// <param name="ask">Must leave the prompt to the player, such as <c>EmailReply.Leave</c>.</param>
    public TAnswer Decide<TAnswer>(T about, TAnswer met, TAnswer otherwise, TAnswer ask) => !IsReadable ? ask : Holds(about) ? met : otherwise;

    /// <summary>
    /// Whether the condition is met. Also false if it has a mistake in it, so if you do something else when it isn't met, use
    /// <see cref="Decide{TAnswer}"/> or check <see cref="IsReadable"/>.
    /// </summary>
    public bool Holds(T about)
    {
        if (!IsSet) return true;
        if (Chosen is not { } fact || Conditions.Read(Amount.Value) is not { } amount) return false;
        var now = fact.Value(about);
        return Above.Value ? now >= amount : now <= amount;
    }
}

public static class Conditions
{
    // Commas only between groups of three. Many languages write 0,5 for a half, and dropping that comma would make it ten times as much.
    private static readonly Regex Amount = new(@"^\$?(\d{1,3}(?:,\d{3})+|\d+)(\.\d+)?([KM]?)$", RegexOptions.CultureInvariant);

    /// <summary>Reads "50000", "$50,000", "200K" or "1.5M". Null if it isn't an amount, or could be read in two ways, such as "0,5M".</summary>
    public static long? Read(string? text)
    {
        var parts = Amount.Match((text ?? "").Replace(" ", "").ToUpperInvariant());
        if (!parts.Success) return null;
        var times = parts.Groups[3].Value switch { "K" => 1_000, "M" => 1_000_000, _ => 1 };
        return decimal.TryParse(parts.Groups[1].Value.Replace(",", "") + parts.Groups[2].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
            && number <= (decimal)long.MaxValue / 2 / times ? (long)(number * times) : null;
    }
}
