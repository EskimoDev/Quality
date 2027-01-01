using System;
using System.Collections.Generic;
using System.Linq;
using Region = NationalityBarrier.ERegion;

namespace QualityLib;

/// <summary>The roles of the filter on the Scouting page. A player can have several.</summary>
[Flags]
public enum PlayerRoles { Any = 0, AWPer = 1, Rifler = 2, Leader = 4, Support = 8, Lurker = 16, Sniper = 32 }

/// <summary>What to sort players by. AsInGame is the order the game keeps them in.</summary>
public enum PlayerOrder { AsInGame, Nick, Age, Rating, Price, Wage, MonthsLeft }

/// <summary>
/// Which players to look for. Anything you leave out sets no limit, and both ends of a range count. Two questions with the same content are the same
/// question.
/// </summary>
public sealed record PlayerQuestion
{
    // Bits instead of a list, so that questions can be compared.
    private readonly int _regions;

    /// <summary>One of them is enough, such as <c>PlayerRoles.AWPer | PlayerRoles.Sniper</c>.</summary>
    public PlayerRoles Roles { get; init; }

    public int? AgeFrom { get; init; }
    public int? AgeTo { get; init; }

    /// <summary>What the Scouting page shows as the transfer value. With a limit on this or the wage, players whose price and wage are hidden are left out.</summary>
    public int? PriceFrom { get; init; }
    public int? PriceTo { get; init; }

    /// <summary>For a month.</summary>
    public int? WageFrom { get; init; }
    public int? WageTo { get; init; }

    /// <summary>Months left on the contract, counted like the game does. Someone without a contract has 0.</summary>
    public int? MonthsFrom { get; init; }
    public int? MonthsTo { get; init; }

    /// <summary>One of them is enough. None means every region.</summary>
    public IReadOnlyCollection<Region> Regions
    {
        get => Enum.GetValues<Region>().Where(r => (_regions & Bit(r)) != 0).ToList();
        init => _regions = value.Aggregate(0, (all, r) => all | Bit(r));
    }

    /// <summary>Only players in this team, which can be your own.</summary>
    public string? TeamId { get; init; }

    public bool FreeAgentsOnly { get; init; }

    /// <summary>Players whose price and wage are hidden come last when you sort by one of those.</summary>
    public PlayerOrder SortBy { get; init; }
    public bool Descending { get; init; }

    internal bool AsksForMoney => (PriceFrom ?? PriceTo ?? WageFrom ?? WageTo) != null;

    /// <summary>Whether everything fits that the Scouting page shows about anyone.</summary>
    internal bool FitsInTheOpen(DataPlayer player) =>
        (!FreeAgentsOnly || string.IsNullOrEmpty(player.TeamId))
        && (TeamId == null || player.TeamId == TeamId)
        && (Roles == PlayerRoles.Any || (Roles & FoundPlayer.RolesOf(player)) != 0)
        && ((AgeFrom ?? AgeTo) == null || IsIn(player.Age, AgeFrom, AgeTo))
        && ((MonthsFrom ?? MonthsTo) == null || IsIn(ContractHelper.GetContractMonthsRemaining(player), MonthsFrom, MonthsTo))
        && (_regions == 0 || (_regions & Bit(NationalityBarrier.GetRegion(player.Country))) != 0);

    /// <summary>Only for a player whose price and wage aren't hidden. The price takes the game longest, so it comes last.</summary>
    internal bool FitsTheMoney(FoundPlayer player) =>
        IsIn(player.Wage, WageFrom, WageTo) && ((PriceFrom ?? PriceTo) == null || IsIn(player.Price, PriceFrom, PriceTo));

    internal static bool IsIn(int? value, int? from, int? to) => !(value < from) && !(value > to);

    private static int Bit(Region region) => 1 << (int)region;
}

/// <summary>A player with what the Scouting page shows about them.</summary>
public sealed class FoundPlayer
{
    private int? _price;

    internal FoundPlayer(DataPlayer player, bool isHidden)
    {
        (Player, IsHidden, Age, Rating, Roles) = (player, isHidden, player.Age, player.Rating, RolesOf(player));
        Region = NationalityBarrier.GetRegion(player.Country);
        TeamId = string.IsNullOrEmpty(player.TeamId) ? null : player.TeamId;
        MonthsLeft = ContractHelper.GetContractMonthsRemaining(player);
        if (!isHidden) Wage = player.Contract is { IsContract: true, Wage: not null } contract ? contract.Salary : 0;
    }

    /// <summary>The game's own object. It knows everything, so take the price and the wage from here instead.</summary>
    public DataPlayer Player { get; }

    /// <summary>The club's scout isn't good enough for this player, so the Scouting page shows a question mark for the price and the wage.</summary>
    public bool IsHidden { get; }

    public int Age { get; }
    public float Rating { get; }
    public PlayerRoles Roles { get; }
    public Region Region { get; }
    /// <summary>Null for a free agent.</summary>
    public string? TeamId { get; }
    /// <summary>Months left on the contract, or 0 without one.</summary>
    public int MonthsLeft { get; }
    /// <summary>For a month. 0 without a contract, and null if it is hidden.</summary>
    public int? Wage { get; }
    /// <summary>0 without a contract, and null if it is hidden.</summary>
    public int? Price => IsHidden ? null : (_price ??= Player.Contract is { IsContract: true } ? PlayerScouting.GetDisplayPrice(Player) : 0);

