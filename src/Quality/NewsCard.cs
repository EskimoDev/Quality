using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Quality.CardParts;

namespace Quality;

/// <summary>
/// An article in place of the game's letter about a player: the club's press wall at the top, the text beside a post by the club or what is known
/// about the contract, and the club's players, below the text beside a post and otherwise below both. A rumour has the same room without light, as nobody has announced anything. All sizes are
/// for a card 1042 wide, as in <see cref="MvpCard"/>.
/// </summary>
internal static class NewsCard
{
    private const float Wide = 1042f, Hero = 340f, Edge = 3f, TextWide = 502f, Side = 20f, RightWide = Wide - TextWide - 2f * Side;

    /// <summary>The room for the site's name below the text.</summary>
    private const float Foot = 61f;

    // Solid colours, as in the career card.
    private static readonly Color PostGround = Hex(0x0b1119), PostEdge = Hex(0x3f4c5e);
    private static readonly Color Ground = Hex(0x0d131c), Pale = Hex(0xd5dbe4), Rule = Hex(0x2c3541), Box = Hex(0x1b2531), Neutral = Hex(0x2c3a4c), Ink = Hex(0x10151d);

    /// <param name="Slats">Of the wall, and the next two as well.</param>
    /// <param name="Wash">Behind a marked player.</param>
    private sealed record Look(Color Edge, Color Ink, Color Wash, Color Slats, Color Board, Color Light)
    {
        internal static readonly Look Steel = new(Hex(0x8fa1b5), Hex(0xd5dfea), Hex(0x232d39), Hex(0x141b25), Hex(0x1e2733), Hex(0x293543));

        internal static Look Of(Color club)
        {
            // Many clubs are black or dark blue, which can't be seen on the card.
            Color.RGBToHSV(club, out var hue, out var strength, out var light);
            var edge = Color.HSVToRGB(hue, Mathf.Min(strength, 0.75f), Mathf.Max(light, 0.75f));
            return new(edge, Mix(edge, Color.white, 0.35f), Mix(Ground, club, 0.25f), Mix(Ground, club, 0.1f), Mix(Ground, club, 0.35f), Mix(Ground, club, 0.55f));
        }
    }

    internal static void Draw(Panel panel, EmailCard card, NewsArticle news)
    {
        var words = NewsTexts.Of(news, card.Email);
        var club = ColorOf(news.Club?.Color);
        var look = news.Kind is NewsKind.Rumour or NewsKind.SeasonEnd ? Look.Steel : Look.Of(club);
        (card.Frame, card.HidesLetter) = (look.Edge, !news.IsLetter);
        panel.Box(box =>
        {
            var scale = box.sizeDelta.x / Wide;
            var root = Fill(box, Color.clear, 0f, 0f, Wide, 0f).Rect;
            root.localScale = new Vector3(scale, scale, 1f);
            DrawHero(root, news, words, look, card.Email, scale);

            var y = Hero + Edge;
            var (left, right) = (Fill(root, Ground, 0f, y, Wide, 0f), Fill(root, Dark, TextWide, y, Wide - TextWide, 0f));
            var beside = DrawRight(root, news, words, look, club, y, scale);
            var text = DrawText(root, news, words, y, beside > 0f ? TextWide : Wide);
            var isList = words.Post != null && news.Club!.Five.Count > 0;
            if (isList) text += DrawList(root, news, look, y + text, beside - text - Foot, scale);
            var height = Mathf.Max(beside, text + Foot);
            Write(root, $"— {SiteOf(news, card.Email)}", 17f, White, 26f, y + height - 47f, (beside > 0f ? TextWide : Wide) - 52f, 25f, bold: true);
            left.Place(0f, y, Wide, height);
            if (beside > 0f) right.Place(TextWide, y, Wide - TextWide, height);
            else right.Remove();
            y += height;
            if (!isList && (news.Kind == NewsKind.Rumour ? news.Other ?? news.Club : news.Club) is { } shown && shown.Five.Count > 0) y += DrawLineUp(root, news, shown, look, y, scale);
            return y * scale;
        });
    }

    /// <summary>A letter from the club's staff is no news site's, so the club itself is named.</summary>
    private static string SiteOf(NewsArticle news, DataEmail email) => news.IsLetter ? news.Club!.Name : email.Author.Name;

    // The top

