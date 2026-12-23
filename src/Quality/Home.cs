using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>Extra panels on the game's Home page.</summary>
internal sealed class Home
{
    private const int FullMaps = 10, TopPlayers = 10;

    // The last place in each stage of a Major, as the game's own ranking on Home shows them.
    private static readonly (string Name, int Last)[] Stages = { ("Stage 3", 8), ("Stage 2", 16), ("Stage 1", 32) };

    public enum Graph { Place, Points }

    private readonly ConfigEntry<bool> _on, _top, _ranking, _squad, _maps, _season;
    private const int Around = 10;
    private readonly ConfigEntry<Graph> _graph;
    private readonly ConfigEntry<bool> _around;

    internal Home(ConfigFile file)
    {
        const string s = "Home";
        _on = file.Bind(s, "Enabled", true, "Adds panels to the Home page.");
        _season = file.Bind(s, "Season", true, "Your season in numbers.");
        _squad = file.Bind(s, "SquadRatings", true, "Your players' ratings this season.");
        _maps = file.Bind(s, "Maps", true, "How often you win on each map.");
        _top = file.Bind(s, "TopPlayers", true, "The best players of the season.");
        _ranking = file.Bind(s, "Ranking", true, "Your place in the ranking, over time and compared with the Major stages.");
        _graph = file.Bind(s, "RankingGraph", Graph.Place, "What the graph of your ranking shows.");
        _around = file.Bind(s, "RankingRivals", false, "Adds the ten teams around you to the graph of your ranking.");
        file.SettingChanged += (_, change) => { if (change.ChangedSetting.Definition.Section == s) HomePanels.Refresh(); };

        void Add(string title, HomeColumn column, ConfigEntry<bool> option, Action<Panel> draw, int order) =>
            HomePanels.Add(Plugin.Id, title, column, () => _on.Value && option.Value && !Iamgri.IsHere && GlobalValues.DataTeam != null, draw, order);
        Add("Season", HomeColumn.Left, _season, DrawSeason, 0);
        Add("Squad Ratings", HomeColumn.Left, _squad, DrawSquad, 1);
        Add("Maps", HomeColumn.Left, _maps, DrawMaps, 2);
        Add("Top Players", HomeColumn.Middle, _top, DrawTop, 0);
        Add("Your Ranking", HomeColumn.Right, _ranking, DrawRanking, 0);
    }

    internal void AddPage() => ModMenu.Page(Plugin.Id, "Quality").SubPage("Home")
        .Note("Adds panels to the Home page, next to the game's own ones.")
        .OffNote("a Home page")
        .Toggle("Extra panels", _on)
        .Group(() => _on.Value, page => page
            .Toggle("Season", _season, "Maps won, tournaments, playoffs and titles this year.")
            .Toggle("Squad ratings", _squad, "Your five players this year, in every tournament.")
            .Toggle("Maps", _maps, "How often you win on each map this year.")
            .Toggle("Top players", _top, $"The best {TopPlayers} players this year. Counts only tier 1 tournaments and Majors, and players with at least {FullMaps} maps.")
            .Toggle("Your ranking", _ranking, "Your place and points over time, who is just above and below you, and how far you are from the Major stages."))
        .Group(() => _on.Value && _ranking.Value, page => page.EnumChoice("   Graph", _graph).Toggle("   Teams around you", _around, $"Shows the {Around} teams closest to you in the ranking in the graph, with their logos."));

    private static DateTime Today => new(GlobalValues.CurrentDate.Ticks);
    private static DateTime NewYear => new(Today.Year, 1, 1);

    // Two panels show parts of the same thing.
    private static (string Team, long Day, int Matches) _seasonFor;
    private static TeamStats? _teamSeason;

    private static TeamStats TeamSeason()
    {
        var now = (GlobalValues.TeamId, GlobalValues.CurrentDate.Ticks, TeamStatsDatabase.Get(GlobalValues.TeamId)?.OverAll?._matchHistory?.Count ?? 0);
        if (_teamSeason == null || now != _seasonFor) (_seasonFor, _teamSeason) = (now, TeamStats.InTournaments(GlobalValues.TeamId, NewYear, Today));
        return _teamSeason;
    }

    private static void DrawSeason(Panel panel)
    {
        var season = TeamSeason();
        panel.Numbers(
            (season.MapsPlayed == 0 ? "-" : $"{(double)season.MapsWon / season.MapsPlayed:P0}", "maps won"),
            ($"{season.Tournaments}", season.Tournaments == 1 ? "event" : "events"),
            ($"{season.Playoffs}", season.Playoffs == 1 ? "playoff" : "playoffs"),
            ($"{season.Titles}", season.Titles == 1 ? "title" : "titles"));
    }

    private static void DrawSquad(Panel panel)
    {
        panel.Table(new("", 44f), new(""), new("Maps", 60f, Right: true), new("K/D", 70f, Right: true), new("ADR", 70f, Right: true), new("Rating", 76f, Right: true));
        var squad = new List<(DataPlayer, PlayerStats Stats)>();
        foreach (var player in GlobalValues.DataTeam.GetMainSquadPlayers()) squad.Add((player, Ratings.InTournaments(player, NewYear, Today)));
        foreach (var (player, s) in squad.OrderByDescending(p => p.Stats.Rating))
        {
            panel.Row(s.Maps == 0
                ? new Cell[] { Cell.Player(player.Id), player.Nick, new("0", Tone.Soft), new("-", Tone.Soft), new("-", Tone.Soft), new("-", Tone.Soft) }
                : new Cell[] { Cell.Player(player.Id), player.Nick, $"{s.Maps}", $"{(double)s.Kills / Math.Max(1, s.Deaths):0.00}", $"{s.DamagePerRound:0}", Cell.Rating(s.Rating) }, onClick: () => GamePages.OpenPlayer(player));
        }
    }

