using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>Ends a skip when something needs the player's attention. Each reason stops once, and again only after it was settled and came back.</summary>
internal sealed class StopSkip
{
    private const int MostLines = 4;

    // Nothing is below the first step.
    internal static readonly MentalStatusType[] Moods = Enum.GetValues<MentalStatusType>()[1..];

    private sealed record Reason(string Key, string Name, string Why, Action Open);

    private readonly List<(Fact<int> Budget, ConfigEntry<string> Below)> _budgets;
    private readonly ConfigEntry<bool> _contracts, _promises, _moods, _loanSeats;
    private readonly ConfigEntry<int> _contractMonths, _promiseDays;
    private readonly ConfigEntry<MentalStatusType> _mood;
    private readonly MenuPage _window = ModMenu.Window(Plugin.Id, Mark("Why the skip stopped"));

    internal StopSkip(ConfigFile file)
    {
        const string s = "Skip day";
        _budgets = Facts.Budgets<int>().Select(b => (b, file.Bind(s, $"StopBelow{b.Name.Split(' ')[0]}", "", $"Stops a skip when the {b.Name.ToLowerInvariant()} falls below this amount, such as 50000, 200K or 1.5M. Empty turns it off."))).ToList();
        _contracts = file.Bind(s, "StopForContracts", false, "Stops a skip when a contract of a player or staff member is about to end.");
        _contractMonths = file.Bind(s, "StopContractMonths", 3, "How many months before the end of a contract to stop.");
        _promises = file.Bind(s, "StopForPromises", false, "Stops a skip when a promise is about to run out.");
        _promiseDays = file.Bind(s, "StopPromiseDays", 7, "How many days before a promise runs out to stop.");
        _moods = file.Bind(s, "StopForMood", false, "Stops a skip when a player's mood falls too low.");
        _mood = file.Bind(s, "StopMoodBelow", MentalStatusType.Nervous, "Stops when a player's mood is below this step.");
        _loanSeats = file.Bind(s, "StopForLoanSeats", false, "Stops a skip when a player comes back from loan soon and the squad will be full.");
        DayAdvance.Before(Plugin.Id, Check);
    }

    internal void AddRows()
    {
        var page = ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Skip day"))
            .Header(T("Stop the skip when..."))
            .Note(T("A message says why. Each reason stops once for each person or budget, and again if it was settled and comes back. Write amounts such as 50000, 200K or 1.5M, or leave them empty for no stop."));
        foreach (var (budget, below) in _budgets) page.Text(T($"{budget.Name} falls below"), below);
        page.Group(() => _budgets.Any(b => IsMistake(b.Below)), rows => rows
                .Note(() => T($"\"{_budgets.First(b => IsMistake(b.Below)).Below.Value}\" isn't an amount Quality can read, so the skip doesn't stop for it.")))
            .Toggle(T("A contract is about to end"), _contracts, T("Players and staff, in the main team and the academy. The CEO is left out, because the game renews that contract itself."))
            .Group(() => _contracts.Value, rows => rows.Slider(T("   Months left"), _contractMonths, 1, 24, v => T(v, "1 month", $"{v} months")))
            .Toggle(T("A promise is about to run out"), _promises)
            .Group(() => _promises.Value, rows => rows.Slider(T("   Days left"), _promiseDays, 1, 60, v => T(v, "1 day", $"{v} days")))
            .Toggle(T("A player's mood falls too low"), _moods, T("Players in the main team and the academy."))
            .Group(() => _moods.Value, rows => rows
                .Choice(T("   Below"), Moods.Select(NameOf).ToArray(), () => Math.Max(0, Array.IndexOf(Moods, _mood.Value)), i => _mood.Value = Moods[i], T("The game's own steps, from low to high."))
                .Resets(_mood))
            .Toggle(T("No seat for a player back from loan"), _loanSeats, T($"Players of the main team and the academy whose loan ends within {LoanSeats.Days} days while the squad will be full."));
    }

    internal static string NameOf(MentalStatusType mood) => mood switch
    {
        MentalStatusType.Crushed => T("Crushed"), MentalStatusType.Burnout => T("Burnout"), MentalStatusType.Irritated => T("Irritated"),
        MentalStatusType.Depressed => T("Depressed"), MentalStatusType.Nervous => T("Nervous"), MentalStatusType.Focused => T("Focused"),
        MentalStatusType.Calm => T("Calm"), MentalStatusType.Happy => T("Happy"), MentalStatusType.Motivated => T("Motivated"),
        MentalStatusType.Charged => T("Charged"), _ => $"{mood}",
    };

