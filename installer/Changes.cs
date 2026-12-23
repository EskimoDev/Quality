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

    /// <summary>A folder for downloads and for the old files. Gone when the installer is done.</summary>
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
        if (File.Exists(file)) File.Copy(file, saved = Path.Combine(Temporary, "old" + _files.Count));
        if (saved != null)
        {
            File.SetAttributes(file, FileAttributes.Normal);
            File.Delete(file);
        }
        _files.Add((file, saved));
    }

    private void MakeFolder(string folder)
    {
        if (Directory.Exists(folder)) return;
        MakeFolder(Path.GetDirectoryName(folder)!);
        Directory.CreateDirectory(folder);
        _folders.Add(folder);
    }

    /// <summary>Puts every file back. Returns the ones that couldn't be.</summary>
    public List<string> Undo()
    {
        var failed = new List<string>();
        foreach (var (file, saved) in Enumerable.Reverse(_files))
        {
            try
            {
                if (saved == null) { if (File.Exists(file)) File.Delete(file); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.Copy(saved, file, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { failed.Add(file); }
        }
        foreach (var folder in Enumerable.Reverse(_folders)) RemoveIfEmpty(folder);
        _files.Clear();
        return failed;
    }

    public static void RemoveIfEmpty(string folder)
    {
        try { if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // An empty folder left behind does no harm.
    }

    public void Dispose()
    {
        try { Directory.Delete(Temporary, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // Windows clears its temporary folder itself.
    }
}
