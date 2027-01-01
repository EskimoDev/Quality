using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using QualityLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Quality;

/// <summary>
/// What the large cards in emails and the Hall of fame are made of. Sizes are in the card's own units, before it is scaled to the email.
/// </summary>
internal static class CardParts
{
    /// <summary>The look of a place in the top 20. The art is 1042 wide.</summary>
    /// <param name="Centre">Where the middle of its light is, for the player to stand in.</param>
    internal sealed record Theme(string Art, float Height, Color Ink, Color Edge, Color Wash, float Centre = 0f);

    internal static readonly Theme Gold = new("top20-gold.jpg", 402f, Hex(0xffce63), Hex(0xdba341), Hex(0x3b3022), 521f);
    internal static readonly Theme Silver = new("top20-silver.jpg", 400f, Hex(0xdbedff), Hex(0x9ebcd9), Hex(0x28384b), 185f);
    internal static readonly Theme Bronze = new("top20-bronze.jpg", 398f, Hex(0xffa266), Hex(0xd67a43), Hex(0x412921), 632f);

    /// <summary>Null from the fourth place on.</summary>
    internal static Theme? ThemeOf(int place) => place switch { 1 => Gold, 2 => Silver, 3 => Bronze, _ => null };

    /// <summary>The smallest letters on a card.</summary>
    internal const float Least = 13f;

    // The game's inbox shows about 670 units at this width. Keep the answers above the fold.
    internal const float OfferWidth = 1094f, OfferBanner = 312f, OfferButtons = 568f;

    internal static void OfferLetter(Panel panel, EmailCard card, Action<RectTransform, float> draw)
    {
        card.HidesLetter = true;
        panel.Box(box =>
        {
            const float height = 654f;
            var scale = box.sizeDelta.x / OfferWidth;
            var root = Fill(box, Hex(0x141821), 0f, 0f, OfferWidth, height).Rect;
            root.localScale = new Vector3(scale, scale, 1f);
            Write(root, T($"{new DateTime(card.Email.Date.Ticks):dddd, d MMMM yyyy}"), 15f, Soft, 642f, 614f, 428f, 24f, TextAlignmentOptions.MidlineRight);
            draw(root, scale);
            return height * scale;
        });
    }

    internal static readonly Color White = Hex(0xfafbfd), Soft = Hex(0xb6c1d1), LinkBlue = Hex(0x51c4ff), Dark = Hex(0x141b25), Line = new(1f, 1f, 1f, 0.15f);

    // Pictures

    /// <summary>A picture from inside the mod, stretched over its box.</summary>
    internal static Image DrawArt(Transform stage, string name, float width, float height)
    {
        var image = NativeUi.Picture(stage, typeof(CardParts).Assembly, name).Place(0f, 0f, width, height).Rect.GetComponent<Image>();
        image.preserveAspect = false;
        return image;
    }

    /// <param name="x">Its middle.</param>
    internal static void Diamond(Transform stage, Color color, float x, float y, float size = 9f)
    {
        var rect = Fill(stage, color, x, y, size, size).Rect;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.localRotation = Quaternion.Euler(0f, 0f, 45f);
    }

    private static bool _photoLogged;

    /// <summary>Never larger than the picture itself, as that gets blurry.</summary>
    /// <param name="bottom">Where it stands.</param>
    /// <param name="scale">How much the whole card is scaled.</param>
    /// <param name="open">Opens the person's page on a click.</param>
    /// <param name="nobody">The colour of the silhouette for a player without a photo. The game's own if you leave it out.</param>
    /// <returns>The photo, or null if there is no picture at all.</returns>
    internal static NativePart? DrawPhoto(Transform stage, DataUser person, float centre, float bottom, float height, float scale, bool open = true, Color? nobody = null)
    {
        var photo = PhotoOf(stage, person, open);
        var sprite = photo.Rect.GetComponent<Image>().sprite;
        if (sprite == null) { photo.Remove(); return null; }
        var size = sprite.rect.size;
        if (!_photoLogged) Plugin.Logger.LogDebug($"A player's photo is {size.x:0} x {size.y:0}, the card has room for {height * scale:0}.");
        _photoLogged = true;
        height = Mathf.Min(height, size.y / scale);
        var width = height * size.x / size.y;
        photo.Place(centre - width / 2f, bottom - height, width, height);
        // The game's silhouette for a player without a photo is see-through. Over itself a few times it is solid.
        if (!photo.Rect.GetComponent<ImageLoader>().loadedDefault) return photo;
        if (nobody is { } color) photo.Rect.GetComponent<Image>().color = color;
        for (var i = 0; i < 3; i++) Icon(photo.Rect, sprite, 0f, 0f, width, height).color = nobody ?? Color.white;
        return photo;
    }

