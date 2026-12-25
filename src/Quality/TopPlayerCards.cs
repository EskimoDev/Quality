using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using QualityLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Quality.CardParts;

namespace Quality;

/// <summary>
/// The cards in the emails about the yearly top 20. The first three places have a stage of their own at the top, and places 4 to 20 share one.
/// What isn't known is left out. All sizes are for a card 1042 wide, which is then scaled to the email.
/// </summary>
internal sealed class TopPlayerCards
{
    private const float Wide = 1042f, Side = 12f;

    private static readonly Theme Blue = new("top20-blue.jpg", 264f, Hex(0x67c9ff), Hex(0x329ee7), Hex(0x173554));

    private static readonly Color[] PlaceColors = { Hex(0xffd069), Hex(0xd7eaff), Hex(0xffae74) };

    private sealed record Details(TopPlayerCard Card, Theme Theme, float Scale, PlayerSeason? Season, IReadOnlyList<Honour> Trophies, IReadOnlyList<Honour> Mvps,
        IReadOnlyList<Placing> Results, TopPlayerNumbers Numbers)
    {
        internal PlayerOfYearAwardContent Award => Card.Award;
        internal DataPlayer Player => Card.Award.Player;
        internal int Year => Card.Award.Year;
        /// <summary>On the first two cards, which then make room around the shelf.</summary>
        internal bool TwoRows => Trophies.Count > 5;
    }

    private readonly HallOfFame _hall;
    private int _drawnYear;

    internal TopPlayerCards(HallOfFame hall) => _hall = hall;

    internal void Draw(Panel panel, TopPlayerCard card)
    {
        var (id, year) = (card.Award.PlayerId, card.Award.Year);
        var watch = Stopwatch.StartNew();
        var career = Honours.Of(id);
        var honours = career.Where(h => h.Year == year).ToList();
        var theme = ThemeOf(card.Award.Place) ?? Blue;
        if (theme == Blue) card.Frame = theme.Edge; // The game has no colour for these places.
        panel.Box(box =>
        {
            var scale = box.sizeDelta.x / Wide;
            var d = new Details(card, theme, scale, Seasons.Of(id, year), honours.Where(h => h.Kind is HonourKind.Major or HonourKind.Tier1 or HonourKind.Tier2).ToList(),
                honours.Where(h => h.Kind == HonourKind.Mvp).ToList(), Honours.Placings(id, year), TopPlayerNumbers.For(id, year, career));
            var root = Fill(box, Color.clear, 0f, 0f, Wide, 0f).Rect;
            root.localScale = new Vector3(scale, scale, 1f);

            DrawStage(root, d);
            var y = theme.Height;
            y += DrawFinishes(root, d, y);
            y += DrawStrip(root, d, y);
            y += DrawSeason(root, d, y);
            y += DrawMatches(root, d, y);
            y += DrawCaster(root, d, y);
            return (y + Side) * scale;
        });
        if (card.Buttons.Count > 0) panel.Buttons(card.Buttons.ToArray());
        Plugin.Logger.LogDebug($"The card of #{card.Award.Place} in {year} took {watch.Elapsed.TotalMilliseconds:0.0} ms to draw, {(year == _drawnYear ? "a later one" : "the first")} of that year.");
        _drawnYear = year;
    }

    // The four stages

    private static void DrawStage(Transform root, Details d)
    {
        var stage = Fill(root, Color.clear, 0f, 0f, Wide, d.Theme.Height).Rect;
        DrawArt(stage, d.Theme.Art, Wide, d.Theme.Height);
        switch (d.Award.Place)
        {
            case 1: DrawGold(stage, d); break;
            case 2: DrawSilver(stage, d); break;
            case 3: DrawBronze(stage, d); break;
            default: DrawBlue(stage, d); break;
        }
    }

