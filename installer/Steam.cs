using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace QualityInstaller;

/// <summary>Finds the game through Steam's own notes about its libraries, so it also works when the game is on another drive.</summary>
internal static class Steam
{
    private const string AppId = "2749950", UsualFolder = "Esports Manager 2026";

    public static string? FindGame() => Libraries().Select(FolderIn).FirstOrDefault(Game.IsGame);

    private static string FolderIn(string library)
    {
        var apps = Path.Combine(library, "steamapps");
        var name = Values(Path.Combine(apps, $"appmanifest_{AppId}.acf"), "installdir").FirstOrDefault() ?? UsualFolder;
        return Path.Combine(apps, "common", name);
    }

    private static IEnumerable<string> Libraries()
    {
        var steam = new[]
        {
            Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null),
            Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null),
            Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam", "InstallPath", null),
        }.OfType<string>().Where(path => path != "").Select(path => path.Replace('/', '\\')).ToList();
        return steam.Concat(steam.SelectMany(path => Values(Path.Combine(path, "steamapps", "libraryfolders.vdf"), "path"))).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Every value with this name in one of Steam's text files, where a line looks like "name" "value".</summary>
    private static List<string> Values(string file, string name)
    {
        try
        {
            return Regex.Matches(File.ReadAllText(file), $"\"{name}\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"").Cast<Match>()
                .Select(match => Regex.Replace(match.Groups[1].Value, @"\\(.)", "$1")).Where(value => value.IndexOfAny(Path.GetInvalidPathChars()) < 0).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new List<string>(); }
    }
}
