using System;
using System.Linq;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("QualityLib.TestTools")]

namespace QualityLib;

/// <summary>Shared pieces for Esports Manager 2026 mods. Depend on it with [BepInDependency(QualityLib.Plugin.Id)].</summary>
[BepInPlugin(Id, "QualityLib", Version)]
public sealed class Plugin : BasePlugin
{
    public const string Id = "eskimodev.qualitylib";
    public const string Version = "0.8.0";

    internal static ManualLogSource Logger = null!;

    /// <summary>Parts that could not be attached, after a game update or because another mod has taken over that part of the game.</summary>
    internal static readonly System.Collections.Generic.List<string> Broken = new();

    public override void Load()
    {
        Logger = Log;
        var harmony = new Harmony(Id);
        // Patched one by one, so a game update that breaks one part leaves the others working.
        Patch(harmony, typeof(DayCheckPatch));
        Patch(harmony, typeof(ContinueLockPatch));
        Patch(harmony, typeof(SettingsPatch));
        Patch(harmony, typeof(RankingPatch));
        Patch(harmony, typeof(RankingDonePatch));
        Patch(harmony, typeof(InvitePatch));
        Patch(harmony, typeof(SkipLimitPatch));
        Patch(harmony, typeof(DayBegunPatch));
        Patch(harmony, typeof(FramePatch));
        Patch(harmony, typeof(MatchResultPatch));
        Patch(harmony, typeof(LiveShotPatch));
        Patch(harmony, typeof(LiveAimPatch));
        Patch(harmony, typeof(OfferReplyPatch));
        Patch(harmony, typeof(RefusalPatch));
        Patch(harmony, typeof(SniperCoverPatch));
        Patch(harmony, typeof(ValuePatch));
        Patch(harmony, typeof(SaleDayPatch));
        Patch(harmony, typeof(NewClubPatch));
        Patch(harmony, typeof(SaleDemandPatch));
        Patch(harmony, typeof(SponsorReplyPatch));
        Patch(harmony, typeof(InjuryPatch));
        Patch(harmony, typeof(MoralePatch));
        Patch(harmony, typeof(DemandsPatch));
        Patch(harmony, typeof(TransferRequestPatch));
        Patch(harmony, typeof(ScoutGatePatch));
        Patch(harmony, typeof(ScoutListPatch));
        Patch(harmony, typeof(CohesionPatch));
        Patch(harmony, typeof(ShopLockPatch));
        Patch(harmony, typeof(CartTotalPatch));
        Patch(harmony, typeof(PurchasePatch));
        Patch(harmony, typeof(PaymentPatch));
    }

    private static void Patch(Harmony harmony, Type type)
    {
        try
        {
            var free = Hooks.Targets(type).Where(method => !Hooks.IsTaken(method, type.Name)).ToList();
            foreach (var method in free) harmony.Patch(method, Hooks.Part(type, "Prefix"), Hooks.Part(type, "Postfix"), finalizer: Hooks.Part(type, "Finalizer"));
            if (free.Count > 0) Logger.LogInfo($"{type.Name} ready.");
            else Broken.Add(type.Name);
        }
        catch (Exception e)
        {
            Broken.Add(type.Name);
            Logger.LogError($"{type.Name} could not be applied, probably after a game update: {e}");
        }
    }
}
