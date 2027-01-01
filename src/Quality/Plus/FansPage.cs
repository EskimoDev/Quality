using System;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Quality.CardParts;
using static Quality.TournamentStage;

namespace Quality;

/// <summary>The page Fans under Business, while QP Finances is on: how many there are, what moved them, who brings them and what they pay.</summary>
internal static class FansPage
{
    private const float SideLeft = 1030f, SideWide = Wide - SideLeft, MainWide = 1000f;
    private static ModPage _page = null!;

    internal static void Attach()
    {
        _page = ModPages.Add(Plugin.Id, "fans", _ => T("Fans"), Draw, button: T("Fans"), icon: "news-icon-heart.png", after: "finances", isShown: () => Finances.IsActive);
        _page.Canvas = new Vector2(Wide, 980f);
    }

    /// <summary>After a day was settled.</summary>
    internal static void Renew() => _page.Refresh();

    /// <summary>After the option has changed.</summary>
    internal static void Switched()
    {
        ModPages.Refresh();
        Renew();
    }

    private static void Draw(ModPage page, Panel panel)
    {
        if (Finances.FansNow() is not { } sight)
        {
            panel.Note(T("QP Finances is off in this career. You can switch it on in the settings of Quality Plus."));
            return;
        }
        panel.Box(980f, box =>
        {
            NativeUi.Tabs(box, new[] { T("Overview") }, 0, _ => { }).Place(0f, 0f);
            var place = TeamPage.PlaceOf(sight.Club);
            SponsorLook.Facts(box, (T("World ranking"), place > 0 ? $"#{place}" : "-"), (T("Viewers in six months"), sight.Viewers is { } viewers ? SponsorLook.Many(viewers) : "-"));

            var (from, to) = DrawAll(box, sight);
            DrawYear(box, sight, from, to, Bright(from, 1f));
            DrawPay(box, sight, from, to);
            DrawStarters(box, sight);
        });
    }

    private static Color Bright(Color color, float most)
    {
        var by = most / Mathf.Max(0.01f, Mathf.Max(color.r, Mathf.Max(color.g, color.b)));
        return new Color(color.r * by, color.g * by, color.b * by);
    }

    /// <summary>All fans, with the club's logo on the podium.</summary>
    /// <returns>The colours of the logo.</returns>
    private static (Color From, Color To) DrawAll(Transform box, FanSight sight)
    {
        const float height = 340f, words = 602f;
        var stage = Fill(box, Hex(0x0d0a02), 0f, 50f, Wide, height).Rect;
        stage.name = "Fans hero";
        stage.gameObject.AddComponent<RectMask2D>();
        // As high as the stage in its own shape. A little is cut at the left, so that the words begin after the tower.
        const float artWide = height * 2026f / 413f;
        var art = DrawArt(Fill(stage, Color.clear, Wide - artWide, 0f, 0f, 0f).Rect, "major-stage.jpg", artWide, height);
        var logo = NativeUi.Logo(stage, sight.Club);
        var colours = SponsorLook.ColoursOf(logo.Rect.GetComponent<Image>().sprite);
        if (art.sprite != null) art.sprite = Lit(art.sprite, Bright(colours.From, 1f));
        SquadCards.Draw(stage, SquadCards.Soft("fans dark", 64, 1, (across, _) => (across - 0.28f) * 8f), Shade(0.5f), 0f, 0f, Wide, height); // Behind the words.
        SquadCards.Draw(stage, SquadCards.Soft("fans side", 64, 1, (across, _) => (across - 0.3f) / 0.7f), colours.From with { a = 0.8f }, 0f, 0f, Wide, height);
        SquadCards.Draw(stage, SquadCards.Soft("fans foot", 1, 64, (_, down) => down), Shade(0.85f, 0x080600), 0f, height - 150f, Wide, 150f);
        logo.Rect.SetAsLastSibling();
        logo.PlaceInMiddle(166f, 78f, 190f, 190f); // Its foot is on the podium.

        OneLine(stage, T($"The fans of {sight.Club.Name}").ToUpperInvariant(), 19f, SquadFacts.Orange, words, 28f, Wide - words - 30f, 28f, bold: true, spacing: 16f, least: Least);
        var all = DrawTitle(stage, T($"{sight.All:N0}"), words - 4f, 58f, 700f, 132f);
        var beside = words + WidthOf(all) + 24f;
        OneLine(stage, T("fans around the world"), 22f, White, beside, 120f, Wide - beside - 20f, 30f, least: Least);
        if (ChangeOf(sight) is { } change) OneLine(stage, change.Text, 20f, change.IsUp ? TrainingPage.Good : SponsorLook.Warm, beside, 152f, Wide - beside - 20f, 30f, bold: true, least: Least);

        Part(words, sight.Loyal, T("Loyal"), T("They stay when you lose"));
        Part(words + 330f, sight.All - sight.Loyal, T("Casual"), T("They come and go with results"));
        return colours;

        void Part(float x, double count, string name, string what)
        {
            DrawTitle(stage, T($"{count:N0}"), x, 222f, 310f, 40f);
            OneLine(stage, name, 19f, White, x + 2f, 266f, 310f, 26f, bold: true, least: Least);
            OneLine(stage, what, 16f, SponsorLook.Pale, x + 2f, 292f, 310f, 24f, least: Least);
        }
    }

