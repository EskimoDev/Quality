using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using QualityLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Quality.CardParts;

namespace Quality;

/// <summary>
/// The card in the email about a career that has ended. Each season is a step, as high as its rating, with what was won standing on it. Below
/// are the clubs by date, the time at the user's club, the honours and the numbers. All sizes are for a card 1042 wide, as in <see cref="MvpCard"/>.
/// </summary>
internal static class CareerCard
{
    private const float Wide = 1042f, Hero = 303f, Side = 20f, Above = 14f, Below = 18f;

    /// <summary>With no more years than this, the numbers are beside the steps, and the steps are this wide.</summary>
    private const int FewYears = 3;
    private const float FewWide = 580f;

    /// <summary>A smaller fee is nothing to look back on.</summary>
    private const int LeastFee = 25000;

    // Solid colours, as the game mixes see-through ones in linear light, which makes them brighter than they were designed.
    private static readonly Color Ground = Hex(0x0d131c), Block = Hex(0x17202b), Pale = Hex(0xd5dbe4), Rule = Hex(0x2c3541);

    internal static void Draw(Panel panel, EmailCard card, CareerRecord career)
    {
        var theme = MvpCard.ThemeOf(career.Titles.FirstOrDefault()?.Tier ?? TournamentType.T4);
        card.Frame = theme.Edge;
        panel.Box(box =>
        {
            var scale = box.sizeDelta.x / Wide;
            var root = Fill(box, Color.clear, 0f, 0f, Wide, 0f).Rect;
            root.localScale = new Vector3(scale, scale, 1f);
            var facts = FactsOf(career);
            DrawHero(root, career, theme, facts.Select(f => LargeCount(f.Text, f.Count)), scale);

            var y = Hero;
            var isShort = career.LastDay.Year - FirstYear(career) < FewYears && career.Numbers != null;
            if (isShort)
            {
                var (left, right) = (Fill(root, Ground, 0f, y, FewWide, 0f), Fill(root, Dark, FewWide, y, Wide - FewWide, 0f));
                var height = Above + DrawTotals(root, career, facts, FewWide + Side, y + Above, Wide - FewWide - 2f * Side, true) + Below;
                height = DrawYears(root, career, theme, y, FewWide, height);
                left.Place(0f, y, FewWide, height);
                right.Place(FewWide, y, Wide - FewWide, height);
                y += height;
            }
            else if (career.Seasons.Count > 0 || career.Clubs.Count > 0)
            {
                var ground = Fill(root, Ground, 0f, y, Wide, 0f);
                var height = DrawYears(root, career, theme, y, Wide, 0f);
                ground.Place(0f, y, Wide, height);
                y += height;
            }
            if (career.Home is { } home && DataTeams.Get(home.Team) is { } team) y += DrawHome(root, career, home, team, theme, y);

            var (honours, totals) = (career.Wins.Count > 0 || career.Cups.Count > 0 || career.Podiums.Count > 0 || Top20(career).Any(), !isShort && career.Numbers != null);
            if (honours || totals)
            {
                const float right = 392f, whole = Wide - 2f * Side;
                var ground = Fill(root, Dark, 0f, y, Wide, 0f);
                var height = honours ? DrawHonours(root, career, Side, y + Above, totals ? whole - right - 32f : whole) : 0f;
                if (totals) height = Mathf.Max(height, DrawTotals(root, career, facts, honours ? Wide - Side - right : Side, y + Above, honours ? right : whole, false));
                height += Above + Below;
                ground.Place(0f, y, Wide, height);
                y += height;
            }
            return y * scale;
        });
    }

    private static IEnumerable<CareerSeason> Top20(CareerRecord career) => career.Seasons.Where(s => s.Top20 != null).OrderBy(s => s.Top20);
    private static int Played(CareerRecord career) => career.Seasons.Count(s => s.Maps != null);
    private static int FirstYear(CareerRecord career) => career.Seasons.Count > 0 ? career.Seasons[0].Year : career.LastDay.Year;
    private static List<string> Awards(CareerRecord career) =>
        career.Cups.Where(c => c.Mvp).OrderByDescending(c => c.Year).Select(c => c.Name).Concat(career.Wins.Where(w => w.Mvp).Select(NameOf)).ToList();

    /// <summary>The names of one event's titles. The country is said once if it is always the same.</summary>
    private static List<string> Names(IReadOnlyList<CupWin> won)
    {
        var once = won.All(c => c.Country == won[0].Country);
        return won.Select((c, i) => once && i < won.Count - 1 ? c.Name : T($"{c.Name}, with {Translations.Country(c.Country)}")).ToList();
    }

    // Texts

    private static string Strong(string text, int percent = 100) => $"<size={percent}%><b><color=#fafbfd>{text}</color></b></size>";

    /// <summary>Makes the count in a text large, wherever the language has it. Not another number, such as the 20 in "2 top 20 places".</summary>
    private static string LargeCount(string text, int count) => new Regex($@"(?<!\d){Regex.Escape(T($"{count:N0}"))}(?!\d)").Replace(text, m => Strong(m.Value, 200), 1);

