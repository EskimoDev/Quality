using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Quality.CardParts;

namespace Quality;

internal static class RosterSaleMail
{
    internal const string Card = "roster-sale";
    private const float Wide = 1094f, Hero = 432f;
    private static readonly Dictionary<string, Sprite> Fades = new();
    private static float _head = 0.5f;

    // Where they stand, the best first. The others are behind them, darker the further out.
    private static readonly (float Centre, float Bottom, float Height, float Light)[] Places5 =
    {
        (711f, 444f, 414f, 1f), (571f, 442f, 376f, 0.92f), (837f, 442f, 372f, 0.92f), (425f, 466f, 370f, 0.8f), (963f, 464f, 372f, 0.8f),
    };

    internal static void Attach()
    {
        EmailCards.Register(Plugin.Id, Card, Draw);
        EmailCards.RegisterQuestion(Plugin.Id, Card, card => Open(card.Data) is { Answered: false } letter && RosterSaleData.Day <= letter.Deadline);
    }

    private static RosterSaleData.Letter? Open(string key) =>
        RosterSale.IsOn && RosterSale.Book.Open is { } letter && letter.Key == key ? letter : null;

    private static void Draw(Panel panel, EmailCard card)
    {
        if (Open(card.Data) is not { } letter || DataTeams.Get(letter.Buyer) is not { } club) return;
        card.HidesLetter = true;
        card.Frame = Color.clear;
        var receiving = (letter.Academy ? club.GetAcademyTeam() : club) ?? club;
        panel.Box(box =>
        {
            var scale = box.sizeDelta.x / Wide;
            var root = Fill(box, Hex(0x141821), 0f, 0f, Wide, 814f).Rect;
            root.localScale = new Vector3(scale, scale, 1f);
            Banner(root, club, letter, scale);
            var y = Hero + 26f;
            var lines = card.Email.BodyBeforeContent.Split('\n');
            for (var i = 0; i < lines.Length && i < 3; i++)
                y += Write(root, lines[i], 18f, i == 0 ? White : Hex(0xdfe2e8), 42f, y, 1010f, 28f, bold: i == 0).Rect.sizeDelta.y;
            y += 38f;
            void Fact(float x, float width, string value, string label)
            {
                Strong(root, value, 32f, White, x, y, width, 40f);
                Write(root, label, 17f, Hex(0x9da1ad), x, y + 42f, width, 24f);
            }
            var leave = new DateTime((letter.Accepted ? letter.Leave : letter.Deadline + 1) * TimeSpan.TicksPerDay);
            Fact(42f, 232f, Deal.Money(letter.Price), T("for your academy's budget"));
            Fact(290f, 224f, letter.Academy ? T("Academy") : T("Main team"), T("where they will play"));
            Fact(530f, 314f, Places(receiving), T($"{receiving.Name} with their points"));
            Fact(860f, 210f, T($"{leave:d MMMM}"), T("the day they leave"));
            y += 132f;
            if (!letter.Answered)
            {
                NativeUi.Button(root, T("Accept"), () => RosterSale.Answer(card.Data, true)).Place(42f, y, 192f, 42f).Rect.name = "Accept roster";
                NativeUi.Button(root, T("Decline"), () => RosterSale.Answer(card.Data, false), ButtonColor.Red).Place(254f, y, 192f, 42f).Rect.name = "Decline roster";
                if (!letter.Asked) NativeUi.Button(root, T("Negotiate"), () => RosterSalePage.Open(), ButtonColor.Cyan).Place(466f, y, 192f, 42f).Rect.name = "Negotiate roster";
                else Write(root, T("This is their last offer."), 18f, White, 466f, y, 586f, 42f, bold: true);
            }
            else Write(root, letter.Asked ? T("You both agreed on this price.") : T("You accepted this offer."), 18f, White, 42f, y, 1010f, 40f, bold: true);
            var sent = new DateTime(card.Email.Date.Ticks);
            Write(root, T($"{sent:dddd, d MMMM yyyy}"), 15f, Hex(0x9da1ad), 42f, y + 58f, 1028f, 24f, TextAlignmentOptions.MidlineRight);
            root.sizeDelta = new Vector2(Wide, y + 102f);
            return root.sizeDelta.y * scale;
        });
    }

