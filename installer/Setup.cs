using System;
using System.Collections.Generic;
using System.Globalization;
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

    /// <summary>Why the mod loader can't be removed, or null if it can.</summary>
    public string? KeepsLoader => _game.Loader switch
    {
        Loader.None => "There is none in the game folder.",
        _ when _game.IsLoaderFromVortex => "Vortex installed it, so remove it in Vortex.",
        _ when !_game.KnowsLoader => "This installer doesn't know which files belong to it, so remove it by hand if you want to.",
        _ => OtherMods.Count > 0 ? $"Other mods need it: {Names(OtherMods)}." : null,
    };

    private static string Names(IReadOnlyCollection<string> files) =>
        string.Join(", ", files.Take(4).Select(Path.GetFileNameWithoutExtension)) + (files.Count > 4 ? $" and {files.Count - 4} more" : "");

    /// <param name="choice">The loader the player chose, or null for the one that is there, and ModKit if there is none.</param>
    /// <param name="replaceLoader">Whether the player agreed to replace a different mod loader with that one.</param>
    /// <param name="besideIamgri">Whether the player agreed to have Quality and the iamgri mod together.</param>
    public void Install(Loader? choice, bool replaceLoader, bool besideIamgri) => Run(changes =>
    {
        if (_game.HasIamgri && !besideIamgri) throw new Problem("The iamgri mod is in the game folder. Using it together with Quality isn't supported, because they do many of the same things. Remove that mod first, or add --beside-iamgri to go on anyway.");
        var (loader, before) = (_game.Loader, _game.Quality);
        var wanted = choice ?? (loader == Loader.BepInEx ? loader : Loader.ModKit);
        var (replaces, next) = (loader != Loader.None && loader != wanted || _game.IsMixed, Download.For(wanted));
        var now = loader == Loader.Other ? "another mod loader" : _game.IsMixed ? $"a mixture of {Download.For(loader).Name} and another BepInEx" : $"{Download.For(loader).Name} {_game.LoaderVersion}";
        if (loader == wanted && !replaces && !_game.IsDamaged) Say($"{now} was already there and stays as it is.");
        else if (replaces && !replaceLoader) throw new Problem($"There is {now} in the game folder. Add --replace-loader to replace it with {next.Name} {next.Version}.");
        else if (loader == Loader.BepInEx && !_game.KnowsLoader) throw new Problem($"This installer doesn't know which files belong to {now}, so it can't switch. Remove that loader by hand first.");
        else InstallLoader(changes, wanted);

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

    private void InstallLoader(Changes changes, Loader wanted)
    {
        if (_game.IsLoaderFromVortex) throw new Problem("Vortex installed the mod loader here. Repair, change or remove it in Vortex, so that Vortex doesn't lose track of it.");
        var (before, next) = (_game.Loader, Download.For(wanted));
        using var zip = ZipFile.OpenRead(next.Fetch(changes.Temporary, Say, _progress));
        CheckClosed(); // The player may have started the game during the download.
        var old = (before != wanted || _game.IsMixed) && _game.KnowsLoader ? SetAside(changes) : new List<string>();
        var note = "";
        foreach (var file in Read(zip))
        {
            var target = _game.At(file.Key);
            if (file.Key.StartsWith("BepInEx/config/", StringComparison.OrdinalIgnoreCase) && File.Exists(target))
            {
                var mine = File.ReadAllBytes(target);
                if (LibrariesIn(mine) == LibrariesIn(file.Value)) { note = " Its settings are kept."; continue; }
                changes.Write(target + ".old", mine); // Settings from another loader don't know ModKit's own Unity files, and then the game's first start fails.
                note = NewSettings;
            }
            changes.Write(target, file.Value);
        }
        if (wanted == Loader.BepInEx)
        {
            foreach (var file in _game.Branding) changes.Remove(_game.At(file));
            var settings = _game.At(Settings);
            if (File.Exists(settings) && File.ReadAllBytes(settings) is var mine && LibrariesIn(mine) is not "" and var source && !source.Contains("://"))
            {
                changes.Write(settings + ".old", mine); // ModKit's settings name a file only ModKit has. BepInEx makes its own on the first start.
                changes.Remove(settings);
                note = NewSettings;
            }
        }
        foreach (var folder in old.Select(file => Path.GetDirectoryName(_game.At(file))!).Distinct().OrderByDescending(folder => folder.Length)) Changes.RemoveIfEmpty(folder);

        if (old.Count > 0) Say($"Switched to {next.Name} {next.Version}. Your mods and their settings stay.");
        else Say((before == Loader.None ? $"Installed {next.Name} {next.Version}."
            : before == wanted ? $"Some files of {next.Name} were missing. Repaired it with version {next.Version}."
            : $"Replaced the mod loader with {next.Name} {next.Version}. Your other mods stay.") + note);
    }

    private const string Settings = "BepInEx/config/BepInEx.cfg", NewSettings = " Its settings are new, and the old ones are in BepInEx\\config\\BepInEx.cfg.old.";

    /// <summary>What a loader makes from the game on its first start.</summary>
    private static readonly string[] Generated = { "BepInEx/interop", "BepInEx/cache", "BepInEx/unity-libs" };

    /// <summary>Copies the loader and its settings to a backup folder and takes them away, together with what it made. Returns the files that are gone.</summary>
    private List<string> SetAside(Changes changes)
    {
        var made = new List<string>();
        foreach (var folder in Generated.Where(folder => Directory.Exists(_game.At(folder))))
        {
            if (IsLink(_game.At(folder))) throw new Problem($"{folder} is a link to another folder. Delete the link first, then try again.");
            made.AddRange(Directory.GetFiles(_game.At(folder), "*", SearchOption.AllDirectories).Select(_game.Relative));
        }
        var old = _game.LoaderFiles.Append(Settings).Concat(made.Where(file => file.StartsWith("BepInEx/unity-libs/", StringComparison.OrdinalIgnoreCase))) // ModKit brings its own Unity files.
            .Distinct(StringComparer.OrdinalIgnoreCase).Where(file => File.Exists(_game.At(file))).ToList();

        var backup = "Quality-loader-backup-" + DateTime.Now.ToString("yyyy-MM-dd-HHmmss", CultureInfo.InvariantCulture);
        foreach (var file in old) changes.Write(_game.At(backup + "/" + file), File.ReadAllBytes(_game.At(file)));
        Say($"Copied the old loader and its settings to {_game.At(backup)}. You can delete that folder once the game works.");

        old = old.Union(made, StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var file in old) changes.Remove(_game.At(file));
        return old;
    }

    private static bool IsLink(string folder) => new DirectoryInfo(folder).Attributes.HasFlag(FileAttributes.ReparsePoint);

    private static string LibrariesIn(byte[] settings) => Regex.Match(Encoding.UTF8.GetString(settings), @"^UnityBaseLibrariesSource\s*=\s*(\S*)", RegexOptions.Multiline).Groups[1].Value;

    public void Uninstall(bool deleteOptions, bool removeLoader)
    {
        Run(changes =>
        {
            if (_game.Quality == null && _game.Library == null && !removeLoader) throw new Problem("Quality isn't installed in this folder.");
            if (removeLoader && KeepsLoader is { } reason) throw new Problem("The mod loader can't be removed. " + reason);

            var users = OtherMods.Where(mod => !Game.IsIamgri(mod) && _game.UsesLibrary(mod)).ToList(); // The iamgri mod's files are never opened.
            var ours = Ours.Where(file => users.Count == 0 || !file.StartsWith(Game.LibraryFolder + "/", StringComparison.OrdinalIgnoreCase)).ToList();
            var had = _game.Quality;
            foreach (var file in ours) changes.Remove(_game.At(file));
            if (had != null) Say($"Removed Quality {had}.");
            if (users.Count > 0) Say($"Kept QualityLib, because other mods need it: {Names(users)}.");

            if (removeLoader)
            {
                var name = Download.For(_game.Loader).Name;
                foreach (var file in _game.LoaderFiles) changes.Remove(_game.At(file));
                Say($"Removed {name}.");
            }

            var options = new List<string> { "eskimodev.quality.cfg", "eskimodev.qualitylib.cfg" };
            if (users.Count > 0) options.Remove("eskimodev.qualitylib.cfg");
            if (removeLoader) options.AddRange(new[] { "BepInEx.cfg", "ua.esm26.modkit.branding.cfg" });
            options = options.Select(file => _game.At("BepInEx/config/" + file)).Where(File.Exists).ToList();
            if (deleteOptions) options.ForEach(changes.Remove);
            if (options.Count > 0) Say(deleteOptions ? "Deleted the saved options." : "Your options are kept in BepInEx\\config, in case you install again.");
            Say("Your careers weren't touched. Anything cheats changed in them stays.");
        });

        foreach (var folder in Generated.Select(_game.At).Where(folder => removeLoader && Directory.Exists(folder)))
        {
            try { Directory.Delete(folder, !IsLink(folder)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say($"This folder couldn't be deleted, and you can do that yourself: {folder}"); }
        }
        foreach (var folder in new[] { Game.QualityFolder, Game.LibraryFolder, "BepInEx/WSM-ModKit" }) RemoveEmpty(_game.At(folder));
        if (Directory.Exists(_game.At(Game.QualityFolder))) Say("Quality's folder has files that didn't come with it, so the folder stays.");
        if (!removeLoader) return;
        foreach (var folder in new[] { "dotnet", "BepInEx" }) RemoveEmpty(_game.At(folder));
        var left = Directory.Exists(_game.At("BepInEx")) && Directory.GetFiles(_game.At("BepInEx"), "*", SearchOption.AllDirectories).Any(file => !file.StartsWith(_game.At("BepInEx/config") + "\\", StringComparison.OrdinalIgnoreCase));
        if (left) Say("The BepInEx folder still has files that aren't part of the mod loader or Quality, so it stays.");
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
        CheckClosed();
        if (_game.IsFromVortex("Quality.dll")) throw new Problem("Vortex installed Quality here. Update or remove it in Vortex, so that Vortex doesn't lose track of it.");

        using var changes = new Changes();
        try { work(changes); }
        catch (Exception e)
        {
            _done.Clear();
            var failed = changes.Undo();
            var reason = e is UnauthorizedAccessException ? "Windows doesn't let the installer change the game folder." : e.Message;
            if (failed.Count > 0) throw new Problem($"{reason} These files couldn't be put back: {string.Join(", ", failed)}. What was there before is kept in {changes.Temporary}."); // Never NoAccess: starting again would close the window that names the folder.
            if (e is UnauthorizedAccessException) throw new NoAccess($"{reason} Everything is as it was before.");
            if (e is Problem or IOException) throw new Problem($"{reason} Everything is as it was before.");
            throw;
        }
    }

    private void CheckClosed()
    {
        if (_game.IsRunning) throw new Problem("Esports Manager 2026 is open. Close it first, then try again.");
    }
}

/// <summary>Windows refused to write. Starting again as administrator can help.</summary>
internal sealed class NoAccess : Exception
{
    public NoAccess(string message) : base(message) { }
}
