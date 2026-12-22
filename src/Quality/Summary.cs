using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

public enum SummaryChoice { Off, Message, Window }

/// <summary>Shows what a skip brought: money, results, and what was answered along the way.</summary>
internal sealed class Summary
{
    private readonly ConfigEntry<SummaryChoice> _show;
    private readonly MenuPage _window = ModMenu.Window(Plugin.Id, "Your skip");

    internal Summary(ConfigFile file)
    {
        _show = file.Bind("Skip day", "Summary", SummaryChoice.Message, "What to show when a skip ends. Message has a button that opens the full summary.");
        Skips.Ended += Ended;
    }

    internal void AddRows() => ModMenu.Page(Plugin.Id, "Quality").SubPage("Skip day")
        .Header("After a skip")
        .EnumChoice("Show a summary", _show, v => v switch { SummaryChoice.Message => "Short message", SummaryChoice.Window => "Full summary", _ => "Nothing" }, "The message has a button for the full summary.")
        .Group(() => Skips.Last != null, page => page.Button("Last skip", "Show summary", () => Open(Skips.Last!)));

    private void Ended(SkipReport report)
    {
        if (_show.Value == SummaryChoice.Window) Open(report);
        if (_show.Value != SummaryChoice.Message) return;
        var change = report.Budgets.Values.Sum(b => b.After - b.Before);
        Messages.Show($"{Days(report.Days)} skipped. {Signed(change)}, {report.Done.Count} handled for you.", 8f, "Show summary", () => Open(report));
    }

    private void Open(SkipReport report)
    {
        _window.Clear().Note($"{report.From:d MMMM} to {report.To:d MMMM yyyy}, {Days(report.Days)}.").Header("Money");
        foreach (var (budget, (before, after)) in report.Budgets.Where(b => b.Value.Before != b.Value.After))
            _window.Line(Money.NameOf(budget), $"{Signed(after - before)}", $"${before:N0} to ${after:N0}", after >= before);
        if (report.Budgets.Values.All(b => b.Before == b.After)) _window.Note("No change.");

        _window.Header("Matches");
        foreach (var match in report.Matches)
        {
            var first = match.Team1Id == GlobalValues.TeamId || match.Team1Id == GlobalValues.DataTeam.GetAcademyTeam()?.Id;
            var (us, them) = first ? (match.Team1Score, match.Team2Score) : (match.Team2Score, match.Team1Score);
            _window.Line($"{DataTeams.Get(first ? match.Team1Id : match.Team2Id)?.Name} against {DataTeams.Get(first ? match.Team2Id : match.Team1Id)?.Name}", $"{(us > them ? "Won" : "Lost")} {us}-{them}", "", us > them);
        }
        if (report.Matches.Count == 0) _window.Note("None played.");

        _window.Header("Handled for you");
        foreach (var same in report.Done.GroupBy(d => d.Text)) _window.Note(same.Count() > 1 ? $"{same.Key} ({same.Count()} times)" : $"{same.First().Date:d MMM}: {same.Key}");
        if (report.Done.Count == 0) _window.Note("Nothing needed an answer.");
        ModMenu.Open(_window);
    }

    private static string Days(int days) => days == 1 ? "1 day" : $"{days} days";
    private static string Signed(int amount) => $"{(amount < 0 ? "-" : "+")}${System.Math.Abs((long)amount):N0}";
}