    private static void DrawMaps(Panel panel)
    {
        var maps = TeamSeason().Maps;
        if (maps.Count == 0) panel.Note("No maps played this year yet.");
        else panel.Bars(maps.OrderByDescending(m => (double)m.Won / m.Played).Select(m => ($"{m.Map}", (double)m.Won / m.Played, $"{(double)m.Won / m.Played:P0} of {m.Played}")));
    }

    private static void DrawTop(Panel panel)
    {
        var best = Ratings.InTournaments(NewYear, Today, t => t.Tier is TournamentType.Major or TournamentType.T1)
            .Where(p => p.Value.Maps >= FullMaps).OrderByDescending(p => p.Value.Rating).Take(TopPlayers).ToList();
        if (best.Count == 0)
        {
            panel.Note($"Nobody has played {FullMaps} maps in tier 1 tournaments and Majors this year yet.");
            return;
        }
        panel.Table(new("", 34f), new("", 44f), new(""), new("Maps", 60f, Right: true), new("K/D", 70f, Right: true), new("Rating", 76f, Right: true));
        foreach (var (id, s) in best)
        {
            if (DataPlayers.Get(id) is not { } player) continue;
            var team = string.IsNullOrEmpty(player.TeamId) ? "" : (Cell)Cell.Team(player.TeamId);
            panel.Row(new[] { new($"{best.FindIndex(b => b.Key == id) + 1}", Tone.Soft), team, player.Nick, $"{s.Maps}", $"{(double)s.Kills / Math.Max(1, s.Deaths):0.00}", Cell.Rating(s.Rating) },
                own: player.TeamId == GlobalValues.TeamId, onClick: () => GamePages.OpenPlayer(player));
        }
    }

    private void DrawRanking(Panel panel)
    {
        var club = GlobalValues.DataTeam;
        var table = new List<DataTeam>();
        foreach (var team in DataTeams.ERSTable()) table.Add(team);
        var place = table.FindIndex(t => t.Id == club.Id) + 1;
        var history = Rankings.History(club);
        var change = history.Count > 1 ? club.ERS - history[^2].Points : 0;
        panel.Numbers((place == 0 ? "-" : $"#{place}", "place"), ($"{club.ERS:N0}", "points"),
            (new($"{change:+#,0;-#,0;0}", change > 0 ? Tone.Good : change < 0 ? Tone.Bad : Tone.Normal), "this month"));
        var places = _graph.Value == Graph.Place;
        panel.Graph(history.Select((h, i) => (i % 2 == (history.Count - 1) % 2 ? $"{h.Month:MMM}" : "", (double)(places ? h.Place : h.Points))).ToList(), v => places ? $"#{v:0}" : $"{v:N0}", lowIsBest: places, height: _around.Value ? 230f : 90f,
            others: _around.Value && place > 0 ? Neighbours().Select(t => (t.Id, (IReadOnlyList<double>)Rankings.History(t).Select(h => (double)(places ? h.Place : h.Points)).ToList())) : null, team: club.Id);
        if (place == 0) return;

        panel.Table(new("", 60f), new("", 44f), new(""), new("", 120f, Right: true));
        if (!_around.Value && place > 1) Rival(place - 1); // Otherwise they are in the graph already.
        if (!_around.Value && place < table.Count) Rival(place + 1);

        var stage = Array.FindIndex(Stages, s => place <= s.Last);
        if (stage >= 0 && Stages[stage].Last < table.Count)
            panel.Note($"{Stages[stage].Name} of a Major: {club.ERS - table[Stages[stage].Last].ERS:N0} points above {table[Stages[stage].Last].Name}, the first team below the line.");
        var next = stage < 0 ? Stages.Length - 1 : stage - 1;
        if (next >= 0 && Stages[next].Last <= table.Count)
            panel.Note($"{Stages[next].Name}: {table[Stages[next].Last - 1].ERS - club.ERS + 1:N0} more points to pass {table[Stages[next].Last - 1].Name}.");

        // As many above as below, or more on one side near the top or bottom.
        IEnumerable<DataTeam> Neighbours() => table.Skip(Math.Clamp(place - 1 - Around / 2, 0, Math.Max(0, table.Count - Around - 1))).Take(Around + 1).Where(t => t.Id != club.Id);

        void Rival(int at)
        {
            var (team, gap) = (table[at - 1], table[at - 1].ERS - club.ERS);
            panel.Row(new Cell[] { new($"#{at}", Tone.Soft), Cell.Team(team.Id), team.Name, new(gap == 0 ? "level" : gap > 0 ? $"{gap:N0} ahead" : $"{-gap:N0} behind", Tone.Soft) }, onClick: () => GamePages.OpenTeam(team));
        }
    }
}
