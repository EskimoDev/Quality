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
        internal string Role => InAcademy ? T($"{Job} in the academy") : Job;

        // In the middle of a sentence.
        private string Job => JobName(Person.TryCast<DataStaff>()?.Role);

        /// <param name="job">Null for a player.</param>
        internal static string JobName(StaffRole? job) => job switch
        {
            null => T("player"),
            StaffRole.Coach => T("coach"), StaffRole.Physiotherapist => T("physiotherapist"), StaffRole.Scout => T("scout"),
            StaffRole.Psychologist => T("psychologist"), StaffRole.Analyst => T("analyst"), StaffRole.PrManager => T("PR manager"),
            StaffRole.CFO => T("CFO"), StaffRole.Lawyer => T("lawyer"), StaffRole.EventManager => T("event manager"), StaffRole.CEO => T("CEO"),
            { } other => StaffRoleExtension.ToDisplayString(other),
        };

        internal string Until => T($"{new DateTime(Person.Contract.EndDate.Ticks):d MMMM yyyy}");
        internal string In => T(MonthsLeft, "1 month", $"{MonthsLeft} months");
    }

    /// <summary>Contracts that came down to 6, 3 or 1 months in this period, not counting its first day.</summary>
    internal static List<Ending> Reaching(DateTime after, DateTime to)
    {
        var ending = new List<Ending>();
        foreach (var (person, inAcademy, end) in Running(TypeContract.FULLTIME))
        {
            // If a long skip passed two of them, only the last one is news.
            var months = Notice.Where(m => end.AddMonths(-m) > after && end.AddMonths(-m) <= to).DefaultIfEmpty(0).Min();
            if (months > 0) ending.Add(new(person, inAcademy, months));
        }
        return ending.OrderBy(e => e.MonthsLeft).ThenBy(e => e.InAcademy).ThenBy(e => e.IsStaff).ToList();
    }

    /// <summary>Everyone in the main team and the academy on this kind of contract, with the day it ends, unless what comes next is already agreed.</summary>
    internal static IEnumerable<(DataUser Person, bool InAcademy, DateTime End)> Running(TypeContract type)
    {
        // Finished deals stay in the list. Read it once for both squads, only if someone qualifies.
        HashSet<string>? signed = null;
        foreach (var team in new[] { GlobalValues.DataTeam, GlobalValues.DataTeam?.GetAcademyTeam() })
        {
            if (team == null) continue;
            foreach (var person in team.GetAllMembers().Snapshot())
            {
                if (person.Contract is not { IsContract: true } contract || contract.TypeContract != type) continue;
                if (signed == null)
                {
                    signed = new(StringComparer.Ordinal);
                    foreach (var offer in DataOffers.ContractTransfers)
                        if (offer._isActiveNegolations) signed.Add(offer.UserId);
                }
                if (!signed.Contains(person.Id))
                    yield return (person, team.Id != GlobalValues.TeamId, new DateTime(contract.EndDate.Ticks).Date);
            }
        }
    }

    // Someone who has already agreed to a new contract, here or elsewhere, has nothing left to decide. The deal can wait past its date for a tournament.
    internal static bool HasSigned(DataUser person)
    {
        foreach (var offer in DataOffers.ContractTransfers) if (offer._isActiveNegolations && offer.UserId == person.Id) return true;
        return false;
    }
}
