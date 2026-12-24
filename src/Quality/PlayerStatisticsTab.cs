using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;
using static Quality.Averages;

namespace Quality;

/// <summary>A player's tournaments, matches and rating with filters, in place of the game's own Statistic tab. It only reads.</summary>
internal sealed class PlayerStatisticsTab
{
    private const int MatchesTab = 1, RatingTab = 2;
    private const int MostMatches = 20, MostBars = 5; // Five bars fit beside the dial.
    private const float DialWidth = 456f, DialHeight = 282f, SideWidth = 433f;

    private static string[] Tabs => new[] { T("Tournaments"), T("Matches"), T("Rating") };

    private readonly ConfigEntry<bool> _on;
    private readonly StatFilters _filters = new(EventTiers.All);
    private readonly LastMatches _matches = new();
    private int _tab;

    internal PlayerStatisticsTab(ConfigFile file)
    {
        _on = file.Bind("Ratings", "PlayerStatisticsTab", true, "Replaces the Statistic tab on a player's page with one that has filters, a comparison with everyone else, and every tournament.");
        GameParts.Fill(Plugin.Id, GamePart.PlayerStatistics, () => _on.Value, Draw);
        _on.SettingChanged += (_, _) => GameParts.Refresh();
        GameEvents.CareerOpened += () => _tab = 0;
    }

    internal void AddRow() => ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Ratings"))
        .Toggle(T("New Statistics tab"), _on, T("On a player's page: their numbers by kind of tournament and time, compared with everyone else, with every tournament and the last matches. Turn it off to get the game's own tab back."));

    private void Draw(FilledPart part, Panel panel)
    {
        if (part.Player is not { } player) return;
        var question = _filters.Question;
        var answer = Statistics.In(question);
        var line = answer.Players.GetValueOrDefault(player.Id);
        var (crowd, needed) = CrowdOf(answer);
        var bars = line.Stats.Maps == 0 ? new() : crowd.Bars(line, NumbersOf(player)).Take(MostBars).ToList();

        part.ShowOverview(line.Stats);
        panel.Columns((DialWidth, left => left.Space(DialHeight)), (SideWidth, right =>
        {
            right.Dropdowns(new[] { _filters.Time(), _filters.Events() }.Select(list => (list.Label, list.Choices, list.Current, (Action<int>)(at =>
            {
                list.Pick(at);
                part.Refresh();
            }))).ToArray());
            right.StatBars(bars);
        }));

        if (Statistics.IsReading) panel.Note(T("Older tournaments are still being added up, so the numbers will change."));
        if (line.Stats.Maps == 0)
        {
            if (!Statistics.IsReading) panel.Note(T("No maps in these tournaments. Pick more events or a longer time."));
            return;
        }
        var maps = T(line.Stats.Maps, $"{line.MapsWon} of 1 map won.", $"{line.MapsWon} of {line.Stats.Maps} maps won.");
        panel.Note(bars.Count == 0 ? maps : $"{maps} {T(needed, "The mark is the average of everyone who played.", $"The mark is the average of everyone with at least {needed} maps.")}");
        panel.Tabs(Tabs, _tab, tab => { _tab = tab; part.Refresh(); });

        var events = Statistics.EventsOf(player.Id, question);
        panel.Scroll(RoomIn(part), list =>
        {
            switch (_tab)
            {
                case MatchesTab: DrawMatches(part, list, player, question, events); break;
                case RatingTab: DrawRating(list, events); break;
                default: DrawTournaments(list, events); break;
            }
        });
    }

    /// <summary>The height below the tabs.</summary>
    private static float RoomIn(FilledPart part)
    {
        const float gap = 10f, note = 36f, tabs = 51f;
        return Math.Max(200f, part.Height - DialHeight - gap - note * (Statistics.IsReading ? 2 : 1) - tabs - gap);
    }

    /// <summary>Those with enough maps, or everyone while nobody has that many.</summary>
    private (StatCrowd Crowd, int Needed) CrowdOf(StatsAnswer answer)
    {
        var needed = _filters.Needed(answer.Players.Values.Select(l => l.Stats.Maps));
        var crowd = StatCrowd.Of(answer, needed);
        return crowd.Count > 0 ? (crowd, needed) : (StatCrowd.Of(answer, 1), 1);
    }

    /// <summary>The most important first, because the last one may have no room.</summary>
    private static StatNumber[] NumbersOf(DataPlayer player)
    {
        // An AWP kills with a hit to the body, so headshots say nothing about how good an AWPer is.
        var own = player.MainRole == PlayerMainRole.AWPer ? StatNumber.AwpKills : StatNumber.Headshots;
        return new[] { StatNumber.KillsToDeaths, own, StatNumber.OpeningDuels, StatNumber.Clutches, StatNumber.MultiKills };
    }

