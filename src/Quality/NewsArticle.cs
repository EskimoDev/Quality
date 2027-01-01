using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;

namespace Quality;

/// <summary>A player as they were that day.</summary>
internal sealed record NewsPerson(string Id, string Nick, PlayerMainRole Role, PlayerSecondaryRole Second, bool IsLeader)
{
    internal static NewsPerson? Of(DataPlayer? player) => player == null ? null : new(player.Id, player.Nick, player.MainRole, player.SecondaryRole, player.IsIGL);
}

/// <summary>A club as it was that day.</summary>
/// <param name="Color">As the game has it, so it can be empty or wrong.</param>
/// <param name="Coach">An id.</param>
internal sealed record NewsClub(string Id, string Name, string Nick, int? Rank, string Color, List<NewsPerson> Five, List<NewsPerson> Bench, string? Coach)
{
    /// <param name="without">Someone who is about to leave.</param>
    internal static NewsClub? Of(DataTeam? team, DataPlayer? without = null)
    {
        if (team == null) return null;
        var five = Known(team.GetMainSquadPlayers());
        var bench = Known(team.GetAllPlayers()).Where(p => !five.Any(f => f.Id == p.Id)).ToList();
        return NameOf(team)! with { Five = five, Bench = bench, Coach = team.GetAllStaffs().Snapshot().FirstOrDefault(s => s?.Role == StaffRole.Coach)?.Id };

        List<NewsPerson> Known(Il2CppSystem.Collections.Generic.List<DataPlayer> players) =>
            players.Snapshot().Where(p => p != null && p.Id != without?.Id).Select(p => NewsPerson.Of(p)!).ToList();
    }

    /// <summary>Without the players, for a club that is only mentioned.</summary>
    internal static NewsClub? NameOf(DataTeam? team) => team == null ? null
        : new(team.Id, team.Name, team.Nick, !team.IsAcademy && DataTeams.GetERSPlace(team) is > 0 and var rank ? rank : null, team.HexColor ?? "", new(), new(), null);
}

internal sealed record NewsSeason(int Year, int Maps, double Rating);

/// <summary>A club's trophies by the size of the tournament.</summary>
internal sealed record NewsWins(int Majors, int Tier1, int Tier2);

/// <summary>The numbers on a post by the club.They are decoration: the game knows no followers, so a better place in the world gets more.</summary>
/// <param name="Minute">Of the day.</param>
internal sealed record NewsPost(int Likes, int Replies, int Minute)
{
    internal static NewsPost Of(string playerId, DateTime date, int? rank)
    {
        // A string's own hash is another one each time the game starts.
        var seed = 2166136261u;
        foreach (var letter in $"{playerId} {date.Ticks}") seed = unchecked((seed ^ letter) * 16777619u);
        var chance = new System.Random(unchecked((int)seed));
        var likes = Math.Max(120.0, rank is { } place ? 9000 / Math.Pow(place, 0.7) : 0) * (0.6 + 0.8 * chance.NextDouble());
        return new((int)likes, Math.Max(3, (int)(likes * (0.03 + 0.04 * chance.NextDouble()))), chance.Next(10 * 60, 21 * 60));
    }
}

/// <summary>What an article keeps, read when its email is sent, as nearly all of it changes later. What isn't known is null.</summary>
internal sealed record NewsArticle
{
    /// <summary>Null for a farewell, which is an email of our own.</summary>
    public NewsKind? Kind { get; init; }
    public DateTime Date { get; init; }

    /// <summary>Who it is about, and their club. For a signing that is the new one.</summary>
    public NewsPerson? Player { get; init; }
    public NewsClub? Club { get; init; }
    public int? Age { get; init; }

    /// <summary>The other club: the one that sells, buys or is watching. A rumour without one is about someone on another club's transfer list.</summary>
    public NewsClub? Other { get; init; }

    /// <summary>Who the player was benched for.</summary>
    public NewsPerson? Newcomer { get; init; }

    public bool IsLoan { get; init; }
    public bool WasReleased { get; init; }
    public bool WantsToLeave { get; init; }
    public int? Fee { get; init; }

    /// <summary>Whether the fee was the player's release clause. Only for a move between two other clubs.</summary>
    public bool IsClause { get; init; }
    public int? Value { get; init; }
    public DateTime? Joined { get; init; }
    public DateTime? ContractEnd { get; init; }
    public DateTime? LastDay { get; init; }
    public StaffRole? Next { get; init; }

    /// <summary>Only if the game counted the results as a reason: how many of how many series were lost.</summary>
    public int? Lost { get; init; }
    public int? Series { get; init; }

