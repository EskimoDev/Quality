using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;

namespace Quality;

/// <summary>A column of the table on the Scouting page, and what its rows can be in order of.</summary>
internal enum ScoutingColumn { Nick, Role, Club, Skill, Potential, Age, Rating, Wage, Price, Maps, KillsPerDeath, Damage, Kast, Opening, Until, MonthsLeft, Situation }

/// <param name="Wage">For a month.</param>
/// <param name="Words">What the scout says about it in the game.</param>
internal sealed record ScoutAdvice(int? Wage, bool? WouldJoin, string? Words);

/// <summary>Whom the club needs, and what a click puts into the sentence.</summary>
/// <param name="Person">Whose place it is, or null if nobody has it.</param>
/// <param name="Job">Only for staff.</param>
internal sealed record ScoutingNeed(ScoutingPerson? Person, string Name, string Text, string Number, UnityEngine.Color Ink, PlayerRoles Role, ScoutingSituation Situation, StaffRole Job = StaffRole.None);

internal sealed record ScoutingNews(ScoutingPerson Person, string Text, string Number, UnityEngine.Color Ink);

/// <summary>What the Scouting page shows about people and the own club. What the scout can't judge is a question mark.</summary>
internal sealed class ScoutingFacts
{
    internal const int MostColumns = 6;
    private const int EndsSoon = 6; // Months of a contract.
    private const int AdviceMonths = 12; // The length of the contract the scout is asked about.
    private const int Five = 5, MostNeeds = 3, MostNews = 6;

    private readonly StatsAnswer _period, _strong;
    private readonly Dictionary<string, ScoutAdvice> _advice = new();
    private SquadFacts? _own;
    private List<ScoutingPerson>? _ours;
    private readonly Dictionary<ScoutingColumn, StatNumber> _numbers = new()
    {
        [ScoutingColumn.Rating] = StatNumber.Rating, [ScoutingColumn.KillsPerDeath] = StatNumber.KillsToDeaths, [ScoutingColumn.Damage] = StatNumber.Damage,
        [ScoutingColumn.Kast] = StatNumber.Kast, [ScoutingColumn.Opening] = StatNumber.OpeningDuels,
    };

    /// <summary>Whether numbers from matches are still missing.</summary>
    internal bool IsReading { get; }

    /// <summary>The name of the period the numbers are from, such as "Last 3 months".</summary>
    internal string Period { get; }

    /// <summary>The own club with its form over 3 and 12 months, read when it is needed.</summary>
    private SquadFacts Own => _own ??= new(GlobalValues.DataTeam, 3);

    /// <summary>The players of the own team, whose contract ends first at the top.</summary>
    private List<ScoutingPerson> Ours => _ours ??= ScoutingPeople.Everyone(false).Where(p => p.TeamId == GlobalValues.TeamId).OrderBy(p => p.ContractEnd ?? DateTime.MaxValue).ToList();

    internal ScoutingFacts(StatsQuestion question, string period)
    {
        Period = period;
        _period = Statistics.In(question);
        var wasShort = Statistics.IsReading;
        _strong = Statistics.In(question with { Tiers = EventTiers.Big | EventTiers.Tier2 });
        IsReading = Statistics.IsReading;
        // Each question reads on a little, so the second one can have finished what the first one still lacked.
        if (wasShort && !IsReading) _period = Statistics.In(question);
    }

    // Columns

    internal static ScoutingColumn[] ColumnsOf(SquadTab tab, bool staff) => tab switch
    {
        SquadTab.Form => new[] { ScoutingColumn.Rating, ScoutingColumn.Maps, ScoutingColumn.KillsPerDeath, ScoutingColumn.Damage, ScoutingColumn.Kast, ScoutingColumn.Opening },
        SquadTab.Contracts when staff => new[] { ScoutingColumn.Until, ScoutingColumn.MonthsLeft, ScoutingColumn.Wage, ScoutingColumn.Price },
        SquadTab.Contracts => new[] { ScoutingColumn.Until, ScoutingColumn.MonthsLeft, ScoutingColumn.Wage, ScoutingColumn.Price, ScoutingColumn.Situation },
        _ when staff => new[] { ScoutingColumn.Age, ScoutingColumn.Wage, ScoutingColumn.Price },
        _ => new[] { ScoutingColumn.Potential, ScoutingColumn.Age, ScoutingColumn.Rating, ScoutingColumn.Wage, ScoutingColumn.Price },
    };