    private static void DrawGold(Transform stage, Details d)
    {
        DrawPhoto(stage, d, 521f, 396f);
        var title = Title(stage, T($"Player of the year · {d.Year}"), d, 17f, 45f, 16f, 282f, 42f, TextAlignmentOptions.Midline);
        var half = Mathf.Min(WidthOf(title), 282f) / 2f + 14f;
        foreach (var x in new[] { 186f - half, 186f + half }) Diamond(stage, d.Theme.Ink, x, 37f);

        const float medal = 114f, gap = 26f;
        var place = Place(stage, d, 164f, 0f, 55f);
        var wide = WidthOf(place);
        var left = 21f + (326f - wide - gap - medal) / 2f;
        place.Place(left, 55f, wide, 158f);
        DrawMedal(stage, d, left + wide + gap, 71f, medal);

        Nick(stage, d, 94f, 12f, 195f, 350f, 107f, TextAlignmentOptions.Midline);
        var y = 310f + Flow(stage, Person(d), 12f, 310f, 350f, 18f, true) + 4f;
        Flow(stage, Club(d), 12f, y, 350f, 18f, true);

        DrawNumbers(stage, d, false, 685f, d.TwoRows ? 14f : 29f, 342f, 54f, 16f);
        y = d.TwoRows ? 98f : 121f;
        y = Mathf.Max(d.TwoRows ? 132f : 160f, y + Flow(stage, Totals(d, true), 674f, y, 357f, 14f, true));
        if (DrawLargeShelf(stage, d, 715f, y, 300f, 72f, 96f, 142f) is > 0f and var shelf) y += shelf + Side;
        DrawMvps(stage, d, 706f, y, 314f, d.TwoRows ? LowBox : 0f, 19f, oneLine: d.TwoRows);
    }

    private static void DrawSilver(Transform stage, Details d)
    {
        DrawPhoto(stage, d, 185f, 391f);
        var up = d.TwoRows ? 13f : 0f;
        Title(stage, T($"Runner-up · {d.Year}"), d, 18f, 547f, 21f - up, 328f, 24f);
        Fill(stage, Hex(0x101926, 0.93f), 378f, 43f - up, 150f, 114f);
        Fill(stage, d.Theme.Ink, 378f, 43f - up, 3f, 114f);
        Place(stage, d, 119f, 381f, 43f - up, 147f, TextAlignmentOptions.Midline);
        DrawMedal(stage, d, 885f, 23f - up, 96f);
        Nick(stage, d, 77f, 547f, 46f - up, 328f, 88f);
        Flow(stage, Person(d).Concat(Club(d)), 547f, d.TwoRows ? 124f : 145f, 480f, 16f);

        if (Numbers(d, true).Count > 0)
        {
            var (top, tall) = d.TwoRows ? (155f, 84f) : (183f, 91f);
            Fill(stage, Hex(0x060d18, 0.56f), 422f, top, 598f, tall);
            foreach (var y in new[] { top, top + tall - 1f }) Fill(stage, Hex(0xacddff, 0.33f), 422f, y, 598f, 1f);
            DrawNumbers(stage, d, true, 422f, top + (d.TwoRows ? 6f : 10f), 598f, 45f, 16f);
        }
        if (Totals(d, false) is { Count: > 0 } totals)
        {
            Fill(stage, Hex(0x080e19, 0.8f), 26f, 364f, 312f, 36f);
            Fill(stage, d.Theme.Edge, 26f, 364f, 312f, 1f);
            Flow(stage, totals, 26f, 368f, 312f, 14f, true);
        }
        var shelf = DrawLargeShelf(stage, d, 736f, d.TwoRows ? 243f : 284f, 276f, 62f, 82f, 119f);
        DrawMvps(stage, d, 389f, 304f, shelf > 0f ? 315f : 631f, d.TwoRows ? LowBox : 78f, 19f, oneLine: d.TwoRows);
    }

    private static void DrawBronze(Transform stage, Details d)
    {
        DrawPhoto(stage, d, 632f, 390f);
        Title(stage, T($"Third place · {d.Year}"), d, 19f, 70f, 10f, 420f, 26f);
        var place = Place(stage, d, 131f, 25f, 34f);
        DrawMedal(stage, d, 25f + WidthOf(place) + 10f, 43f, 98f);
        Nick(stage, d, 84f, 36f, 140f, 450f, 96f);
        Flow(stage, Person(d).Concat(Club(d)), 36f, 244f, 450f, 16f);
        DrawNumbers(stage, d, true, 17f, 288f, 421f, 45f, 16f);
        Flow(stage, Totals(d, false), 16f, 365f, 420f, 15f, true);

        const float x = 832f, wide = 198f;
        var y = 29f;
        if (DrawShelf(stage, d, x, y, wide, 58f, 3, 182f) is > 0f and var shelf) y += shelf + 26f;
        DrawMvps(stage, d, x, y, wide, 102f, 17f, badgeAbove: true);
    }

