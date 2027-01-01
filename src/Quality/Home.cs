using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>Extra panels on the game's Home page.</summary>
internal sealed class Home
{
    private const int FullMaps = 20, TopPlayers = 10, NextEvents = 6;

    // On an arranged Home the lists scroll. One with fewer top players than this says who counts.
    private const int MostRows = 20, FewRows = 10;

    // About two best of threes. One good match shouldn't be enough.
    private const int WeekDays = 7, WeekMaps = 5;

    // The last place in each stage of a Major, as the game's own ranking on Home shows them.
    private static (string Name, int Last)[] Stages => new[] { (T("Stage 3"), 8), (T("Stage 2"), 16), (T("Stage 1"), 32) };

    public enum Graph { Place, Points }

    // Home as it is before a player has moved anything.
    private const string StartLayout = "game.organization=1/1/1/M, eskimodev.quality.squad=1/1/3/M, game.featured=1/2/1/S, game.today=1/2/2/M, game.results=1/2/4/S, game.ranking=1/3/1/M, eskimodev.quality.top=1/3/3/M";

    private readonly ConfigEntry<string> _layout;
    private readonly ConfigEntry<bool> _on, _arranged, _top, _ranking, _squad, _squadFirst, _graphOpen, _maps, _season, _week, _events;
    private const int Around = 10;
    private readonly ConfigEntry<Graph> _graph;
    private readonly ConfigEntry<bool> _around;
    private readonly ErsHistory _history;
    private readonly ComingUp _coming;
    private readonly LoanWatch _loans;
    private readonly Runway _runway;

