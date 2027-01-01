using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;
using static Quality.Averages;

namespace Quality;

/// <summary>A page with everything a player has done: rating, every year, last matches and what they won. It only reads.</summary>
internal sealed class PlayerCareer
{
    private static string[] Parts => new[] { T("Rating"), T("In depth"), T("Years"), T("Matches"), T("Accolades") };
    private const int Accolades = 4, Columns = 3;

    private readonly ConfigEntry<bool> _on;
    private readonly ModPage _page;
    private int _part;

    internal PlayerCareer(ConfigFile file)
    {
        _on = file.Bind("Ratings", "PlayerCareer", true, "Adds a Career button to every player's page. It opens a page with their rating, years, matches and accolades.");
        _page = ModPages.Add(Plugin.Id, "player-career", page => page.Player is { } player ? T($"{player.Nick}: career") : T("Career"), Draw);
        PlayerTabs.Add(Plugin.Id, T("Career"), player => _page.Open(player), () => _on.Value);
        PersonMenu.Add(Plugin.Id, T("Career"), person => _page.Open(person.Cast<DataPlayer>()), person => _on.Value && GamePages.IsOpen && person.TryCast<DataPlayer>() != null);
        _on.SettingChanged += (_, _) => PlayerTabs.Refresh();
        GameEvents.CareerOpened += () => _part = 0;
    }

    /// <summary>Opens the list of everything a player has won. With the option off, the game's own page about them.</summary>
    internal void OpenAccolades(DataPlayer player)
    {
        if (!_on.Value) { GamePages.OpenPlayer(player); return; }
        _part = Accolades;
        _page.Open(player);
    }

    internal void AddRow() => ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Ratings"))
        .Toggle(T("Player career"), _on, T("A Career button on every player's page, and Career in the menu on a right-click. It opens their rating compared with everyone else, how they do on each map, every year, last matches and accolades."));

    private void Draw(ModPage page, Panel panel)
    {
        if (page.Player is not { } player) { panel.Note(T("Open this page from a player's own page.")); return; }
        var honours = Honours.Of(player.Id);
        var cups = CupTitles.Of(player.Id);
        var groups = Groups(honours, cups);
        var prizes = Seasons.PrizeMoneyOf(player.Id);
        panel.Profile(Cell.Player(player.Id), $"{player.Name} {player.Surname}".Trim(), 5, Facts(player, prizes));
        if (groups.Count == 0) panel.Note(T("No accolades yet."));
        else
            foreach (var row in groups.Chunk(8))
                panel.Trophies(row.Select(g => g.Tile).ToList(), _ => { _part = Accolades; page.Refresh(); });
        panel.Space().Tabs(Parts, _part, part => { _part = part; page.Refresh(); });

        switch (_part)
        {
            case 0: DrawRating(panel, player); break;
            case 1: _inDepth.Draw(page, panel, player); break;
            case 2: DrawYears(panel, player, honours, prizes); break;
            case 3: DrawMatches(page, panel, player); break;
            default: DrawAccolades(panel, honours, T("Nothing won yet. This page lists places in the yearly top 20, MVP awards, Majors, tier 1 and tier 2 wins, and second places in tier 2."), cups); break;
        }
    }

    private static (string, Cell)[] Facts(DataPlayer player, PlayerPrizeMoney prizes)
    {
        var team = string.IsNullOrEmpty(player.TeamId) ? null : DataTeams.Get(player.TeamId);
        var facts = new List<(string, Cell)>
        {
            (T("Team"), player.Retired ? T("Retired") : team != null ? Cell.Team(team.Id) with { Text = team.Name } : T("Free agent")),
            (T("Country"), string.IsNullOrEmpty(player.Country) ? new("-", Tone.Soft) : Cell.Flag(player.Country) with { Text = Translations.Country(player.Country) }),
            (T("Age"), $"{player.Age}"),
            (T("Role"), RoleOf(player) is { Length: > 0 } role ? role : new Cell("-", Tone.Soft)),
            (T("Prize money"), PrizeTotal(player, prizes)),
        };
        if (MarketValue.OnPlayerPages && MarketValue.TextOf(player) is { Length: > 0 } value) facts.Add((T("Market value"), value));
        if (PlusClauses.Price(player) is { } clause) facts.Add((T("Release clause"), Deal.Money(clause)));
        return facts.ToArray();
    }

