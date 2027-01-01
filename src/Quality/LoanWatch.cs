using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>How a loan has gone so far. The game keeps the loan itself, but not what the player was like when it began.</summary>
internal sealed class LoanNote
{
    /// <summary>The game's id for the deal. Another id means another loan.</summary>
    public string Deal { get; set; } = "";

    /// <summary>The first day that counts. That is later than the start if nobody was looking when the loan began.</summary>
    public DateTime From { get; set; }
    public bool Late { get; set; }

    /// <summary>The skills on that day, by the game's name for them.</summary>
    public Dictionary<string, float> Skills { get; set; } = new();

    public int Matches { get; set; }
    public int Maps { get; set; }
    public int Rounds { get; set; }

    /// <summary>Rating times rounds, so that it adds up.</summary>
    public double Score { get; set; }

    /// <summary>The newest match that was looked at.</summary>
    public string LastMatch { get; set; } = "";
}

/// <summary>A Home panel about the club's players on loan elsewhere and the ones it has on loan. It only reads the career.</summary>
internal sealed class LoanWatch
{
    private sealed record Loan(DataPlayer Player, bool IsAway, string? ClubId, DateTime End, LoanNote Note, double Change);

    internal readonly ConfigEntry<bool> On;
    private List<Loan> _loans = new();
    private IntPtr _career;
    private (long Day, long Contracts) _readFor;

    /// <param name="isWatching">Whether Home has the panel, by its own switch or in the player's layout.</param>
    internal LoanWatch(ConfigFile file, string section, Func<bool> isWatching)
    {
        On = file.Bind(section, "LoanWatch", false, "How your players on loan at other clubs are doing, and the ones you have on loan.");
        // Home can be drawn just before the career's own data is ready.
        GameEvents.CareerOpened += Open;
        ClubMove.After += (_, _) => Open();
        void Open()
        {
            (_career, _readFor) = (GlobalValues.DataTeam.Pointer, default);
            if (isWatching()) HomePanels.Refresh();
        }
    }

    internal bool HasLoans => Read().Count > 0;

    /// <summary>Another number once the look at the end of a day has changed something, as Home can be drawn earlier on that day.</summary>
    internal int State() => Read().Aggregate(LoanSeats.Missing().Aggregate(0, (sum, l) => HashCode.Combine(sum, l.Key)), (sum, l) => HashCode.Combine(sum, l.Player.Id, l.End, l.Note.Matches, l.Note.Score, l.Change));

    /// <summary>Looks at every loan once the day is done, also on days when nobody opens Home.</summary>
    internal void Look()
    {
        (_career, _readFor) = (GlobalValues.DataTeam.Pointer, default);
        Read();
    }

    internal void Draw(Panel panel, HomeSize? size)
    {
        var loans = Read();
        if (loans.Count == 0)
        {
            panel.Note(T("Nobody is on loan, at your club or from it."));
            return;
        }
        const float titles = 26f, row = 40f, space = 10f; // Of each table.
        var room = Home.Room(size);
        var noSeat = LoanSeats.Missing().Select(l => l.Player.Id).ToHashSet();
        var (away, here) = (loans.Where(l => l.IsAway).ToList(), loans.Where(l => !l.IsAway).ToList());
        if (size != null && (away.Count == 0 || here.Count == 0)) Table(panel, Home.Title(size, away.Count > 0 ? T("Out on loan") : T("On loan here")), loans);
        else if (2f * (titles + space) + loans.Count * row > room) panel.Scroll(room, Both); // The titles of the second table scroll with it.
        else Both(panel);
        if (size != null) return;
        var late = loans.Where(l => l.Note.Late).ToList();
        if (late.Count > 0) panel.Note(T($"The loan had already begun, so this counts from a later day: {string.Join(", ", late.Select(l => T($"{l.Player.Nick} from {l.Note.From:d MMM yyyy}")))}."));

        void Both(Panel on)
        {
            foreach (var (title, some) in new[] { (T("Out on loan"), away), (T("On loan here"), here) })
            {
                if (some.Count == 0) continue;
                Table(on, title, some);
                on.Space();
            }
        }

        void Table(Panel on, string title, List<Loan> some)
        {
            // Two tables have titles at every size, as nothing else says which is which.
            string Name(string column) => title == "" ? "" : column;
            var columns = new Column[] { new(title) { FitText = true }, new("", 44f), new(Name(T("Matches")), 62f, Right: true), new(Name(T("Rating")), 58f, Right: true), new(Name(T("Skills")), 50f, Right: true), new(Name(T("Ends")), noSeat.Count > 0 ? 146f : 116f, Right: true) { FitText = true } };
            on.ScrollingTable(on == panel ? room : float.MaxValue, columns, some.Count, (rows, at) =>
            {
                var (player, _, club, end, note, change) = some[at];
                var few = note.Maps < MatchReport.FewMaps;
                var rating = note.Rounds == 0 ? 0 : note.Score / note.Rounds;
                var rounded = Math.Round(change, 1) + 0.0; // Never "-0".
                rows.Row(new Cell[]
                {
                    player.Nick, string.IsNullOrEmpty(club) ? "" : Cell.Team(club), new($"{note.Matches}", few ? Tone.Soft : Tone.Normal),
                    note.Maps == 0 ? new("-", Tone.Soft) : few ? new(T($"{rating:0.00}"), Tone.Soft) : Cell.Rating(rating),
                    new(T($"{rounded:+0.0;-0.0;0}"), rounded > 0 ? Tone.Good : rounded < 0 ? Tone.Bad : Tone.Soft),
                    noSeat.Contains(player.Id) ? new(T($"no seat, {end:d MMM yyyy}"), Tone.Bad) : new(T($"{end:d MMM yyyy}"), Tone.Soft),
                }, onClick: () => GamePages.OpenPlayer(player));
            });
        }
    }

