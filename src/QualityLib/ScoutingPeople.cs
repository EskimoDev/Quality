using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using Region = NationalityBarrier.ERegion;

namespace QualityLib;

/// <summary>What someone's situation has to be. See <see cref="ScoutingQuestion.Situation"/>.</summary>
public enum ScoutingSituation
{
    Any,
    FreeAgent,
    /// <summary>The contract has six months left or less.</summary>
    ContractEnds,
    /// <summary>Has asked to leave, or is on the transfer list.</summary>
    WantsToLeave,
    CanBeLoaned,
    /// <summary>The price fits the transfer budget, and the wage fits the wage budget.</summary>
    WithinBudget,
}

/// <summary>What to sort by. Whoever has no value there, or a hidden one, comes last in both directions.</summary>
public enum ScoutingOrder { Rating, Nick, Role, Age, Country, Potential, ContractEnd, Wage, Price, Team }

/// <summary>Both ends count. A skill that the club's scout can't see never fits.</summary>
public readonly record struct SkillRange(AttributeType Skill, float From, float To = 20f);

/// <summary>Why another page has opened Scouting: the tab, and the role to look for there. The role is Any or None if it is only about the tab.</summary>
public sealed record ScoutingVisit(bool Staff, PlayerRoles Roles, StaffRole Job);

/// <summary>Whom to look for on a Scouting page. Anything you leave out sets no limit, and both ends of a range count.</summary>
public sealed record ScoutingQuestion
{
    /// <summary>Look among the staff instead of the players.</summary>
    public bool Staff { get; init; }

    /// <summary>A part of the nick, name, country or team, in capitals or not.</summary>
    public string? Text { get; init; }

    /// <summary>Players only. One of them is enough.</summary>
    public PlayerRoles Roles { get; init; }
    /// <summary>Staff only.</summary>
    public StaffRole Job { get; init; }

    public int? AgeFrom { get; init; }
    public int? AgeTo { get; init; }
    public Region? Region { get; init; }
    /// <summary>As the game writes it, such as <see cref="ScoutingPerson.Country"/>.</summary>
    public string? Country { get; init; }
    public bool? IsMale { get; init; }

    /// <summary>For staff this is the buyout. With a limit on this or the wage, people whose price and wage are hidden are left out.</summary>
    public int? PriceFrom { get; init; }
    public int? PriceTo { get; init; }
    /// <summary>For a month.</summary>
    public int? WageFrom { get; init; }
    public int? WageTo { get; init; }

    public ScoutingSituation Situation { get; init; }
    public bool StarredOnly { get; init; }

    /// <summary>From 0 to 5.</summary>
    public float? RatingStarsFrom { get; init; }
    public float? RatingStarsTo { get; init; }
    /// <summary>From 0 to 5. Staff have none, so there it sets no limit.</summary>
    public float? PotentialStarsFrom { get; init; }
    public float? PotentialStarsTo { get; init; }

    /// <summary>All of them have to fit.</summary>
    public IReadOnlyList<SkillRange> Skills { get; init; } = Array.Empty<SkillRange>();

    /// <summary>What the next two are about: the players of a <see cref="StatsAnswer"/> for the period you want.</summary>
    public IReadOnlyDictionary<string, PlayerLine>? Lines { get; init; }
    /// <summary>The rating in matches, where 1.00 is average.</summary>
    public double? MatchRatingFrom { get; init; }
    public int? MapsFrom { get; init; }

    public ScoutingOrder SortBy { get; init; }
    /// <summary>Sorts by a value of your own instead, such as one from <see cref="Lines"/>. Null comes last. Don't use the game's object for a hidden value.</summary>
    public Func<ScoutingPerson, IComparable?>? SortByValue { get; init; }
    public bool Descending { get; init; } = true;

    private bool AsksForPrice => (PriceFrom ?? PriceTo) != null || Situation == ScoutingSituation.WithinBudget;

    /// <summary>The game doesn't say who wants to leave or can be loaned either if the scout can't judge them.</summary>
    internal bool AsksForHidden => AsksForPrice || (WageFrom ?? WageTo) != null || Situation is ScoutingSituation.WantsToLeave or ScoutingSituation.CanBeLoaned;

