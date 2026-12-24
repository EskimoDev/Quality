using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;
using static Quality.Averages;

namespace Quality;

/// <summary>Players and teams with filters, in place of the game's own Statistics page. It only reads.</summary>
internal sealed class StatisticsPage
{
    private const int PlayersTab = 1, TeamsTab = 2, CompareTab = 3;
    private const int Top = 10, MostFound = 5;
    private const int FirstNumber = 5, PlayerRating = 14, TeamRating = 10; // Columns of the two long lists.
    private const float Picture = 44f;
    private static readonly int[] Ages = { int.MaxValue, 21, 18 };

    private static string[] Tabs => new[] { T("Overview"), T("Players"), T("Teams"), T("Compare") };

    /// <summary>The numbers in the list of players. All but the first two also have a leader on the overview.</summary>
    private static (string Title, float Width, StatNumber Number)[] Numbers => new[]
    {
        (T("Won"), 60f, StatNumber.MapsWon), (T("K/D"), 56f, StatNumber.KillsToDeaths), (T("KPR"), 56f, StatNumber.Kills), (T("ADR"), 56f, StatNumber.Damage), (T("KAST"), 60f, StatNumber.Kast),
        (T("HS"), 56f, StatNumber.Headshots), (T("Opening"), 76f, StatNumber.OpeningDuels), (T("Clutches"), 76f, StatNumber.Clutches), (T("AWP"), 60f, StatNumber.AwpKills),
    };
    private const int WithoutLeader = 2;

    /// <param name="Team">The one they last played for in these tournaments, if it still exists.</param>
    private sealed record Person(DataPlayer Player, PlayerLine Line, DataTeam? Team)
    {
        internal bool IsOwn => DataTeam.IsOwnedByUser(Player.TeamId);
    }

    private sealed record Squad(DataTeam Team, TeamLine Line, Tally Maps);

    private readonly ConfigEntry<bool> _on;
    private readonly TeamPage _teamPage;
    private readonly StatFilters _filters = new(EventTiers.Big);
    private int _tab, _role, _age;
    private LongTable _players = By(PlayerRating), _teams = By(TeamRating);
    private string? _player, _team; // The selected ones, or null for the first in the list.
    private string?[] _pair = new string?[2]; // Those to compare, or null for the best.
    private string[] _find = { "", "" };
    private int _next; // The side the button Compare fills.

    // Best rating first.
    private StatsAnswer? _countedFor;
    private List<Person> _people = new();
    private List<Squad> _squads = new();
    private List<int> _playerMaps = new(), _teamMaps = new();

    // The rows of the two long lists, kept while everything in them is the same.
    private sealed record ListedFor(StatsAnswer Answer, int Needed, int Role, int Age, long Day, string Language);
    private (ListedFor For, List<Person> Listed, List<LongRow> Rows)? _playerRows;
    private (ListedFor For, List<Squad> Listed, List<LongRow> Rows)? _teamRows;

    private FilledPart? _part;
    private Func<int, bool>? _again; // Draws one side of an open list again.

    internal StatisticsPage(ConfigFile file, TeamPage teamPage)
    {
        _teamPage = teamPage;
        _on = file.Bind("Ratings", "StatisticsPage", true, "Replaces the game's Statistics page with one that has filters, leaders and a comparison of two players.");
        GameParts.Fill(Plugin.Id, GamePart.Statistics, () => _on.Value, Draw);
        _on.SettingChanged += (_, _) => GameParts.Refresh();
        GameEvents.CareerOpened += Reset;
        // Someone else may be marked as the club's own.
        GameEvents.Signed += _ => (_playerRows, _teamRows) = (null, null);
        GameEvents.Left += _ =>
        {
            _playerRows = null;
            Refresh(); // Unlike a signing, this doesn't draw the page again by itself.
        };
    }

    internal void AddRow() => ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Ratings"))
        .Toggle(T("New Statistics page"), _on, T("The best players and teams by kind of tournament and time, the leaders in each number, and two players side by side. Turn it off to get the game's own page back."));

    private static LongTable By(int column) => new() { Sorting = new(column, down: true) };

