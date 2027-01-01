using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;
using static QualityLib.ContractRenewals;

namespace Quality;

internal sealed class ContractWindow
{
    private static string NotNow => T("Contracts is available on the club's pages between days, after the tutorial.");
    private static string[] Lengths => Enumerable.Range(MinMonths, MaxMonths - MinMonths + 1).Select(m => T(m, "1 month", $"{m} months")).ToArray();
    private static string[] Rules => new[] { T("Same as now"), T("Market value"), T("Above market value") };

    private readonly ContractRenewals _renewals;
    private readonly HashSet<string> _selected = new();
    private int _length = 24, _rule;
    private string _percent = "10";
    private bool _sending;

    private ContractWindow(ContractRenewals renewals) => _renewals = renewals;

    private static ConfigEntry<bool> _button = null!;

    /// <summary>Whether the player wants the button and it would do something now.</summary>
    internal static bool HasButton => _button.Value && Available;

    internal static void Add(ConfigFile file)
    {
        var button = _button = file.Bind("Contracts", "ContractsButton", true, "Shows the Contracts button on Squad and Staff, and Contracts in the menu on a right-click.");
        PageButtons.Add(Plugin.Id, "squad", T("Contracts"), Open, () => HasButton && !SquadPage.IsShown && IsOwnTeam()); // The new Squad page has it on its Contracts tab.
        PageButtons.Add(Plugin.Id, "staffsquad", T("Contracts"), Open, () => HasButton && IsOwnTeam());
        ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Contracts"))
            .Button(T("Offer renewals to players and staff"), T("Open Contracts"), Open)
            .Toggle(T("Contracts button"), button, T("On Squad and Staff, and in the menu on a right-click on your own people. The window also opens from here."));
        // The game renews the CEO's contract by itself, so the window leaves them out too.
        PersonMenu.Add(Plugin.Id, T("Contracts"), person => Open(person.Id),
            person => button.Value && GamePages.IsOpen && DataTeam.IsOwnedByUser(person.TeamId) && person.TryCast<DataStaff>()?.Role != StaffRole.CEO, WhyNot);
    }

    /// <summary>Why this person can't be ticked, as in the window itself.</summary>
    internal static string? WhyNot(DataUser person) => WhyNot(person, false);

    /// <param name="alone">For an offer to this person on the page for one, instead of the window.</param>
    internal static string? WhyNot(DataUser person, bool alone)
    {
        if (GamePages.IsCovered() || Read() is not { } renewals) return NotNow;
        var member = renewals.Members.FirstOrDefault(m => m.Id == person.Id);
        return member == null ? T("Not on the payroll") : alone ? renewals.WhyNotAlone(member) : member.Blocked;
    }

    /// <summary>Squad and Staff show other clubs as well, and the window is only about yours.</summary>
    internal static bool IsOwnTeam()
    {
        var page = MainWindows._instance._currentWindow;
        var team = page?.TryCast<SquadWindow>()?._team ?? page?.TryCast<SquadStaffWindow>()?._team;
        return team == null || team.Id == GlobalValues.TeamId || team.Id == GlobalValues.DataTeam?.GetAcademyTeam()?.Id;
    }

    internal static void Open() => Open(null);

    /// <param name="ticked">Id of the person to start with, or null for nobody.</param>
    private static void Open(string? ticked)
    {
        if (!GamePages.IsOpen || GamePages.IsCovered() || Read() is not { } renewal)
        {
            ModMenu.Open(ModMenu.Window(Plugin.Id, Mark("Contracts")).Note(NotNow));
            return;
        }
        var window = new ContractWindow(renewal);
        window.Select(member => member.Id == ticked);
        window.Show();
    }

    private bool GetTerms(out Terms terms)
    {
        var valid = int.TryParse(_percent, out var percent) && percent >= 0;
        terms = new(_length, (WageRule)_rule, percent);
        return terms.Rule != WageRule.AboveMarket || valid;
    }

    private void Show()
    {
        var page = ModMenu.Window(Plugin.Id, Mark("Contracts"))
            .Note(T("Replies arrive by email as days pass. Sending an offer has no immediate effect on morale. A refusal can pause new talks."))
            .Choice(T("Contract length"), Lengths, () => _length - MinMonths, i => _length = i + MinMonths)
            .Choice(T("Monthly wage"), Rules, () => _rule, i => _rule = i)
            .Group(() => _rule == (int)WageRule.AboveMarket,
                p => p.Text(T("Percent above market"), () => _percent, value => _percent = value, T("Enter a whole number, such as 10.")))
            .Panel(Draw)
            .StatusWithTone(Totals)
            .WindowAction(T("Send offers"), Send, () => !_sending && GetTerms(out var terms) && Chosen().Any(m => _renewals.WhyNot(m, terms) == null));
        ModMenu.Open(page);
    }

