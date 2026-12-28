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
/// What the cards in the game's report emails share: the picture at the top with one answer, bands with numbers, rows below columns, the
/// player strip and maps as steps. All sizes are for a card 1042 wide, as in <see cref="MvpCard"/>.
/// </summary>
internal static class ReportParts
{
    internal const float Wide = 1042f, Hero = 328f, Margin = 20f, Band = 88f, Edge = 3f, Strip = 142f;

    /// <summary>How high a line between rows is. A card is drawn a little smaller, and a line of less than one pixel is missing in some places.</summary>
    internal const float Thin = 1.06f;

    // Where the left column at the top is, the middle of the star, and the right column.
    internal const float Left = 24f, LeftWidth = 294f, Middle = 500f, Right = 694f, RightWidth = 328f;

    // Solid colours, as the game mixes see-through ones in linear light, which makes them brighter than they were designed.
    internal static readonly Color Ground = Hex(0x0d131c), Pale = Hex(0xd5dbe4), Rule = Hex(0x2c3541), Steel = Hex(0x75879b);

    /// <summary>For reports that no tier applies to.</summary>
    internal static MvpCard.Theme Neutral => MvpCard.ThemeOf(TournamentType.T4);

    internal static Color InkOf(double good, double bad) => good > bad ? MvpCard.Green : good < bad ? MvpCard.Red : White;

    /// <param name="draw">Gets the card and how much it is scaled, and returns its height.</param>
    internal static void DrawCard(Panel panel, Func<Transform, float, float> draw) => panel.Box(box =>
    {
        var scale = box.sizeDelta.x / Wide;
        var root = Fill(box, Color.clear, 0f, 0f, Wide, 0f).Rect;
        root.localScale = new Vector3(scale, scale, 1f);
        return draw(root, scale) * scale;
    });

    /// <summary>One of the game's texts for its emails. It answers with the key itself if it has no such text. Then its own view is better, which shows if this throws.</summary>
    internal static string GameText(string key) =>
        EmailTexts.Get(key) is { Length: > 0 } text && text != key ? text : throw new InvalidOperationException($"The game has no text called {key}.");

    // The top

    /// <summary>The few letters for its tier on the corner of a tournament's logo.</summary>
    /// <param name="right">Where they end.</param>
    internal static void DrawTierTag(Transform stage, MvpCard.Theme theme, TournamentType tier, float right, float y)
    {
        const float height = 18f;
        var tag = Label(stage, MvpCard.ShortTier(tier), Least, Hex(0x141926), true);
        var wide = Mathf.Max(21f, WidthOf(tag) + 8f);
        Fill(stage, theme.Ink, right - wide, y, wide, height);
        tag.Place(right - wide, y, wide, height).Rect.SetAsLastSibling();
        Tmp(tag).alignment = TextAlignmentOptions.Midline;
    }

    /// <summary>The picture at the top with a club's logo on its star.</summary>
    /// <param name="isForPeople">Keeps it as bright as behind the MVP.</param>
    internal static Transform DrawHero(Transform root, MvpCard.Theme theme, DataTeam? team, bool isForPeople = false)
    {
        const float crest = 184f;
        var stage = Fill(root, Color.clear, 0f, 0f, Wide, Hero).Rect;
        var art = DrawArt(stage, theme.Art, Wide, Hero);
        // Darker than behind a player, so that a white logo stands out from the star too.
        if (!isForPeople) art.color = Hex(0x929292);
        Fill(stage, theme.Edge, 0f, Hero - Edge, Wide, Edge);
        if (team != null) NativeUi.Logo(stage, team, true).PlaceInMiddle(Middle - crest / 2f, 178f - crest / 2f, crest, crest);
        return stage;
    }