    private static Sprite? _lit; // Made once for each colour.
    private static Color _light;

    /// <summary>The stage with its red light in the club's colour. White light stays white.</summary>
    private static Sprite Lit(Sprite stage, Color light)
    {
        if (_lit != null && _light == light) return _lit;
        try
        {
            const int width = 1520, height = 310;
            var pixels = SquadCards.PixelsOf(stage, width, height);
            for (var i = 0; i < pixels.Length; i++)
            {
                var pixel = pixels[i];
                var white = Math.Min(pixel.r, Math.Min(pixel.g, pixel.b));
                var red = pixel.r - white;
                pixels[i] = new Color32 { r = (byte)(white + red * light.r), g = (byte)(white + red * light.g), b = (byte)(white + red * light.b), a = 255 };
            }
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            texture.SetPixels32(pixels);
            texture.Apply();
            if (_lit != null)
            {
                UnityEngine.Object.Destroy(_lit.texture);
                UnityEngine.Object.Destroy(_lit);
            }
            _lit = Sprite.Create(texture, new Rect(0f, 0f, width, height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            _lit.hideFlags = HideFlags.HideAndDontSave;
            _light = light;
            return _lit;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"The stage of the Fans page stays red: {e.Message}");
            return stage;
        }
    }

    private static bool IsYear(FanSight sight) => sight.Months.Count > 1 && sight.Months[0].Month.AddYears(1) == sight.Months[^1].Month;

    private static (string Text, bool IsUp)? ChangeOf(FanSight sight)
    {
        if (sight.Months.Count < 2) return null;
        var (first, change) = (sight.Months[0].Month, sight.All - sight.Months[0].All);
        if (Math.Abs(change) < 1) return null;
        var isUp = change > 0;
        change = Math.Abs(change);
        return (IsYear(sight) ? isUp ? T($"Up {change:N0} in a year") : T($"Down {change:N0} in a year")
            : isUp ? T($"Up {change:N0} since {first:MMMM}") : T($"Down {change:N0} since {first:MMMM}"), isUp);
    }

    private static void DrawYear(Transform box, FanSight sight, Color from, Color to, Color light)
    {
        var isDrawn = sight.Months.Count > 1;
        SponsorLook.Head(box, !isDrawn || IsYear(sight) ? T("The last twelve months") : T($"Since {sight.Months[0].Month:MMMM}"), "", 0f, 418f, MainWide);
        var card = SponsorLook.Card(box, "Fans curve", Color.Lerp(to, from, 0.5f), to, 0f, 442f, MainWide, 330f).Rect;
        if (isDrawn) FanCurve.Draw(card, sight, light);
        else
        {
            OneLine(card, T($"The next count is on {sight.Next:d MMMM}"), 27f, White, 40f, 116f, MainWide - 80f, 40f, TextAlignmentOptions.Midline, bold: true, least: 16f);
            OneLine(card, T("Fans are counted on the 1st of each month. From then on you see here what moved them."), 17f, SponsorLook.Pale, 40f, 162f, MainWide - 80f, 28f, TextAlignmentOptions.Midline, least: Least);
        }
    }

    private static void DrawPay(Transform box, FanSight sight, Color from, Color to)
    {
        var card = SponsorLook.Card(box, "Fans pay", from, to, 0f, 788f, MainWide, 146f).Rect;
        var heart = NativeUi.Picture(card, typeof(FansPage).Assembly, "news-icon-heart.png");
        heart.Rect.GetComponent<Image>().color = SponsorLook.Faint;
        heart.PlaceInMiddle(790f, -22f, 190f, 190f);
        OneLine(card, T("They pay").ToUpperInvariant(), 19f, SquadFacts.Orange, 28f, 16f, 280f, 28f, bold: true, spacing: 16f, least: Least);
        DrawTitle(card, Deal.Money(sight.Pay), 26f, 46f, 290f, 58f);
        OneLine(card, T("a month for shirts and caps"), 17f, SponsorLook.Pale, 28f, 108f, 290f, 26f, least: Least);
        Part(330f, sight.LoyalPay, T("from loyal fans"));
        Part(560f, sight.Pay - sight.LoyalPay, T("from casual fans"));
        OneLine(card, T("More fans also bring"), 16f, White, 770f, 60f, 220f, 24f, bold: true, least: Least);
        OneLine(card, T("better sponsors and"), 16f, SponsorLook.Pale, 770f, 83f, 220f, 24f, least: Least);
        OneLine(card, T("more sticker money"), 16f, SponsorLook.Pale, 770f, 106f, 220f, 24f, least: Least);

        void Part(float x, int sum, string who)
        {
            DrawTitle(card, Deal.Money(sum), x, 54f, 215f, 34f);
            OneLine(card, who, 17f, SponsorLook.Pale, x + 1f, 98f, 215f, 26f, least: Least);
        }
    }

    // The most famous starter first, then two rows of smaller banners.

    private static void DrawStarters(Transform box, FanSight sight)
    {
        SponsorLook.Head(box, T("Who brings them"), T($"Fame from {Finances.BringsFrom} brings fans"), SideLeft, 418f, SideWide);
        var ground = Hex(0x12151d);
        var ink = SquadCards.InkFor(SquadCards.ColorOf(sight.Club.HexColor), SquadCards.ColorOf(sight.Club.AltHexColor), ground, ground);
        const float gap = 15f, small = (SideWide - gap) / 2f;
        for (var i = 0; i < sight.Starters.Count; i++)
        {
            var (player, brings) = sight.Starters[i];
            var star = i == 0;
            var (width, height) = star ? (SideWide, 236f) : (small, 112f);
            var (x, y) = star ? (SideLeft, 442f) : (SideLeft + (i - 1) % 2 * (small + gap), 694f + (i - 1) / 2 * 128f);
            var card = Fill(box, ground, x, y, width, height);
            card.Rect.name = $"Fans player {player.Id}";

            var (flagWidth, centre, photo, above, radius) = star ? (360f, 138f, 330f, 10f, 190f) : (150f, 60f, 168f, 8f, 88f);
            var (left, room) = star ? (278f, 287f) : (122f, 156f);
            var flagLayer = Fill(card.Rect, Color.clear, 0f, 0f, flagWidth, height);
            var country = player.Country ?? "";
            FlagCloth.Get(country, flag =>
            {
                if (flagLayer.Exists) SquadCards.DrawFlagBand(flagLayer.Rect, country, flag, flagWidth, height);
            }, () => flagLayer.Exists && flagLayer.Rect.gameObject.activeInHierarchy);
            var lights = Fill(card.Rect, Color.clear, 0f, 0f, width, height).Rect;
            lights.gameObject.AddComponent<RectMask2D>();
            var portrait = SquadCards.DrawBustPhoto(card.Rect, player, 0f, 0f, left, height, centre, photo, above, nobody: Hex(0x1a1a1a));
            var missing = portrait == null || portrait.Rect.GetComponent<ImageLoader>().loadedDefault;
            var light = SquadCards.Soft("fans halo", 64, 64, (across, down) => 1f - 2f * new Vector2(across - 0.5f, down - 0.5f).magnitude);
            SquadCards.Draw(lights, light, Hex(0xcdd7e8, missing ? 0.72f : 0.42f), centre - radius, height * 0.42f - radius, radius * 2f, radius * 2f);
            var (start, bend, alpha) = star ? (0.53f, 0.79f, 0.84f) : (0.60f, 0.82f, 0.88f);
            var edge = SquadCards.Soft(star ? "fans star edge" : "fans banner edge", 128, 1, (across, _) =>
                alpha * Mathf.InverseLerp(start, bend, across) + (1f - alpha) * Mathf.InverseLerp(bend, 0.99f, across));
            SquadCards.Draw(lights, edge, ground, 0f, 0f, flagWidth + 1f, height);
            SquadCards.Draw(card.Rect, SquadCards.Soft("fans banner shade", 1, 64, (_, down) => down * 0.7f),
                Hex(0x0d0f15), 0f, height * 0.7f, width, height * 0.3f);

            var name = SquadCards.DrawName(Fill(card.Rect, Color.clear, left, 0f, room, height).Rect, player.Nick ?? "",
                star ? room : room - 6f, star ? 16f : 8f, star ? 104f : 42f, leftAligned: true, widest: star ? 1.12f : 1f);
            Tmp(name).color = ink;
            OneLine(card.Rect, T($"Fame {player.PrRating}"), star ? 24f : 17f, White, left, star ? 134f : 57f, room, star ? 24f : 17f, bold: true, least: Least);
            var known = player.PrRating >= Finances.BringsFrom;
            var count = (long)Math.Round(brings);
            var words = known ? T(count, "Brings 1 fan", $"Brings {count:N0} fans") : T("Not famous enough yet");
            OneLine(card.Rect, words, star ? 30f : 17f, known ? Hex(0x27d845) : Hex(0xb6c1d1),
                left, star ? 170f : 81f, room, star ? 30f : 17f, bold: known, least: Least);
            card.Clickable(() => GamePages.OpenPlayer(player));
        }
    }
}