    internal static PlayerRoles RolesOf(DataPlayer player)
    {
        var roles = player.MainRole switch { PlayerMainRole.AWPer => PlayerRoles.AWPer, PlayerMainRole.Rifler => PlayerRoles.Rifler, _ => PlayerRoles.Any };
        if (player.IsIGL) roles |= PlayerRoles.Leader;
        if (!player.HasSecondRole) return roles; // The game doesn't count one for an AWPer.
        var second = player.SecondaryRole;
        if ((second & PlayerSecondaryRole.Support) != 0) roles |= PlayerRoles.Support;
        if ((second & PlayerSecondaryRole.Lurker) != 0) roles |= PlayerRoles.Lurker;
        if ((second & PlayerSecondaryRole.Sniper) != 0) roles |= PlayerRoles.Sniper;
        return roles;
    }
}

/// <summary>The answer to a <see cref="PlayerQuestion"/>.</summary>
public sealed class PlayersFound
{
    private readonly HashSet<string> _ids;

    internal PlayersFound(IReadOnlyList<FoundPlayer> players, int leftOut) =>
        (Players, LeftOut, _ids) = (players, leftOut, players.Select(p => p.Player.Id).ToHashSet());

    /// <summary>In the order you asked for.</summary>
    public IReadOnlyList<FoundPlayer> Players { get; }

    /// <summary>
    /// How many players fit the rest of the question, but were left out because it has a limit on the price or the wage and those are hidden.
    /// </summary>
    public int LeftOut { get; }

    public bool Has(DataPlayer player) => _ids.Contains(player.Id);
}

/// <summary>
/// Finds players the fair way: with the filters of the Scouting page, and without giving away what the club's own scout can't see. It never changes
/// anything.
/// </summary>
public static class PlayerSearch
{
    private const int MostKept = 20;

    // The game, or another mod, can ask away from the main thread.
    private static readonly Dictionary<PlayerQuestion, PlayersFound> Kept = new();
    private static (long Day, int Career, int Changes, IntPtr Club, int Scout, bool SeesAll) _keptFor;

    /// <summary>
    /// Everyone who fits, without players who have retired. The answer is kept for the day, so you can ask as often as you like. It is worked out
    /// again after a match or a signing, and when the club's scout sees more or less than before. Throws if no career is open.
    /// </summary>
    public static PlayersFound Find(PlayerQuestion question)
    {
        if (!GameEvents.IsCareerOpen) throw new InvalidOperationException("No career is open. Wait for GameEvents.CareerOpened.");
        var club = GlobalValues.DataTeam;
        var now = Now();
        var scout = now.Scout;
        lock (Kept)
        {
            if (now != _keptFor || Kept.Count >= MostKept && !Kept.ContainsKey(question)) Kept.Clear();
            _keptFor = now;
            if (!Kept.TryGetValue(question, out var answer)) Kept[question] = answer = Search(question, club, scout);
            return answer;
        }
    }

    /// <summary>What an answer depends on. It holds as long as this stays the same.</summary>
    internal static (long Day, int Career, int Changes, IntPtr Club, int Scout, bool SeesAll) Now() =>
        (GlobalValues.CurrentDate.Date.Ticks, GameEvents.Career, GameEvents.Changes, GlobalValues.DataTeam.Pointer, ScoutingRow.GetScoutAbilityLevel(), People.IsFullyScouted);

    internal static void Forget()
    {
        lock (Kept) Kept.Clear();
        ScoutingPeople.Renew();
    }

    private static PlayersFound Search(PlayerQuestion question, DataTeam club, int scout)
    {
        var academy = club.GetAcademyTeam()?.Id;
        var found = new List<FoundPlayer>();
        var leftOut = 0;
        foreach (var player in DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot())
        {
            if (player.Retired || !question.FitsInTheOpen(player)) continue;
            var one = new FoundPlayer(player, ScoutingVisibility.IsHiddenFromScout(player, GlobalValues.TeamId, scout, academy));
            // The page itself still filters by a hidden price or wage, which gives it away.
            if (question.AsksForMoney && one.IsHidden) leftOut++;
            else if (!question.AsksForMoney || question.FitsTheMoney(one)) found.Add(one);
        }
        return new(Sorted(found, question), leftOut);
    }

    private static List<FoundPlayer> Sorted(List<FoundPlayer> players, PlayerQuestion question)
    {
        Func<FoundPlayer, IComparable?>? by = question.SortBy switch
        {
            PlayerOrder.Nick => p => p.Player.Nick,
            PlayerOrder.Age => p => p.Age,
            PlayerOrder.Rating => p => p.Rating,
            PlayerOrder.Price => p => p.Price,
            PlayerOrder.Wage => p => p.Wage,
            PlayerOrder.MonthsLeft => p => p.MonthsLeft,
            _ => null,
        };
        return by == null ? players : Sorted(players, by, question.Descending);
    }

    /// <summary>Whoever has no value, or a hidden one, comes last in both directions.</summary>
    internal static List<T> Sorted<T>(List<T> people, Func<T, IComparable?> by, bool descending)
    {
        var knownFirst = people.OrderBy(p => by(p) == null);
        return (descending ? knownFirst.ThenByDescending(by) : knownFirst.ThenBy(by)).ToList();
    }
}