    /// <summary>The one answer on the left, in the largest letters of the card.</summary>
    /// <param name="after">A few words beside it, or "".</param>
    internal static void DrawAnswer(Transform stage, string label, string answer, float size, Color ink, string after)
    {
        Write(stage, label, 17f, White, Left, 132f, LeftWidth, 22f, bold: true);
        var large = Write(stage, answer, size, ink, Left, 150f, after == "" ? LeftWidth : 200f, 90f, bold: true, spacing: -4f);
        if (after == "") return;
        var from = large.Text == "" ? Left : Left + WidthOf(large) + 14f;
        var words = Label(stage, after, 18f, White, true);
        var tall = Shrink(words, Left + LeftWidth - from, 46f);
        words.Place(from, 226f - tall, Left + LeftWidth - from, tall);
    }

    /// <summary>A club's name that opens its page. If it is too long for one line, it is the short one, with the full one in the tooltip.</summary>
    /// <param name="known">The name in the email, for a club the game has forgotten.</param>
    /// <returns>Where the name ends.</returns>
    internal static float WriteClub(Transform into, string? teamId, string? known, float size, float x, float y, float width, float height, bool centred = false, bool isTitle = false)
    {
        var team = string.IsNullOrEmpty(teamId) ? null : DataTeams.Get(teamId);
        var full = team?.Name is { Length: > 0 } name ? name : known ?? "";
        return full == "" ? x : WriteName(into, full, team?.Nick, team == null ? null : () => GamePages.OpenTeam(team), size, x, y, width, height, centred, isTitle);
    }

    /// <summary>One line that opens something. It becomes the short name if it is too long, then gets smaller, and what still doesn't fit ends in dots.</summary>
    /// <returns>Where the name ends.</returns>
    internal static float WriteName(Transform into, string full, string? brief, Action? open, float size, float x, float y, float width, float height, bool centred = false, bool isTitle = false)
    {
        var name = Label(into, full, size, isTitle ? White : LinkBlue, true, isTitle ? -3f : 0f);
        var words = Tmp(name);
        UseShort(name, brief, width);
        if (WidthOf(name) is var wide && wide > width) words.fontSize = Mathf.Max(Least, Mathf.Floor(size * width / wide));
        wide = WidthOf(name);
        words.textWrappingMode = TextWrappingModes.NoWrap;
        if (wide > width)
        {
            (words.overflowMode, wide) = (TextOverflowModes.Ellipsis, width);
            name.Tooltip(full);
        }
        words.alignment = TextAlignmentOptions.MidlineLeft;
        // Only the letters are a link. With an ellipsis, a line that is higher than its box isn't drawn at all.
        var tall = Mathf.Max(height, HeightOf(name, 10000f) + 1f);
        var left = centred ? x + (width - wide) / 2f : x;
        name.Place(left, y - (tall - height) / 2f, wide, tall);
        if (open != null && isTitle) name.Clickable(open);
        else if (open != null) AsLink(name, open);
        return left + wide;
    }

    /// <summary>The result of a match, which opens it. The game forgets old ones, and then nothing happens.</summary>
    internal static void WriteResult(Transform into, string text, string? matchId, Color ink, float size, float x, float y, float width, float height)
    {
        var score = Label(into, text, size, ink, true);
        var wide = Mathf.Min(width, WidthOf(score));
        Tmp(score).textWrappingMode = TextWrappingModes.NoWrap;
        Tmp(score).alignment = TextAlignmentOptions.Midline;
        score.Place(x + (width - wide) / 2f, y, wide, height);
        if (!string.IsNullOrEmpty(matchId)) AsLink(score, () => { if (MatchStorage.Get(matchId) != null) LinkHelper.HandleLink(LinkFormatter.GetMatchLinkId(matchId)); });
    }

    /// <summary>The line at the top of a section. The picture at the top of the card ends with one already.</summary>
    internal static void DrawEdge(Transform root, MvpCard.Theme theme, float y)
    {
        if (y > Hero) Fill(root, theme.Edge, 0f, y, Wide, Edge);
    }

    // Numbers

