using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;
using static Quality.Averages;

namespace Quality;

/// <summary>A page with the best players of the whole career, and every year's top 20 with a card for each player. It only reads.</summary>
internal sealed class HallOfFame
{
    private const int FullSeason = 40, Listed = 30, CardsPerTab = 5, Podium = 3;

    private sealed record Legend(string Id, string Nick, double Points, IReadOnlyList<Honour> Honours, PlayerSeason? Best);

    private readonly ConfigEntry<bool> _on;
    private readonly ModPage _page;
    private readonly PlayerCareer _career;
    private int? _year;
    private int _part;

    internal HallOfFame(ConfigFile file, PlayerCareer career)
    {
        _career = career;
        _on = file.Bind("Ratings", "HallOfFame", true, "Adds a Hall of fame page with the best players of your career and every year's top 20.");
        _page = ModPages.Add(Plugin.Id, "hall-of-fame", _ => _year is { } year ? T($"Top 20 of {year}") : T("Hall of fame"), Draw, button: T("Hall of fame"), icon: "hall-of-fame.png", after: "tournaments", isShown: () => _on.Value);
        _on.SettingChanged += (_, _) => { _countedFor = default; ModPages.Refresh(); TopPlayerEmails.Refresh(); };
        GameEvents.CareerOpened += () => { _year = null; _part = 0; _countedFor = default; _left.Clear(); _legends.Clear(); _averages.Clear(); };
        GameEvents.MatchFinished += _ => _countedFor = default;
    }

    internal void AddRow() => ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Ratings"))
        .Toggle(T("Hall of fame"), _on, T("A page below Tournaments with the best players of your career, and every year's top 20 with a card for each player."));

    private void Draw(ModPage page, Panel panel)
    {
        var years = Honours.Top20Years.ToList();
        if (_year is { } chosen && !years.Contains(chosen)) _year = null;
        panel.Dropdown(years.Select(y => T($"Top 20 of {y}")).Prepend(T("Best players")).ToList(), _year is { } now ? years.IndexOf(now) + 1 : 0, at =>
        {
            _year = at == 0 ? null : years[at - 1];
            _part = 0;
            page.Refresh();
        });
        if (_year is { } year) DrawTop20(page, panel, year);
        else DrawBest(page, panel);
    }

    private (long Day, int Years, int Places) _countedFor;
    private Queue<string> _left = new();
    private readonly List<Legend> _legends = new();
    private readonly Dictionary<int, Averages> _averages = new(); // Of the seasons shown for the best three.

    /// <summary>A long career has a thousand players who won something, so they are counted a few at a time, and the page is drawn again until all are.</summary>
    private void DrawBest(ModPage page, Panel panel)
    {
        const int budget = 4;
        var years = Seasons.Years;
        var places = Honours.Top20Years.Sum(year => Honours.Top20(year).Count);
        var now = (GlobalValues.CurrentDate.Date.Ticks, years.Count, places);
        if (now != _countedFor)
        {
            (_countedFor, _left) = (now, new(Honours.Everyone()));
            _legends.Clear();
            _averages.Clear();
        }
        var watch = Stopwatch.StartNew();
        while (_left.Count > 0 && watch.ElapsedMilliseconds < budget)
            if (LegendOf(_left.Dequeue(), years) is { } legend) _legends.Add(legend);

        if (Seasons.IsReading) panel.Note(T("Still reading past years, the newest first. Season ratings from the years before that don't count yet, so the order can still change."));
        if (_left.Count > 0)
        {
            panel.Note(T("Still counting what everyone has won."));
            page.Refresh();
            return;
        }
        if (_legends.Count == 0) { panel.Note(T("Nobody has won anything yet. Players appear here once they win an MVP award or a tournament from tier 2 up, or reach a yearly top 20.")); return; }

        var listed = _legends.OrderByDescending(l => l.Points).Take(Listed).ToList();
        foreach (var (legend, at) in listed.Take(Podium).Select((l, i) => (l, i + 1)))
            panel.Card((1.25f, side => DrawLegend(side, legend, at)), (1f, side => DrawWon(side, legend)), (1f, side => DrawBestSeason(side, legend)));
        if (listed.Count <= Podium) { Explain(); return; }

        panel.Table(new("", 50f), new("", 50f), new(T("Player")), new(T("Points"), 90f, Right: true), new(T("Best season"), 160f, Right: true), new(T("Top 20"), 150f, Right: true),
            new(T("MVP awards"), 120f, Right: true), new(T("Majors"), 90f, Right: true), new(T("Tier 1"), 90f, Right: true), new(T("Tier 2"), 90f, Right: true));
        var place = Podium;
        foreach (var legend in listed.Skip(Podium))
        {
            var top = legend.Honours.Where(h => h.Kind == HonourKind.Top20).ToList();
            panel.Row(new Cell[]
            {
                $"{++place}", Cell.Player(legend.Id), legend.Nick, T($"{legend.Points:0}"),
                legend.Best is { } season ? T($"{season.All.Rating:0.00} in {season.Year}") : new Cell("-", Tone.Soft),
                top.Count == 0 ? new Cell("-", Tone.Soft) : T($"{top.Count}, best #{top.Min(h => h.Place)}"),
                Count(HonourKind.Mvp), Count(HonourKind.Major), Count(HonourKind.Tier1), Count(HonourKind.Tier2),
            }, onClick: () => Open(legend));

            Cell Count(HonourKind kind) => legend.Honours.Count(h => h.Kind == kind) is > 0 and var count ? $"{count}" : new Cell("-", Tone.Soft);
        }
        Explain();

        void Explain() => panel.Note(T($"Click a player for their accolades. The points are Quality's own. They count places in the yearly top 20, MVP awards, titles from tier 2 up, and how far a season's EMTV rating is above 1.00. A season needs at least {FullSeason} maps for that."));
    }

