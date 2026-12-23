using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace QualityLib;

/// <summary>Whether QualityLib still fits the game. A game update can move or change what it hooks into.</summary>
public static class GameCheck
{
    /// <summary>The game version this QualityLib was tested on.</summary>
    public const string TestedOn = "1.1.4.8";

    private static readonly SortedDictionary<string, string> Broken = new(), Taken = new(); // The part, and why it is off.

    /// <summary>The version of the game that is running, such as 1.1.4.8.</summary>
    public static string Version => Application.version;

    /// <summary>Parts of QualityLib that are off, because they no longer fit the game or another mod has taken over what they change. Empty when all is well.</summary>
    public static IReadOnlyList<string> PartsOff => Broken.Keys.Union(Taken.Keys).ToList();

    /// <summary>The same parts, each with the first reason it was switched off for.</summary>
    internal static IEnumerable<string> Reasons => Broken.Concat(Taken).Select(off => $"{off.Key}: {off.Value}");

    internal static void Broke(string part, string why) => Broken.TryAdd(part, why);
    internal static void TakenOver(string part, string why) => Taken.TryAdd(part, why);

    /// <summary>Mods the loader left out because they need a newer QualityLib, such as when only Quality's own folder was updated.</summary>
    internal static IReadOnlyList<string> Outdated(IEnumerable<string> errors) =>
        errors.Where(e => e.Contains(Plugin.Id + " ") && e.Contains("incompatible version")).Select(e => Regex.Match(e, @"\[(.+?)\]").Groups[1].Value).Where(name => name != "").Distinct().ToList();

    internal static void FindOutdated()
    {
        var mods = Outdated(IL2CPPChainloader.Instance.DependencyErrors);
        if (mods.Count == 0) return;
        var text = T($"{string.Join(T(" and "), mods)} can't start: QualityLib {Plugin.Version} is too old. Update the QualityLib folder as well.");
        Plugin.Logger.LogError(text);
        Messages.Show(text, 60f, null, null, stay: true);
    }

    /// <summary>A line for the options menu, or null if there is nothing to say.</summary>
    internal static (string Text, bool IsProblem)? Message => Describe(Version, Broken.Keys, Taken.Keys);

    internal static (string Text, bool IsProblem)? Describe(string version, IReadOnlyCollection<string> broken, IReadOnlyCollection<string> taken)
    {
        var updated = version != TestedOn;
        if (broken.Count > 0) return ((updated ? T($"Game version {version} is newer than Quality.") + " " : "") + T($"Not working: {string.Join(", ", broken.Select(T))}"), true);
        if (taken.Count > 0) return (T($"Off, because another mod changes the same thing: {string.Join(", ", taken.Select(T))}"), true);
        return updated ? (T($"Tested on game version {TestedOn}. You have {version}, and every part is still in place."), false) : null;
    }
}
