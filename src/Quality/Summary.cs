using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

public enum SummaryChoice { Off, Message, Window }

/// <summary>Shows what a skip brought: money, results, and what was answered along the way.</summary>
internal sealed class Summary
{
    private readonly ConfigEntry<SummaryChoice> _show;
    private readonly MenuPage _window = ModMenu.Window(Plugin.Id, Mark("Your skip"));

    internal Summary(ConfigFile file)
    {
        _show = file.Bind("Skip day", "Summary", SummaryChoice.Message, "What to show when a skip ends. Message has a button that opens the full summary.");
        Skips.Ended += Ended;
    }

    internal void AddRows() => ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Skip day"))
        .Header(T("After a skip"))
        .EnumChoice(T("Show a summary"), _show, v => v switch { SummaryChoice.Message => T("Short message"), SummaryChoice.Window => T("Full summary"), _ => T("Nothing") }, T("The message has a button for the full summary."))
        .Group(() => Skips.Last != null, page => page.Button(T("Last skip"), T("Show summary"), () => Open(Skips.Last!)));

    private void Ended(SkipReport report)
    {
        if (_show.Value == SummaryChoice.Off) return;
        // On the day of a match, the match report may have opened just before this. The message leaves it alone.
        if (_show.Value == SummaryChoice.Window && !ModMenu.IsOpen) { Open(report); return; }
        var change = report.Budgets.Values.Sum(b => (long)b.After - b.Before);
        var ending = Contracts.Reaching(report.From, report.To).Count;
        var contracts = ending == 0 ? "" : T(ending, "A contract is running out", $"{ending} contracts are running out");
        Messages.Show(string.Join("\n", new[] { T($"{Days(report.Days)} skipped"), Signed(change), T($"{report.Done.Count} handled for you"), contracts }.Where(line => line != "")), 8f, T("Show summary"), () => Open(report));
    }

    private void Open(SkipReport report)
    {
        _window.Clear().Note(T($"{report.From:d MMMM} to {report.To:d MMMM yyyy}, {Days(report.Days)}.")).Header(T("Money"));
        foreach (var (budget, (before, after)) in report.Budgets.Where(b => b.Value.Before != b.Value.After))
            _window.Line(Money.NameOf(budget), $"{Signed((long)after - before)}", T($"{Amount(before)} to {Amount(after)}"), after >= before);
        if (report.Budgets.Values.All(b => b.Before == b.After)) _window.Note(T("No change."));

        _window.Header(T("Matches"));
        foreach (var match in report.Matches)
        {
            var first = match.Team1Id == GlobalValues.TeamId || match.Team1Id == GlobalValues.DataTeam.GetAcademyTeam()?.Id;
            var (us, them) = first ? (match.Team1Score, match.Team2Score) : (match.Team2Score, match.Team1Score);
            _window.Line(T($"{DataTeams.Get(first ? match.Team1Id : match.Team2Id)?.Name} against {DataTeams.Get(first ? match.Team2Id : match.Team1Id)?.Name}"), us > them ? T($"Won {us}-{them}") : T($"Lost {us}-{them}"), "", us > them);
        }
        if (report.Matches.Count == 0) _window.Note(T("None played."));

        var ending = Contracts.Reaching(report.From, report.To);
        if (ending.Count > 0) _window.Header(T("Contracts running out"));
        foreach (var e in ending) _window.Line($"{e.Name}, {e.Role}", T($"in {e.In}"), "", good: false);

        _window.Header(T("Handled for you"));
        foreach (var same in report.Done.GroupBy(d => d.Text)) _window.Note(same.Count() > 1 ? T(same.Count(), $"{same.Key} (1 time)", $"{same.Key} ({same.Count()} times)") : T($"{same.First().Date:d MMM}: {same.Key}"));
        if (report.Done.Count == 0) _window.Note(T("Nothing needed an answer."));
        ModMenu.Open(_window);
    }

    private static string Days(int days) => T(days, "1 day", $"{days} days");
    private static string Amount(long amount) => amount < 0 ? T($"-${-amount:N0}") : T($"${amount:N0}");
    private static string Signed(long amount) => T($"{(amount < 0 ? "-" : "+")}${System.Math.Abs(amount):N0}");
}
