using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace QualityInstaller;

/// <summary>Plain BepInEx, the other mod loader Quality runs on.</summary>
internal static class BepInEx
{
    public const int Build = 794;
    public const string Main = "BepInEx/core/BepInEx.Unity.IL2CPP.dll", Core = "BepInEx/core/BepInEx.Core.dll"; // ModKit has both too.

    public static readonly Download Download = new("BepInEx", "6.0.0-be.794", "BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.794+54792c7.zip",
        "https://builds.bepinex.dev/projects/bepinex_be/794/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.794%2B54792c7.zip",
        "its own build page", "0db23e255f957d8c8e1eb5fa4c3a02487b14b9440eb2864abf30e9ec76ca1f60", 40460870);

    /// <summary>Every file in the zip, because BepInEx has no list of its own. Each line of bepinex-files.txt is a SHA-256, a space and the path.</summary>
    public static readonly IReadOnlyList<(string Path, string Sha256)> Files = ReadFiles();

    /// <summary>Whether BepInEx needs a file of its list. The other two only say what it is, and their names are too common to go by.</summary>
    public static bool Needs(string path) => path is not (".doorstop_version" or "changelog.txt");

    private static List<(string, string)> ReadFiles()
    {
        using var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("bepinex-files.txt")!);
        return reader.ReadToEnd().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(line => line.Split(new[] { ' ' }, 2)).Select(parts => (parts[1], parts[0])).ToList();
    }
}
