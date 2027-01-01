using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Quality.CardParts;

namespace Quality;

/// <summary>The five starters at the top of the Squad page: the flag as cloth, the name in the club's colour, and the player in front of both.</summary>
internal sealed class SquadCards
{
    internal const float Wide = 282f, High = 337f;

    private const float NameTop = 216f, PhotoBottom = 228f, Above = 14f, Centre = 149f, Side = 17f;

    private static readonly Color Ground = Hex(0x12151d), Foot = Hex(0x0d0f15), Olive = Hex(0x6a6021);

    private readonly SquadFacts _facts;
    private readonly List<(DataPlayer Player, NativePart Card, NativePart Mark)> _cards = new();
    private readonly List<NativePart> _figures = new();

    /// <param name="wide">From the left edge of the first card to the right edge of the last.</param>
    internal SquadCards(Transform into, SquadFacts facts, float y, float wide, Action<DataPlayer> pick)
    {
        _facts = facts;
        var starters = facts.In(SquadGroup.Starters).Take(5).ToList();
        for (var i = 0; i < 5; i++)
        {
            var x = i * (wide - Wide) / 4f;
            if (i < starters.Count) DrawCard(into, starters[i].Player, x, y, pick);
            else Write(Fill(into, Hex(0x1b1e29, 0.7f), x, y, Wide, High).Rect, T("Free place"), 17f, SquadFacts.Grey, 0f, 0f, Wide, High, TextAlignmentOptions.Midline);
        }
    }

    /// <summary>Only moves the light, so that nothing is drawn again.</summary>
    internal void Mark(IReadOnlyCollection<string> ids)
    {
        foreach (var (player, _, mark) in _cards) mark.Visible = ids.Contains(player.Id);
    }

    internal void ShowFigures(SquadTab tab)
    {
        foreach (var old in _figures) old.Remove();
        _figures.Clear();
        var figures = SquadFacts.FiguresOf(tab);
        const float room = Wide - Side - 8f;
        var each = room / figures.Length;
        foreach (var (player, card, _) in _cards)
        {
            var row = Fill(card.Rect, Color.clear, Side, 287f, room, 42f);
            row.Rect.name = "Figures";
            _figures.Add(row);
            for (var i = 0; i < figures.Length; i++)
            {
                var value = _facts.Value(player, figures[i]);
                OneLine(row.Rect, SquadFacts.NameOf(figures[i]), 14f, SquadFacts.Grey, i * each, 0f, each - 4f, 18f, least: Least);
                OneLine(row.Rect, value.Text, 16f, value.Ink, i * each, 18f, each - 4f, 22f, bold: true, least: Least);
            }
        }
    }

    private void DrawCard(Transform into, DataPlayer player, float x, float y, Action<DataPlayer> pick)
    {
        var card = Fill(into, Color.clear, x, y, Wide, High);
        card.Rect.name = $"Card {player.Id}";
        card.Clickable(() => pick(player)); // First, so that the whole card catches the mouse.
        var ground = Fill(card.Rect, Ground, 0f, 0f, Wide, High);
        ground.Rect.gameObject.AddComponent<RectMask2D>();
        DrawGround(ground, player);
        DrawPlayer(card.Rect, ground.Rect, player);
        Draw(card.Rect, Soft("foot", 1, 64, (_, down) => down < 0.3f ? down / 0.3f * 0.86f : 0.86f + (down - 0.3f) / 0.7f * 0.08f), Foot, 0f, 166f, Wide, High - 166f);

        var mark = NativeUi.Fade(card.Rect, Olive).Place(0f, NameTop, Wide, 38f);
        mark.Visible = false;
        DrawRoles(card.Rect, player);
        OneLine(card.Rect, FullName(player), 19f, SquadFacts.Ink, 8f, NameTop, Wide - 16f, 38f, TextAlignmentOptions.Midline, least: Least);
        DrawSkill(card.Rect, _facts, player, Side, 261f);
        DrawState(card.Rect, player);
        _cards.Add((player, card, mark));
    }

