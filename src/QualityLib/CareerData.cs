using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using HarmonyLib;

namespace QualityLib;

/// <summary>
/// Keeps a mod's own data with each career. Make one when your mod loads, then read and change <see cref="Value"/> while a career is open.
/// It is written whenever the game saves, next to that save, so it matches the career. The game's backups include it.
/// </summary>
/// <typeparam name="T">A class with public properties or fields that can be written as JSON. Use ids for players and teams, not the game's objects.</typeparam>
public sealed class CareerData<T> : CareerFile where T : class, new()
{
    private T? _value;
    private int _career = -1;

    /// <param name="modId">Your plugin's id. It is also the file's name.</param>
    public CareerData(string modId) : base(modId) { }

    /// <summary>This career's data, or a new <typeparamref name="T"/> if it has none yet. Throws if no career is open.</summary>
    public T Value
    {
        get
        {
            if (!GameEvents.IsCareerOpen) throw new InvalidOperationException("No career is open. Wait for GameEvents.CareerOpened.");
            if (_career != GameEvents.Career) (_value, _career) = (Read<T>() ?? new T(), GameEvents.Career);
            return _value!;
        }
    }

    // Data nobody has looked at since the career was opened can't have changed, so the file is left as it is.
    private protected override byte[]? Bytes => _value != null && _career == GameEvents.Career ? JsonSerializer.SerializeToUtf8Bytes(_value, Format) : null;
}

/// <summary>What every <see cref="CareerData{T}"/> has in common.</summary>
public abstract class CareerFile
{
    internal const string Folder = "Mods";
    private protected static readonly JsonSerializerOptions Format = new() { WriteIndented = true, IncludeFields = true };
    private static readonly List<CareerFile> All = new();

    private readonly string _modId;

    private protected CareerFile(string modId)
    {
        if (string.IsNullOrWhiteSpace(modId) || modId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new ArgumentException("Pass your plugin's id.", nameof(modId));
        if (All.Exists(file => string.Equals(file._modId, modId, StringComparison.OrdinalIgnoreCase))) throw new ArgumentException($"{modId} already has data for each career. Put everything in one class.", nameof(modId));
        _modId = modId;
        All.Add(this);
    }

    private protected abstract byte[]? Bytes { get; }

    internal string FilePath => Path.Combine(BackupStorage.GetSlotPath(SlotController.CurrentSlot), Folder, _modId + ".json");

    private protected TData? Read<TData>() where TData : class
    {
        var file = FilePath;
        if (!File.Exists(file)) return null;
        try { return JsonSerializer.Deserialize<TData>(File.ReadAllBytes(file), Format); }
        catch (Exception e)
        {
            // The next save would write over it, so keep what is there.
            File.Copy(file, file + ".unreadable", true);
            Plugin.Logger.LogError($"{_modId}: the data in this career could not be read, so it starts empty. The old file is kept as {Path.GetFileName(file)}.unreadable. {e}");
            return null;
        }
    }

    /// <summary>What every mod's data looks like now.</summary>
    internal static List<(string Path, byte[] Bytes)> Copy(out bool complete)
    {
        complete = true;
        var copies = new List<(string, byte[])>();
        foreach (var file in All)
        {
            try { if (file.Bytes is { } bytes) copies.Add((file.FilePath, bytes)); }
            catch (Exception e) { complete = false; Plugin.Logger.LogError($"{file._modId}: its data was left out of this save. {e}"); }
        }
        return copies;
    }

    internal static bool Write(string path, byte[] bytes)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path + ".temp", bytes); // The game leaves this ending out of its backups.
            File.Move(path + ".temp", path, true);
            return true;
        }
        catch (Exception e) { Plugin.Logger.LogError($"{Path.GetFileName(path)} could not be saved. The career itself was. {e}"); return false; }
    }
}

/// <summary>
/// The data is copied when a save starts, and written once the game has written its own files. It never goes into the game's save, so nothing
/// a mod does here can stop a career from being saved.
/// </summary>
[HarmonyPatch(typeof(SaveWriter), nameof(SaveWriter.Enqueue))]
internal static class SaveStartedPatch
{
    internal static readonly ConcurrentDictionary<IntPtr, (List<(string Path, byte[] Bytes)> Copies, Autosaves.Deferred? Deferred)> Waiting = new();

    private static void Prefix(SaveWriter.Job? job)
    {
        if (job == null || !GameEvents.IsCareerOpen) return;
        // An earlier save can still be on its way, so its data stays. A failed one leaves its data behind, and that goes when there are many.
        if (Waiting.Count > 8) Waiting.Clear();
        var deferred = Autosaves.ForSave();
        var copies = CareerFile.Copy(out var complete);
        if (!complete) deferred = null;
        if (copies.Count > 0 || deferred != null) Waiting[job.Pointer] = (copies, deferred);
        else Waiting.TryRemove(job.Pointer, out _);
    }
}

/// <summary>
/// Runs on the game's own save thread, and writes only if everything before it was written. SaveWriter.Write, which this calls, must stay
/// unpatched: the loader swallows an error in a patched function. The game needs that error to tell the player, and to save the same matches
/// again next time.
/// </summary>
[HarmonyPatch(typeof(SaveWriter), nameof(SaveWriter.Run))]
internal static class SaveWrittenPatch
{
    private static void Postfix(SaveWriter.Job? job, bool __runOriginal)
    {
        // Looked at first: the game keeps the error here only until its main thread hears of it, which can be right now.
        var failed = SaveWriter._failure != null;
        if (job == null || !SaveStartedPatch.Waiting.TryRemove(job.Pointer, out var save) || !__runOriginal || failed) return;
        var complete = true;
        foreach (var (path, bytes) in save.Copies) complete &= CareerFile.Write(path, bytes);
        if (complete && save.Deferred != null) Autosaves.Written(save.Deferred);
    }
}

/// <summary>
/// The game copies the career's folder to its backups before each save, and one file it can't read stops the whole save. That must never be a mod's
/// file, so while another program holds one, it's left out of the backup.
/// </summary>
[HarmonyPatch(typeof(BackupStorage), nameof(BackupStorage.IsSameFile))]
internal static class BackupPatch
{
    private static bool Prefix(string? __0, ref bool __result)
    {
        try
        {
            if (__0 == null || Path.GetFileName(Path.GetDirectoryName(__0)) != CareerFile.Folder) return true;
            using var file = new FileStream(__0, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return true;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"{Path.GetFileName(__0)} is left out of this backup, because it can't be read: {e.Message}");
            __result = true; // The game doesn't copy a file that hasn't changed.
            return false;
        }
    }
}
