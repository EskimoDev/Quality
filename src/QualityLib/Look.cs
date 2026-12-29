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
            Ui.Safely("the Home panels", HomePanels.Refresh);
            foreach (var page in ModPages.All) page.Refresh();
            GameParts.Refresh();
            ModMenu.Restyle();
        }
    }

    internal static bool IsGame => _style == MenuStyle.EM26;

    internal static Color C(int rgb, float a = 1f) => new((rgb >> 16) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, a);
    private static Color Pick(Color game, Color system) => IsGame ? game : system;

    internal static Color Shade => Pick(C(0x05070B, 0.72f), C(0x000000, 0.66f));
    internal static Color Window => Pick(C(0x2A313E), C(0x15171C));
    internal static Color WindowLow => Pick(C(0x171B24), C(0x15171C));
    internal static Color WindowLine => Pick(C(0x8C94A0), C(0x2B2F38));
    internal static Color Field => Pick(C(0x11151D), C(0x22252D));
    internal static Color Input => C(0x000000, 0.5f);
    internal static Color FieldLine => Pick(C(0x11151D), C(0x343944));
    internal static Color Main => C(0x2E9E5B);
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
    internal static Color OtherBar => Pick(C(0x6F6BD8, 0.9f), C(0x7C78E6, 0.6f)); // Blue-violet, apart from Bar in both styles.
    internal static Color Graph => Pick(C(0xE21BE6), C(0x4FD18B));

    // Draw each shape the first time it is needed.
    private static readonly Dictionary<string, Sprite> Shapes = new();

    /// <summary>A box with round corners, or square ones in the game's style.</summary>
    internal static Sprite Box(int radius) => IsGame ? null! : Rounded(radius);

    internal static Sprite Rounded(int radius) => Shape($"round{radius}", radius * 2 + 2, radius, (x, y, size) =>
    {
        var dx = Math.Max(0f, Math.Max(radius - x, x - (size - radius)));
        var dy = Math.Max(0f, Math.Max(radius - y, y - (size - radius)));
        return Mathf.Clamp01(radius - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
    });

    /// <summary>A thin line around an empty tick box.</summary>
    internal static Sprite TickEdge => Shape("tick", 16, 5, (x, y, size) =>
    {
        const float radius = 3f;
        var (dx, dy) = (Math.Max(radius - x, x - (size - radius)), Math.Max(radius - y, y - (size - radius)));
        var inside = radius - new Vector2(Math.Max(dx, 0f), Math.Max(dy, 0f)).magnitude - Math.Min(Math.Max(dx, dy), 0f); // How far from the outside.
        return Mathf.Clamp01(inside + 0.5f) * Mathf.Clamp01(1.5f - inside);
    });

    // Fallbacks for when the game's own images aren't available.
    internal static Sprite PanelFrame => Picture("frame", 32, 14, (x, y, size) =>
    {
        var dx = Math.Min(x, size - x);
        var dy = Math.Min(y, size - y);
        if (Math.Min(dx, dy) < 2f && Math.Max(dx, dy) < 13f) return C(0x535353);
        return Math.Min(dx, dy) < 1f ? C(0x323232) : C(0x000000, 0.16f);
    });

    // The fill, two-pixel rim and light outside it all brighten together.
    internal const float Light = 10f;
    internal static Sprite GreenButton => Picture("green", 64, 13, (x, y, size) =>
    {
        var dx = Light - Math.Min(x, size - x);
        var dy = Light - Math.Min(y, size - y);
        if (Math.Max(dx, dy) < -2f) return Color.Lerp(C(0x0B6227), C(0x0E8A37), (y - Light - 2f) / (size - 2f * Light - 4f));
        if (Math.Max(dx, dy) < 0f) return C(0x00FF60);
        var distance = new Vector2(Math.Max(dx, 0f), Math.Max(dy, 0f)).magnitude;
        var left = Mathf.Clamp01(1f - distance / Light);
        return C(0x00FF60, left * left * 0.35f);
    });

    /// <summary>The same frame in grey, for buttons that matter less. Nothing lights up around it.</summary>
    /// <remarks>Its rim lies 8 units inside, where the rim of the game's own is.</remarks>
    internal static Sprite GreyButton => Picture("grey", 64, 13, (x, y, size) =>
        (Math.Min(Math.Min(x, size - x), Math.Min(y, size - y)) - 8f) switch { < 0f => Color.clear, < 2f => C(0x8E949E), _ => C(0x2A2F39) });

    /// <summary>Solid on the left, gone on the right.</summary>
    internal static Sprite FadeRight => Shape("fade", 64, 0, (x, _, size) => 1f - x / size);

    /// <summary>Gone at both sides, solid in the middle.</summary>
    internal static Sprite FadeOut => Shape("fades", 64, 0, (x, _, size) => 1f - Math.Abs(x / size * 2f - 1f));

    /// <summary>A triangle that points up.</summary>
    internal static Sprite Arrow => Shape("arrow", 32, 0, (x, y, size) => Mathf.Clamp01((size - y) / 2f - Math.Abs(x - size / 2f) + 0.5f));

    /// <summary>A line with soft edges, so that it stays smooth at an angle.</summary>
    internal static Sprite SoftLine => Shape("line", 16, 0, (_, y, size) => Mathf.Clamp01(1.6f - Math.Abs(y / size * 2f - 1f) * 1.6f));

    /// <summary>Solid at the top, gone at the bottom.</summary>
    internal static Sprite FadeDown => Shape("down", 64, 0, (_, y, size) => y / size);

    private static Sprite Shape(string name, int size, int border, Func<float, float, float, float> alpha) =>
        Picture(name, size, border, (x, y, s) => new Color(1f, 1f, 1f, alpha(x, y, s)));

    private static Sprite Picture(string name, int size, int border, Func<float, float, float, Color> pixel)
    {
        if (Shapes.TryGetValue(name, out var known) && known != null) return known;
        var picture = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
                picture.SetPixel(x, y, pixel(x + 0.5f, y + 0.5f, size));
        picture.Apply();
        var sprite = Sprite.Create(picture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return Shapes[name] = sprite;
    }
}
