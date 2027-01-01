using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using static Quality.CardParts;

namespace Quality;

/// <summary>One place in the list that is open in the Hall of fame: the whole career, or one year's top 20.</summary>
/// <param name="Player">Null if the game doesn't know them any more.</param>
/// <param name="Honours">From the whole career, also in the top 20 of a year.</param>
internal sealed record HallEntry(int Place, string Id, DataPlayer? Player, IReadOnlyList<Honour> Honours)
{
    /// <summary>The year of the top 20, or null in the list of the whole career.</summary>
    internal int? Year { get; init; }
    internal double Points { get; init; }
    /// <summary>That year, or the best one of the career.</summary>
    internal PlayerSeason? Season { get; init; }
    /// <summary>The place a year earlier, or a word if there was none. Null if there was no top 20 then.</summary>
    internal (int? Place, string Word)? Before { get; init; }
    /// <summary>In a year the last one they played for then.</summary>
    internal DataTeam? Team { get; init; }

    internal string Nick => Player?.Nick ?? "";
    internal string Name => $"{Player?.Name} {Player?.Surname}".Trim();
    internal string TeamName => Team?.Name ?? (Player == null || Year != null ? "" : Player.Retired ? T("retired") : T("free agent"));
    internal IEnumerable<Honour> Won => Honours.Where(h => Year == null || h.Year == Year);
    internal int Count(HonourKind kind) => Won.Count(h => h.Kind == kind);
    /// <summary>International titles, only in the list of the whole career.</summary>
    internal IReadOnlyList<CupWin> Cups => Year == null ? CupTitles.Of(Id) : Array.Empty<CupWin>();
    /// <summary>Those of international events too. They give no points.</summary>
    internal int MvpAwards => Count(HonourKind.Mvp) + Cups.Count(c => c.Mvp);
}

/// <summary>The right part of the Hall of fame: everything about the player who is chosen. All sizes are for a part 540 wide.</summary>
internal static class HallPlayer
{
    internal const float Wide = 540f;
    private const float Pad = 14f;

    internal static readonly Color Muted = Hex(0x8b919c), Words = Hex(0xc3c7ce);
    internal const string MutedTag = "<color=#8b919c>";

    internal static void Draw(Transform into, HallEntry entry, PlayerCareer career)
    {
        DrawWho(into, entry);
        DrawTrophies(into, entry, career);
        DrawResults(into, entry);
        DrawSeason(into, entry);
    }

    private static void DrawWho(Transform into, HallEntry entry)
    {
        const float x = 201f, wide = Wide - x;
        var player = entry.Player;
        if (ThemeOf(entry.Place) is { } theme) DrawPortrait(into, theme, player, 4f, 30f, 170f, 188f, 0.5f, 85f, 183f);
        else
        {
            Fill(into, Hex(0x0d1117, 0.65f), 4f, 48f, 170f, 170f);
            if (player != null) DrawPhoto(into, player, 89f, 218f, 183f, 1f, open: false);
        }

        var place = OneLine(into, $"#{entry.Place}", 19f, Muted, x, 47f, 60f, 34f);
        var room = wide - WidthOf(place) - 10f;
        if (entry.Nick != "")
        {
            var nick = OneLine(into, entry.Nick, 23f, White, x, 47f, room, 34f, bold: true);
            place.Place(x + Mathf.Min(room, WidthOf(nick)) + 10f, 47f);
        }
        DrawTeam(into, entry, 18f, x, 83f, wide);
        if (player == null) return;

        var left = x;
        if (!string.IsNullOrEmpty(player.Country))
        {
            NativeUi.Flag(into, player.Country).PlaceInMiddle(x, 120f, 26f, 16f);
            left += 34f;
        }
        var age = player.BirthDate.Year <= 1 ? (int?)null : entry.Year is { } year ? year - player.BirthDate.Year : player.Age;
        OneLine(into, age == null ? entry.Name : entry.Name == "" ? T($"Age {age}") : T($"{entry.Name}, age {age}"), 15f, Words, left, 116f, Wide - left, 24f);
        if (entry.Year == null)
        {
            var points = (long)Math.Round(entry.Points, MidpointRounding.AwayFromZero);
            OneLine(into, T(points, "1 point", $"{points} points"), 15f, Words, x, 138f, wide, 24f);
        }
        else DrawBefore(into, entry, x, 138f, wide);

        var more = NativeUi.Button(into, T("More info"), () => GamePages.OpenPlayer(player), ButtonColor.Cyan).Place(200f, 184f, null, 32f);
        more.Rect.GetComponentInChildren<TMP_Text>(true).fontSize = 16f;
    }