    private void Reset()
    {
        (_tab, _role, _age, _next) = (0, 0, 0, 0);
        (_players, _teams, _player, _team) = (By(PlayerRating), By(TeamRating), null, null);
        (_pair, _find) = (new string?[2], new[] { "", "" });
        (_countedFor, _people, _squads) = (null, new(), new());
        (_playerRows, _teamRows) = (null, null);
    }

    private void Draw(FilledPart part, Panel panel)
    {
        (_part, _again) = (part, null);
        var answer = Statistics.In(_filters.Question);
        Count(answer);

        panel.Tabs(Tabs, _tab, Open);
        DrawFilters(panel, _tab == TeamsTab ? _teamMaps : _playerMaps);
        if (Statistics.IsReading) panel.Note(T("Older tournaments are still being added up, so the numbers will change."));

        var needed = _filters.Needed(_playerMaps);
        switch (_tab)
        {
            case PlayersTab: DrawPlayers(part, panel, answer, needed); break;
            case TeamsTab: DrawTeams(part, panel, answer, _filters.Needed(_teamMaps)); break;
            case CompareTab: DrawCompare(panel, answer, needed); break;
            default: DrawOverview(panel, answer, needed, _filters.Needed(_teamMaps)); break;
        }
    }

    private void Refresh() => _part?.Refresh();

    private void Open(int tab)
    {
        _tab = tab;
        Refresh();
    }

    private void DrawFilters(Panel panel, List<int> maps)
    {
        var lists = new[] { _filters.Events(T("Events")), _filters.Time(T("Time")), _filters.Places(T("LAN or online")), _filters.Enough(T("At least"), maps) }.ToList();
        if (_tab == PlayersTab)
        {
            lists.Add((T("Role"), new[] { T("Everyone"), T("AWPers"), T("Riflers"), T("In-game leaders") }, _role, at => _role = at));
            lists.Add((T("Age"), new[] { T("Any age"), T("21 or younger"), T("18 or younger") }, _age, at => _age = at));
        }
        panel.Dropdowns(lists.Select(list => (list.Label, list.Choices, list.Current, (Action<int>)(at =>
        {
            list.Pick(at);
            _players.Page = _teams.Page = 1;
            Refresh();
        }))).ToArray());
    }

    /// <summary>Finds everyone in the game's lists. Kept while the answer is the same, because the game logs each one it doesn't have any more.</summary>
    private void Count(StatsAnswer answer)
    {
        if (ReferenceEquals(answer, _countedFor)) return;
        var known = new Dictionary<string, DataTeam?>();
        _squads = answer.Teams.Select(t => TeamOf(t.Key) is { } team ? new Squad(team, t.Value, t.Value.Maps) : null).OfType<Squad>().OrderByDescending(s => s.Line.Players.Rating).ToList();
        _people = answer.Players.Select(p => DataPlayers.Get(p.Key) is { } player ? new Person(player, p.Value, TeamOf(p.Value.TeamId)) : null).OfType<Person>()
            .OrderByDescending(p => p.Line.Stats.Rating).ToList();
        (_playerMaps, _teamMaps) = (answer.Players.Values.Select(l => l.Stats.Maps).ToList(), answer.Teams.Values.Select(t => t.Maps.Played).ToList());
        _countedFor = answer;

        DataTeam? TeamOf(string? id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (!known.TryGetValue(id, out var team)) known[id] = team = DataTeams.Get(id);
            return team;
        }
    }

    private List<Person> Regulars(int needed) => _people.Where(p => p.Line.Stats.Maps >= needed).ToList();

    /// <summary>Says why there is nothing to see. While older tournaments are missing, the page has said that already.</summary>
    private static bool IsEmpty(Panel panel, int found, string why)
    {
        if (found == 0 && !Statistics.IsReading) panel.Note(why);
        return found == 0;
    }

    private static string Nobody(int needed) => T(needed, "Nobody has played in these tournaments. Pick more events or a longer time.",
        $"Nobody has played {needed} maps in these tournaments. Pick more events, a longer time or fewer maps.");

    private static string NoTeam(int needed) => T(needed, "No team has played in these tournaments. Pick more events or a longer time.",
        $"No team has played {needed} maps in these tournaments. Pick more events, a longer time or fewer maps.");