    internal bool NeedsPrices => AsksForPrice || SortByValue == null && SortBy == ScoutingOrder.Price;

    /// <summary>Whether everything fits that is shown about anyone. What takes longest comes last.</summary>
    internal bool FitsInTheOpen(ScoutingPerson person) =>
        (Staff ? Job == StaffRole.None || person.Job == Job : Roles == PlayerRoles.Any || (Roles & person.Roles) != 0)
        && PlayerQuestion.IsIn(person.Age, AgeFrom, AgeTo)
        && (Region == null || person.Region == Region)
        && (Country == null || person.Country == Country)
        && (IsMale == null || person.IsMale == IsMale)
        && !(person.RatingStars < RatingStarsFrom) && !(person.RatingStars > RatingStarsTo)
        && !(person.PotentialStars < PotentialStarsFrom) && !(person.PotentialStars > PotentialStarsTo)
        && (Situation != ScoutingSituation.FreeAgent || person.IsFreeAgent)
        && (Situation != ScoutingSituation.ContractEnds || person.HasContract && person.MonthsLeft <= 6)
        && ((MatchRatingFrom == null && MapsFrom == null) || FitsLine(person))
        && (string.IsNullOrWhiteSpace(Text) || person.SearchText.Contains(Text.Trim(), StringComparison.OrdinalIgnoreCase))
        && (!StarredOnly || person.IsStarred)
        && FitsSkills(person);

    /// <summary>All that is left but the price. Only for someone whose price and wage aren't hidden, if it asks for one of them.</summary>
    internal bool FitsTheRest(ScoutingPerson person, int wageBudget) =>
        PlayerQuestion.IsIn(person.Wage, WageFrom, WageTo)
        && Situation switch
        {
            ScoutingSituation.WantsToLeave => person.WantsToLeave || person.IsListed,
            ScoutingSituation.CanBeLoaned => person.CanBeLoaned,
            ScoutingSituation.WithinBudget => person.Wage <= wageBudget,
            _ => true,
        };

    internal bool FitsThePrice(ScoutingPerson person, int transferBudget) =>
        !AsksForPrice || PlayerQuestion.IsIn(person.Price, PriceFrom, PriceTo) && (Situation != ScoutingSituation.WithinBudget || person.Price <= transferBudget);

    private bool FitsLine(ScoutingPerson person) =>
        Lines != null && Lines.TryGetValue(person.Id, out var line) && !(line.Stats.Rating < MatchRatingFrom) && !(line.Stats.Maps < MapsFrom);

    private bool FitsSkills(ScoutingPerson person)
    {
        if (Skills.Count == 0) return true;
        if (person.Person.Attributes is not { } skills) return false;
        var gate = ScoutAttributeGate.For(person.Person);
        foreach (var range in Skills)
        {
            var value = skills.GetValue(range.Skill);
            if (gate.IsHidden(value) || value < range.From || value > range.To) return false;
        }
        return true;
    }
}

/// <summary>A player or staff member with what a Scouting page can show. It is made once and holds until <see cref="ScoutingPeople.Renew"/>.</summary>
public sealed class ScoutingPerson
{
    private string? _name, _searchText;
    private int? _price;

    internal ScoutingPerson(FoundPlayer found, HashSet<string> listed, HashSet<string> loans, long today) : this(found.Player, found.IsHidden)
    {
        var player = found.Player;
        (Found, Player, Roles, Age, Rating, Region) = (found, player, found.Roles, found.Age, found.Rating, found.Region);
        // The search keeps these two for the day, also after the player is released.
        (MonthsLeft, Wage) = (found.MonthsLeft, found.Wage);
        if (!HasContract) (MonthsLeft, Wage) = (0, Wage == null ? null : 0);
        PotentialStars = player.Potential * 5f;
        if (IsHidden) return;
        WantsToLeave = player.WantsTransfer && player.WantsTransferExpiry.Ticks > today;
        (IsListed, IsLoanListed) = (listed.Contains(Id), loans.Contains(Id));
        CanBeLoaned = player.LoanInterestFlag || IsLoanListed;
    }

