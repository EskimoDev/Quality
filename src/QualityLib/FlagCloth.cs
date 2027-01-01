using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>
/// The game's flag of a country as dark cloth with soft folds, to put behind a person. Each one is made once while the game runs and kept. The
/// folds are worked out on another thread, and never for two countries at the same time, so no frame has much to do.
/// </summary>
public sealed class FlagCloth
{
    /// <summary>The size of the picture.</summary>
    public const int Width = 350, Height = 290;

    private const int FlatWidth = 360, FlatHeight = 240; // The flag before it is folded.

    private static readonly Dictionary<string, FlagCloth?> Made = new(); // Null if the game has no flag.
    private static readonly List<(string Country, Action<FlagCloth> Ready, Func<bool>? IsWanted)> Waiting = new();
    private static (string Country, Task<byte[]> Work)? _making;

    private readonly byte[] _pixels; // Red, green and blue, from the top left corner.

    /// <summary>The picture, 350 by 290.</summary>
    public Sprite Sprite { get; }

    private FlagCloth(byte[] pixels)
    {
        _pixels = pixels;
        var colors = new Color32[Width * Height];
        for (var y = 0; y < Height; y++)
            for (var x = 0; x < Width; x++)
            {
                var from = (y * Width + x) * 3;
                // Pictures of the engine begin at the bottom.
                colors[(Height - 1 - y) * Width + x] = new Color32 { r = pixels[from], g = pixels[from + 1], b = pixels[from + 2], a = 255 };
            }
        var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false)
        {
            hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
        };
        texture.SetPixels32(colors);
        texture.Apply();
        Sprite = Sprite.Create(texture, new Rect(0f, 0f, Width, Height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        Sprite.hideFlags = HideFlags.HideAndDontSave;
    }

    /// <summary>
    /// Hands over the cloth of a country: at once if it was made before, otherwise some frames later. It never comes if the game has no flag for
    /// the country. What you wanted to put it on can be gone by then, so check that first.
    /// </summary>
    /// <param name="isWanted">Asked before the work starts and before it is handed over. Return false once your page is closed. Null if it is always wanted.</param>
    public static void Get(string country, Action<FlagCloth> ready, Func<bool>? isWanted = null)
    {
        if (string.IsNullOrEmpty(country)) return;
        if (!Made.TryGetValue(country, out var cloth)) Waiting.Add((country, ready, isWanted));
        else if (cloth != null) ready(cloth);
    }

    /// <summary>The average colour of a part of the picture, measured from its top left corner.</summary>
    public Color Average(int x, int y, int width, int height)
    {
        long red = 0, green = 0, blue = 0, count = 0;
        for (var row = Math.Max(0, y); row < Math.Min(Height, y + height); row++)
            for (var column = Math.Max(0, x); column < Math.Min(Width, x + width); column++, count++)
            {
                var at = (row * Width + column) * 3;
                (red, green, blue) = (red + _pixels[at], green + _pixels[at + 1], blue + _pixels[at + 2]);
            }
        return count == 0 ? Color.black : new Color(red / (255f * count), green / (255f * count), blue / (255f * count));
    }

    /// <summary>Does one step in a frame: reads the next flag, or makes the picture of one that is folded.</summary>
    internal static void Tick()
    {
        if (_making is { } now)
        {
            if (!now.Work.IsCompleted) return;
            _making = null;
            Made[now.Country] = null; // So that one that fails isn't tried again.
            if (now.Work.IsFaulted) Plugin.Logger.LogError($"The flag of {now.Country} could not be folded: {now.Work.Exception?.GetBaseException()}");
            else Made[now.Country] = new(now.Work.Result);
            Deliver(now.Country);
            return;
        }
        Waiting.RemoveAll(w => w.IsWanted != null && !Ask.Any(w.IsWanted));
        if (Waiting.Count == 0) return;
        var country = Waiting[0].Country;
        if (!Made.ContainsKey(country))
        {
            Made[country] = null;
            if (Flat(country) is { } flat)
            {
                Made.Remove(country); // Those who ask in the meantime have to wait too.
                _making = (country, Task.Run(() => Fold(flat)));
                return;
            }
        }
        Deliver(country);
    }

    private static void Deliver(string country)
    {
        var due = Waiting.FindAll(w => w.Country == country);
        Waiting.RemoveAll(w => w.Country == country);
        if (Made.GetValueOrDefault(country) is not { } cloth) return;
        foreach (var (_, ready, isWanted) in due)
            if (isWanted == null || Ask.Any(isWanted)) Ui.Safely("the cloth of a flag", () => ready(cloth));
    }

    /// <summary>The game's picture of a flag as colours, from the bottom left corner, or null if it has none.</summary>
    private static Color32[]? Flat(string country)
    {
        var holder = Ui.Empty(Native.Workshop, "Flag");
        try
        {
            var image = holder.gameObject.AddComponent<Image>();
            var loader = holder.gameObject.AddComponent<ImageLoader>();
            loader.Init(country, ImageLoaderType.FLAG, false);
            if (loader.loadedDefault || image.sprite is not { } sprite || sprite == null || sprite.texture is not { } texture || texture == null) return null;

            // The picture can be a part of a larger one, and its colours can't be read directly. So the graphics card draws it at our size first.
            var area = sprite.textureRect;
            if (area.width < 1f || area.height < 1f) return null;
            var (scaleX, scaleY) = (FlatWidth / area.width, FlatHeight / area.height);
            var drawn = RenderTexture.GetTemporary(Math.Max(FlatWidth, (int)Math.Round(texture.width * scaleX)), Math.Max(FlatHeight, (int)Math.Round(texture.height * scaleY)), 0);
            var before = RenderTexture.active;
            var copy = new Texture2D(FlatWidth, FlatHeight, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                Graphics.Blit(texture, drawn);
                RenderTexture.active = drawn;
                copy.ReadPixels(new Rect((float)Math.Floor(area.x * scaleX), (float)Math.Floor(area.y * scaleY), FlatWidth, FlatHeight), 0, 0);
                return copy.GetPixels32();
            }
            finally
            {
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(drawn);
                UnityEngine.Object.DestroyImmediate(copy);
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(holder.gameObject); }
    }

    /// <summary>
    /// Lays the flag in folds, a good deal larger than the picture, and makes it dark and calm enough to stand behind someone. This runs on
    /// another thread, so nothing of the engine may be called in here.
    /// </summary>
    private static byte[] Fold(Color32[] flat)
    {
        const double zoom = 3.05, across = 2560, down = 1920; // The folds were drawn on a flag of this size and a picture of twice ours.
        var pixels = new byte[Width * Height * 3];
        var random = new System.Random(1);
        var parts = new[] { 0.34, 1.0, 1.66 }; // Nine points in each pixel, so that no edge has steps.
        for (var row = 0; row < Height; row++)
            for (var column = 0; column < Width; column++)
            {
                double x = column * 2, y = row * 2, red = 0, green = 0, blue = 0;
                foreach (var a in parts)
                    foreach (var b in parts)
                    {
                        var depth = Depth(x + a, y + b);
                        var from = Math.Clamp((x + a - Width) * zoom + across / 2 + depth * 17, 0, across - 1) / across * FlatWidth;
                        var at = Math.Clamp((y + b - Height) * zoom + down / 2 + depth * 34, 0, down - 1) / down * FlatHeight;
                        Add(flat, from - 0.5, FlatHeight - at - 0.5, ref red, ref green, ref blue);
                    }
                var slope = (Depth(x + 3, y + 1) - Depth(x - 1, y + 1)) / 4;
                var light = Math.Min(1.12, Math.Max(0.45, 0.93 + slope * 13)) / 9;
                var shine = Math.Max(0, slope * 13 - 0.18) * 26 + (random.NextDouble() - 0.5) * 1.6;
                (red, green, blue) = (red * light + shine, green * light + shine, blue * light + shine);
                var grey = (red + green + blue) / 3;
                var to = (row * Width + column) * 3;
                pixels[to] = Darker(red, 58);
                pixels[to + 1] = Darker(green, 66);
                pixels[to + 2] = Darker(blue, 86);

                byte Darker(double value, double slate) => (byte)Math.Clamp(Math.Round((grey + (value - grey) * 0.85) * 0.52 + slate * 0.24), 0, 255);
            }
        return pixels;
    }

    /// <summary>How far the cloth is towards the viewer.</summary>
    private static double Depth(double x, double y)
    {
        var along = x + 0.38 * y + 26 * Math.Sin(y * 0.0065 + 0.6);
        return Math.Sin(along * 0.0205) + 0.42 * Math.Sin(along * 0.0437 + 1.9 + 0.9 * Math.Sin(y * 0.006)) + 0.16 * Math.Sin(along * 0.083 + y * 0.011);
    }

    /// <summary>Adds the colour between the four nearest pixels.</summary>
    private static void Add(Color32[] flat, double x, double y, ref double red, ref double green, ref double blue)
    {
        x = Math.Clamp(x, 0, FlatWidth - 1);
        y = Math.Clamp(y, 0, FlatHeight - 1);
        int left = (int)x, low = (int)y, right = Math.Min(left + 1, FlatWidth - 1), high = Math.Min(low + 1, FlatHeight - 1);
        double toRight = x - left, toHigh = y - low;
        var (a, b, c, d) = (flat[low * FlatWidth + left], flat[low * FlatWidth + right], flat[high * FlatWidth + left], flat[high * FlatWidth + right]);
        var (wa, wb, wc, wd) = ((1 - toRight) * (1 - toHigh), toRight * (1 - toHigh), (1 - toRight) * toHigh, toRight * toHigh);
        red += a.r * wa + b.r * wb + c.r * wc + d.r * wd;
        green += a.g * wa + b.g * wb + c.g * wc + d.g * wd;
        blue += a.b * wa + b.b * wb + c.b * wc + d.b * wd;
    }
}
