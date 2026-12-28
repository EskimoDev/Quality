using System;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Unity.IL2CPP;

namespace QualityLib;

/// <summary>Finds out about other mods, so yours can step aside for them. Add a soft dependency on the other mod, so it is loaded before yours.</summary>
public static class OtherMods
{
    /// <summary>True if a mod with this plugin id is running.</summary>
    public static bool IsLoaded(string id) => IL2CPPChainloader.Instance.Plugins.TryGetValue(id, out var mod) && mod.Instance != null;

    /// <summary>
    /// A running mod's setting as text, or null if the mod or the setting isn't there. Read from its settings file, because some mods don't
    /// use the settings object BepInEx gives them. Mods save a change to that file at once, unless they turn that off.
    /// </summary>
    public static string? Setting(string id, string key)
    {
        var file = Path.Combine(Paths.ConfigPath, id + ".cfg");
        if (!IsLoaded(id) || !File.Exists(file)) return null;
        var line = File.ReadLines(file).FirstOrDefault(l => l.StartsWith(key + " =", StringComparison.Ordinal));
        return line?[(key.Length + 2)..].Trim();
    }

    /// <summary>
    /// True if another mod has replaced this game function with code of its own, outside Harmony. A hook on it too would crash the game, so leave it
    /// alone. The log then says that <paramref name="part"/> is off.
    /// </summary>
    public static bool HasReplaced(System.Reflection.MethodBase method, string part) => Hooks.IsTaken(method, part);

    /// <summary>What the player knows a mod by: the title of its menu page, or else its plugin name.</summary>
    internal static string NameOf(string id) => ModMenu.Pages.Find(p => p.ModId == id)?.Title
        ?? (IL2CPPChainloader.Instance.Plugins.TryGetValue(id, out var mod) ? mod.Metadata.Name : id);
}

/// <summary>
/// Says that a feature of yours does the same as another mod, so yours steps aside while that mod is running. Check <see cref="IsActive"/>
/// where the feature does its work, and show the reason with <see cref="MenuPage.OffWhile"/>.
/// </summary>
public sealed class Conflict
{
    private readonly string _reason;

    /// <param name="otherModId">The other mod's plugin id.</param>
    /// <param name="reason">Finishes the sentence "Off while that mod is installed, because ...", such as "it has price tags of its own".</param>
    public Conflict(string otherModId, string reason) => (OtherModId, _reason) = (otherModId, reason);

    public string OtherModId { get; }

    /// <summary>True while the other mod is running.</summary>
    public bool IsActive => OtherMods.IsLoaded(OtherModId);

    /// <summary>The line the menu shows.</summary>
    public string Text => Say(Plugin.Id);

    /// <param name="modId">The mod that gave the reason, whose language files have it.</param>
    internal string Say(string modId) => T($"Off while {OtherMods.NameOf(OtherModId)} is installed, because {Translations.Of(modId).Text(_reason)}. Your choices here are kept for when it isn't.");
}
