using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using DG.Tweening.Core;
using HarmonyLib;

namespace QualityLib.TestTools;

/// <summary>Commands for BepInEx/test-commands.txt, one per line. Results go to BepInEx/LogOutput.log.</summary>
public static class TestCommands
{
    internal static readonly SortedDictionary<string, (string Help, Action<string[]> Run)> All = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Adds a command your own tests can use. The words after its name are passed in.</summary>
    public static void Register(string name, string help, Action<string[]> run) => All[name] = (help, run);

    /// <summary>Writes a result line.</summary>
    public static void Print(string line) => Plugin.Logger.LogInfo("  " + line);

    internal static void Run(string line)
    {
        var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return;
        Plugin.Logger.LogInfo("> " + line);
        if (!All.TryGetValue(words[0], out var command)) { Plugin.Logger.LogWarning("  Unknown command. Try help."); return; }
        try { command.Run(words[1..]); }
        catch (Exception e) { Plugin.Logger.LogError($"  {words[0]} failed: {e}"); }
    }
}

/// <summary>Reads the command file on the game's main thread. DOTween's own updater is always running, so it does the ticking.</summary>
[HarmonyPatch(typeof(DOTweenComponent), "Update")]
internal static class CommandFile
{
    private static readonly string Name = Path.Combine(Paths.BepInExRootPath, "test-commands.txt");
    private static int _frame;

    private static void Postfix()
    {
        if (++_frame % 20 != 0 || !File.Exists(Name)) return;
        string[] lines;
        try { lines = File.ReadAllLines(Name); File.Delete(Name); }
        catch (IOException) { return; } // Still being written. Picked up on a later frame.
        foreach (var line in lines) TestCommands.Run(line.Trim());
    }
}
