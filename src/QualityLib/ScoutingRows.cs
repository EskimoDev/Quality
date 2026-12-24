using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Unity.IL2CPP.Hook;
using HarmonyLib;

namespace QualityLib;

/// <summary>
/// When Scouting fills its list, setting the number of players already draws the rows, and the page then draws the same rows again. This
/// leaves out the first of the two. Page buttons draw outside of that and stay as they are.
/// Hooked natively: players and staff share one generic function, and an error in it still reaches the game.
/// </summary>
internal static class ScoutingRows
{
    private static readonly string Part = Mark("faster Scouting");

    private delegate void OnPage(IntPtr page, IntPtr method);
    private delegate void SetTotal(IntPtr pagination, int total, byte force, IntPtr method); // The game's bool is one byte.

    private static OnPage _refresh = null!, _renew = null!;
    private static SetTotal _setTotal = null!;
    private static readonly List<INativeDetour> Detours = new(); // Kept, or the hooks would be cleaned up.
    private static bool _tried;

    private static IntPtr _filling; // The page that is filling its list.
    private static bool _counting; // It is setting the number of players.
    private static IntPtr _leftOut; // What the game passed to the drawing that was left out, until the rows are drawn after all.

    internal static void Attach()
    {
        if (_tried) return;
        _tried = true;
        try
        {
            var refresh = AccessTools.DeclaredMethod(typeof(MemberScouting<DataPlayer>), nameof(MemberScouting<DataPlayer>.Refresh));
            var renew = AccessTools.DeclaredMethod(typeof(MemberScouting<DataPlayer>), nameof(MemberScouting<DataPlayer>.Renew));
            var total = AccessTools.DeclaredMethod(typeof(Pagination), nameof(Pagination.SetTotalItems));
            var all = new MethodBase[] { refresh, renew, total };
            if (all.Any(m => m == null || Hooks.Address(m) == IntPtr.Zero)) throw new MissingMethodException("a function of the page wasn't found");
            if (all.FirstOrDefault(m => Hooks.IsTaken(m, nameof(ScoutingRows))) is { } taken) { GameCheck.TakenOver(Part, $"another mod has replaced {Hooks.NameOf(taken)}"); return; }
            // Renew goes last, because the other two do nothing without it.
            Detours.Add(INativeDetour.CreateAndApply<OnPage>(Hooks.Address(refresh), Refresh, out _refresh));
            Detours.Add(INativeDetour.CreateAndApply<SetTotal>(Hooks.Address(total), SetTotalItems, out _setTotal));
            Detours.Add(INativeDetour.CreateAndApply<OnPage>(Hooks.Address(renew), Renew, out _renew));
        }
        catch (Exception e) { GameCheck.Broke(Part, $"{nameof(ScoutingRows)}: {e.Message}"); Plugin.Logger.LogWarning($"{nameof(ScoutingRows)} could not be attached, so Scouting draws its rows as before: {e}"); }
    }

    private static void Renew(IntPtr page, IntPtr method)
    {
        if (!Speed.FasterScouting || _filling != IntPtr.Zero) { _renew(page, method); return; }
        (_filling, _leftOut) = (page, IntPtr.Zero);
        try { _renew(page, method); }
        finally
        {
            _filling = IntPtr.Zero;
            // In the tutorial the game only draws once, while it sets the number. The same goes for an error before the second time.
            if (_leftOut != IntPtr.Zero) Draw(page);
        }
    }

    private static void Draw(IntPtr page)
    {
        try { _refresh(page, _leftOut); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not draw the rows in Scouting: {e}"); }
        finally { _leftOut = IntPtr.Zero; }
    }

    private static void SetTotalItems(IntPtr pagination, int total, byte force, IntPtr method)
    {
        _counting = _filling != IntPtr.Zero;
        try { _setTotal(pagination, total, force, method); }
        finally { _counting = false; }
    }

    private static void Refresh(IntPtr page, IntPtr method)
    {
        if (page == _filling)
        {
            _leftOut = _counting ? method : IntPtr.Zero;
            if (_counting) return;
        }
        _refresh(page, method);
    }
}
