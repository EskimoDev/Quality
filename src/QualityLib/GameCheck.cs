using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace QualityLib;

/// <summary>Whether QualityLib still fits the game. A game update can move or change what it hooks into.</summary>
public static class GameCheck
{
    /// <summary>The game version this QualityLib was tested on.</summary>
    public const string TestedOn = "1.1.4.8";

    private static readonly SortedSet<string> Broken = new(), Taken = new();

    /// <summary>The version of the game that is running, such as 1.1.4.8.</summary>
    public static string Version => Application.version;

    /// <summary>Parts of QualityLib that are off, because they no longer fit the game or another mod has taken over what they change. Empty when all is well.</summary>
    public static IReadOnlyList<string> PartsOff => Broken.Union(Taken).ToList();

    internal static void Broke(string part) => Broken.Add(part);
    internal static void TakenOver(string part) => Taken.Add(part);

    /// <summary>A line for the options menu, or null if there is nothing to say.</summary>
    internal static (string Text, bool IsProblem)? Message => Describe(Version, Broken, Taken);

    internal static (string Text, bool IsProblem)? Describe(string version, IReadOnlyCollection<string> broken, IReadOnlyCollection<string> taken)
    {
        var updated = version != TestedOn;
        if (broken.Count > 0) return ($"{(updated ? $"Game version {version} is newer than Quality. " : "")}Not working: {string.Join(", ", broken)}", true);
        if (taken.Count > 0) return ($"Off, because another mod changes the same thing: {string.Join(", ", taken)}", true);
        return updated ? ($"Tested on game version {TestedOn}. You have {version}, and every part is still in place.", false) : null;
    }
}
