using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;

namespace Quality;

/// <summary>Finds the club's contracts that are running out.</summary>
internal static class Contracts
{
    // The game uses the same three for the emails it sends about players.
    private static readonly int[] Notice = { 6, 3, 1 };

    internal sealed record Ending(DataUser Person, bool InAcademy, int MonthsLeft)
    {
        internal string Name => LinkFormatter.DisplayName(Person); // Staff have no nickname.
        internal bool IsStaff => Person.TryCast<DataStaff>() != null;
        internal string Role => (Person.TryCast<DataStaff>() is { } staff ? StaffRoleExtension.ToDisplayString(staff.Role).ToLowerInvariant() : "player") + (InAcademy ? " in the academy" : "");
        internal string Until => $"{new DateTime(Person.Contract.EndDate.Ticks):d MMMM yyyy}";
        internal string In => MonthsLeft == 1 ? "1 month" : $"{MonthsLeft} months";
    }

    /// <summary>Contracts that came down to 6, 3 or 1 months in this period, not counting its first day.</summary>
    internal static List<Ending> Reaching(DateTime after, DateTime to)
    {
        var ending = new List<Ending>();
        foreach (var team in new[] { GlobalValues.DataTeam, GlobalValues.DataTeam?.GetAcademyTeam() })
        {
            if (team == null) continue;
            foreach (var person in team.GetAllMembers())
            {
                if (person.Contract is not { IsContract: true, TypeContract: TypeContract.FULLTIME } contract || HasSigned(person)) continue;
                var end = new DateTime(contract.EndDate.Ticks).Date;
                // If a long skip passed two of them, only the last one is news.
                var months = Notice.Where(m => end.AddMonths(-m) > after && end.AddMonths(-m) <= to).DefaultIfEmpty(0).Min();
                if (months > 0) ending.Add(new(person, team.Id != GlobalValues.TeamId, months));
            }
        }
        return ending.OrderBy(e => e.MonthsLeft).ThenBy(e => e.InAcademy).ThenBy(e => e.IsStaff).ToList();
    }

    // Someone who has already agreed to a new contract, here or elsewhere, has nothing left to decide.
    private static bool HasSigned(DataUser person)
    {
        foreach (var offer in DataOffers.ContractTransfers) if (offer.UserId == person.Id && offer.TransferDate.Ticks >= GlobalValues.CurrentDate.Ticks) return true;
        return false;
    }
}
