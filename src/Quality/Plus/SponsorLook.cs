using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Quality.CardParts;

namespace Quality;

/// <summary>The parts both tabs of the Sponsors page share: cards in the colour of a logo, white signs, headings, and the club's shirt.</summary>
internal static class SponsorLook
{
    internal const float Wide = TournamentStage.Wide;
    internal static readonly Color Pale = Hex(0xe6e9ee), Bar = Hex(0x4aa8ea), Warm = Hex(0xffb38f);
    // The game mixes colours in linear light, where a little white is already bright. The design has about 0.13 for it.
    internal static readonly Color Faint = new(1f, 1f, 1f, 0.05f);

    // Colours

    private static readonly (Color From, Color To) Plain = (Hex(0x46536b), Hex(0x10141d));
    private static readonly Dictionary<int, (Color From, Color To)> Known = new();
    private static readonly HashSet<int> DarkLogos = new();

    /// <summary>The strongest colour of a logo, dark enough for white words on it, and the same much darker. Slate for one without a colour.</summary>
    internal static (Color From, Color To) ColoursOf(Sprite? logo)
    {
        if (logo == null) return Plain;
        if (Known.TryGetValue(logo.GetInstanceID(), out var known)) return known;
        var found = Plain;
        try
        {
            const int side = 24, hues = 12;
            var (weights, sums) = (new float[hues], new Vector3[hues]);
            double light = 0, visible = 0;
            foreach (var pixel in SquadCards.PixelsOf(logo, side))
            {
                var (r, g, b) = (pixel.r / 255f, pixel.g / 255f, pixel.b / 255f);
                visible += pixel.a;
                light += pixel.a * SquadCards.Luminance(new Color(r, g, b));
                var (most, least) = (Math.Max(r, Math.Max(g, b)), Math.Min(r, Math.Min(g, b)));
                if (most < 0.2f || most - least < 0.25f * most) continue; // Black, grey and white.
                var weight = pixel.a / 255f * (most - least);
                var hue = most == r ? (g - b) / (most - least) : most == g ? 2f + (b - r) / (most - least) : 4f + (r - g) / (most - least);
                var bin = (int)((hue + 6.5f) * 2f) % hues; // Half a step on, so that red isn't cut in two.
                weights[bin] += weight;
                sums[bin] += new Vector3(r, g, b) * weight;
            }
            if (light < 0.2 * visible) DarkLogos.Add(logo.GetInstanceID());
            var best = Array.IndexOf(weights, weights.Max());
            if (weights[best] > side * side * 0.01f)
            {
                var mean = sums[best] / weights[best];
                mean *= 0.78f / Math.Max(mean.x, Math.Max(mean.y, mean.z));
                var from = new Color(mean.x, mean.y, mean.z);
                while (SquadCards.Luminance(from) > 0.13) from = Darker(from, 0.92f); // Yellow and light green go down most.
                found = (from, Darker(from, 0.24f));
            }
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"Could not read the colours of a logo: {e.Message}"); }
        return Known[logo.GetInstanceID()] = found;

