using System;
using System.Linq;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("QualityLib.TestTools")]

namespace QualityLib;

/// <summary>Shared pieces for Esports Manager 2026 mods. Depend on it with [BepInDependency(QualityLib.Plugin.Id, QualityLib.Plugin.ThisOrNewer)].</summary>
[BepInPlugin(Id, "QualityLib", Version)]
public sealed partial class Plugin : BasePlugin
{
    public const string Id = "eskimodev.qualitylib";

    /// <summary>
    /// For your dependency on QualityLib. It is filled in when you build, so your mod asks for the version you built with or a newer one. The
    /// loader then leaves your mod out and says so, instead of letting it fail halfway. A version without "&gt;=" would accept only that one.
    /// </summary>
    public const string ThisOrNewer = ">=" + Version;

    internal static ManualLogSource Logger = null!;
    private static readonly Harmony Harmony = new(Id);
    private static readonly System.Collections.Generic.HashSet<Type> Attached = new();

    private static readonly System.Collections.Generic.HashSet<Type> Complete = new();

    /// <summary>True if everything this patch needs could be changed.</summary>
    internal static bool IsAttached(Type patch) => Complete.Contains(patch);

    public override void Load()
    {
        Logger = Log;
        Ui.Safely("the order of the mods", () => ModOrder.Load(Config));
        IL2CPPChainloader.Instance.Finished += () => Ui.Safely("the versions of other mods", GameCheck.FindOutdated);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        // Patched one by one, so a game update that breaks one part leaves the others working. Changes that only cheats need are left for Need.
        Patch(typeof(DayCheckPatch), Mark("automatic answers"));
        Patch(typeof(ContinueLockPatch), Mark("automatic answers"));
        Patch(typeof(ContinueSquadPatch), Mark("automatic answers after squad changes"));
        GameEvents.CareerOpened += DayAdvance.WatchBudgets;
        GameEvents.CareerOpened += Native.Retry;
        Translations.Changed += ScreenButtons.Refresh;
        Translations.Changed += HomePanels.Refresh;
        Translations.Changed += TeamButtons.Refresh;
        Translations.Changed += PlayerTabs.Rename;
        Translations.Changed += ModPages.Rename;
        Patch(typeof(SettingsPatch), Mark("the button on the Settings page"));
        Patch(typeof(SettingsButton), Mark("the button on the Settings page"));
        Patch(typeof(EscapePatch), Mark("Escape in the options menu"));
        Patch(typeof(SkipLimitPatch), Mark("longer skips"));
        Patch(typeof(PageHistoryPatch), Mark("longer skips"));
        AcademyClosingPatch.Attach();
        Patch(typeof(TournamentMvpGoalPatch), Mark("sponsor goals"));
        Patch(typeof(DayBegunPatch), Mark("things done each new day"));
        GameEvents.CareerOpened += Later.FindQueue;
        DayAdvance.After(Id, Later.RunDue);
        DayAdvance.After(Id, MissedNotices.NewDay);
        Patch(typeof(FramePatch), Mark("hotkeys and screen buttons"));
        Patch(typeof(MatchFinishedPatch), Mark("match events for mods"));
        Patch(typeof(SignedPatch), Mark("signing events for mods"));
        LoanContractDates.Attach();
        RetiringNotice.Attach();
        Patch(typeof(AcademyPromises), Mark("the question about promises before a move to the academy"));
        ClosedOffers.Attach();
        Patch(typeof(SaveStartedPatch), Mark("saved data for mods"));
        Patch(typeof(SaveWrittenPatch), Mark("saved data for mods"));
        Patch(typeof(BackupPatch), Mark("saved data for mods"));
        Patch(typeof(RestorePatch), Mark("saved data for mods"));
        Patch(typeof(TransferDayPatch), Mark("faster transfer market"));
        Patch(typeof(PowerChangedPatch), Mark("faster transfer market"));
        Patch(typeof(SkipPausePatch), Mark("shorter pause between days"));
        Patch(typeof(DayPausePatch), Mark("shorter pause between days"));
        Patch(typeof(IntroPatch), Mark("skipping the intro"));
        Patch(typeof(PlayerLabelsPatch), Mark("the HLTV-style rating"));
        Patch(typeof(ListLabelsPatch), Mark("the HLTV-style rating"));
        try { PlayerPower.Attach(); }
        catch (Exception e) { GameCheck.Broke(Mark("faster transfer market"), $"PlayerPower: {e.Message}"); Logger.LogError($"PlayerPower could not be attached: {e}"); }
        Logger.LogInfo($"Everything attached in {watch.ElapsedMilliseconds} ms.");
    }

    /// <summary>Attaches changes the first time a mod asks for them, so the game runs untouched for everyone who doesn't use them.</summary>
    internal static void Need(string part, params Type[] patches)
    {
        foreach (var patch in patches)
            if (Attached.Add(patch)) Patch(patch, part);
    }

    /// <param name="part">What stops working without it, in the player's words.</param>
    private static void Patch(Type type, string part)
    {
        try
        {
            var targets = Hooks.Targets(type);
            var free = targets.Where(method => !Hooks.IsTaken(method, type.Name)).ToList();
            foreach (var method in free) Harmony.Patch(method, Hooks.Part(type, "Prefix"), Hooks.Part(type, "Postfix"), finalizer: Hooks.Part(type, "Finalizer"));
            if (free.Count == targets.Count) Complete.Add(type);
            if (free.Count > 0) Logger.LogInfo($"{type.Name} ready.");
            else GameCheck.TakenOver(part, $"another mod has replaced {string.Join(", ", targets.Select(Hooks.NameOf))}");
        }
        catch (Exception e)
        {
            GameCheck.Broke(part, $"{type.Name}: {e.GetBaseException().Message}");
            Logger.LogError($"{type.Name} could not be applied, probably after a game update: {e}");
        }
    }
}