    private static void DrawHero(Transform root, NewsArticle news, NewsTexts words, Look look, DataEmail email, float scale)
    {
        const float x = 26f, width = 530f, top = 82f, foot = 288f;
        var stage = Fill(root, Ground, 0f, 0f, Wide, Hero + Edge).Rect;
        stage.gameObject.AddComponent<RectMask2D>();
        foreach (var (part, color) in new[] { ("slats", look.Slats), ("board", look.Board), ("light", look.Light), ("edge", look.Edge) }) DrawArt(stage, $"news-wall-{part}.png", Wide, Hero).color = color;
        var isLit = news.Kind is not (NewsKind.Rumour or NewsKind.SeasonEnd);
        var team = news.Club == null ? null : DataTeams.Get(news.Club.Id);
        var logo = isLit && team != null ? LogoOf(stage, team) : null;
        if (logo != null) DrawWallLogos(stage, logo);
        var player = news.Player == null ? null : DataPlayers.Get(news.Player.Id);
        if (player != null) DrawPhoto(stage, player, 806f, Hero, 320f, scale);
        if (isLit)
        {
            DrawArt(stage, "news-desk.png", Wide, Hero);
            if (logo != null) Icon(stage, logo, 789f, 300f, 34f, 34f);
        }
        Fill(stage, look.Edge, 0f, Hero, Wide, Edge);

        var by = x;
        if (!news.IsLetter || logo != null)
        {
            if (news.IsLetter) Icon(stage, logo!, x, 20f, 28f, 28f);
            else NativeUi.Sender(stage, email).PlaceInMiddle(x, 20f, 28f, 28f);
            by += 38f;
        }
        var site = Write(stage, SiteOf(news, email), 16f, White, by, 20f, 300f, 28f, bold: true);
        by += Mathf.Min(300f, WidthOf(site)) + 10f;
        Write(stage, T($"{news.Date:d MMMM yyyy}"), 15f, Soft, by, 20f, x + width - by, 28f);
        Write(stage, words.Kind, 17f, look.Ink, x, 58f, width, 22f, bold: true);

        var headline = Label(stage, words.Headline, 39f, White, true, -2f);
        Shrink(headline, width, 3f * HeightOf(headline, 10000f), 26f);
        var tall = Shrink(headline, width, foot - top);
        headline.Place(x, top, width, tall);
        if (words.Lead != null)
        {
            var lead = Label(stage, words.Lead, 18f, Pale);
            var room = foot - top - tall - 12f;
            var high = Shrink(lead, width, room, 15f);
            if (high > room) lead.Remove();
            else lead.Place(x, top + tall + 8f, width, high);
        }

        var person = new List<Fact>();
        if (player != null) person.AddRange(Person(player, news.Date.Year).Where(f => f.Open != null).Select(f => f with { Short = player.Surname }));
        if (news.Age is { } age) person.Add(new(T($"Age {age}")));
        person.AddRange(Club(news.Club?.Id).Select(f => f with { Short = news.Club!.Nick, Picture = HasLogo(team!) ? f.Picture : null }));
        Flow(stage, person, x, 292f, width, 17f);
    }

    /// <summary>The club's logo all over the board, which is cut off at a slant on its left.</summary>
    private static void DrawWallLogos(Transform stage, Sprite logo)
    {
        const float size = 28f, across = 96f, down = 84f;
        for (var row = 0; row < 2 * Hero / down; row++)
            for (var column = 0; column < Wide / across; column++)
            {
                var (x, y) = (8f + column * across + row % 2 * across / 2f, 8f + row * down / 2f);
                if (x < 606f - y * 40f / Hero || x + size > Wide || y + size > Hero) continue;
                Icon(stage, logo, x, y, size, size).color = new Color(1f, 1f, 1f, 0.3f);
            }
    }

    /// <summary>
    /// The logo, to show it more than once or see-through. Null for a team without one of its own, for which the game shows a general one. The
    /// part that loaded it stays, unseen, as the game may let go of the picture with it.
    /// </summary>
    private static Sprite? LogoOf(Transform stage, DataTeam team)
    {
        if (!HasLogo(team)) return null;
        var part = NativeUi.Logo(stage, team);
        var image = part.Rect.GetComponent<Image>();
        image.enabled = false;
        return part.Rect.GetComponent<ImageLoader>().loadedDefault || image.sprite == null ? null : image.sprite;
    }

    /// <summary>For a team, unlike for a player, the game doesn't say in <c>loadedDefault</c> that it shows the general picture.</summary>
    private static bool HasLogo(DataTeam team) => !string.IsNullOrEmpty(team.LogoKey);

    // The text and what is beside it

    /// <summary>Returns the height with the space above and below.</summary>
    private static float DrawText(Transform root, NewsArticle news, NewsTexts words, float top, float wide)
    {
        const float x = 26f, gap = 14f;
        var (y, width) = (top + 22f, wide - 2f * x);
        foreach (var text in words.Text) y += Paragraph(root, text, Pale, x, y, width) + gap;
        // The numbers are beside the text if there is no post, and a rumour has them in its text.
        if (words.Post != null) y += DrawRatings(root, news, false, x, y, width);
        return y - top;
    }