    internal ScoutingPerson(DataStaff staff, bool isHidden) : this((DataUser)staff, isHidden)
    {
        (Staff, Job, Age, Rating, Region) = (staff, staff.Role, staff.Age, staff.Rating, NationalityBarrier.GetRegion(staff.Country));
        MonthsLeft = HasContract ? ScoutingQuickFilter.GetContractMonthsRemaining(staff, GlobalValues.CurrentDate) : 0;
        if (!isHidden) Wage = HasContract ? staff.Contract.Salary : 0;
    }

    private ScoutingPerson(DataUser person, bool isHidden)
    {
        (Person, IsHidden, Id, Country, IsMale) = (person, isHidden, person.Id, person.Country ?? "", person.IsMale);
        TeamId = string.IsNullOrEmpty(person.TeamId) ? null : person.TeamId;
        Nick = string.IsNullOrEmpty(person.Nick) ? Name : person.Nick;
        if (person.Contract is { IsContract: true } contract) ContractEnd = new DateTime(contract.EndDate.Ticks);
    }

    internal FoundPlayer? Found { get; }

    /// <summary>The game's own object. It knows everything, so take what can be hidden from here instead.</summary>
    public DataUser Person { get; }
    /// <summary>Null for staff.</summary>
    public DataPlayer? Player { get; }
    /// <summary>Null for a player.</summary>
    public DataStaff? Staff { get; }

    public string Id { get; }
    /// <summary>The name for someone without a nick.</summary>
    public string Nick { get; }
    /// <summary>First name and surname.</summary>
    public string Name => _name ??= $"{Person.Name} {Person.Surname}".Trim();
    /// <summary>Null without a team.</summary>
    public string? TeamId { get; }
    /// <summary>Null without a team.</summary>
    public string? Team => TeamId == null ? null : ScoutingPeople.NameOf(TeamId);

    /// <summary>Any for staff.</summary>
    public PlayerRoles Roles { get; }
    /// <summary>None for a player.</summary>
    public StaffRole Job { get; }
    public int Age { get; }
    public bool IsMale { get; }
    /// <summary>As the game writes it. Show it with <see cref="Translations.Country"/>.</summary>
    public string Country { get; }
    public Region Region { get; }

    /// <summary>The skill, from 0 to 20.</summary>
    public float Rating { get; }
    /// <summary>The skill as the game shows it, from 0 to 5.</summary>
    public float RatingStars => Rating / 4f;
    /// <summary>From 0 to 5, as the game shows it. Show it only as stars. Null for staff.</summary>
    public float? PotentialStars { get; }

    /// <summary>The club's scout isn't good enough for this person, so the price and the wage are a question mark.</summary>
    public bool IsHidden { get; }
    public bool HasContract => ContractEnd != null;
    public DateTime? ContractEnd { get; }
    /// <summary>Counted like the game does. 0 without a contract.</summary>
    public int MonthsLeft { get; }
    /// <summary>For a month. 0 without a contract, and null if it is hidden.</summary>
    public int? Wage { get; }
    /// <summary>The transfer value of a player or the buyout of staff. 0 without a contract, and null if it is hidden.</summary>
    public int? Price
    {
        get
        {
            if (IsHidden) return null;
            if (Found != null) return HasContract ? Found.Price : 0;
            return _price ??= HasContract ? StaffLoyalty.BuyoutCost(Staff!, GlobalValues.CurrentDate) : 0;
        }
    }

    /// <summary>Has no team or no contract.</summary>
    public bool IsFreeAgent => TeamId == null || !HasContract;
    /// <summary>Has asked to leave. Like the next three, this is false for staff, and for someone the scout can't judge.</summary>
    public bool WantsToLeave { get; }
    /// <summary>On the transfer list, for a sale or a loan.</summary>
    public bool IsListed { get; }
    /// <summary>On the transfer list only for a loan.</summary>
    public bool IsLoanListed { get; }
    /// <summary>On the list for a loan, or open to one without being listed.</summary>
    public bool CanBeLoaned { get; }
    /// <summary>As it is now, so it changes with a click on the star.</summary>
    public bool IsStarred => DataSavedUsers.IsSaved(Person);

