using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;
using static Quality.ReportParts;

namespace Quality;

/// <summary>
/// The card in the game's email about the end of a tournament: how the user's club did at the top, then the champion, every place with prize
/// money as a step with its figures below, and the MVP. All sizes are for a card 1042 wide, as in <see cref="MvpCard"/>.
/// </summary>
internal static class TournamentEndCard
{
    /// <summary>The game lists six or eight. More have no room beside each other, so its own tables are shown then.</summary>
    private const int MostPlaces = 8;

    private static readonly Color Ours = Hex(0x1f2a38);

    /// <param name="Listed">The places as the game's own functions want them.</param>
    /// <param name="Tournament">Null once the game has forgotten it.</param>
    private sealed record Event(DataEmail Email, Il2CppSystem.Collections.Generic.List<TournamentFinalData> Listed, List<TournamentFinalData> Places, TournamentFinalSummary? Summary,
        DataTournament? Tournament, EmailsDatabase Texts, MvpCard.Theme Theme, float Scale)
    {
        internal int Pool => Places.Sum(p => p.Money);
        internal string OurId => Summary?.OurTeamId ?? "";
        internal TournamentFinalData? OurPlace => OurId == "" ? null : Places.Find(p => p.TeamId == OurId);
        internal TournamentFinalRecord? OurRecord => RecordOf(OurId);
        internal bool IsOurs => OurPlace != null || OurRecord != null;

        internal TournamentFinalRecord? RecordOf(string? team) => Summary == null || string.IsNullOrEmpty(team) ? null : Summary.RecordOf(team);

        /// <summary>From the fifth place on, clubs share one.</summary>
        internal (int From, int To) RangeOf(int place) => place <= 4 ? (place, place) : (5, Places.Count <= 6 ? 6 : 8);
    }

    internal static void Draw(Panel panel, ReportEmail report, TournamentFinalContent content)
    {
        var listed = content.Places();
        var (places, summary) = (listed.Snapshot(), content.Summary);
        if (places.Count is 0 or > MostPlaces || CreatorDataEmails.Emails is not { } texts) return;
        var id = summary?.TournamentId ?? report.Email.Author.AuthorId;
        var tournament = string.IsNullOrEmpty(id) ? null : DataTournaments.Get(id);
        var theme = MvpCard.ThemeOf(summary?.Tier ?? tournament?.Tier ?? TournamentType.T4);
        (report.Frame, report.HidesHeading) = (theme.Edge, true);
        DrawCard(panel, (root, scale) =>
        {
            var e = new Event(report.Email, listed, places, summary, tournament, texts, theme, scale);
            DrawTop(root, e);
            var y = Hero;
            y += DrawBand(root, e, y);
            y += DrawStandings(root, e, y);
            if (summary is { HasMvp: true }) y += DrawMvp(root, e, summary, y);
            return y;
        });
    }

    // Texts

    private static string Money(int amount) => EmailTournamentResultsView.Prize(amount);
    private static string RankOf(TournamentFinalData move) => $"#{move.RankBefore} → #{move.RankAfter}";
    private static string SeriesOf(TournamentFinalRecord record) => $"{record.Wins}–{record.Losses}";

    private static string NameOf((int From, int To) place) => place switch
    {
        (<= 0, _) => "",
        (1, 1) => T("1st"),
        (2, 2) => T("2nd"),
        (3, 3) => T("3rd"),
        (4, 4) => T("4th"),
        var (from, to) => from == to ? $"#{from}" : $"{from}–{to}",
    };

    private static Color InkOfPlace(int place) => place switch { 1 => Gold.Ink, 2 => Silver.Ink, 3 or 4 => Bronze.Ink, _ => Pale };

    /// <summary>The short name of a club in the email, also if the game has forgotten the club.</summary>
    private static string? KnownAs(Event e, string teamId) => EmailTournamentResultsView.TeamNick(teamId, e.RecordOf(teamId));

