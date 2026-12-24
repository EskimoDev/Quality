using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>A page with a team's place in the world ranking over the whole career. The game's own graph stops after a year.</summary>
internal sealed class ErsHistory
{
    internal static string Button => T("Whole career");

    /// <summary>How many months the graph can show. 0 is all of them.</summary>
    private static (string Name, int Months)[] Spans => new[] { (Years(1), 12), (Years(2), 24), (Years(3), 36), (Years(5), 60), (T("Whole career"), 0) };
    private static int _span;

    internal static string Years(int years) => T(years, "1 year", $"{years} years");

    private readonly ConfigEntry<bool> _on;
    private readonly ModPage _page;

    internal ErsHistory(ConfigFile file)
    {
        _on = file.Bind("Ratings", "ErsHistory", true, "Adds a button to the game's ERS graphs that opens a team's ranking over the whole career.");
        _page = ModPages.Add(Plugin.Id, "ers-history", page => T($"{TeamOf(page).Name}: ERS history"), Draw);
        TeamButtons.Add(Plugin.Id, Button, Open, () => _on.Value);
        GameEvents.CareerOpened += () => _span = 0;
        _on.SettingChanged += (_, _) => { TeamButtons.Refresh(); HomePanels.Refresh(); };
    }

    internal bool IsOn => _on.Value;

    internal void Open(DataTeam team) => _page.Open(team);

    internal void AddRow() => ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Ratings"))
        .Toggle(T("ERS history"), _on, T($"A page with any team's ranking over the whole career. Open it with {Button} on Organization, on Statistics or on the Graph tab of the ranking on Home."));

    internal static DataTeam TeamOf(ModPage page) => page.Team ?? GlobalValues.DataTeam;

    private void Draw(ModPage page, Panel panel)
    {
        var team = TeamOf(page);
        var table = new List<DataTeam>();
        foreach (var other in DataTeams.ERSTable()) table.Add(other);
        var place = table.FindIndex(t => t.Id == team.Id) + 1;
        DrawHistory(panel, team, place, Months(team, place), page.Refresh, height: 600f);

        var links = new List<(string, Action)>();
        if (place > 1) links.Add(Link(place - 1));
        links.Add((T("Team Squad"), () => GamePages.OpenTeam(team)));
        if (place > 0 && place < table.Count) links.Add(Link(place + 1));
        panel.Buttons(links.ToArray());

        (string, Action) Link(int at) => ($"#{at} {table[at - 1].Name}", () => Open(table[at - 1]));
    }

    /// <summary>Every month of the career so far.</summary>
    /// <param name="place">The team's place now, or 0 if it has none.</param>
    internal static List<RankingMonth> Months(DataTeam team, int place)
    {
        // The game makes up a year from before the career, so that its own graph isn't empty.
        var start = new DateTime(GlobalValues.StartGameDate.Ticks);
        var months = Rankings.LongHistory(team).Where(m => m.Month.AddMonths(1) > start).ToList();
        // Teams can have the same points. The game then puts one of them first.
        var today = GlobalValues.CurrentDate;
        var current = new DateTime(today.Year, today.Month, 1);
        if (months.Count > 0 && months[^1].Month == current) months.RemoveAt(months.Count - 1);
        if (place > 0) months.Add(new(current, team.ERS, place) { IsExact = true });
        return months;
    }

    /// <summary>The numbers and the graph, also for the page about a team.</summary>
    /// <param name="refresh">Draws the page again, after another time scale was picked.</param>
    internal static void DrawHistory(Panel panel, DataTeam team, int place, List<RankingMonth> months, Action refresh, float height = 320f)
    {
        if (months.Count < 2)
            panel.Note(Seasons.IsReading && GlobalValues.StartGameDate.Year < Seasons.ThisYear ? T("Still reading past years.")
                : months.Count == 0 ? T($"{team.Name} has no ranking points yet.") : T("There is only one month of ranking history so far."));
        else
        {
            var lineUps = Rankings.LineUps(team);
            if (Seasons.IsReading) panel.Note(T("Still reading past years, the newest first. The graph gets longer each time another year is ready, and the best rank can still change."));
            var best = months.Min(m => m.Place);
            var there = months.Where(m => m.Place == best).ToList();
            panel.Numbers((place == 0 ? "-" : $"#{place}", T("rank now")), (T($"{team.ERS:N0}"), T("points now")),
                (there.Any(m => m.IsExact) ? $"#{best}" : T($"about #{best}"), T($"best rank, first in {there[0].Month:MMMM yyyy}")),
                ($"{there.Count}", T(there.Count, "month at the best rank", "months at the best rank")));

            var moments = Moments(team, months, lineUps, place > 0);
            // By date, because months in which a team had no points are missing from the list.
            var thisMonth = new DateTime(GlobalValues.CurrentDate.Year, GlobalValues.CurrentDate.Month, 1);
            int From(int length) => length == 0 ? 0 : months.FindIndex(m => m.Month >= thisMonth.AddMonths(-length));
            // Only the ones that would leave something out, and still have two months to draw.
            var from = From(PickSpan(panel, length => From(length) is > 0 and var at && at < months.Count - 1, refresh));
            var shown = months.Skip(from).ToList();

            // Fewer names of months the longer it is. Years are always there.
            var step = shown.Count <= 13 ? 1 : shown.Count <= 25 ? 3 : shown.Count <= 37 ? 6 : 12;
            // A short history may not reach a new year, and then nothing would say when it is.
            var yearSoon = shown.Take(6).Any(m => m.Month.Month == 1);
            string Label(DateTime month, bool first) => month.Month == 1 ? T($"{month:yyyy}") : (month.Month - 1) % step == 0 || first && !yearSoon ? T($"{month:MMM}") : "";
            panel.Graph(shown.Select((m, i) => new GraphPoint(Label(m.Month, i == 0), m.Place)
            {
                Tip = moments[from + i].Tip, Card = moments[from + i].Draw, Mark = m.Month.Month == 1, Faint = !m.IsExact,
            }).ToList(), v => T($"#{v:0}"), lowIsBest: true, height: height);

            panel.Note(T("Each point is the place at the end of a month. For a team ranked today, the last point shows today's rank and line-up. Earlier line-ups are the five who played most in the last tournament the team had finished by then."));
            if (shown.Any(m => !m.IsExact)) panel.Note(T("The paler part is less exact. The game forgets a team's points after about a year, so these come from what was noted when teams entered tournaments."));
        }
    }