    internal string SearchText => _searchText ??= string.Join("\n", Nick, Name, Country, Country.Length == 0 ? "" : Translations.Country(Country), Team);
}

/// <summary>The answer to a <see cref="ScoutingQuestion"/>.</summary>
/// <param name="People">In the order you asked for.</param>
/// <param name="LeftOut">How many fit the rest, but were left out because the scout can't judge what the question asks for.</param>
public sealed record ScoutingFound(IReadOnlyList<ScoutingPerson> People, int LeftOut);

/// <summary>
/// Everyone a Scouting page can show, with <see cref="PlayerSearch"/>'s rule for what is hidden. It never changes anything. Use it on the main
/// thread, while a career is open.
/// </summary>
public static class ScoutingPeople
{
    private static List<ScoutingPerson>? _players, _staff;
    private static readonly Dictionary<string, string> Teams = new();
    private static (long, int, int, IntPtr, int, bool) _keptFor;

    /// <summary>Everyone who hasn't retired, in the game's order. The list is kept for the day, until a match, a signing or <see cref="Renew"/>.</summary>
    public static IReadOnlyList<ScoutingPerson> Everyone(bool staff)
    {
        if (!GameEvents.IsCareerOpen) throw new InvalidOperationException("No career is open. Wait for GameEvents.CareerOpened.");
        var now = PlayerSearch.Now();
        if (now != _keptFor) Renew();
        _keptFor = now;
        return staff ? (_staff ??= ReadStaff(now.Scout)) : (_players ??= ReadPlayers());
    }

    /// <summary>
    /// Reads everyone again the next time. Call it when your page opens, because wishes and the transfer list can change during a day. Prices
    /// that are worked out already are kept for the day.
    /// </summary>
    public static void Renew()
    {
        (_players, _staff) = (null, null);
        Teams.Clear();
    }

    /// <summary>
    /// Filters and sorts. The first question of a day that needs the price of everyone takes the longest.
    /// </summary>
    public static ScoutingFound Find(ScoutingQuestion question)
    {
        var (found, leftOut) = (new List<ScoutingPerson>(), 0);
        var (transferBudget, wageBudget) = (DataFinances.TransferBudget, DataFinances.WageBudget);
        foreach (var person in Everyone(question.Staff))
        {
            if (!question.FitsInTheOpen(person)) continue;
            if (question.AsksForHidden && person.IsHidden) leftOut++;
            else if (question.FitsTheRest(person, wageBudget)) found.Add(person);
        }
        if (question.NeedsPrices)
        {
            if (!question.Staff) ScoutingPrices.Prepare(found.Select(p => p.Found!));
            found.RemoveAll(p => !question.FitsThePrice(p, transferBudget));
        }
        return new(PlayerSearch.Sorted(found, question.SortByValue ?? ValueOf(question.SortBy), question.Descending), leftOut);
    }

    private static Func<ScoutingPerson, IComparable?> ValueOf(ScoutingOrder order) => order switch
    {
        ScoutingOrder.Nick => p => p.Nick,
        ScoutingOrder.Role => p => p.Staff != null ? (int)p.Job : (int)p.Roles,
        ScoutingOrder.Age => p => p.Age,
        ScoutingOrder.Country => p => p.Country.Length == 0 ? null : p.Country,
        ScoutingOrder.Potential => p => p.PotentialStars,
        ScoutingOrder.ContractEnd => p => p.ContractEnd,
        ScoutingOrder.Wage => p => p.Wage,
        ScoutingOrder.Price => p => p.Price,
        ScoutingOrder.Team => p => p.Team,
        _ => p => p.Rating,
    };

    internal static string? NameOf(string teamId)
    {
        if (!Teams.TryGetValue(teamId, out var name)) Teams[teamId] = name = DataTeams.Get(teamId)?.Name ?? "";
        return name.Length == 0 ? null : name;
    }

