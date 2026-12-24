using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>
/// The game releases a player who comes back from loan to a full squad, for nothing, and warns at most a month before. This finds those loans in time and
/// sends an email. It only reads the career.
/// </summary>
internal sealed class LoanSeats
{
    internal const int Days = 14;

    internal sealed record Return(DataPlayer Player, DataTeam Team, DateTime End)
    {
        internal string Key => $"loan seat {Player.Id} {LoanWatch.DealOf(Player)}";
    }

    internal readonly ConfigEntry<bool> On;
    private static bool _failed;

    internal LoanSeats(ConfigFile file, string section)
    {
        On = file.Bind(section, "LoanSeatWarnings", true, "Sends an email when a player comes back from loan soon and the squad will be full.");
        DayAdvance.After(Plugin.Id, Look);
    }

    /// <summary>Loans from the main team and the academy that end soon, without a seat for the player on that day.</summary>
    internal static List<Return> Missing() => Check() ?? new();

    private static List<Return>? Check()
    {
        try { return Find(); }
        catch (Exception e)
        {
            if (!_failed) Plugin.Logger.LogWarning($"Could not check the seats for players on loan, so nothing warns about them. {e}");
            _failed = true;
            return null;
        }
    }

    private void Look()
    {
        if (!On.Value) return;
        if (Check() is not { } missing) return; // Otherwise the next good check would send every email again.
        var told = Notes.Kept.Value.LoanSeats;
        told.RemoveAll(key => missing.All(l => l.Key != key)); // There is a seat again, or the loan is over.
        foreach (var loan in missing.Where(l => !told.Contains(l.Key)))
        {
            told.Add(loan.Key);
            Emails.Send(T($"No seat for {LinkFormatter.DisplayName(loan.Player)}"),
                T($"The loan of {Emails.Link(loan.Player)} ends on {loan.End:d MMMM yyyy}, and the squad of {loan.Team.Name} has no free seat for that day so far. Players you have agreed to sell aren't counted.\n\nIf no seat is free when the player comes back, the contract ends and the player leaves for nothing."));
        }
    }

    private static List<Return> Find()
    {
        var today = Home.Today.Date;
        var loans = new List<Return>();
        foreach (var person in ComingUp.Away())
            if (person.TryCast<DataPlayer>() is { } player && DataTeams.Get(LoanEngine.ResolveLoanParentId(player.Contract)) is { } team)
                loans.Add(new(player, team, LoanWatch.DateOf(player.Contract.EndDate)));
        return loans.Where(l => l.End <= today.AddDays(Days) && !HasSeat(l)).OrderBy(l => l.End).ToList();

        // On each day the game first brings in the transfers and then ends the loans, in no order that helps. So who goes home on the same day may still be in the way.
        bool HasSeat(Return loan)
        {
            var next = today.AddDays(1); // A loan the game holds past its end can end then at the earliest, together with a guest's.
            var (team, day) = (loan.Team, loan.End < next ? next : loan.End);
            var arriving = SkipDeals.Booked(team).Count(b => LoanWatch.DateOf(b.TransferDate) <= day && b.User?.TryCast<DataPlayer>() != null && !team.FullSquad.Contains(b.UserId));
            var leaving = day == next ? 0 : Contracts.Running(TypeContract.LOAN).Count(g => g.InAcademy == (team.Id != GlobalValues.TeamId) && g.End < day && g.Person.TryCast<DataPlayer>() != null);
            var returning = loans.Count(l => l.Team.Id == team.Id && l.End <= day);
            return returning <= LoanEngine.FreeSeatsAtHome(team) - arriving + leaving;
        }
    }
}
