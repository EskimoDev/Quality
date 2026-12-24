using System;
using System.Collections.Generic;
using System.Threading;
using BepInEx.Unity.IL2CPP.Hook;
using HarmonyLib;
using UnityEngine;

namespace QualityLib;

/// <summary>Options that reduce waiting while you play.</summary>
public static class Speed
{
    /// <summary>
    /// Remembers how strong a player is while the other clubs do their transfer business. The game works that out many thousands of times
    /// a day for the same players. The answers are forgotten when the step ends, and whenever someone's club, skills or condition change.
    /// </summary>
    public static bool FasterTransferMarket { get; set; }

    /// <summary>Seconds the game waits after each day. It normally waits 1 second, with nothing going on. A longer pause than the game's is ignored.</summary>
    public static float PauseBetweenDays { get; set; } = 1f;

    /// <summary>Goes straight to the main menu when the game starts, without the opening video and notice.</summary>
    public static bool SkipIntro { get; set; }

    /// <summary>Saves on every third ordinary Continue day. A crash or power cut can lose more progress.</summary>
    public static bool FewerAutosaves
    {
        get => _fewerAutosaves;
        set
        {
            if (value) Autosaves.Attach();
            _fewerAutosaves = value;
        }
    }
    private static bool _fewerAutosaves;

    /// <summary>Keeps the result save when starting your watched match or when an automatic result stops a skip.</summary>
    public static bool OneSavePerMatch
    {
        get => _oneSavePerMatch;
        set
        {
            if (value) MatchSaves.Attach();
            _oneSavePerMatch = value;
        }
    }
    private static bool _oneSavePerMatch;

    /// <summary>Opens emails and conversations without drawing the whole list again for each click.</summary>
    public static bool FasterMessages
    {
        get => _fasterMessages;
        set
        {
            if (value) Plugin.Need(Mark("faster Mail and Talk"), typeof(EmailClickPatch), typeof(EmailRowPatch), typeof(EmailViewPatch), typeof(TalkClickPatch), typeof(TalkRowPatch));
            _fasterMessages = value;
        }
    }
    private static bool _fasterMessages;

    /// <summary>Remembers when the game finds no custom portrait or logo. Picture changes and new careers clear remembered misses.</summary>
    public static bool FasterPictures
    {
        get => _fasterPictures;
        set
        {
            if (_fasterPictures == value) return;
            if (value) Plugin.Need(Mark("faster portraits and logos"), typeof(PictureRootsPatch), typeof(PictureFilePatch), typeof(PictureMissPatch));
            _fasterPictures = value;
            if (!value) PictureMissPatch.Reset();
        }
    }
    private static bool _fasterPictures;

    /// <summary>Keeps what trophy boards show of past years, so the game doesn't have to open every old season to draw one.</summary>
    public static bool FasterTrophies
    {
        get => _fasterTrophies;
        set
        {
            if (value) Plugin.Need(Mark("faster trophy boards"), typeof(TrophyBoardPatch), typeof(TrophyPatch), typeof(TrophyLogoPatch));
            _fasterTrophies = value;
        }
    }
    private static bool _fasterTrophies;

    /// <summary>Ranks each team once while Scouting fills its list, instead of again for each of its players, and draws the rows once. Prices stay the same.</summary>
    public static bool FasterScouting
    {
        get => _fasterScouting;
        set
        {
            if (value) ScoutingPrices.Attach();
            if (value) ScoutingRows.Attach();
            _fasterScouting = value;
        }
    }
    private static bool _fasterScouting;

    /// <summary>For tests: works out every remembered answer again, and counts the ones that are different.</summary>
    internal static bool Checking;
    internal static int Remembered, Different;
}

/// <summary>
/// Remembers a player's strength and role ratings. Hooked natively instead of through Harmony, which makes an object for every call:
/// these run millions of times.
/// </summary>
internal static class PlayerPower
{
    private delegate float Calculate(IntPtr player, float multiplier, IntPtr method);
    private delegate float Compute(IntPtr player, int role, IntPtr method);

    // The market runs on a thread of its own. Any other thread always gets the game's own answer.
    [ThreadStatic] private static Dictionary<(IntPtr Player, int Role), float>? _known;
    private const int Overall = -1;

    private static Calculate _calculate = null!;
    private static Compute _compute = null!;
    private static readonly List<INativeDetour> Detours = new(); // Kept, or the hooks would be cleaned up.