    /// <summary>Numbers with what they are below, each as wide as it needs, up to the right side. Returns where they start, with the space before them.</summary>
    internal static float DrawFigures(Transform root, IReadOnlyList<(string Value, string Label, Color Ink)> figures, Color ground, float right, float y, float size = 28f, float label = 14f, float gap = 36f)
    {
        var tall = size * 36f / 28f;
        for (var i = figures.Count - 1; i >= 0; i--)
        {
            var (value, words) = (Label(root, figures[i].Value, size, figures[i].Ink, true), Label(root, figures[i].Label, label, Pale));
            var width = Mathf.Max(WidthOf(value), WidthOf(words));
            right -= width;
            value.Place(right, y, width, tall);
            words.Place(right, y + tall + 1f, width, 20f);
            Tmp(value).alignment = Tmp(words).alignment = TextAlignmentOptions.Midline;
            if (i > 0) Fill(root, Color.Lerp(ground, White, 0.22f), right - gap / 2f, y + 4f, 1f, tall + 16f);
            right -= gap;
        }
        return right;
    }

    /// <summary>A plain bar that shows a share of the whole.</summary>
    internal static void DrawShare(Transform root, double share, Color ink, float x, float y, float width, float height)
    {
        Fill(root, Rule, x, y, width, height);
        if (share > 0) Fill(root, ink, x, y, width * Mathf.Clamp01((float)share), height);
    }

    // Rows

    /// <summary>Rows with their name on the left and a thin line between them.</summary>
    internal sealed class Rows
    {
        private readonly Transform _root;
        private readonly float _labels, _end;
        private bool _isLater;

        /// <param name="labels">How much room the names have.</param>
        /// <param name="end">Where the lines end.</param>
        internal Rows(Transform root, float labels, float end, float y) => (_root, _labels, _end, Y) = (root, labels, end, y);

        /// <summary>Where the next row starts.</summary>
        internal float Y { get; private set; }

        /// <param name="draw">Gets the top of the row and its height.</param>
        internal void Add(string label, Action<float, float> draw, Color? ink = null)
        {
            var words = Label(_root, label, 15f, ink ?? Soft);
            var tall = Shrink(words, _labels - 10f, 38f);
            var height = Mathf.Max(31f, tall + 6f);
            if (_isLater) Fill(_root, Rule, Margin, Y, _end - Margin, Thin);
            words.Place(Margin, Y + (height - tall) / 2f, _labels - 10f, tall);
            draw(Y, height);
            Y += height;
            _isLater = true;
        }
    }

    /// <summary>How much room <see cref="DrawShowAll"/> needs.</summary>
    internal const float ShowAll = 40f;

    private static readonly HashSet<string> Whole = new();
    private static IntPtr _wholeIn;

    /// <summary>How many rows of a long list to draw. All of them once the player asked for that, until another email's list is shown whole.</summary>
    /// <param name="list">Its name, if the email has several.</param>
    /// <param name="most">Up to this many are always shown.</param>
    /// <param name="cut">How many of a longer list show at first.</param>
    internal static int RowsOf(ReportEmail email, string list, int count, int most, int cut) =>
        count <= most || _wholeIn == email.Email.Pointer && Whole.Contains(list) ? count : cut;

    /// <summary>The line below a long list that shows the rest of it.</summary>
    internal static void DrawShowAll(Transform root, ReportEmail email, string list, string text, float x, float y, float width)
    {
        var words = Label(root, text, 16f, LinkBlue, true);
        var tall = Shrink(words, width, ShowAll - 4f);
        var wide = Mathf.Min(width, WidthOf(words));
        Tmp(words).alignment = TextAlignmentOptions.Midline;
        words.Place(x + (width - wide) / 2f, y + (ShowAll - tall) / 2f, wide, tall);
        AsLink(words, () =>
        {
            if (_wholeIn != email.Email.Pointer) Whole.Clear();
            _wholeIn = email.Email.Pointer;
            Whole.Add(list);
            DrawAgain();
        });
    }

    private static void DrawAgain()
    {
        ReportEmails.Refresh();
        Canvas.ForceUpdateCanvases(); // Before the email checks how far it can scroll, so that it stays where it is.
    }

    private static string _part = "";
    private static IntPtr _partIn;

    /// <summary>The part of a card whose details the player opened, or "".</summary>
    internal static string OpenPartOf(ReportEmail email) => _partIn == email.Email.Pointer ? _part : "";