    /// <param name="isNew">A player who hasn't had Quality before.</param>
    internal Home(ConfigFile file, ErsHistory history, bool isNew)
    {
        _history = history;
        const string s = "Home";
        _on = file.Bind(s, "Enabled", true, "Adds panels to the Home page.");
        // Whoever updates keeps the panels they had: without a layout of their own, those go on the second page.
        var isUpdate = !isNew && !File.ReadLines(file.ConfigFilePath).Any(line => line.StartsWith("Arranged = "));
        _arranged = file.Bind(s, "Arranged", true, "Home with fixed places that you arrange yourself.");
        _layout = file.Bind(s, "Layout", StartLayout, "Which panel is where on a Home you arrange yourself: page, column, place and size. Empty is the layout to start with, and the other panels that are on.");
        if (isUpdate) _layout.Value = "";
        _season = file.Bind(s, "Season", true, "Your season in numbers.");
        _squad = file.Bind(s, "SquadRatings", true, "Your players' ratings this season.");
        _squadFirst = file.Bind(s, "SquadRatingsInPlace", false, "Shows the squad ratings instead of the game's Organization part, with the same lines.");
        _maps = file.Bind(s, "Maps", true, "How often you win on each map.");
        _top = file.Bind(s, "TopPlayers", true, "The best players of the season.");
        _week = file.Bind(s, "PlayerOfTheWeek", false, "The player with the best rating of the last seven days.");
        _events = file.Bind(s, "NextEvents", false, "The next big tournaments and your own, with the days to go.");
        _ranking = file.Bind(s, "Ranking", true, "Your place in the ranking, over time and compared with the Major stages.");
        _graphOpen = file.Bind(s, "RankingGraphOpen", false, "Whether the tab with the graph of your ranking was open last.");
        _graph = file.Bind(s, "RankingGraph", Graph.Place, "What the graph of your ranking shows.");
        _around = file.Bind(s, "RankingRivals", true, "Adds the ten teams around you to the graph of your ranking.");
        _coming = new(file, s);
        _loans = new(file, s, WatchesLoans);
        _runway = new(file, s);
        file.SettingChanged += (_, change) => { if (change.ChangedSetting.Definition.Section == s && change.ChangedSetting != _graphOpen) HomePanels.Refresh(); };

        bool IsShown(ConfigEntry<bool> option) => _on.Value && option.Value && GlobalValues.DataTeam != null;
        void Add(string id, string title, HomeColumn column, HomeSize[] sizes, ConfigEntry<bool> option, Action<Panel, HomeSize?> draw, int order) =>
            HomePanels.Add(Plugin.Id, id, title, column, sizes, () => IsShown(option), draw, order: order);
        HomeSize[] small = { HomeSize.Small }, medium = { HomeSize.Medium }, both = { HomeSize.Small, HomeSize.Medium };
        HomePanels.Arrange(Plugin.Id, () => IsArranged, () => _layout.Value, layout => _layout.Value = layout, StartLayout, turnOff: () => _arranged.Value = false);
        MvpHome.Register();
        PageButtons.Add(Plugin.Id, "home", T("Edit Home"), HomePanels.Edit, () => HomePanels.CanEdit, ButtonColor.Cyan);
        HomePanels.Add(Plugin.Id, "coming", T("Coming Up"), HomeColumn.Middle, both, () => IsShown(_coming.On), _coming.Draw, _coming.State, -1);
        Add("season", T("Season"), HomeColumn.Left, small, _season, DrawSeason, 0);
        HomePanels.AddInsteadOfOrganization(Plugin.Id, "squad", T("Squad Ratings"), medium, () => IsShown(_squad), () => _squadFirst.Value, DrawSquad, 1);
        // An arranged Home keeps its place without loans too. The player's first change saves what is there, and would leave it out for good.
        HomePanels.Add(Plugin.Id, "loans", T("Loan Watch"), HomeColumn.Left, both, () => IsShown(_loans.On) && (IsArranged || _loans.HasLoans), _loans.Draw, _loans.State, 1);
        DayAdvance.After(Plugin.Id, () => { if (WatchesLoans() && GlobalValues.DataTeam != null) _loans.Look(); });
        Add("maps", T("Maps"), HomeColumn.Left, both, _maps, DrawMaps, 2);
        HomePanels.Add(Plugin.Id, "money", T("How Long the Money Lasts"), HomeColumn.Left, small, () => IsShown(_runway.On), _runway.Draw, _runway.State, 3);
        Add("top", T("Top Players"), HomeColumn.Middle, both, _top, DrawTop, 0);
        Add("week", T("Player of the Week"), HomeColumn.Middle, small, _week, DrawWeek, 1);
        Add("events", T("Next Events"), HomeColumn.Middle, both, _events, DrawEvents, 2);
        HomePanels.AddRankingTab(Plugin.Id, T("Graph"), () => IsArranged ? GlobalValues.DataTeam != null : IsShown(_ranking), () => _graphOpen.Value, open => _graphOpen.Value = open, DrawRanking);
    }

    private bool IsArranged => _on.Value && _arranged.Value;
    private bool HasSwitches => _on.Value && !_arranged.Value;

    // On an arranged Home the layout says which panels are there. Until the player has changed it, a panel that was on is still on.
    private bool WatchesLoans() => IsArranged && _layout.Value != "" ? _layout.Value.Contains($"{Plugin.Id}.loans=") : _on.Value && _loans.On.Value;

    /// <summary>The titles of a table. The smallest size has no room for them, and a table without titles has no line for them.</summary>
    internal static string Title(HomeSize? size, string title) => size == HomeSize.Small ? "" : title;

    /// <summary>How high a panel can be. There is no limit where Home isn't arranged.</summary>
    internal static float Room(HomeSize? size) => size is { } place ? HomePanels.Room(place) : float.MaxValue;