    private static void DrawBlue(Transform stage, Details d)
    {
        DrawPhoto(stage, d, 150f, 252f);
        Place(stage, d, 106f, 277f, 30f, 155f);
        Title(stage, T($"EMTV Top 20 · {d.Year}"), d, 15f, 439f, 17f, 195f, 22f);
        Nick(stage, d, 65f, 439f, 38f, 195f, 74f);
        Flow(stage, Person(d).Concat(Club(d)), 439f, 123f, 480f, 16f);
        DrawNumbers(stage, d, false, 640f, 23f, 280f, 36f, 14f);
        Flow(stage, Totals(d, true), 640f, 89f, 290f, 14f, true);
        DrawMedal(stage, d, 927f, 14f, 82f);
        var shelf = DrawShelf(stage, d, 284f, 162f, 535f, 46f, 1, 60f);
        DrawMvps(stage, d, shelf > 0f ? 837f : 284f, 178f, shelf > 0f ? 188f : 535f, 66f, 17f, centred: true);
    }

    // Parts of a stage

    /// <summary>It stands on the bottom edge of the stage.</summary>
    private static void DrawPhoto(Transform stage, Details d, float centre, float height) => CardParts.DrawPhoto(stage, d.Player, centre, d.Theme.Height, height, d.Scale);

    private static void DrawMedal(Transform stage, Details d, float x, float y, float width) => CardParts.DrawMedal(stage, d.Card.View._medal, d.Card.View._rankNumber, x, y, width);

    private static NativeText Title(Transform stage, string text, Details d, float size, float x, float y, float width, float height, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft) =>
        Write(stage, text.ToUpperInvariant(), size, d.Theme.Ink, x, y, width, height, align, bold: true, spacing: 8f);

    private static NativeText Place(Transform stage, Details d, float size, float x, float y, float width = 400f, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft) =>
        Write(stage, $"<size=58%>#</size>{d.Award.Place}", size, d.Theme.Ink, x, y, width, size * 0.96f, align, bold: true, spacing: -5f);

    private static void Nick(Transform stage, Details d, float size, float x, float y, float width, float height, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft) =>
        Write(stage, d.Player.Nick, size, White, x, y, width, height, align, bold: true, spacing: -4f);

    private static IReadOnlyList<Fact> Person(Details d) => CardParts.Person(d.Player, d.Year);

    /// <summary>The last team they played for that year, not the one they are in now.</summary>
    private static IReadOnlyList<Fact> Club(Details d) => CardParts.Club(d.Season?.Teams.LastOrDefault());

    private static IReadOnlyList<Fact> Totals(Details d, bool mvps)
    {
        var award = d.Award;
        var points = Mathf.RoundToInt(award.Points);
        var texts = new List<string>();
        if (mvps && award.MatchMvps > 0) texts.Add(T(award.MatchMvps, "1 match MVP", $"{award.MatchMvps} match MVPs"));
        if (award.Maps > 0) texts.Add(T(award.Maps, "1 map", $"{award.Maps} maps"));
        if (points > 0) texts.Add(T(points, "1 point", $"{points} points"));
        return texts.Select(t => new Fact(Regex.Replace(t, @"\d+", "<size=125%><b><color=#ffffff>$0</color></b></size>"))).ToList();
    }

    private static List<(string Value, string Label)> Numbers(Details d, bool mvps)
    {
        var numbers = new List<(string, string)>();
        if (d.Season is { All.Rounds: > 0 } season) numbers.Add((Averages.Two(season.All.Rating), T("EMTV rating")));
        if (d.Award.Maps > 0) numbers.Add((Averages.Two(d.Award.KD), T("K/D")));
        if (mvps && d.Award.MatchMvps > 0) numbers.Add(($"{d.Award.MatchMvps}", T("Match MVPs")));
        return numbers;
    }

    private static void DrawNumbers(Transform stage, Details d, bool mvps, float x, float y, float width, float size, float label) =>
        CardParts.DrawNumbers(stage, Numbers(d, mvps), d.Theme.Ink, x, y, width, size, label);

    private static float DrawShelf(Transform stage, Details d, float x, float y, float width, float size, int rows, float room) =>
        CardParts.DrawShelf(stage, d.Trophies, d.Award.Trophies, d.Theme.Ink, d.Theme.Edge, x, y, width, size, rows, room);

