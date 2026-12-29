using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>One list of dates for Home: contracts, loans and promises that run out, and the club's next tournaments. It only reads.</summary>
internal sealed class ComingUp
{
    private const int MostRows = 6;

    private sealed record Item(string Name, string What, DateTime Date, Action Open)
    {
        /// <summary>A longer text for the window, where there is room for it.</summary>
        internal Func<string>? InFull { get; init; }
    }

    internal readonly ConfigEntry<bool> On;
    private readonly ConfigEntry<bool> _contracts, _loans, _promises, _tournaments;
    private readonly ConfigEntry<int> _days, _contractDays;

    internal ComingUp(ConfigFile file, string section)
    {
        On = file.Bind(section, "ComingUp", false, "Contracts, loans and promises that run out, and your next tournaments, with the days to go.");
        _contracts = file.Bind(section, "ComingUpContracts", true, "Shows contracts that end, of players and staff in both teams.");
        _contractDays = file.Bind(section, "ComingUpContractDays", 180, "How many days ahead to look for contracts.");
        _loans = file.Bind(section, "ComingUpLoans", true, "Shows loans that end, to and from your club.");
        _promises = file.Bind(section, "ComingUpPromises", true, "Shows promises that run out.");
        _tournaments = file.Bind(section, "ComingUpTournaments", true, "Shows tournaments your main team or academy is in.");
        _days = file.Bind(section, "ComingUpDays", 60, "How many days ahead to look for everything else.");
    }

    internal void AddRows(MenuPage page) => page
        .Toggle(T("   Contracts"), _contracts, T("Players and staff, in the main team and the academy."))
        .Slider(T("   Days ahead for contracts"), _contractDays, 7, 365, v => T(v, "1 day", $"{v} days"))
        .Toggle(T("   Loans"), _loans, T("Players and staff you have on loan, and yours at other clubs."))
        .Toggle(T("   Promises"), _promises)
        .Toggle(T("   Tournaments"), _tournaments, T("Those your main team or academy is in, and the World Cup and Nations Masters if you play them."))
        .Slider(T("   Days ahead for the rest"), _days, 7, 365, v => T(v, "1 day", $"{v} days"));

    internal static string DaysLeft(int days) => days < 0 ? T("overdue") : days == 0 ? T("today") : T(days, "1 day", $"{days} days");

    /// <summary>Another number as soon as the list is another one, such as after an answer in Talk or a release.</summary>
    internal int State()
    {
        var hash = new HashCode();
        foreach (var item in Read())
        {
            hash.Add(item.Name);
            hash.Add(item.What);
            hash.Add(item.Date);
        }
        return hash.ToHashCode();
    }

    internal void Draw(Panel panel, HomeSize? size)
    {
        var items = Read();
        var count = size == null ? Math.Min(MostRows, items.Count) : items.Count; // An arranged Home has all of them, in a list that scrolls.
        if (items.Count == 0)
        {
            panel.Note(T("Nothing runs out or starts soon."));
            return;
        }
        panel.ScrollingTable(Home.Room(size), new Column[] { new("") { FitText = true }, new("", 210f) { FitText = true }, new("", 80f, Right: true) }, count, (rows, at) =>
        {
            var item = items[at];
            rows.Row(new Cell[] { item.Name, new(item.What, Tone.Soft), DaysLeft(item) }, onClick: item.Open);
        });
        if (items.Count > count) panel.Buttons((T($"and {items.Count - count} more"), OpenAll));
    }

    private void OpenAll() => ModMenu.Open(ModMenu.Window(Plugin.Id, Mark("Coming up")).Panel(panel =>
    {
        panel.Table(new(T("Name"), 220f) { FitText = true }, new(T("What")) { FitText = true }, new(T("Date"), 130f), new(T("Days to go"), 100f, Right: true));
        foreach (var item in Read())
            panel.Row(new Cell[] { item.Name, item.InFull?.Invoke() ?? item.What, new(T($"{item.Date:d MMM yyyy}"), Tone.Soft), DaysLeft(item) }, onClick: () =>
            {
                ModMenu.Close(); // The game's pages don't open behind a window.
                item.Open();
            });
    }));

    private static string DaysLeft(Item item) => DaysLeft((item.Date - Home.Today.Date).Days);