    /// <summary>The stars for someone's skill, or a question mark if the scout can't judge them.</summary>
    internal static void DrawSkill(Transform into, SquadFacts facts, DataPlayer player, float x, float y)
    {
        const float wide = 64f, high = 16f;
        if (facts.IsHidden(player)) OneLine(into, "?", 15f, SquadFacts.Grey, x, y - 2f, wide, high + 4f, least: Least);
        else NativeUi.Stars(into, player.Rating / 4f).Place(x, y, wide, high);
    }

    /// <summary>The first name, the nick in quotes and the last name.</summary>
    internal static string FullName(DataPlayer player) => $"{player.Name} <b>\"{player.Nick}\"</b> {player.Surname}".Trim();

    // Behind the player

    private void DrawGround(NativePart ground, DataPlayer player)
    {
        var cloth = Fill(ground.Rect, Color.clear, 0f, 0f, Wide, High);
        Draw(ground.Rect, Soft("hem", 1, 64, (_, down) => down / 0.45f), Ground, 0f, 180f, Wide, High - 180f); // The cloth ends above the foot of the card.
        NativeUi.Fade(ground.Rect, new Color(0.04f, 0.05f, 0.07f, 0.5f)).Place(0f, 0f, 130f, High); // For the roles.
        Draw(ground.Rect, Soft("light", 64, 64, (across, down) => 1f - 2f * new Vector2(across - 0.5f, down - 0.5f).magnitude), new Color(150 / 255f, 165 / 255f, 195 / 255f, 0.3f), 0f, -60f, 300f, 340f);
        var name = DrawName(ground.Rect, player.Nick ?? "");
        Tmp(name).color = InkOn(Ground, Ground);
        FlagCloth.Get(player.Country ?? "", flag =>
        {
            const int left = 34, top = 26, letters = 80, tall = 90; // Where the card lies on the cloth, and the letters on the card.
            if (!ground.Exists) return; // The page has been drawn again since.
            var picture = Icon(cloth.Rect, flag.Sprite, -left, -top, FlagCloth.Width, FlagCloth.Height);
            picture.preserveAspect = false;
            Tmp(name).color = InkOn(flag.Average(10 + left, letters + top, 75, tall), flag.Average(200 + left, letters + top, 72, tall));
        }, () => ground.Exists && SquadPage.IsShown);

        Color InkOn(Color before, Color after) => InkFor(ColorOf(_facts.Team.HexColor), ColorOf(_facts.Team.AltHexColor), before, after) with { a = 0.92f };
    }

    /// <summary>The nick in very large letters, squeezed to the width of the card.</summary>
    /// <param name="leftAligned">Uses the full width and shrinks the letters if squeezing alone would make them too narrow.</param>
    internal static NativeText DrawName(Transform ground, string nick, float width = Wide, float top = 61f, float size = 128f,
        bool leftAligned = false, float widest = 1.4f)
    {
        var room = leftAligned ? width : width - 20f;
        var heavy = Heavy();
        var part = Label(ground, nick.ToUpperInvariant(), size, White, bold: heavy == null);
        var words = Tmp(part);
        if (heavy != null) words.font = heavy;
        (words.textWrappingMode, words.overflowMode, words.alignment) = (TextWrappingModes.NoWrap, TextOverflowModes.Overflow, TextAlignmentOptions.CaplineLeft);
        if (leftAligned) words.richText = false;
        var wide = WidthOf(part);
        if (leftAligned && wide * 0.8f > room)
        {
            words.fontSize = Mathf.Floor(size * room / (wide * 0.8f));
            wide = WidthOf(part);
        }
        var scale = Mathf.Min(widest, room / wide);
        if (leftAligned) part.Place(0f, top + (size - words.fontSize), wide, words.fontSize);
        else part.Place(10f + (room - wide * scale) / 2f, top, wide, size);
        part.Rect.localScale = new Vector3(scale, 1f, 1f);
        return part;
    }