    private static Cell Logo(Person person) => person.Team is { } team ? Cell.Team(team.Id) : "";

    private static Cell Share(Tally tally) => tally.Share is { } share ? new(Percent(share)) { Number = share } : new("-", Tone.Soft);

    private static Cell Written(StatNumber number, PlayerLine line) => number.Of(line) is { } value ? new(number.Write(value)) { Number = value } : new("-", Tone.Soft);

    private void DrawOverview(Panel panel, StatsAnswer answer, int needed, int teamNeeded)
    {
        var people = Regulars(needed);
        if (IsEmpty(panel, people.Count, Nobody(needed))) return;
        var squads = _squads.Where(s => s.Maps.Played >= teamNeeded).Take(Top).ToList();

        panel.Columns((1f, left =>
        {
            left.Table(new("", Picture), new("", Picture), new(T("Top players")), new("", Picture), new(T("Maps"), 80f, Right: true), new(T("Rating"), 90f, Right: true));
            foreach (var (person, at) in people.Take(Top).Select((p, i) => (p, i + 1)))
                left.Row(new Cell[] { $"{at}", Cell.Player(person.Player.Id), person.Player.Nick, Logo(person), $"{person.Line.Stats.Maps}", Cell.Rating(person.Line.Stats.Rating) },
                    person.IsOwn, () => GamePages.OpenPlayerStatistics(person.Player));
        }), (1f, right =>
        {
            if (IsEmpty(right, squads.Count, NoTeam(teamNeeded))) return;
            right.Table(new("", Picture), new("", Picture), new(T("Top teams")), new(T("Maps"), 80f, Right: true), new(T("Won"), 80f, Right: true), new(T("Rating"), 90f, Right: true));
            foreach (var (squad, at) in squads.Select((s, i) => (s, i + 1)))
                right.Row(new Cell[] { $"{at}", Cell.Team(squad.Team.Id), squad.Team.Name, $"{squad.Maps.Played}", Share(squad.Maps), Cell.Rating(squad.Line.Players.Rating) },
                    DataTeam.IsOwnedByUser(squad.Team), () => { (_team, _teams) = (squad.Team.Id, By(TeamRating)); Open(TeamsTab); });
        }));

        DrawLeaders(panel, people);
        panel.Note(T($"Counted here: {answer.Events:N0} tournaments, {answer.Maps:N0} maps, {people.Count:N0} players with enough maps. Qualifiers and scrims are left out."));
    }

    private void DrawLeaders(Panel panel, List<Person> people)
    {
        var leaders = new List<(Cell, string, string, string, Action?)>();
        foreach (var (number, column) in Numbers.Select((n, i) => (n.Number, FirstNumber + i)).Skip(WithoutLeader))
            if (people.Where(p => number.Of(p.Line) > 0).MaxBy(p => number.Of(p.Line)) is { } best) Add(best, number, number.Label, column, age: 0);
        if (people.FirstOrDefault(p => p.Player.Age <= Ages[1]) is { } young) Add(young, StatNumber.Rating, T("Best aged 21 or younger"), PlayerRating, age: 1);

        panel.Table(new Column(T("Leaders"))).Space();
        panel.Tiles(leaders);

        void Add(Person person, StatNumber number, string label, int column, int age) => leaders.Add((Cell.Player(person.Player.Id), label, person.Player.Nick, number.Text(person.Line), () =>
        {
            (_players, _player, _role, _age) = (By(column), person.Player.Id, 0, age);
            Open(PlayersTab);
        }));
    }

    /// <summary>How many rows of a long list fit without scrolling the page.</summary>
    private static int RowsIn(FilledPart part)
    {
        const float around = 270f, note = 32f, row = 40f; // The tabs, filters, search box, titles and page numbers.
        return Math.Clamp((int)((part.Height - around - (Statistics.IsReading ? note : 0f)) / row), 8, 17);
    }