    /// <summary>One row, or two for more than five trophies. Beyond 13 it shows 12 and how many more there are.</summary>
    private static float DrawLargeShelf(Transform stage, Details d, float x, float y, float width, float size, float room, float roomForTwo) => d.TwoRows
        ? CardParts.DrawShelf(stage, d.Trophies, d.Award.Trophies, d.Theme.Ink, d.Theme.Edge, x, y, width, size, 2, roomForTwo, most: 13, longLast: true)
        : DrawShelf(stage, d, x, y, width, size, 1, room);

    /// <summary>The height of the MVP box with one line of names.</summary>
    private const float LowBox = 62f;

    /// <param name="badgeAbove">Puts the game's badge over the corner, for a narrow box.</param>
    /// <param name="centred">Without the badge.</param>
    /// <param name="oneLine">Keeps the names on one line.</param>
    private static void DrawMvps(Transform stage, Details d, float x, float y, float width, float least, float size, bool badgeAbove = false, bool centred = false, bool oneLine = false)
    {
        const float pad = 11f, badge = 46f;
        var names = d.Mvps.Select(h => h.Tournament).Where(n => n != "").ToList();
        var count = Math.Max(d.Mvps.Count, d.Award.TournamentMvps);
        var beside = count > 0 && !badgeAbove && !centred;
        var left = x + pad + (beside ? badge + 10f : 0f);
        var wide = x + width - pad - left;
        var align = centred ? TextAlignmentOptions.Midline : TextAlignmentOptions.MidlineLeft;

        var back = Fill(stage, Hex(0x090d15, 0.74f), x, y, width, least);
        var edge = Fill(stage, d.Theme.Edge, x, y, 3f, least);
        var title = Write(stage, count == 0 ? T("No MVP awards") : T(count, "1 MVP award", $"{count} MVP awards"), size, d.Theme.Ink, left, y + 8f, badgeAbove ? wide - 39f : wide, 24f, align, bold: true);
        var height = 8f + title.Rect.sizeDelta.y;
        NativeText? list = null;
        if (names.Count > 0)
        {
            list = Label(stage, "", 15f, White);
            var room = d.Theme.Height - 14f - y - height;
            list.Text = oneLine ? OnOneLine(list, names, " · ", wide) : Fitting(list, names, " · ", wide, room);
            var tall = HeightOf(list, wide);
            Tmp(list).alignment = centred ? TextAlignmentOptions.Top : TextAlignmentOptions.TopLeft;
            list.Place(left, y + height + 2f, wide, tall);
            if (names.Count > 1 || oneLine) list.Tooltip(string.Join("\n", names));
            height += 2f + tall;
        }
        height = Mathf.Max(least, height + 8f);
        if (list == null) title.Place(left, y, badgeAbove ? wide - 39f : wide, height);
        back.Place(x, y, width, height);
        edge.Place(x, y, 3f, height);
        if (count == 0 || centred) return;
        var picture = NativeUi.Picture(stage, Cell.Honour(new Honour(HonourKind.Mvp, d.Year, 1, "", "")));
        if (badgeAbove) picture.Place(x + width - 40f, y - 12f, 34f, 34f);
        else picture.Place(x + pad, y + (height - badge) / 2f, badge, badge);
    }

    /// <summary>As many names as there is room for, and how many more there are.</summary>
    private static string Fitting(NativeText part, IReadOnlyList<string> names, string between, float width, float room)
    {
        for (var shown = names.Count; ; shown--)
        {
            var text = string.Join(between, names.Take(shown)) + (shown < names.Count ? $" +{names.Count - shown}" : "");
            if (shown == 1 || Tmp(part).GetPreferredValues(text, width, 0f).y <= room) return text;
        }
    }

    /// <summary>The same on one line. If not even one name fits, its letters get smaller, and then it is cut.</summary>
    private static string OnOneLine(NativeText part, IReadOnlyList<string> names, string between, float width)
    {
        for (var shown = names.Count; shown > 0; shown--)
            if (Fits(string.Join(between, names.Take(shown)), names.Count - shown)) return part.Text;
        Tmp(part).fontSize = Least;
        var name = names[0];
        for (var length = name.Length; !Fits(length < name.Length ? name[..length].TrimEnd() + "..." : name, names.Count - 1) && length > 1;) length--;
        return part.Text;

        bool Fits(string text, int left)
        {
            part.Text = left > 0 ? $"{text} {T($"and {left} more")}" : text;
            return WidthOf(part) <= width;
        }
    }