    /// <summary>Shows the details of one part of the card in place of any other's, or of none with "".</summary>
    internal static void OpenPart(ReportEmail email, string part)
    {
        (_part, _partIn) = (part, email.Email.Pointer);
        DrawAgain();
    }

    // A player

    /// <summary>Someone in front of the star. What goes over the edge of the frame is cut off.</summary>
    /// <param name="scale">Of the whole card.</param>
    /// <param name="art">How much smaller the star is than at the top.</param>
    /// <param name="photo">How high the photo is, from 12 below the top of the frame. It can go over the bottom.</param>
    internal static void DrawFace(Transform root, MvpCard.Theme theme, DataUser? person, float scale, float x, float y, float width, float height, float art, float photo)
    {
        var frame = Fill(root, Color.clear, x, y, width, height).Rect;
        frame.gameObject.AddComponent<RectMask2D>();
        var star = Fill(frame, Color.clear, width / 2f - 500f * art, -14f, 0f, 0f).Rect;
        star.localScale = new Vector3(art, art, 1f);
        DrawArt(star, theme.Art, Wide, Hero);
        if (person != null) DrawPhoto(frame, person, width / 2f, 12f + photo, photo, scale);
    }

    /// <summary>A player in front of the star, with nick, name and club beside the picture. It is <see cref="Strip"/> high.</summary>
    /// <param name="nick">The one in the email, for a player the game has forgotten.</param>
    /// <param name="numbers">Draws the numbers on the right and returns how far the texts can go.</param>
    /// <param name="noClub">In place of the club if there is none, or "".</param>
    internal static void DrawPlayer(Transform root, MvpCard.Theme theme, float scale, float y, string title, DataPlayer? player, string? nick, string? teamId, Func<float> numbers, string noClub = "")
    {
        const float picture = 250f, x = picture + 24f;
        Fill(root, theme.Wash, 0f, y, Wide, Strip);
        DrawFace(root, theme, player, scale, 0f, y, picture, Strip, 0.62f, 210f);
        DrawEdge(root, theme, y);

        var width = numbers() - x - 16f;
        var facts = new List<Fact>();
        if (player != null) facts.AddRange(Person(player, 0).Take(1).Select(f => f with { Short = player.Surname }));
        var club = string.IsNullOrEmpty(teamId) ? new List<Fact>() : Club(teamId).Select(f => f with { Short = DataTeams.Get(teamId)?.Nick }).ToList();
        if (club.Count == 0 && noClub != "") club.Add(new(noClub));
        facts.AddRange(club);

        // Beside wide numbers the facts need a second line, and then everything above them moves up.
        var below = Fill(root, Color.clear, x, y + 96f, width, 0f);
        var isTight = Flow(below.Rect, facts, 0f, 0f, width, 17f) > 30f;
        if (isTight) below.Place(x, y + 78f, width, 0f);
        var (top, size, tall) = isTight ? (y + 30f, 38f, 46f) : (y + 37f, 44f, 52f);
        Write(root, title, 17f, theme.Ink, x, y + (isTight ? 10f : 16f), width, 22f, bold: true);
        var name = Write(root, player?.Nick ?? nick ?? "", size, White, x, top, width, tall, bold: true, spacing: -3f);
        if (player == null) return;
        name.Place(x, top, Mathf.Min(WidthOf(name), width), tall);
        name.Clickable(() => GamePages.OpenPlayer(player));
    }

    // Maps

    /// <param name="IsKnown">False for a map the report says nothing about.</param>
    /// <param name="Ink">The colour of its win rate.</param>
    /// <param name="Marks">What stands above its picture.</param>
    /// <param name="Note">In place of the wins and losses if there are none.</param>
    internal sealed record MapStep(MapType Map, bool IsKnown, int Won, int Lost, int Tied, Color Ink, IReadOnlyList<(string Text, Color Ink)> Marks, string Note = "")
    {
        internal int Played => Won + Lost + Tied;
        internal double Rate => Played == 0 ? 0 : (double)Won / Played;
        internal string Record => Tied > 0 ? $"{Won}–{Lost}–{Tied}" : $"{Won}–{Lost}";
    }