    public List<NewsSeason> Seasons { get; init; } = new();

    /// <summary>What the club has won since the player joined.</summary>
    public int? Trophies { get; init; }

    /// <summary>The same trophies by kind. Null as well in an article from before these were kept.</summary>
    public NewsWins? Wins { get; init; }

    /// <summary>The player's own MVP awards since joining.</summary>
    public int? Mvps { get; init; }

    /// <summary>Null if the club writes nothing.</summary>
    public NewsPost? Post { get; init; }

    internal bool IsWelcome => Kind is NewsKind.Transfers or NewsKind.Signing;
    internal bool IsLeaving => Kind is null or NewsKind.Benched or NewsKind.Retirement or NewsKind.Sale;

    /// <summary>Whether the game's letter stays above the article.</summary>
    internal bool IsLetter => Kind is NewsKind.Sale or NewsKind.Signing;

    internal bool IsInFive(NewsPerson? person) => person != null && Club?.Five.Any(p => p.Id == person.Id) == true;

    /// <summary>Whether a signing has already joined.</summary>
    internal bool HasJoined => IsInFive(Player) || Club?.Bench.Any(p => p.Id == Player?.Id) == true;

    /// <summary>Only reads from the game's data, as this can run away from the main thread. Null if there is too little for an article.</summary>
    internal static NewsArticle? Of(NewsEmail news)
    {
        var article = new NewsArticle { Kind = news.Kind, Date = LoanWatch.DateOf(news.Email.Date) };
        switch (news.Kind)
        {
            case NewsKind.SeasonEnd: return article;
            case NewsKind.Transfers or NewsKind.Signing: return OfDeal(article, news.Offers);
        }
        if (news.Player is not { } player || news.Team is not { } team) return null;
        article = article.About(player) with { Club = NewsClub.Of(team, news.Kind == NewsKind.Sale ? player : null), IsLoan = news.IsLoan };
        return news.Kind switch
        {
            NewsKind.Benched => article with { Newcomer = NewsPerson.Of(news.Newcomer) },
            NewsKind.NotRenewed => article.WithResults(team),
            NewsKind.Rumour when news.Other != null => article with { Other = NewsClub.Of(news.Other), Value = TransferMarketMath.EffectiveTransferCost(player) is > 0 and var value ? value : null },
            NewsKind.Retirement => article with
            {
                LastDay = player.IsEarlyRetirement ? DayOf(player.RetirementLeaveDate) : article.ContractEnd,
                Next = player.RetirementStaffPlan switch { RetirementStaffOutcome.Coach => StaffRole.Coach, RetirementStaffOutcome.Analyst => StaffRole.Analyst, _ => null },
            },
            NewsKind.Sale => article with { Other = NewsClub.NameOf(news.Other) },
            _ => null,
        };
    }

    /// <summary>Someone who has just left the user's club without a new one.</summary>
    internal static NewsArticle Farewell(DataPlayer player, DataTeam team, bool released) => new NewsArticle { Date = Home.Today.Date, WasReleased = released }.About(player) with
    {
        Club = NewsClub.Of(team, player), Joined = Careers.JoinedMine(player), ContractEnd = null,
    };

    /// <summary>Something at another club that is still true once the day is over.</summary>
    internal static NewsArticle OfStory(NewsStory story, DataPlayer player, DataTeam club, DataTeam? other)
    {
        var article = new NewsArticle { Kind = story.Kind, Date = Home.Today.Date, WasReleased = story.WasReleased }.About(player);
        return story.Kind switch
        {
            null => article with { Club = NewsClub.Of(club, player), ContractEnd = null },
            NewsKind.Rumour => article with
            {
                Club = NewsClub.Of(club), IsLoan = DataOffers.IsPricelistLoanListing(player.Id), WantsToLeave = player.WantsTransfer,
                Value = TransferMarketMath.EffectiveTransferCost(player) is > 0 and var value ? value : null,
            },
            _ => article with { Club = NewsClub.Of(club), Other = NewsClub.NameOf(other), IsLoan = story.IsLoan, Fee = story.Fee > 0 ? story.Fee : null, IsClause = !story.IsLoan && PlusClauses.PaidFor(player.Id, club.Id), Joined = null },
        };
    }