    /// <summary>The game's own mark and explanation, for a club that passed one in the ranking that finished above it.</summary>
    /// <param name="beside">As wide as its letters.</param>
    private static void AddInfo(Event e, TournamentFinalData entry, NativeText beside)
    {
        if (!HasInfo(e, entry)) return;
        var passed = EmailTournamentResultsView.PassedDespiteFinishingLower(entry, e.Listed);
        Action<Transform, EmailCardKit> fill = (card, kit) => EmailTournamentResultsView.ErsPassCard(card, kit, entry, passed, e.Summary, e.Places.Count, e.Texts);
        EmailErsPassInfo.Attach(Tmp(beside), new Vector2(15f, -beside.Rect.sizeDelta.y / 2f), fill);
    }

    private static bool HasInfo(Event e, TournamentFinalData entry) => EmailTournamentResultsView.PassedDespiteFinishingLower(entry, e.Listed) is { Count: > 0 };

    // The top

    private static void DrawTop(Transform root, Event e)
    {
        // Our own club, or the champion if we weren't there.
        var entry = e.IsOurs ? e.OurPlace : e.Places[0];
        var club = e.IsOurs ? e.OurId : entry!.TeamId;
        var record = e.RecordOf(club);
        var place = entry != null ? e.RangeOf(entry.Place) : (From: record!.PlaceFrom, To: record.PlaceTo);
        var stage = DrawHero(root, e.Theme, DataTeams.Get(club));
        DrawEvent(stage, e, Left, LeftWidth);

        var isPaid = entry != null;
        DrawAnswer(stage, e.IsOurs ? e.Texts.TournamentFinalOurRun : e.Texts.TournamentFinalChampion, NameOf(place), isPaid ? 92f : 72f, isPaid ? InkOfPlace(place.From) : Soft,
            e.Summary is { Teams: > 0 and var count } ? T(count, "of 1 team", $"of {count} teams") : "");
        WriteClub(stage, club, KnownAs(e, club), 44f, Left, 244f, LeftWidth, 54f, isTitle: true);

        DrawProof(stage, e, entry, record);
    }

    /// <summary>Which tournament it was, where and when.</summary>
    private static void DrawEvent(Transform stage, Event e, float x, float width)
    {
        const float logo = 58f;
        var (left, key) = (x + logo + 12f, e.Summary?.LogoKey ?? e.Tournament?.LogoKey ?? "");
        var picture = key != "" ? NativeUi.Picture(stage, Cell.TournamentLogo(key)) : NativeUi.Sender(stage, e.Email);
        picture.PlaceInMiddle(x, 14f, logo, logo);
        var tier = e.Summary?.Tier ?? e.Tournament?.Tier;
        if (tier is { } known) DrawTierTag(stage, e.Theme, known, x + logo + 4f, 56f);

        var room = x + width - left;
        var title = e.Summary?.Name is { Length: > 0 } given ? given : e.Tournament?.Name ?? e.Email.Author.Name ?? "";
        var name = Label(stage, title, 20f, e.Tournament != null ? LinkBlue : White, true);
        var tall = Shrink(name, room, 50f);
        name.Place(left, 12f, Mathf.Min(WidthOf(name), room), tall);
        if (e.Tournament is { } tournament) AsLink(name, () => GamePages.OpenTournament(tournament));
        Write(stage, tier is { } of ? $"{e.Texts.TournamentFinalEyebrow} · {PlayerStatisticsTab.TierName(of)}" : e.Texts.TournamentFinalEyebrow, 14f, Soft, left, 12f + tall, room, 18f);

        if (e.Summary is not { } summary) return;
        var y = Mathf.Max(80f, 32f + tall);
        Write(stage, VenueOf(summary, e.Texts), 15f, Pale, x, y, width, 19f);
        Write(stage, EmailTournamentResultsView.Dates(summary), 15f, Pale, x, y + 20f, width, 19f);
    }

    private static string VenueOf(TournamentFinalSummary summary, EmailsDatabase texts)
    {
        if (!summary.IsLan) return summary.Venue(texts, null);
        var country = string.IsNullOrEmpty(summary.Country) ? "" : Translations.Country(summary.Country);
        var place = string.Join(", ", new[] { summary.City, country }.Where(p => !string.IsNullOrEmpty(p)).Distinct());
        return place == "" ? T("LAN") : $"{T("LAN")} · {place}";
    }