    private static float Paragraph(Transform root, string text, Color color, float x, float y, float width)
    {
        var part = Label(root, text, 17f, color);
        var height = HeightOf(part, width);
        part.Place(x, y, width, height);
        OpenLinks(part);
        return height;
    }

    private static float DrawRatings(Transform root, NewsArticle news, bool trophies, float x, float y, float width)
    {
        const float height = 71f;
        var numbers = news.Seasons.OrderByDescending(s => s.Year).Select(s => (Averages.Two(s.Rating), T($"EMTV rating {s.Year}"))).ToList();
        if (numbers.Count == 0) return 0f;
        var season = news.Seasons.OrderByDescending(s => s.Year).First();
        numbers.Add(trophies && news.Trophies is { } won ? ($"{won}", T(won, "Trophy since joining", "Trophies since joining")) : ($"{season.Maps}", T($"Maps {season.Year}")));
        foreach (var line in new[] { y, y + height - 1f }) Fill(root, Rule, x, line, width, 1f);
        DrawNumbers(root, numbers, White, x, y + 10f, width, 29f, 14f, Rule);
        return height;
    }

    /// <summary>Returns the height with the space above and below, or 0 if there is nothing to show.</summary>
    private static float DrawRight(Transform root, NewsArticle news, NewsTexts words, Look look, Color club, float top, float scale)
    {
        const float x = TextWide + Side, pad = 22f;
        var y = top + pad;
        if (words.Post != null) y += DrawPost(root, news, words.Post, club, x, y, scale);
        else if (news.Kind == NewsKind.NotRenewed) y += DrawStay(root, news, look, x, y);
        else if (news.Kind == NewsKind.Rumour) y += DrawLink(root, news, x, y);
        return y > top + pad ? y - top + pad : 0f;
    }

    /// <summary>The club's post, as a website shows one from a social network. Which one is made up. Only the club can be clicked.</summary>
    private static float DrawPost(Transform root, NewsArticle news, string text, Color club, float x, float y, float scale)
    {
        const float pad = 16f, face = 48f, logo = 32f, wide = RightWide - 2f * pad, pill = 36f;
        var ground = Fill(root, Color.clear, x, y, RightWide, 0f).Rect; // Behind all of it, but its height comes last.
        var (post, top, left) = (news.Post!, y, x + pad);
        y += pad;

        var team = DataTeams.Get(news.Club!.Id);
        Action? open = team == null ? null : () => GamePages.OpenTeam(team);
        var avatar = Glyph(root, "disc", PostEdge, left, y, face);
        Glyph(avatar.Rect, "disc", club, 1.5f, 1.5f, face - 3f);
        if (team != null && LogoOf(root, team) is { } sprite) Icon(avatar.Rect, sprite, (face - logo) / 2f, (face - logo) / 2f, logo, logo);
        else if (!string.IsNullOrEmpty(news.Club.Nick)) Write(avatar.Rect, FirstOf(news.Club), 24f, ColorsOf(club).Letters, 0f, 0f, face, face, TextAlignmentOptions.Midline, bold: true);

        const float badge = 18f, mark = 26f;
        var after = left + face + 12f;
        var room = left + wide - mark - 12f - after;
        var name = Write(root, news.Club.Name, 18f, White, after, y, room - badge - 6f, 24f, bold: true);
        var end = Mathf.Min(WidthOf(name), room - badge - 6f);
        name.Place(after, y, end, name.Rect.sizeDelta.y);
        Glyph(root, "badge", LinkBlue, after + end + 6f, y + 3f, badge);
        Glyph(root, "check", PostGround, after + end + 6f, y + 3f, badge);
        Glyph(root, "mark", White, left + wide - mark, y, mark);

        var follow = Label(root, T("Follow"), 15f, LinkBlue, true);
        var followWide = WidthOf(follow);
        var handle = Write(root, HandleOf(news.Club), 15f, Soft, after, y + 25f, room - followWide - 20f, 20f);
        end = Mathf.Min(WidthOf(handle), room - followWide - 20f);
        Write(root, "·", 15f, Soft, after + end, y + 25f, 20f, 20f, TextAlignmentOptions.Midline);
        Tmp(follow).alignment = TextAlignmentOptions.MidlineLeft;
        follow.Place(after + end + 20f, y + 25f, followWide, 20f);
        if (open != null)
        {
            avatar.Clickable(open);
            name.Clickable(open);
            follow.Clickable(open);
        }
        y += face + 12f;

        y += Paragraph(root, text, White, left, y, wide) + 14f;
        y += DrawGraphic(root, news, club, left, y, wide, scale) + 12f;

        var at = news.Date.Date.AddMinutes(post.Minute);
        Write(root, T($"{at:HH:mm} · {at:d MMMM yyyy}"), 15f, Soft, left, y, wide - 30f, 20f);
        Glyph(root, "info", Soft, left + wide - 18f, y + 1f, 18f);
        y += 30f;
        Fill(root, PostEdge, left, y, wide, 1f);
        y += 11f;

        var likes = post.Likes >= 1000 ? T($"{post.Likes / 1000.0:0.0}K") : $"{post.Likes}";
        var next = left + 2f;
        foreach (var (icon, color, words) in new[] { ("heart", Hex(0xf5337e), likes), ("reply", LinkBlue, T("Reply")), ("link", Soft, T("Copy link")) })
        {
            Glyph(root, icon, color, next, y + 1f, 20f);
            next += 27f;
            var part = Write(root, words, 15f, Soft, next, y, Mathf.Min(150f, left + wide - next), 22f, bold: true);
            next += WidthOf(part) + 26f;
        }
        y += 34f;

        Rounded(root, PostEdge, left, y, wide, pill, pill / 2f);
        Rounded(root, PostGround, left + 1.5f, y + 1.5f, wide - 3f, pill - 3f, pill / 2f - 1.5f);
        Write(root, T(post.Replies, "Read 1 reply", $"Read {post.Replies} replies"), 15f, LinkBlue, left + 20f, y, wide - 40f, pill, TextAlignmentOptions.Midline, bold: true);
        y += pill + pad;

        Rounded(ground, PostEdge, 0f, 0f, RightWide, y - top, 16f);
        Rounded(ground, PostGround, 1.5f, 1.5f, RightWide - 3f, y - top - 3f, 14.5f);
        return y - top;
    }

