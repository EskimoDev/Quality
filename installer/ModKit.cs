using System;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;

namespace QualityInstaller;

/// <summary>EM26 ModKit, the mod loader Quality runs on. Its author doesn't allow others to share the file, so it is fetched from their own release and checked.</summary>
internal static class ModKit
{
    public const string Version = "2.3.0";
    public const string FileName = "EM26-ModKit-" + Version + ".zip";
    public const string Url = "https://github.com/XLG-WSM/BepInEx/releases/download/em26-modkit-v" + Version + "/" + FileName;
    public const string Manifest = "BepInEx/WSM-ModKit/manifest.json"; // ModKit's list of its own files.

    private const string Sha256 = "d0c76e1a5eac89dfd114810350bacf7b5fbc6a2328d84d5260ad60fa176cabb6";
    private const long Size = 43457973;

    /// <summary>Files ModKit adds that its own list leaves out. Removed only if they are still exactly as ModKit made them.</summary>
    public static readonly (string Path, string Sha256)[] Unlisted =
    {
        (".doorstop_version", "75a2f501000d4fe28f74bc7ee66dae5581959d28b6c44f0c1b0c05cd5ba261e6"),
        ("BepInEx/core/BepInEx.Core.xml", "6093581edd3f53f496d0ebdc1505199b3c88e7c8a965d506cf4305bc1173862a"),
        ("BepInEx/core/BepInEx.Preloader.Core.xml", "f7e68941a96a6bbb42237b428f0b38077ac139597ac24c7cbb51e661f51ae3f1"),
        ("BepInEx/core/BepInEx.Unity.Common.xml", "d3164c64d07fffbd4e5a28dd4a7201d4971bf15f5d471fc919d4707009fc9114"),
        ("BepInEx/core/BepInEx.Unity.IL2CPP.dll.config", "ea4436344d4cc4c29f3382655c99828ace3df659107cb2e6b985227027e48cd6"),
        ("BepInEx/core/BepInEx.Unity.IL2CPP.xml", "9ff8fa972a053b2be0c5b6c0a7da9c2267d2dfb9656be353c07355b07a26ccf1"),
        (Manifest, "8336beaa5503060f5d3e15c984b43de69b54736e186d495f9c94c8a81f9c3551"),
        ("changelog.txt", "097b7f226a4fe2303d14b800eb8aad9ed5068bdd3d2fdd6ab61449fac25d09cb"),
        ("doorstop_config.ini", "7daebb02054747faee66c875a778e0e8d54dad24dd460e1fb69aa31378d9ea8f"),
        ("dotnet/.version", "4052ab33b00d0411fc9ce103ac9d51564cf8630fddb7464d82ddcc168d4d302c"),
        ("LICENSE-Il2CppInterop.txt", "9d399e473c1be4462d3fb1151f247c04b4c56be6eada4d6716e6538b86c64e25"),
        ("README.txt", "b018d7e88f442354572a07e5dcfb1860b1ac19207b36b89a1a7b93f75c297d87"),
    };

    /// <summary>The checked zip: one the player put beside the installer, or else a fresh download.</summary>
    public static string Fetch(string folder, Action<string> say, Action<int> progress)
    {
        var beside = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!, FileName);
        if (File.Exists(beside) && Hash(beside) == Sha256)
        {
            say($"Used {FileName} from the installer's own folder.");
            return beside;
        }

        var file = Path.Combine(folder, FileName);
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        try
        {
            using var response = WebRequest.CreateHttp(Url).GetResponse();
            using var from = response.GetResponseStream()!;
            using var to = File.Create(file);
            var buffer = new byte[81920];
            for (int read; (read = from.Read(buffer, 0, buffer.Length)) > 0;)
            {
                to.Write(buffer, 0, read);
                if (to.Length > Size) break;
                progress((int)(to.Length * 100 / Size));
            }
        }
        catch (Exception e) when (e is WebException or IOException)
        {
            throw new Problem($"EM26 ModKit couldn't be downloaded ({e.Message.TrimEnd('.')}). Check your internet connection and try again. You can also download {FileName} yourself and put it beside this installer.");
        }
        if (Hash(file) != Sha256) throw new Problem("The downloaded EM26 ModKit isn't the file this installer expects, so it wasn't used. Try again later.");
        say($"Downloaded EM26 ModKit {Version} from its author's GitHub page and checked the file.");
        return file;
    }

    public static string Hash(string file)
    {
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(file);
        return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }
}