    // Below the stage. Each returns its height.

    /// <summary>Beside each other if the names are short, and otherwise below each other.</summary>
    private static float DrawFinishes(Transform root, Details d, float y)
    {
        const float first = 527f, pad = 21f;
        var least = d.Theme == Blue ? 160f : first - d.Theme.Height;
        var shares = new[] { 42f, 22f, 36f };
        var all = HallOfFame.Finishes(d.Results);
        if (!d.Card.FourthsReady) all[2] = (T("3rd"), all[2].Events);
        var groups = all.Select((g, i) => (g.Name, g.Events.Count, Names: string.Join(", ", g.Events.Select(e => e.Tournament)), Color: PlaceColors[i], Share: shares[i])).Where(g => g.Count > 0).ToList();
        if (groups.Count == 0) return 0f;

        var back = Fill(root, Dark, 0f, y, Wide, least);
        var (title, about) = (T("Team finishes"), T("Majors, tier 1 and tier 2"));
        var words = groups.Select(g => Label(root, g.Names, 15f, White)).ToList();
        const float number = 58f, space = 14f;
        var unit = (Wide - 2f * pad) / groups.Sum(g => g.Share);
        float Room(int i) => groups[i].Share * unit - number - 2f * space;
        float height;
        if (Enumerable.Range(0, groups.Count).All(i => HeightOf(words[i], Room(i)) <= 2f * HeightOf(words[i], 10000f) + 1f))
        {
            const float head = 35f, line = 50f;
            height = Mathf.Max(least, head + line + 23f);
            var top = y + (height - head - line) / 2f;
            var heading = Label(root, title, 18f, White, true);
            heading.Place(pad, top, WidthOf(heading), 24f);
            var small = Label(root, about, 14f, Soft);
            var after = pad + WidthOf(heading) + 16f;
            small.Place(after, top + 3f, WidthOf(small), 20f);
            after += WidthOf(small) + 16f;
            Fill(root, Line, after, top + 12f, Mathf.Max(0f, Wide - pad - after), 1f);
            var x = pad;
            for (var i = 0; i < groups.Count; i++)
            {
                if (i > 0) Fill(root, Line, x, top + head, 1f, line);
                var left = i > 0 ? x + space : x;
                Write(root, $"{groups[i].Count}", 28f, groups[i].Color, left, top + head, number, 30f, TextAlignmentOptions.Midline, bold: true);
                Write(root, groups[i].Name, 14f, groups[i].Color, left, top + head + 30f, number, 20f, TextAlignmentOptions.Midline, bold: true);
                Tmp(words[i]).alignment = TextAlignmentOptions.MidlineLeft;
                words[i].Place(left + number + 10f, top + head, Room(i), line);
                x += groups[i].Share * unit;
            }
        }
        else
        {
            const float beside = 170f, from = 218f, label = 88f, gap = 6f;
            var wide = Wide - pad - from - label - 10f;
            foreach (var part in words) Tmp(part).fontSize = d.Theme == Blue ? 16f : 14f;
            var rows = words.Select(w => Mathf.Max(24f, HeightOf(w, wide))).ToList();
            var tall = rows.Sum() + gap * (rows.Count - 1);
            height = Mathf.Max(least, tall + 16f);
            var middle = y + height / 2f;
            Write(root, title, 18f, White, pad, middle - 26f, beside, 24f, bold: true);
            var small = Label(root, about, 14f, Soft);
            small.Place(pad, middle + 2f, beside, HeightOf(small, beside));
            Fill(root, Line, from - 15f, middle - tall / 2f, 1f, tall);
            var top = middle - tall / 2f;
            for (var i = 0; i < groups.Count; i++)
            {
                Write(root, groups[i].Name, 14f, groups[i].Color, from, top, 54f, 24f, bold: true);
                Write(root, $"{groups[i].Count}", 20f, groups[i].Color, from + 54f, top, label - 54f, 24f, TextAlignmentOptions.MidlineRight, bold: true);
                words[i].Place(from + label + 10f, top + 2f, wide, rows[i]);
                top += rows[i] + gap;
            }
        }
        back.Place(0f, y, Wide, height);
        Fill(root, Line, 0f, y + height - 1f, Wide, 1f);
        return height;
    }