    private void DrawPlayers(FilledPart part, Panel panel, StatsAnswer answer, int needed)
    {
        var numbers = Numbers;
        var now = Now(answer, needed, _role, _age);
        if (_playerRows?.For != now)
        {
            var found = Regulars(needed).Where(p => HasRole(p.Player) && p.Player.Age <= Ages[_age]).ToList();
            _playerRows = (now, found, found.Select((person, i) => new LongRow(
                new Cell[] { $"{i + 1}", Cell.Player(person.Player.Id), person.Player.Nick, Logo(person), $"{person.Line.Stats.Maps}" }
                    .Concat(numbers.Select(n => Written(n.Number, person.Line))).Append(Cell.Rating(person.Line.Stats.Rating)).ToArray(),
                person.Player.Nick ?? "", person.IsOwn, OnClick: () => { _player = person.Player.Id; ShowChosen(); })).ToList());
        }
        var (_, listed, rows) = _playerRows.Value;
        if (listed.Count == 0)
        {
            if (!IsEmpty(panel, Regulars(needed).Count, Nobody(needed)))
                IsEmpty(panel, 0, T("Nobody with this role and age has enough maps. Pick another role or age, more events or fewer maps."));
            return;
        }

        var columns = new List<Column> { new("", Picture), new("", Picture), new(T("Player")), new("", Picture), new(T("Maps"), 60f, Right: true) };
        columns.AddRange(numbers.Select(n => new Column(n.Title, n.Width, Right: true)));
        columns.Add(new(T("Rating"), 76f, Right: true));

        panel.Columns(new (float, Action<Panel>)[]
        {
            (2.1f, left => left.LongTable(_players, columns, rows, RowsIn(part), T(listed.Count, "1 player", $"{listed.Count} players"), search: true)),
            (1f, right =>
            {
                var at = Math.Max(0, listed.FindIndex(p => p.Player.Id == _player));
                _players.Marked = rows[at];
                DrawPlayer(right, listed[at], StatCrowd.Of(answer, needed), needed);
            }),
        }, out _again);
    }

    /// <summary>What everything in the rows of a long list depends on.</summary>
    private static ListedFor Now(StatsAnswer answer, int needed, int role = 0, int age = 0) => new(answer, needed, role, age, GlobalValues.CurrentDate.Date.Ticks, Translations.Language);

    /// <summary>After a click on a row, only the right side is about someone else.</summary>
    private void ShowChosen()
    {
        if (_again?.Invoke(1) != true) Refresh();
    }

    private bool HasRole(DataPlayer player) => _role switch
    {
        1 => player.MainRole == PlayerMainRole.AWPer, 2 => player.MainRole == PlayerMainRole.Rifler, 3 => player.IsIGL, _ => true,
    };

    private void DrawPlayer(Panel panel, Person person, StatCrowd crowd, int needed)
    {
        DrawPerson(panel, person);
        panel.StatBars(crowd.Bars(person.Line, StatNumber.Kills, StatNumber.Deaths, StatNumber.Damage, StatNumber.Kast, StatNumber.MultiKills, StatNumber.OpeningDuels, StatNumber.Clutches, StatNumber.Headshots));
        panel.Note(T(needed, "The mark is the average of everyone who played.", $"The mark is the average of everyone with at least {needed} maps."));
        panel.Buttons((T("Player page"), () => GamePages.OpenPlayerStatistics(person.Player)), (T("Compare"), () =>
        {
            if (!_pair.Contains(person.Player.Id)) (_pair[_next], _next) = (person.Player.Id, 1 - _next);
            Open(CompareTab);
        }));
    }

    private static IEnumerable<string> FactsOf(DataPlayer player) => new[] { PlayerCareer.RoleOf(player), T($"Age {player.Age}") }.Where(f => f != "");

    /// <summary>Photo, names, team, role, age, rating and maps, where <see cref="Panel.Profile"/> is too wide.</summary>
    private static void DrawPerson(Panel panel, Person person)
    {
        var player = person.Player;
        panel.Columns((1f, left => left.Photos(new[] { (Cell.Player(player.Id), player.Nick, string.Join("\n", FactsOf(player)), (Action?)null) })), (1f, right =>
        {
            right.Note($"{player.Name} {player.Surname}".Trim());
            if (person.Team is { } team) right.Table(new("", Picture), new("")).Row(new Cell[] { Cell.Team(team.Id), team.Name });
            right.Space().Numbers((Cell.Rating(person.Line.Stats.Rating), T("Rating")), ($"{person.Line.Stats.Maps}", T("maps")));
        }));
    }

