using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace QualityLib;

/// <summary>Protects the people at the player's own club. Each event is asked about the main team and the academy separately.</summary>
public static class People
{
    /// <summary>Return true to stop a team's players and staff from getting injured or ill.</summary>
    public static event Func<DataTeam, bool>? NeverInjured
    {
        add { Plugin.Need(Mark("no injuries"), typeof(InjuryPatch)); _neverInjured += value; }
        remove => _neverInjured -= value;
    }
    private static Func<DataTeam, bool>? _neverInjured;

    /// <summary>Return true to stop a team's morale from dropping, which is also what leads to burnout.</summary>
    public static event Func<DataTeam, bool>? MoraleHeld
    {
        add { Plugin.Need(Mark("best morale"), typeof(MoralePatch)); _moraleHeld += value; }
        remove => _moraleHeld -= value;
    }
    private static Func<DataTeam, bool>? _moraleHeld;

    /// <summary>Return true to stop a team's players asking for a transfer, more playing time or a higher wage.</summary>
    public static event Func<DataTeam, bool>? NeverUnsettled
    {
        add { Plugin.Need(Mark("loyal players"), typeof(DemandsPatch), typeof(TransferRequestPatch)); _neverUnsettled += value; }
        remove => _neverUnsettled -= value;
    }
    private static Func<DataTeam, bool>? _neverUnsettled;

    /// <summary>
    /// Has a player ask to leave, as the game's own transfer requests do. The wish ends by itself after these days. False if they already want to
    /// leave, or if <see cref="NeverUnsettled"/> stops it.
    /// </summary>
    /// <param name="reason">One of the game's own.</param>
    public static bool AskToLeave(DataPlayer player, int days, TransferRequestReason reason)
    {
        // The game never takes back WantsTransfer. An old wish is only over by its date.
        if (player.WantsTransfer && player.WantsTransferExpiry.Ticks >= GlobalValues.CurrentDate.Date.Ticks || Safely(() => IsNeverUnsettled(player.TeamId))) return false;
        // AITransferRequestPass has no function of its own for this. It sets the same three.
        (player.WantsTransfer, player.WantsTransferExpiry, player.WantsTransferReason) = (true, GlobalValues.CurrentDate.Date.AddDays(days), reason);
        return true;
    }

    /// <summary>Return true to have a team's players understand each other perfectly, whatever languages they speak.</summary>
    public static event Func<DataTeam, bool>? FullCohesion
    {
        add { Plugin.Need(Mark("full language cohesion"), typeof(CohesionPatch)); _fullCohesion += value; }
        remove => _fullCohesion -= value;
    }
    private static Func<DataTeam, bool>? _fullCohesion;

    /// <summary>Return true to show every skill of every player, whatever your scout's level.</summary>
    public static event Func<bool>? FullyScouted
    {
        add { Plugin.Need(Mark("every player's skills"), typeof(ScoutGatePatch), typeof(ScoutListPatch)); _fullyScouted += value; }
        remove => _fullyScouted -= value;
    }
    private static Func<bool>? _fullyScouted;

    private static (long Day, IntPtr Club, Dictionary<IntPtr, DataTeam> Owners) _morale = (0, IntPtr.Zero, new());

    internal static bool IsNeverInjured(DataUser user) => _neverInjured != null && Own(user.TeamId) is { } team && Ask.Any(_neverInjured, team);

    internal static bool IsNeverUnsettled(string? teamId) => _neverUnsettled != null && Own(teamId) is { } team && Ask.Any(_neverUnsettled, team);

    internal static bool IsFullCohesion(string? teamId) => _fullCohesion != null && Own(teamId) is { } team && Ask.Any(_fullCohesion, team);

    internal static bool IsFullyScouted => Ask.Any(_fullyScouted);

    internal static void ContractChanged(Signing signing)
    {
        if (_moraleHeld != null && (Own(signing.From?.Id) != null || Own(signing.To?.Id) != null)) _morale.Club = IntPtr.Zero;
    }

    /// <summary>
    /// A morale record doesn't know whose it is, so look the club's own up each day and after a contract changes.
    /// Loading a career makes new records, even on the same date, so the club itself is part of the check.
    /// </summary>
    internal static bool IsMoraleHeld(MentalStatus morale)
    {
        if (_moraleHeld == null || GlobalValues.DataTeam == null) return false;
        var day = GlobalValues.CurrentDate.Date.Ticks;
        var known = _morale;
        var club = GlobalValues.DataTeam.Pointer;
        if (known.Day != day || known.Club != club) _morale = known = (day, club, OwnMorale());
        return known.Owners.TryGetValue(morale.Pointer, out var team) && Ask.Any(_moraleHeld, team);
    }