    /// <summary>The photo of a player or a member of staff, to place yourself.</summary>
    internal static NativePart PhotoOf(Transform into, DataUser person, bool open = true)
    {
        if (person.TryCast<DataPlayer>() is { } player) return NativeUi.Photo(into, player, open);
        var photo = NativeUi.Portrait(into, person);
        return open ? photo.Clickable(() => ComingUp.OpenPerson(person)) : photo;
    }

    /// <summary>A player in front of the art of one of the first three places. What goes over the edge is cut off.</summary>
    /// <param name="scale">Of the art.</param>
    /// <param name="centre">Where the player stands.</param>
    internal static NativePart DrawPortrait(Transform into, Theme theme, DataPlayer? player, float x, float y, float width, float height, float scale, float centre, float photo)
    {
        var frame = Fill(into, Hex(0x0f1218), x, y, width, height);
        frame.Rect.gameObject.AddComponent<RectMask2D>();
        var art = Fill(frame.Rect, Color.clear, centre - theme.Centre * scale, 0f, 0f, 0f).Rect;
        art.localScale = new Vector3(scale, scale, 1f);
        DrawArt(art, theme.Art, 1042f, theme.Height);
        if (player != null) DrawPhoto(frame.Rect, player, centre, height, photo, 1f, open: false);
        return frame;
    }

    /// <param name="medal">The one on the game's own card.</param>
    /// <param name="number">The place on top of it, which the game only shows where the medal has no picture of its own for it.</param>
    internal static void DrawMedal(Transform stage, Image? medal, TMP_Text? number, float x, float y, float width)
    {
        if (medal == null || medal.sprite == null) return;
        var icon = Icon(stage, medal.sprite, x, y, width, width * 1.105f);
        icon.color = medal.color;
        if (number == null || !number.gameObject.activeSelf) return;
        // A copy of the game's own label, where it is on the game's medal and as large beside it.
        var (theirs, ours) = (Drawn(medal), Drawn(icon));
        var (from, on) = (number.rectTransform, medal.rectTransform);
        var scale = ours.width / theirs.width;
        var centre = (Vector2)on.InverseTransformPoint(from.TransformPoint(from.rect.center));
        var copy = UnityEngine.Object.Instantiate(number.gameObject, icon.transform).GetComponent<RectTransform>();
        copy.name = "Rank number";
        copy.anchorMin = copy.anchorMax = icon.rectTransform.pivot; // So it is placed from where the medal's own points are counted.
        copy.pivot = new Vector2(0.5f, 0.5f);
        copy.sizeDelta = from.rect.size;
        copy.localRotation = Quaternion.identity;
        copy.localScale = Vector3.one * (scale * from.lossyScale.x / on.lossyScale.x);
        copy.anchoredPosition = ours.position + (centre - theirs.position) * scale;
        copy.GetComponent<TMP_Text>().raycastTarget = false;

        // Where the picture is in its box. One of another shape shrinks towards the pivot.
        static Rect Drawn(Image image)
        {
            var (box, size) = (image.rectTransform.rect, image.rectTransform.rect.size);
            if (image.preserveAspect)
            {
                var shape = image.sprite.rect.width / image.sprite.rect.height;
                size = new Vector2(Mathf.Min(size.x, size.y * shape), Mathf.Min(size.y, size.x / shape));
            }
            return new Rect(box.position + Vector2.Scale(box.size - size, image.rectTransform.pivot), size);
        }
    }

    internal static Image Icon(Transform into, Sprite sprite, float x, float y, float width, float height)
    {
        var image = Fill(into, Color.white, x, y, width, height).Rect.GetComponent<Image>();
        (image.sprite, image.preserveAspect) = (sprite, true);
        return image;
    }

