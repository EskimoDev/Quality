using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace QualityInstaller;

/// <summary>Something that stops the installer, in words for the player.</summary>
internal sealed class Problem : Exception
{
    public Problem(string message) : base(message) { }
}

internal enum Loader { None, ModKit, BepInEx, Other }

/// <summary>A game folder and what is installed in it. Only reads.</summary>
internal sealed class Game
{
    public const string Exe = "EsportsManager.exe";
    public const string QualityFolder = "BepInEx/plugins/Quality", LibraryFolder = "BepInEx/plugins/QualityLib";

    /// <summary>The installer's own note of the files it added, so an update can take away files a new version no longer has.</summary>
    public const string Record = QualityFolder + "/installed-files.txt";

    public Game(string folder) => Folder = Path.GetFullPath(folder);

    public string Folder { get; }

    public static bool IsGame(string folder) => File.Exists(Path.Combine(folder, Exe)) && Directory.Exists(Path.Combine(folder, "EsportsManager_Data"));

    /// <summary>The full path of a file in the game folder. Refuses anything that would end up outside it.</summary>
    public string At(string relative)
    {
        var full = Path.GetFullPath(Path.Combine(Folder, relative.Replace('/', '\\')));
        if (!full.StartsWith(Folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) throw new Problem($"\"{relative}\" is outside the game folder.");
        return full;
    }

    public string Relative(string full) => full.Substring(Folder.TrimEnd('\\').Length + 1).Replace('\\', '/');

    public string? Quality => VersionOf(QualityFolder + "/Quality.dll");
    public string? Library => VersionOf(LibraryFolder + "/QualityLib.dll");

    private string? VersionOf(string relative)
    {
        var file = At(relative);
        return File.Exists(file) ? FileVersionInfo.GetVersionInfo(file).ProductVersion?.Split('+')[0] ?? "" : null;
    }

    /// <summary>Whether the first version is higher. A beta counts as lower than the finished version with the same number.</summary>
    public static bool IsNewer(string first, string second)
    {
        var (a, b) = (Parse(first), Parse(second));
        return a.Number != b.Number ? a.Number > b.Number : a.Label != b.Label && (a.Label == "" || b.Label != "" && string.CompareOrdinal(a.Label, b.Label) > 0);

        static (Version Number, string Label) Parse(string text)
        {
            var parts = text.Split(new[] { '-' }, 2);
            return (Version.TryParse(parts[0], out var number) ? new Version(number.Major, number.Minor, Math.Max(0, number.Build)) : new Version(), parts.Length > 1 ? parts[1] : "");
        }
    }

    public Loader Loader
    {
        get
        {
            if (ModKitFiles.Count > 0) return Loader.ModKit;
            if (IsOurBepInEx || IsNewerBepInEx) return Loader.BepInEx;
            return File.Exists(At("winhttp.dll")) || Directory.Exists(At("BepInEx/core")) ? Loader.Other : Loader.None;
        }
    }

    public string? LoaderVersion => Loader != Loader.BepInEx ? ModKitVersion : IsOurBepInEx ? BepInEx.Download.Version : VersionOf(BepInEx.Main);

    /// <summary>Whether files of ModKit or BepInEx are missing. Changed ones don't count, because the player may have changed them.</summary>
    public bool IsDamaged => !(ModKitFiles is { Count: > 0 } files ? files : IsOurBepInEx ? BepInEx.Files.Select(file => file.Path).Where(BepInEx.Needs) : Enumerable.Empty<string>()).All(file => File.Exists(At(file)));

    /// <summary>Whether another BepInEx was put over ModKit by hand. Only this DLL tells, because the player may have changed other files of a ModKit that works.</summary>
    public bool IsMixed => Regex.Match(ReadManifest(), "\"BepInEx[\\\\/]+core[\\\\/]+BepInEx\\.Core\\.dll\"\\s*:\\s*\"([0-9A-Fa-f]{64})\"") is { Success: true } match
        && File.Exists(At(BepInEx.Core)) && !Download.Hash(At(BepInEx.Core)).Equals(match.Groups[1].Value, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the installer knows which files the loader consists of. It doesn't for a BepInEx newer than its own.</summary>
    public bool KnowsLoader => Loader == Loader.ModKit || IsOurBepInEx;

    /// <summary>The files of a loader the installer knows, and its logs. Texts with common names count only if they are still as the loader made them.</summary>
    public IReadOnlyList<string> LoaderFiles =>
        (Loader == Loader.ModKit ? ModKitFiles.Concat(ModKit.Unlisted.Where(file => file.Path is ModKit.Manifest or "doorstop_config.ini" || IsUnchanged(file)).Select(file => file.Path)).Concat(Branding)
                .Concat(IsMixed ? BepInEx.Files.Where(IsUnchanged).Select(file => file.Path) : Enumerable.Empty<string>())
            : BepInEx.Files.Where(file => BepInEx.Needs(file.Path) || IsUnchanged(file)).Select(file => file.Path))
        .Concat(new[] { "BepInEx/LogOutput.log", "BepInEx/ErrorLog.log", "BepInEx/WSM-ModKit-Detailed.log" })
        .Distinct(StringComparer.OrdinalIgnoreCase).Where(file => File.Exists(At(file))).ToList();

    /// <summary>Whether this is the build the installer has, also if the player put it there. Each build has its own version in these DLLs.</summary>
    private bool IsOurBepInEx => ModKitFiles.Count == 0 && BepInEx.Files.Any(file => file.Path.StartsWith("BepInEx/core/BepInEx.") && file.Path.EndsWith(".dll") && IsUnchanged(file));

    /// <summary>Whether this is a later build of plain BepInEx. An old ModKit without a list can look like one.</summary>
    private bool IsNewerBepInEx => File.Exists(At("winhttp.dll")) && !File.Exists(At(ModKit.Manifest)) && !Branding.Any()
        && Regex.Match(VersionOf(BepInEx.Main) ?? "", @"-be\.(\d{1,9})$") is { Success: true } match && int.Parse(match.Groups[1].Value) > BepInEx.Build;

    private bool IsUnchanged((string Path, string Sha256) file) => File.Exists(At(file.Path)) && Download.Hash(At(file.Path)) == file.Sha256;

    private string? ModKitVersion => Regex.Match(ReadManifest(), "\"Version\"\\s*:\\s*\"([^\"]+)\"") is { Success: true } match ? match.Groups[1].Value : null;

    /// <summary>What ModKit says it consists of, from the list it keeps for its own check. Empty for versions before 2.3.0.</summary>
    public IReadOnlyList<string> ModKitFiles => Regex.Matches(ReadManifest(), "\"([^\"]+)\"\\s*:\\s*\"[0-9A-Fa-f]{64}\"").Cast<Match>().Select(match => match.Groups[1].Value).Where(name => name.Contains(".")).ToList();

    private string ReadManifest() => File.Exists(At(ModKit.Manifest)) ? File.ReadAllText(At(ModKit.Manifest)) : "";

    public IEnumerable<string> Recorded => File.Exists(At(Record)) ? File.ReadAllLines(At(Record)).Where(line => IsOurs(line)).ToList() : Enumerable.Empty<string>();

    /// <summary>Whether a file belongs in one of Quality's two folders, whatever a hand-edited note says.</summary>
    public static bool IsOurs(string relative) =>
        !relative.Contains("..") && (relative.StartsWith(QualityFolder + "/", StringComparison.OrdinalIgnoreCase) || relative.StartsWith(LibraryFolder + "/", StringComparison.OrdinalIgnoreCase));

    private IEnumerable<string> Mods => new[] { "BepInEx/plugins", "BepInEx/patchers" }.Select(At).Where(Directory.Exists)
        .SelectMany(folder => Directory.GetFiles(folder, "*.dll", SearchOption.AllDirectories)).Select(Relative);

    /// <summary>ModKit's plugin for the console window, wherever it is.</summary>
    public IReadOnlyList<string> Branding => Mods.Where(file => Path.GetFileName(file) == ModKit.Branding).ToList();

    /// <summary>The DLLs of every other mod.</summary>
    public IReadOnlyList<string> OtherMods(IEnumerable<string> ours)
    {
        var known = new HashSet<string>(ours.Concat(ModKitFiles), StringComparer.OrdinalIgnoreCase);
        return Mods.Where(file => !known.Contains(file) && Path.GetFileName(file) != ModKit.Branding).ToList();
    }

    /// <summary>Whether the iamgri mod is where the loader looks for mods. Goes by names only, and never opens a file.</summary>
    public bool HasIamgri => HasIamgriIn(At("BepInEx/plugins"));

    private static bool HasIamgriIn(string folder)
    {
        try
        {
            var folders = Directory.GetDirectories(folder);
            return folders.Concat(Directory.GetFiles(folder).Where(file => file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))).Any(path => IsIamgri(Path.GetFileName(path))) || folders.Any(HasIamgriIn);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; } // Missing or locked, which is no reason to stop.
    }

    /// <summary>Whether a file, or a folder it is in, has the iamgri mod's name.</summary>
    public static bool IsIamgri(string relative) => relative.Split('/').Any(name => name.StartsWith("iamgri", StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether a mod uses QualityLib. A DLL names every library it needs, so looking for the name is enough.</summary>
    public bool UsesLibrary(string mod) => Encoding.GetEncoding(28591).GetString(File.ReadAllBytes(At(mod))).Contains("\0QualityLib\0");

    /// <summary>Copies of Quality in other places, which the loader could pick instead of the one in Quality's folder.</summary>
    public IEnumerable<string> Strays() => OtherMods(new[] { QualityFolder + "/Quality.dll", LibraryFolder + "/QualityLib.dll" }).Where(file => Path.GetFileName(file) is "Quality.dll" or "QualityLib.dll");

    /// <summary>Whether Vortex installed the loader, and has to be the one that changes it.</summary>
    public bool IsLoaderFromVortex => IsFromVortex(Path.GetFileName(BepInEx.Core));

    /// <summary>Vortex keeps a list of the files it put in the game folder. If a DLL is on it, Vortex has to do the updating.</summary>
    public bool IsFromVortex(string dll) => new[] { ".", "BepInEx", "BepInEx/plugins" }.Select(folder => Path.Combine(Folder, folder)).Where(Directory.Exists)
        .SelectMany(folder => Directory.GetFiles(folder, "vortex.deployment*.json")).Any(file => File.ReadAllText(file).IndexOf(dll, StringComparison.OrdinalIgnoreCase) >= 0);

    /// <summary>Whether this copy of the game is open. If Windows won't say which copy a running game is, it counts as this one.</summary>
    public bool IsRunning => Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Exe)).Any(process =>
    {
        using (process) return PathOf(process.Id) is not { } path || string.Equals(path, At(Exe), StringComparison.OrdinalIgnoreCase);
    });

    private static string? PathOf(int process)
    {
        var handle = OpenProcess(0x1000, false, process); // Only the right to ask for the name, which also works for a game started as administrator.
        if (handle == IntPtr.Zero) return null;
        try
        {
            var path = new StringBuilder(32768);
            var length = path.Capacity;
            return QueryFullProcessImageName(handle, 0, path, ref length) ? path.ToString() : null;
        }
        finally { CloseHandle(handle); }
    }

    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(int access, bool inherit, int process);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int length);
}
