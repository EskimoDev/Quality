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
    private readonly long _ceoWage;

    /// <summary>Everyone on the payroll of both teams except the CEO, whose contract the game renews by itself.</summary>
    public IReadOnlyList<Member> Members { get; }

    /// <summary>The academy has a purse of its own, but the game takes whatever that can't pay from the club's wage budget.</summary>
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
        _today = Today;
        _wageLimit = WageLimit();
        _mainBudget = DataFinances.LedgerOfUserSquad(club)?.WageBudget ?? 0;
        var academy = club.GetAcademyTeam();
        HasAcademy = academy != null;
        _academyBudget = academy == null ? 0 : DataFinances.LedgerOfUserSquad(academy)?.WageBudget ?? 0;

        var entries = new List<Entry>();
        var payroll = UserEventEngine.GetFirstTeamPayroll(club).Snapshot();
        _ceoWage = payroll.Where(IsCeo).Sum(p => (long)(p.Contract?.Salary ?? 0));
        Add(club, payroll, inAcademy: false);
        if (academy != null) Add(academy, academy.GetAllMembers().Snapshot(), inAcademy: true);
        _entries = entries.GroupBy(e => e.Member.Id).ToDictionary(g => g.Key, g => g.OrderByDescending(e => e.Person.TeamId == e.TeamId).First());
        Members = _entries.Values.OrderBy(e => e.Ends ?? DateTime.MaxValue).ThenBy(e => e.Member.Name)
            .Select(e => e.Member).ToList().AsReadOnly();

        void Add(DataTeam team, List<DataUser> people, bool inAcademy)
        {
            foreach (var person in people.Where(p => p != null && !IsCeo(p)))
            {
                var contract = person.Contract;
                var end = contract is { IsContract: true } ? new DateTime(contract.EndDate.Ticks).Date : (DateTime?)null;
                var staff = person.TryCast<DataStaff>();
                var group = staff != null ? Group.Staff : inAcademy ? Group.Academy : Group.MainTeam;
                var role = staff != null ? Translations.NameOf(staff.Role)
                    : person.TryCast<DataPlayer>() is { } player ? T(EnumExtensions.ToDisplay(player.MainRole)) : T("Player");
                // This is the base wage the offer window's scout uses before term and scout adjustments.
                var market = person.ComputeWage(club.Id, false);
                var member = new Member(person.Id, LinkFormatter.DisplayName(person), role, group, inAcademy,
                    contract?.Salary ?? 0, market, end is { } date ? MonthsLeft(date) : null, Blocked(person, team.Id));
                entries.Add(new(person, team.Id, end, member));
            }
        }
    }

    private static bool IsCeo(DataUser? person) => person?.TryCast<DataStaff>()?.Role == StaffRole.CEO;

    // The game's clock also moves on by minutes while nothing happens.
    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    private int MonthsLeft(DateTime end)
    {
        var today = _today;
        if (end <= today) return 0;
        var months = (end.Year - today.Year) * 12 + end.Month - today.Month;
        if (today.AddMonths(months) < end) return months + 1;
        return months;
    }

    /// <summary>The highest wage the game's own window accepts: twice the wage budget.</summary>
    public int MostPerMonth => _wageLimit;

    /// <summary>Why this person can't get an offer on these terms, or null. The game's window turns down a wage over the limit, so it isn't lowered here either.</summary>
    public string? WhyNot(Member member, Terms terms) => member.Blocked ?? WhyNot(Wage(member, terms), _wageLimit);

    /// <summary>
    /// Why the game's own page can't offer this person a contract now, or null. Unlike in <see cref="Member.Blocked"/>, your promise of a new contract
    /// is no reason, as an offer is how you keep it.
    /// </summary>
    public string? WhyNotAlone(Member member) => _entries.TryGetValue(member.Id, out var entry) ? Blocked(entry.Person, entry.TeamId, alone: true) : member.Blocked;

    private static string? WhyNot(int wage, int limit) => wage == 0 ? T("The offer would be $0") : wage > limit ? T("Over the wage limit") : null;

    /// <summary>What the wage rule comes to.</summary>
    public int Wage(Member member, Terms terms)
    {
        var wage = terms.Rule switch
        {
            WageRule.Current => member.Wage,
            WageRule.AboveMarket => ((long)member.MarketWage * (100L + Math.Max(0, terms.AboveMarketPercent)) + 50) / 100,
            _ => member.MarketWage,
        };
        return (int)Math.Clamp(wage, 0, int.MaxValue);
    }

    /// <summary>
    /// Projects the monthly payroll if all selected, eligible offers take effect. The first is what the club's wage budget pays, and includes the
    /// part of the academy's wages that its own purse can't. The second is what that purse pays.
    /// </summary>
    public (Payroll Main, Payroll Academy) Project(IReadOnlySet<string> selected, Terms terms)
    {
        // The CEO gets no offers, but the game pays them from the same budget.
        long mainNow = _ceoWage, mainAfter = _ceoWage, academyNow = 0, academyAfter = 0;
        foreach (var member in Members)
        {
            var after = selected.Contains(member.Id) && WhyNot(member, terms) == null ? Wage(member, terms) : member.Wage;
            if (member.InAcademy) { academyNow += member.Wage; academyAfter += after; }
            else { mainNow += member.Wage; mainAfter += after; }
        }
        var purse = Math.Max(0, _academyBudget);
        long ownNow = Math.Min(academyNow, purse), ownAfter = Math.Min(academyAfter, purse);
        return (new(mainNow + academyNow - ownNow, mainAfter + academyAfter - ownAfter, _mainBudget), new(ownNow, ownAfter, purse));
    }

    /// <summary>Sends each selected offer through the game's own engine. Call only in response to the player's Send click.</summary>
    public Result Send(IReadOnlySet<string> selected, Terms terms)
    {
        if (selected.Count == 0) return new(0, Array.Empty<Omission>());
        var sent = 0;
        var omitted = new List<Omission>();
        var sameDay = Available && GameEvents.Career == _career && GlobalValues.DataTeam?.Pointer == _club.Pointer
            && Today == _today;
        var months = Math.Clamp(terms.Months, MinMonths, MaxMonths);
        var date = sameDay ? ContractOfferPopup.ResolveReofferDate(default, GlobalValues.CurrentDate) : default;
        foreach (var member in Members)
        {
            if (!selected.Contains(member.Id))
            {
                if (member.Blocked != null) omitted.Add(new(member.Name, member.Blocked));
                continue;
            }
            if (!sameDay) { omitted.Add(new(member.Name, T("Career or day changed"))); continue; }

            var entry = _entries[member.Id];
            var wage = Wage(member, terms);
            var before = 0;
            var tried = false;
            string? why;
            try
            {
                why = member.Blocked ?? Blocked(entry.Person, entry.TeamId) ?? WhyNot(wage, WageLimit());
                if (why == null && terms.Rule == WageRule.Current && entry.Person.Contract.Salary != member.Wage) why = T("Current wage changed");
                if (why != null) { omitted.Add(new(member.Name, why)); continue; }
                before = DataOffers.ContractOffers.Count;
                tried = true;
                ContractEngine.Instance.CreateContractOffer(entry.Person, TypeContract.FULLTIME, months, 0, wage,
                    date, 0, 0, 0, 0, member.InAcademy && member.Group != Group.Staff);
                why = T("Game declined to send");
            }
            catch (Exception e)
            {
                Plugin.Logger.LogError($"Could not send a contract to {member.Name}: {e}");
                why = T("Game error while sending");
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

    // The game keeps wages as 32-bit fractions. One close to the highest whole number comes back negative.
    private static int WageLimit() => (int)Math.Clamp(2L * DataFinances.WageBudget, 0, 1_000_000_000);

    /// <param name="alone">For an offer to this one person, which a promise doesn't stand in the way of.</param>
    private static string? Blocked(DataUser person, string teamId, bool alone = false)
    {
        if (person.TeamId != teamId || !DataTeam.IsOwnedByUser(teamId)) return T("Outside your club");
        if (ContractEngine.IsOnLoan(person)) return T("On loan");
        if (person.TryCast<DataPlayer>() is { } player && (player.WillRetire || player.Retired)) return T("Retiring");
        if (DataOffers.ReturnIsUserInTransfers(person)) return T("Already signed");
        if (DataOffers.HasActiveNegotiations(person)) return T("Already in talks");
        if (IsInCooldown(person)) return T("Refusal cooldown");
        if (person.Contract is not { IsContract: true }) return T("No current contract");
        if (!alone && DataTalks.GetAllPromisesFromUser(person.Id).Snapshot().Any(p => p.FinishDate.Ticks >= Today.Ticks
            && p.Subject is DialogSubject.wage_demand or DialogSubject.contract_renewal or DialogSubject.contract_renewal_newcomer)) return T("Contract promise");

        if (!ContractEngine.IsContractOfferBlocked(person)) return CanBeEmailed(person) ? null : T("Can't be emailed");
        return WhyMarketRefuses(person) ?? T("Game blocks offers");
    }

    /// <summary>Why the market lets nobody at your club deal with this person, or null.</summary>
    internal static string? WhyMarketRefuses(DataUser person) =>
        MarketBook.MayApproachAfterMove(person, GlobalValues.DataTeam) != MarketVerdict.Allowed ? T("Just signed")
        : MarketBook.MayManagerSignForeigner(person) != MarketVerdict.Allowed ? T("Compatriots only")
        : MarketBook.MayManagerReSign(person) != MarketVerdict.Allowed ? T("Recently released") : null;

    /// <summary>Whether this person or their club has broken off talks with you, and won't start new ones yet.</summary>
    internal static bool IsInCooldown(DataUser person) =>
        (!string.IsNullOrEmpty(person.TeamId) && IsBanned(DataOffers.BanTeams, person.TeamId)) || IsBanned(DataOffers.BanPlayers, person.Id);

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