    internal static void DrawTeam(Transform into, HallEntry entry, float size, float x, float y, float width)
    {
        const float height = 30f, logo = 26f, near = 8f;
        if (entry.TeamName == "") return;
        if (entry.Team is { } team)
        {
            NativeUi.Logo(into, team).PlaceInMiddle(x, y + (height - logo) / 2f, logo, logo);
            (x, width) = (x + logo + near, width - logo - near);
        }
        OneLine(into, entry.TeamName, size, Words, x, y, width, height);
    }

    private static void DrawBefore(Transform into, HallEntry entry, float x, float y, float width)
    {
        const float height = 24f;
        if (entry.Before is not { } before) return;
        if (before.Place is not { } old) { OneLine(into, before.Word, 15f, Words, x, y, width, height); return; }
        var by = old - entry.Place;
        if (by != 0)
        {
            var tone = by > 0 ? Tone.Good : Tone.Bad;
            NativeUi.Arrow(into, by > 0, tone).Place(x, y + 8f);
            var number = NativeUi.Text(into, $"{Math.Abs(by)}", 15f, tone);
            Tmp(number).alignment = TextAlignmentOptions.MidlineLeft;
            number.Place(x + 15f, y, WidthOf(number), height);
            var used = 15f + WidthOf(number) + 9f;
            (x, width) = (x + used, width - used);
        }
        OneLine(into, T($"#{old} in {entry.Year - 1}"), 15f, Words, x, y, width, height);
    }

    private static int CupRows(IReadOnlyList<CupWin> cups) => (cups.Select(c => c.Event).Distinct().Count() + 1) / 2;

    /// <summary>How often they won what, and every place in a top 20. A click opens the accolades.</summary>
    private static void DrawTrophies(Transform into, HallEntry entry, PlayerCareer career)
    {
        const float usual = 140f, line = 101f, more = 36f;
        var cups = entry.Cups;
        var height = usual + more * CupRows(cups);
        var panel = NativeUi.Panel(into).Place(0f, 230f, Wide, height);
        panel.Rect.name = "HallTrophies";
        if (entry.Player is { } player)
        {
            var light = Fill(panel.Rect, Color.white, 0f, 0f, Wide, height);
            LightUp(panel.Clickable(() => career.OpenAccolades(player)).Tooltip(T("Accolades")), light);
        }

        var kinds = new[]
        {
            (Kind: HonourKind.Top20, Name: T("Top 20"), Color: Words), (HonourKind.Mvp, T("MVP"), Words), (HonourKind.Major, T("Majors"), MvpCard.ThemeOf(TournamentType.Major).Ink),
            (HonourKind.Tier1, T("Tier 1"), MvpCard.ThemeOf(TournamentType.T1).Ink), (HonourKind.Tier2, T("Tier 2"), MvpCard.ThemeOf(TournamentType.T2).Ink),
        }.Skip(entry.Year == null ? 0 : 1).ToList();
        var each = (Wide - 10f) / kinds.Count;
        for (var i = 0; i < kinds.Count; i++)
        {
            var (kind, name, color) = kinds[i];
            var (count, centre) = (kind == HonourKind.Mvp ? entry.MvpAwards : entry.Count(kind), 5f + (i + 0.5f) * each);
            NativePart picture;
            if (kind is HonourKind.Top20 or HonourKind.Mvp)
            {
                var best = entry.Won.Where(h => h.Kind == kind).OrderBy(h => h.Place).FirstOrDefault() ?? new Honour(kind, 0, 0, "", ""); // Place 0 is the plain medal without a number.
                picture = NativeUi.Picture(panel.Rect, Cell.Honour(best));
                picture.PlaceInMiddle(centre - 36f, 12f, 44f, 46f);
            }
            else picture = DrawTrophy(panel.Rect, new Honour(kind, 0, 1, "", ""), centre - 34f, 10f, 40f, 50f);
            if (count == 0) picture.Rect.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.35f);
            OneLine(panel.Rect, $"{count}", 23f, count == 0 ? Muted : White, centre + 14f, 18f, each / 2f - 14f, 34f, bold: true);
            OneLine(panel.Rect, name, 14f, color, centre - each / 2f + 3f, 66f, each - 6f, 24f, TextAlignmentOptions.Midline);
        }

        const int most = 4;
        Fill(panel.Rect, Line, Pad, line, Wide - 2f * Pad, 1f);
        OneLine(panel.Rect, T("Top 20 places"), 16f, Words, Pad, line, 150f, usual - line);
        var places = entry.Honours.Where(h => h.Kind == HonourKind.Top20).OrderByDescending(h => h.Year).ToList();
        var texts = places.Take(most).Reverse().Select(h => $"<b><color=#fafbfd>#{h.Place}</color></b> {h.Year}");
        if (places.Count > most) texts = texts.Append(T($"and {places.Count - most} more"));
        OneLine(panel.Rect, places.Count == 0 ? "-" : string.Join("   ", texts), 15f, Muted, 170f, line, Wide - Pad - 170f, usual - line, TextAlignmentOptions.MidlineRight);
        if (cups.Count == 0) return;