    private static string FirstOf(NewsClub club) => club.Nick[..1].ToUpper(Translations.Culture);

    /// <summary>The name without what an address can't have.</summary>
    private static string HandleOf(NewsClub club)
    {
        var letters = string.Concat(club.Name.Where(char.IsLetterOrDigit));
        return "@" + (letters != "" ? letters : club.Nick);
    }

    /// <summary>One of the white icons, in a colour.</summary>
    private static NativePart Glyph(Transform into, string name, Color color, float x, float y, float size)
    {
        var part = Fill(into, Color.clear, x, y, size, size);
        DrawArt(part.Rect, $"news-icon-{name}.png", size, size).color = color;
        return part;
    }

    private static void Rounded(Transform into, Color color, float x, float y, float width, float height, float round)
    {
        Fill(into, color, x + round, y, width - 2f * round, height);
        foreach (var left in new[] { x, x + width - round }) Fill(into, color, left, y + round, round, height - 2f * round);
        Corners(into, "corner", color, x, y, width, height, round);
    }

    /// <summary>An icon made for the top left corner in all four, turned over for the others.</summary>
    private static void Corners(Transform into, string name, Color color, float x, float y, float width, float height, float size)
    {
        foreach (var (right, bottom) in new[] { (false, false), (true, false), (false, true), (true, true) })
            Glyph(into, name, color, right ? x + width : x, bottom ? y + height : y, size).Rect.localScale = new Vector3(right ? -1f : 1f, bottom ? -1f : 1f, 1f);
    }

    /// <summary>The time at the club as a bar. Only with both days, as nothing else says how long it is.</summary>
    private static float DrawStay(Transform root, NewsArticle news, Look look, float x, float y)
    {
        var top = y;
        if (news.Joined is { } joined && news.ContractEnd is { } end && end > joined)
        {
            Write(root, T($"Time at {news.Club!.Name}"), 20f, White, x, y, RightWide, 26f, bold: true);
            y += 40f;
            var today = Mathf.Clamp01((float)((news.Date - joined).TotalDays / (end - joined).TotalDays)) * RightWide;
            Write(root, T("Today"), 15f, White, Mathf.Clamp(x + today - 50f, x, x + RightWide - 100f), y, 100f, 20f, TextAlignmentOptions.Midline, bold: true);
            Fill(root, Box, x, y + 32f, RightWide, 32f);
            Fill(root, look.Light, x, y + 32f, today, 32f);
            Fill(root, look.Edge, x, y + 30f, RightWide, 2f);
            Diamond(root, look.Ink, x, y + 31f, 11f);
            Diamond(root, look.Ink, x + RightWide, y + 31f, 11f);
            Diamond(root, White, x + today, y + 31f, 13f);
            y += 76f;
            foreach (var (label, day, left, align) in new[] { (T("Joined"), joined, x, TextAlignmentOptions.MidlineLeft), (T("Contract ends"), end, x + RightWide / 2f, TextAlignmentOptions.MidlineRight) })
            {
                Write(root, label, 14f, Soft, left, y, RightWide / 2f, 19f, align);
                Write(root, T($"{day:d MMMM yyyy}"), 16f, White, left, y + 19f, RightWide / 2f, 22f, align, bold: true);
            }
            y += 59f;
        }
        return y + DrawRatings(root, news, true, x, y, RightWide) - top;
    }