    private static List<ScoutingPerson> ReadPlayers()
    {
        var listed = DataOffers.Pricelist.Snapshot().Where(u => !string.IsNullOrEmpty(u?.Id)).Select(u => u.Id).ToHashSet();
        var loans = listed.Where(id => DataOffers.IsPricelistLoanListing(id)).ToHashSet();
        var today = GlobalValues.CurrentDate.Ticks;
        return PlayerSearch.Find(new PlayerQuestion()).Players.Select(p => new ScoutingPerson(p, listed, loans, today)).ToList();
    }

    private static List<ScoutingPerson> ReadStaff(int scout)
    {
        var academy = GlobalValues.DataTeam.GetAcademyTeam()?.Id;
        return DataStaffs.List.Cast<Il2CppSystem.Collections.Generic.List<DataStaff>>().Snapshot()
            .Select(s => new ScoutingPerson(s, ScoutingVisibility.IsHiddenFromScout(s, GlobalValues.TeamId, scout, academy))).ToList();
    }
}

/// <summary>What the player can do with someone on a Scouting page.</summary>
public enum ScoutingStep
{
    /// <summary>Starts an offer to their club.</summary>
    Offer,
    /// <summary>In place of <see cref="Offer"/> for a free agent, for the club's own people and after a club has accepted a bid: opens the contract offer.</summary>
    Contract,
    /// <summary>Puts the star on or takes it off. See <see cref="ScoutingPerson.IsStarred"/>.</summary>
    Star,
    Profile,
    /// <summary>Opens the page of their team.</summary>
    Team,
}

/// <summary>One thing the player can do with someone on a Scouting page. Get them from <see cref="ScoutingActions.For"/>.</summary>
public sealed class ScoutingAction
{
    private readonly Action _run;

    internal ScoutingAction(ScoutingStep step, string? whyNot, Action run) => (Step, WhyNot, _run) = (step, whyNot, run);

    public ScoutingStep Step { get; }

    /// <summary>Why it can't be done now, in the player's language, or null.</summary>
    public string? WhyNot { get; }

    /// <summary>Does it the way the game's own menu or link does, with every question and refusal that belongs to that.</summary>
    public void Run()
    {
        if (WhyNot == null) _run();
    }
}