        OneLine(panel.Rect, T("International"), 16f, Words, Pad, usual, 130f, more);
        // From the right, with each logo before its words.
        var right = Wide - Pad;
        var y = usual;
        var index = 0;
        foreach (var won in cups.GroupBy(c => c.Event).Reverse())
        {
            if (index++ == 2) (right, y) = (Wide - Pad, usual + more);
            var text = CupTitles.CountOf(won.Key, won.Count()).Replace($"{won.Count()}", $"<b><color=#fafbfd>{won.Count()}</color></b>");
            var words = OneLine(panel.Rect, text, 15f, Muted, 0f, y, 125f, more);
            var wide = Mathf.Min(WidthOf(words), 125f);
            right -= wide;
            words.Place(right, y, wide, more);
            var size = won.Key == CupEvent.Masters ? 24f : 42f;
            right -= size + 7f;
            CupLists.Logo(Fill(panel.Rect, Color.clear, right, y + (more - 24f) / 2f, size, 24f).Rect, won.Key);
            right -= 20f;
        }
    }

    /// <param name="Place">0 for an award in a tournament where the place isn't known.</param>
    /// <param name="OnlyMvp">An award in a tournament that has no row of its own.</param>
    internal sealed record Result(string Tournament, string Logo, TournamentType Tier, int Place, HonourKind? Trophy, bool Mvp, string Last, int Year, bool OnlyMvp = false)
    {
        /// <summary>Set for an international title, which has the event's logo in place of a trophy.</summary>
        internal CupWin? Cup { get; init; }
    }

    /// <summary>In a career every title and MVP award, and in a year where the team finished.</summary>
    internal static List<Result> ResultsOf(HallEntry entry)
    {
        var mvps = entry.Won.Where(h => h.Kind == HonourKind.Mvp).ToList();
        var results = new List<Result>();
        if (entry.Year is { } year)
            foreach (var placing in Honours.Placings(entry.Id, year))
                Add(placing.Tournament, placing.LogoKey, placing.Tier, placing.Place, year, placing.Place switch { 1 => T("1st"), 2 => T("2nd"), _ => T("3rd-4th") });
        else
            foreach (var title in entry.Honours.Where(h => h.Kind is HonourKind.Major or HonourKind.Tier1 or HonourKind.Tier2))
                Add(title.Tournament, title.LogoKey, title.Tier ?? TournamentType.T2, 1, title.Year, $"{title.Year}");
        results.AddRange(mvps.Select(m => new Result(m.Tournament, m.LogoKey, m.Tier ?? TournamentType.T4, m.Place, null, true, entry.Year == null ? $"{m.Year}" : "", m.Year, OnlyMvp: true)));
        return entry.Year == null ? results.OrderBy(r => Order(r.Tier)).ThenByDescending(r => r.Year).ToList() : results;

        void Add(string tournament, string logo, TournamentType tier, int place, int when, string last)
        {
            var award = mvps.FindIndex(m => m.Tournament == tournament && m.Year == when && m.Tier == tier);
            if (award >= 0) mvps.RemoveAt(award);
            results.Add(new(tournament, logo, tier, place, place == 1 ? KindOf(tier) : null, award >= 0, last, when));
        }
    }

    internal static HonourKind KindOf(TournamentType tier) => tier switch { TournamentType.Major => HonourKind.Major, TournamentType.T1 => HonourKind.Tier1, _ => HonourKind.Tier2 };
    internal static int Order(TournamentType tier) => tier switch { TournamentType.Major => 0, TournamentType.T1 => 1, TournamentType.T2 => 2, _ => 3 };

    private static void DrawResults(Transform into, HallEntry entry)
    {
        const float head = 34f, row = 40f, medal = 408f, last = 491f;
        var cups = entry.Cups;
        var down = CupRows(cups) * 36f; // The trophies above are that much higher.
        var height = 234f - down;
        NativeUi.Heading(into, entry.Year is { } year ? T($"Results in {year}") : T("Honours")).Place(0f, 370f + down);
        var panel = NativeUi.Panel(into).Place(0f, 408f + down, Wide, height);
        panel.Rect.name = "HallResults";
        Fill(panel.Rect, Hex(0x2b2e36), 0f, 0f, Wide, head);
        OneLine(panel.Rect, T("Tournament").ToUpperInvariant(), 14f, Words, Pad, 0f, 320f, head);
        OneLine(panel.Rect, T("MVP").ToUpperInvariant(), 14f, Words, medal - 40f, 0f, 80f, head, TextAlignmentOptions.Midline);
        OneLine(panel.Rect, (entry.Year == null ? T("Year") : T("Place")).ToUpperInvariant(), 14f, Words, last - 42f, 0f, 84f, head, TextAlignmentOptions.Midline);

        var results = cups.Select(c => new Result(c.WithCountry, "", TournamentType.Major, 1, null, c.Mvp, $"{c.Year}", c.Year) { Cup = c })
            .Concat(ResultsOf(entry)).ToList();
        if (results.Count == 0)
        {
            Write(panel.Rect, entry.Year == null ? T("No titles yet.") : Seasons.IsReading ? T("Still reading this year.") : T("No place in the first four."), 15f, Muted, Pad, head + 8f, Wide - 2f * Pad, 24f);
            return;
        }

        var room = height - head;
        const float width = Wide - 3f;
        var scroll = ScrollWithHandle(panel.Rect, width, room, results.Count * row).Place(0f, head);
        var rowWidth = results.Count * row > room ? width : scroll.Content.sizeDelta.x;
        var badge = Cell.Honour(new Honour(HonourKind.Mvp, 0, 1, "", ""));
        var drawn = 0;
        // A long career has dozens, and a player should be there at once.
        DrawTo(room);
        if (drawn < results.Count)
            scroll.Rect.GetComponentInChildren<ScrollRect>(true).onValueChanged.AddListener((UnityAction<Vector2>)(Action<Vector2>)(_ => DrawTo(scroll.Content.anchoredPosition.y + room)));

        void DrawTo(float bottom)
        {
            for (; drawn < results.Count && drawn * row < bottom + row; drawn++)
            {
                var (result, top) = (results[drawn], drawn * row);
                var line = Fill(scroll.Content, drawn % 2 == 0 ? Color.clear : Hex(0x0c0f16, 0.19f), 0f, top, rowWidth, row);
                line.Rect.name = "HallResult";
                if (result.Cup is { } cup) CupLists.Logo(Fill(line.Rect, Color.clear, 7f, 7f, 30f, 26f).Rect, cup.Event);
                else if (result.Trophy is { } trophy) DrawTrophy(line.Rect, new Honour(trophy, 0, 1, "", ""), Pad, 9f, 18f, 22f);
                else if (result.OnlyMvp) Badge(line.Rect, Pad - 2f, 22f);
                OneLine(line.Rect, result.Tournament, 16f, White, 43f, 0f, medal - 20f - 43f, row, bold: true);
                if (result.Mvp && !result.OnlyMvp) Badge(line.Rect, medal - 13f, 26f);
                OneLine(line.Rect, result.Last, 16f, Words, last - 42f, 0f, 70f, row, TextAlignmentOptions.Midline);
            }
        }

        void Badge(Transform line, float x, float side) => NativeUi.Picture(line, badge).PlaceInMiddle(x, (row - side) / 2f, side, side);
    }

    private static void DrawSeason(Transform into, HallEntry entry)
    {
        const float top = 642f, height = 250f;
        var season = entry.Season is { All.Rounds: > 0 } known ? known : null;
        var title = entry.Year is { } year ? T($"Season {year}") : season == null ? T("Best season") : T($"Best season: {season.Year}");
        if (season != null) title += $"  <size=80%>{MutedTag}{T(season.All.Maps, "1 map", $"{season.All.Maps} maps")}</color></size>";
        NativeUi.Heading(into, title).Place(0f, top);
        var panel = NativeUi.Panel(into).Place(0f, top + 38f, Wide, height);
        panel.Rect.name = "HallSeason";
        if (season == null)
        {
            Write(panel.Rect, entry.Year == null ? T($"No season with {HallOfFame.FullSeason} maps yet.") : Seasons.IsReading ? T("Still reading this year.") : T("No numbers for this year."),
                15f, Muted, Pad, 8f, Wide - 2f * Pad, 24f);
            return;
        }

        const float about = 150f;
        var averages = Averages.ForYear(season.Year);
        var caption = OneLine(into, T($"{season.Year} average"), 14f, Muted, Wide - about, top, about, 38f, TextAlignmentOptions.MidlineRight).Tooltip(averages.Ends);
        // The same mark as on the bars.
        Fill(into, White, Wide - Mathf.Min(WidthOf(caption), about) - 9f, top + 13f, 2f, 12f);
        Panel.DrawIn(Fill(panel.Rect, Color.clear, Pad, 8f, Wide - 2f * Pad, height - 16f).Rect, p => p.StatLines(averages.Bars(season.All)));
    }
}