    internal void AddPage() => ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Home"))
        .Group(() => _on.Value, page => page.Toggle(T("Arrange Home yourself"), _arranged, T("Every part of Home gets a fixed place. You choose which panels are there, where they are and how large. Off puts Quality's panels between the game's own parts, and you switch each one on or off here.")).Resets(_layout))
        .Group(() => IsArranged && GamePages.IsOpen, page => page.Button(T("Panels and their places"), T("Edit Home"), HomePanels.Edit, T("Opens Home, where you drag the panels to their places. The same button is at the top of Home.")))
        .Note(T("Adds panels to the Home page, next to the game's own ones."))
        .Toggle(T("Extra panels"), _on)
        .Group(() => HasSwitches, page => page
            .Toggle(T("Season"), _season, T("Maps won, tournaments, playoffs and titles this year."))
            .Toggle(T("Squad ratings"), _squad, T("Your five players this year, in every tournament.")))
        .Group(() => HasSwitches && _squad.Value, page => page.Toggle(T("   Squad ratings instead of the squad pictures"), _squadFirst, T("Puts them at the top, in place of the game's Organization. Its lines about training, your players and the club stay, and a coloured mark beside a player means the same as the ring around the picture.")))
        .Group(() => HasSwitches, page => page
            .Toggle(T("Maps"), _maps, T("How often you win on each map this year."))
            .Toggle(T("Top players"), _top, T($"The best {TopPlayers} players this year. Counts only tier 1 tournaments and Majors, and players with at least {FullMaps} maps."))
            .Toggle(T("Player of the week"), _week, T($"The best EMTV rating of the last {WeekDays} days, from at least {WeekMaps} maps. Every tournament counts, but no qualifiers or scrims."))
            .Toggle(T("Next events"), _events, T($"The next {NextEvents} tournaments and the days until they start. Shows Majors, tier 1, and any that your main team or academy is in."))
            .Toggle(T("Your ranking"), _ranking, T("Your place and points over time, and how far you are from the Major stages. With \"Teams around you\" off, it also lists who is just above and below you.")))
        .Group(() => IsArranged, page => page.Header(T("Your ranking")))
        .Group(() => IsArranged || _on.Value && _ranking.Value, page => page.EnumChoice(T("   Graph"), _graph, g => g == Graph.Place ? T("Place") : T("Points")).Toggle(T("   Teams around you"), _around, T($"Shows the {Around} teams closest to you in the ranking in the graph, with their logos.")).Resets(_graphOpen))
        .Group(() => IsArranged, page => page.Header(T("Coming up")))
        .Group(() => HasSwitches, page => page.Toggle(T("Coming up"), _coming.On, T("Contracts, loans and promises that run out, and your next tournaments, soonest first. Click a row to open its page.")))
        .Group(() => IsArranged || _on.Value && _coming.On.Value, _coming.AddRows)
        .Group(() => HasSwitches, page => page.Toggle(T("Loan watch"), _loans.On, T("Your players on loan at other clubs and the ones you have on loan: matches, EMTV rating and change in skills since the loan began. For loans that are already running, it counts from the first day this is on. Hidden while there are none."))
            .Toggle(T("How long the money lasts"), _runway.On, T("For how many months each budget covers its fixed monthly costs, which are the wages of both teams. Not counted: prizes, sponsors and other income, transfer and loan fees, travel, fines, the shop, and signings or raises still to come.")));

    internal static DateTime Today => new(GlobalValues.CurrentDate.Ticks);
    private static DateTime NewYear => new(Today.Year, 1, 1);

    // Two panels show parts of the same thing.
    private static (IntPtr Club, long Day, int Matches) _seasonFor;
    private static TeamStats? _teamSeason;

    private static TeamStats TeamSeason()
    {
        // By object, not by id: the same career loaded again can have other results by the same day.
        var now = (GlobalValues.DataTeam.Pointer, GlobalValues.CurrentDate.Date.Ticks, TeamStatsDatabase.Get(GlobalValues.TeamId)?.OverAll?._matchHistory?.Count ?? 0);
        if (_teamSeason == null || now != _seasonFor) (_seasonFor, _teamSeason) = (now, TeamStats.InTournaments(GlobalValues.TeamId, NewYear, Today));
        return _teamSeason;
    }

