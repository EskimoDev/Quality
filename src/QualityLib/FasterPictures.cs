using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace QualityLib;

[HarmonyPatch(typeof(CustomAssetOverride), nameof(CustomAssetOverride.TryLoadOverride))]
internal static class PictureMissPatch
{
    private record struct Lookup(ImageLoaderType Type, string Key, string? Surname, string? Role);

    private static readonly object Gate = new();
    private static readonly HashSet<Lookup> Missing = new();
    private static readonly List<FileSystemWatcher> Watchers = new();
    private static readonly char[] PathSeparators = { '/', '\\', ':' };
    private static long _retryAt, _expiresAt;
    private static int _revision;
    private static bool _watching;

    // For tests, how many times the game could leave out a disk search.
    internal static int Kept { get; private set; }

    static PictureMissPatch() => GameEvents.CareerOpened += Forget;

    private static bool Prefix(ImageLoaderType type, string? key, string? surname, string? staffRole, ref Sprite? sprite,
        ref bool __result, out (int Revision, int Files)? __state)
    {
        __state = null;
        if (__result) return true; // Another mod has already found a picture, so leave it.
        if (!Speed.FasterPictures || string.IsNullOrEmpty(key) || type is not (ImageLoaderType.PLAYER or ImageLoaderType.STAFF or ImageLoaderType.TEAM or ImageLoaderType.TOURNAMENT)) return true;
        try
        {
            if (!Plugin.IsAttached(typeof(PictureRootsPatch)) || !Plugin.IsAttached(typeof(PictureFilePatch))) return true;
            // Only remember searches that stay inside the watched folders.
            if (key.IndexOfAny(PathSeparators) >= 0 || surname?.IndexOfAny(PathSeparators) >= 0
                || staffRole?.IndexOfAny(PathSeparators) >= 0 || staffRole?.StartsWith('.') == true) return true;

            lock (Gate)
            {
                var now = Environment.TickCount64;
                if (!_watching && !WatchRoots(now)) return true;
                if (now >= _expiresAt)
                {
                    Forget();
                    _expiresAt = now + 10_000; // Search again even if the filesystem missed a change.
                }
                if (!Missing.Contains(new(type, key, surname, staffRole)))
                {
                    __state = (_revision, PictureFilePatch.Reads);
                    return true;
                }
                Kept++;
                sprite = null;
                __result = false;
                return false;
            }
        }
        catch (Exception e) { Failed(e); return true; }
    }

    private static void Postfix(ImageLoaderType type, string key, string? surname, string? staffRole, bool __result,
        bool __runOriginal, (int Revision, int Files)? __state)
    {
        if (!__runOriginal || __result || __state is not { } search || search.Files != PictureFilePatch.Reads) return;
        try
        {
            lock (Gate)
            {
                if (search.Revision != _revision) return;
                if (Missing.Count >= 32768) Missing.Clear();
                Missing.Add(new(type, key, surname, staffRole));
            }
        }
        catch (Exception e) { Failed(e); }
    }

    private static bool WatchRoots(long now)
    {
        if (now < _retryAt) return false;
        _retryAt = now + 1000;
        var roots = new HashSet<string>(StringComparer.Ordinal) { CustomAssetOverride.Root };
        foreach (var root in CustomAssetOverride._extraRoots) roots.Add(root);
        foreach (var root in roots)
            if (!Path.IsPathFullyQualified(root) || !Directory.Exists(root)) return false;

        foreach (var root in roots)
        {
            var watcher = new FileSystemWatcher(root)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Attributes | NotifyFilters.Security,
            };
            Watchers.Add(watcher);
            watcher.Created += (_, _) => Forget();
            watcher.Changed += (_, _) => Forget();
            watcher.Deleted += (_, _) => Forget();
            watcher.Renamed += (_, _) => Forget();
            watcher.Error += (_, error) =>
            {
                // Too many changes at once, such as a copied picture pack. The watcher itself carries on.
                if (error.GetException() is InternalBufferOverflowException) Forget();
                else Failed(error.GetException());
            };
            watcher.EnableRaisingEvents = true;
        }
        return _watching = true;
    }

    private static void Forget()
    {
        lock (Gate) { _revision++; Missing.Clear(); }
    }

    internal static void Reset() => Ui.Safely("resetting the custom picture search", () => Reset(0));

    private static void Reset(long retryAt)
    {
        lock (Gate)
        {
            Forget();
            _watching = false;
            _retryAt = retryAt;
            foreach (var watcher in Watchers) watcher.Dispose();
            Watchers.Clear();
        }
    }

    private static void Failed(Exception e)
    {
        Plugin.Logger.LogError($"Could not remember custom picture searches: {e}");
        Ui.Safely("stopping the custom picture search cache", () => Reset(long.MaxValue));
    }
}

[HarmonyPatch]
internal static class PictureRootsPatch
{
    private static IEnumerable<MethodBase> TargetMethods() => new[]
    {
        // SetExtraRoots calls ClearCache after swapping in the Workshop folders and before notifying the UI.
        AccessTools.Method(typeof(CustomAssetOverride), nameof(CustomAssetOverride.ClearCache)),
        AccessTools.Method(typeof(CustomAssetOverride), nameof(CustomAssetOverride.SetRootForTesting)),
        AccessTools.Method(typeof(ImportQueue), nameof(ImportQueue.ResetAllData)),
    };

    private static void Prefix() { if (Speed.FasterPictures) PictureMissPatch.Reset(); }
}

[HarmonyPatch(typeof(CustomAssetOverride), nameof(CustomAssetOverride.GetOrLoadTexture))]
internal static class PictureFilePatch
{
    // The game calls this only after finding a file. A failed read or decode should be tried again.
    [ThreadStatic] internal static int Reads;
    private static void Prefix() { if (Speed.FasterPictures) Reads++; }
}