/// <summary>The steps from the game's Scouting page, for a page of your own in its place. See <see cref="GamePart.Scouting"/>.</summary>
public static class ScoutingActions
{
    /// <summary>What can be done with this person, in the order of <see cref="ScoutingStep"/>. Ask again after a deal or a new day.</summary>
    public static IReadOnlyList<ScoutingAction> For(DataUser person)
    {
        var (id, isPlayer, from, career) = (person.Id, person.TryCast<DataPlayer>() != null, person.TeamId, GameEvents.Career);
        var isFree = string.IsNullOrEmpty(from);
        var isOwn = !isFree && DataTeam.IsOwnedByUser(from);
        // An accepted bid goes on in its email. The menu only has an entry for later talks, and for someone without a contract at their club.
        var isAgreed = !isFree && !isOwn && AgreedBid() != null;
        var isContract = isFree || isOwn || isAgreed || ItemOf(person, "Contract") is { Enabled: true };
        var deal = isContract ? "Contract" : "Menu_Transfer";
        return new ScoutingAction[]
        {
            new(isContract ? ScoutingStep.Contract : ScoutingStep.Offer, WhyNoDeal(), () =>
            {
                if (isAgreed && Now() != null && AgreedBid() is { } bid)
                {
                    bid.Email.Content.Actions.Confirm();
                    return;
                }
                // The menu of now, as this one can be from before a deal.
                if (Now() is not { } now || now.TeamId != from || ItemOf(now, deal) is not { Enabled: true } item)
                {
                    GameParts.Refresh(GamePart.Scouting); // So that the page says why.
                    return;
                }
                // The menu always opens the game's window for a bid, also while there is a page for offers.
                if (!isContract && now.TryCast<DataPlayer>() is { } target) OfferPages.Open(target);
                else item.OnClick?.Invoke();
            }),
            new(ScoutingStep.Star, null, () =>
            {
                if (Now() is not { } now) return;
                DataSavedUsers.Toggle(now);
                GameParts.Refresh(GamePart.Scouting);
            }),
            new(ScoutingStep.Profile, null, () =>
            {
                if (Now() is not { } now) return;
                if (now.TryCast<DataPlayer>() is { } player) GamePages.OpenPlayer(player);
                else if (now.TryCast<DataStaff>() is { } staff) GamePages.OpenStaff(staff);
            }),
            new(ScoutingStep.Team, isFree ? T("Has no team.") : null, () =>
            {
                if (Now()?.TeamId is { Length: > 0 } team && DataTeams.Get(team) is { } page) GamePages.OpenTeam(page);
            }),
        };

        DataUser? Now() => GameEvents.Career != career ? null : isPlayer ? DataPlayers.Get(id) : (DataUser?)DataStaffs.Get(id);

        PendingOffer? AgreedBid() => Offers.Pending.FirstOrDefault(o => o.Kind == OfferKind.BidAgreed && o.Offer.UserId == id
            && o.Email.Content.Actions?.GetConfirmState() is { Visible: true, Interactable: true });

        string? WhyNoDeal()
        {
            if (isAgreed) return null;
            if (ItemOf(person, deal) is not { } item) return T("The game doesn't allow this now.");
            if (item.Enabled) return null;
            if (!string.IsNullOrEmpty(item.DisabledHint)) return SquadActions.Hint(item);
            // The game keeps these to itself.
            if (DataOffers.HasActiveNegotiations(person)) return T("There are talks with them already.");
            if (!isOwn && person.TryCast<DataStaff>() is { } staff && DataStaffs.GetMyStaffByRole(staff.Role) != null) return T("Someone at your club already has this job.");
            if (ContractEngine.IsOnLoan(person)) return T("On loan");
            if (DataOffers.ReturnIsUserInTransfers(person)) return T("Already signed");
            if (ContractRenewals.IsInCooldown(person)) return T("Refusal cooldown");
            return ContractRenewals.WhyMarketRefuses(person) ?? (ContractEngine.RefusesRecentSigning(person) ? T("Just signed") : SquadActions.Hint(item));
        }
    }

    /// <summary>Opens the menu the game opens on a right-click on a person, with the entries of mods.</summary>
    /// <param name="screenPosition">Where the pointer is on the screen.</param>
    /// <param name="row">What was clicked. The menu takes its font from the first text in it.</param>
    public static void ShowMenu(DataUser person, Vector2 screenPosition, Transform row)
    {
        var text = row.GetComponentInChildren<TMPro.TMP_Text>(true);
        UserContextMenuBuilder.ShowFor(person, screenPosition, text != null ? text.font : UserContextMenu.LastFont, row);
    }

    private static UserContextMenuItem? ItemOf(DataUser person, string label) => UserContextMenuBuilder.BuildItems(person).Snapshot().Find(i => i.Label == label);
}

/// <summary>Every way into Scouting ends in this function. The role is there only if another page has chosen one.</summary>
[HarmonyPatch(typeof(ScoutingWindow), nameof(ScoutingWindow.ShowScoutingWindow))]
internal static class ScoutingVisitPatch
{
    private static void Postfix(ScoutingType __0, Il2CppSystem.Object __1) => Ui.Safely("the role Scouting opens with", () =>
    {
        if (__1 == null) return;
        var isStaff = __0 == ScoutingType.Staff;
        var roles = isStaff ? PlayerRoles.Any : __1.Unbox<PlayerMainRole>() switch
        {
            PlayerMainRole.AWPer => PlayerRoles.AWPer, PlayerMainRole.Rifler => PlayerRoles.Rifler, _ => PlayerRoles.Any,
        };
        GameParts.Visited(new(isStaff, roles, isStaff ? __1.Unbox<StaffRole>() : StaffRole.None));
    });
}