    private void DrawTeams(FilledPart part, Panel panel, StatsAnswer answer, int needed)
    {
        var now = Now(answer, needed);
        if (_teamRows?.For != now)
        {
            var found = _squads.Where(s => s.Maps.Played >= needed).ToList();
            _teamRows = (now, found, found.Select((squad, i) => new LongRow(
                new Cell[]
                {
                    $"{i + 1}", Cell.Team(squad.Team.Id), squad.Team.Name, $"{squad.Line.Events}", $"{squad.Maps.Played}", Share(squad.Maps), Share(squad.Line.Attack), Share(squad.Line.Defence), Share(squad.Line.Pistols),
                    $"{squad.Line.Titles}", Cell.Rating(squad.Line.Players.Rating),
                },
                squad.Team.Name ?? "", DataTeam.IsOwnedByUser(squad.Team), OnClick: () => { _team = squad.Team.Id; ShowChosen(); })).ToList());
        }
        var (_, listed, rows) = _teamRows.Value;
        if (IsEmpty(panel, listed.Count, NoTeam(needed))) return;
        var columns = new Column[]
        {
            new("", Picture), new("", Picture), new(T("Team")), new(T("Events"), 80f, Right: true), new(T("Maps"), 70f, Right: true), new(T("Won"), 70f, Right: true), new(T("Attack"), 80f, Right: true),
            new(T("Defence"), 80f, Right: true), new(T("Pistols"), 80f, Right: true), new(T("Titles"), 70f, Right: true), new(T("Rating"), 80f, Right: true),
        };

        panel.Columns(new (float, Action<Panel>)[]
        {
            (2.1f, left => left.LongTable(_teams, columns, rows, RowsIn(part), T(listed.Count, "1 team", $"{listed.Count} teams"), search: true)),
            (1f, right =>
            {
                var at = Math.Max(0, listed.FindIndex(s => s.Team.Id == _team));
                _teams.Marked = rows[at];
                DrawTeam(right, listed[at]);
            }),
        }, out _again);
    }

    private void DrawTeam(Panel panel, Squad squad)
    {
        var place = TeamPage.PlaceOf(squad.Team);
        panel.Columns((1f, left => left.Photos(new[] { (Cell.Team(squad.Team.Id), squad.Team.Name, place > 0 ? T($"World rank #{place}") : T("Not ranked"), (Action?)null) })),
            (1f, right => right.Numbers((Share(squad.Maps), T("maps won"))).Numbers(($"{squad.Line.Titles}", T("titles")))));
        panel.Bars(squad.Line.ByMap.Where(m => m.Value.Played > 0).OrderByDescending(m => m.Value.Played)
            .Select(m => ($"{m.Key}", (double)m.Value.Won / m.Value.Played, T($"{m.Value.Won} of {m.Value.Played}"))));
        panel.Buttons((T("Team page"), () => _teamPage.Open(squad.Team)));
    }

    private void DrawCompare(Panel panel, StatsAnswer answer, int needed)
    {
        if (IsEmpty(panel, _people.Count, Nobody(1))) return;
        // Those with enough maps come first.
        var ranked = _people.OrderBy(p => p.Line.Stats.Maps >= needed ? 0 : 1).ToList();
        var left = Chosen(0) ?? ranked.FirstOrDefault(p => p.IsOwn && p.Player.Id != _pair[1]) ?? ranked.FirstOrDefault(p => p.Player.Id != _pair[1]);
        var right = Chosen(1) ?? ranked.FirstOrDefault(p => !p.IsOwn && p.Player.Id != left?.Player.Id) ?? ranked.FirstOrDefault(p => p.Player.Id != left?.Player.Id);
        // One on each side, with their numbers in between.
        const float side = 260f, between = 964f;
        panel.Columns((side, one => DrawSide(one, 0, left)), (between, middle =>
        {
            if (left != null && right != null) DrawNumbers(middle, left, right, answer, needed);
            else middle.Note(T("Only one player has played in these tournaments. Pick more events or a longer time."));
        }), (side, other => DrawSide(other, 1, right)));

        // Someone the player picked stays, also if they played in none of these tournaments.
        Person? Chosen(int at) => _pair[at] is not { } id ? null : _people.Find(p => p.Player.Id == id)
            ?? (DataPlayers.Get(id) is { } player ? new Person(player, default, string.IsNullOrEmpty(player.TeamId) ? null : DataTeams.Get(player.TeamId)) : null);
    }

