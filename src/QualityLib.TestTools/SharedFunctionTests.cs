using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Functions of the game that two mods change. Nothing here goes by the name of a mod, so it holds for any of them.</summary>
internal static class SharedFunctionTests
{
    private const string Quality = "eskimodev.quality", Part = "a part of the tests";

    internal static void Register() => Tests.Register("library: a function with a jump of its own is left alone", Quality, LeftAlone);

    /// <summary>
    /// Quality's faster transfer market writes a jump into CalculatePower without Harmony, just as another mod can. A patch that comes later
    /// must stay off it, and still work beside another one on a function that is only changed through Harmony.
    /// </summary>
    private static IEnumerable<Wait> LeftAlone()
    {
        var player = BuiltInCommands.Player();
        var before = player.CalculatePower(1f);
        Check(before > 0f, "the player has no strength, so this proves nothing");
        try
        {
            QualityLib.Plugin.Need(Part, typeof(LatePowerPatch), typeof(LateButtonPatch));

            LatePowerPatch.Calls = LateButtonPatch.Calls = 0;
            Same(before, player.CalculatePower(1f), "the player's strength");
            Same(0, LatePowerPatch.Calls, "calls seen by a patch on the function with a jump");

            CalendarController.Instance.SetButtonActive(false);
            Same(1, LateButtonPatch.Calls, "calls seen by a patch on the shared function");
            Check(!Situation.ContinueIsUsable, "Continue was unlocked although no prompt was waiting");
        }
        finally
        {
            CalendarController.Instance.SetButtonActive(true);
            // The part is off on purpose. Another test checks that no part is.
            ((SortedDictionary<string, string>)AccessTools.Field(typeof(GameCheck), "Taken").GetValue(null)!).Remove(Part);
        }
        return Enumerable.Empty<Wait>();
    }
}

[HarmonyPatch(typeof(DataPlayer), nameof(DataPlayer.CalculatePower), typeof(float))]
internal static class LatePowerPatch
{
    internal static int Calls;
    private static void Postfix() => Calls++;
}

[HarmonyPatch(typeof(CalendarController), nameof(CalendarController.SetButtonActive))]
internal static class LateButtonPatch
{
    internal static int Calls;
    private static void Postfix() => Calls++;
}