    internal static string TierName(TournamentType tier) => Statistics.TierOf(tier) switch
    {
        EventTiers.Major => T("Major"), EventTiers.Tier1 => T("Tier 1"), EventTiers.Tier2 => T("Tier 2"), EventTiers.Tier3 => T("Tier 3"), _ => T("Tier 4"),
    };

    private static Cell PlaceOf(PlayerEvent played)
    {
        var place = played.Place > 0 ? $"#{played.Place}" : "-";
        return new(played.IsMvp ? $"{place} {T("MVP")}" : place, played.Place == 1 ? Tone.Good : played.Place > 0 ? Tone.Normal : Tone.Soft);
    }

    /// <summary>Maps, K/D, damage and KAST, which both tables have.</summary>
    private static IEnumerable<Cell> Numbers(PlayerLine line) =>
        new Cell[] { $"{line.Stats.Maps}", StatNumber.KillsToDeaths.Text(line), StatNumber.Damage.Text(line), StatNumber.Kast.Text(line) };

    private static Column[] NumberColumns => new Column[]
    {
        new(T("Maps"), 60f, Right: true), new(T("K/D"), 56f, Right: true), new(T("ADR"), 56f, Right: true), new(T("KAST"), 60f, Right: true),
    };

    private static void DrawTournaments(Panel panel, IReadOnlyList<PlayerEvent> events)
    {
        var columns = new List<Column> { new("", 44f), new(T("Tournament")), new(T("Year"), 56f), new(T("Tier"), 76f) { FitText = true }, new(T("Place"), 90f) };
        columns.AddRange(NumberColumns);
        columns.AddRange(new Column[] { new(T("HS"), 56f, Right: true), new(T("Rating"), 76f, Right: true) });
        panel.Table(columns.ToArray());
        panel.Rows(events.Count, (rows, at) =>
        {
            var played = events[at];
            var cells = new List<Cell>
            {
                played.LogoKey == "" ? "" : Cell.TournamentLogo(played.LogoKey), played.Name, new($"{played.End.Year}", Tone.Soft), new(TierName(played.Tier), Tone.Soft), PlaceOf(played),
            };
            cells.AddRange(Numbers(played.Line));
            cells.Add(played.Line.HeadshotShare is { } heads ? Percent(heads) : "-");
            cells.Add(Cell.Rating(played.Line.Stats.Rating));
            // Looking up a tournament opens its whole year, so not before the click.
            rows.Row(cells.ToArray(), onClick: () => { if (DataTournaments.Get(played.TournamentId) is { } tournament) GamePages.OpenTournament(tournament); });
        });
    }

    private void DrawMatches(FilledPart part, Panel panel, DataPlayer player, StatsQuestion question, IReadOnlyList<PlayerEvent> events)
    {
        if (Statistics.IsReading) return; // Which matches fit is only known after that, and the line above the tabs says so.
        var names = events.ToDictionary(e => e.TournamentId, e => e.Name);
        _matches.Draw(part.Refresh, panel, player.Id, PlayerStatsDatabase.Get(player.Id)?.OverAll?._matchHistory, ResultOf,
            T($"The last {MostMatches} matches in these tournaments. Click one for its details."), most: MostMatches, question: question);

        MatchResult? ResultOf(DataMatch match) =>
            names.TryGetValue(match.TournamentId ?? "", out var name) && PlayerCareer.ResultOf(match, player.Id, numbers: true) is { } result
                ? result with { Event = name, OnClick = () => PopupCreator.Instance.ShowMatchDetails(match.Id) } : null;
    }

    private static void DrawRating(Panel panel, IReadOnlyList<PlayerEvent> events)
    {
        if (events.Count < 2) { panel.Note(T("The graph starts once there are two tournaments. Pick more events or a longer time.")); return; }
        var oldestFirst = events.Reverse().ToList();
        panel.Graph(oldestFirst.Select((played, i) =>
        {
            var newYear = i > 0 && oldestFirst[i - 1].End.Year != played.End.Year;
            var maps = played.Line.Stats.Maps;
            var about = T(maps, "1 map", $"{maps} maps");
            if (played.Place > 0) about = $"{PlaceOf(played).Text}, {about}";
            return new GraphPoint(i == 0 || newYear ? $"{played.End.Year}" : "", played.Line.Stats.Rating) { Mark = newYear, Tip = $"{played.Name}\n{about}\n{Two(played.Line.Stats.Rating)}" };
        }).ToList(), Two, height: 260f);

        var years = events.GroupBy(e => e.End.Year).ToList();
        if (years.Count < 2) return;
        panel.Space().Table(NumberColumns.Prepend(new(T("Year"))).Append(new(T("Rating"), 76f, Right: true)).ToArray());
        foreach (var year in years)
        {
            var line = year.Aggregate(default(PlayerLine), (sum, played) => sum + played.Line);
            panel.Row(Numbers(line).Prepend(new Cell($"{year.Key}")).Append(Cell.Rating(line.Stats.Rating)).ToArray());
        }
    }
}