    private static void DrawNumbers(Panel panel, Person left, Person right, StatsAnswer answer, int needed)
    {
        var crowd = StatCrowd.Of(answer, needed);
        if (crowd.Count == 0) crowd = StatCrowd.Of(answer, 1);
        var bars = new List<VersusBar>();
        foreach (var number in new[]
        {
            StatNumber.Rating, StatNumber.Kills, StatNumber.Deaths, StatNumber.Damage, StatNumber.Kast, StatNumber.KillsToDeaths, StatNumber.Headshots, StatNumber.OpeningDuels, StatNumber.Clutches,
            StatNumber.AwpKills, StatNumber.MapsWon,
        })
        {
            var (one, other) = (number.Of(left.Line), number.Of(right.Line));
            if (one == null && other == null || crowd.Ends(number) is not { } ends) continue;
            bars.Add(new(number.Label, one ?? ends.Low, other ?? ends.Low, ends.Low, ends.High, number.Text(left.Line), number.Text(right.Line)));
        }
        panel.Versus(bars);

        if (Math.Min(left.Line.Stats.Maps, right.Line.Stats.Maps) < needed)
            panel.Note(T(needed, "Someone here hasn't played in these tournaments.", $"Someone here has fewer than {needed} maps, so these numbers don't mean much yet."));
    }

    /// <summary>One of the two to compare, with a search box above. Typing only changes the names below the box, so that it keeps the focus.</summary>
    private void DrawSide(Panel panel, int side, Person? person)
    {
        Action show = () => { };
        panel.Box(Picture, box =>
        {
            var width = box.sizeDelta.x;
            var names = NativeUi.Table(box, width, new Column[] { new("", Picture), new("") }); // Its title strip is behind the search box.
            NativeUi.SearchBox(box, Typed, T("Search for a player")).Place(0f, 2f, width, 35f).Value = _find[side];
            show = Show;

            void Typed(string text)
            {
                if (text == _find[side]) return;
                _find[side] = text;
                Show();
            }

            void Show()
            {
                names.Clear();
                var text = _find[side].Trim();
                var found = text == "" ? new List<Person>() : _people.Where(p => p.Player.Nick?.Contains(text, StringComparison.CurrentCultureIgnoreCase) == true)
                    .OrderBy(p => p.Player.Nick.StartsWith(text, StringComparison.CurrentCultureIgnoreCase) ? 0 : 1).ThenByDescending(p => p.Line.Stats.Maps).Take(MostFound).ToList();
                foreach (var one in found)
                    names.Row(new Cell[] { Cell.Player(one.Player.Id), one.Player.Nick }, onClick: () =>
                    {
                        (_pair[side], _find[side]) = (one.Player.Id, "");
                        Refresh();
                    });
                // The names take the place of the photo.
                for (var i = 0; i < box.parent.childCount; i++)
                    if (box.parent.GetChild(i) is var other && other != box) other.gameObject.SetActive(found.Count == 0);
            }
        });
        if (person != null)
        {
            // As high as the numbers beside it.
            var player = person.Player;
            panel.Photos(new[] { (Cell.Player(player.Id), player.Nick, $"{player.Name} {player.Surname}".Trim() + "\n" + string.Join(", ", FactsOf(player)), (Action?)null) });
            panel.Table(new("", Picture), new("")).Row(person.Team is { } team ? new Cell[] { Cell.Team(team.Id), team.Name } : new Cell[] { "", new(T("Free agent"), Tone.Soft) });
            panel.Space().Numbers((Cell.Rating(person.Line.Stats.Rating), T("Rating")), ($"{person.Line.Stats.Maps}", T("maps")));
            panel.Buttons((T("Player page"), () => GamePages.OpenPlayerStatistics(player)));
        }
        show(); // With what was typed before the page was drawn again.
    }
}