    /// <summary>The largest deal of a day.</summary>
    private static NewsArticle? OfDeal(NewsArticle article, IEnumerable<ContractOffer> offers)
    {
        var deals = offers.Where(o => o != null && !o.IsStaffDeal && !string.IsNullOrEmpty(o.TeamInput) && o.TeamInput != o.TeamOutput)
            .Select(o => (Offer: o, Player: o.User?.TryCast<DataPlayer>(), Buyer: DataTeams.Get(o.TeamInput))).Where(d => d.Player != null && d.Buyer != null).ToList();
        if (deals.Count == 0) return null;
        var (offer, player, buyer) = deals.OrderByDescending(d => d.Offer.TransferPrice).ThenBy(d => DataTeams.GetERSPlace(d.Buyer) is > 0 and var rank ? rank : int.MaxValue).First();
        // A deal for the academy names the club.
        var team = player!.TeamId != buyer!.Id && DataTeams.Get(player.TeamId ?? "") is { IsAcademy: true } academy && DataTeam.ResolveOwningClub(academy)?.Id == buyer.Id ? academy : buyer;
        var seller = string.IsNullOrEmpty(offer.TeamOutput) ? null : NewsClub.NameOf(DataTeams.Get(offer.TeamOutput));
        article = article.About(player) with
        {
            Club = NewsClub.Of(team), Other = seller, IsLoan = offer.TypeContract == TypeContract.LOAN, Fee = offer.TransferPrice > 0 ? offer.TransferPrice : null,
            IsClause = offer.TypeContract == TypeContract.FULLTIME && PlusClauses.PaidFor(player.Id, buyer.Id), Joined = null,
        };
        return article.HasJoined ? article : article with { ContractEnd = null }; // Still the old club's.
    }

    private NewsArticle About(DataPlayer player)
    {
        var joined = Careers.JoinDateOf(player);
        return this with
        {
            Player = NewsPerson.Of(player), Age = player.BirthDate.Year > 1 ? player.Age : null, Joined = joined < Date ? joined : null,
            ContractEnd = player.Contract is { IsContract: true } contract && !ContractEngine.IsOnLoan(player) ? DayOf(contract.EndDate) : null,
        };
    }

    /// <summary>The same rule the game has for naming the results as a reason.</summary>
    private NewsArticle WithResults(DataTeam team)
    {
        var results = team.RecentSeriesResults.Snapshot();
        var lost = results.Count(won => !won);
        return results.Count >= 5 && lost > 3 ? this with { Lost = lost, Series = results.Count } : this;
    }

    private static DateTime? DayOf(Il2CppSystem.DateTime date) => date.Year > 1 ? LoanWatch.DateOf(date) : null;

    /// <summary>Adds the trophies and MVP awards, the numbers of this year and the last, and those on the club's post. Only on the main thread, when the email is sent.</summary>
    internal NewsArticle WithNumbers() => WithHonours().WithPost().WithSeason(Date.Year).WithSeason(Date.Year - 1);

    /// <summary>
    /// For the card. Last year may have to be read first, but nothing in it changes any more. An article from before the post had numbers gets the
    /// same ones each time.
    /// </summary>
    internal NewsArticle WithLater() => WithPost().WithSeason(Date.Year - 1);

    private NewsArticle WithPost() => Post == null && (IsWelcome || IsLeaving) && Player != null ? this with { Post = NewsPost.Of(Player.Id, Date, Club?.Rank) } : this;

    private NewsArticle WithSeason(int year)
    {
        if (Player == null || Seasons.Any(s => s.Year == year) || QualityLib.Seasons.Of(Player.Id, year) is not { } season || season.All.Maps == 0) return this;
        return this with { Seasons = Seasons.Append(new NewsSeason(year, season.All.Maps, Math.Round(season.All.Rating, 2))).ToList() };
    }

    private NewsArticle WithHonours()
    {
        if (Club == null || Player == null) return this;
        var won = Since(Honours.OfTeam(Club.Id).Where(h => h.Kind is HonourKind.Major or HonourKind.Tier1 or HonourKind.Tier2));
        return this with
        {
            Trophies = won?.Count, Wins = won == null ? null : new(CountOf(HonourKind.Major), CountOf(HonourKind.Tier1), CountOf(HonourKind.Tier2)),
            Mvps = Since(Honours.Of(Player.Id).Where(h => h.Kind == HonourKind.Mvp))?.Count,
        };

        int CountOf(HonourKind kind) => won!.Count(h => h.Kind == kind);
    }

    /// <summary>
    /// What was won since the player joined, or null without any. The game only keeps the year, so something from the year they joined could be
    /// from before. Then the number isn't known, which is null too.
    /// </summary>
    private List<Honour>? Since(IEnumerable<Honour> honours)
    {
        if (Joined is not { } joined) return null;
        var won = honours.Where(h => h.Year >= joined.Year).ToList();
        return won.Count > 0 && won.All(h => h.Year != joined.Year) ? won : null;
    }
}