    internal static string PrizeTotal(DataPlayer player, PlayerPrizeMoney prizes) => prizes.Total is { } total
        ? PrizeAmount(player.CareerEarnings + total)
        : prizes.IsReading ? T("still reading") : T("Incomplete");

    private static string PrizeAmount(decimal amount) => Deal.Money((long)Math.Round(amount));

    internal static string RoleOf(DataPlayer player) =>
        player.MainRole == PlayerMainRole.None ? "" : T(EnumExtensions.ToDisplay(player.MainRole)) + (player.IsIGL ? T(", in-game leader") : "");

    /// <summary>One kind of accolades in the order to show them. They come with the newest first. For the top 20 the best place says more, and the newest of the same place.</summary>
    internal static IEnumerable<Honour> InOrder(IEnumerable<Honour> group) => group.OrderBy(h => h.Kind == HonourKind.Top20 ? h.Place : 0);

    /// <summary>One group of accolades, with the picture of the first one.</summary>
    internal static (Cell Picture, int Count, string Label) Trophy(IGrouping<HonourKind, Honour> group)
    {
        var first = InOrder(group).First();
        return (Cell.Honour(first), group.Count(), group.Key == HonourKind.Top20 ? T($"Top 20, best #{first.Place}") : NameOf(group.Key));
    }

    internal static string NameOf(HonourKind kind) => kind switch
    {
        HonourKind.Top20 => T("Top 20 of the year"),
        HonourKind.Mvp => T("MVP awards"),
        HonourKind.Major => T("Majors won"),
        HonourKind.Tier1 => T("Tier 1 wins"),
        HonourKind.Tier2 => T("Tier 2 wins"),
        _ => T("Tier 2 second places"),
    };

    private static void DrawRating(Panel panel, DataPlayer player)
    {
        var season = Seasons.Of(player.Id).FirstOrDefault(s => s.All.Rounds > 0);
        if (season == null) { panel.Note(Seasons.IsReading ? T("Still reading past years, the newest first. No tournament maps so far.") : T("No tournament maps yet.")); return; }

        var (own, year) = (season.All, season.Year);
        panel.Numbers((Cell.Rating(own.Rating), T($"EMTV rating in {year}")),
            (season.Big.Maps == 0 ? new("-", Tone.Soft) : Cell.Rating(season.Big.Rating), T("in tier 1 and Majors")), ($"{own.Maps}", T("maps")));

        var averages = Averages.ForYear(year);
        panel.Space().StatBars(Shown(
            Compare(T("Rating"), s => s.Rating, Two),
            Compare(T("Kills per round"), s => s.KillsPerRound, Two),
            Compare(T("Deaths per round"), s => s.DeathsPerRound, Two, lowIsBest: true),
            Compare(T("Damage per round"), s => s.DamagePerRound, Whole),
            Compare(T("KAST"), s => s.Kast, Percent),
            Compare(T("Rounds with 2+ kills"), s => (double)s.MultiKillRounds / s.Rounds, Percent)), Columns);

        // Years read by an older version don't have all of these. Then nobody has them, and the bar stays away.
        var skills = Shown(
            Compare(T("Opening duels won"), s => Share(s.OpeningKills, s.OpeningKills + s.OpeningDeaths), Percent),
            Compare(T("Clutches won"), s => Share(s.ClutchesWon, s.ClutchesPlayed), Percent),
            averages.Total.SniperKills == 0 ? null : Compare(T("AWP kills per round"), s => (double)s.SniperKills / s.Rounds, Two));
        if (skills.Count > 0) panel.Space().StatBars(skills, Columns);

        panel.Note(T($"The mark on each line is the average in {year}. {averages.Ends} For deaths, fewer is better."));
        if (own.Maps < EnoughMaps) panel.Note(T($"{player.Nick} played fewer than {EnoughMaps} maps in {year}, so these numbers don't mean much yet."));

        StatBar? Compare(string label, Func<PlayerStats, double?> number, Func<double, string> write, bool lowIsBest = false) => averages.Bar(own, label, number, write, lowIsBest);
    }

