using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;
using static Quality.ReportParts;

namespace Quality;

/// <summary>
/// The card in the analyst's report before a match: how often the opponent wins and what they pick and ban at the top, then their maps as
/// steps with both sides below. Every number is about the opponent, so a high one is red, as in the game's own view.
/// </summary>
internal static class PreMatchCard
{
    private static readonly Color Defence = Hex(0x7db4f0), Attack = Hex(0xe6b35c);
    private const int MostNoted = 500; // The game keeps no more emails than this.

    /// <param name="Opponent">Null once the game has forgotten the club.</param>
    /// <param name="Maps">Those the analyst knows, best first, and then the rest of the pool.</param>
    private sealed record Report(MapStatsReportData Data, EmailsDatabase Texts, DataTeam? Opponent, IReadOnlyList<MapStep> Maps, IReadOnlyDictionary<MapType, MapOverviewStats> Stats,
        MapType? Pick, MapType? Ban, MapType? Strongest, MapType? Weakest)
    {
        internal int Studied => Stats.Count;
        internal int Hidden => Math.Max(0, Data.HiddenMaps);
        internal int Played => Maps.Sum(m => m.Played);
        internal int Rounds => Stats.Values.Sum(s => s.RoundsPlayed);
    }

    internal static void Draw(Panel panel, ReportEmail email, MapStatsReportContent content)
    {
        if (content.Data is not { StatsByMap: { } byMap } data || CreatorDataEmails.Emails is not { } texts) return;
        var stats = new Dictionary<MapType, MapOverviewStats>();
        foreach (var entry in byMap)
            if (entry.Value != null) stats[entry.Key] = entry.Value;
        if (stats.Count == 0) return;
        (email.Frame, email.IsBelowLetter) = (Neutral.Edge, true); // "Below is their win rate".
        var report = Read(email.Email, data, texts, stats);
        DrawCard(panel, (root, _) =>
        {
            DrawTop(root, report);
            var y = Hero;
            y += DrawBand(root, report, y);
            return y + DrawPool(root, report, y);
        });
    }

    /// <summary>
    /// Notes the map pool of each scouting report as it is sent. The report only counts the maps the analyst doesn't know, and the game keeps no
    /// pool or date with it that would tell later which they were.
    /// </summary>
    internal static void Watch()
    {
        try { new Harmony(Plugin.Id + ".scouting-pool").Patch(AccessTools.Method(typeof(DataEmails), nameof(DataEmails.Add)), postfix: new HarmonyMethod(typeof(PreMatchCard), nameof(Sent))); }
        catch (Exception e) { Plugin.Logger.LogError($"The map pool of scouting reports can't be noted, probably after a game update: {e}"); }
    }

