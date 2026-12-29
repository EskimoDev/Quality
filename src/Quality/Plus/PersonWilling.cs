using System;
using HarmonyLib;
using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

/// <summary>
/// A friend at your club makes somebody more willing to say yes, and a rival less. The game asks for its willingness when it answers an offer and for
/// the scout's words, so both change together.
/// </summary>
internal static partial class PersonCharacter
{
    private static void AttachWilling()
    {
        try
        {
            var willing = AccessTools.Method(typeof(WillingnessCalculator), nameof(WillingnessCalculator.Calculate));
            if (!OtherMods.HasReplaced(willing, "How willing the friends of your players are to join"))
                new Harmony(Id + ".willing").Patch(willing, postfix: new HarmonyMethod(typeof(PersonCharacter), nameof(Willing)));
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not attach the willingness of friends. {e}"); }
    }

    // The game asks for other clubs too, very often, so those go first.
    private static void Willing(DataPlayer __0, DataTeam __1, ref float __result)
    {
        try
        {
            if (__0 == null || __1 == null || !DataTeam.IsOwnedByUser(__1) || !Active || Strongest(__0) is not var (level, _)) return;
            var more = level switch
            {
                Feeling.Best => BestWilling,
                Feeling.Friend => FriendWilling,
                Feeling.Rival when !(Cheats.Loyal && IsWith(__0)) => -RivalWilling,
                _ => 0d
            };
            // A refusal of the game's own stays one.
            if (more != 0d && __result > 0f) __result = (float)Math.Clamp(__result + more, 0d, Math.Max(1d, __result));
        }
        catch (Exception e) { Plugin.Logger.LogError(e); }
    }
}
