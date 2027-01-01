using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using HarmonyLib;
using Microsoft.Win32.SafeHandles;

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

    /// <summary>Set to false to leave the file untouched, even after reading it. Keeps the value in memory until the career closes.</summary>
    public bool SaveChanges { get; set; } = true;

    /// <summary>Like Value, but check an existing file before its first read. Return null and leave it alone if rejected or unreadable.</summary>
    public T? ReadIf(Func<JsonElement, bool> accept)
    {
        if (!GameEvents.IsCareerOpen) throw new InvalidOperationException("No career is open. Wait for GameEvents.CareerOpened.");
        if (_career == GameEvents.Career) return _value;
        byte[]? bytes = null;
        try
        {
            bytes = File.ReadAllBytes(FilePath);
            using var json = JsonDocument.Parse(bytes);
            if (!accept(json.RootElement)) return null;
            var value = json.RootElement.Deserialize<T>(Format);
            if (value == null) return null;
            (_value, _career) = (value, GameEvents.Career);
            return value;
        }
        catch (Exception e) when (bytes == null && e is FileNotFoundException or DirectoryNotFoundException)
        {
            (_value, _career) = (new T(), GameEvents.Career);
            return _value;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"Could not read {typeof(T).Name}. Its file is unchanged. {e}");
            return null;
        }
    }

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
    private protected override byte[]? Bytes => SaveChanges && _value != null && _career == GameEvents.Career ? JsonSerializer.SerializeToUtf8Bytes(_value, Format) : null;

    private protected override void Close() => (_value, _career) = (null, -1);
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

    /// <summary>Lets go of the data. It is read from the file again when a career needs it.</summary>
    private protected abstract void Close();

    /// <summary>Call it once <see cref="GameEvents.Career"/> has changed. From then on nothing of the career before is saved, so nothing is lost here.</summary>
    internal static void CloseAll()
    {
        foreach (var file in All) file.Close();
    }

    internal string FilePath => Path.Combine(BackupStorage.GetSlotPath(SlotController.CurrentSlot), Folder, _modId + ".json");

    private protected TData? Read<TData>() where TData : class
    {
        var file = FilePath;
        if (!File.Exists(file)) return null;
        try { return JsonSerializer.Deserialize<TData>(File.ReadAllBytes(file), Format); }
        catch (Exception e)
        {
            // The next save would write over it, so keep what is there.
            var kept = file + ".unreadable";
            File.Copy(file, kept, true);
            kept = Path.GetFileName(kept);
            Plugin.Logger.LogError($"{_modId}: the data in this career could not be read, so it starts empty. The old file is kept as {kept}. {e}");
            Messages.Show(T($"A mod's data in this career could not be read, so it starts empty. The old file is kept as {kept}."), 15f, null, null, true);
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

/// <summary>
/// The game puts a backup back one file at a time, and stops at the first it can't replace. That would leave half of the old career and half of
/// the new one, so while another program holds a mod's file, the backup isn't touched and the player hears why.
/// </summary>
[HarmonyPatch(typeof(SlotController), nameof(SlotController.Restore))]
internal static class RestorePatch
{
    private const uint Delete = 0x00010000; // What the game needs to replace or remove a file. .NET can't ask for it.
    private const int SharingViolation = 32;

    private static bool Prefix(string? slotId, ref bool __result)
    {
        try
        {
            SaveWriter.WaitForPendingSave(); // It writes these files last.
            var folder = Path.Combine(BackupStorage.GetSlotPath(slotId), CareerFile.Folder);
            if (!Directory.Exists(folder) || Array.Find(Directory.GetFiles(folder), IsHeld) is not { } held) return true;
            var file = Path.GetFileName(held);
            Plugin.Logger.LogWarning($"The backup was not restored, because another program is using {file}.");
            Messages.Show(T($"The backup was not restored, and nothing in this career has changed. Another program is using {file}. Close that program or wait a moment, then try again."), 15f, null, null, true);
            __result = false;
            return false;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Could not check the mods' files before going back to a backup. {e}");
            return true;
        }
    }

    private static bool IsHeld(string path)
    {
        if (path.EndsWith(".temp")) return false; // The game leaves these alone.
        using var handle = CreateFileW(path, Delete, FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero, FileMode.Open, 0, IntPtr.Zero);
        return handle.IsInvalid && Marshal.GetLastWin32Error() == SharingViolation;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share, IntPtr security, FileMode mode, uint flags, IntPtr template);
}