    private static void Sent(DataEmail email)
    {
        try
        {
            if (!GameEvents.IsCareerOpen || email?.Content?.TryCast<MapStatsReportContent>()?.Data is not { StatsByMap: { } byMap } data || data.HiddenMaps <= 0) return;
            var known = new List<MapType>();
            foreach (var entry in byMap)
                if (entry.Value != null) known.Add(entry.Key);
            var (key, pool, noted) = (Key(email, data, known), MapPractice.Pool.Select(m => $"{m}").ToList(), Notes.Kept.Value.ScoutedPools);
            if (noted.Find(n => n.Email == key) is { } same)
            {
                // Two reports that look alike, from two pools: neither can be told apart, so neither gets names.
                if (!same.Pool.SequenceEqual(pool)) same.Pool = new();
                return;
            }
            noted.Add(new() { Email = key, Pool = pool });
            if (noted.Count > MostNoted) noted.RemoveRange(0, noted.Count - MostNoted);
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not note the map pool of a scouting report: {e}"); }
    }

    /// <summary>An email has no id, so this is what stays the same about it.</summary>
    private static string Key(DataEmail email, MapStatsReportData data, IEnumerable<MapType> known) =>
        $"{email.Date.Ticks} {data.OpponentTeamId} {data.HiddenMaps} {string.Join(",", known.OrderBy(m => m))}";

    /// <summary>The pool when the report was sent. Empty if it wasn't noted, as with older emails.</summary>
    private static List<MapType> PoolOf(string key)
    {
        var pool = new List<MapType>();
        foreach (var name in Notes.Kept.Value.ScoutedPools.Find(n => n.Email == key)?.Pool ?? new())
            if (Enum.TryParse<MapType>(name, out var map)) pool.Add(map);
        return pool;
    }

    private static Report Read(DataEmail email, MapStatsReportData data, EmailsDatabase texts, Dictionary<MapType, MapOverviewStats> stats)
    {
        var (pick, ban) = (ReportEmails.FirstPick(data), ReportEmails.FirstBan(data));
        var known = stats.Select(s => Step(s.Key, s.Value)).OrderByDescending(m => m.Played > 0).ThenByDescending(m => m.Rate).ThenByDescending(m => m.Played).ThenBy(m => m.Map).ToList();
        var played = known.Where(m => m.Played > 0).ToList();
        // The same two the game names, and none if they are one map.
        MapType? best = null, worst = null;
        if (played.Count > 1)
        {
            best = played[0].Map;
            worst = played.OrderBy(m => m.Rate).ThenByDescending(m => m.Played).First().Map;
            if (best == worst) (best, worst) = (null, null);
        }
        var maps = known.Select(m => m with { Marks = MarksOf(m.Map) }).ToList();
        // The report only counts the maps the analyst doesn't know. Which they are is certain only with the pool it was made from.
        var pool = PoolOf(Key(email, data, stats.Keys));
        var rest = pool.Where(m => !stats.ContainsKey(m)).ToList();
        if (rest.Count == data.HiddenMaps && stats.Keys.All(pool.Contains))
            maps.AddRange(rest.Select(m => new MapStep(m, false, 0, 0, 0, Steel, MarksOf(m), T("Not scouted"))));
        var opponent = data.KnowsOpponent && !string.IsNullOrEmpty(data.OpponentTeamId) ? DataTeams.Get(data.OpponentTeamId) : null;
        return new(data, texts, opponent, maps, stats, pick, ban, best, worst);

        MapStep Step(MapType map, MapOverviewStats of)
        {
            var total = of.OverallStats;
            var step = new MapStep(map, true, total.GetStat(ResultType.Win), total.GetStat(ResultType.Loss), total.GetStat(ResultType.Tie), White, Array.Empty<(string, Color)>(), texts.AnalystPreMatchNoData);
            return step with { Ink = Threat(step.Rate) };
        }

        IReadOnlyList<(string, Color)> MarksOf(MapType map)
        {
            var marks = new List<(string, Color)>();
            if (map == pick) marks.Add((texts.MapStatsReportFirstPickLabel, White));
            if (map == ban) marks.Add((texts.MapStatsReportFirstBanLabel, White));
            if (map == best) marks.Add((texts.ScoutReportStrongest, MvpCard.Red));
            if (map == worst) marks.Add((texts.ScoutReportWeakest, MvpCard.Green));
            return marks;
        }
    }

    /// <summary>What is good for the opponent is bad for us.</summary>
    private static Color Threat(double rate) => rate >= 0.5 ? MvpCard.Red : MvpCard.Green;

    // The top

    private static void DrawTop(Transform root, Report r)
    {
        var stage = DrawHero(root, Neutral, r.Opponent);
        DrawTitle(stage, r);
        var rate = (double)r.Data.PoolWinRate;
        DrawAnswer(stage, r.Texts.MapStatsReportHeaderWinRate, r.Played > 0 ? Averages.Percent(rate) : "–", 92f, r.Played > 0 ? Threat(rate) : Steel,
            r.Played > 0 ? T(r.Played, "on 1 map", $"on {r.Played} maps") : "");
        if (r.Data.KnowsOpponent) WriteClub(stage, r.Data.OpponentTeamId, r.Data.OpponentNick, 44f, Left, 244f, LeftWidth, 54f, isTitle: true);
        DrawVeto(stage, r);
    }

    /// <summary>What this is, the opponent's flag, rank and rating.</summary>
    private static void DrawTitle(Transform stage, Report r)
    {
        const float flag = 40f;
        var left = Left;
        if (r.Opponent?.Country is { Length: > 0 } country)
        {
            NativeUi.Flag(stage, country).PlaceInMiddle(Left, 17f, flag, flag);
            left += flag + 12f;
        }
        var room = Left + LeftWidth - left;
        var title = Label(stage, r.Texts.ScoutReportEyebrow, 20f, White, true);
        var tall = Shrink(title, room, 50f);
        title.Place(left, 12f, room, tall);
        if (r.Data.KnowsOpponent) Write(stage, EmailScoutingReportView.Meta(r.Data, r.Texts) ?? "", 15f, Pale, left, 14f + tall, room, 20f);
    }

    /// <summary>The right side: their first pick and ban, or their best and worst map if the analyst doesn't know those, and how much is known.</summary>
    private static void DrawVeto(Transform stage, Report r)
    {
        const float high = 96f, gap = 12f, known = 58f;
        var shown = new List<(string Label, MapType Map)>();
        if (r.Pick is { } pick) shown.Add((r.Texts.MapStatsReportFirstPickLabel, pick));
        if (r.Ban is { } ban) shown.Add((r.Texts.MapStatsReportFirstBanLabel, ban));
        if (shown.Count == 0 && r.Strongest is { } best && r.Weakest is { } worst) shown.AddRange(new[] { (r.Texts.ScoutReportStrongest, best), (r.Texts.ScoutReportWeakest, worst) });

        var y = (Hero - Edge - shown.Count * (high + gap) - known) / 2f;
        foreach (var (label, map) in shown)
        {
            DrawChoice(stage, r, label, map, y, high);
            y += high + gap;
        }

        const float pad = 14f;
        Fill(stage, Hex(0x090d15, 0.74f), Right, y, RightWidth, known);
        Fill(stage, Neutral.Edge, Right, y, 3f, known);
        var total = r.Studied + r.Hidden;
        var value = Write(stage, $"{r.Studied}/{total}", 26f, White, Right + pad, y + 5f, 100f, 34f, bold: true);
        var from = Right + pad + WidthOf(value) + 10f;
        Write(stage, r.Texts.ScoutReportCoverage, 16f, White, from, y + 5f, Right + RightWidth - pad - from, 34f);
        DrawShare(stage, (double)r.Studied / total, Neutral.Ink, Right + pad, y + known - 13f, RightWidth - 2f * pad, 6f);
    }

    private static void DrawChoice(Transform stage, Report r, string label, MapType map, float y, float height)
    {
        const float picture = 150f, x = Right + picture + 14f, width = RightWidth - picture - 22f;
        Fill(stage, Hex(0x090d15, 0.74f), Right + picture, y, RightWidth - picture, height);
        WriteWhite(NativeUi.MapPicture(stage, map, true, picture, height).Place(Right, y));
        var step = r.Maps.FirstOrDefault(m => m.Map == map && m.Played > 0);
        var words = Label(stage, label, 16f, White, true);
        var tall = Shrink(words, width, 36f);
        var top = y + (height - tall - 56f) / 2f;
        words.Place(x, top, width, tall);
        Write(stage, step != null ? Averages.Percent(step.Rate) : "–", 32f, step?.Ink ?? Steel, x, top + tall, width, 37f, bold: true, spacing: -3f);
        if (step != null) Write(stage, step.Record, 15f, Pale, x, top + tall + 37f, width, 19f);
    }

    // The totals

    /// <summary>The side they are better on, and their totals. Returns the height.</summary>
    private static float DrawBand(Transform root, Report r, float y)
    {
        Fill(root, Neutral.Wash, 0f, y, Wide, Band);
        var (defence, attack) = ((double)r.Data.SideWinRate(Side.CT), (double)r.Data.SideWinRate(Side.T));
        var hasRounds = r.Rounds > 0;
        var right = DrawFigures(root, new[]
        {
            (r.Played > 0 ? $"{r.Played}" : "–", r.Texts.StatRowMaps, White),
            (hasRounds ? $"{r.Rounds}" : "–", r.Texts.ScoutReportRounds, White),
            (hasRounds ? Averages.Percent(defence) : "–", $"{r.Texts.MapStatsReportHeaderWinRate} · CT", Defence),
            (hasRounds ? Averages.Percent(attack) : "–", $"{r.Texts.MapStatsReportHeaderWinRate} · T", Attack),
        }, Neutral.Wash, Wide - Margin, y + 14f);
        if (!hasRounds) return Band;
        var x = Margin;
        Write(root, r.Texts.MapStatsReportHeaderBestSide, 16f, Neutral.Ink, x, y + 14f, right - x, 22f, bold: true);
        var (side, ink) = BetterOf(defence, attack);
        Write(root, side, 26f, ink, x, y + 37f, right - x, 34f, bold: true);
        return Band;
    }

    /// <summary>The better side, with how many points it is ahead.</summary>
    private static (string Text, Color Ink) BetterOf(double defence, double attack)
    {
        var ahead = (int)Math.Round((defence - attack) * 100);
        return ahead switch { > 0 => ($"CT {MvpCard.Signed(ahead)}", Defence), < 0 => ($"T {MvpCard.Signed(-ahead)}", Attack), _ => ("CT = T", White) };
    }

    // The maps

    private static float DrawPool(Transform root, Report r, float y)
    {
        // Named as steps already if they are among them.
        var unknown = r.Maps.Count > r.Studied ? 0 : r.Hidden;
        return DrawMaps(root, Neutral, r.Texts.ScoutReportMapPool, unknown > 0 ? T(unknown, "1 more map is not scouted", $"{unknown} more maps are not scouted") : "", r.Maps, y, (rows, from, column) =>
        {
            if (r.Rounds == 0) return;
            var rates = r.Maps.Select(m => m.IsKnown && r.Stats[m.Map] is { RoundsPlayed: > 0 } of
                ? ((double Defence, double Attack, int Rounds)?)(EmailScoutingReportView.SideRate(of, Side.CT), EmailScoutingReportView.SideRate(of, Side.T), of.RoundsPlayed) : null).ToList();
            rows.Add(r.Texts.ScoutReportSides, (top, height) =>
            {
                const float thick = 10f;
                var half = column / 2f - 10f;
                for (var i = 0; i < rates.Count; i++)
                {
                    if (rates[i] is not var (defence, attack, _)) continue;
                    var (middle, at) = (from + column * (i + 0.5f), top + (height - thick) / 2f);
                    Fill(root, Defence, middle - half * (float)defence, at, half * (float)defence, thick);
                    Fill(root, Attack, middle, at, half * (float)attack, thick);
                    Fill(root, Hex(0x6e7177), middle, top + 3f, 1f, height - 6f);
                }
            });
            Cells("CT", s => (Averages.Percent(s.Defence), Defence), Defence);
            Cells("T", s => (Averages.Percent(s.Attack), Attack), Attack);
            Cells(r.Texts.MapStatsReportHeaderBestSide, s => BetterOf(s.Defence, s.Attack));
            Cells(r.Texts.ScoutReportRounds, s => ($"{s.Rounds}", White));

            void Cells(string label, Func<(double Defence, double Attack, int Rounds), (string Text, Color Ink)> cell, Color? name = null) => rows.Add(label, (top, height) =>
            {
                for (var i = 0; i < rates.Count; i++)
                {
                    var (text, ink) = rates[i] is { } side ? cell(side) : ("–", Steel);
                    Write(root, text, 16f, ink, from + column * i + 3f, top, column - 6f, height, TextAlignmentOptions.Midline, bold: true);
                }
            }, name);
        });
    }
}