    private void Open(Legend legend)
    {
        if (DataPlayers.Get(legend.Id) is { } player) _career.OpenAccolades(player);
    }

    /// <summary>The first of three columns about one of the best three.</summary>
    private void DrawLegend(Panel panel, Legend legend, int place)
    {
        if (DataPlayers.Get(legend.Id) is not { } player) return;
        var team = string.IsNullOrEmpty(player.TeamId) ? null : DataTeams.Get(player.TeamId);
        panel.Profile(Cell.Player(legend.Id), $"#{place} {legend.Nick}",
            (T("Points"), T($"{legend.Points:0}")), (T("Age"), $"{player.Age}"), (T("Country"), string.IsNullOrEmpty(player.Country) ? new Cell("-", Tone.Soft) : Cell.Flag(player.Country)));
        // A name next to two others would be cut off, so the club gets the line below.
        panel.Note($"{player.Name} {player.Surname}, {(player.Retired ? T("retired") : team?.Name ?? T("free agent"))}".Trim());
        panel.Buttons((T("Accolades"), () => Open(legend)), (T("Player page"), () => GamePages.OpenPlayer(player)));
    }

    /// <summary>What they won, with the names of the biggest.</summary>
    private static void DrawWon(Panel panel, Legend legend)
    {
        var groups = new[] { (HonourKind.Top20, T("Top 20")), (HonourKind.Mvp, T("MVP")), (HonourKind.Major, T("Majors")), (HonourKind.Tier1, T("Tier 1")), (HonourKind.Tier2, T("Tier 2")) }
            .Select(g => (Kind: g.Item1, Name: g.Item2, Won: PlayerCareer.InOrder(legend.Honours.Where(h => h.Kind == g.Item1)).ToList())).ToList();
        panel.Numbers(groups.Select(g => ((Cell)$"{g.Won.Count}", g.Name)).ToArray());
        foreach (var (kind, name, won) in groups.Take(4))
        {
            if (won.Count == 0) continue;
            const int named = 4;
            var list = won.Take(named).Select(h => kind == HonourKind.Top20 ? T($"#{h.Place} in {h.Year}") : $"{h.Tournament} {h.Year}");
            var tournaments = string.Join(", ", list);
            panel.Note($"{name}: {(won.Count > named ? T($"{tournaments} and {won.Count - named} more") : tournaments)}");
        }
    }

    private void DrawBestSeason(Panel panel, Legend legend)
    {
        if (legend.Best is not { } best) { panel.Note(T($"No season with {FullSeason} maps yet.")); return; }
        if (!_averages.TryGetValue(best.Year, out var averages)) _averages[best.Year] = averages = new Averages(best.Year);
        panel.Note(T(best.All.Maps, $"Best season: {best.Year}, 1 map", $"Best season: {best.Year}, {best.All.Maps} maps"));
        panel.StatBars(Bars(averages, best.All));
    }

    private static List<StatBar> Bars(Averages averages, PlayerStats own) => Shown(
        averages.Bar(own, T("EMTV rating"), s => s.Rating, Two),
        averages.Bar(own, T("Kills per round"), s => s.KillsPerRound, Two),
        averages.Bar(own, T("Survival"), s => 1 - s.DeathsPerRound, Percent),
        averages.Bar(own, T("Damage per round"), s => s.DamagePerRound, Whole),
        averages.Bar(own, T("KAST"), s => s.Kast, Percent),
        averages.Bar(own, T("K/D"), s => Share(s.Kills, s.Deaths), Two));

    private static Legend? LegendOf(string id, IReadOnlyList<int> years)
    {
        var honours = Honours.Of(id);
        var points = honours.Sum(h => PointsFor(h));
        if (points == 0 || DataPlayers.Get(id) is not { } player) return null;
        var seasons = years.Select(year => Seasons.Of(id, year)).OfType<PlayerSeason>().Where(s => s.All.Maps >= FullSeason).ToList();
        return new(id, player.Nick, points + seasons.Sum(s => Math.Max(0, s.All.Rating - 1) * 200), honours, seasons.OrderByDescending(s => s.All.Rating).FirstOrDefault());
    }

