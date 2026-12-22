using System;
using System.IO;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Task = Il2CppSystem.Threading.Tasks.Task;

namespace QualityLib.TestTools;

/// <summary>
/// For mod authors, in a separate copy of the game. Runs commands and tests from BepInEx/test-commands.txt without mouse or keyboard,
/// and keeps that copy's saves in its own TestSaves folder. Do not install it in the game you play.
/// </summary>
[BepInPlugin(Id, "QualityLib.TestTools", QualityLib.Plugin.Version)]
[BepInDependency(QualityLib.Plugin.Id)]
public sealed class Plugin : BasePlugin
{
    public const string Id = "eskimodev.qualitylib.testtools";
    internal static ManualLogSource Logger = null!;

    public override void Load()
    {
        Logger = Log;
        var harmony = new Harmony(Id);
        if (!SeparateSaves.Apply(harmony))
        {
            Logger.LogError("Could not separate the saves, so the game is closing to protect the real ones.");
            UnityEngine.Application.Quit();
            return;
        }
        BuiltInCommands.Register();
        CheatCommands.Register();
        if (Config.Bind("Test tools", "ShowDemoPage", true, "Adds a page with one of every menu control. Turn it off for pictures of the menu.").Value) DemoPage.Add(Config);
        Errors.Watch();
        QualityTests.Register();
        harmony.CreateClassProcessor(typeof(Runner)).Patch();
        Logger.LogInfo("Ready.");
    }
}

/// <summary>Points the game's save folder at TestSaves and switches off its cloud sync, which uploads and deletes by itself.</summary>
internal static class SeparateSaves
{
    internal static readonly string Folder = Path.Combine(Paths.GameRootPath, "TestSaves");

    internal static bool Apply(Harmony harmony)
    {
        try
        {
            Directory.CreateDirectory(Path.Combine(Folder, "Save"));
            harmony.Patch(AccessTools.PropertyGetter(typeof(UnityEngine.Application), nameof(UnityEngine.Application.persistentDataPath)),
                prefix: new HarmonyMethod(typeof(SeparateSaves), nameof(UseFolder)));
            foreach (var name in new[] { "RunAsync", "PassAsync" })
                harmony.Patch(AccessTools.Method(typeof(CloudSync), name), prefix: new HarmonyMethod(typeof(SeparateSaves), nameof(SkipSync)));

            // Set directly too, in case the game had already worked them out.
            var save = Path.Combine(Folder, "Save");
            MessagePackStorage.PATH = save;
            JSONStorage.PATH = save;
            Plugin.Logger.LogInfo($"Saves are kept in {MessagePackStorage.PATH}");
            return UnityEngine.Application.persistentDataPath == Folder && MessagePackStorage.PATH == save && JSONStorage.PATH == save;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError(e);
            return false;
        }
    }

    private static bool UseFolder(ref string __result)
    {
        __result = Folder;
        return false;
    }

    private static bool SkipSync(ref Task __result)
    {
        __result = Task.CompletedTask;
        return false;
    }
}
