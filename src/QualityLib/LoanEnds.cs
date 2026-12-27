using System;
using HarmonyLib;

namespace QualityLib;

/// <summary>The last day of a player's loan, just before the game sends them back.</summary>
public static class LoanEnds
{
    /// <summary>
    /// Raised on the day the game really ends a loan, also if it held it back for a tournament. To keep the player where they are, give them a full-time
    /// contract at that team now and return true. Without one they go back as usual, whatever you return. Runs on the game's day thread.
    /// </summary>
    public static event Func<DataPlayer, bool>? Ending
    {
        add { Plugin.Need(Mark("the last day of a loan"), typeof(LoanEndPatch)); _ending += value; }
        remove => _ending -= value;
    }
    private static Func<DataPlayer, bool>? _ending;

    /// <summary>True if the game could be changed for <see cref="Ending"/>. Check after subscribing.</summary>
    public static bool CanKeep => Plugin.IsAttached(typeof(LoanEndPatch));

    /// <summary>Goes by the contract the player has afterwards. Someone who was signed must not lose that contract, even if the mod failed after it.</summary>
    internal static bool Stays(DataPlayer player)
    {
        var team = player.TeamId;
        if (_ending == null || string.IsNullOrEmpty(team)) return false;
        Ask.Any(_ending, player);
        return player.TeamId == team && player.Contract is { IsContract: true, TypeContract: TypeContract.FULLTIME } contract
            && contract.EndDate.Ticks > GlobalValues.CurrentDate.Ticks;
    }
}

/// <summary>The game takes the player out of the team first and then looks for the parent club, so this has to come before all of it.</summary>
[HarmonyPatch(typeof(ContractEngine), nameof(ContractEngine.EndContract))]
internal static class LoanEndPatch
{
    private static bool Prefix(DataUser user, DepartureReason reason)
    {
        try
        {
            return reason != DepartureReason.ContractExpired || !GameEvents.IsCareerOpen
                || user?.TryCast<DataPlayer>() is not { Contract: { IsContract: true, TypeContract: TypeContract.LOAN } } player || !LoanEnds.Stays(player);
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Could not ask about the end of a loan: {e}");
            return true;
        }
    }
}