    /// <summary>What can be chosen. The name, role, club and skill are always there, and staff have nothing from matches.</summary>
    internal static IReadOnlyList<ScoutingColumn> ChoicesOf(bool staff) => staff
        ? new[] { ScoutingColumn.Age, ScoutingColumn.Wage, ScoutingColumn.Price, ScoutingColumn.Until, ScoutingColumn.MonthsLeft }
        : Enum.GetValues<ScoutingColumn>().Where(c => c > ScoutingColumn.Skill).ToList();

    internal static string NameOf(ScoutingColumn column, bool staff) => column switch
    {
        ScoutingColumn.Role => T("Role"), ScoutingColumn.Club => T("Club"), ScoutingColumn.Skill => T("Skill"), ScoutingColumn.Potential => T("Potential"), ScoutingColumn.Age => T("Age"),
        ScoutingColumn.Rating => T("Rating"), ScoutingColumn.Wage => T("Wage"), ScoutingColumn.Price => staff ? T("Buyout") : T("Price"), ScoutingColumn.Maps => T("Maps"),
        ScoutingColumn.KillsPerDeath => T("K/D"), ScoutingColumn.Damage => T("Damage"), ScoutingColumn.Kast => T("KAST"), ScoutingColumn.Opening => T("Opening"),
        ScoutingColumn.Until => T("Until"), ScoutingColumn.MonthsLeft => T("Months"), ScoutingColumn.Situation => T("Situation"), _ => T("Player"),
    };

    /// <summary>Whether the first click on a title brings the largest to the top.</summary>
    internal static bool StartsDown(ScoutingColumn column) =>
        column is not (ScoutingColumn.Nick or ScoutingColumn.Role or ScoutingColumn.Club or ScoutingColumn.Age or ScoutingColumn.Until or ScoutingColumn.MonthsLeft);

    /// <summary>The question with its order. It goes through everyone, so nothing here makes a text.</summary>
    internal ScoutingQuestion Sorted(ScoutingQuestion question, ScoutingColumn by, bool down)
    {
        Func<ScoutingPerson, IComparable?>? value = null;
        if (_numbers.TryGetValue(by, out var number)) value = p => _period.Players.TryGetValue(p.Id, out var line) && number.Of(line) is { } figure ? figure : null;
        else if (by == ScoutingColumn.Maps) value = p => _period.Players.TryGetValue(p.Id, out var line) && line.Stats.Maps > 0 ? line.Stats.Maps : null;
        else if (by == ScoutingColumn.MonthsLeft) value = p => p.HasContract ? p.MonthsLeft : null;
        else if (by == ScoutingColumn.Situation) value = p => p.IsFreeAgent ? 4 : p.WantsToLeave ? 3 : IsForSale(p) ? 2 : p.CanBeLoaned ? 1 : null;
        return question with
        {
            Lines = question.MatchRatingFrom != null || question.MapsFrom != null ? _period.Players : null, SortByValue = value, Descending = down,
            SortBy = by switch
            {
                ScoutingColumn.Nick => ScoutingOrder.Nick, ScoutingColumn.Role => ScoutingOrder.Role, ScoutingColumn.Club => ScoutingOrder.Team, ScoutingColumn.Potential => ScoutingOrder.Potential,
                ScoutingColumn.Age => ScoutingOrder.Age, ScoutingColumn.Wage => ScoutingOrder.Wage, ScoutingColumn.Price => ScoutingOrder.Price, ScoutingColumn.Until => ScoutingOrder.ContractEnd,
                _ => ScoutingOrder.Rating,
            },
        };
    }

    // One person

    internal SquadValue Value(ScoutingPerson person, ScoutingColumn column)
    {
        switch (column)
        {
            case ScoutingColumn.Age: return new($"{person.Age}", SquadFacts.Ink, null);
            case ScoutingColumn.Wage: return Money(person, person.Wage);
            case ScoutingColumn.Price: return Money(person, person.Price);
            case ScoutingColumn.Until:
                return person.ContractEnd is { } end ? new(T($"{end:MMM yyyy}"), person.MonthsLeft <= EndsSoon ? SquadFacts.Orange : SquadFacts.Ink, null) : new("-", SquadFacts.Grey, null);
            case ScoutingColumn.MonthsLeft: return person.HasContract ? new($"{person.MonthsLeft}", SquadFacts.Ink, null) : new("-", SquadFacts.Grey, null);
            case ScoutingColumn.Situation: return new(SituationOf(person, isShort: true), SquadFacts.Light, null);
        }
        var line = _period.Players.GetValueOrDefault(person.Id);
        if (column == ScoutingColumn.Rating || IsReading || line.Stats.Maps == 0) return SquadFacts.Form(line.Stats, SquadFigure.Rating, IsReading);
        return new(_numbers.TryGetValue(column, out var number) ? number.Text(line) : $"{line.Stats.Maps}", SquadFacts.Ink, null);
    }