    private static void DrawYears(Panel panel, DataPlayer player, IReadOnlyList<Honour> honours, PlayerPrizeMoney prizes)
    {
        var seasons = Seasons.Of(player.Id).Where(s => s.All.Rounds > 0).ToList();
        var before = player.CareerEarnings > 0;
        if (Seasons.IsReading || prizes.IsReading) panel.Note(T("Still reading past years, the newest first. The table gets longer each time another year is ready."));
        var byYear = seasons.ToDictionary(s => s.Year);
        var years = byYear.Keys.Union(prizes.Years.Where(p => p.Value > 0).Select(p => p.Key)).OrderByDescending(year => year).ToList();
        if (years.Count == 0) panel.Note(T("No tournament maps yet."));
        if (years.Count == 0 && !before) return;

        if (seasons.Count > 1)
            panel.Graph(Enumerable.Reverse(seasons).Select(s => new GraphPoint($"{s.Year}", s.All.Rating) { Tip = T($"{s.Year}\n{s.All.Rating:0.00} in {s.All.Maps} maps") }).ToList(),
                v => T($"{v:0.00}"), height: 160f);

        var first = GlobalValues.StartGameDate.Year;
        panel.Table(new(T("Year"), 136f) { FitText = true }, new(T("Teams")), new(T("Maps"), 80f, Right: true), new(T("K/D"), 80f, Right: true), new(T("ADR"), 80f, Right: true), new(T("KAST"), 80f, Right: true),
            new(T("Rating"), 90f, Right: true), new(T("Big events"), 110f, Right: true), new(T("Top 20"), 90f, Right: true), new(T("Prize money"), 156f, Right: true) { FitText = true });
        foreach (var year in years)
        {
            var money = prizes.Years.GetValueOrDefault(year) is { } amount ? new Cell(PrizeAmount(amount)) : new Cell("-", Tone.Soft);
            if (!byYear.TryGetValue(year, out var season)) { Line($"{year}", "", default, default, "", money); continue; }
            var top = honours.FirstOrDefault(h => h.Kind == HonourKind.Top20 && h.Year == year);
            Line($"{year}", string.Join(", ", season.Teams.Select(id => DataTeams.Get(id)?.Name).Where(name => !string.IsNullOrEmpty(name))), season.All, season.Big,
                top == null ? new Cell("-", Tone.Soft) : $"#{top.Place}", money);
        }
        if (before) Line(T($"Before {first}"), "", default, default, "", PrizeAmount(player.CareerEarnings));
        Line(T("Total"), "", Sum(s => s.All), Sum(s => s.Big), "", PrizeTotal(player, prizes));
        var notes = T("Big events are tier 1 tournaments and Majors, with the rating in those only. Qualifiers and scrims are left out everywhere.") +
            "\n" + T("Prize money is one fifth of the team prize for each finished tournament in which the player played a main-event map.");
        if (Finances.SharesPrizes) notes += "\n" + T("The part your club keeps for itself isn't taken off here.");
        if (before) notes += "\n" + T($"Before {first} is the earnings figure from the game's own player database.");
        panel.Note(notes);

        PlayerStats Sum(Func<PlayerSeason, PlayerStats> part) => seasons.Aggregate(default(PlayerStats), (sum, s) => sum + part(s));

        void Line(string year, string teams, PlayerStats all, PlayerStats big, Cell top, Cell money) => panel.Row(all.Rounds == 0 ? new Cell[]
        {
            year, "", "", "", "", "", "", "", "", money,
        } : new Cell[]
        {
            year, new(teams, Tone.Soft), $"{all.Maps}", T($"{(double)all.Kills / Math.Max(1, all.Deaths):0.00}"), T($"{all.DamagePerRound:0}"), T($"{all.Kast:P0}"),
            Cell.Rating(all.Rating), big.Maps == 0 ? new("-", Tone.Soft) : Cell.Rating(big.Rating), top, money,
        });
    }

