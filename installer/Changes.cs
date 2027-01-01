using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace QualityInstaller;

/// <summary>Changes files and remembers how they were, so a failure halfway can put everything back.</summary>
internal sealed class Changes : IDisposable
{
    private readonly List<(string File, string? Saved)> _files = new();
    private readonly List<string> _folders = new();

    private bool _keep;

    /// <summary>A folder for downloads and for the old files. Gone when the installer is done, unless something couldn't be put back.</summary>
    public string Temporary { get; } = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "Quality-installer-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Write(string file, byte[] content)
    {
        if (File.Exists(file) && File.ReadAllBytes(file).SequenceEqual(content)) return;
        MakeFolder(Path.GetDirectoryName(file)!);
        var fresh = file + ".new";
        try
        {
            File.WriteAllBytes(fresh, content);
            Remove(file); // A new file, never new content in the old one: mod managers can share that with their own copy.
            File.Move(fresh, file);
        }
        finally { File.Delete(fresh); }
    }

    public void Remove(string file)
    {
        string? saved = null;
        if (File.Exists(file)) File.Copy(file, saved = Path.Combine(Temporary, $"{_files.Count} {Path.GetFileName(file)}")); // With its name, in case the player has to put it back.
        if (saved != null) Delete(file);
        _files.Add((file, saved));
    }

    private static void Delete(string file)
    {
        File.SetAttributes(file, FileAttributes.Normal); // Windows doesn't delete a read-only file.
        File.Delete(file);
    }

    private void MakeFolder(string folder)
    {
        if (Directory.Exists(folder)) return;
        MakeFolder(Path.GetDirectoryName(folder)!);
        Directory.CreateDirectory(folder);
        _folders.Add(folder);
    }

    /// <summary>Puts every file back. Returns the ones that couldn't be, and then keeps the temporary folder with the old ones.</summary>
    public List<string> Undo()
    {
        var failed = new List<string>();
        foreach (var (file, saved) in Enumerable.Reverse(_files))
        {
            failed.Remove(file); // A file can be in the list twice, and only the last step counts.
            try
            {
                if (File.Exists(file)) Delete(file);
                if (saved == null) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.Move(saved, file); // Not a copy: the drive may be full. If this fails, the saved file is still there.
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { failed.Add(file); }
        }
        foreach (var folder in Enumerable.Reverse(_folders)) RemoveIfEmpty(folder);
        _files.Clear();
        _keep = failed.Count > 0;
        return failed;
    }

    public static void RemoveIfEmpty(string folder)
    {
        try { if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // An empty folder left behind does no harm.
    }

    public void Dispose()
    {
        if (_keep) return;
        try { Directory.Delete(Temporary, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // Windows clears its temporary folder itself.
    }
}