    private static void DrawSeason(Panel panel, HomeSize? size)
    {
        const float height = 66f; // Of the numbers.
        var season = TeamSeason();
        if (size is { } place) panel.Space((HomePanels.Room(place) - height) / 2f);
        panel.Numbers(
            (season.MapsPlayed == 0 ? "-" : T($"{(double)season.MapsWon / season.MapsPlayed:P0}"), T("maps won")),
            ($"{season.Tournaments}", T(season.Tournaments, "event", "events")),
            ($"{season.Playoffs}", T(season.Playoffs, "playoff", "playoffs")),
            ($"{season.Titles}", T(season.Titles, "title", "titles")));
    }

    private static void DrawSquad(Panel panel, HomeSize? size)
    {
        panel.Table(new("", 44f), new(""), new(T("Maps"), 60f, Right: true), new(T("K/D"), 70f, Right: true), new(T("ADR"), 70f, Right: true), new(T("Rating"), 76f, Right: true));
        var squad = new List<(DataPlayer, PlayerStats Stats)>();
        foreach (var player in GlobalValues.DataTeam.GetMainSquadPlayers()) squad.Add((player, Ratings.InTournaments(player, NewYear, Today)));
        foreach (var (player, s) in squad.OrderByDescending(p => p.Stats.Rating).Take(size == null ? squad.Count : 5))
        {
            panel.Row(s.Maps == 0
                ? new Cell[] { Cell.Portrait(player.Id), player.Nick, new("0", Tone.Soft), new("-", Tone.Soft), new("-", Tone.Soft), new("-", Tone.Soft) }
                : new Cell[] { Cell.Portrait(player.Id), player.Nick, $"{s.Maps}", T($"{(double)s.Kills / Math.Max(1, s.Deaths):0.00}"), T($"{s.DamagePerRound:0}"), Cell.Rating(s.Rating) }, onClick: () => GamePages.OpenPlayer(player));
        }
        if (size == null) return;
        panel.Space();
        DrawSeason(panel, null);
    }

    private static void DrawMaps(Panel panel, HomeSize? size)
    {
        const float step = 32f, gap = 6f; // From one bar to the next, and between them.
        var maps = TeamSeason().Maps;
        if (maps.Count == 0) panel.Note(T("No maps played this year yet."));
        else if (maps.Count * step - gap > Room(size)) panel.Scroll(Room(size), Bars);
        else Bars(panel);

        void Bars(Panel on) => on.Bars(maps.OrderByDescending(m => (double)m.Won / m.Played).Select(m => ($"{m.Map}", (double)m.Won / m.Played, T($"{(double)m.Won / m.Played:P0} of {m.Played}"))));
    }

    private static void DrawTop(Panel panel, HomeSize? size)
    {
        // Someone who has retired since may be gone from the game's list.
        var best = Ratings.InTournaments(NewYear, Today, t => t.Tier is TournamentType.Major or TournamentType.T1)
            .Where(p => p.Value.Maps >= FullMaps).OrderByDescending(p => p.Value.Rating).Select(p => (Player: DataPlayers.Get(p.Key), Stats: p.Value))
            .Where(p => p.Player != null).Take(size == null ? TopPlayers : MostRows).ToList();
        if (best.Count == 0)
        {
            panel.Note(T($"Nobody has played {FullMaps} maps in tier 1 tournaments and Majors this year yet."));
            return;
        }
        var columns = new Column[] { new("", 34f), new("", 44f), new(""), new(Title(size, T("Maps")), 60f, Right: true), new(Title(size, T("K/D")), 70f, Right: true), new(Title(size, T("Rating")), 76f, Right: true) };
        panel.ScrollingTable(Room(size), columns, best.Count, (rows, at) =>
        {
            var (player, s) = best[at];
            var team = string.IsNullOrEmpty(player.TeamId) ? "" : (Cell)Cell.Team(player.TeamId);
            rows.Row(new[] { new($"{at + 1}", Tone.Soft), team, player.Nick, $"{s.Maps}", T($"{(double)s.Kills / Math.Max(1, s.Deaths):0.00}"), Cell.Rating(s.Rating) },
                own: player.TeamId == GlobalValues.TeamId, onClick: () => GamePages.OpenPlayer(player));
        }, size != null && best.Count < FewRows ? T($"Players with at least {FullMaps} maps in tier 1 tournaments and Majors this year.") : "");
    }

