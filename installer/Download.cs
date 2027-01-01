using System;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;

namespace QualityInstaller;

/// <summary>The zip of a mod loader. It is fetched from its author and checked, so only the expected file is ever used.</summary>
internal sealed class Download
{
    private readonly string _fileName, _url, _source, _sha256;
    private readonly long _size;

    /// <param name="source">Where the file comes from, in words for the player.</param>
    public Download(string name, string version, string fileName, string url, string source, string sha256, long size) =>
        (Name, Version, _fileName, _url, _source, _sha256, _size) = (name, version, fileName, url, source, sha256, size);

    public string Name { get; }
    public string Version { get; }

    public static Download For(Loader loader) => loader == Loader.BepInEx ? BepInEx.Download : ModKit.Download;

    /// <summary>The checked zip: one the player put beside the installer, or else a fresh download.</summary>
    public string Fetch(string folder, Action<string> say, Action<int> progress)
    {
        var beside = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!, _fileName);
        if (File.Exists(beside) && Hash(beside) == _sha256)
        {
            say($"Used {_fileName} from the installer's own folder.");
            return beside;
        }

        var file = Path.Combine(folder, _fileName);
        var byHand = $"You can also download {_fileName} yourself from {_url} and put it beside this installer.";
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        try
        {
            using var response = WebRequest.CreateHttp(_url).GetResponse();
            using var from = response.GetResponseStream()!;
            using var to = File.Create(file);
            var buffer = new byte[81920];
            for (int read; (read = from.Read(buffer, 0, buffer.Length)) > 0;)
            {
                to.Write(buffer, 0, read);
                if (to.Length > _size) break;
                progress((int)(to.Length * 100 / _size));
            }
        }
        catch (Exception e) when (e is WebException or IOException)
        {
            throw new Problem($"{Name} couldn't be downloaded ({e.Message.TrimEnd('.')}). Check your internet connection and try again. {byHand}");
        }
        if (Hash(file) != _sha256) throw new Problem($"The downloaded {Name} isn't the file this installer expects, so it wasn't used. Try again later. {byHand}");
        say($"Downloaded {Name} {Version} from {_source} and checked the file.");
        return file;
    }

    public static string Hash(string file)
    {
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(file);
        return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }
}