    private static void Banner(RectTransform root, DataTeam club, RosterSaleData.Letter letter, float scale)
    {
        var dark = Hex(0x071630);
        var tint = TintOf(club);
        var stage = Fill(root, dark, 0f, 0f, Wide, Hero).Rect;
        stage.gameObject.AddComponent<RectMask2D>();
        Paint(stage, Fade("Roster light", 128, 2, (x, _) => x), tint, 0f, 0f, Wide, Hero);
        if (!string.IsNullOrEmpty(club.LogoKey))
        {
            var logo = NativeUi.Logo(stage, club).Place(30f, 34f, 140f, 140f);
            if (logo.Rect.GetComponent<Image>().sprite is { } sprite)
                Icon(stage, sprite, -60f, -60f, 560f, 560f).color = new Color(1f, 1f, 1f, 0.03f); // The game mixes light, so this looks like a tenth.
            logo.Rect.SetAsLastSibling();
        }
        Word(stage, (string.IsNullOrWhiteSpace(club.Nick) ? club.Name : club.Nick).ToUpperInvariant(), Color.Lerp(tint, White, 0.45f) with { a = 0.85f });

        var wanted = Wanted(letter);
        for (var i = Math.Min(wanted.Count, Places5.Length) - 1; i >= 0; i--) Stand(stage, wanted[i], Places5[i], scale, Color.Lerp(dark, tint, 0.3f));

        Paint(stage, Fade("Roster shade", 2, 64, (_, y) => y), Hex(0x050e20, 0.9f), 0f, Hero - 120f, Wide, 120f);
        Write(stage, T("ACADEMY OFFER"), 18f, Hex(0xf7a02d), 42f, 196f, 280f, 28f, bold: true, spacing: 25f);
        Strong(stage, T("WE WANT"), 55f, White, 40f, 228f, 262f, 60f);
        Strong(stage, wanted.Count == 5 ? T("ALL FIVE") : T("THESE PLAYERS"), 55f, White, 40f, 288f, 262f, 60f);
        Write(stage, T($"{club.Name}, #{AnalystEventEngine.WorldPlace(club)} in the world"), 19f, Hex(0xdbe8fb), 42f, 364f, 330f, 28f);
    }

    internal static Color TintOf(DataTeam club)
    {
        var tint = SquadCards.ColorOf(club.HexColor) ?? Hex(0x1f66c4);
        var bright = 0.3f * tint.r + 0.59f * tint.g + 0.11f * tint.b;
        return bright > 0.5f ? Color.Lerp(Hex(0x000000), tint, 0.5f / bright) : tint; // A light club colour would swallow the name and the players.
    }

    internal static void Stand(Transform stage, DataPlayer player, (float Centre, float Bottom, float Height, float Light) place, float scale, Color nobody)
    {
        if (DrawPhoto(stage, player, place.Centre, place.Bottom, place.Height, scale, open: false, nobody: nobody) is not { } photo) return;
        var image = photo.Rect.GetComponent<Image>();
        var size = photo.Rect.sizeDelta;
        if (photo.Rect.GetComponent<ImageLoader>().loadedDefault)
        {
            if (Shape(image.sprite) is not { } shape) return;
            photo.Remove();
            size.x = size.y * shape.rect.width / shape.rect.height; // The copy has no empty edges. In the photo's room it would stand too far left.
            var (left, top) = (place.Centre - size.x * _head, place.Bottom - size.y);
            Icon(stage, shape, left - 6f, top, size.x, size.y).color = new Color(0f, 0f, 0f, 0.3f);
            Icon(stage, shape, left, top, size.x, size.y).color = Color.Lerp(Hex(0x000000), nobody, place.Light);
            return;
        }
        image.color = new Color(place.Light, place.Light, place.Light, 1f);
        Icon(stage, image.sprite, place.Centre - size.x / 2f - 6f, place.Bottom - size.y, size.x, size.y).color = new Color(0f, 0f, 0f, 0.3f);
        photo.Rect.SetAsLastSibling(); // In front of the shadow.
    }

    /// <summary>The middle of the head, from 0 on the left to 1 on the right. The silhouette isn't in the middle of its picture.</summary>
    private static float HeadOf(Color32[] pixels, int width, int height)
    {
        var (left, right, rows) = (width, -1, 0);
        for (var y = height - 1; y >= 0 && rows < height / 5; y--) // The top row is the last one.
        {
            var isEmpty = true;
            for (var x = 0; x < width; x++)
            {
                if (pixels[y * width + x].a < 200) continue;
                (left, right, isEmpty) = (Math.Min(left, x), Math.Max(right, x), false);
            }
            if (!isEmpty) rows++;
        }
        return right < left ? 0.5f : (left + right + 1) / 2f / width;
    }