    /// <summary>The rating of the same period, but only from tier 2 and up.</summary>
    internal SquadValue StrongRating(ScoutingPerson person) => SquadFacts.Form(_strong.Players.GetValueOrDefault(person.Id).Stats, SquadFigure.Rating, IsReading);

    internal PlayerLine InPeriod(ScoutingPerson person) => _period.Players.GetValueOrDefault(person.Id);
    internal SquadValue Trophies(DataPlayer player) => Own.Value(player, SquadFigure.Trophies);

    /// <summary>Such as "$1.4M", and in full below a million.</summary>
    internal static string Short(long sum) => sum >= 1_000_000 ? T($"${sum / 1_000_000d:0.#}M") : Deal.Money(sum);

    /// <summary>What the club's scout says about signing a player. Empty without a scout, for the own people, and for those the scout can't judge.</summary>
    internal ScoutAdvice AdviceOn(ScoutingPerson person)
    {
        if (!_advice.TryGetValue(person.Id, out var advice)) _advice[person.Id] = advice = Ask(person);
        return advice;
    }

    private static ScoutAdvice Ask(ScoutingPerson person)
    {
        if (person.Player is not { } player || person.IsHidden || IsOurs(person) || DataStaffs.GetMyStaffByRole(StaffRole.Scout) is not { } scout) return new(null, null, null);
        try
        {
            // The same two functions fill the scout's card in the game's offer windows.
            var wage = ScoutAdvisor.QuoteContractWage(new OfferContext { User = player, Staff = scout, OfferType = OfferType.Contract, ContractType = TypeContract.FULLTIME, DurationMonth = AdviceMonths });
            var joins = ScoutAdvisor.TryGetWillingnessText(player, GlobalValues.DataTeam, person.IsFreeAgent ? OfferType.Contract : OfferType.Transfer, wage, TypeContract.FULLTIME, AdviceMonths, false, out var words);
            return new(wage, joins, words);
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Could not ask the scout about a player: {e}");
            return new(null, null, null);
        }
    }

    // Places in the own team

    internal static bool IsOurs(ScoutingPerson person) => person.TeamId is { } team && DataTeam.IsOwnedByUser(team);

    /// <summary>The place someone would take: the role that is looked for if they have it, or else what they mainly are.</summary>
    internal static PlayerRoles PlaceOf(ScoutingPerson person, PlayerRoles asked = PlayerRoles.Any) => asked != PlayerRoles.Any && (person.Roles & asked) != 0 ? asked
        : (person.Roles & PlayerRoles.AWPer) != 0 ? PlayerRoles.AWPer : PlayerRoles.Rifler;

    /// <summary>Our players of a role. The one whose contract ends first is at the top.</summary>
    internal List<ScoutingPerson> OursOf(PlayerRoles role) => Ours.Where(p => (p.Roles & role) != 0).ToList();

    internal static string NameOfOurs(PlayerRoles role) => role switch
    {
        PlayerRoles.Rifler => T("Our riflers"), PlayerRoles.AWPer => T("Our AWPers"), PlayerRoles.Leader => T("Our leaders"), PlayerRoles.Support => T("Our support players"),
        PlayerRoles.Lurker => T("Our lurkers"), PlayerRoles.Sniper => T("Our second AWPers"), _ => T("Our players"),
    };

    // Nobody is picked

    /// <summary>Whether form is still missing in the two lists below.</summary>
    internal bool IsReadingOwn => Own.IsReading;

