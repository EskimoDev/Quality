using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace QualityLib;

public static class AcademyRules
{
    /// <summary>Return true to let players of any age move or sign for the user's academy.</summary>
    public static event Func<bool>? AnyAge
    {
        add
        {
            Plugin.Need(Mark("academy at any age"), typeof(AcademyAgePatch), typeof(AcademyButtonPatch), typeof(AcademyMovePatch),
                typeof(AcademyMarketPatch), typeof(AcademyOfferPatch), typeof(AcademyRefusalPatch));
            _anyAge += value;
        }
        remove => _anyAge -= value;
    }
    private static Func<bool>? _anyAge;

    /// <summary>
    /// Return true for a player who may have a contract at the user's academy at any age. Only the age limit in contract offers changes. The button on
    /// Squad and the players a search finds for the academy stay as they are.
    /// </summary>
    public static event Func<DataPlayer, bool>? MayJoin
    {
        add
        {
            Plugin.Need(Mark("academy at any age"), typeof(AcademyOfferPatch), typeof(AcademyRefusalPatch));
            _mayJoin += value;
        }
        remove => _mayJoin -= value;
    }
    private static Func<DataPlayer, bool>? _mayJoin;

    /// <summary>
    /// The question the button on Squad asks before the academy, which names the promises a move there cancels. Call it before you move someone
    /// yourself. True if it is open now, and then your action runs after Yes. False if there is nothing to ask, so go on at once.
    /// </summary>
    public static bool AskAboutPromises(DataPlayer player, Action move) => AcademyPromises.Ask(player, move);

    internal static bool AllowsAnyAge => Ask.Any(_anyAge);
    internal static bool Allows(DataPlayer player) => AllowsAnyAge || Ask.Any(_mayJoin, player);
}

/// <summary>CanSendToAcademy is inlined in all three places. Only the age read for this card changes.
/// The game still counts pending moves, checks room and handles tournaments and holidays.</summary>
internal static class AcademyAgePatch
{
    [ThreadStatic] internal static IntPtr Checking;

    private static IEnumerable<MethodBase> TargetMethods() => new[] { AccessTools.PropertyGetter(typeof(DataUser), nameof(DataUser.Age)) };

    private static void Postfix(DataUser __instance, ref int __result)
    {
        if (Checking == IntPtr.Zero) return;
        try
        {
            if (__instance.Pointer != Checking) return;
            Checking = IntPtr.Zero; // Stop before MovePlayerToAcademy changes clubs.
            if (__result >= 24) __result = 23;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check a squad player's age: {e}"); }
    }
}

internal static class AcademyButtonPatch
{
    private static IEnumerable<MethodBase> TargetMethods() => new[]
    {
        AccessTools.Method(typeof(PlayerSquadCard), nameof(PlayerSquadCard.Init)),
        AccessTools.Method(typeof(PlayerSquadCard), nameof(PlayerSquadCard.CanSendToAcademy)),
    };

    private static void Prefix(DataPlayer player, bool isOurTeam, out IntPtr __state)
    {
        __state = AcademyAgePatch.Checking;
        AcademyAgePatch.Checking = IntPtr.Zero;
        try
        {
            if (isOurTeam && AcademyRules.AllowsAnyAge) AcademyAgePatch.Checking = player?.Pointer ?? IntPtr.Zero;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check the academy button: {e}"); }
    }

    private static void Finalizer(IntPtr __state) => AcademyAgePatch.Checking = __state;
}

internal static class AcademyMovePatch
{
    private static IEnumerable<MethodBase> TargetMethods() => new[]
    {
        AccessTools.Method(typeof(PlayerSquadCard), nameof(PlayerSquadCard.HasAcademyRoomNow)),
        AccessTools.Method(typeof(PlayerSquadCard), nameof(PlayerSquadCard.MovePlayerToAcademy)),
    };

    private static void Prefix(PlayerSquadCard __instance, out IntPtr __state)
    {
        __state = AcademyAgePatch.Checking;
        AcademyAgePatch.Checking = IntPtr.Zero;
        try
        {
            if (__instance._isOurTeam && AcademyRules.AllowsAnyAge) AcademyAgePatch.Checking = __instance._player?.Pointer ?? IntPtr.Zero;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check an academy move: {e}"); }
    }

    private static void Finalizer(IntPtr __state) => AcademyAgePatch.Checking = __state;
}

[HarmonyPatch(typeof(AiMarketRules), nameof(AiMarketRules.AiAcademyAgeCompatible))]
internal static class AcademyMarketPatch
{
    private static void Postfix(DataUser player, DataTeam team, ref bool __result)
    {
        if (!__result && player != null && People.Safely(() => DataTeam.IsUserAcademy(team) && AcademyRules.AllowsAnyAge)) __result = true;
    }
}

/// <summary>The transfer window and both sends go through RefusesAcademyDestination. A contract reply
/// asks the same question directly. AI recruitment also asks it, outside these two calls.</summary>
internal static class AcademyOfferPatch
{
    [ThreadStatic] internal static bool Answering;

    private static IEnumerable<MethodBase> TargetMethods() => new[]
    {
        AccessTools.Method(typeof(ContractEngine), nameof(ContractEngine.RefusesAcademyDestination)),
        AccessTools.Method(typeof(OfferResponseEngine), nameof(OfferResponseEngine.CreateSigningContractEmail)),
    };

    private static void Prefix(out bool __state)
    {
        __state = Answering;
        Answering = true;
    }

    private static void Finalizer(bool __state) => Answering = __state;
}

[HarmonyPatch(typeof(WillingnessCalculator), nameof(WillingnessCalculator.RefusesAcademyOutright))]
internal static class AcademyRefusalPatch
{
    private static void Postfix(DataPlayer player, ref bool __result)
    {
        if (__result && AcademyOfferPatch.Answering && player != null && AcademyRules.Allows(player)) __result = false;
    }
}
