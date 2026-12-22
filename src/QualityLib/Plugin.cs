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
    public const string Version = "0.9.0";

    internal static ManualLogSource Logger = null!;

    public override void Load()
    {
        Logger = Log;
        var harmony = new Harmony(Id);
        // Patched one by one, so a game update that breaks one part leaves the others working.
        Patch(harmony, typeof(DayCheckPatch), "automatic answers");
        Patch(harmony, typeof(ContinueLockPatch), "automatic answers");
        Patch(harmony, typeof(SettingsPatch), "the button on the Settings page");
        Patch(harmony, typeof(RankingPatch), "ranking points");
        Patch(harmony, typeof(RankingDonePatch), "ranking points");
        Patch(harmony, typeof(InvitePatch), "invitations to every tournament");
        Patch(harmony, typeof(SkipLimitPatch), "longer skips");
        Patch(harmony, typeof(DayBegunPatch), "things done each new day");
        Patch(harmony, typeof(FramePatch), "hotkeys and screen buttons");
        Patch(harmony, typeof(MatchFinishedPatch), "match events for mods");
        Patch(harmony, typeof(SignedPatch), "signing events for mods");
        Patch(harmony, typeof(SaveStartedPatch), "saved data for mods");
        Patch(harmony, typeof(SaveWrittenPatch), "saved data for mods");
        Patch(harmony, typeof(MatchResultPatch), "match results");
        Patch(harmony, typeof(LiveShotPatch), "results of watched matches");
        Patch(harmony, typeof(LiveAimPatch), "results of watched matches");
        Patch(harmony, typeof(OfferReplyPatch), "offers always accepted");
        Patch(harmony, typeof(RefusalPatch), "offers always accepted");
        Patch(harmony, typeof(SniperCoverPatch), "offers always accepted");
        Patch(harmony, typeof(ValuePatch), "offers always accepted");
        Patch(harmony, typeof(SaleDayPatch), "offers always accepted");
        Patch(harmony, typeof(NewClubPatch), "offers always accepted");
        Patch(harmony, typeof(SaleDemandPatch), "offers always accepted");
        Patch(harmony, typeof(SponsorReplyPatch), "sponsors always sign");
        Patch(harmony, typeof(InjuryPatch), "no injuries");
        Patch(harmony, typeof(MoralePatch), "best morale");
        Patch(harmony, typeof(DemandsPatch), "loyal players");
        Patch(harmony, typeof(TransferRequestPatch), "loyal players");
        Patch(harmony, typeof(ScoutGatePatch), "every player's skills");
        Patch(harmony, typeof(ScoutListPatch), "every player's skills");
        Patch(harmony, typeof(CohesionPatch), "full language cohesion");
        Patch(harmony, typeof(ShopLockPatch), "unlocking the shop");
        Patch(harmony, typeof(CartTotalPatch), "free shop");
        Patch(harmony, typeof(PurchasePatch), "free shop");
        Patch(harmony, typeof(PaymentPatch), "free shop");
    }

    /// <param name="part">What stops working without it, in the player's words.</param>
    private static void Patch(Harmony harmony, Type type, string part)
    {
        try
        {
            var free = Hooks.Targets(type).Where(method => !Hooks.IsTaken(method, type.Name)).ToList();
            foreach (var method in free) harmony.Patch(method, Hooks.Part(type, "Prefix"), Hooks.Part(type, "Postfix"), finalizer: Hooks.Part(type, "Finalizer"));
            if (free.Count > 0) Logger.LogInfo($"{type.Name} ready.");
            else GameCheck.TakenOver(part);
        }
        catch (Exception e)
        {
            GameCheck.Broke(part);
            Logger.LogError($"{type.Name} could not be applied, probably after a game update: {e}");
        }
    }
}
