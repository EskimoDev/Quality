using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace QualityInstaller;

/// <summary>Installs, updates and removes Quality. Knows nothing about saves, and never touches another mod or its settings.</summary>
internal sealed class Setup
{
    private readonly Game _game;
    private readonly Action<int> _progress;
    private readonly List<string> _done = new();

    /// <param name="progress">Gets the percentage of a download.</param>
    public Setup(Game game, Action<int> progress) => (_game, _progress) = (game, progress);

    /// <summary>What was done, a line for each thing. Empty if it failed, because then everything was put back.</summary>
    public IReadOnlyList<string> Done => _done;

    private void Say(string line) => _done.Add(line);

    public static string Version { get; } = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;

    /// <summary>Quality's files, which are inside this installer.</summary>
    private static Dictionary<string, byte[]> Package()
    {
        using var zip = new ZipArchive(Assembly.GetExecutingAssembly().GetManifestResourceStream("Quality.zip")!);
        return Read(zip);
    }

    private static Dictionary<string, byte[]> Read(ZipArchive zip) => zip.Entries.Where(entry => !entry.FullName.EndsWith("/")).ToDictionary(entry => entry.FullName.Replace('\\', '/'), entry =>
    {
        using var from = entry.Open();
        using var to = new MemoryStream();
        from.CopyTo(to);
        return to.ToArray();
    });