    /// <summary>Earlier places, the change in rating, and where this place is among the twenty.</summary>
    private float DrawStrip(Transform root, Details d, float y)
    {
        const float height = 76f;
        var strip = Fill(root, d.Theme.Wash, 0f, y, Wide, height).Rect;
        var light = Fill(strip, Color.white, 0f, 0f, Wide, height);
        var x = 21f;
        if (d.Numbers.Top20Places.Count > 0)
            x = DrawTrail(strip, d, x, T("Top 20 places"), d.Numbers.Top20Places.Append((d.Year, d.Award.Place)).Select(p => ($"{p.Item1}", $"#{p.Item2}")).ToList());
        if (d.Numbers.LastYearRating is { } before && d.Season is { All.Rounds: > 0 } now)
        {
            if (x > 21f)
            {
                Fill(strip, Line, x, 14f, 1f, height - 28f);
                x += 16f;
            }
            DrawTrail(strip, d, x, T("EMTV rating"), new[] { ($"{d.Year - 1}", Averages.Two(before)), ($"{d.Year}", Averages.Two(now.All.Rating)) });
        }
        DrawLadder(strip, light, d);
        return height;
    }

    private static float DrawTrail(Transform strip, Details d, float x, string title, IReadOnlyList<(string Year, string Value)> steps)
    {
        const float height = 76f, most = 120f, gap = 10f;
        var heading = Label(strip, title, 16f, White, true);
        var wide = Mathf.Min(most, WidthOf(heading));
        Tmp(heading).alignment = TextAlignmentOptions.MidlineLeft;
        heading.Place(x, 0f, wide, height);
        x += wide + gap;
        for (var i = 0; i < steps.Count; i++)
        {
            if (i > 0)
            {
                Write(strip, "→", 16f, Soft, x, 30f, 18f, 28f, TextAlignmentOptions.Midline);
                x += 18f + gap;
            }
            var value = Label(strip, steps[i].Value, 24f, i == steps.Count - 1 ? d.Theme.Ink : White, true);
            var year = Label(strip, steps[i].Year, 14f, Soft);
            wide = Mathf.Max(WidthOf(value), WidthOf(year));
            year.Place(x, 13f, wide, 18f);
            value.Place(x, 29f, wide, 30f);
            x += wide + gap;
        }
        return x + 6f;
    }

    /// <summary>Twenty marks, the first place on the right. A place whose email hasn't come is only an outline.</summary>
    private void DrawLadder(Transform strip, NativePart light, Details d)
    {
        const int places = 20;
        const float mark = 4f, step = 7f, foot = 56f, own = 28f, right = Wide - 21f;
        var opens = _hall.IsOn;
        var link = Label(strip, T($"Top 20 of {d.Year}") + (opens ? " →" : ""), 14f, opens ? LinkBlue : Soft, true);
        var wide = WidthOf(link);
        var width = places * step + 11f + wide;
        light.Visible = opens;
        var ladder = Fill(strip, Color.clear, right - width, 0f, width, 76f);
        if (opens)
        {
            ladder.Clickable(() => _hall.Open(d.Year, d.Award.PlayerId));
            LightUp(ladder, light);
        }
        link.Rect.SetParent(ladder.Rect, false);
        link.Place(width - wide, foot - 16f, wide, 18f);

        var sent = Honours.Top20(d.Year).ToDictionary(p => p.Place, p => p.PlayerId);
        for (var i = 0; i < places; i++)
        {
            var (place, x, height) = (places - i, i * step, 10f + i / 2);
            if (place == d.Award.Place)
            {
                Fill(ladder.Rect, d.Theme.Ink, x, foot - own, mark, own);
                Write(ladder.Rect, $"#{place}", 14f, d.Theme.Ink, x + mark / 2f - 18f, foot - own - 19f, 36f, 18f, TextAlignmentOptions.Midline, bold: true);
                continue;
            }
            Fill(ladder.Rect, Soft with { a = 0.55f }, x, foot - height, mark, height);
            if (!sent.TryGetValue(place, out var id)) Fill(ladder.Rect, d.Theme.Wash, x + 1f, foot - height + 1f, mark - 2f, height - 2f);
            else if (DataPlayers.Get(id) is { } player) Fill(ladder.Rect, Color.clear, x - 1.5f, foot - own, step, own).Tooltip($"#{place} {player.Nick}");
        }
    }