    private static Dictionary<IntPtr, DataTeam> OwnMorale()
    {
        var owners = new Dictionary<IntPtr, DataTeam>();
        foreach (var team in new[] { GlobalValues.DataTeam, GlobalValues.DataTeam.GetAcademyTeam() }.Where(t => t != null))
            foreach (var member in team.GetAllMembers().Snapshot())
                if (member?.MentalStatus != null) owners[member.MentalStatus.Pointer] = team;
        return owners;
    }

    private static DataTeam? Own(string? teamId)
    {
        var club = GlobalValues.DataTeam;
        if (club == null || string.IsNullOrEmpty(teamId)) return null;
        if (club.Id == teamId) return club;
        var academy = club.GetAcademyTeam();
        return academy?.Id == teamId ? academy : null;
    }

    internal static bool Safely(Func<bool> ask)
    {
        try { return ask(); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check the club's people: {e}"); return false; }
    }
}

[HarmonyPatch(typeof(UserEventEngine), nameof(UserEventEngine.TryStartUserClubSpell))]
internal static class InjuryPatch
{
    private static bool Prefix(DataUser user, ref bool __result)
    {
        if (!People.Safely(() => People.IsNeverInjured(user))) return true;
        __result = false;
        return false;
    }
}

[HarmonyPatch(typeof(MentalStatus), nameof(MentalStatus.ShiftStatus), typeof(int), typeof(MentalChangeReason))]
internal static class MoralePatch
{
    private static bool Prefix(MentalStatus __instance, int delta) => delta >= 0 || !People.Safely(() => People.IsMoraleHeld(__instance));
}

/// <summary>
/// Wage demands, complaints about sitting on the bench and what follows from ignoring them.
/// The matching functions in UserEventEngine are compiled into their caller, so patching those does nothing.
/// </summary>
[HarmonyPatch]
internal static class DemandsPatch
{
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods() => new (Type, string)[]
    {
        (typeof(TransferTriggerEngine), nameof(TransferTriggerEngine.CheckWageDemands)),
        (typeof(TransferTriggerEngine), nameof(TransferTriggerEngine.CheckBenchSitting)),
        (typeof(TransferTriggerEngine), nameof(TransferTriggerEngine.CheckIgnoredWageDemandPenalties)),
        (typeof(TransferTriggerEngine), nameof(TransferTriggerEngine.TickBenchRestlessnessWeekly)),
    }.Select(m => (System.Reflection.MethodBase)AccessTools.Method(m.Item1, m.Item2));

    private static bool Prefix(DataTeam team) => !People.Safely(() => People.IsNeverUnsettled(team?.Id));
}

[HarmonyPatch(typeof(TransferTriggerEngine), nameof(TransferTriggerEngine.CheckTransferRequest))]
internal static class TransferRequestPatch
{
    private static bool Prefix(DataPlayer player, ref TransferRequestReason __result)
    {
        if (!People.Safely(() => People.IsNeverUnsettled(player?.TeamId))) return true;
        __result = TransferRequestReason.None;
        return false;
    }
}

[HarmonyPatch(typeof(LanguageCohesion), nameof(LanguageCohesion.Calculate), typeof(Il2CppSystem.Collections.Generic.IEnumerable<DataPlayer>))]
internal static class CohesionPatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(Il2CppSystem.Collections.Generic.IEnumerable<DataPlayer> players, ref float __result)
    {
        if (__result >= 1f) return;
        var full = People.Safely(() => players?.TryCast<Il2CppSystem.Collections.Generic.List<DataPlayer>>() is { Count: > 0 } list && People.IsFullCohesion(list[0]?.TeamId));
        if (full) __result = 1f;
    }
}

[HarmonyPatch(typeof(ScoutAttributeGate), nameof(ScoutAttributeGate.For))]
internal static class ScoutGatePatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(ref ScoutAttributeGate __result)
    {
        if (People.IsFullyScouted) __result = ScoutAttributeGate.Open;
    }
}

/// <summary>The scouting list also leaves people out when the scout isn't good enough to have found them.</summary>
[HarmonyPatch(typeof(ScoutingVisibility), nameof(ScoutingVisibility.IsHiddenFromScout))]
internal static class ScoutListPatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(ref bool __result)
    {
        if (__result && People.IsFullyScouted) __result = false;
    }
}