    /// <summary>The game's silhouette in white and solid. Its own is so dark that every colour on it turns black.</summary>
    private static Sprite? Shape(Sprite sprite)
    {
        const string name = "Roster nobody";
        if (Fades.TryGetValue(name, out var cached) && cached != null) return cached;
        try
        {
            var (texture, area) = (sprite.texture, sprite.textureRect);
            var (width, height) = ((int)area.width, (int)area.height);
            var drawn = RenderTexture.GetTemporary(width, height, 0);
            var before = RenderTexture.active;
            var copy = new Texture2D(width, height, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            try
            {
                Graphics.Blit(texture, drawn, new Vector2(area.width / texture.width, area.height / texture.height), new Vector2(area.x / texture.width, area.y / texture.height));
                RenderTexture.active = drawn;
                copy.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
            }
            finally
            {
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(drawn);
            }
            Color32[] pixels = copy.GetPixels32();
            for (var i = 0; i < pixels.Length; i++)
            {
                var clear = 1f - pixels[i].a / 255f;
                pixels[i] = new Color32(255, 255, 255, (byte)((1f - clear * clear * clear * clear) * 255f));
            }
            _head = HeadOf(pixels, width, height);
            copy.SetPixels32(pixels);
            copy.Apply(false, true);
            var shape = Sprite.Create(copy, new Rect(0, 0, width, height), new Vector2(0f, 1f));
            shape.hideFlags = HideFlags.HideAndDontSave;
            return Fades[name] = shape;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"Could not copy the silhouette: {e.Message}");
            return null;
        }
    }

    /// <summary>The club's name behind the players, squeezed to its room.</summary>
    internal static void Word(Transform stage, string text, Color color, float x = 374f, float y = 72f, float room = 680f)
    {
        const float least = 0.6f;
        var part = Heavy(stage, text, 214f, color);
        var words = Tmp(part);
        var wide = WidthOf(part);
        var squeeze = Mathf.Min(1.1f, room / wide);
        if (squeeze < least)
        {
            words.fontSize *= squeeze / least;
            wide = WidthOf(part);
            squeeze = room / wide;
        }
        words.alignment = TextAlignmentOptions.CaplineLeft;
        part.Place(x + (room - wide * squeeze) / 2f, y, wide, 152f);
        part.Rect.localScale = new Vector3(squeeze, 1f, 1f);
    }

    /// <summary>One line in the game's heaviest letters. It gets smaller if it has to.</summary>
    internal static void Strong(Transform into, string text, float size, Color color, float x, float y, float width, float height)
    {
        var part = Heavy(into, text, size, color);
        if (WidthOf(part) is var wide && wide > width) Tmp(part).fontSize = Mathf.Floor(size * width / wide);
        part.Place(x, y + size * 0.35f, width, height); // The letters stand on the middle of the box, whatever they are.
    }

    private static NativeText Heavy(Transform into, string text, float size, Color color)
    {
        var font = SquadCards.Heavy();
        var part = Label(into, text, size, color, bold: font == null);
        var words = Tmp(part);
        if (font != null) words.font = font;
        (words.textWrappingMode, words.overflowMode, words.alignment) = (TextWrappingModes.NoWrap, TextOverflowModes.Overflow, TextAlignmentOptions.BaselineLeft);
        return part;
    }

    /// <summary>Everyone the club asked for, also who would rather stay. The best first.</summary>
    private static List<DataPlayer> Wanted(RosterSaleData.Letter letter) =>
        letter.Players.Select(seat => DataPlayers.Get(seat.Id)).Where(p => p != null).OrderByDescending(p => p.Rating).ToList();

    private static string Places(DataTeam receiving)
    {
        var buyer = AnalystEventEngine.WorldPlace(receiving);
        var academy = GlobalValues.DataTeam?.GetAcademyTeam();
        var ours = academy == null ? 0 : AnalystEventEngine.WorldPlace(academy);
        var after = RosterSaleRules.PlaceAfter(buyer, ours);
        if (after < 1) return "-";
        return buyer < 1 || after == buyer ? T($"#{after}") : T($"#{buyer} to #{after}");
    }

    internal static Sprite Fade(string name, int width, int height, Func<float, float, float> alpha)
    {
        if (Fades.TryGetValue(name, out var cached) && cached != null) return cached;
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave, // Kept between scenes.
        };
        var pixels = new Color32[width * height];
        for (var y = 0; y < height; y++)
        {
            var down = height == 1 ? 0f : 1f - y / (height - 1f);
            for (var x = 0; x < width; x++)
            {
                var across = width == 1 ? 0f : x / (width - 1f);
                pixels[y * width + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha(across, down)) * 255f));
            }
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        var sprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0f, 1f));
        sprite.hideFlags = HideFlags.HideAndDontSave;
        Fades[name] = sprite;
        return sprite;
    }

    internal static void Paint(Transform parent, Sprite sprite, Color color, float x, float y, float width, float height)
    {
        var image = new GameObject(sprite.texture.name).AddComponent<Image>();
        image.transform.SetParent(parent, false);
        image.sprite = sprite;
        image.color = color;
        image.raycastTarget = false;
        var rect = image.rectTransform;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
    }
}