    private static int PointsFor(Honour honour) => (honour.Kind, honour.Tier) switch
    {
        (HonourKind.Top20, _) => honour.Place switch { 1 => 100, 2 => 80, 3 => 65, <= 5 => 50, <= 10 => 35, _ => 20 },
        (HonourKind.Mvp, TournamentType.Major) => 40,
        (HonourKind.Mvp, TournamentType.T1) => 25,
        (HonourKind.Mvp, TournamentType.T2) => 8,
        (HonourKind.Major, _) => 30,
        (HonourKind.Tier1, _) => 12,
        (HonourKind.Tier2, _) => 3,
        _ => 0,
    };

    /// <summary>Opens the page on one year's top 20.</summary>
    internal void Open(int year)
    {
        (_year, _part) = (year, 0);
        _page.Open();
        _page.Refresh();
    }

    internal bool IsOn => _on.Value;

    private void DrawTop20(ModPage page, Panel panel, int year)
    {
        // Twenty cards at once would hold up the game for a moment.
        var parts = Honours.Top20(year).GroupBy(p => (p.Place - 1) / CardsPerTab).OrderBy(g => g.Key).ToList();
        if (parts.Count == 0) return;
        _part = Math.Clamp(_part, 0, parts.Count - 1);
        panel.Tabs(parts.Select(g => T($"{g.Key * CardsPerTab + 1} to {(g.Key + 1) * CardsPerTab}")).ToList(), _part, part => { _part = part; page.Refresh(); });

        var averages = new Averages(year);
        var cards = parts[_part].Select(p => (p.Place, p.PlayerId, Season: Seasons.Of(p.PlayerId, year), Results: Honours.Placings(p.PlayerId, year))).ToList();
        if (Seasons.IsReading) panel.Note(T($"Still reading past years, the newest first. Until {year} is ready, teams, bars and fourth places can be missing."));
        foreach (var (place, id, season, results) in cards)
        {
            var mvps = Honours.Of(id).Where(h => h.Kind == HonourKind.Mvp && h.Year == year).ToList();
            panel.Card((1.25f, side => DrawPlayer(side, place, id, year, season, mvps)), (1f, side => DrawResults(side, results)), (1f, side => DrawStats(side, averages, season)));
        }
        panel.Note(T($"The mark on each line is the average in {year}. {averages.Ends} Results are from Majors, tier 1 and tier 2."));
    }

    private static void DrawPlayer(Panel panel, int place, string id, int year, PlayerSeason? season, IReadOnlyList<Honour> mvps)
    {
        var player = DataPlayers.Get(id);
        var facts = new List<(string, Cell)>();
        if (player != null && player.BirthDate.Year > 1) facts.Add((T("Age that year"), $"{year - player.BirthDate.Year}"));
        // The last team they played for that year, not the one they are in now.
        if (season?.Teams.LastOrDefault() is { } team && DataTeams.Get(team) is { } club) facts.Add((T("Team"), Cell.Team(team) with { Text = club.Name }));
        panel.Profile(player == null ? default : Cell.Player(id), $"#{place} {player?.Nick}".Trim(), facts.ToArray());
        if (player != null)
        {
            panel.Note($"{player.Name} {player.Surname}".Trim());
            panel.Buttons((T("Player page"), () => GamePages.OpenPlayer(player)));
        }
        if (mvps.Count == 0) { panel.Note(T("No MVP awards.")); return; }
        panel.Trophies(new[] { (Cell.Honour(mvps[0]), mvps.Count, T(mvps.Count, "MVP award", "MVP awards")) });
        panel.Note(string.Join(", ", mvps.Select(h => h.Tournament)));
    }

    private static void DrawResults(Panel panel, IReadOnlyList<Placing> results)
    {
        var groups = new[] { (T("1st"), 1, 1), (T("2nd"), 2, 2), (T("3rd-4th"), 3, 4) }
            .Select(g => (Name: g.Item1, Events: results.Where(r => r.Place >= g.Item2 && r.Place <= g.Item3).ToList())).ToList();
        panel.Numbers(groups.Select(g => ((Cell)$"{g.Events.Count}", g.Name)).ToArray());
        foreach (var (name, events) in groups)
            if (events.Count > 0) panel.Note($"{name}: {string.Join(", ", events.Select(e => e.Tournament))}");
    }

    private static void DrawStats(Panel panel, Averages averages, PlayerSeason? season)
    {
        if (season is not { All: { Rounds: > 0 } own }) { panel.Note(Seasons.IsReading ? T("Still reading this year.") : T("No numbers for this year.")); return; }
        panel.StatBars(Bars(averages, own));
        panel.Note(T(own.Maps, "1 map", $"{own.Maps} maps"));
    }
}