    /// <summary>The club a rumour is about, and what it would have to pay for. Without one, the club that has the player on its list.</summary>
    private static float DrawLink(Transform root, NewsArticle news, float x, float y)
    {
        const float height = 76f, row = 35f;
        var (top, other, club) = (y, news.Other ?? news.Club!, news.Club!);
        Write(root, news.Other == null ? T("On the transfer list") : T("Linked with"), 20f, White, x, y, RightWide, 26f, bold: true);
        y += 38f;
        Fill(root, Box, x, y, RightWide, height);
        var left = x + 16f;
        if (DataTeams.Get(other.Id) is { } team)
        {
            NativeUi.Logo(root, team, open: true).PlaceInMiddle(left, y + 13f, 50f, 50f);
            left += 64f;
            var name = Write(root, other.Name, 18f, LinkBlue, left, y + 14f, x + RightWide - left - 16f, 25f);
            AsLink(name, () => GamePages.OpenTeam(team));
        }
        else Write(root, other.Name, 18f, White, left, y + 14f, x + RightWide - left - 16f, 25f);
        var rank = other.Rank is { } first ? news.Other != null && club.Rank is { } second ? T($"World rank #{first}. {club.Name} are #{second}.") : T($"World rank #{first}") : null;
        if (rank != null) Write(root, rank, 15f, Soft, left, y + 41f, x + RightWide - left - 16f, 21f);
        y += height + 14f;

        var maps = news.Seasons.Find(s => s.Year == news.Date.Year)?.Maps;
        var facts = new List<(string Label, string Value)>();
        if (news.Value is { } value) facts.Add((T("Market value"), T($"${value:N0}")));
        if (news.ContractEnd is { } end) facts.Add((T($"Contract with {club.Name}"), T($"until {end:d MMMM yyyy}")));
        if (maps != null) facts.Add((T($"Maps in {news.Date.Year}"), $"{maps}"));
        foreach (var (label, fact) in facts)
        {
            if (label != facts[0].Label) Fill(root, Hex(0x232b36), x, y, RightWide, 1f);
            Write(root, label, 16f, Soft, x, y, RightWide / 2f, row);
            Write(root, fact, 16f, White, x + RightWide / 2f, y, RightWide / 2f, row, TextAlignmentOptions.MidlineRight, bold: true);
            y += row;
        }
        return y - top;
    }

    // The club's graphic

    /// <summary>The club's colours for its graphic. Very light and very dark ones need other steps to be told apart.</summary>
    private static (Color Ground, Color Bands, Color Panel, Color Side, Color Letters) ColorsOf(Color club)
    {
        static float Linear(float part) => part <= 0.04045f ? part / 12.92f : Mathf.Pow((part + 0.055f) / 1.055f, 2.4f);
        var light = 0.2126f * Linear(club.r) + 0.7152f * Linear(club.g) + 0.0722f * Linear(club.b);
        Color Lighter(float by) => Mix(club, Color.white, by);
        Color Darker(float by) => Mix(club, Color.black, by);
        var letters = light <= 0.3f ? White : Ink;
        if (light > 0.8f) return (Darker(0.08f), Darker(0.05f), club, Darker(0.2f), letters);
        if (light < 0.02f) return (Lighter(0.08f), Lighter(0.12f), Lighter(0.2f), club, letters);
        return (club, Lighter(0.06f), Lighter(light >= 0.5f ? 0.35f : 0.16f), Darker(0.28f), letters);
    }

