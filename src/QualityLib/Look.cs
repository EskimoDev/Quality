using System;
using System.Collections.Generic;
using UnityEngine;

namespace QualityLib;

public enum MenuStyle
{
    /// <summary>Looks like the game's own windows.</summary>
    EM26,
    /// <summary>Plain, rounded and calm.</summary>
    System,
}

/// <summary>How the options menu, windows, messages and screen buttons look. Every mod's pages follow the style the player picked.</summary>
public static class Look
{
    private static MenuStyle _style;

    public static MenuStyle Style
    {
        get => _style;
        set
        {
            if (_style == value) return;
            _style = value;
            ScreenButtons.Redraw();
            SettingsButton.Redraw();
            ModMenu.Restyle();
        }
    }

    internal static bool IsGame => _style == MenuStyle.EM26;

    private static Color C(int rgb, float a = 1f) => new((rgb >> 16) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, a);
    private static Color Pick(Color game, Color system) => IsGame ? game : system;

    internal static Color Shade => Pick(C(0x05070B, 0.72f), C(0x000000, 0.66f));
    internal static Color Window => Pick(C(0x2A313E), C(0x15171C));
    internal static Color WindowLow => Pick(C(0x171B24), C(0x15171C));
    internal static Color WindowLine => Pick(C(0x8C94A0), C(0x2B2F38));
    internal static Color Field => Pick(C(0x11151D), C(0x22252D));
    internal static Color FieldLine => Pick(C(0x11151D), C(0x343944));
    internal static Color Main => Pick(C(0x14542C), C(0x2E9E5B));
    internal static Color MainLine => Pick(C(0x1FC25A), C(0x2E9E5B));
    internal static Color Accent => Pick(C(0x35E06F), C(0x4FD18B));
    internal static Color Text => C(0xFFFFFF);
    internal static Color Soft => Pick(C(0xA9B1BE), C(0x9BA2AF));
    internal static Color Heading => Pick(C(0xFFFFFF), C(0x9BA2AF));
    internal static Color Amber => C(0xFFB01F);
    internal static Color Bad => C(0xFF7A6B);
    internal static Color Rule => Pick(C(0xFFFFFF, 0.10f), C(0xFFFFFF, 0.06f));
    internal static Color Row => C(0x0C1018, 0.45f);
    internal static Color Tile => Pick(C(0x0C1018, 0.55f), C(0x0C1018, 0.55f));

    // How the game marks the player's own team. Home fills in the real ones, with the club's colour.
    internal static Color Own { get; set; } = C(0xC9A21A, 0.6f);
    internal static Sprite? OwnShape { get; set; }
    internal static Color Bar => Pick(C(0x0E9A9A, 0.85f), C(0x2E9E5B, 0.55f));
    internal static Color Graph => Pick(C(0xE21BE6), C(0x4FD18B));

    // Shapes are drawn here when they are first needed, so nothing has to be taken from the game.
    private static readonly Dictionary<string, Sprite> Shapes = new();

    /// <summary>A box with round corners, or square ones in the game's style.</summary>
    internal static Sprite Box(int radius) => IsGame ? null! : Rounded(radius);

    internal static Sprite Rounded(int radius) => Shape($"round{radius}", radius * 2 + 2, radius, (x, y, size) =>
    {
        var dx = Math.Max(0f, Math.Max(radius - x, x - (size - radius)));
        var dy = Math.Max(0f, Math.Max(radius - y, y - (size - radius)));
        return Mathf.Clamp01(radius - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
    });

    /// <summary>A soft light around a box. Empty inside, so it can lie on top of one.</summary>
    internal static Sprite Glow => Shape("glow", 48, 20, (x, y, size) =>
    {
        const float reach = 12f;
        var dx = Math.Max(reach - x, x - (size - reach));
        var dy = Math.Max(reach - y, y - (size - reach));
        if (dx < 0f && dy < 0f) return 0f;
        var away = Mathf.Sqrt(Math.Max(dx, 0f) * Math.Max(dx, 0f) + Math.Max(dy, 0f) * Math.Max(dy, 0f));
        var left = Mathf.Clamp01(1f - away / reach);
        return left * left * 0.55f;
    });

    /// <summary>Solid on the left, gone on the right.</summary>
    internal static Sprite FadeRight => Shape("fade", 64, 0, (x, _, size) => 1f - x / size);

    /// <summary>Gone at both sides, solid in the middle.</summary>
    internal static Sprite FadeOut => Shape("fades", 64, 0, (x, _, size) => 1f - Math.Abs(x / size * 2f - 1f));

    /// <summary>A line with soft edges, so that it stays smooth at an angle.</summary>
    internal static Sprite SoftLine => Shape("line", 16, 0, (_, y, size) => Mathf.Clamp01(1.6f - Math.Abs(y / size * 2f - 1f) * 1.6f));

    /// <summary>Solid at the top, gone at the bottom.</summary>
    internal static Sprite FadeDown => Shape("down", 64, 0, (_, y, size) => y / size);

    private static Sprite Shape(string name, int size, int border, Func<float, float, float, float> alpha)
    {
        if (Shapes.TryGetValue(name, out var known) && known != null) return known;
        var picture = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
                picture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha(x + 0.5f, y + 0.5f, size)));
        picture.Apply();
        var sprite = Sprite.Create(picture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return Shapes[name] = sprite;
    }
}