    /// <summary>Puts a picture in the middle of its room. One of another shape shrinks towards its pivot, which is otherwise the top left corner.</summary>
    internal static void PlaceInMiddle(this NativePart picture, float x, float y, float width, float height)
    {
        picture.Place(x, y, width, height);
        picture.Rect.pivot = new Vector2(0.5f, 0.5f);
        picture.Rect.anchoredPosition = new Vector2(x + width / 2f, -y - height / 2f);
    }

    // Facts beside each other

    /// <param name="Short">Takes the place of the text if that is too long for a line of its own.</param>
    internal sealed record Fact(string Text, Func<Transform, NativePart>? Picture = null, Action? Open = null, string? Short = null);

    /// <summary>The flag, name and age that year.</summary>
    internal static IReadOnlyList<Fact> Person(DataPlayer player, int year)
    {
        var facts = new List<Fact>();
        Func<Transform, NativePart>? flag = string.IsNullOrEmpty(player.Country) ? null : into => NativeUi.Flag(into, player.Country);
        var name = $"{player.Name} {player.Surname}".Trim();
        if (name != "" || flag != null) facts.Add(new(name, flag, () => GamePages.OpenPlayer(player)));
        if (player.BirthDate.Year > 1) facts.Add(new(T($"Age {year - player.BirthDate.Year}")));
        return facts;
    }

    internal static IReadOnlyList<Fact> Club(string? teamId) =>
        teamId is { } id && DataTeams.Get(id) is { } team
            ? new[] { new Fact(team.Name, into => NativeUi.Logo(into, team), () => GamePages.OpenTeam(team)) } : Array.Empty<Fact>();

    /// <summary>Facts beside each other. If they don't fit, the letters get smaller first, and then there is a second line. Returns the height.</summary>
    internal static float Flow(Transform into, IEnumerable<Fact> facts, float x, float y, float width, float size, bool centred = false)
    {
        const float gap = 14f, near = 7f, picture = 26f, line = 28f;
        var parts = facts.Select(f => (Fact: f, Words: Label(into, f.Text, size, f.Open != null ? LinkBlue : Soft))).ToList();
        if (parts.Count == 0) return 0f;
        foreach (var (fact, words) in parts) UseShort(words, fact.Short, width - (fact.Picture != null ? picture + near : 0f));
        float Room((Fact Fact, NativeText Words) part) => (part.Fact.Picture != null ? picture + near : 0f) + WidthOf(part.Words);
        while (size > Least && parts.Sum(p => Room(p)) + gap * (parts.Count - 1) > width)
        {
            size--;
            foreach (var part in parts) Tmp(part.Words).fontSize = size;
        }
        var top = y;
        for (var at = 0; at < parts.Count; y += line)
        {
            var (count, used) = (1, Room(parts[at]));
            while (at + count < parts.Count && used + gap + Room(parts[at + count]) <= width) used += gap + Room(parts[at + count++]);
            var left = x + (centred ? (width - used) / 2f : 0f);
            foreach (var (fact, words) in parts.Skip(at).Take(count))
            {
                if (fact.Picture != null)
                {
                    fact.Picture(into).PlaceInMiddle(left, y + 2f, picture, line - 4f);
                    left += picture + near;
                }
                var wide = WidthOf(words);
                words.Place(left, y, wide, line);
                // Midline would centre the letters each text happens to have, so one with a g would stand higher than one without.
                Tmp(words).alignment = TextAlignmentOptions.CaplineLeft;
                if (fact.Open != null && fact.Text != "") AsLink(words, fact.Open);
                left += wide + gap;
            }
            at += count;
        }
        return y - top;
    }

    // Numbers and trophies