    /// <summary>A thank you or a welcome, 500 x 282 before it is made to fit. The welcome has the same art the other way round. Returns the height.</summary>
    private static float DrawGraphic(Transform root, NewsArticle news, Color club, float x, float y, float room, float scale)
    {
        const float wide = 500f, high = 282f;
        var fit = room / wide;
        scale *= fit;
        var (colors, isWelcome) = (ColorsOf(club), news.IsWelcome);
        var stage = Fill(root, colors.Ground, x, y, wide, high).Rect;
        stage.localScale = new Vector3(fit, fit, 1f);
        stage.gameObject.AddComponent<RectMask2D>();
        var art = Fill(stage, Color.clear, isWelcome ? wide : 0f, 0f, 0f, 0f).Rect;
        art.localScale = new Vector3(isWelcome ? -1f : 1f, 1f, 1f);
        // The picture with the lines ends in a bar along its bottom, which looks like a stray line below the graphic. A little taller, the bar is outside and cut off.
        foreach (var (part, color, tall) in new[] { ("bands", colors.Bands, high), ("side", colors.Side, high), ("panel", colors.Panel, high), ("lines", colors.Letters, high + 8f) })
            DrawArt(art, $"news-graphic-{part}.png", wide, tall).color = color;
        if (isWelcome) DrawArt(stage, "news-graphic-flecks.png", wide, high).color = colors.Letters;

        var (centre, left, width) = isWelcome ? (144f, 270f, 210f) : (356f, 24f, 224f);
        var team = DataTeams.Get(news.Club!.Id);
        var logo = team == null ? null : LogoOf(stage, team);
        if (logo != null) Icon(stage, logo, centre - 108f, 6f, 216f, 216f).color = new Color(1f, 1f, 1f, colors.Letters.r > 0.5f ? 0.35f : 0.22f);
        else if (!string.IsNullOrEmpty(news.Club.Nick))
        {
            var letter = Label(stage, FirstOf(news.Club), 260f, colors.Side, true);
            Tmp(letter).alignment = TextAlignmentOptions.Midline;
            letter.Place(centre - 130f, 0f, 260f, high - 6f);
        }
        if (DataPlayers.Get(news.Player!.Id) is { } player) DrawPhoto(stage, player, centre, high, 264f, scale, open: false, nobody: colors.Side);

        Write(stage, isWelcome ? T("Welcome") : T("Thank you"), 25f, colors.Letters, left, 24f, width, 30f, bold: true);
        Write(stage, news.Player.Nick, 54f, colors.Letters, left, 54f, width, 60f, bold: true, spacing: -3f);
        var years = isWelcome ? T($"{news.Date:MMMM yyyy}") : news.Joined is not { } joined ? "" : joined.Year == news.Date.Year ? $"{joined.Year}" : $"{joined.Year} – {news.Date.Year}";
        if (years != "") Write(stage, years, 24f, colors.Letters, left, 116f, width, 32f, bold: true);
        // From the foot of the years' letters, a little above their box, to the club's logo, so that the space looks the same above and below.
        if (!isWelcome) DrawWins(stage, news, left, 140f, width - 8f, 84f);
        if (logo != null) Icon(stage, logo, left, 224f, 34f, 34f);
        var name = logo != null ? 44f : 0f;
        Write(stage, news.Club.Name, 19f, colors.Letters, left + name, 224f, width - name, 34f, bold: true);
        // The graphic can't be cut round, so the card covers its corners. Half a unit more hides its edge.
        Corners(root, "corner-cut", PostGround, x - 0.5f, y - 0.5f, room + 1f, high * fit + 1f, 14f);
        return high * fit;
    }

    /// <summary>
    /// What was won since the player joined: a picture and a number for each kind, on a dark band from the edge of the graphic, as gold can't be seen
    /// on yellow or silver on white. Its end has the slant of the graphic's lines. They are in one row if there is room and otherwise in rows of two. Draws nothing if nothing is known.
    /// </summary>
    private static void DrawWins(Transform stage, NewsArticle news, float x, float top, float width, float room)
    {
        const float near = 2.5f, gap = 7f, between = 4f, slant = 0.146f, high = 29f, cup = high * 0.8f, round = 22f;
        var badge = NativeUi.Picture(stage, Cell.Honour(new Honour(HonourKind.Mvp, 0, 1, "", "")));
        var medal = badge.Rect.GetComponent<Image>().sprite;
        badge.Remove();
        var wins = new (HonourKind Kind, int Count, string Tip)[]
        {
            (HonourKind.Major, news.Wins?.Majors ?? 0, T("Majors won since joining")), (HonourKind.Tier1, news.Wins?.Tier1 ?? 0, T("Tier 1 trophies won since joining")),
            (HonourKind.Tier2, news.Wins?.Tier2 ?? 0, T("Tier 2 trophies won since joining")), (HonourKind.Mvp, medal == null ? 0 : news.Mvps ?? 0, T("MVP awards won since joining")),
        }.Where(w => w.Count > 0).ToList();
        if (wins.Count == 0) return;

        // Behind the numbers, but their size comes first.
        var band = Fill(stage, Hex(0x0b0f14), 0f, top, 0f, 0f);
        var end = NativeUi.Picture(stage, typeof(NewsCard).Assembly, "news-graphic-band-end.png");
        var numbers = wins.Select(w => Label(stage, $"x {w.Count}", 15.5f, White, true)).ToList();
        var each = wins.Select((w, i) => (w.Kind == HonourKind.Mvp ? round : cup) + near + WidthOf(numbers[i])).ToList();
        var across = each.Sum() + (wins.Count - 1) * gap <= width ? wins.Count : 2;
        var column = each.Max(); // In rows of two they stand below each other.
        var rows = Mathf.CeilToInt((float)wins.Count / across);
        var pad = rows == 1 ? 6f : 3f; // Two rows come close to the years above.
        var tall = rows * high + (rows - 1) * between;
        top += (room - tall) / 2f;
        var filled = x + (rows == 1 ? each.Sum() + (wins.Count - 1) * gap : 2f * column + gap) + pad;
        band.Place(0f, top - pad, filled, tall + 2f * pad);
        end.Place(filled, top - pad, (tall + 2f * pad) * slant, tall + 2f * pad);
        end.Rect.GetComponent<Image>().preserveAspect = false;
        var left = x;
        for (var i = 0; i < wins.Count; i++)
        {
            var (kind, _, tip) = wins[i];
            if (i % across == 0) left = x;
            var y = top + i / across * (high + between);
            var wide = kind == HonourKind.Mvp ? round : cup;
            if (kind == HonourKind.Mvp) Icon(stage, medal!, left, y + (high - round) / 2f, round, round);
            else DrawTrophy(stage, new Honour(kind, 0, 1, "", ""), left, y, cup, high);
            var number = numbers[i];
            Tmp(number).alignment = TextAlignmentOptions.MidlineLeft;
            Tmp(number).textWrappingMode = TextWrappingModes.NoWrap;
            number.Place(left + wide + near, y, each[i] - wide - near, high);
            Fill(stage, Color.clear, left, y, each[i], high).Tooltip(tip);
            left += (across == wins.Count ? each[i] : column) + gap;
        }
    }