    private static bool IsMistake(ConfigEntry<string> amount) => !string.IsNullOrWhiteSpace(amount.Value) && QualityLib.Conditions.Read(amount.Value) == null;

    /// <summary>Also runs before Continue, which it never stops, so that something settled in between is noticed.</summary>
    private void Check(DayAdvancing day)
    {
        if (!_contracts.Value && !_promises.Value && !_moods.Value && !_loanSeats.Value && _budgets.All(b => string.IsNullOrWhiteSpace(b.Below.Value))) return;
        var reasons = Find().ToList();
        var told = Notes.Kept.Value.Told;
        told.RemoveAll(key => reasons.All(r => r.Key != key));
        if (!Skips.IsSkipping) return;
        var found = reasons.Where(r => !told.Contains(r.Key)).ToList();
        if (found.Count == 0) return;
        told.AddRange(found.Select(r => r.Key));
        day.Stop();
        Tell(found);
    }

    private IEnumerable<Reason> Find()
    {
        var today = Home.Today.Date;
        foreach (var (budget, below) in _budgets)
            // In full, because the game has a namespace called Conditions.
            if (QualityLib.Conditions.Read(below.Value) is { } limit && budget.Value(0) is var now && now < limit)
                yield return new(budget.Name, T(budget.Name), T($"{(now < 0 ? "-" : "")}${Math.Abs(now):N0}, below ${limit:N0}"), () => GamePages.Open("finances"));

        if (_contracts.Value)
            foreach (var (person, inAcademy, end) in Contracts.Running(TypeContract.FULLTIME))
            {
                if (end.AddMonths(-_contractMonths.Value) > today || person.TryCast<DataStaff>()?.Role == StaffRole.CEO) continue;
                var ending = new Contracts.Ending(person, inAcademy, _contractMonths.Value);
                yield return new($"contract {person.Id}", ending.Name, T($"{ending.Role}, contract ends on {ending.Until}, within {ending.In}"), () => ComingUp.OpenPerson(person));
            }

        if (_promises.Value)
            foreach (var promise in DataTalks.Promises.Snapshot())
            {
                if (promise.FinishDate.Ticks <= 0 || promise.Author is not { } author) continue; // The game shows some without a date.
                var end = new DateTime(promise.FinishDate.Ticks).Date;
                var left = (end - today).Days;
                if (left > _promiseDays.Value) continue;
                // One person can have several. Each is a matter of its own.
                yield return new($"promise {promise.AuthorId} {promise.Subject} {end:yyyy-MM-dd}", LinkFormatter.DisplayName(author), T($"your promise runs out on {end:d MMMM yyyy} ({ComingUp.DaysLeft(left)})"), () => ComingUp.OpenPerson(author));
            }

        if (_moods.Value)
            foreach (var player in GlobalValues.DataTeam.GetAllPlayersAndAcademy().Snapshot())
                if (player.MentalStatus is { } mood && mood.CurrentStatus < _mood.Value)
                    yield return new($"mood {player.Id}", LinkFormatter.DisplayName(player), T($"mood is {NameOf(mood.CurrentStatus)}, below {NameOf(_mood.Value)}"), () => ComingUp.OpenPerson(player));

        if (_loanSeats.Value)
            foreach (var loan in LoanSeats.Missing())
                yield return new(loan.Key, LinkFormatter.DisplayName(loan.Player), T($"no seat after the loan, which ends on {loan.End:d MMMM yyyy}"), () => ComingUp.OpenPerson(loan.Player));
    }

    private void Tell(List<Reason> found)
    {
        var lines = found.Take(MostLines).Select(r => $"{r.Name}: {r.Why}").Prepend(T("Skip stopped"));
        if (found.Count > MostLines) lines = lines.Append(T($"and {found.Count - MostLines} more"));
        var text = string.Join("\n", lines);
        if (found.Count == 1) Messages.Show(text, 20f, T("Open page"), found[0].Open);
        else Messages.Show(text, 20f, T("Show all"), () => OpenAll(found));
    }

    private void OpenAll(List<Reason> found) => ModMenu.Open(_window.Clear().Panel(panel =>
    {
        panel.Table(new("", 200f) { FitText = true }, new("") { FitText = true });
        foreach (var reason in found)
            panel.Row(new Cell[] { reason.Name, reason.Why }, onClick: () =>
            {
                ModMenu.Close(); // The game's pages don't open behind a window.
                reason.Open();
            });
    }));
}