    private static TMP_FontAsset? _heavy;
    private static bool _hasLooked;

    /// <summary>The heaviest of the game's fonts, or null if none has such a name.</summary>
    internal static TMP_FontAsset? Heavy()
    {
        if (_hasLooked) return _heavy != null ? _heavy : null;
        _hasLooked = true;
        var fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>().Where(f => f != null).ToList();
        foreach (var weight in new[] { "Black", "Heavy", "ExtraBold" })
            if (_heavy == null) _heavy = fonts.Find(f => f.name.Contains(weight, StringComparison.OrdinalIgnoreCase));
        Plugin.Logger.LogDebug($"The names on Squad are in {(_heavy != null ? _heavy.name : "the usual font")}.");
        return _heavy;
    }

    // The player

    private static void DrawPlayer(Transform card, Transform ground, DataPlayer player)
    {
        // The head stands above the card, but nothing goes over its sides.
        var frame = Fill(card, Color.clear, 0f, -Above, Wide, PhotoBottom + Above).Rect;
        frame.gameObject.AddComponent<RectMask2D>();
        if (DrawPhoto(frame, player, Centre, PhotoBottom + Above, PhotoBottom + Above, 1f, open: false) is not { } photo) return;
        var image = photo.Rect.GetComponent<Image>();
        image.raycastTarget = true; // For the game's menu on a right-click. A left click still goes to the card.
        if (photo.Rect.GetComponent<ImageLoader>().loadedDefault) return;
        var (sprite, size) = (image.sprite, photo.Rect.sizeDelta);
        if (HasGround(player, sprite))
        {
            var smaller = PhotoBottom / (PhotoBottom + Above);
            size *= smaller;
            photo.Place(Centre - size.x / 2f, PhotoBottom + Above - size.y, size.x, size.y);
            return;
        }
        const int copies = 8;
        const float spread = 6f;
        for (var i = 0; i < copies; i++)
        {
            var angle = i * 2f * Mathf.PI / copies;
            Icon(ground, sprite, Centre - size.x / 2f + spread * Mathf.Cos(angle), PhotoBottom - size.y + spread * Mathf.Sin(angle), size.x, size.y).color = new Color(0f, 0f, 0f, 0.1f);
        }
    }

    /// <summary>The flag as cloth with a player's head and shoulders in front of it. The head stands a little above.</summary>
    /// <param name="centre">Where the player stands, from the left edge.</param>
    /// <param name="photo">How high the whole photo is. Only its top shows.</param>
    /// <param name="isBanner">Whether words stand beside the player. Then the flag is as wide as the player needs, and runs out into its own colour.</param>
    /// <param name="fades">Whether the flag of a banner runs out to the right.</param>
    /// <param name="soft">How wide the flag of a banner runs out to the left, into what is behind it. Then nothing else is drawn as its ground.</param>
    internal static void DrawBust(Transform into, DataPlayer player, float x, float y, float width, float height, float centre, float photo, float above, bool isBanner = false, float flagWide = 230f,
        DataTeam? club = null, Func<bool>? isShown = null, bool fades = true, float soft = 0f)
    {
        var ground = Fill(into, soft > 0f ? Color.clear : Ground, x, y, width, height);
        var behind = Fill(into, Color.clear, x, y, width, height); // For the flag, which comes later than the photo.
        var name = isBanner ? DrawName(Fill(into, Color.clear, x, y, width, height).Rect, player.Nick ?? "", centre * 2f, (height - 128f) / 2f) : null;
        FlagCloth.Get(player.Country ?? "", flag =>
        {
            if (!ground.Exists) return; // The page has been drawn again since.
            var wide = isBanner ? flagWide : width;
            DrawFlagBand(behind.Rect, player.Country!, flag, wide, height, soft);
            if (!isBanner) return;
            // The rest has the flag's own colour, dark enough for words.
            var rest = Color.Lerp(flag.Average(0, 0, FlagCloth.Width, FlagCloth.Height), Ground, 0.5f) with { a = 1f };
            if (soft <= 0f) ground.Rect.GetComponent<Image>().color = rest;
            if (name != null) Tmp(name).color = InkFor(ColorOf(club?.HexColor), ColorOf(club?.AltHexColor),
                flag.Average(10, 70, 75, 140), flag.Average(215, 70, 75, 140));
            if (fades) Draw(behind.Rect, Soft("edge", 128, 1, (across, _) => Mathf.SmoothStep(0f, 1f, (across - 0.4f) / 0.4f)), rest, 0f, 0f, wide + 1f, height);
        }, () => ground.Exists && (isShown?.Invoke() ?? SquadPage.IsShown));

        DrawBustPhoto(into, player, x, y, width, height, centre, photo, above);
    }

