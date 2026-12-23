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
    private static readonly string[] Parts = { "Rating", "In depth", "Years", "Matches", "Accolades" };
    private const int Accolades = 4, Columns = 3;

    private readonly ConfigEntry<bool> _on;
    private readonly ModPage _page;
    private int _part;

    internal PlayerCareer(ConfigFile file)
    {
        _on = file.Bind("Ratings", "PlayerCareer", true, "Adds a Career button to every player's page. It opens a page with their rating, years, matches and accolades.");
        _page = ModPages.Add(Plugin.Id, "player-career", page => page.Player is { } player ? $"{player.Nick}: career" : "Career", Draw);
        PlayerTabs.Add(Plugin.Id, "Career", player => _page.Open(player), () => _on.Value);
        PersonMenu.Add(Plugin.Id, "Career", person => _page.Open(person.Cast<DataPlayer>()), person => _on.Value && GamePages.IsOpen && person.TryCast<DataPlayer>() != null);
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

    internal void AddRow() => ModMenu.Page(Plugin.Id, "Quality").SubPage("Ratings")
        .Toggle("Player career", _on, "A Career button on every player's page, and Career in the menu on a right-click. It opens their rating compared with everyone else, how they do on each map, every year, last matches and accolades.");

    private void Draw(ModPage page, Panel panel)
    {
        if (page.Player is not { } player) { panel.Note("Open this page from a player's own page."); return; }
        var honours = Honours.Of(player.Id);
        panel.Profile(Cell.Player(player.Id), $"{player.Name} {player.Surname}".Trim(), Facts(player));
        if (honours.Count == 0) panel.Note("No accolades yet.");
        else panel.Trophies(honours.GroupBy(h => h.Kind).Select(Trophy).ToList(), _ => { _part = Accolades; page.Refresh(); });
        panel.Space().Tabs(Parts, _part, part => { _part = part; page.Refresh(); });

        switch (_part)
        {
            case 0: DrawRating(panel, player); break;
            case 1: _inDepth.Draw(page, panel, player); break;
            case 2: DrawYears(panel, player, honours); break;
            case 3: DrawMatches(page, panel, player); break;
            default: DrawAccolades(panel, honours, "Nothing won yet. This page lists places in the yearly top 20, MVP awards, Majors, tier 1 and tier 2 wins, and second places in tier 2."); break;
        }
    }

    private static (string, Cell)[] Facts(DataPlayer player)
    {
        var team = string.IsNullOrEmpty(player.TeamId) ? null : DataTeams.Get(player.TeamId);
        var facts = new List<(string, Cell)>
        {
            ("Team", player.Retired ? "Retired" : team != null ? Cell.Team(team.Id) with { Text = team.Name } : "Free agent"),
            ("Age", $"{player.Age}"),
        };
        if (!string.IsNullOrEmpty(player.Country)) facts.Insert(1, ("Country", Cell.Flag(player.Country) with { Text = player.Country }));
        if (RoleOf(player) is { Length: > 0 } role) facts.Add(("Role", role));
        return facts.ToArray();
    }

    internal static string RoleOf(DataPlayer player) =>
        player.MainRole == PlayerMainRole.None ? "" : EnumExtensions.ToDisplay(player.MainRole) + (player.IsIGL ? ", in-game leader" : "");

    /// <summary>One group of accolades, with the picture of the newest one. For the top 20 the best place says more.</summary>
    internal static (Cell Picture, int Count, string Label) Trophy(IGrouping<HonourKind, Honour> group)
    {
        if (group.Key != HonourKind.Top20) return (Cell.Honour(group.First()), group.Count(), NameOf(group.Key));
        var best = group.OrderBy(h => h.Place).First();
        return (Cell.Honour(best), group.Count(), $"Top 20, best #{best.Place}");
    }

    private static string NameOf(HonourKind kind) => kind switch
    {
        HonourKind.Top20 => "Top 20 of the year",
        HonourKind.Mvp => "MVP awards",
        HonourKind.Major => "Majors won",
        HonourKind.Tier1 => "Tier 1 wins",
        HonourKind.Tier2 => "Tier 2 wins",
        _ => "Tier 2 second places",
    };

    private static void DrawRating(Panel panel, DataPlayer player)
    {
        var season = Seasons.Of(player.Id).FirstOrDefault(s => s.All.Rounds > 0);
        if (season == null) { panel.Note(Seasons.IsReading ? "Still reading past years, the newest first. No tournament maps so far." : "No tournament maps yet."); return; }

        var (own, year) = (season.All, season.Year);
        panel.Numbers((Cell.Rating(own.Rating), $"EMTV rating in {year}"),
            (season.Big.Maps == 0 ? new("-", Tone.Soft) : Cell.Rating(season.Big.Rating), "in tier 1 and Majors"), ($"{own.Maps}", "maps"));

        var averages = new Averages(year);
        panel.Space().StatBars(Shown(
            Compare("Rating", s => s.Rating, Two),
            Compare("Kills per round", s => s.KillsPerRound, Two),
            Compare("Deaths per round", s => s.DeathsPerRound, Two, lowIsBest: true),
            Compare("Damage per round", s => s.DamagePerRound, Whole),
            Compare("KAST", s => s.Kast, Percent),
            Compare("Rounds with 2+ kills", s => (double)s.MultiKillRounds / s.Rounds, Percent)), Columns);

        // Years read by an older version don't have all of these. Then nobody has them, and the bar stays away.
        var skills = Shown(
            Compare("Opening duels won", s => Share(s.OpeningKills, s.OpeningKills + s.OpeningDeaths), Percent),
            Compare("Clutches won", s => Share(s.ClutchesWon, s.ClutchesPlayed), Percent),
            averages.Total.SniperKills == 0 ? null : Compare("AWP kills per round", s => (double)s.SniperKills / s.Rounds, Two));
        if (skills.Count > 0) panel.Space().StatBars(skills, Columns);

        panel.Note($"The mark on each line is the average in {year}. {averages.Ends} For deaths, fewer is better.");
        if (own.Maps < EnoughMaps) panel.Note($"{player.Nick} played fewer than {EnoughMaps} maps in {year}, so these numbers don't mean much yet.");

        StatBar? Compare(string label, Func<PlayerStats, double?> number, Func<double, string> write, bool lowIsBest = false) => averages.Bar(own, label, number, write, lowIsBest);
    }

    private static void DrawYears(Panel panel, DataPlayer player, IReadOnlyList<Honour> honours)
    {
        var seasons = Seasons.Of(player.Id).Where(s => s.All.Rounds > 0).ToList();
        if (Seasons.IsReading) panel.Note("Still reading past years, the newest first. The table gets longer each time another year is ready.");
        if (seasons.Count == 0) { panel.Note("No tournament maps yet."); return; }

        if (seasons.Count > 1)
            panel.Graph(Enumerable.Reverse(seasons).Select(s => new GraphPoint($"{s.Year}", s.All.Rating) { Tip = $"{s.Year}\n{s.All.Rating:0.00} in {s.All.Maps} maps" }).ToList(),
                v => $"{v:0.00}", height: 160f);

        panel.Table(new("Year", 80f), new("Teams"), new("Maps", 80f, Right: true), new("K/D", 80f, Right: true), new("ADR", 80f, Right: true), new("KAST", 80f, Right: true),
            new("Rating", 90f, Right: true), new("Big events", 110f, Right: true), new("Top 20", 90f, Right: true));
        foreach (var season in seasons)
        {
            var top = honours.FirstOrDefault(h => h.Kind == HonourKind.Top20 && h.Year == season.Year);
            Line($"{season.Year}", string.Join(", ", season.Teams.Select(id => DataTeams.Get(id)?.Name).Where(name => !string.IsNullOrEmpty(name))), season.All, season.Big,
                top == null ? new Cell("-", Tone.Soft) : $"#{top.Place}");
        }
        if (seasons.Count > 1) Line("Total", "", Sum(s => s.All), Sum(s => s.Big), "");
        panel.Note("Big events are tier 1 tournaments and Majors, with the rating in those only. Qualifiers and scrims are left out everywhere.");

        PlayerStats Sum(Func<PlayerSeason, PlayerStats> part) => seasons.Aggregate(default(PlayerStats), (sum, s) => sum + part(s));

        void Line(string year, string teams, PlayerStats all, PlayerStats big, Cell top) => panel.Row(new Cell[]
        {
            year, new(teams, Tone.Soft), $"{all.Maps}", $"{(double)all.Kills / Math.Max(1, all.Deaths):0.00}", $"{all.DamagePerRound:0}", $"{all.Kast:P0}",
            Cell.Rating(all.Rating), big.Maps == 0 ? new("-", Tone.Soft) : Cell.Rating(big.Rating), top,
        });
    }

    private readonly PlayerInDepth _inDepth = new();
    private readonly LastMatches _matches = new();

    private void DrawMatches(ModPage page, Panel panel, DataPlayer player) =>
        _matches.Draw(page, panel, player.Id, PlayerStatsDatabase.Get(player.Id)?.OverAll?._matchHistory, match => ResultOf(match, player.Id),
            $"The last {LastMatches.Most} matches {player.Nick} played in, with their rating over the whole match. Qualifiers and scrims are left out. Tournaments have a name if they are from this year.");

    private static MatchResult? ResultOf(DataMatch match, string playerId)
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
        return LastMatches.Seen(match, first) with { Rating = stats.Rating };
    }

    internal static void DrawAccolades(Panel panel, IReadOnlyList<Honour> honours, string none)
    {
        if (honours.Count == 0) panel.Note(none);
        foreach (var group in honours.GroupBy(h => h.Kind))
        {
            panel.Table(new("", 50f), new($"{NameOf(group.Key)} ({group.Count()})"), new("Year", 90f, Right: true));
            foreach (var honour in group)
                panel.Row(new Cell[] { Cell.Honour(honour), honour.Kind == HonourKind.Top20 ? $"#{honour.Place} in the world" : honour.Tournament, $"{honour.Year}" });
            panel.Space();
        }
    }
}