    /// <summary>The right side: prize money, the trophy, wins and losses, the world rank and the points.</summary>
    /// <param name="entry">Null outside the places with prize money.</param>
    private static void DrawProof(Transform stage, Event e, TournamentFinalData? entry, TournamentFinalRecord? record)
    {
        const float x = Right, width = RightWidth, points = 54f, trophy = 108f, gap = 12f;
        var won = entry?.Place == 1 ? e.Theme.Trophy : null;
        var move = entry ?? (record == null ? null : EmailTournamentResultsView.ErsMoveOf(record));
        var numbers = new List<(string, string)>();
        var ink = White;
        if (record is { Games: > 0 })
        {
            numbers.Add((SeriesOf(record), T("Wins–losses")));
            ink = InkOf(record.Wins, record.Losses);
        }
        if (move != null && EmailTournamentResultsView.Ranked(move)) numbers.Add((RankOf(move), T("World rank")));

        var lead = won != null ? 135f : entry is { Money: > 0 } ? 92f : 44f;
        var tall = lead + (numbers.Count > 0 ? gap + NumberBar : 0f) + (move != null ? gap + points : 0f);
        var y = (Hero - Edge - tall) / 2f;
        if (won is { } kind)
            DrawTrophy(stage, new Honour(kind, 0, 1, e.Summary?.Name ?? "", e.Summary?.LogoKey ?? ""), x + width - trophy, y, trophy, lead);
        if (entry is { Money: > 0 })
        {
            var room = width - (won != null ? trophy + 14f : 0f);
            var top = y + (lead - 92f) / 2f;
            Write(stage, Money(entry.Money), 64f, White, x, top, room, 68f, bold: true, spacing: -4f);
            Write(stage, e.Texts.TournamentFinalPrize, 18f, Hex(0xe2e6ed), x + 2f, top + 68f, room - 2f, 22f);
        }
        else Write(stage, T("No prize money"), 30f, Soft, x, y, width - (won != null ? trophy + 14f : 0f), lead, bold: true);
        y += lead + gap;

        if (numbers.Count > 0)
        {
            DrawNumberBar(stage, numbers, ink, x, y, width);
            y += NumberBar + gap;
        }
        if (move == null) return;
        Fill(stage, Hex(0x090d15, 0.74f), x, y, width, points);
        Fill(stage, e.Theme.Edge, x, y, 3f, points);
        var value = Write(stage, MvpCard.Signed(move.ERS), 30f, InkOf(move.ERS, 0), x + 14f, y, 130f, points, bold: true);
        var from = x + 14f + WidthOf(value) + 10f;
        var words = Write(stage, T("ERS points"), 17f, White, from, y, x + width - 40f - from, points);
        words.Place(from, y, Mathf.Min(WidthOf(words), x + width - 40f - from), points);
        if (entry != null) AddInfo(e, entry, words);
    }

    // The champion

    /// <summary>The champion, or who lost the final if the champion is at the top already. Returns the height.</summary>
    private static float DrawBand(Transform root, Event e, float y)
    {
        const float logo = 64f, x = Margin + logo + 16f;
        var isFirst = e.IsOurs && e.OurPlace?.Place != 1;
        var entry = isFirst ? e.Places[0] : e.Places.Find(p => p.Place == 2);
        if (entry == null) return 0f;
        Fill(root, e.Theme.Wash, 0f, y, Wide, Band);
        if (DataTeams.Get(entry.TeamId) is { } team) NativeUi.Logo(root, team, true).PlaceInMiddle(Margin, y + (Band - logo) / 2f, logo, logo);

        var numbers = new List<(string Value, string Label, Color Ink)>();
        if (e.RecordOf(entry.TeamId) is { Games: > 0 } record) numbers.Add((SeriesOf(record), T("Wins–losses"), InkOf(record.Wins, record.Losses)));
        if (entry.Money > 0) numbers.Add((Money(entry.Money), e.Texts.TournamentFinalPrize, White));
        if (e.Pool > 0) numbers.Add((Money(e.Pool), e.Texts.TournamentFinalPrizePool, e.Theme.Ink));
        var right = DrawFigures(root, numbers, e.Theme.Wash, Wide - Margin, y + 14f);
        Write(root, isFirst ? e.Texts.TournamentFinalChampion : T("Runner-up"), 16f, isFirst ? Gold.Ink : Silver.Ink, x, y + 14f, right - x, 22f, bold: true);
        WriteClub(root, entry.TeamId, KnownAs(e, entry.TeamId), 26f, x, y + 37f, right - x, 34f);
        return Band;
    }