    /// <summary>The season's numbers next to the best rankings.</summary>
    private static float DrawSeason(Transform root, Details d, float y)
    {
        const float half = (Wide - 3f * Side) / 2f, head = 50f, foot = 13f;
        var (bars, ranks) = (d.Numbers.Bars, d.Numbers.BestRanks);
        if (bars.Count == 0 && ranks.Count == 0)
        {
            if (!Seasons.IsReading) return 0f;
            Write(root, T("Still reading this year."), 14f, Soft, 21f, y + Side, Wide - 42f, 20f);
            return Side + 20f;
        }

        y += Side;
        var wide = bars.Count > 0 && ranks.Count > 0 ? half : Wide - 2f * Side;
        var (left, right) = (0f, ranks.Count * RankRow);
        NativePart? statistics = null, best = null;
        if (bars.Count > 0)
        {
            var box = Section(T("Season statistics"), T($"{d.Year} average"), Side);
            statistics = box.Part;
            if (d.Numbers.Ends is { } ends) box.Caption.Tooltip(ends);
            // The same mark as on the bars.
            Fill(box.Part.Rect, White, wide - 28f - Mathf.Min(WidthOf(box.Caption), box.Caption.Rect.sizeDelta.x), 12f, 3f, 16f);
            var inside = Fill(box.Part.Rect, Color.clear, 17f, head, wide - 34f, 0f).Rect;
            left = Panel.DrawIn(inside, p => p.StatBars(bars, thick: true));
        }
        if (ranks.Count > 0)
        {
            var box = Section(T($"Best rankings in {d.Year}"), d.Numbers.RankedAmong.Short, bars.Count > 0 ? 2f * Side + wide : Side);
            best = box.Part;
            box.Caption.Tooltip(d.Numbers.RankedAmong.Exact);
            DrawRanks(best.Rect, ranks, head, wide);
        }
        var tall = Mathf.Max(left, right);
        // A box that is shorter by less than a row would look like a mistake.
        if (tall - Mathf.Min(left, right) < RankRow) left = right = tall;
        statistics?.Place(statistics.Rect.anchoredPosition.x, y, wide, head + left + foot);
        best?.Place(best.Rect.anchoredPosition.x, y, wide, head + right + foot);
        return Side + head + tall + foot;

        (NativePart Part, NativeText Caption) Section(string title, string about, float x)
        {
            var part = NativeUi.Panel(root, title).Place(x, y, wide, 100f);
            const float room = 210f;
            return (part, Write(part.Rect, about, 14f, Soft, wide - 17f - room, 10f, room, 20f, TextAlignmentOptions.MidlineRight));
        }
    }

    private const float RankRow = 45f;

    private static void DrawRanks(Transform box, IReadOnlyList<Averages.Rank> ranks, float top, float wide)
    {
        const float row = RankRow, pad = 12f, plate = 60f, value = 80f;
        for (var i = 0; i < ranks.Count; i++)
        {
            var (rank, y) = (ranks[i], top + i * row);
            if (i % 2 == 0) Fill(box, Hex(0x090e16, 0.35f), pad, y, wide - 2f * pad, row);
            var right = wide - pad - 9f - plate;
            Write(box, rank.Name, 16f, Hex(0xd5deea), pad + 12f, y, right - value - pad - 28f, row);
            Write(box, rank.Value, 18f, Hex(0xc0cedc), right - value - 16f, y, value, row, TextAlignmentOptions.MidlineRight, bold: true);
            var first = rank.Place <= 3;
            Fill(box, first ? new[] { Hex(0xffcd5d), Hex(0xd6eaff), Hex(0xffa769) }[rank.Place - 1] : Hex(0x3d495b), right, y + 6f, plate, 33f);
            if (!first) Fill(box, Hex(0x273344), right + 1f, y + 7f, plate - 2f, 31f);
            Write(box, $"#{rank.Place}", first ? 21f : 18f, first ? Hex(0x141926) : Hex(0xdde8f4), right, y + 6f, plate, 33f, TextAlignmentOptions.Midline, bold: true);
        }
    }