    internal static NativePart? DrawBustPhoto(Transform into, DataPlayer player, float x, float y, float width, float height, float centre, float photo,
        float above, Color? nobody = null)
    {
        var frame = Fill(into, Color.clear, x, y - above, width, height + above).Rect;
        frame.gameObject.AddComponent<RectMask2D>();
        if (DrawPhoto(frame, player, centre, photo, photo, 1f, open: false, nobody: nobody) is not { } picture) return null;
        var size = picture.Rect.sizeDelta;
        picture.Place(centre - size.x / 2f, 0f, size.x, size.y); // A small picture would otherwise hang too low.
        picture.Rect.GetComponent<Image>().raycastTarget = true; // For the game's menu on a right-click.
        return picture;
    }

    // A cut picture avoids a thin line of the flag at the edges of a mask.
    internal static void DrawFlagBand(Transform into, string country, FlagCloth flag, float width, float height, float soft = 0f) =>
        Icon(into, BandOf(country, flag, height / width, soft / width), 0f, 0f, width, height).preserveAspect = false;

    private static readonly Dictionary<(string Country, int High, int Soft), Sprite> Bands = new();

    /// <summary>A band of a flag's cloth over its whole width, a little above the middle.</summary>
    /// <param name="shape">Its height as a share of its width.</param>
    /// <param name="soft">Over which share of its width it runs out to the left.</param>
    private static Sprite BandOf(string country, FlagCloth flag, float shape, float soft)
    {
        var high = Mathf.Clamp(Mathf.RoundToInt(FlagCloth.Width * shape), 1, FlagCloth.Height);
        var edge = Mathf.RoundToInt(FlagCloth.Width * soft);
        if (Bands.TryGetValue((country, high, edge), out var known) && known != null) return known;
        // Pictures of the engine begin at the bottom.
        var area = new Rect(0f, Mathf.Round((FlagCloth.Height - high) * 0.6f), FlagCloth.Width, high);
        var cloth = flag.Sprite.texture;
        if (edge > 0)
        {
            var (from, all, cut) = ((int)area.y * FlagCloth.Width, cloth.GetPixels32(), new Color32[FlagCloth.Width * high]);
            for (var i = 0; i < cut.Length; i++)
            {
                var color = all[from + i];
                color.a = (byte)Mathf.RoundToInt(255f * Mathf.SmoothStep(0f, 1f, (i % FlagCloth.Width + 0.5f) / edge));
                cut[i] = color;
            }
            cloth = new Texture2D(FlagCloth.Width, high, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            cloth.SetPixels32(cut);
            cloth.Apply();
            area.y = 0f;
        }
        var band = Sprite.Create(cloth, area, new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        band.hideFlags = HideFlags.HideAndDontSave;
        return Bands[(country, high, edge)] = band;
    }

    private static readonly Dictionary<(string Player, int Sprite), bool> Grounds = new();

    /// <summary>Whether a photo fills its corners, as one that somebody added can. The game's own are cut out.</summary>
    private static bool HasGround(DataPlayer player, Sprite sprite)
    {
        var key = (player.Id, sprite.GetInstanceID());
        if (Grounds.TryGetValue(key, out var known)) return known;
        var found = false;
        try
        {
            const int side = 16;
            var pixels = PixelsOf(sprite, side);
            found = pixels[(side - 1) * side].a > 229 && pixels[side * side - 1].a > 229;
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"Could not look at the photo of {player.Nick}: {e.Message}"); }
        return Grounds[key] = found;
    }

    /// <summary>
    /// A picture in a few pixels, in rows from the bottom left corner. The colours of the game's pictures can't be read directly, so the graphics
    /// card makes a tiny copy first.
    /// </summary>
    internal static Color32[] PixelsOf(Sprite sprite, int side) => PixelsOf(sprite, side, side);

    internal static Color32[] PixelsOf(Sprite sprite, int width, int height)
    {
        var (texture, area) = (sprite.texture, sprite.textureRect);
        var drawn = RenderTexture.GetTemporary(width, height, 0);
        var before = RenderTexture.active;
        var copy = new Texture2D(width, height, TextureFormat.RGBA32, false);
        try
        {
            Graphics.Blit(texture, drawn, new Vector2(area.width / texture.width, area.height / texture.height), new Vector2(area.x / texture.width, area.y / texture.height));
            RenderTexture.active = drawn;
            copy.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
            return copy.GetPixels32();
        }
        finally
        {
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(drawn);
            UnityEngine.Object.Destroy(copy);
        }
    }

    // Words

    internal const float PlateWide = 56f;

    /// <summary>The white slanted plate of the in-game leader.</summary>
    internal static void DrawPlate(Transform into, float x, float y)
    {
        const float high = 26f;
        Draw(into, Soft("plate", 56, 26, (across, down) => Mathf.Min(across * 56f - 4f * (1f - down), 56f - 4f * down - across * 56f) + 0.5f), Color.white, x, y, PlateWide, high);
        OneLine(into, "IGL", 18f, Hex(0x12141b), x + 5f, y, PlateWide - 10f, high, TextAlignmentOptions.Midline, bold: true, least: Least);
    }

    private static void DrawRoles(Transform card, DataPlayer player)
    {
        const float x = 19f, room = 120f;
        var y = 12f;
        if (player.IsIGL)
        {
            DrawPlate(card, x, y - 2f);
            y += 25f;
        }
        var isFirst = true;
        foreach (var role in SquadFacts.RolesOf(player))
        {
            var height = isFirst ? 26f : 22f;
            OneLine(card, role.ToUpperInvariant(), isFirst ? 17f : 15f, White, x, y, room, height, bold: isFirst, least: Least);
            y += height;
            isFirst = false;
        }
        if (PlusPlaces.MarkOf(player) is not { } promised) return;
        const float line = 18f, left = Wide - Side - room;
        OneLine(card, promised.Place.ToUpperInvariant(), 13f, White, left, 14f, room, line, TextAlignmentOptions.MidlineRight, bold: true, least: Least);
        OneLine(card, promised.Brief, 13f, promised.Ink, left, 14f + line, room, line, TextAlignmentOptions.MidlineRight, least: Least);
    }

    /// <summary>Health and mood. A click opens the game's window with what changed them.</summary>
    private static void DrawState(Transform card, DataPlayer player)
    {
        const float y = 259f, height = 20f, left = 90f, gap = 14f;
        var right = Wide - Side;
        var (status, statusInk) = SquadFacts.StatusOf(player);
        // Someone away with their country has one long line there, as on the game's page.
        if (CupDuty.WordsFor(player) == null)
        {
            var (mood, moodInk) = SquadFacts.MoodOf(player);
            var part = Label(card, mood, 15f, moodInk);
            var wide = Mathf.Min(90f, WidthOf(part));
            part.Remove();
            var words = OneLine(card, mood, 15f, moodInk, right - wide, y, wide, height, TextAlignmentOptions.MidlineRight, least: Least);
            if (player.MentalStatus != null) words.Clickable(() => SquadFacts.OpenMood(player));
            right -= wide + gap;
        }
        var health = Label(card, status, 15f, statusInk);
        var room = Mathf.Min(right - left, WidthOf(health));
        health.Remove();
        health = OneLine(card, status, 15f, statusInk, right - room, y, room, height, TextAlignmentOptions.MidlineRight, least: Least);
        if (player.PhysicalStatus != null) health.Clickable(() => SquadFacts.OpenStatus(player));
    }

    // Colours

    /// <summary>A club's colour as the game keeps it, with or without the # in front. Null if there is none.</summary>
    internal static Color? ColorOf(string? hex) =>
        !string.IsNullOrWhiteSpace(hex) && ColorUtility.TryParseHtmlString(hex.StartsWith("#") ? hex : "#" + hex, out var color) ? color with { a = 1f } : null;

    /// <summary>
    /// The colour for the large name: the club's first one if it can be told from the flag on both sides of the player, then the second one, then
    /// the first a little lighter, and otherwise white.
    /// </summary>
    internal static Color InkFor(Color? first, Color? second, Color left, Color right)
    {
        foreach (var color in new[] { first, second })
            if (color is { } own && Passes(own)) return own;
        if (first is { } club)
            for (var step = 1; step <= 3; step++)
                if (Color.Lerp(club, Color.white, step * 0.1f) is var lighter && Passes(lighter)) return lighter;
        return Hex(0xf5f6f8);

        bool Passes(Color color) => Luminance(color) >= 0.08 && IsClear(color, left) && IsClear(color, right);
    }

    private static bool IsClear(Color a, Color b)
    {
        var (one, other) = (Luminance(a), Luminance(b));
        var contrast = (Math.Max(one, other) + 0.05) / (Math.Min(one, other) + 0.05);
        var (p, q) = (Lab(a), Lab(b));
        var distance = Math.Sqrt(Math.Pow(p.L - q.L, 2) + Math.Pow(p.A - q.A, 2) + Math.Pow(p.B - q.B, 2));
        return contrast >= 1.35 && distance >= 58 || contrast >= 2.4 && distance >= 34;
    }

    private static double Linear(float value) => value <= 0.04045f ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    internal static double Luminance(Color color) => 0.2126 * Linear(color.r) + 0.7152 * Linear(color.g) + 0.0722 * Linear(color.b);

    /// <summary>The colour in numbers whose distance is about what the eye sees.</summary>
    private static (double L, double A, double B) Lab(Color color)
    {
        var (r, g, b) = (Linear(color.r), Linear(color.g), Linear(color.b));
        var x = Bent((0.4124 * r + 0.3576 * g + 0.1805 * b) / 0.9505);
        var y = Bent(0.2126 * r + 0.7152 * g + 0.0722 * b);
        var z = Bent((0.0193 * r + 0.1192 * g + 0.9505 * b) / 1.089);
        return (116 * y - 16, 500 * (x - y), 200 * (y - z));

        static double Bent(double t) => t > 0.008856 ? Math.Cbrt(t) : 7.787 * t + 16d / 116;
    }

    // Soft shapes

    private static readonly Dictionary<string, Sprite> Shapes = new();

    /// <summary>A white picture that is made once.</summary>
    /// <param name="alpha">How solid it is at a place, counted from 0 to 1 from the top left corner.</param>
    internal static Sprite Soft(string name, int width, int height, Func<float, float, float> alpha)
    {
        if (Shapes.TryGetValue(name, out var known) && known != null) return known;
        var picture = new Texture2D(width, height, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                picture.SetPixel(x, height - 1 - y, new Color(1f, 1f, 1f, Mathf.Clamp01(alpha((x + 0.5f) / width, (y + 0.5f) / height))));
        picture.Apply();
        var sprite = Sprite.Create(picture, new Rect(0f, 0f, width, height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return Shapes[name] = sprite;
    }

    internal static void Draw(Transform into, Sprite shape, Color color, float x, float y, float width, float height)
    {
        var image = Icon(into, shape, x, y, width, height);
        (image.color, image.preserveAspect) = (color, false);
    }
}