    private readonly PlayerInDepth _inDepth = new();
    private readonly LastMatches _matches = new();

    private void DrawMatches(ModPage page, Panel panel, DataPlayer player) =>
        _matches.Draw(page.Refresh, panel, player.Id, PlayerStatsDatabase.Get(player.Id)?.OverAll?._matchHistory, match => ResultOf(match, player.Id),
            T($"The last {LastMatches.Most} matches {player.Nick} played in, with their rating over the whole match. Qualifiers and scrims are left out. Tournaments have a name if they are from this year."));

    /// <param name="numbers">Also kills, deaths and damage.</param>
    internal static MatchResult? ResultOf(DataMatch match, string playerId, bool numbers = false)
    {
        var (stats, team) = (default(PlayerStats), "");
        foreach (var map in match.MapStats.Snapshot())
        {
            if (map?._playerStats == null || !map._playerStats.TryGetValue(playerId, out var record) || record == null) continue;
            stats += PlayerStats.Of(record);
            team = map.GetPlayerTeam(playerId);
        }
        var first = team == match.Team1Id;
        if (stats.Maps == 0 || !first && team != match.Team2Id) return null;
        return LastMatches.Seen(match, first) with { Rating = stats.Rating, Stats = numbers ? stats : null };
    }

    internal static void DrawAccolades(Panel panel, IReadOnlyList<Honour> honours, string none, IReadOnlyList<CupWin>? cups = null)
    {
        var groups = Groups(honours, cups ?? Array.Empty<CupWin>());
        if (groups.Count == 0) panel.Note(none);
        foreach (var group in groups)
        {
            panel.Table(new("", group.Tile.Picture.Text == "" ? 50f : 150f), new($"{group.Title} ({group.Tile.Count})"), new(T("Year"), 90f, Right: true));
            foreach (var (picture, what, year) in group.Rows)
                panel.Row(new Cell[] { picture, what, $"{year}" });
            panel.Space();
        }
    }

    /// <summary>One table on Accolades and its box at the top.</summary>
    private sealed record Group((Cell Picture, int Count, string Label) Tile, string Title, List<(Cell Picture, string What, int Year)> Rows);

    /// <summary>The international titles come after the MVP awards, which also count those of international events.</summary>
    private static List<Group> Groups(IReadOnlyList<Honour> honours, IReadOnlyList<CupWin> cups)
    {
        var all = cups.Where(c => c.Mvp).OrderByDescending(c => c.Year).Select(c => new Honour(HonourKind.Mvp, c.Year, 1, c.WithCountry, ""))
            .Concat(honours).OrderBy(h => h.Kind).ThenByDescending(h => h.Year).ToList();
        var groups = all.GroupBy(h => h.Kind).Select(g => new Group(Trophy(g), NameOf(g.Key), InOrder(g)
            .Select(h => (Cell.Honour(h), h.Kind == HonourKind.Top20 ? T($"#{h.Place} in the world") : h.Tournament, h.Year)).ToList())).ToList();
        var at = all.Where(h => h.Kind <= HonourKind.Mvp).Select(h => h.Kind).Distinct().Count();
        foreach (var won in cups.GroupBy(c => c.Event))
        {
            var name = won.Key switch
            {
                CupEvent.Masters => T("Nations Masters wins"),
                CupEvent.JanuaryCup => T("January Cup wins"),
                CupEvent.MayCup => T("May Cup wins"),
                _ => T("CSWC wins")
            };
            var rows = won.Select(c => (c.Logo, c.WithCountry, c.Year)).ToList();
            groups.Insert(at++, new Group((rows[0].Logo, rows.Count, name), name, rows));
        }
        return groups;
    }
}