    /// <summary>
    /// The name on a map's picture is red if the map isn't in the pool now, as on the game's training page. On a report's card red means lost or
    /// dangerous, so it is white there.
    /// </summary>
    internal static void WriteWhite(NativePart picture)
    {
        foreach (var words in picture.Rect.GetComponentsInChildren<TMP_Text>(true)) words.color = White;
    }

    /// <summary>Every map as a step, higher for a better win rate, with its picture on top. Returns the height.</summary>
    /// <param name="after">A few words beside the title, or "".</param>
    /// <param name="rows">Adds rows below. It also gets where the first column starts and how wide each is.</param>
    internal static float DrawMaps(Transform root, MvpCard.Theme theme, string title, string after, IReadOnlyList<MapStep> maps, float y, Action<Rows, float, float> rows)
    {
        const float above = 14f, head = 34f, labels = 136f, picture = 56f, pad = 3f, near = 4f, below = 16f, from = Margin + labels;
        var ground = Fill(root, Ground, 0f, y, Wide, 0f);
        var column = Mathf.Min((Wide - Margin - from) / maps.Count, maps.Count <= 3 ? 300f : 220f);
        var inside = column - 2f * pad;

        var heading = Write(root, title, 20f, White, Margin, y + above, 420f, 25f, bold: true);
        var beside = Margin + WidthOf(heading) + 16f;
        if (after != "") Write(root, after, 15f, Soft, beside, y + above, Wide - Margin - beside, 25f);

        var marks = maps.Select(m => m.Marks.Select(mark =>
        {
            var words = Label(root, mark.Text, 14f, mark.Ink, true);
            Tmp(words).alignment = TextAlignmentOptions.Midline;
            return (Words: words, Tall: Shrink(words, inside, 38f));
        }).ToList()).ToList();
        var notes = maps.Select(m =>
        {
            if (m.Played > 0 || m.Note == "") return (Words: null, Tall: 0f);
            var words = Label(root, m.Note, 14f, Soft);
            Tmp(words).alignment = TextAlignmentOptions.Midline;
            return (Words: (NativeText?)words, Tall: Shrink(words, inside - 6f, 34f));
        }).ToList();

        float Rise(int i) => maps[i].Played > 0 ? 70f + 90f * (float)maps[i].Rate : 48f + notes[i].Tall + 6f;
        var bottom = y + above + head + Enumerable.Range(0, maps.Count).Max(i => Rise(i) + picture + near + marks[i].Sum(m => m.Tall));

        for (var i = 0; i < maps.Count; i++)
        {
            var (map, left, height) = (maps[i], from + column * i + pad, Rise(i));
            var edge = bottom - height;
            DrawArt(Fill(root, Color.clear, left, edge, inside, height).Rect, "career-step.jpg", inside, height);
            WriteWhite(NativeUi.MapPicture(root, map.Map, map.IsKnown, inside, picture).Place(left, edge - picture));
            var has = map.Played > 0;
            Fill(root, has ? map.Ink : Steel, left, edge, inside, 3f);
            Write(root, has ? Averages.Percent(map.Rate) : "–", 30f, has ? map.Ink : Steel, left, edge + 9f, inside, 34f, TextAlignmentOptions.Midline, bold: true, spacing: -2f);
            if (has) Write(root, map.Record, 16f, White, left, edge + 43f, inside, 20f, TextAlignmentOptions.Midline, bold: true);
            if (notes[i].Words is { } note)
            {
                note.Place(left + 3f, edge + 43f, inside - 6f, notes[i].Tall);
                note.Rect.SetAsLastSibling();
            }
            var at = edge - picture - near;
            foreach (var (words, tall) in Enumerable.Reverse(marks[i]))
            {
                at -= tall;
                words.Place(left, at, inside, tall);
            }
        }
        Fill(root, theme.Edge, Margin, bottom, Wide - 2f * Margin, 2f);

        var table = new Rows(root, labels, from + column * maps.Count, bottom + 6f);
        rows(table, from, column);
        var end = table.Y + below;
        ground.Place(0f, y, Wide, end - y);
        return end - y;
    }
}
