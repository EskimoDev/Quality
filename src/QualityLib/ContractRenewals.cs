using System;
using System.Collections.Generic;
using System.Linq;

namespace QualityLib;

/// <summary>The club's current contracts and the game rules for making first renewal offers.</summary>
public sealed class ContractRenewals
{
    public const int MinMonths = 3, MaxMonths = 60;

    public enum Group { MainTeam, Academy, Staff }
    public enum WageRule { Current, Market, AboveMarket }

    public sealed record Member(string Id, string Name, string Role, Group Group, bool InAcademy,
        int Wage, int MarketWage, int? MonthsLeft, string? Blocked);

    public readonly record struct Terms(int Months, WageRule Rule, int AboveMarketPercent);
    public readonly record struct Payroll(long Now, long After, int Budget)
    {
        public bool Covered => After <= Budget;
    }

    public sealed record Omission(string Name, string Reason);
    public sealed record Result(int Sent, IReadOnlyList<Omission> LeftOut);

    private sealed record Entry(DataUser Person, string TeamId, DateTime? Ends, Member Member);

    private readonly Dictionary<string, Entry> _entries;
    private readonly DataTeam _club;
    private readonly DateTime _today;
    private readonly int _career, _wageLimit, _mainBudget, _academyBudget;

    public IReadOnlyList<Member> Members { get; }

    /// <summary>Wages are charged to separate first-team and academy budgets.</summary>
    public bool HasAcademy { get; }

    /// <summary>True when the game is in a career and can take new offers.</summary>
    public static bool Available => GameEvents.IsCareerOpen && !GlobalValues.IsTutorial
        && CalendarController.Instance is { IsDayInProgress: false } && ContractEngine.Instance != null;

    /// <summary>Reads the roster and market wages once so editing a selection is quick.</summary>
    public static ContractRenewals? Read() => Available && GlobalValues.DataTeam is { } club ? new(club) : null;

    private ContractRenewals(DataTeam club)
    {
        _club = club;
        _career = GameEvents.Career;
        _today = new DateTime(GlobalValues.CurrentDate.Ticks);
        _wageLimit = WageLimit();
        _mainBudget = DataFinances.LedgerOfUserSquad(club)?.WageBudget ?? 0;
        var academy = club.GetAcademyTeam();
        HasAcademy = academy != null;
        _academyBudget = academy == null ? 0 : DataFinances.LedgerOfUserSquad(academy)?.WageBudget ?? 0;

        var entries = new List<Entry>();
        Add(club, UserEventEngine.GetFirstTeamPayroll(club).Snapshot(), inAcademy: false);
        if (academy != null) Add(academy, academy.GetAllMembers().Snapshot(), inAcademy: true);
        _entries = entries.GroupBy(e => e.Member.Id).ToDictionary(g => g.Key, g => g.OrderByDescending(e => e.Person.TeamId == e.TeamId).First());
        Members = _entries.Values.OrderBy(e => e.Ends ?? DateTime.MaxValue).ThenBy(e => e.Member.Name)
            .Select(e => e.Member).ToList().AsReadOnly();

        void Add(DataTeam team, List<DataUser> people, bool inAcademy)
        {
            foreach (var person in people.Where(p => p != null))
            {
                var contract = person.Contract;
                var end = contract is { IsContract: true } ? new DateTime(contract.EndDate.Ticks).Date : (DateTime?)null;
                var staff = person.TryCast<DataStaff>();
                var group = staff != null ? Group.Staff : inAcademy ? Group.Academy : Group.MainTeam;
                var role = staff != null ? StaffRoleExtension.ToDisplayString(staff.Role, staff.IsMale)
                    : person.TryCast<DataPlayer>() is { } player ? EnumExtensions.ToDisplay(player.MainRole) : "Player";
                // This is the base wage the offer window's scout uses before term and scout adjustments.
                var market = person.ComputeWage(club.Id, false);
                var member = new Member(person.Id, LinkFormatter.DisplayName(person), role, group, inAcademy,
                    contract?.Salary ?? 0, market, end is { } date ? MonthsLeft(date) : null, Blocked(person, team.Id));
                entries.Add(new(person, team.Id, end, member));
            }
        }
    }

    private int MonthsLeft(DateTime end)
    {
        var today = _today.Date;
        if (end <= today) return 0;
        var months = (end.Year - today.Year) * 12 + end.Month - today.Month;
        if (today.AddMonths(months) < end) return months + 1;
        return months;
    }

    /// <summary>Applies the wage rule and caps it at the same limit as the game window.</summary>
    public int Wage(Member member, Terms terms)
    {
        var wage = terms.Rule switch
        {
            WageRule.Current => member.Wage,
            WageRule.AboveMarket => ((long)member.MarketWage * (100L + Math.Max(0, terms.AboveMarketPercent)) + 50) / 100,
            _ => member.MarketWage,
        };
        return (int)Math.Clamp(wage, 0, _wageLimit);
    }

    /// <summary>Projects the monthly payroll if all selected, eligible offers take effect.</summary>
    public (Payroll Main, Payroll Academy) Project(IReadOnlySet<string> selected, Terms terms)
    {
        long mainNow = 0, mainAfter = 0, academyNow = 0, academyAfter = 0;
        foreach (var member in Members)
        {
            var after = member.Blocked == null && selected.Contains(member.Id) ? Wage(member, terms) : member.Wage;
            if (member.InAcademy) { academyNow += member.Wage; academyAfter += after; }
            else { mainNow += member.Wage; mainAfter += after; }
        }
        return (new(mainNow, mainAfter, _mainBudget), new(academyNow, academyAfter, _academyBudget));
    }