    /// <summary>Large numbers beside each other, with what they are below.</summary>
    /// <param name="ink">The colour of the first.</param>
    /// <param name="between">The colour of the lines between them.</param>
    internal static void DrawNumbers(Transform stage, IReadOnlyList<(string Value, string Label)> numbers, Color ink, float x, float y, float width, float size, float label, Color? between = null)
    {
        for (var i = 0; i < numbers.Count; i++)
        {
            var each = width / numbers.Count;
            var left = x + i * each;
            if (i > 0) Fill(stage, between ?? Line, left, y + 4f, 1f, size + label);
            Write(stage, numbers[i].Value, size, i == 0 ? ink : White, left, y, each, size * 1.08f, TextAlignmentOptions.Midline, bold: true, spacing: -3f);
            Write(stage, numbers[i].Label, label, Hex(0xe2e6ed), left + 4f, y + size * 1.08f, each - 8f, label * 1.4f, TextAlignmentOptions.Midline);
        }
    }

    /// <summary>How high <see cref="DrawNumberBar"/> is.</summary>
    internal const float NumberBar = 64f;

    /// <summary>Numbers on a dark band with a thin line above and below.</summary>
    /// <param name="ink">The colour of the first.</param>
    internal static void DrawNumberBar(Transform stage, IReadOnlyList<(string Value, string Label)> numbers, Color ink, float x, float y, float width)
    {
        Fill(stage, Hex(0x060a12, 0.65f), x, y, width, NumberBar);
        foreach (var line in new[] { y, y + NumberBar - 1f }) Fill(stage, Line, x, line, width, 1f);
        var each = width / numbers.Count;
        var words = numbers.Select(n => Label(stage, n.Label, Least, Hex(0xe2e6ed))).ToList();
        if (words.All(w => WidthOf(w) <= each - 8f))
        {
            foreach (var word in words) word.Remove();
            DrawNumbers(stage, numbers, ink, x, y + 6f, width, 28f, 14f);
            return;
        }
        // One of the labels needs two lines, so all numbers are a little smaller to leave room for it.
        for (var i = 0; i < numbers.Count; i++)
        {
            const float size = 21f, top = 3f, tall = 24f, room = NumberBar - top - tall - 2f;
            var left = x + i * each;
            if (i > 0) Fill(stage, Line, left, y + 10f, 1f, NumberBar - 20f);
            Write(stage, numbers[i].Value, size, i == 0 ? ink : White, left, y + top, each, tall, TextAlignmentOptions.Midline, bold: true, spacing: -2f);
            var high = Shrink(words[i], each - 8f, room);
            Tmp(words[i]).alignment = TextAlignmentOptions.Midline;
            words[i].Place(left + 4f, y + top + tall + (room - high) / 2f, each - 8f, high);
        }
    }

    /// <summary>A trophy for each win that is on record, in the order they come in. Returns the height.</summary>
    /// <param name="counted">How many there are if none is on record.</param>
    /// <param name="size">How wide a trophy is if there is room.</param>
    /// <param name="room">How high the shelf can be.</param>
    /// <param name="most">How many places it has at most. If there are more trophies, the last place says how many.</param>
    /// <param name="longLast">Whether the first row is the shorter one, and not the last.</param>
    internal static float DrawShelf(Transform stage, IReadOnlyList<Honour> won, int counted, Color ink, Color edgeColor, float x, float y, float width, float size, int rows, float room,
        int most = int.MaxValue, bool longLast = false)
    {
        const float head = 30f, gap = 5f, least = 30f, tall = 1.25f, edge = 3f;
        var count = won.Count > 0 ? won.Count : counted;
        if (count == 0) return 0f;
        var title = Write(stage, T(count, "1 trophy", $"{count} trophies"), 19f, ink, x, y, width, 24f, TextAlignmentOptions.Midline, bold: true);
        var line = (width - WidthOf(title)) / 2f - 12f;
        if (line > 0f) foreach (var left in new[] { x, x + width - line }) Fill(stage, edgeColor, left, y + 12f, line, 1f);
        if (won.Count == 0) return head;

        var (fits, across, cells) = (0f, 1, Math.Min(count, most));
        for (var down = 1; down <= rows; down++)
        {
            var each = Mathf.CeilToInt((float)cells / down);
            var side = Mathf.Min(size, (width - gap) / each - gap, (room / down - edge) / tall);
            if (side > fits + 0.5f) (fits, across) = (side, each);
        }
        if (fits < least)
        {
            fits = least;
            across = Mathf.FloorToInt((width - gap) / (least + gap));
            cells = Math.Min(cells, across * Mathf.Clamp(Mathf.FloorToInt(room / (least * tall + edge)), 1, rows));
        }
        var shown = cells < count ? cells - 1 : count;
        var (cell, step, lines) = (width / across, fits * tall + edge, Mathf.CeilToInt((float)cells / across));
        var inRow = longLast ? cells - (lines - 1) * across : Math.Min(across, cells);
        for (var (row, from) = (0, 0); row < lines; row++, from += inRow, inRow = Math.Min(across, cells - from))
        {
            var top = y + head + row * step;
            Fill(stage, Hex(0x060810, 0.35f), x, top, width, step - edge);
            Fill(stage, edgeColor, x, top + step - edge, width, edge);
            for (var i = 0; i < inRow; i++)
            {
                var left = x + (width - inRow * cell) / 2f + i * cell + (cell - fits) / 2f;
                if (from + i < shown) DrawTrophy(stage, won[from + i], left, top, fits, fits * tall);
                else Write(stage, $"+{count - shown}", 17f, White, left, top, fits, fits * tall, TextAlignmentOptions.Midline, bold: true);
            }
        }
        return head + lines * step;
    }