    private IEnumerable<string> Ours => Package().Keys.Where(Game.IsOurs).Concat(_game.Recorded).Append(Game.Record).Distinct(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<string> OtherMods => _game.OtherMods(Ours);

    /// <summary>Why ModKit can't be removed, or null if it can.</summary>
    public string? KeepsModKit => _game.Loader switch
    {
        Loader.None => "EM26 ModKit isn't installed.",
        Loader.Other => "This mod loader isn't EM26 ModKit 2.3.0 or newer, so remove it by hand if you want to.",
        _ => OtherMods.Count > 0 ? $"Other mods need it: {Names(OtherMods)}." : null,
    };

    private static string Names(IReadOnlyCollection<string> files) =>
        string.Join(", ", files.Take(4).Select(Path.GetFileNameWithoutExtension)) + (files.Count > 4 ? $" and {files.Count - 4} more" : "");

    /// <param name="replaceLoader">Whether the player agreed to put ModKit over an older or different mod loader.</param>
    /// <param name="besideIamgri">Whether the player agreed to have Quality and the iamgri mod together.</param>
    public void Install(bool replaceLoader, bool besideIamgri) => Run(changes =>
    {
        if (_game.HasIamgri && !besideIamgri) throw new Problem("The iamgri mod is in the game folder. Using it together with Quality isn't supported, because they do many of the same things. Remove that mod first, or add --beside-iamgri to go on anyway.");
        var (loader, before) = (_game.Loader, _game.Quality);
        if (loader == Loader.ModKit) Say($"EM26 ModKit {_game.ModKitVersion} was already there and stays as it is.");
        else if (loader == Loader.Other && !replaceLoader) throw new Problem($"There is another mod loader in the game folder. Quality needs EM26 ModKit {ModKit.Version}, which has to replace it.");
        else InstallModKit(changes, loader);

        var package = Package();
        if (_game.Library is { } library && Game.IsNewer(library, Version))
        {
            foreach (var file in package.Keys.Where(file => file.StartsWith(Game.LibraryFolder + "/")).ToList()) package.Remove(file);
            Say($"Kept QualityLib {library}, which is newer than the one in this installer.");
        }
        foreach (var old in _game.Recorded.Where(file => !package.ContainsKey(file) && !file.StartsWith(Game.LibraryFolder + "/", StringComparison.OrdinalIgnoreCase))) changes.Remove(_game.At(old));
        foreach (var file in package) changes.Write(_game.At(file.Key), file.Value);
        changes.Write(_game.At(Game.Record), Encoding.UTF8.GetBytes(string.Join("\r\n", package.Keys.OrderBy(file => file, StringComparer.Ordinal)) + "\r\n"));

        Say(before == null ? $"Installed Quality {Version}." : before == Version ? $"Installed Quality {Version} again." : $"Changed Quality from {before} to {Version}. Your options are kept.");
        foreach (var stray in _game.Strays()) Say($"Careful: there is another copy at {stray}. Delete it, or the game may load that one.");
    });

    private void InstallModKit(Changes changes, Loader before)
    {
        using var zip = ZipFile.OpenRead(ModKit.Fetch(changes.Temporary, Say, _progress));
        var note = "";
        foreach (var file in Read(zip))
        {
            var target = _game.At(file.Key);
            if (file.Key.StartsWith("BepInEx/config/", StringComparison.OrdinalIgnoreCase) && File.Exists(target))
            {
                var mine = File.ReadAllBytes(target);
                if (LibrariesIn(mine) == LibrariesIn(file.Value)) { note = " Its settings are kept."; continue; }
                changes.Write(target + ".old", mine); // Settings from another loader don't know ModKit's own Unity files, and then the game's first start fails.
                note = " Its settings are new, and the old ones are in BepInEx\\config\\BepInEx.cfg.old.";
            }
            changes.Write(target, file.Value);
        }
        Say(before switch
        {
            Loader.None => $"Installed EM26 ModKit {ModKit.Version}.",
            Loader.Damaged => $"Some files of EM26 ModKit were missing. Repaired it with version {ModKit.Version}.",
            _ => $"Replaced the mod loader with EM26 ModKit {ModKit.Version}. Your other mods stay.",
        } + note);
    }

    private static string LibrariesIn(byte[] settings) => Regex.Match(Encoding.UTF8.GetString(settings), @"^UnityBaseLibrariesSource\s*=\s*(\S*)", RegexOptions.Multiline).Groups[1].Value;

    public void Uninstall(bool deleteOptions, bool removeModKit)
    {
        var generated = new List<string>();
        Run(changes =>
        {
            if (_game.Quality == null && _game.Library == null && !removeModKit) throw new Problem("Quality isn't installed in this folder.");
            if (removeModKit && KeepsModKit is { } reason) throw new Problem("EM26 ModKit can't be removed. " + reason);

            var users = OtherMods.Where(mod => !Game.IsIamgri(mod) && _game.UsesLibrary(mod)).ToList(); // The iamgri mod's files are never opened.
            var ours = Ours.Where(file => users.Count == 0 || !file.StartsWith(Game.LibraryFolder + "/", StringComparison.OrdinalIgnoreCase)).ToList();
            var had = _game.Quality;
            foreach (var file in ours) changes.Remove(_game.At(file));
            if (had != null) Say($"Removed Quality {had}.");
            if (users.Count > 0) Say($"Kept QualityLib, because other mods need it: {Names(users)}.");

            if (removeModKit)
            {
                foreach (var file in _game.ModKitFiles.ToList()) changes.Remove(_game.At(file));
                foreach (var (path, hash) in ModKit.Unlisted)
                    if (File.Exists(_game.At(path)) && (path == ModKit.Manifest || ModKit.Hash(_game.At(path)) == hash)) changes.Remove(_game.At(path));
                foreach (var log in new[] { "LogOutput.log", "ErrorLog.log", "WSM-ModKit-Detailed.log" }) changes.Remove(_game.At("BepInEx/" + log));
                generated.AddRange(new[] { "BepInEx/interop", "BepInEx/cache", "BepInEx/unity-libs" }); // ModKit makes these from the game.
                Say("Removed EM26 ModKit.");
            }

            var options = new List<string> { "eskimodev.quality.cfg", "eskimodev.qualitylib.cfg" };
            if (users.Count > 0) options.Remove("eskimodev.qualitylib.cfg");
            if (removeModKit) options.AddRange(new[] { "BepInEx.cfg", "ua.esm26.modkit.branding.cfg" });
            options = options.Select(file => _game.At("BepInEx/config/" + file)).Where(File.Exists).ToList();
            if (deleteOptions) options.ForEach(changes.Remove);
            if (options.Count > 0) Say(deleteOptions ? "Deleted the saved options." : "Your options are kept in BepInEx\\config, in case you install again.");
            Say("Your careers weren't touched. Anything cheats changed in them stays.");
        });

        foreach (var folder in generated.Select(_game.At).Where(Directory.Exists))
        {
            try { Directory.Delete(folder, !new DirectoryInfo(folder).Attributes.HasFlag(FileAttributes.ReparsePoint)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say($"This folder couldn't be deleted, and you can do that yourself: {folder}"); }
        }
        foreach (var folder in new[] { Game.QualityFolder, Game.LibraryFolder, "BepInEx/WSM-ModKit" }) RemoveEmpty(_game.At(folder));
        if (Directory.Exists(_game.At(Game.QualityFolder))) Say("Quality's folder has files that didn't come with it, so the folder stays.");
        if (generated.Count == 0) return;
        foreach (var folder in new[] { "dotnet", "BepInEx" }) RemoveEmpty(_game.At(folder));
        var left = Directory.Exists(_game.At("BepInEx")) && Directory.GetFiles(_game.At("BepInEx"), "*", SearchOption.AllDirectories).Any(file => !file.StartsWith(_game.At("BepInEx/config") + "\\", StringComparison.OrdinalIgnoreCase));
        if (left) Say("The BepInEx folder still has files that aren't part of ModKit or Quality, so it stays.");
    }

    private static void RemoveEmpty(string folder)
    {
        if (!Directory.Exists(folder)) return;
        foreach (var inner in Directory.GetDirectories(folder)) RemoveEmpty(inner);
        Changes.RemoveIfEmpty(folder);
    }

    /// <summary>Checks that nothing is in the way, does the work, and puts every file back if it fails.</summary>
    private void Run(Action<Changes> work)
    {
        if (!Game.IsGame(_game.Folder)) throw new Problem($"This isn't the game's folder: {_game.Folder}. Choose the one with {Game.Exe} in it.");
        if (_game.IsRunning) throw new Problem("Esports Manager 2026 is open. Close it first, then try again.");
        if (_game.IsVortexInCharge) throw new Problem("Vortex installed Quality here. Update or remove it in Vortex, so that Vortex doesn't lose track of it.");

        using var changes = new Changes();
        try { work(changes); }
        catch (Exception e)
        {
            _done.Clear();
            var failed = changes.Undo();
            var result = failed.Count == 0 ? "Everything is as it was before." : $"These files couldn't be put back: {string.Join(", ", failed)}.";
            if (e is Problem) throw new Problem($"{e.Message} {result}");
            if (e is UnauthorizedAccessException) throw new NoAccess($"Windows doesn't let the installer change the game folder. {result}");
            if (e is IOException) throw new Problem($"{e.Message} {result}");
            throw;
        }
    }
}

/// <summary>Windows refused to write. Starting again as administrator can help.</summary>
internal sealed class NoAccess : Exception
{
    public NoAccess(string message) : base(message) { }
}