    private static void DrawWeek(Panel panel, HomeSize? size)
    {
        if (Ratings.InLastDays(WeekDays - 1) is not { } players)
        {
            panel.Note(T("Still reading the last matches."));
            return;
        }
        // Someone who has retired since may be gone from the game's list.
        var best = players.Where(p => p.Value.Maps >= WeekMaps).OrderByDescending(p => p.Value.Rating).ThenByDescending(p => p.Value.Maps)
            .Select(p => (Player: DataPlayers.Get(p.Key), Stats: p.Value)).FirstOrDefault(p => p.Player != null);
        if (best.Player is not { } player)
        {
            panel.Note(T($"Nobody has played {WeekMaps} maps in the last {WeekDays} days."));
            return;
        }
        var s = best.Stats;
        panel.Table(new("", 44f), new(""), new("", 44f));
        panel.Row(new[] { Cell.Player(player.Id), player.Nick, string.IsNullOrEmpty(player.TeamId) ? "" : Cell.Team(player.TeamId) },
            own: player.TeamId == GlobalValues.TeamId, onClick: () => GamePages.OpenPlayer(player));
        panel.Space().Numbers((Cell.Rating(s.Rating), T("EMTV rating")), ($"{s.Maps}", T("maps")), (T($"{(double)s.Kills / Math.Max(1, s.Deaths):0.00}"), T("K/D")), (T($"{s.DamagePerRound:0}"), T("ADR")));
        if (size == null) panel.Note(T($"The best EMTV rating of the last {WeekDays} days, from at least {WeekMaps} maps. Every tournament counts, but no qualifiers or scrims."));
    }

    /// <summary>Tournaments that are still to start. Own means the main team or the academy is in it.</summary>
    internal static IEnumerable<(DataTournament Event, DateTime Start, bool Own)> NotStarted() =>
        Invitations.Scheduled.Where(t => t.State is not (TournamentState.InProgress or TournamentState.Finished))
            .Select(t => (Event: t, Start: new DateTime(t.DateStart.Ticks).Date, Own: t.IsParticipant || t.IsAcademyParticipant))
            .Where(t => t.Start >= Today.Date);

    private static void DrawEvents(Panel panel, HomeSize? size)
    {
        var next = NotStarted().Where(t => t.Own || Seasons.IsBig(t.Event))
            .Select(t => (Logo: string.IsNullOrEmpty(t.Event.LogoKey) ? "" : Cell.TournamentLogo(t.Event.LogoKey), t.Event.Name, t.Start, t.Own, Open: (Action)(() => GamePages.OpenTournament(t.Event))))
            .Concat(CupLists.Between(Today.Date, Today.Date.AddDays(120)).Where(e => e.First >= Today.Date && !e.IsOver(Today.Date))
                .Select(e => (Logo: CupLists.LogoOf(e.Event), e.Name, Start: e.First, Own: e.Cup is { Coach.Length: > 0 }, Open: (Action)e.Open)))
            .OrderBy(t => t.Start).Take(size == null ? NextEvents : MostRows).ToList();
        if (next.Count == 0)
        {
            panel.Note(T("No big tournament is scheduled for the rest of the year."));
            return;
        }
        panel.ScrollingTable(Room(size), new Column[] { new("", 44f), new(""), new(Title(size, T("Starts")), 80f), new("", 90f, Right: true) }, next.Count, (rows, at) =>
        {
            var (logo, name, start, own, open) = next[at];
            rows.Row(new Cell[] { logo, name, new(T($"{start:d MMM}"), Tone.Soft), ComingUp.DaysLeft((start - Today.Date).Days) }, own, open);
        });
    }