    /// <summary>The trophy for a title, with the tournament's logo on its base. The picture is 240 x 300.</summary>
    internal static NativePart DrawTrophy(Transform stage, Honour won, float x, float y, float width, float height)
    {
        var picture = won.Kind switch { HonourKind.Major => "trophy-major.png", HonourKind.Tier1 => "trophy-tier1.png", _ => "trophy-tier2.png" };
        var trophy = NativeUi.Picture(stage, typeof(CardParts).Assembly, picture).Place(x, y, width, height);
        // The plate on the base, in shares of the picture.
        var (wide, tall) = (width * 104f / 240f, height * 52f / 300f);
        if (won.LogoKey != "") NativeUi.Picture(trophy.Rect, Cell.TournamentLogo(won.LogoKey)).Place((width - wide) / 2f, height * 262f / 300f - tall / 2f, wide, tall);
        if (won.Tournament != "") trophy.Tooltip(won.Tournament);
        return trophy;
    }

    // Boxes and texts

    internal static Color Hex(int rgb, float alpha = 1f) => new((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, alpha);

    internal static NativePart Fill(Transform into, Color color, float x, float y, float width, float height) => NativeUi.Box(into, color).Place(x, y, width, height);

    /// <summary>Scrolls full-width rows with the handle over their right edge.</summary>
    internal static NativeScroll ScrollWithHandle(Transform into, float width, float height, float contentHeight)
    {
        var scroll = NativeUi.Scroll(into, width, height, contentHeight);
        var bar = scroll.Rect.GetComponentInChildren<ScrollRect>(true).verticalScrollbar;
        // The viewport clips the rows. The bar belongs above that viewport.
        bar.transform.SetParent(scroll.Rect, false);
        bar.transform.SetAsLastSibling();
        // The clear track still catches clicks to page up or down.
        if (bar.GetComponent<Graphic>() is { } track)
        {
            track.color = Color.clear;
            track.raycastTarget = true;
        }
        return scroll;
    }

    internal static TMP_Text Tmp(NativeText part) => part.Rect.GetComponent<TMP_Text>();
    internal static float WidthOf(NativeText part) => Mathf.Ceil(Tmp(part).GetPreferredValues(part.Text, 10000f, 0f).x) + 1f;
    internal static float HeightOf(NativeText part, float width) => Mathf.Ceil(Tmp(part).GetPreferredValues(part.Text, width, 0f).y);

    /// <summary>Words to measure and place yourself. <see cref="Write"/> does both.</summary>
    internal static NativeText Label(Transform into, string text, float size, Color color, bool bold = false, float spacing = 0f)
    {
        var part = NativeUi.Text(into, text, size);
        var words = Tmp(part);
        (words.color, words.characterSpacing) = (color, spacing);
        if (bold) words.fontStyle = FontStyles.Bold;
        return part;
    }

    /// <summary>One line that gets smaller if it has to, down to 13. Only then does it wrap, so that nothing is cut off.</summary>
    internal static NativeText Write(Transform into, string text, float size, Color color, float x, float y, float width, float height,
        TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft, bool bold = false, float spacing = 0f)
    {
        var part = Label(into, text, size, color, bold, spacing);
        var words = Tmp(part);
        words.alignment = align;
        if (WidthOf(part) is var wide && wide > width) words.fontSize = Mathf.Max(Least, Mathf.Floor(size * width / wide));
        if (WidthOf(part) <= width) words.textWrappingMode = TextWrappingModes.NoWrap;
        else height = Mathf.Max(height, HeightOf(part, width));
        return part.Place(x, y, width, height);
    }

    /// <summary>One line for a small space. It gets smaller if it has to, and what still doesn't fit ends in dots.</summary>
    /// <param name="least">The smallest letters. A fifth smaller than the size if you leave it out.</param>
    internal static NativeText OneLine(Transform into, string text, float size, Color color, float x, float y, float width, float height,
        TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft, bool bold = false, float spacing = 0f, float? least = null)
    {
        var part = Label(into, text, size, color, bold, spacing);
        var words = Tmp(part);
        words.alignment = align;
        // Measured only once, as that is what takes longest in a table. Smaller letters are never higher.
        var needed = words.GetPreferredValues(part.Text, 10000f, 0f);
        if (Mathf.Ceil(needed.x) + 1f is var wide && wide > width) words.fontSize = Mathf.Max(least ?? size * 0.8f, Mathf.Floor(size * width / wide));
        // With an ellipsis, a line that is higher than its box isn't drawn at all. The middle stays where it is.
        var tall = Mathf.Max(height, Mathf.Ceil(needed.y) + 1f);
        (words.textWrappingMode, words.overflowMode) = (TextWrappingModes.NoWrap, TextOverflowModes.Ellipsis);
        return part.Place(x, y - (tall - height) / 2f, width, tall);
    }

    /// <summary>Lights up a part that was made clickable while the mouse is over it.</summary>
    /// <param name="light">A white box, which can be larger than the part.</param>
    internal static void LightUp(NativePart part, NativePart light)
    {
        var button = part.Rect.GetComponent<Button>();
        button.targetGraphic = light.Rect.GetComponent<Image>();
        var colors = button.colors;
        colors.normalColor = colors.selectedColor = new Color(1f, 1f, 1f, 0f);
        colors.highlightedColor = new Color(1f, 1f, 1f, 0.08f);
        colors.pressedColor = new Color(1f, 1f, 1f, 0.14f);
        colors.fadeDuration = 0f;
        button.colors = colors;
    }

    /// <summary>Makes words that may wrap smaller until they fit the height and none of them breaks. Returns their height.</summary>
    internal static float Shrink(NativeText part, float width, float height, float least = Least)
    {
        var (words, each) = (Tmp(part), part.Text.Split(' '));
        while (words.fontSize > least && (HeightOf(part, width) > height || each.Any(word => words.GetPreferredValues(word, 10000f, 0f).x + 1f > width)))
            words.fontSize = Mathf.Max(least, words.fontSize - 1f);
        return HeightOf(part, width);
    }

    /// <summary>Shows a shorter name if the full one doesn't fit on one line. The full one is then in the tooltip.</summary>
    internal static void UseShort(NativeText part, string? name, float width)
    {
        var full = part.Text;
        if (string.IsNullOrWhiteSpace(name) || name.Length >= full.Length || WidthOf(part) <= width) return;
        part.Text = name;
        part.Tooltip(full);
    }

    internal static void AsLink(NativeText part, Action open)
    {
        Tmp(part).fontStyle |= FontStyles.Underline;
        part.Clickable(open);
    }

    /// <summary>Lets the player click the names from <see cref="Emails.Link(DataUser)"/> in a text, as in a letter.</summary>
    internal static void OpenLinks(NativeText part)
    {
        var links = Regex.Matches(part.Text, "<link=\"([^\"]+)\"");
        if (links.Count == 0) return;
        part.Clickable(() =>
        {
            var canvas = Tmp(part).canvas.rootCanvas;
            var at = TMP_TextUtilities.FindIntersectingLink(Tmp(part), Input.mousePosition, canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera);
            if (at >= 0 && at < links.Count) LinkHelper.HandleLink(links[at].Groups[1].Value);
        });
    }
}
