using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using HarmonyLib;
using Il2CppInterop.Common;

namespace QualityLib;

/// <summary>
/// Finds out what a patch changes, and whether that is safe. Harmony lets several mods change one function, but it doesn't know about mods
/// that write a jump into the game's code themselves. Hooking such a function again damages the other mod's code, and the game crashes the
/// next time it is called. So those are left alone.
/// </summary>
internal static class Hooks
{
    private static readonly Lazy<(long Start, long End)> Game = new(() =>
    {
        using var process = Process.GetCurrentProcess();
        var module = process.Modules.Cast<ProcessModule>().First(m => m.ModuleName == "GameAssembly.dll");
        return (module.BaseAddress.ToInt64(), module.BaseAddress.ToInt64() + module.ModuleMemorySize);
    });

    internal static IReadOnlyList<MethodBase> Targets(Type patch)
    {
        if (patch.GetMethod("TargetMethods", AccessTools.all) is { } list) return ((IEnumerable<MethodBase>)list.Invoke(null, null)!).ToList();
        var target = HarmonyMethodExtensions.GetMergedFromType(patch);
        return new[] { AccessTools.DeclaredMethod(target.declaringType, target.methodName, target.argumentTypes) ?? throw new MissingMethodException(target.declaringType?.Name, target.methodName) };
    }

    internal static HarmonyMethod? Part(Type patch, string name) => patch.GetMethod(name, AccessTools.all) is { } method ? new HarmonyMethod(method) : null;

    internal static bool IsTaken(MethodBase method, string patch)
    {
        if (Harmony.GetPatchInfo(method) != null || !LeavesTheGame(method)) return false;
        Plugin.Logger.LogWarning($"{patch} is off: another mod has replaced {NameOf(method)}, and changing it too would crash the game.");
        return true;
    }

    internal static string NameOf(MethodBase method) => $"{method.DeclaringType?.Name}.{method.Name}";

    /// <summary>The game functions that more than one mod changes, or every changed function whose name contains the text. Quality and its parts count as one mod.</summary>
    internal static IEnumerable<string> Changed(string text = "")
    {
        foreach (var method in Harmony.GetAllPatchedMethods().OrderBy(m => m.FullDescription()).ToList())
        {
            var hooks = Harmony.GetPatchInfo(method);
            var name = NameOf(method);
            var shared = hooks.Owners.Select(o => o.StartsWith("eskimodev.") ? "eskimodev" : o).Distinct().Count() > 1;
            if (text == "" ? !shared : !name.Contains(text, StringComparison.OrdinalIgnoreCase)) continue;
            string List(string kind, IEnumerable<Patch> list) => string.Concat(list.Select(h => $"; {kind} {h.owner} ({h.priority})"));
            yield return $"{name}{List("before", hooks.Prefixes)}{List("after", hooks.Postfixes)}{List("rewritten by", hooks.Transpilers)}{List("finally", hooks.Finalizers)}";
        }
    }

    /// <summary>True if another mod has changed the function, through Harmony or with a jump of its own.</summary>
    internal static bool IsChangedByOthers(MethodBase method) =>
        Harmony.GetPatchInfo(method) is { } hooks ? hooks.Owners.Any(owner => owner != Plugin.Id) : LeavesTheGame(method);

    /// <summary>Where the function is in memory, or zero. The generated class keeps a pointer to the game's own record of it, which starts with that.</summary>
    internal static IntPtr Address(MethodBase method) =>
        Il2CppInteropUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(method)?.GetValue(null) is IntPtr info && info != IntPtr.Zero ? Marshal.ReadIntPtr(info) : IntPtr.Zero;

    /// <summary>True if the function starts with a jump to code outside the game.</summary>
    private static bool LeavesTheGame(MethodBase method)
    {
        var address = Address(method).ToInt64();
        if (address == 0) return false;
        for (var jumps = 0; jumps < 4; jumps++)
        {
            if (address < Game.Value.Start || address >= Game.Value.End) return true;
            byte At(int offset) => Marshal.ReadByte((IntPtr)(address + offset));
            if (At(0) == 0xE9) address += 5 + Marshal.ReadInt32((IntPtr)(address + 1)); // jmp to a nearby address
            else if (At(0) == 0xFF && At(1) == 0x25) address = Marshal.ReadInt64((IntPtr)(address + 6 + Marshal.ReadInt32((IntPtr)(address + 2)))); // jmp to a stored address
            else if (At(0) == 0x48 && At(1) == 0xB8 && At(10) == 0xFF && At(11) == 0xE0) address = Marshal.ReadInt64((IntPtr)(address + 2)); // mov rax, address; jmp rax
            else if (At(0) == 0x49 && At(1) == 0xBB && At(10) == 0x41 && At(11) == 0xFF && At(12) == 0xE3) address = Marshal.ReadInt64((IntPtr)(address + 2)); // mov r11, address; jmp r11
            else return false;
        }
        return false;
    }
}