    /// <summary>Works it out once a day and after a new contract. Every loan and return is one.</summary>
    private List<Loan> Read()
    {
        if (GlobalValues.DataTeam.Pointer != _career) return new();
        var today = Home.Today.Date;
        var now = (today.Ticks, MemberContract.StartedContractsVersion);
        if (now == _readFor) return _loans;

        var notes = Notes.Kept.Value;
        // A loan that wasn't there yesterday is new, even if its deal had to wait past its date.
        var watched = notes.LoansSeen >= today.AddDays(-1);
        // Only the end of the loan itself makes its numbers go away.
        var kept = notes.Loans.Where(n => DataPlayers.Get(n.Key) is { } player && ContractEngine.IsOnLoan(player) && DealOf(player) == n.Value.Deal).ToDictionary(n => n.Key, n => n.Value);
        var loans = new List<Loan>();
        foreach (var (player, isAway) in OnLoan())
        {
            if (!kept.TryGetValue(player.Id, out var note))
            {
                var (deal, before) = (DealOf(player), notes.Loans.GetValueOrDefault(player.Id)?.Deal);
                note = new() { Deal = deal, From = today, Late = !watched && DateOf(player.Contract.StartDate) < today, Skills = Skills.ToDictionary(s => $"{s}", s => player.Attributes.GetValue(s)) };
                Plugin.Logger.LogInfo($"Loan watch: {player.Nick} counts from {today:yyyy-MM-dd}, deal {deal}, before that {before ?? "none"}.");
            }
            var owner = LoanEngine.ResolveLoanParentId(player.Contract);
            Count(player, owner, note);
            kept[player.Id] = note;
            var change = Skills.Sum(s => note.Skills.TryGetValue($"{s}", out var then) ? (double)player.Attributes.GetValue(s) - then : 0);
            loans.Add(new(player, isAway, isAway ? player.TeamId : owner, DateOf(player.Contract.EndDate), note, change));
        }
        (notes.Loans, notes.LoansSeen) = (kept, today);
        (_loans, _readFor) = (loans.OrderBy(l => l.End).ThenBy(l => l.Player.Nick).ToList(), now);
        return _loans;
    }

    /// <summary>Everything a coach, psychologist or physiotherapist can train.</summary>
    private static IEnumerable<AttributeType> Skills => Training.Roles.SelectMany(role => Training.SkillsFor(role)).Distinct();

    private static IEnumerable<(DataPlayer Player, bool IsAway)> OnLoan()
    {
        foreach (var person in ComingUp.LentOut())
            if (person.TryCast<DataPlayer>() is { } player) yield return (player, true);
        foreach (var player in GlobalValues.DataTeam.GetAllPlayersAndAcademy().Snapshot())
            if (ContractEngine.IsOnLoan(player) && !DataTeam.IsOwnedByUser(LoanEngine.ResolveLoanParentId(player.Contract))) yield return (player, false);
    }

    /// <summary>Adds the matches since the last look, newest first, so each one is read once.</summary>
    private static void Count(DataPlayer player, string? owner, LoanNote note)
    {
        if (PlayerStatsDatabase.Get(player.Id)?.OverAll?._matchHistory is not { Count: > 0 } history) return;
        var (matches, maps, rounds, score) = (0, 0, 0, 0.0);
        for (var i = history.Count - 1; i >= 0 && history[i] != note.LastMatch; i--)
        {
            // A match the game no longer has is older than all it still has.
            if (MatchStorage.Get(history[i]) is not { } match || new DateTime(match.Date.Ticks) < note.From) break;
            if (!match.IsMatchOver || match.Type is TypeMatch.TRAINING or TypeMatch.QUALIFICATION) continue;
            var stats = default(PlayerStats);
            foreach (var map in match.MapStats.Snapshot())
            {
                if (map?._playerStats == null || !map._playerStats.TryGetValue(player.Id, out var record) || record == null) continue;
                if (map.GetPlayerTeam(player.Id) != owner) stats += PlayerStats.Of(record); // On the first day they may still have played for their own club.
            }
            if (stats.Maps == 0) continue;
            (matches, maps, rounds, score) = (matches + 1, maps + stats.Maps, rounds + stats.Rounds, score + stats.Rating * stats.Rounds);
        }
        (note.Matches, note.Maps, note.Rounds, note.Score) = (note.Matches + matches, note.Maps + maps, note.Rounds + rounds, note.Score + score);
        note.LastMatch = history[history.Count - 1];
    }

    internal static string DealOf(DataPlayer player) => player.Contract.CurrentOffer?.Id ?? $"{DateOf(player.Contract.StartDate):yyyy-MM-dd}";

    internal static DateTime DateOf(Il2CppSystem.DateTime date) => new DateTime(date.Ticks).Date;
}