    private static float Measure(Transform into, string text, float size, bool bold = false)
    {
        var part = Label(into, text, size, White, bold);
        var width = WidthOf(part);
        part.Remove();
        return width;
    }

    /// <summary>The first of these that fits on one line, if need be with the smallest letters. Null if none does.</summary>
    private static string? FirstThatFits(Transform into, float width, params string?[] texts) => texts.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t) && Measure(into, t, Least) <= width);

    /// <summary>As many names as there is room for, and how many more there are. The rest is in the tooltip. Returns the height.</summary>
    /// <param name="lines">0 for all names.</param>
    private static float WriteNames(Transform into, IReadOnlyList<string> names, int lines, float x, float y, float width, float height)
    {
        var part = Label(into, names[0], 15f, Pale);
        var room = HeightOf(part, 10000f) * lines + 1f;
        for (var shown = names.Count; shown > 0; shown--)
        {
            var text = string.Join(", ", names.Take(shown));
            part.Text = shown < names.Count ? $"{text} {T($"and {names.Count - shown} more")}" : text;
            if (lines == 0 || HeightOf(part, width) <= room) break;
        }
        if (!part.Text.EndsWith(names[^1])) part.Tooltip(string.Join("\n", names));
        height = Mathf.Max(height, HeightOf(part, width));
        Tmp(part).alignment = TextAlignmentOptions.MidlineLeft;
        part.Place(x, y, width, height);
        return height;
    }

    private static string NameOf(CareerWin win) => $"{win.Name} {win.Year}";

    // The top

    /// <summary>The first three that are known. A career without titles is told by its maps and kills.</summary>
    private static List<(string Kind, string Text, int Count)> FactsOf(CareerRecord career)
    {
        var facts = new List<(string, string, int)>();
        var (titles, seasons, numbers) = (career.Titles.Count(), Played(career), career.Numbers);
        var top20 = Top20(career).Count();
        Add("titles", titles, T(titles, "1 trophy", $"{titles} trophies"));
        Add("majors", career.Majors, T(career.Majors, "1 Major", $"{career.Majors} Majors"));
        Add("mvp", career.MvpAwards, T(career.MvpAwards, "1 MVP award", $"{career.MvpAwards} MVP awards"));
        Add("top20", top20, T(top20, "1 top 20 place", $"{top20} top 20 places"));
        if (seasons > 2) Add("seasons", seasons, T(seasons, "1 season", $"{seasons} seasons"));
        if (numbers != null) Add("maps", numbers.Maps, T(numbers.Maps, "1 map", $"{numbers.Maps:N0} maps"));
        if (numbers != null) Add("kills", numbers.Kills, T(numbers.Kills, "1 kill", $"{numbers.Kills:N0} kills"));
        return facts.Take(3).ToList();

        void Add(string kind, int count, string text)
        {
            if (count > 0) facts.Add((kind, text, count));
        }
    }

    private static void DrawHero(Transform root, CareerRecord career, MvpCard.Theme theme, IEnumerable<string> facts, float scale)
    {
        const float edge = 3f, x = 26f, width = 640f, between = 18f;
        var stage = Fill(root, Color.clear, 0f, 0f, Wide, Hero).Rect;
        DrawArt(stage, $"career-{ArtOf(theme)}.jpg", Wide, Hero - edge);
        var player = DataPlayers.Get(career.Player);
        if (player != null) DrawPhoto(stage, player, 826f, Hero - edge, 289f, scale);
        Fill(stage, theme.Edge, 0f, Hero - edge, Wide, edge);

        Write(stage, T($"Last day: {career.LastDay:d MMMM yyyy}"), 17f, Pale, x, 16f, width, 22f);
        Write(stage, career.Nick, 88f, White, x, 38f, width, 94f, bold: true, spacing: -4f);
        var (first, last) = (career.Since, career.LastDay.Year);
        var years = first == null ? $"{last}" : !career.IsWhole && Played(career) < 3 ? T($"Since {first}") : first == last ? $"{last}" : $"{first} – {last}";
        var part = Write(stage, years, 38f, theme.Ink, x, 132f, 400f, 44f, bold: true);
        if (career.Next is { } next)
        {
            var after = x + WidthOf(part) + between;
            Fill(stage, Hex(0x5b6675), after, 141f, 1f, 26f);
            Write(stage, next == StaffRole.Coach ? T("Next: coach") : T("Next: analyst"), 20f, White, after + between, 132f, x + width - after - between, 44f);
        }

        var person = new List<Fact>();
        if (player != null) person.AddRange(Person(player, last).Where(f => f.Open != null).Select(f => f with { Short = player.Surname }));
        else if (career.Name != "") person.Add(new(career.Name));
        if (career.Age is { } age) person.Add(new(T($"Age {age}")));
        var club = Club(career.LastClub).Select(f => f with { Short = DataTeams.Get(career.LastClub)?.Nick }).ToList();
        if (club.Count > 0 && career.WasFree) person.Add(new(T("Last club")));
        var y = 184f + Flow(stage, person.Concat(club), x, 184f, width, 18f) + 14f;

        var parts = facts.Select(f => Label(stage, f, 18f, Pale)).ToList();
        while (parts.Count > 0 && Tmp(parts[0]).fontSize > Least && parts.Sum(p => WidthOf(p) + 2f * between) > width)
            foreach (var fact in parts) Tmp(fact).fontSize--;
        var left = x;
        foreach (var fact in parts)
        {
            if (left > x) Fill(stage, Hex(0x5b6675), left - between, y + 2f, 1f, 40f);
            Tmp(fact).alignment = TextAlignmentOptions.MidlineLeft;
            var wide = WidthOf(fact);
            fact.Place(left, y, wide, Mathf.Max(44f, HeightOf(fact, 10000f)));
            left += wide + 2f * between;
        }
    }

    /// <summary>The part of the pictures' names that says for which tier they are.</summary>
    private static string ArtOf(MvpCard.Theme theme) => theme.Trophy switch { HonourKind.Major => "major", HonourKind.Tier1 => "tier1", HonourKind.Tier2 => "tier2", _ => "lower" };

    // The seasons

    /// <summary>What stands on a step.</summary>
    /// <param name="More">How many trophies there was no room for.</param>
    private sealed record Stand(List<CareerWin> Wins, int More, float Scale)
    {
        internal const float Overlap = 10f, Badge = 24f, MoreWide = 22f;

        internal float WidthOf(CareerWin win) => win.IsTitle ? Size(win) * Scale : Badge;
        internal float HeightOf(CareerWin win) => win.IsTitle ? Size(win) * Scale * 1.25f + (win.Mvp ? Badge + 2f : 0f) : Badge;
        internal float Width => Wins.Sum(w => WidthOf(w)) - Overlap * Math.Max(0, Wins.Count - 1) + (More > 0 ? MoreWide : 0f);
        internal float Height => Wins.Count == 0 ? 0f : Wins.Max(w => HeightOf(w));

        private static float Size(CareerWin win) => win.Tier switch { TournamentType.Major => 52f, TournamentType.T1 => 38f, _ => 32f };

        /// <summary>The trophies get smaller first, and then the least important ones go.</summary>
        internal static Stand Of(IEnumerable<CareerWin> wins, float column)
        {
            var all = wins.OrderBy(w => !w.IsTitle).ToList();
            for (var shown = all.Count; ; shown--)
            {
                var stand = new Stand(all.Take(shown).ToList(), all.Count - shown, 1f);
                if (shown == 0) return stand;
                var fits = column / stand.Width;
                if (fits >= 0.7f || shown == 1) return stand with { Scale = Mathf.Min(column >= 150f ? 1.4f : 1f, fits) };
            }
        }
    }

    /// <summary>The steps and the clubs below them.</summary>
    /// <param name="least">How high all of it is at least.</param>
    private static float DrawYears(Transform root, CareerRecord career, MvpCard.Theme theme, float y, float wide, float least)
    {
        const float head = 28f, line = 2f, clubs = 66f, rise = 72f, badge = 29f;
        DrawHead(root, career, y + Above, wide);
        var (first, last) = (FirstYear(career), career.LastDay.Year);
        var column = (wide - 2f * Side) / (last - first + 1);
        var (isWide, isNarrow) = (column >= 150f, column < 110f);
        var pad = isNarrow ? 5f : 9f;
        var inner = column - 6f - 2f * pad;

        var played = career.Seasons.Where(s => s.Maps != null).ToList();
        var best = career.Seasons.Find(s => s.IsBest);
        var ratings = played.Where(s => !HasFew(s)).Select(s => s.Rating ?? 0).DefaultIfEmpty().ToList();
        var (low, spread) = (ratings.Min(), Math.Max(ratings.Max() - ratings.Min(), 0.15));
        var bestLines = Measure(root, T("Best season"), Least, true) <= inner ? 1 : 2;
        var isBrief = played.Any(s => Measure(root, MapsOf(s), Least) > inner);
        var floor = played.Select(s => Needed(s) - Rise(s)).Append(80f).Max();
        var stands = career.Seasons.ToDictionary(s => s.Year, s => Stand.Of(career.WonIn(s.Year), column));

        var area = career.Seasons.Select(s => Tall(s) + stands[s.Year].Height + 10f).Append(26f).Max(); // With the heading's own space, 18 are free above.
        var lit = best != null && stands[best.Year].Wins.Count > 0 ? best : null; // With nothing on the step, the light looks like a cloud.
        if (lit != null) area = Mathf.Max(area, Tall(lit) + 62f); // Room for the light.
        area = Mathf.Max(area, least - Above - head - line - clubs - Below);
        var bottom = y + Above + head + area;

        // First, as it isn't see-through.
        if (lit != null)
        {
            var (width, height) = (column * (isWide ? 2f : 3f), 2f * (area - Tall(lit) - 12f));
            var room = Fill(root, Color.clear, 0f, bottom - area, wide, area).Rect;
            room.gameObject.AddComponent<RectMask2D>();
            DrawArt(Fill(room, Color.clear, Side + column * (lit.Year - first + 0.5f) - width / 2f, 0f, width, height).Rect, $"career-light-{ArtOf(theme)}.png", width, height);
        }
        for (var year = first; year <= last; year++)
        {
            var x = Side + column * (year - first);
            var season = career.Seasons.Find(s => s.Year == year);
            if (season?.Maps != null) DrawStep(season, x);
            Write(root, $"{year}", 15f, season?.Maps == null ? Hex(0x7d8896) : season.IsBest ? White : Pale, x + 3f + pad, bottom - 25f, inner, 20f);
            if (season != null) DrawStand(root, stands[year], x + column / 2f, bottom - Tall(season));
        }
        DrawClubs(root, career, theme, new(first, 1, 1), new(last + 1, 1, 1), Side, bottom, wide - 2f * Side, clubs);
        return Above + head + area + line + clubs + Below;

        static string MapsOf(CareerSeason season) => T(season.Maps ?? 0, "1 map", $"{season.Maps ?? 0:N0} maps");
        float Letters(CareerSeason season) => !season.IsBest ? 24f : isWide ? 36f : 28f;

        // Too few maps to be the best season, whatever the rating.
        bool HasFew(CareerSeason season) => best != null && !season.IsBest && season.Maps < HallOfFame.FullSeason;

        float Rise(CareerSeason season)
        {
            var height = rise * (float)(((season.Rating ?? low) - low) / spread);
            return HasFew(season) ? Mathf.Min(Mathf.Max(height, 0f), Rise(best!) - 10f) : height;
        }

        // Everything that is written on the step.
        float Needed(CareerSeason season) => 8f + Letters(season) * 1.1f + 17f + (season.IsBest ? 3f + 17f * bestLines : 0f) + (isNarrow && season.Top20 != null ? badge + 4f : 0f) + 27f;

        // A year without maps has no step.
        float Tall(CareerSeason season) => season.Maps != null ? floor + Rise(season) : 26f;

        void DrawStep(CareerSeason season, float x)
        {
            var (left, top, height, width, letters) = (x + 3f, bottom - Tall(season), Tall(season), column - 6f, Letters(season));
            var (soft, count) = (Hex(0xcdd6e1), season.Maps ?? 0);
            var few = HasFew(season) ? T(count, "Only 1 map, too few to be the best season.", $"Only {count} maps, too few to be the best season.") : null;
            var step = Fill(root, Color.clear, left, top, width, height);
            if (few != null) step.Tooltip(few);
            DrawArt(step.Rect, season.IsBest ? $"career-step-{ArtOf(theme)}.jpg" : "career-step.jpg", width, height);
            Fill(root, season.IsBest ? theme.Ink : Hex(0x75879b), left, top, width, 3f);
            var at = top + 8f;
            var beside = season.Top20 != null && !isNarrow;
            if (season.Rating is { } rating) Write(root, Averages.Two(rating), letters, few != null ? soft : White, left + pad, at, beside ? width - pad - 43f : inner, letters * 1.1f, bold: true);
            at += letters * 1.1f;
            var maps = Write(root, isBrief ? $"{season.Maps:N0}" : MapsOf(season), 14f, soft, left + pad, at, inner, 17f);
            if (isBrief) maps.Tooltip(few ?? MapsOf(season));
            at += 17f;
            if (season.IsBest)
            {
                var words = Label(root, T("Best season"), 14f, White, true);
                var tall = Mathf.Max(17f * bestLines, Shrink(words, inner, 17f * bestLines + 2f));
                words.Place(left + pad, at + 3f, inner, tall);
                at += tall + 3f;
            }
            if (season.Top20 == null) return;
            var (placeX, placeY) = isNarrow ? (left + pad, at + 2f) : (left + width - 41f, top + 3f);
            DrawPlace(root, season.Top20, placeX, placeY, 34f, badge);
        }
    }

    /// <param name="wide">Of the card, or of its left side.</param>
    private static void DrawHead(Transform root, CareerRecord career, float y, float wide)
    {
        const float height = 24f, size = 15f, gap = 7f;
        var (seasons, clubs, loans) = (Played(career), career.Clubs.Where(c => c.Team != "").Select(c => c.Team).Distinct().Count(), career.Clubs.Sum(c => c.Loans.Count));
        var isFew = !career.IsWhole && seasons is 1 or 2;
        var parts = new List<string>();
        if (seasons > 0) parts.Add(isFew ? T(seasons, "1 season on record", $"{seasons} seasons on record") : T(seasons, "1 season", $"{seasons} seasons"));
        if (clubs > 0 && !isFew) parts.Add(T(clubs, "1 club", $"{clubs} clubs"));
        var text = string.Join(", ", parts);
        var lent = T(loans, "a loan", $"{loans} loans");
        if (loans > 0 && !isFew) text = T($"{text} and {lent}");
        var title = Write(root, text, 20f, White, Side, y, wide - 2f * Side, height, bold: true);

        var (left, right) = (Side + (text == "" ? 0f : WidthOf(title) + 14f), wide - Side);
        var missing = career.Unread.Count > 0 ? T("Some years are missing.") : null;
        var kept = missing == null ? 0f : Measure(root, missing, size) + 18f; // It matters more than the rest.
        var keys = new List<(float Width, string Text, Action<float> Draw)>();
        if (career.Wins.Any(w => w.Mvp)) keys.Add((20f, T("MVP award"), x => DrawBadge(root, x, y + 2f, 20f))); // Only those stand on the steps.
        if (Top20(career).Any()) keys.Add((26f, T("Top 20 place"), x => DrawPlace(root, null, x, y + 2f, 26f, 20f)));
        foreach (var (width, words, draw) in keys)
        {
            var letters = Measure(root, words, size);
            if (right - letters - gap - width < left + kept) continue;
            Write(root, words, size, Soft, right - letters, y, letters, height);
            draw(right - letters - gap - width);
            right -= letters + gap + width + 18f;
        }

        var higher = seasons > 1 ? T("Higher step: better EMTV rating.") : null;
        var since = career.IsWhole || isFew || career.Since == null ? null : T($"On record since {career.Since}.");
        var note = FirstThatFits(root, right - left, Together(missing, since, higher), Together(missing, since), Together(missing, higher)) ?? missing;
        if (note != null) Write(root, note, size, Soft, left, y + 1f, right - left, height);

        static string Together(params string?[] notes) => string.Join(" ", notes.Where(n => n != null));
    }

    /// <param name="centre">Of the step.</param>
    /// <param name="bottom">The top of the step.</param>
    private static void DrawStand(Transform root, Stand stand, float centre, float bottom)
    {
        // The most important one is in the middle and in front.
        var order = stand.Wins.Skip(1).ToList();
        if (stand.Wins.Count > 0) order.Insert((stand.Wins.Count - 1) / 2, stand.Wins[0]);
        var x = centre - stand.Width / 2f;
        var places = new List<(CareerWin Win, float X)>();
        foreach (var win in order)
        {
            places.Add((win, x));
            x += stand.WidthOf(win) - Stand.Overlap;
        }
        if (stand.More > 0) Write(root, $"+{stand.More}", 14f, White, x + Stand.Overlap, bottom - 22f, Stand.MoreWide, 20f, TextAlignmentOptions.Midline, bold: true);
        foreach (var (win, left) in places.OrderByDescending(p => stand.Wins.IndexOf(p.Win)))
        {
            var (width, top) = (stand.WidthOf(win), bottom - stand.HeightOf(win));
            if (win.IsTitle) DrawTrophy(root, new Honour(HallPlayer.KindOf(win.Tier), win.Year, 1, win.Name, win.Logo), left, bottom - width * 1.25f, width, width * 1.25f);
            if (win.Mvp) DrawBadge(root, left + (width - Stand.Badge) / 2f, top, Stand.Badge).Tooltip(win.Name);
        }
    }

    private static NativePart DrawBadge(Transform root, float x, float y, float size) =>
        NativeUi.Picture(root, Cell.Honour(new Honour(HonourKind.Mvp, 0, 1, "", ""))).Place(x, y, size, size);

    /// <summary>The pennant with a place in the top 20.</summary>
    /// <param name="place">Null for the one that explains the others.</param>
    private static void DrawPlace(Transform root, int? place, float x, float y, float width, float height)
    {
        var color = place switch { 1 => Hex(0xffcd5d), 3 => Hex(0xffa769), _ => Hex(0xd5dfea) };
        var straight = height * 0.72f;
        Fill(root, color, x, y, width, straight);
        // The lower half of a flattened diamond is its point.
        var point = Fill(root, Color.clear, x, y + straight, 0f, 0f).Rect;
        point.localScale = new Vector3(1f, 2f * (height - straight) / width, 1f);
        Diamond(point, color, width / 2f, 0f, width / Mathf.Sqrt(2f));
        Write(root, $"#{place}", Mathf.Max(Least, height * 0.55f), Hex(0x141926), x + 1f, y + 1f, width - 2f, height * 0.8f, TextAlignmentOptions.Midline, bold: true);
    }

    // The clubs

    private static void DrawClubs(Transform root, CareerRecord career, MvpCard.Theme theme, DateTime start, DateTime end, float x, float y, float width, float height)
    {
        const float line = 2f, step = 8f;
        var top = y + line;
        Fill(root, theme.Edge, x, y, width, line);
        var moves = new List<float>();
        var loans = new List<float>();
        foreach (var stay in career.Clubs)
        {
            var (from, to) = (At(stay.From ?? start), At(stay.To));
            if (to - from < 1f) continue; // Before the first season.
            moves.Add(from);
            var box = Fill(root, stay.Team == "" ? Color.clear : ColorOf(stay.Team, Block), from, top, to - from - line, height);
            // The club is named in the widest part that no loan covers.
            var (free, left, room) = (from, from, 0f);
            foreach (var loan in stay.Loans)
            {
                var (away, back) = (At(loan.From), At(loan.To));
                if (back - away < 1f) continue;
                Widest(away);
                free = back;
                loans.AddRange(new[] { away, back });
                var part = Fill(root, ColorOf(loan.Team, Ground), away, top + step, back - away, height - step);
                DrawClub(root, part, loan.Team, away, top, back - away, T($"Loan until {loan.To:MMM yyyy}"), T("Loan"));
            }
            Widest(to - line);
            var isLast = stay.To >= career.LastDay;
            var dates = stay.From is not { } joined ? new[] { isLast ? T($"since {career.Since ?? start.Year}") : T($"until {stay.To:MMM yyyy}") }
                : stay.Team == "" && isLast ? new[] { T($"from {joined:MMM yyyy}") } : new[] { T($"{joined:MMM yyyy} – {stay.To:MMM yyyy}"), T($"from {joined:MMM yyyy}") };
            DrawClub(root, box, stay.Team, left, top, room, dates);

            void Widest(float until)
            {
                if (until - free > room) (left, room) = (free, until - free);
            }
        }

        foreach (var at in loans) Mark(at, 10f, theme.Ink, true);
        foreach (var at in moves) Mark(at, 12f, theme.Ink);
        Mark(At(career.LastDay), 12f, White);

        float At(DateTime day) => x + width * Mathf.Clamp01((float)((day - start).TotalDays / (end - start).TotalDays));
        Color ColorOf(string team, Color other) => team == career.Home?.Team ? theme.Wash : other;

        void Mark(float at, float size, Color color, bool isHollow = false)
        {
            at = Mathf.Clamp(at, x + 6f, x + width - 6f);
            Diamond(root, color, at, y + line / 2f, size);
            if (isHollow) Diamond(root, Ground, at, y + line / 2f, size - 4f);
        }
    }

    /// <summary>The logo, the name and the dates, as far as there is room. What is missing is in the tooltip.</summary>
    /// <param name="team">Empty for a time without a club.</param>
    /// <param name="dates">The first that fits is shown.</param>
    private static void DrawClub(Transform root, NativePart box, string team, float x, float y, float width, params string[] dates)
    {
        const float pad = 10f, logo = 28f, high = 36f;
        var known = team == "" ? null : DataTeams.Get(team);
        var full = team == "" ? T("Free agent") : known?.Name ?? "";
        var tip = $"{full}\n{dates[0]}".Trim();
        if (width < 34f) { box.Tooltip(tip); return; }
        var left = x + pad + (known == null ? 0f : logo + 7f);
        var room = x + width - 4f - left;
        var name = FirstThatFits(root, room, full, known?.Nick) ?? new[] { full, known?.Nick }.FirstOrDefault(FitsOnTwoLines);
        var date = FirstThatFits(root, width - pad - 4f, dates);
        if (name == null || date == null) box.Tooltip(tip);
        if (known != null) NativeUi.Logo(root, known, true).PlaceInMiddle(name == null ? x + Mathf.Min(pad, (width - logo) / 2f) : x + pad, y + 10f, logo, logo);
        if (name != null)
        {
            var part = Write(root, name, 17f, known == null ? Soft : LinkBlue, left, y + 6f, room, high);
            part.Place(left, y + 6f, Mathf.Min(WidthOf(part), room), high); // Only the letters are a link.
            if (name != full) part.Tooltip(full);
            if (known != null) AsLink(part, () => GamePages.OpenTeam(known));
        }
        if (date != null) Write(root, date, 14f, Soft, x + pad, y + 40f, width - pad - 4f, 18f);

        // With the smallest letters, and without breaking a word.
        bool FitsOnTwoLines(string? text)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Split(' ').Any(word => Measure(root, word, Least) > room)) return false;
            var part = Label(root, text, Least, White);
            var fits = HeightOf(part, room) <= high;
            part.Remove();
            return fits;
        }
    }

    /// <summary>The time at the user's club. Returns the height.</summary>
    private static float DrawHome(Transform root, CareerRecord career, CareerHome home, DataTeam team, MvpCard.Theme theme, float y)
    {
        const float height = 88f, logo = 64f, gap = 36f, x = Side + logo + 16f;
        Fill(root, theme.Wash, 0f, y, Wide, height);
        NativeUi.Logo(root, team, true).PlaceInMiddle(Side, y + (height - logo) / 2f, logo, logo);

        var numbers = new List<(string Value, string Label)>();
        Add(home.Titles, career.Titles.Count(), T("Trophies"));
        Add(home.Majors, career.Majors, T("Majors"));
        Add(home.MvpAwards, career.MvpAwards, T("MVP awards"));
        Add(home.Maps, career.Numbers?.Maps ?? 0, T("Maps"));
        if (home.Rating is { } rating) numbers.Add((Strong(Averages.Two(rating), 165), T("EMTV rating")));

        var right = Wide - Side;
        for (var i = numbers.Count - 1; i >= 0; i--)
        {
            var width = Mathf.Max(Measure(root, numbers[i].Value, 17f), Measure(root, numbers[i].Label, 14f));
            right -= width;
            Write(root, numbers[i].Value, 17f, Pale, right, y + 14f, width, 36f, TextAlignmentOptions.Midline);
            Write(root, numbers[i].Label, 14f, Pale, right, y + 51f, width, 20f, TextAlignmentOptions.Midline);
            if (i > 0) Fill(root, Color.Lerp(theme.Wash, White, 0.22f), right - gap / 2f, y + 18f, 1f, height - 36f);
            right -= gap;
        }

        var room = right - x;
        Write(root, home.Seasons is { } seasons ? T(seasons, $"1 season for {team.Name}", $"{seasons} seasons for {team.Name}") : team.Name, 20f, White, x, y + 19f, room, 26f, bold: true);
        var dates = home.Periods.Select(p => p.From is { } day ? T($"{day:d MMMM yyyy} – {p.To:d MMMM yyyy}") : p.To >= career.LastDay ? T($"since {career.Since ?? p.To.Year}") : T($"until {p.To:d MMMM yyyy}"));
        var brief = home.Periods.Select(p => p.From is { } day ? T($"{day:MMM yyyy} – {p.To:MMM yyyy}") : T($"until {p.To:MMM yyyy}"));
        Write(root, FirstThatFits(root, room, string.Join(", ", dates)) ?? string.Join(", ", brief), 15f, Soft, x, y + 46f, room, 20f);
        return height;

        void Add(int? own, int total, string label)
        {
            if (own is not { } count) return;
            var large = Strong(T($"{count:N0}"), 165);
            numbers.Add((T($"{large} of {total:N0}"), label));
        }
    }

    // Honours and numbers. Each returns its height.

    private static float DrawHonours(Transform root, CareerRecord career, float x, float y, float width)
    {
        const float head = 36f, picture = 32f, gap = 7f, least = 40f;
        var titles = career.Titles.ToList();
        var isOne = titles.Count == 1 && career.Cups.Count == 0;
        Write(root, isOne ? T("Title") : T("Honours"), 20f, White, x, y, width, 26f, bold: true);
        if (isOne) return head + DrawTitle(root, career, titles[0], x, y + head, width);

        var rows = new List<(Action<float> Draw, string Count, Color Ink, List<string> Names, int Lines)>();
        foreach (var won in career.Cups.GroupBy(c => c.Event))
        {
            rows.Add((top => CupLists.Logo(NativeUi.Box(root, Color.clear).Place(x, top + 4f, picture, picture).Rect, won.Key), CupTitles.CountOf(won.Key, won.Count()), White, Names(won.ToList()), 0));
        }
        foreach (var tier in titles.GroupBy(t => t.Tier))
        {
            var (kind, count) = (HallPlayer.KindOf(tier.Key), tier.Count());
            rows.Add((top => DrawTrophy(root, new Honour(kind, 0, 1, "", ""), x, top, picture, picture * 1.25f),
                kind switch { HonourKind.Major => T(count, "1 Major", $"{count} Majors"), HonourKind.Tier1 => T($"{count} tier 1"), _ => T($"{count} tier 2") },
                MvpCard.ThemeOf(tier.Key).Ink, tier.Select(NameOf).ToList(), kind == HonourKind.Major ? 0 : 3));
        }
        var awards = Awards(career);
        if (awards.Count > 0) rows.Add((top => DrawBadge(root, x, top + 4f, picture), T(awards.Count, "1 MVP award", $"{awards.Count} MVP awards"), White, awards, 3));
        var top20 = Top20(career).ToList();
        if (titles.Count < 2 && top20.Count > 0)
            rows.Add((top => DrawPlace(root, top20[0].Top20, x, top + 6f, picture, 28f), T(top20.Count, "1 top 20 place", $"{top20.Count} top 20 places"), White, top20.Select(PlaceOf).ToList(), 3));

        var at = y + head;
        var from = x + picture + 12f;
        var column = rows.Count == 0 ? 0f : Mathf.Min(width * 0.3f, rows.Max(r => Measure(root, r.Count, 18f, true)));
        foreach (var (draw, count, ink, names, lines) in rows)
        {
            var height = WriteNames(root, names, lines, from + column + 16f, at, x + width - from - column - 16f, least);
            Write(root, count, 18f, ink, from, at, column, height, bold: true);
            draw(at + (height - least) / 2f);
            at += height + gap;
        }
        if (career.Podiums.Count > 0) at += DrawPlaces(root, Podiums(career), x, at + 3f, width) + 3f;
        return at - y;
    }

    private static string PlaceOf(CareerSeason season) => $"#{season.Top20} {season.Year}";
    private static IEnumerable<(string, List<string>)> Podiums(CareerRecord career) => career.Podiums.Select(p => (p.Place == 2 ? T("2nd") : T("3rd"), new List<string> { NameOf(p) }));

    /// <summary>The only title, large, and what else there is beside it.</summary>
    private static float DrawTitle(Transform root, CareerRecord career, CareerWin won, float x, float y, float width)
    {
        const float trophy = 116f, tall = trophy * 1.25f;
        var (left, room) = (x + trophy + 24f, width - trophy - 24f);
        DrawTrophy(root, new Honour(HallPlayer.KindOf(won.Tier), won.Year, 1, won.Name, won.Logo), x + 4f, y + 2f, trophy, tall);

        var at = y + 2f;
        var name = Label(root, NameOf(won), 28f, White, true);
        var height = Shrink(name, room, 68f);
        name.Place(left, at, room, height);
        at += height + 2f;
        var tier = PlayerStatisticsTab.TierName(won.Tier);
        var club = won.Team is { } id ? DataTeams.Get(id)?.Name : null;
        var isBest = career.Seasons.Any(s => s.IsBest && s.Year == won.Year);
        var how = Label(root, club == null ? tier : isBest ? T($"{tier}, won with {club} in the best season") : T($"{tier}, won with {club}"), 16f, Pale);
        height = Shrink(how, room, 42f);
        how.Place(left, at, room, height);
        at += height + 10f;

        var rows = Podiums(career).ToList();
        if (career.MvpAwards > 0) rows.Add((T("MVP"), Awards(career)));
        if (Top20(career).Any()) rows.Add((T("Top 20"), Top20(career).Select(PlaceOf).ToList()));
        if (rows.Count > 0)
        {
            Fill(root, Rule, left, at, room, 1f);
            at += 10f + DrawPlaces(root, rows, left, at + 10f, room);
        }
        return Mathf.Max(at - y, tall + 4f);
    }

    private static float DrawPlaces(Transform root, IEnumerable<(string Head, List<string> Names)> places, float x, float y, float width)
    {
        var rows = places.ToList();
        var column = Mathf.Min(width * 0.3f, rows.Max(r => Measure(root, r.Head, 16f, true))) + 12f;
        var at = y;
        foreach (var (head, names) in rows)
        {
            var height = WriteNames(root, names, 2, x + column, at, width - column, 22f);
            Write(root, head, 16f, White, x, at, column - 12f, Mathf.Min(height, 22f), bold: true);
            at += height + 2f;
        }
        return at - y;
    }

    /// <param name="facts">What the top of the card has already.</param>
    /// <param name="isShort">Whether this is beside the steps.</param>
    private static float DrawTotals(Transform root, CareerRecord career, List<(string Kind, string Text, int Count)> facts, float x, float y, float width, bool isShort)
    {
        const float head = 34f, block = 66f, pad = 4f, row = 32f;
        var numbers = career.Numbers!;
        bool IsAbove(string kind) => facts.Any(f => f.Kind == kind);

        Write(root, !career.IsWhole && Played(career) < 3 ? T($"In numbers since {career.Since}") : T("The career in numbers"), 20f, White, x, y, width, 26f, bold: true);
        var at = y + head;
        Fill(root, Ground, x, at, width, block);
        foreach (var line in new[] { at, at + block - 1f }) Fill(root, Rule, x, line, width, 1f);
        // Not what the top has already.
        var hasKills = IsAbove("maps") && !IsAbove("kills");
        var third = !IsAbove("maps") ? (T($"{numbers.Maps:N0}"), T("Maps")) : hasKills || numbers.ClutchesWon == null ? (T($"{numbers.Kills:N0}"), T("Kills")) : (T($"{numbers.ClutchesWon:N0}"), T("Clutches won"));
        DrawNumbers(root, new[] { (Averages.Two(numbers.Rating), T("EMTV rating")), (Averages.Two(numbers.KillsToDeaths), T("K/D")), third }, White, x, at + 5f, width, 30f, 14f, Rule);
        at += block;

        var rows = new List<(string Label, string Value, string? Tip)>();
        if (numbers.MapsWon is { } won) Add(T("Maps won"), T($"{Bold(won)} of {numbers.Maps:N0}, {Averages.Percent((double)won / numbers.Maps)}"));
        if (!hasKills && !IsAbove("kills") && numbers.Kills > 0) Add(T("Kills"), Bold(numbers.Kills));
        if (isShort && numbers is { Headshots: { } heads, Kills: > 0 }) Add(T("Headshots"), T($"{Bold(heads)} of {numbers.Kills:N0} kills, {Averages.Percent((double)heads / numbers.Kills)}"));
        if (numbers.BestMap is { } best)
        {
            var (name, share, maps) = (Strong(best.Name), Averages.Percent((double)best.Won / best.Maps), T(best.Maps, "1 map", $"{best.Maps:N0} maps"));
            Add(T("Best map"), T($"{name} {share} won, {maps}"), T("Counts qualifiers too, unlike the other numbers here."));
        }
        if (career.BiggestTransfer is { Fee: { } fee } deal && fee >= LeastFee)
        {
            var (price, year, i) = (Strong(T($"${fee:N0}")), (deal.From ?? deal.To).Year, career.Clubs.IndexOf(deal));
            var seller = i > 0 && career.Clubs[i - 1].Team != "" ? DataTeams.Get(career.Clubs[i - 1].Team) : null;
            Add(T("Biggest transfer"), seller == null ? T($"{price}, {year}") : T($"{price} from {seller.Name}, {year}"));
        }
        foreach (var (label, value, tip) in rows)
        {
            if (label != rows[0].Label) Fill(root, Hex(0x232b36), x, at, width, 1f);
            var left = x + pad + Mathf.Min(WidthOf(Write(root, label, 15f, Soft, x + pad, at, width * 0.4f, row)), width * 0.4f) + 10f;
            var part = Write(root, value, 15f, Pale, left, at, x + width - pad - left, row, TextAlignmentOptions.MidlineRight);
            if (tip != null) part.Tooltip(tip);
            at += row;
        }
        return at - y;

        void Add(string label, string value, string? tip = null) => rows.Add((label, value, tip));
        static string Bold(int number) => Strong(T($"{number:N0}"));
    }
}
