using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>A page with a team's place in the world ranking over the whole career. The game's own graph stops after a year.</summary>
internal sealed class ErsHistory
{
    internal const string Button = "Whole career";

    /// <summary>How many months the graph can show. 0 is all of them.</summary>
    private static readonly (string Name, int Months)[] Spans = { ("1 year", 12), ("2 years", 24), ("3 years", 36), ("5 years", 60), ("Whole career", 0) };
    private static int _span;

    private readonly ConfigEntry<bool> _on;
    private readonly ModPage _page;

    internal ErsHistory(ConfigFile file)
    {
        _on = file.Bind("Ratings", "ErsHistory", true, "Adds a button to the game's ERS graphs that opens a team's ranking over the whole career.");
        _page = ModPages.Add(Plugin.Id, "ers-history", page => $"{TeamOf(page).Name}: ERS history", Draw);
        TeamButtons.Add(Plugin.Id, Button, Open, () => _on.Value);
        GameEvents.CareerOpened += () => _span = 0;
        _on.SettingChanged += (_, _) => { TeamButtons.Refresh(); HomePanels.Refresh(); };
    }

    internal bool IsOn => _on.Value;

    internal void Open(DataTeam team) => _page.Open(team);

    internal void AddRow() => ModMenu.Page(Plugin.Id, "Quality").SubPage("Ratings")
        .Toggle("ERS history", _on, $"A page with any team's ranking over the whole career. Open it with {Button} on Organization, on Statistics or under Your ranking on Home.");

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
        links.Add(("Team Squad", () => GamePages.OpenTeam(team)));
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
            panel.Note(Seasons.IsReading && GlobalValues.StartGameDate.Year < Seasons.ThisYear ? "Still reading past years."
                : months.Count == 0 ? $"{team.Name} has no ranking points yet." : "There is only one month of ranking history so far.");
        else
        {
            var lineUps = Rankings.LineUps(team);
            if (Seasons.IsReading) panel.Note("Still reading past years, the newest first. The graph gets longer each time another year is ready, and the best rank can still change.");
            var best = months.Min(m => m.Place);
            var there = months.Where(m => m.Place == best).ToList();
            panel.Numbers((place == 0 ? "-" : $"#{place}", "rank now"), ($"{team.ERS:N0}", "points now"),
                (there.Any(m => m.IsExact) ? $"#{best}" : $"about #{best}", $"best rank, first in {there[0].Month:MMMM yyyy}"),
                ($"{there.Count}", there.Count == 1 ? "month at the best rank" : "months at the best rank"));

            var tips = Tips(team, months, lineUps, place > 0);
            // By date, because months in which a team had no points are missing from the list.
            var thisMonth = new DateTime(GlobalValues.CurrentDate.Year, GlobalValues.CurrentDate.Month, 1);
            int From(int length) => length == 0 ? 0 : months.FindIndex(m => m.Month >= thisMonth.AddMonths(-length));
            // Only the ones that would leave something out, and still have two months to draw.
            var spans = Spans.Where(s => s.Months == 0 || From(s.Months) is > 0 and var at && at < months.Count - 1).ToList();
            var span = spans.FindIndex(s => s.Months == _span);
            if (span < 0) span = spans.Count - 1;
            if (spans.Count > 1) panel.Tabs(spans.Select(s => s.Name).ToList(), span, at => { _span = spans[at].Months; refresh(); });
            var from = From(spans[span].Months);
            var shown = months.Skip(from).ToList();

            // Fewer names of months the longer it is. Years are always there.
            var step = shown.Count <= 13 ? 1 : shown.Count <= 25 ? 3 : shown.Count <= 37 ? 6 : 12;
            // A short history may not reach a new year, and then nothing would say when it is.
            var yearSoon = shown.Take(6).Any(m => m.Month.Month == 1);
            string Label(DateTime month, bool first) => month.Month == 1 ? $"{month:yyyy}" : (month.Month - 1) % step == 0 || first && !yearSoon ? $"{month:MMM}" : "";
            panel.Graph(shown.Select((m, i) => new GraphPoint(Label(m.Month, i == 0), m.Place)
            {
                Tip = tips[from + i], Mark = m.Month.Month == 1, Faint = !m.IsExact,
            }).ToList(), v => $"#{v:0}", lowIsBest: true, height: height);

            panel.Note("Each point is the place at the end of a month. For a team ranked today, the last point shows today's rank and line-up. Earlier line-ups are the five who played most in the last tournament the team had finished by then.");
            if (shown.Any(m => !m.IsExact)) panel.Note("The paler part is less exact. The game forgets a team's points after about a year, so these come from what was noted when teams entered tournaments.");
        }
    }

    /// <summary>What each month shows under the mouse.</summary>
    private static List<string> Tips(DataTeam team, List<RankingMonth> months, IReadOnlyDictionary<DateTime, IReadOnlyList<string>> lineUps, bool rankedNow)
    {
        var tips = new List<string>();
        var waiting = new Queue<KeyValuePair<DateTime, IReadOnlyList<string>>>(lineUps.OrderBy(l => l.Key));
        IReadOnlyList<string> players = Array.Empty<string>();
        for (var i = 0; i < months.Count; i++)
        {
            var month = months[i];
            while (waiting.Count > 0 && waiting.Peek().Key <= month.Month) players = waiting.Dequeue().Value;
            var now = rankedNow && i == months.Count - 1;
            if (now) players = team.GetMainSquadPlayers().Snapshot().Select(p => p.Id).ToList();

            var (rank, points) = ($"{(month.IsExact ? "" : "about ")}#{month.Place}", $"{month.Points:N0} points");
            // Only next to the month before, as a year can still be missing in between.
            if (i > 0 && months[i - 1].Month.AddMonths(1) == month.Month)
            {
                var (up, more) = (months[i - 1].Place - month.Place, month.Points - months[i - 1].Points);
                rank += up > 0 ? $", up {up}" : up < 0 ? $", down {-up}" : ", no change";
                points += $" ({more:+#,0;-#,0;0})";
            }
            var lines = new List<string> { now ? $"{new DateTime(GlobalValues.CurrentDate.Ticks):d MMMM yyyy}" : $"{month.Month:MMMM yyyy}", rank, points };
            // Someone who left the game's lists has no name to show.
            var names = players.Select(id => DataPlayers.Get(id)?.Nick).Where(nick => !string.IsNullOrEmpty(nick)).ToList();
            if (names.Count > 0) lines.Add(string.Join(", ", names));
            tips.Add(string.Join("\n", lines));
        }
        return tips;
    }
}