    /// <summary>Everything that is close enough, soonest first. The game keeps no end date for sponsor contracts, so those can't be here.</summary>
    private List<Item> Read()
    {
        var items = new List<Item>();
        if (_contracts.Value)
            foreach (var (person, inAcademy, end) in Contracts.Running(TypeContract.FULLTIME))
            {
                var staff = person.TryCast<DataStaff>();
                if (staff?.Role == StaffRole.CEO) continue; // The game renews that one by itself.
                Add(person, (inAcademy, staff != null) switch
                {
                    (true, true) => T("academy staff contract ends"), (true, false) => T("academy contract ends"),
                    (false, true) => T("staff contract ends"), _ => T("contract ends"),
                }, end, _contractDays.Value);
            }
        if (_loans.Value)
        {
            foreach (var (person, _, end) in Contracts.Running(TypeContract.LOAN)) Add(person, T($"returns to {Club(LoanEngine.ResolveLoanParentId(person.Contract))}"), end, _days.Value);
            foreach (var person in Away()) Add(person, T($"back from {Club(person.TeamId)}"), DateOf(person.Contract.EndDate), _days.Value);
        }
        if (_promises.Value)
            foreach (var promise in DataTalks.Promises.Snapshot())
                if (promise.FinishDate.Ticks > 0 && promise.Author is { } author) // The game shows some without a date.
                    Add(author, T("promise runs out"), DateOf(promise.FinishDate), _days.Value, () => PromiseExtention.GetDescription(promise));
        if (_promises.Value)
            foreach (var (player, what, until, open) in PersonCharacter.Coming())
                if (IsNear(until, _days.Value)) items.Add(new(player.Nick, what, until, open));
        if (_tournaments.Value)
            foreach (var (tournament, start, _) in Home.NotStarted().Where(t => t.Own && IsNear(t.Start, _days.Value)))
                items.Add(new(tournament.Name, tournament.IsParticipant ? T("starts") : T("starts for the academy"), start, () => GamePages.OpenTournament(tournament)));
        if (_tournaments.Value && CupLists.Near(_days.Value) is { } national)
            items.Add(new(national.Name, national.First < Home.Today.Date ? T("On now") : T("starts"), national.First < Home.Today.Date ? Home.Today.Date : national.First, national.Open));
        return items.OrderBy(i => i.Date).ThenBy(i => i.Name).ToList();

        void Add(DataUser person, string what, DateTime date, int ahead, Func<string>? inFull = null)
        {
            if (IsNear(date, ahead)) items.Add(new(LinkFormatter.DisplayName(person), what, date, () => OpenPerson(person)) { InFull = inFull });
        }
    }

    private static bool IsNear(DateTime date, int ahead) => date <= Home.Today.Date.AddDays(ahead);

    private static DateTime DateOf(Il2CppSystem.DateTime date) => new DateTime(date.Ticks).Date;

    private static string Club(string? id) => (string.IsNullOrEmpty(id) ? null : DataTeams.Get(id)?.Name) ?? T("their club");

    internal static void OpenPerson(DataUser person)
    {
        if (person.TryCast<DataPlayer>() is { } player) GamePages.OpenPlayer(player);
        else if (person.TryCast<DataStaff>() is { } staff) GamePages.OpenStaff(staff);
    }

    // Finding them means looking at everyone in the game, so that is done once a day and after a new contract. Every loan and return is one.
    private static (IntPtr Club, long Day, long Contracts) _awayFor;
    private static List<DataUser> _away = new();

    internal static IEnumerable<DataUser> Away() => LentOut().Where(p => !Contracts.HasSigned(p));

    /// <summary>The club's own people who are on loan at another one.</summary>
    internal static IEnumerable<DataUser> LentOut()
    {
        var now = (GlobalValues.DataTeam.Pointer, GlobalValues.CurrentDate.Date.Ticks, MemberContract.StartedContractsVersion);
        if (now != _awayFor)
        {
            var everyone = DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot()
                .Concat<DataUser>(DataStaffs.List.Cast<Il2CppSystem.Collections.Generic.List<DataStaff>>().Snapshot());
            _away = everyone.Where(p => ContractEngine.IsOnLoan(p) && DataTeam.IsOwnedByUser(LoanEngine.ResolveLoanParentId(p.Contract))).ToList();
            _awayFor = now;
        }
        return _away.Where(p => ContractEngine.IsOnLoan(p) && !DataTeam.IsOwnedByUser(p.TeamId));
    }
}