    // The places

    /// <summary>Every place with prize money as a step, and the figures of each club below its own. Returns the height.</summary>
    private static float DrawStandings(Transform root, Event e, float y)
    {
        const float above = 14f, head = 30f, labels = 136f, crest = 46f, name = 24f, standing = crest + name + 8f, below = 16f;
        var ground = Fill(root, Ground, 0f, y, Wide, 0f);
        var (from, count) = (Margin + labels, e.Places.Count);
        var column = Mathf.Min((Wide - Margin - from) / count, 176f);
        var end = from + column * count;
        var area = Rise(e.Places[0].Place) + standing + 6f;
        var bottom = y + above + head + area;

        var title = Write(root, e.Texts.TournamentFinalStandings, 20f, White, Margin, y + above, 420f, 25f, bold: true);
        var after = Margin + WidthOf(title) + 16f;
        if (e.Pool > 0) Write(root, T(count, "1 place with prize money", $"{count} places with prize money"), 15f, Soft, after, y + above, Mathf.Max(200f, Wide - Margin - after), 25f);

        // Behind everything else in our column. It gets its height at the end.
        var our = e.OurPlace is { } mine ? e.Places.FindIndex(p => p.TeamId == mine.TeamId) : -1;
        var top = our < 0 ? 0f : bottom - Rise(e.Places[our].Place) - standing - 4f;
        var light = our < 0 ? null : Fill(root, Ours, from + column * our, top, column, 0f);

        for (var i = 0; i < count;)
        {
            var place = e.RangeOf(e.Places[i].Place);
            var share = 1;
            while (i + share < count && e.RangeOf(e.Places[i + share].Place) == place) share++;
            DrawStep(place, e.Places.GetRange(i, share), from + column * i, column * share);
            i += share;
        }
        Fill(root, e.Theme.Edge, Margin, bottom, Wide - 2f * Margin, 2f);

        var rows = new Rows(root, labels, end, bottom + 6f);
        if (e.Pool > 0)
            rows.Add(e.Texts.TournamentFinalPrizeShare, (row, height) =>
            {
                for (var i = 0; i < count;)
                {
                    var (group, share) = (GroupOf(e.Places[i].Place), 1);
                    while (i + share < count && GroupOf(e.Places[i + share].Place) == group) share++;
                    var money = e.Places.Skip(i).Take(share).Sum(p => p.Money);
                    var percent = Averages.Percent((double)money / e.Pool);
                    if (money > 0) Write(root, share > 1 ? $"{percent} · {Money(money)}" : percent, 16f, InkOfPlace(e.Places[i].Place), from + column * i + 3f, row, column * share - 6f, height, TextAlignmentOptions.Midline, bold: true);
                    i += share;
                }
            });
        var records = e.Places.Select(p => e.RecordOf(p.TeamId)).ToList();
        if (records.Any(r => r is { Games: > 0 })) DrawCells(T("Wins–losses"), i => records[i] is { Games: > 0 } r ? (SeriesOf(r), InkOf(r.Wins, r.Losses)) : null);
        if (records.Any(r => r is { HasKda: true })) DrawCells(e.Texts.TournamentFinalAvgKda, i => records[i] is { HasKda: true } r ? (Averages.Two(r.Kda), White) : null);
        if (e.Places.Any(p => p.ERS != 0)) DrawCells(T("ERS points"), i => (MvpCard.Signed(e.Places[i].ERS), InkOf(e.Places[i].ERS, 0)), true);
        if (e.Places.Any(p => EmailTournamentResultsView.Ranked(p))) DrawCells(T("World rank"), i => EmailTournamentResultsView.Ranked(e.Places[i]) ? (RankOf(e.Places[i]), White) : null);

        light?.Place(from + column * our, top, column, rows.Y - top);
        ground.Place(0f, y, Wide, rows.Y + below - y);
        return rows.Y + below - y;

        static float Rise(int place) => place switch { 1 => 146f, 2 => 122f, 3 => 102f, 4 => 86f, _ => 70f };
        static int GroupOf(int place) => place switch { 1 => 1, 2 => 2, 3 or 4 => 3, _ => 5 };

        void DrawStep((int From, int To) place, List<TournamentFinalData> clubs, float x, float width)
        {
            var (height, left, wide) = (Rise(place.From), x + 3f, width - 6f);
            var edge = bottom - height;
            // The steps of the career card. Bronze is the grey one in its colour.
            var (art, tint, line) = place.From switch
            {
                1 => ("career-step-tier1.jpg", Color.white, Gold.Ink),
                2 => ("career-step-tier2.jpg", Color.white, Silver.Ink),
                3 => ("career-step-tier2.jpg", Bronze.Ink, Bronze.Ink),
                4 => ("career-step-tier2.jpg", Bronze.Edge, Bronze.Edge),
                _ => ("career-step.jpg", Color.white, Steel),
            };
            DrawArt(Fill(root, Color.clear, left, edge, wide, height).Rect, art, wide, height).color = tint;
            Fill(root, line, left, edge, wide, 3f);
            Write(root, NameOf(place), 30f, InkOfPlace(place.From), left, edge + 9f, wide, 34f, TextAlignmentOptions.Midline, bold: true, spacing: -2f);
            var money = clubs[0].Money;
            if (clubs.All(c => c.Money == money))
            {
                var amount = Money(money);
                if (money > 0) Write(root, clubs.Count > 1 ? T($"{amount} each") : amount, 16f, White, left + 2f, edge + 43f, wide - 4f, 20f, TextAlignmentOptions.Midline, bold: true);
            }
            else for (var i = 0; i < clubs.Count; i++) Write(root, Money(clubs[i].Money), 16f, White, x + column * i + 5f, edge + 43f, column - 10f, 20f, TextAlignmentOptions.Midline, bold: true);

            for (var i = 0; i < clubs.Count; i++) DrawClub(clubs[i].TeamId, x + column * i, edge);
        }

        void DrawClub(string id, float x, float edge)
        {
            const float flag = 24f, near = 7f;
            var team = DataTeams.Get(id);
            var country = e.RecordOf(id)?.Country is { Length: > 0 } then ? then : team?.Country ?? "";
            var (left, high) = (x + (column - crest - (country != "" ? flag + near : 0f)) / 2f, edge - standing);
            if (team != null) NativeUi.Logo(root, team, true).PlaceInMiddle(left, high, crest, crest);
            if (country != "") NativeUi.Flag(root, country).PlaceInMiddle(left + crest + near, high + (crest - flag) / 2f, flag, flag);
            WriteClub(root, id, KnownAs(e, id), 16f, x + 4f, high + crest + 3f, column - 8f, name, centred: true);
        }

        void DrawCells(string label, Func<int, (string Text, Color Ink)?> cell, bool withInfo = false) => rows.Add(label, (row, height) =>
        {
            for (var i = 0; i < count; i++)
            {
                var (text, ink) = cell(i) ?? ("–", Steel);
                var part = Write(root, text, 16f, ink, from + column * i + 3f, row, column - 6f, height, TextAlignmentOptions.Midline, bold: true);
                if (!withInfo || !HasInfo(e, e.Places[i])) continue;
                var wide = WidthOf(part);
                part.Place(from + column * i + (column - wide) / 2f, row, wide, height);
                AddInfo(e, e.Places[i], part);
            }
        });
    }

    // The MVP

    /// <summary>Returns the height.</summary>
    private static float DrawMvp(Transform root, Event e, TournamentFinalSummary summary, float y)
    {
        const float numbers = 360f, right = Wide - Margin - numbers;
        var player = string.IsNullOrEmpty(summary.MvpPlayerId) ? null : DataPlayers.Get(summary.MvpPlayerId);
        DrawPlayer(root, e.Theme, e.Scale, y, e.Texts.TournamentFinalMvp, player, summary.MvpNick, summary.MvpTeamId, () =>
        {
            DrawNumbers(root, new[] { (Averages.Two(summary.MvpKD), T("K/D")), ($"{summary.MvpKills}–{summary.MvpDeaths}", T("Kills–deaths")), ($"{summary.MvpMaps}", T("Maps")) },
                e.Theme.Mark, right, y + 40f, numbers, 38f, 15f, Color.Lerp(e.Theme.Wash, White, 0.22f));
            return right;
        });
        return Strip;
    }
}