        static Color Darker(Color color, float by) => new(color.r * by, color.g * by, color.b * by);
    }

    // Cards

    /// <summary>A card in the colours of the sponsor, with its logo large and faint in the corner. What goes over the edge is cut off.</summary>
    internal static (NativePart Card, Sprite? Logo) Card(Transform into, string name, DataSponsor sponsor, float x, float y, float width, float height)
    {
        var card = Fill(into, Color.clear, x, y, width, height);
        card.Rect.name = name;
        card.Rect.gameObject.AddComponent<RectMask2D>();
        var ghost = NativeUi.SponsorLogo(card.Rect, sponsor);
        var image = ghost.Rect.GetComponent<Image>();
        var (from, to) = ColoursOf(image.sprite);
        Paint(card, from, to, width, height);
        ghost.Rect.SetAsLastSibling();
        image.color = Faint;
        var side = Mathf.Min(height * 1.15f, width * 0.8f);
        ghost.PlaceInMiddle(width - side * 0.8f, -side * 0.16f, side, side);
        // Many logos have their name at the bottom, which would run through the words of the card. In a colour between the two, so that the card keeps its own.
        SquadCards.Draw(card.Rect, SquadCards.Soft("sponsor fade", 1, 64, (_, down) => (down - 0.2f) * 3.4f), Color.Lerp(to, from, 0.35f), 0f, 0f, width, height);
        SquadCards.Draw(card.Rect, SquadCards.Soft("sponsor foot of a card", 1, 64, (_, down) => (down - 0.5f) * 2f), to, 0f, 0f, width, height);
        return (card, image.sprite);
    }

    /// <summary>A card in two colours of its own.</summary>
    internal static NativePart Card(Transform into, string name, Color from, Color to, float x, float y, float width, float height)
    {
        var card = Fill(into, Color.clear, x, y, width, height);
        card.Rect.name = name;
        card.Rect.gameObject.AddComponent<RectMask2D>();
        Paint(card, from, to, width, height);
        return card;
    }

    private static void Paint(NativePart card, Color from, Color to, float width, float height)
    {
        card.Rect.GetComponent<Image>().color = to;
        SquadCards.Draw(card.Rect, SquadCards.Soft("sponsor ground", 32, 32, (across, down) => 1f - (0.34f * (1f - across) + 0.94f * down) / 0.85f), from, 0f, 0f, width, height);
    }

    /// <summary>Choose the plate by the logo itself, including black and grey pixels.</summary>
    internal static bool NeedsLightPlate(Sprite? logo)
    {
        ColoursOf(logo);
        return logo != null && DarkLogos.Contains(logo.GetInstanceID());
    }

    internal static void Logo(Transform into, Sprite? logo, float x, float y, float side, bool plate = true)
    {
        var ground = Fill(into, !plate ? Color.clear : NeedsLightPlate(logo) ? Hex(0xe9ecf1) : Hex(0x0d1018, 0.72f), x, y, side, side);
        ground.Rect.name = "Logo";
        if (logo == null) return;
        var pad = plate ? side * 0.08f : 0f;
        var part = Fill(ground.Rect, Color.white, 0f, 0f, side, side);
        var image = part.Rect.GetComponent<Image>();
        (image.sprite, image.preserveAspect) = (logo, true);
        part.PlaceInMiddle(pad, pad, side - 2f * pad, side - 2f * pad);
    }

    /// <summary>The orange line around what is picked.</summary>
    internal static void Frame(Transform into, float width, float height)
    {
        const float line = 3f;
        var frame = Fill(into, Color.clear, 0f, 0f, width, height).Rect;
        frame.name = "Picked";
        Fill(frame, SquadFacts.Orange, 0f, 0f, width, line);
        Fill(frame, SquadFacts.Orange, 0f, height - line, width, line);
        Fill(frame, SquadFacts.Orange, 0f, 0f, line, height);
        Fill(frame, SquadFacts.Orange, width - line, 0f, line, height);
    }

    /// <summary>A heading with its orange mark, and grey words at the other end.</summary>
    internal static void Head(Transform into, string text, string right, float x, float y, float width)
    {
        Diamond(into, SquadFacts.Orange, x + 8f, y);
        OneLine(into, text, 20f, White, x + 24f, y - 14f, width * 0.45f, 28f, bold: true, least: Least);
        if (right != "") OneLine(into, right, 16f, Soft, x + width * 0.45f + 30f, y - 14f, width * 0.55f - 30f, 28f, TextAlignmentOptions.MidlineRight, least: Least);
    }

    /// <summary>Label and value pairs from the right end of the row with the tabs.</summary>
    internal static void Facts(Transform into, params (string Label, string Value)[] facts)
    {
        var x = Wide;
        var left = (into.Find("Tabs")?.TryCast<RectTransform>()?.sizeDelta.x ?? 0f) + 30f;
        var labels = new List<(NativeText Words, float Width, float Gap)>();
        foreach (var (label, value) in facts)
        {
            Add(value, White, true, 10f);
            Add(label, Soft, false, 30f);
        }
        var available = Wide - left - labels.Sum(l => l.Gap);
        var scale = Mathf.Clamp01(available / Mathf.Max(1f, labels.Sum(l => l.Width)));
        foreach (var (words, width, gap) in labels)
        {
            var wide = width * scale;
            if (scale < 1f)
            {
                var text = Tmp(words);
                (text.fontSize, text.textWrappingMode, text.overflowMode) = (15f, TextWrappingModes.NoWrap, TextOverflowModes.Ellipsis);
                words.Tooltip(words.Text);
            }
            words.Place(x - wide, 6f, wide, 24f);
            x -= wide + gap;
        }

        void Add(string text, Color ink, bool bold, float gap)
        {
            var words = Label(into, text, 16f, ink, bold);
            labels.Add((words, WidthOf(words), gap));
        }
    }

    /// <summary>The arena that Quality has for its cards about a Major. It is three times as wide as high, and what goes over the edge is cut off.</summary>
    internal static Transform Stage(Transform into, float y, float width, float height)
    {
        var stage = Fill(into, Hex(0x0b0618), 0f, y, width, height);
        stage.Rect.name = "Stage";
        stage.Rect.gameObject.AddComponent<RectMask2D>();
        var high = Mathf.Max(height, width / 3f);
        // Mostly cut at the top, so that a low stage still shows the podium.
        DrawArt(Fill(stage.Rect, Color.clear, 0f, -0.72f * (high - height), 0f, 0f).Rect, "major-arena.jpg", high * 3f, high);
        return stage.Rect;
    }

    /// <summary>The same with a sponsor's logo on the podium and its colour at the other end.</summary>
    internal static Transform Stage(Transform into, DataSponsor sponsor, float y, float width, float height)
    {
        var stage = Stage(into, y, width, height);
        var ghost = NativeUi.SponsorLogo(stage, sponsor);
        var image = ghost.Rect.GetComponent<Image>();
        var color = ColoursOf(image.sprite).From;
        SquadCards.Draw(stage, SquadCards.Soft("sponsor dark", 64, 1, (across, _) => (across - 0.26f) * 6f), Hex(0x0a0c12, 0.62f), 0f, 0f, width, height); // Behind the words.
        SquadCards.Draw(stage, SquadCards.Soft("sponsor side", 64, 1, (across, _) => (across - 0.4f) / 0.6f), color with { a = 0.85f }, 0f, 0f, width, height);
        ghost.Rect.SetAsLastSibling();
        image.color = Faint;
        ghost.PlaceInMiddle(width - 530f, -90f, 640f, 640f); // So large that a name at the bottom of the logo is cut off.
        Logo(stage, image.sprite, 181f, 54f, 240f, plate: false); // Its foot is on the podium.
        return stage;
    }

    internal static string Tier(DataSponsor sponsor)
    {
        string kind;
        try { kind = SponsorFilter.TypeName(sponsor.Type); } // In the player's language.
        catch (Exception) { kind = ""; }
        return string.IsNullOrEmpty(kind) ? T($"Tier {sponsor.Tier}") : T($"{kind}, tier {sponsor.Tier}");
    }

    internal static string Many(double count) => count >= 1_000_000 ? T($"{count / 1_000_000:0.#} million") : T($"{Math.Round(count):N0}");

    internal static void Lines(Transform into, string text, float size, Color ink, float x, float y, float wide, float high, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft)
    {
        var words = Tmp(Label(into, text, size, ink).Place(x, y, wide, high));
        words.textWrappingMode = TextWrappingModes.Normal;
        words.alignment = align;
        words.overflowMode = TextOverflowModes.Ellipsis;
        (words.fontSizeMin, words.fontSizeMax, words.enableAutoSizing) = (15f, size, true);
    }

    // White signs, drawn once

    internal static Sprite Shield => SquadCards.Soft("sponsor shield", 72, 72, (x, y) =>
    {
        var across = Mathf.Abs(x - 0.5f);
        var side = y < 0.5f ? 0.38f : 0.38f * Mathf.Sqrt(Mathf.Max(0f, 1f - (y - 0.5f) * (y - 0.5f) / 0.2209f));
        var inside = Mathf.Min(side - across, y - 0.04f - 0.34f * across);
        var tick = Mathf.Min(ToLine(x, y, 0.32f, 0.5f, 0.45f, 0.63f), ToLine(x, y, 0.45f, 0.63f, 0.69f, 0.37f));
        return Mathf.Min(inside, tick - 0.045f) * 72f;
    });

    internal static Sprite Crowd => SquadCards.Soft("sponsor crowd", 72, 72, (x, y) =>
    {
        var beside = x < 0.5f ? 0.18f : 0.82f;
        var middle = Mathf.Max(0.15f - Far(x, y, 0.5f, 0.31f), Mathf.Min(0.85f - y, (1f - Far((x - 0.5f) / 0.27f, (y - 0.85f) / 0.34f, 0f, 0f)) * 0.27f));
        var others = Mathf.Max(0.105f - Far(x, y, beside, 0.43f), Mathf.Min(0.85f - y, (1f - Far((x - beside) / 0.18f, (y - 0.85f) / 0.27f, 0f, 0f)) * 0.18f));
        return Mathf.Max(middle, Mathf.Min(others, -middle - 0.03f)) * 72f; // A gap around the one in front.
    });

    internal static Sprite Cup => SquadCards.Soft("sponsor cup", 72, 72, (x, y) =>
    {
        var across = Mathf.Abs(x - 0.5f);
        var bowl = Mathf.Min(y - 0.07f, (y < 0.36f ? 0.23f : 0.23f * Mathf.Sqrt(Mathf.Max(0f, 1f - (y - 0.36f) * (y - 0.36f) / 0.0729f))) - across);
        var stem = Mathf.Min(0.045f - across, Mathf.Min(y - 0.6f, 0.8f - y));
        var foot = Mathf.Min(0.19f - across, Mathf.Min(y - 0.78f, 0.92f - y));
        var handle = 0.032f - Mathf.Abs(Far(across, y, 0.23f, 0.25f) - 0.15f);
        return Mathf.Max(Mathf.Max(bowl, stem), Mathf.Max(foot, handle)) * 72f;
    });

    internal static Sprite SignOf(SponsorDeal deal) => deal switch { SponsorDeal.Audience => Crowd, SponsorDeal.Results => Cup, _ => Shield };
    internal static Sprite SignOf(SponsorGoal goal) => goal switch { SponsorGoal.Keep => Shield, SponsorGoal.Country => Crowd, _ => Cup };

    private static float Far(float x, float y, float toX, float toY) => Mathf.Sqrt((x - toX) * (x - toX) + (y - toY) * (y - toY));

    private static float ToLine(float x, float y, float fromX, float fromY, float toX, float toY)
    {
        var (dx, dy) = (toX - fromX, toY - fromY);
        var at = Mathf.Clamp01(((x - fromX) * dx + (y - fromY) * dy) / (dx * dx + dy * dy));
        return Far(x, y, fromX + at * dx, fromY + at * dy);
    }
}