    /// <summary>What the five lack: a contract that ends with nobody agreed for the place, a role nobody has, and form that is clearly down.</summary>
    internal IReadOnlyList<ScoutingNeed> Needs()
    {
        var starters = Own.In(SquadGroup.Starters).Select(s => Ours.FirstOrDefault(p => p.Id == s.Player.Id)).OfType<ScoutingPerson>().ToList();
        // A new contract with someone of our own is in this list, too.
        var agreed = new HashSet<string>();
        foreach (var offer in DataOffers.ContractTransfers)
            if (offer._isActiveNegolations && offer.TeamInput == GlobalValues.TeamId && !string.IsNullOrEmpty(offer.UserId)) agreed.Add(offer.UserId);
        var coming = ScoutingPeople.Everyone(false).Where(p => agreed.Contains(p.Id) && p.TeamId != GlobalValues.TeamId).ToList();
        bool IsTaken(PlayerRoles role) => coming.Any(p => (p.Roles & role) != 0);
        static PlayerRoles RoleIn(ScoutingPerson p) => PlaceOf(p, PlayerRoles.Leader);

        var (today, needs) = (Home.Today.Date, new List<ScoutingNeed>());
        foreach (var person in starters.Where(p => !agreed.Contains(p.Id) && p.ContractEnd != null).OrderBy(p => p.ContractEnd))
        {
            var end = person.ContractEnd!.Value.Date;
            if ((end - today).Days is var left && left < SquadFacts.FewDays && !IsTaken(RoleIn(person)))
                needs.Add(new(person, person.Nick, T($"Contract ends on {end:d MMMM}"), SquadFacts.Days(Math.Max(0, left)), SquadFacts.Orange, RoleIn(person), ScoutingSituation.ContractEnds));
        }
        Missing(PlayerRoles.AWPer, T("AWPer"), starters.All(p => (p.Roles & PlayerRoles.AWPer) == 0));
        Missing(PlayerRoles.Leader, T("Leader"), starters.All(p => !p.Player!.IsIGL)); // The Squad page can change it during a day, and the roles are kept for the day.
        Missing(PlayerRoles.Rifler, T("Rifler"), starters.Count(p => (p.Roles & PlayerRoles.AWPer) == 0) < Five - 1);
        foreach (var person in starters)
            if (needs.All(n => n.Person != person) && Own.RatingsOf(person.Player!) is { } form && form.Year - form.Now >= SquadFacts.Fall)
                needs.Add(new(person, person.Nick, T($"Rating is down, {Averages.Two(form.Year)} over 12 months"), Averages.Two(form.Now), SquadFacts.Orange, RoleIn(person), ScoutingSituation.WithinBudget));
        return needs.Take(MostNeeds).ToList();

        void Missing(PlayerRoles role, string name, bool isMissing)
        {
            if (isMissing && !IsTaken(role)) needs.Add(new(null, name, T("Nobody in the five"), T("missing"), SquadFacts.Orange, role, ScoutingSituation.WithinBudget));
        }
    }

    /// <summary>The jobs nobody has at the club, and then its staff, the weakest first.</summary>
    internal static IReadOnlyList<ScoutingNeed> OurStaff()
    {
        var club = GlobalValues.TeamId;
        var jobs = Enum.GetValues<StaffRole>().Where(job => job is not (StaffRole.None or StaffRole.CEO)).ToList();
        var ours = ScoutingPeople.Everyone(true).Where(p => p.TeamId == club && jobs.Contains(p.Job)).ToList();
        return jobs.Where(job => ours.All(p => p.Job != job))
            .Select(job => new ScoutingNeed(null, NameOf(job), T("Nobody has this job"), T("missing"), SquadFacts.Orange, PlayerRoles.Any, ScoutingSituation.Any, job))
            .Concat(ours.OrderBy(p => p.Rating)
                .Select(p => new ScoutingNeed(p, p.Nick, NameOf(p.Job), T($"{p.RatingStars:0.#} stars"), SquadFacts.Ink, PlayerRoles.Any, ScoutingSituation.Any, p.Job))).ToList();
    }

    /// <summary>What is going on with the players who have a star, each once, and what is most urgent first.</summary>
    internal IReadOnlyList<ScoutingNews> News()
    {
        var starred = DataSavedUsers.Saved.Snapshot().Select(link => LinkHelper.ResolveUserLink(link)?.Id).OfType<string>().ToHashSet();
        return ScoutingPeople.Everyone(false).Where(p => starred.Contains(p.Id)).Select(NewsOf).OfType<(int Kind, ScoutingNews News)>().OrderBy(n => n.Kind).Select(n => n.News).Take(MostNews).ToList();
    }