    internal static void Attach()
    {
        var power = AccessTools.Method(typeof(DataPlayer), nameof(DataPlayer.CalculatePower), new[] { typeof(float) });
        var rating = AccessTools.Method(typeof(RatingEngine), nameof(RatingEngine.ComputeRating));
        if (Hooks.IsTaken(power, nameof(PlayerPower)) || Hooks.IsTaken(rating, nameof(PlayerPower))) { GameCheck.TakenOver(Mark("faster transfer market"), $"another mod has replaced {Hooks.NameOf(power)} or {Hooks.NameOf(rating)}"); return; }
        Detours.Add(INativeDetour.CreateAndApply<Calculate>(Hooks.Address(power), Power, out _calculate));
        Detours.Add(INativeDetour.CreateAndApply<Compute>(Hooks.Address(rating), Rating, out _compute));
    }

    private static float Power(IntPtr player, float multiplier, IntPtr method)
    {
        if (_known is not { } known || multiplier != 1f) return _calculate(player, multiplier, method);
        if (!known.TryGetValue((player, Overall), out var power)) return known[(player, Overall)] = _calculate(player, multiplier, method);
        return Speed.Checking ? Check(power, _calculate(player, multiplier, method)) : power;
    }

    private static float Rating(IntPtr player, int role, IntPtr method)
    {
        if (_known is not { } known) return _compute(player, role, method);
        if (!known.TryGetValue((player, role), out var rating)) return known[(player, role)] = _compute(player, role, method);
        return Speed.Checking ? Check(rating, _compute(player, role, method)) : rating;
    }

    internal static T Check<T>(T remembered, T real) where T : struct, IEquatable<T>
    {
        Speed.Remembered++;
        if (!real.Equals(remembered)) Speed.Different++;
        return real;
    }

    // Without the hooks that say when somebody gets stronger or weaker, it would remember the wrong strength.
    internal static void Begin() => _known = Speed.FasterTransferMarket && Plugin.IsAttached(typeof(PowerChangedPatch)) ? new(8192) : null;
    internal static void End() => _known = null;
    internal static void Forget() => _known?.Clear();

    /// <summary>Remembers in this list from now on, on this thread only. Returns the one before, to put back afterwards.</summary>
    internal static Dictionary<(IntPtr Player, int Role), float>? Use(Dictionary<(IntPtr Player, int Role), float>? known)
    {
        var before = _known;
        _known = known;
        return before;
    }
}

[HarmonyPatch(typeof(ContractEngine), nameof(ContractEngine.NextDay))]
internal static class TransferDayPatch
{
    [HarmonyPriority(Priority.First)]
    private static void Prefix() => PlayerPower.Begin();
    private static void Finalizer() => PlayerPower.End();
}

/// <summary>Everything that can change how strong someone is while the transfer market runs.</summary>
[HarmonyPatch]
internal static class PowerChangedPatch
{
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods() => new[]
    {
        AccessTools.Method(typeof(DataTeam), nameof(DataTeam.AddUser)),
        AccessTools.Method(typeof(DataTeam), nameof(DataTeam.RemoveUser)),
        AccessTools.Method(typeof(MemberContract), nameof(MemberContract.NewContract)),
        AccessTools.Method(typeof(Attributes), nameof(Attributes.SetValue)),
    };

    private static void Finalizer() => PlayerPower.Forget();
}

/// <summary>Both loops end each day with the same wait.</summary>
internal static class DayPause
{
    internal static void Shorten(Il2CppSystem.Object? current)
    {
        if (Speed.PauseBetweenDays < 1f && current?.TryCast<WaitForSeconds>() is { m_Seconds: 1f } wait) wait.m_Seconds = Math.Max(0f, Speed.PauseBetweenDays);
    }
}

[HarmonyPatch(typeof(CalendarController._NextDayLoop_d__54), nameof(CalendarController._NextDayLoop_d__54.MoveNext))]
internal static class SkipPausePatch
{
    private static void Postfix(CalendarController._NextDayLoop_d__54 __instance) => DayPause.Shorten(__instance.__2__current);
}

[HarmonyPatch(typeof(CalendarController._NextDay_d__53), nameof(CalendarController._NextDay_d__53.MoveNext))]
internal static class DayPausePatch
{
    private static void Postfix(CalendarController._NextDay_d__53 __instance) => DayPause.Shorten(__instance.__2__current);
}

[HarmonyPatch(typeof(IntroView), nameof(IntroView.Start))]
internal static class IntroPatch
{
    private static bool Prefix(IntroView __instance)
    {
        if (!Speed.SkipIntro) return true;
        __instance.GoToMainMenu();
        return false;
    }
}