/// <summary>
/// The shirt with the sponsors on it, which the game draws on its Sponsors page. It is no part of the interface but stands behind it, so it is moved
/// to a free place of ours, and back before the game shows its own page again.
/// </summary>
internal static class SponsorShirt
{
    private static bool _failed, _moved;

    private static ChooseOfSponsors? Chooser => MainWindows._instance?._sponsors?.TryCast<SponsorsWindow>()?._overview?._sponsors;

    internal static bool Exists
    {
        get
        {
            try { return !_failed && Chooser?._shirtController is { } shirt && shirt != null && shirt.shirtGo != null && shirt.mainCamera != null; }
            catch (Exception e) { return Failed(e); }
        }
    }

    /// <summary>Work for the first moments of a page: it can still be sliding in, and the game places the shirt a little after it has opened.</summary>
    /// <param name="area">Where the shirt goes, or null to hide it.</param>
    internal static Func<bool> Follow(RectTransform? area)
    {
        var until = Time.unscaledTime + 1.5f;
        Vector3? last = null;
        return () =>
        {
            try
            {
                if (_failed || Chooser?._shirtController is not { } shirt || shirt == null) return false;
                if (area == null)
                {
                    if (shirt.gameObject.activeSelf) shirt.UpdatePosition(false, null, true, true, false);
                    _moved = true;
                }
                else if (last != area.position || !shirt.gameObject.activeSelf)
                {
                    last = area.position;
                    _moved = true;
                    shirt.SetViewScale(shirt.FitMultiplier(area, 0.95f, 0.8f), false);
                    shirt.UpdatePosition(true, area, true, true, true); // Only one that turns to the front is placed again.
                }
                return Time.unscaledTime < until;
            }
            catch (Exception e) { return Failed(e); }
        };
    }

    /// <summary>As the game has it.</summary>
    /// <param name="onPage">False when another page opens. The game then places the shirt itself the next time.</param>
    internal static void GiveBack(bool onPage)
    {
        if (!_moved) return;
        _moved = false;
        try
        {
            var chooser = Chooser;
            if (chooser == null || chooser._shirtController is not { } shirt || shirt == null) return;
            shirt.SetViewScale(1f, false);
            if (!onPage) return;
            // As it does when its page opens: hidden first, because one that is there already stays where it is.
            shirt.UpdatePosition(false, null, true, false, false);
            if (chooser._onlyMySponsors || chooser._currentSponsor == null)
                shirt.UpdatePosition(true, null, true, false, false);
        }
        catch (Exception e) { Failed(e); }
    }

    private static bool Failed(Exception error)
    {
        if (!_failed) Plugin.Logger.LogError($"The shirt can't be shown on the Sponsors page. {error}");
        _failed = true;
        return false;
    }
}