    // The club's players

    /// <summary>The players below each other, beside a post. The rows are as high as it takes to end with it, within reason. Returns the height.</summary>
    private static float DrawList(Transform root, NewsArticle news, Look look, float top, float room, float scale)
    {
        const float x = 26f, width = TextWide - 2f * x, least = 46f, most = 66f, gap = 6f, half = width / 2f;
        var (club, y) = (news.Club!, top + 8f);
        Write(root, NewsTexts.LineUpOf(news), 19f, White, x, y, width, 25f, bold: true);
        y += 27f;
        if (club.Rank is { } rank)
        {
            Write(root, T($"World rank #{rank}"), 14f, Soft, x, y, width, 19f);
            y += 21f;
        }
        y += 6f;

        var others = Fill(root, Color.clear, x, 0f, width, 0f);
        var below = Mathf.Max(DrawCoach(others.Rect, club, 0f, 0f, half - gap), DrawBench(others.Rect, news, club, 2, half, 0f, half));
        var marked = MarkedOf(news);
        var five = club.Five.OrderBy(p => p.Id != marked).Take(5).ToList();
        var each = Mathf.Clamp((top + room - y - below - (below > 0f ? 8f : 0f)) / five.Count, least, most);
        foreach (var person in five)
        {
            var (isMarked, high) = (person.Id == marked, each - gap);
            var wide = high * 1.2f;
            var frame = Fill(root, isMarked ? look.Wash : Box, x, y, wide, high).Rect;
            frame.gameObject.AddComponent<RectMask2D>();
            var player = DataPlayers.Get(person.Id);
            if (player != null) DrawPhoto(frame, player, wide / 2f, high * 1.6f, high * 1.55f, scale); // Head and shoulders.
            Fill(frame, isMarked ? look.Edge : Hex(0x75879b), 0f, high - 2f, wide, 2f);

            var (left, role) = (x + wide + 14f, NewsTexts.RoleOf(person));
            if (isMarked)
            {
                var word = $"<b><color=#{ColorUtility.ToHtmlStringRGB(look.Ink)}>{(news.IsLoan ? T("On loan") : T("New"))}</color></b>";
                role = role == "" ? word : $"{word} · {role}";
            }
            var middle = y + high / 2f;
            NameLine(root, player, person.Nick, left, role == "" ? middle - 11f : middle - 20f, x + width - left);
            if (role != "") Write(root, role, 14f, Soft, left, middle + 1f, x + width - left, 19f);
            y += each;
        }
        if (below > 0f)
        {
            others.Place(x, y + 8f, width, below);
            y += below + 8f;
        }
        return y - top;
    }

    /// <summary>Who the article is about, or came for them.</summary>
    private static string? MarkedOf(NewsArticle news) => news.Kind switch
    {
        NewsKind.Benched => news.Newcomer?.Id, NewsKind.NotRenewed or NewsKind.Transfers or NewsKind.Signing => news.Player!.Id, _ => null,
    };

    /// <summary>Returns the height, or 0 without a coach.</summary>
    private static float DrawCoach(Transform root, NewsClub club, float x, float y, float width)
    {
        if (club.Coach == null || DataStaffs.Get(club.Coach) is not { } coach) return 0f;
        Write(root, T("Coach"), 14f, Soft, x, y, width, 19f);
        NameLine(root, coach, string.IsNullOrEmpty(coach.Nick) ? $"{coach.Name} {coach.Surname}".Trim() : coach.Nick, x, y + 21f, width);
        return 43f;
    }