    /// <summary>Tabs for how far back to look, the same choice for every page. Gives the months to show, or 0 for the whole career.</summary>
    /// <param name="useful">Whether a number of months is worth a tab.</param>
    internal static int PickSpan(Panel panel, Func<int, bool> useful, Action refresh)
    {
        var spans = Spans.Where(s => s.Months == 0 || useful(s.Months)).ToList();
        var span = spans.FindIndex(s => s.Months == _span);
        if (span < 0) span = spans.Count - 1;
        if (spans.Count > 1) panel.Tabs(spans.Select(s => s.Name).ToList(), span, at => { _span = spans[at].Months; refresh(); });
        return spans[span].Months;
    }

    /// <summary>What a month shows under the mouse, as a card and as plain text.</summary>
    /// <param name="Up">How many places it went up, or null if the month before isn't known.</param>
    /// <param name="More">The same for the points.</param>
    /// <param name="Players">The ids of the line-up.</param>
    private sealed record Moment(DataTeam Team, string Date, RankingMonth At, int? Up, int? More, IReadOnlyList<string> Players)
    {
        private string Rank => About($"#{At.Place}");
        private string Points => About(T(At.Points, "1 point", $"{At.Points:N0} points"));
        private string About(string number) => At.IsExact ? number : T($"about {number}");
        private string Gained => T($"{More:+#,0;-#,0;0}");

        internal string Tip
        {
            get
            {
                var change = Up switch { null => "", > 0 => ", " + T($"up {Up}"), < 0 => ", " + T($"down {-Up}"), _ => ", " + T("no change") };
                var lines = new List<string> { Date, Rank + change, Points + (More == null ? "" : $" ({Gained})") };
                if (Players.Count > 0) lines.Add(string.Join(", ", Players.Select(NameOf)));
                return string.Join("\n", lines);
            }
        }

        internal void Draw(Panel panel)
        {
            panel.Table(new("", 44f), new("") { FitText = true }, new("", 180f, Right: true));
            panel.Row(new Cell[] { Cell.Team(Team.Id), Team.Name, new(Date, Tone.Soft) });
            var change = Up switch { null => new Cell(""), > 0 => new Cell(T($"up {Up}"), Tone.Good), < 0 => new Cell(T($"down {-Up}"), Tone.Bad), _ => new Cell("-", Tone.Soft) };
            panel.Table(new("", 120f), new(""), new("", 190f, Right: true), new("", 76f, Right: true));
            panel.Row(new Cell[] { Rank, change, Points, new(Gained, More > 0 ? Tone.Good : More < 0 ? Tone.Bad : Tone.Soft) });
            if (Players.Count > 0) panel.Space().Faces(Players.Select(id => (Cell.Player(id), NameOf(id))).ToList());
        }

        // Someone who left the game's lists only has their id left.
        private static string NameOf(string id) => DataPlayers.Get(id)?.Nick is { Length: > 0 } nick ? nick : id;
    }

    /// <summary>What each month shows under the mouse.</summary>
    private static List<Moment> Moments(DataTeam team, List<RankingMonth> months, IReadOnlyDictionary<DateTime, IReadOnlyList<string>> lineUps, bool rankedNow)
    {
        var moments = new List<Moment>();
        var waiting = new Queue<KeyValuePair<DateTime, IReadOnlyList<string>>>(lineUps.OrderBy(l => l.Key));
        IReadOnlyList<string> players = Array.Empty<string>();
        for (var i = 0; i < months.Count; i++)
        {
            var month = months[i];
            while (waiting.Count > 0 && waiting.Peek().Key <= month.Month) players = waiting.Dequeue().Value;
            var now = rankedNow && i == months.Count - 1;
            if (now) players = team.GetMainSquadPlayers().Snapshot().Select(p => p.Id).ToList();

            int? up = null, more = null;
            // Only next to the month before, as a year can still be missing in between.
            if (i > 0 && months[i - 1].Month.AddMonths(1) == month.Month) (up, more) = (months[i - 1].Place - month.Place, month.Points - months[i - 1].Points);
            moments.Add(new(team, now ? T($"{new DateTime(GlobalValues.CurrentDate.Ticks):d MMMM yyyy}") : T($"{month.Month:MMMM yyyy}"), month, up, more, players));
        }
        return moments;
    }
}