    private void Draw(Panel panel)
    {
        panel.Buttons(
            (T("Everyone"), () => Select(_ => true)),
            (T("Nobody"), _selected.Clear),
            (T("Within 6 months"), () => Select(m => m.MonthsLeft is <= 6)),
            (T("Main team"), () => Select(m => m.Group == Group.MainTeam)),
            (T("Academy"), () => Select(m => m.Group == Group.Academy)),
            (T("Staff"), () => Select(m => m.Group == Group.Staff)));
        panel.Table(new("", 42), new(T("Name")) { FitText = true }, new(T("Group"), 100), new(T("Role"), 150) { FitText = true }, new(T("Months left"), 84, Right: true),
            new(T("Wage / mo"), 106, Right: true) { FitText = true }, new(T("Market / mo"), 106, Right: true) { FitText = true },
            new(T("Offer / mo"), 106, Right: true) { FitText = true }, new("", 14), new(T("Availability"), 176) { FitText = true });
        foreach (var member in _renewals.Members)
        {
            var name = member.Name;
            var role = member.Role;
            var group = member.Group switch { Group.MainTeam => T("Main team"), Group.Academy => T("Academy"), _ => T("Staff") };
            var months = member.MonthsLeft?.ToString() ?? "—";
            var wage = Money(member.Wage);
            var market = Money(member.MarketWage);
            var available = member.Blocked == null;
            panel.CheckRow(() => new Cell[] { name, group, role, months, wage, market, Offer(member), "", Note(member) },
                () => _selected.Contains(member.Id),
                on => { if (on) _selected.Add(member.Id); else _selected.Remove(member.Id); }, available);
        }
    }

    private IEnumerable<Member> Chosen() => _renewals.Members.Where(m => _selected.Contains(m.Id));

    private Cell Offer(Member member) => _selected.Contains(member.Id) && GetTerms(out var terms)
        ? new Cell(Money(_renewals.Wage(member, terms)), _renewals.WhyNot(member, terms) == null ? Tone.Good : Tone.Bad) : "";

    private Cell Note(Member member) => _selected.Contains(member.Id) && GetTerms(out var terms) && _renewals.WhyNot(member, terms) is { } reason
        ? new Cell(reason, Tone.Bad) : member.Blocked ?? "";

    private void Select(System.Func<Member, bool> matches)
    {
        _selected.Clear();
        foreach (var member in _renewals.Members)
            if (member.Blocked == null && matches(member)) _selected.Add(member.Id);
    }

    private (string Text, Tone Tone) Totals()
    {
        if (!GetTerms(out var terms)) return (T("Enter a whole percentage of 0 or more."), Tone.Bad);
        var (main, academy) = _renewals.Project(_selected, terms);
        var selectionOver = !main.Covered && main.After > main.Now;
        var text = T($"Monthly wages  {Money(main.Now + academy.Now)} now  →  {Money(main.After + academy.After)} after\n")
            + T($"{_selected.Count} selected · {_length} mo · Wage budget  {Money(main.Budget)}")
            + (academy.Budget > 0 ? T($", and {Money(academy.Budget)} in the academy's own purse") : "");
        if (main.Now > main.Budget) text += T("\nAlready over the wage budget.");
        if (selectionOver) text += T("\nThe selected offers go over the wage budget.");
        var tooHigh = Chosen().Count(m => _renewals.WhyNot(m, terms) != null);
        if (tooHigh > 0) text += T(tooHigh, $"\n1 of them is left out. The game takes at most {Money(_renewals.MostPerMonth)} a month, twice the wage budget.",
            $"\n{tooHigh} of them are left out. The game takes at most {Money(_renewals.MostPerMonth)} a month, twice the wage budget.");
        return (text, selectionOver || tooHigh > 0 ? Tone.Bad : Tone.Soft);
    }

    private void Send()
    {
        if (_sending || _selected.Count == 0 || !GetTerms(out var terms)) return;
        _sending = true;
        Result result;
        try { result = _renewals.Send(_selected, terms); }
        finally { _sending = false; }
        if (result.Sent > 0) GamePages.Refresh();

        var report = ModMenu.Window(Plugin.Id, Mark("Contracts"))
            .Header(T(result.Sent, "1 offer sent", $"{result.Sent} offers sent"))
            .Note(T("Replies arrive in your inbox as days pass."))
            .WindowAction(T("Back"), Open, () => Available);
        if (result.LeftOut.Count > 0)
        {
            report.Header(T("Left out")).Panel(panel =>
            {
                panel.Table(new(T("Name")), new(T("Reason"), 340f));
                foreach (var person in result.LeftOut) panel.Row(new Cell[] { person.Name, person.Reason });
            });
        }
        ModMenu.Open(report);
    }

    private static string Money(long amount) => amount < 0 ? T($"-${-amount:N0}") : T($"${amount:N0}");
}
