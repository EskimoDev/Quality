using System;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;

namespace QualityLib;

/// <summary>Shared pieces for Esports Manager 2026 mods. Depend on it with [BepInDependency(QualityLib.Plugin.Id)].</summary>
[BepInPlugin(Id, "QualityLib", Version)]
public sealed class Plugin : BasePlugin
{
    public const string Id = "eskimodev.qualitylib";
    public const string Version = "0.4.0";

    internal static ManualLogSource Logger = null!;

    public override void Load()
    {
        Logger = Log;
        var harmony = new Harmony(Id);
        // Patched one by one, so a game update that breaks one part leaves the others working.
        Patch(harmony, typeof(DayCheckPatch));
        Patch(harmony, typeof(ContinueLockPatch));
        Patch(harmony, typeof(SettingsPatch));
        Patch(harmony, typeof(RankingPatch));
        Patch(harmony, typeof(InvitePatch));
    }

    private static void Patch(Harmony harmony, Type type)
    {
        try { harmony.CreateClassProcessor(type).Patch(); Logger.LogInfo($"{type.Name} ready."); }
        catch (Exception e) { Logger.LogError($"{type.Name} could not be applied, probably after a game update: {e}"); }
    }
}