    /// <summary>The game's own list of matches, with its words and links.</summary>
    private static float DrawMatches(Transform root, Details d, float y)
    {
        const float head = 46f, titles = 26f, row = 36f, foot = 12f, pad = 24f, logo = 28f;
        var view = d.Card.View;
        var (rows, order) = (view._matchRows, view._displayOrder);
        var count = 0;
        while (rows != null && order != null && count < Math.Min(rows.Count, order.Count) && rows[count] != null && rows[count].gameObject.activeSelf) count++;
        if (count == 0) return 0f;

        y += Side;
        const float wide = Wide - 2f * Side;
        var height = head + titles + count * row + foot;
        var box = NativeUi.Panel(root, view._matchListTitle.text).Place(Side, y, wide, height).Rect;
        var shares = new[] { 0.18f, 0.09f, 0.13f, 0.12f, 0.15f, 0.33f };
        var labels = new[] { T("Opponent"), T("Score"), T("Kills and deaths"), T("K/D"), T("Date"), T("Tournament") };
        var starts = shares.Select((_, i) => pad + shares.Take(i).Sum() * (wide - 2f * pad)).ToArray();
        float Width(int i) => shares[i] * (wide - 2f * pad) - 8f;
        TextAlignmentOptions Align(int i) => i is 0 or 5 ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Midline;
        for (var i = 0; i < labels.Length; i++) Write(box, labels[i], 14f, Soft, starts[i], head, Width(i), titles, Align(i));

        for (var at = 0; at < count; at++)
        {
            var (match, shown, top) = (order![at], rows![at], head + titles + at * row);
            if (at % 2 == 0) Fill(box, Hex(0x090e16, 0.35f), 14f, top, wide - 28f, row);
            Picture(0, string.IsNullOrEmpty(match.OpponentTeamId) ? default : Cell.Team(match.OpponentTeamId));
            Picture(5, string.IsNullOrEmpty(match.TournamentLogoKey) ? default : Cell.TournamentLogo(match.TournamentLogoKey));
            Text(0, shown._opponent.text, match.OpponentTeamId, LinkFormatter.GetTeamLinkId);
            Text(1, shown._score.text, match.MatchId, LinkFormatter.GetMatchLinkId);
            Text(2, $"{match.Kills}-{match.Deaths}");
            Text(3, shown._kd.text);
            Text(4, shown._date.text);
            Text(5, shown._tournament.text, match.TournamentId, LinkFormatter.GetTournamentLinkId);

            void Picture(int i, Cell cell) => NativeUi.Picture(box, cell).PlaceInMiddle(starts[i], top + (row - logo) / 2f, logo, logo);
            void Text(int i, string text, string? id = null, Func<string, string>? link = null)
            {
                var room = i is 0 or 5 ? logo + 9f : 0f;
                var words = Write(box, text, 15f, White, starts[i] + room, top, Width(i) - room, row, Align(i));
                if (link != null && !string.IsNullOrEmpty(id)) words.Clickable(() => LinkHelper.HandleLink(link(id)));
            }
        }
        return Side + height;
    }

    /// <summary>What a caster says about the player. The game loads the name and the picture a moment later.</summary>
    private static float DrawCaster(Transform root, Details d, float y)
    {
        const float icon = 42f, least = 66f;
        var view = d.Card.View;
        var phrase = view._verdictPhrase != null ? view._verdictPhrase.text : "";
        if (string.IsNullOrWhiteSpace(phrase)) return 0f;
        var x = 30f;
        var words = Label(root, phrase, 17f, White);
        if (view._verdictCasterName is { } name && name != null && name.isActiveAndEnabled && !string.IsNullOrWhiteSpace(name.text))
        {
            if (view._verdictCasterIcon != null && view._verdictCasterIcon.sprite != null)
            {
                Icon(root, view._verdictCasterIcon.sprite, x, y + 12f, icon, icon);
                x += icon + 11f;
            }
            var label = Label(root, view._verdictCasterLabel != null ? view._verdictCasterLabel.text : "", Least, Soft);
            var caster = Label(root, name.text, 16f, White, true);
            var side = Mathf.Max(WidthOf(label), WidthOf(caster));
            label.Place(x, y + 13f, side, 18f);
            caster.Place(x, y + 31f, side, 22f);
            x += side + 14f;
            Fill(root, Line, x, y + 14f, 1f, icon - 4f);
            x += 20f;
        }
        var wide = Wide - 30f - x;
        var height = Mathf.Max(least, HeightOf(words, wide) + 24f);
        Tmp(words).alignment = TextAlignmentOptions.MidlineLeft;
        words.Place(x, y, wide, height);
        return height;
    }
}
