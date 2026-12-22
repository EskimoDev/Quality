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
}