    private (int Kind, ScoutingNews News)? NewsOf(ScoutingPerson person)
    {
        if (DataOffers.GetPendingMoveAway(person.Person, person.TeamId ?? "") is { } move && DataTeams.Get(move.TeamInput) is { } club)
            return (0, new(person, T($"moves to {club.Name}"), T($"{LoanWatch.DateOf(move.TransferDate):d MMM}"), SquadFacts.Ink));
        if (person.WantsToLeave) return (1, new(person, NameOf(ScoutingSituation.WantsToLeave), Worth(), SquadFacts.Ink));
        if (IsForSale(person)) return (2, new(person, T("on the transfer list"), Worth(), SquadFacts.Ink));
        if (person.HasContract && person.MonthsLeft <= EndsSoon) return (3, new(person, T("contract ends"), T($"{person.ContractEnd!.Value:MMM yyyy}"), SquadFacts.Orange));
        if (person.CanBeLoaned) return (4, new(person, NameOf(ScoutingSituation.CanBeLoaned), "", SquadFacts.Ink));
        if (Own.RatingsOf(person.Player!) is { } form && Math.Abs(form.Now - form.Year) >= SquadFacts.Fall)
            return (5, new(person, T($"rating was {Averages.Two(form.Year)} over 12 months"), Averages.Two(form.Now), form.Now > form.Year ? SquadFacts.Green : SquadFacts.Orange));
        return null;

        string Worth() => person.Price is { } price ? Short(price) : "?";
    }

    private static SquadValue Money(ScoutingPerson person, int? sum) =>
        person.IsHidden || sum == null ? new("?", CardParts.LinkBlue, null) : person.HasContract ? new(Deal.Money(sum.Value), SquadFacts.Ink, null) : new("-", SquadFacts.Grey, null);

    private static bool IsForSale(ScoutingPerson person) => person.IsListed && !person.IsLoanListed;

    /// <summary>In the middle of a sentence. A dash if there is nothing to say.</summary>
    /// <param name="isShort">For a narrow column.</param>
    internal static string SituationOf(ScoutingPerson person, bool isShort = false) => person.IsFreeAgent ? NameOf(ScoutingSituation.FreeAgent) : person.IsHidden ? "?"
        : person.WantsToLeave ? isShort ? T("wants out") : NameOf(ScoutingSituation.WantsToLeave) : IsForSale(person) ? isShort ? T("listed") : T("on the transfer list")
        : person.CanBeLoaned ? isShort ? T("for loan") : NameOf(ScoutingSituation.CanBeLoaned) : "-";

    internal static string NameOf(ScoutingSituation situation) => situation switch
    {
        ScoutingSituation.FreeAgent => T("free agent"), ScoutingSituation.ContractEnds => T("contract ends within 6 months"), ScoutingSituation.WantsToLeave => T("wants to leave"),
        ScoutingSituation.CanBeLoaned => T("can be loaned"), ScoutingSituation.WithinBudget => T("within our budget"), _ => T("any situation"),
    };

    /// <param name="isShort">For a narrow column.</param>
    internal static string RoleOf(ScoutingPerson person, bool isShort = false) => person.Player is { } player ? string.Join(", ", SquadFacts.RolesOf(player, isShort)) : NameOf(person.Job);

    /// <summary>With a capital letter, as the game writes it.</summary>
    private static string NameOf(StaffRole job) => job switch
    {
        StaffRole.Coach => T("Coach"), StaffRole.Physiotherapist => T("Physiotherapist"), StaffRole.Scout => T("Scout"), StaffRole.Psychologist => T("Psychologist"),
        StaffRole.Analyst => T("Analyst"), StaffRole.PrManager => T("PR Manager"), StaffRole.Lawyer => T("Lawyer"), StaffRole.EventManager => T("Event Manager"),
        _ => Contracts.Ending.JobName(job),
    };

    // The own club

    /// <summary>What stands at the top right, three to a column.</summary>
    internal static IReadOnlyList<(string Label, string Value)> Club()
    {
        var team = GlobalValues.DataTeam;
        var scout = DataStaffs.GetMyStaffByRole(StaffRole.Scout);
        var starred = DataSavedUsers.Saved.Snapshot().Count(link => LinkHelper.ResolveUserLink(link)?.TryCast<DataPlayer>() != null); // Staff can be saved too.
        return new[]
        {
            (T("Transfer budget"), Deal.Money(DataFinances.TransferBudget)),
            (T("Free wages a month"), Deal.Money(DataFinances.WageBudget - SkipDeals.Wages(team))),
            (T("Squad places"), SquadFacts.Taken(team.GetAllPlayers().Snapshot().Count(p => p != null), team)),
            (T("Our scout"), scout == null ? T("Nobody") : LinkFormatter.DisplayName(scout)),
            (T("Sees prices up to"), scout == null ? "-" : T($"{ScoutingRow.GetScoutAbilityLevel() / 4f:0.#} stars")),
            (T("On the watchlist"), T(starred, "1 player", $"{starred} players")),
        };
    }
}