    private void DrawRanking(Panel panel, float extra)
    {
        var club = GlobalValues.DataTeam;
        var table = new List<DataTeam>();
        foreach (var team in DataTeams.ERSTable()) table.Add(team);
        var place = table.FindIndex(t => t.Id == club.Id) + 1;
        var history = Rankings.History(club);
        var change = history.Count > 1 ? club.ERS - history[^2].Points : 0;
        panel.Numbers((place == 0 ? "-" : $"#{place}", T("place")), (T($"{club.ERS:N0}"), T("points")),
            (new(T($"{change:+#,0;-#,0;0}"), change > 0 ? Tone.Good : change < 0 ? Tone.Bad : Tone.Normal), T("this month")));
        var places = _graph.Value == Graph.Place;
        panel.Graph(history.Select((h, i) => (i % 2 == (history.Count - 1) % 2 ? T($"{h.Month:MMM}") : "", (double)(places ? h.Place : h.Points))).ToList(), v => places ? T($"#{v:0}") : T($"{v:N0}"), lowIsBest: places, height: (_around.Value && !IsArranged ? 230f : 90f) + extra,
            others: _around.Value && place > 0 ? Neighbours().Select(t => (t.Id, Line(t))) : null, team: club.Id);
        if (IsArranged) return; // Its place can be low, and the graph uses all of it.
        if (_history.IsOn) panel.Buttons((ErsHistory.Button, () => _history.Open(club)));
        if (place == 0) return;

        panel.Table(new("", 60f), new("", 44f), new(""), new("", 120f, Right: true));
        if (!_around.Value && place > 1) Rival(place - 1); // Otherwise they are in the graph already.
        if (!_around.Value && place < table.Count) Rival(place + 1);

        if (place == 1)
        {
            // There is nobody above, and the line for a Major is far away.
            if (table.Count > 1) {
                var ahead = club.ERS - table[1].ERS;
                panel.Note(T(ahead, $"First in the world, 1 point ahead of {table[1].Name} in second place.", $"First in the world, {ahead:N0} points ahead of {table[1].Name} in second place."));
            }
            return;
        }

        var stages = Stages;
        var at = Array.FindIndex(stages, s => place <= s.Last);
        if (at >= 0 && stages[at].Last < table.Count)
        {
            var (stage, below) = (stages[at].Name, table[stages[at].Last]);
            var above = club.ERS - below.ERS;
            panel.Note(T(above, $"{stage} of a Major: 1 point above {below.Name}, the first team below the line.", $"{stage} of a Major: {above:N0} points above {below.Name}, the first team below the line."));
        }
        var next = at < 0 ? stages.Length - 1 : at - 1;
        if (next >= 0 && stages[next].Last <= table.Count)
        {
            var (stage, last) = (stages[next].Name, table[stages[next].Last - 1]);
            var missing = last.ERS - club.ERS + 1;
            panel.Note(T(missing, $"{stage}: 1 more point to pass {last.Name}.", $"{stage}: {missing:N0} more points to pass {last.Name}."));
        }

        // A team that came from far down would flatten all the other lines, so its own starts where it came near.
        IReadOnlyList<double> Line(DataTeam team)
        {
            const int near = 20;
            var line = Rankings.History(team).Select(h => (double)(places ? h.Place : h.Points)).ToList();
            if (!places) return line;
            var lowest = Math.Max(history.Max(h => h.Place), place + Around) + near;
            return line.Skip(Math.Min(line.FindLastIndex(at => at > lowest) + 1, Math.Max(0, line.Count - 2))).ToList();
        }

        // As many above as below, or more on one side near the top or bottom.
        IEnumerable<DataTeam> Neighbours() => table.Skip(Math.Clamp(place - 1 - Around / 2, 0, Math.Max(0, table.Count - Around - 1))).Take(Around + 1).Where(t => t.Id != club.Id);

        void Rival(int at)
        {
            var (team, gap) = (table[at - 1], table[at - 1].ERS - club.ERS);
            panel.Row(new Cell[] { new($"#{at}", Tone.Soft), Cell.Team(team.Id), team.Name, new(gap == 0 ? T("level") : gap > 0 ? T($"{gap:N0} ahead") : T($"{-gap:N0} behind"), Tone.Soft) }, onClick: () => GamePages.OpenTeam(team));
        }
    }
}