    /// <summary>Returns the height, or 0 if nobody is on the bench.</summary>
    private static float DrawBench(Transform root, NewsArticle news, NewsClub club, int most, float x, float y, float width)
    {
        if (club.Bench.Count == 0) return 0f;
        var top = y;
        Write(root, T("On the bench"), 14f, Soft, x, y, width, 19f);
        y += 21f;
        var bench = club.Bench.OrderBy(p => p.Id != news.Player!.Id).ToList();
        foreach (var person in bench.Take(most))
        {
            NameLine(root, DataPlayers.Get(person.Id), person.Nick, x, y, width);
            y += 24f;
            var word = person.Id != news.Player!.Id ? "" : news.Kind is NewsKind.Benched or NewsKind.Rumour ? T("On the transfer list") : news.IsWelcome ? T("New") : "";
            if (word == "") continue;
            Write(root, word, 14f, Soft, x + 29f, y - 2f, width - 29f, 19f);
            y += 19f;
        }
        if (bench.Count > most)
        {
            Write(root, T($"and {bench.Count - most} more"), 14f, Soft, x, y, width, 19f);
            y += 19f;
        }
        return y - top;
    }

    /// <summary>The players beside each other, over the whole width.</summary>
    private static float DrawLineUp(Transform root, NewsArticle news, NewsClub club, Look look, float top, float scale)
    {
        const float each = 140f, gap = 6f, photo = 112f, five = 5f * each + 4f * gap, beside = Side + five + 2f * Side, narrow = Wide - beside - Side;
        var ground = Fill(root, Dark, 0f, top, Wide, 0f);
        Fill(root, Rule, 0f, top, Wide, 1f);
        var title = Write(root, NewsTexts.LineUpOf(news), 20f, White, Side, top + 16f, 700f, 26f, bold: true);
        var note = news.Kind == NewsKind.Rumour && news.Other != null ? T($"Without {news.Player!.Nick}") : club.Rank is { } rank ? T($"World rank #{rank}") : "";
        var after = Side + Mathf.Min(700f, WidthOf(title)) + 14f;
        if (note != "") Write(root, note, 15f, Soft, after, top + 17f, Wide - Side - after, 26f);

        var y = top + 54f;
        var marked = MarkedOf(news);
        var line = club.Five.OrderBy(p => p.Id != marked).Take(5).ToList();
        var bottom = y + photo;
        for (var i = 0; i < 5; i++)
        {
            var x = Side + i * (each + gap);
            var person = i < line.Count ? line[i] : null;
            var isMarked = person != null && person.Id == marked;
            var frame = Fill(root, isMarked ? look.Wash : Box, x, y, each, photo).Rect;
            frame.gameObject.AddComponent<RectMask2D>();
            var player = person == null ? null : DataPlayers.Get(person.Id);
            if (player != null) DrawPhoto(frame, player, each / 2f, photo - 3f, photo - 3f, scale);
            Fill(frame, isMarked ? look.Edge : Hex(0x75879b), 0f, photo - 3f, each, 3f);
            if (person == null) continue;

            NameLine(root, player, person.Nick, x, y + photo + 8f, each);
            var role = NewsTexts.RoleOf(person);
            var below = y + photo + 30f;
            if (isMarked && news.ContractEnd is { } end) // Only someone who won't renew is marked here.
            {
                Write(root, T($"Until {end:MMMM yyyy}"), 14f, look.Ink, x, below, each, 19f, bold: true);
                below += 19f;
            }
            if (role != "") Write(root, role, 14f, Soft, x, below, each, 19f);
            bottom = Mathf.Max(bottom, below + 19f);
        }

        var down = y + DrawCoach(root, club, beside, y, narrow);
        if (down > y) down += 14f;
        down += DrawBench(root, news, club, 4, beside, down, narrow);
        if (down > y) Fill(root, Rule, beside - Side, y, 1f, Mathf.Max(bottom, down) - y);
        var height = Mathf.Max(bottom, down) + Side - top;
        ground.Place(0f, top, Wide, height);
        return height;
    }

    /// <summary>A flag and a name that opens the person's page, if they are still in the game.</summary>
    private static void NameLine(Transform root, DataUser? person, string name, float x, float y, float width)
    {
        const float flag = 29f, height = 22f;
        if (!string.IsNullOrEmpty(person?.Country)) NativeUi.Flag(root, person!.Country).PlaceInMiddle(x, y, 22f, height);
        var words = Write(root, name, 17f, person == null ? White : LinkBlue, x + flag, y, width - flag, height);
        if (person != null) AsLink(words, () => ComingUp.OpenPerson(person));
    }

    // Colours

    private static Color Mix(Color from, Color to, float share) => Color.Lerp(from, to, share) with { a = 1f };

    private static Color ColorOf(string? hex) =>
        !string.IsNullOrWhiteSpace(hex) && ColorUtility.TryParseHtmlString(hex.StartsWith("#") ? hex : "#" + hex, out var color) ? color with { a = 1f } : Neutral;
}