    /// <summary>Sends each selected offer through the game's own engine. Call only in response to the player's Send click.</summary>
    public Result Send(IReadOnlySet<string> selected, Terms terms)
    {
        if (selected.Count == 0) return new(0, Array.Empty<Omission>());
        var sent = 0;
        var omitted = new List<Omission>();
        var sameDay = Available && GameEvents.Career == _career && GlobalValues.DataTeam?.Pointer == _club.Pointer
            && GlobalValues.CurrentDate.Ticks == _today.Ticks;
        var months = Math.Clamp(terms.Months, MinMonths, MaxMonths);
        var date = sameDay ? ContractOfferPopup.ResolveReofferDate(default, GlobalValues.CurrentDate) : default;
        foreach (var member in Members)
        {
            if (!selected.Contains(member.Id))
            {
                if (member.Blocked != null) omitted.Add(new(member.Name, member.Blocked));
                continue;
            }
            if (!sameDay) { omitted.Add(new(member.Name, "Career or day changed")); continue; }

            var entry = _entries[member.Id];
            var wage = Wage(member, terms);
            var before = 0;
            var tried = false;
            string? why;
            try
            {
                why = member.Blocked ?? Blocked(entry.Person, entry.TeamId);
                if (why == null && wage > WageLimit()) why = "Wage limit changed";
                if (why == null && wage == 0) why = "The offer would be $0";
                if (why == null && terms.Rule == WageRule.Current && entry.Person.Contract.Salary != member.Wage) why = "Current wage changed";
                if (why != null) { omitted.Add(new(member.Name, why)); continue; }
                before = DataOffers.ContractOffers.Count;
                tried = true;
                ContractEngine.Instance.CreateContractOffer(entry.Person, TypeContract.FULLTIME, months, 0, wage,
                    date, 0, 0, 0, 0, member.InAcademy && member.Group != Group.Staff);
                why = "Game declined to send";
            }
            catch (Exception e)
            {
                Plugin.Logger.LogError($"Could not send a contract to {member.Name}: {e}");
                why = "Game error while sending";
            }

            if (tried && WasSent(member.Id, before)) sent++;
            else omitted.Add(new(member.Name, why));
        }
        return new(sent, omitted.AsReadOnly());
    }

    /// <summary>
    /// The game can return without sending, and it queues an offer before it writes the email. An offer left without its email is taken out
    /// again, because nobody could see it.
    /// </summary>
    private static bool WasSent(string userId, int before)
    {
        var offers = DataOffers.ContractOffers;
        for (var i = offers.Count - 1; i >= before; i--)
        {
            var offer = offers[i];
            if (offer.UserId != userId) continue;
            if (DataEmails.Emails.Snapshot().FindLast(e => e?.Content?.TryCast<ContractOfferContent>()?._contractId == offer.Id) != null) return true;
            offer.IsActiveNegolations = false; // Also makes the game look again at who is in talks.
            offers.RemoveAt(i);
        }
        return false;
    }

    private static int WageLimit() => (int)Math.Clamp(2L * DataFinances.WageBudget, 0, int.MaxValue);

    private static string? Blocked(DataUser person, string teamId)
    {
        if (person.TeamId != teamId || !DataTeam.IsOwnedByUser(teamId)) return "Outside your club";
        if (ContractEngine.IsOnLoan(person)) return "On loan";
        if (person.TryCast<DataPlayer>() is { } player && (player.WillRetire || player.Retired)) return "Retiring";
        if (DataOffers.ReturnIsUserInTransfers(person)) return "Already signed";
        if (DataOffers.HasActiveNegotiations(person)) return "Already in talks";
        if (IsBanned(DataOffers.BanTeams, teamId) || IsBanned(DataOffers.BanPlayers, person.Id)) return "Refusal cooldown";
        if (person.Contract is not { IsContract: true }) return "No current contract";
        if (DataTalks.GetAllPromisesFromUser(person.Id).Snapshot().Any(p => p.FinishDate.Ticks >= GlobalValues.CurrentDate.Ticks
            && p.Subject is DialogSubject.wage_demand or DialogSubject.contract_renewal or DialogSubject.contract_renewal_newcomer)) return "Contract promise";

        if (!ContractEngine.IsContractOfferBlocked(person)) return CanBeEmailed(person) ? null : "Can't be emailed";
        if (person.TryCast<DataStaff>()?.Role == StaffRole.CEO) return "CEO auto-renews";
        if (MarketBook.MayApproachAfterMove(person, GlobalValues.DataTeam) != MarketVerdict.Allowed) return "Just signed";
        if (MarketBook.MayManagerSignForeigner(person) != MarketVerdict.Allowed) return "Compatriots only";
        if (MarketBook.MayManagerReSign(person) != MarketVerdict.Allowed) return "Recently released";
        return "Game blocks offers";
    }

    // EmailAuthorFactory.Create makes an email address out of these, and throws without them.
    private static bool CanBeEmailed(DataUser person) =>
        (person.TryCast<DataPlayer>() == null || person.Nick != null) && DataTeams.Get(person.TeamId) is not { Nick: null };

    // What IsInBanTeam and IsInBanPlayer look for. Those return a Nullable, and the interop throws on an empty one.
    private static bool IsBanned(Il2CppSystem.Collections.Generic.List<BanList> bans, string id)
    {
        var today = GlobalValues.CurrentDate.Date.Ticks;
        return bans.Snapshot().Any(ban => ban != null && ban.EntityId == id && ban.DateEnd.Ticks > today);
    }
}
