using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>Something that has happened at another club, until the day is over.</summary>
/// <param name="Kind">Null for a farewell, as in <see cref="NewsArticle"/>.</param>
/// <param name="Club">Where the player is now, or was until they left.</param>
/// <param name="Other">For a signing, the club they came from.</param>
/// <param name="Weight">The lower, the more important: a club's world rank, or how many ranks it is from the user's.</param>
internal sealed record NewsStory(NewsKind? Kind, string Player, string Club, string? Other, DateTime Day, int Weight, int Fee, bool IsLoan, bool WasReleased);

/// <summary>What an email has said about a player, so that no other says it again up to this day.</summary>
internal sealed record NewsTold(string Player, NewsKind? Kind, DateTime Until);

/// <summary>
/// Which other clubs the news is about, and articles of our own about them, as the game writes none about someone who joins, is released or could
/// leave. During the day this only notes what the game's events say. What is still true once the day is over is sent, up to a limit.
/// </summary>
internal sealed class WorldNews
{
    private const int MostADay = 3, MostRumoursADay = 1, MostAWeek = 7;

    /// <summary>For how many days a player who had an article gets no other with the same story. A deal is announced up to 15 days before the player joins.</summary>
    private const int Quiet = 30;

    private readonly ConfigEntry<bool> _on, _farewells;

    // For the log. The game sends its emails away from the main thread.
    private int _outside, _emails, _deals;

    /// <summary>The worst world rank there is news about.</summary>
    internal ConfigEntry<int> Top { get; }

    /// <summary>How many ranks a club can be from the user's main team to count as well. 0 is off.</summary>
    internal ConfigEntry<int> Near { get; }

    internal WorldNews(ConfigFile file, string section, ConfigEntry<bool> on, ConfigEntry<bool> farewells)
    {
        (_on, _farewells) = (on, farewells);
        Top = file.Bind(section, "NewsTop", 10, new ConfigDescription("With news as articles, news about other clubs is only about those up to this world rank.", new AcceptableValueList<int>(10, 15, 20, 30, 50, 100)));
        Near = file.Bind(section, "NewsNear", 10, new ConfigDescription("Also news about clubs up to this many ranks above or below your main team. 0 is off.", new AcceptableValueList<int>(0, 5, 10, 15, 20, 30, 50)));
        NewsEmails.Hold = IsHeld;
        TransferNews.Keep = IsKept;
        GameEvents.Signed += Signed;
        GameEvents.Left += Left;
        GameEvents.Listed += Listed;
    }

    // Which clubs

    /// <summary>
    /// How important news about this club is, or null if there should be none. By the rank the game itself looks at for its news, which it writes
    /// down once a day. It is 0 for a club without one.
    /// </summary>
    private int? WeightOf(DataTeam? team)
    {
        if (team == null) return null;
        if (DataTeam.IsOwnedByUser(team)) return 0;
        var rank = team.PrevRank;
        if (rank <= 0) return null;
        var mine = GlobalValues.DataTeam?.PrevRank ?? 0;
        int? away = Near.Value > 0 && mine > 0 && Math.Abs(rank - mine) <= Near.Value ? Math.Abs(rank - mine) : null;
        return rank <= Top.Value ? Math.Min(rank, away ?? rank) : away;
    }

    private static DataTeam? Team(string? id) => string.IsNullOrEmpty(id) ? null : DataTeams.Get(id);

    private bool IsHeld(NewsEmail news)
    {
        if (!_on.Value || WeightOf(news.Team) != null) return false;
        Interlocked.Increment(ref _emails);
        return true;
    }

    private bool IsKept(ContractOffer offer)
    {
        if (!_on.Value || WeightOf(Team(offer.TeamInput)) != null || WeightOf(Team(offer.TeamOutput)) != null) return true;
        Interlocked.Increment(ref _deals);
        return false;
    }

    // What happens during the day

    /// <summary>The user's main team or academy, also one that has just closed. They have their own news.</summary>
    private static bool IsMine(DataTeam? team) => team != null && (DataTeam.IsOwnedByUser(team) || team.IsDisbanded);

    /// <summary>The club, also for its academy.</summary>
    private static string? OwnerOf(DataTeam? team) => team is { IsAcademy: true } && DataTeam.ResolveOwningClub(team) is { } owner ? owner.Id : team?.Id;

    private void Signed(Signing signing)
    {
        if (!_on.Value || signing.To is not { } to || IsMine(to) || IsMine(signing.From) || signing.Person.TryCast<DataPlayer>() is not { } player) return;
        if (OwnerOf(signing.From) == OwnerOf(to) || IsReturn(signing)) return; // A renewal, a move between a club and its academy, or the end of a loan.
        Note(NewsKind.Transfers, player, to, signing.From, signing.Contract.TransferPrice, signing.IsLoan);
    }

    /// <summary>The game books the end of a loan as a new contract at the player's own club.</summary>
    private static bool IsReturn(Signing signing) => !signing.IsLoan
        && signing.Person.Contract?.History.Snapshot().LastOrDefault(o => o != null && o.Pointer != signing.Contract.Pointer) is { TypeContract: TypeContract.LOAN } loan
        && OwnerOf(Team(loan.TeamOutput)) == OwnerOf(signing.To);

    private void Left(Departure departure)
    {
        if (!_on.Value || !_farewells.Value || departure.Reason is not (DepartureReason.ReleasedByClub or DepartureReason.ContractExpired)) return;
        if (departure.From is not { } team || IsMine(team) || departure.Person.TryCast<DataPlayer>() is not { } player) return;
        Note(null, player, team, wasReleased: departure.Reason == DepartureReason.ReleasedByClub);
    }

    private void Listed(DataUser person)
    {
        if (!_on.Value || person.TryCast<DataPlayer>() is not { } player || Team(player.TeamId) is not { } team || IsMine(team)) return;
        Note(NewsKind.Rumour, player, team);
    }

    private void Note(NewsKind? kind, DataPlayer player, DataTeam club, DataTeam? other = null, int fee = 0, bool isLoan = false, bool wasReleased = false)
    {
        if (new[] { WeightOf(club), WeightOf(other) }.Min() is not { } weight)
        {
            _outside++;
            return;
        }
        var due = Notes.Kept.Value.NewsDue;
        due.RemoveAll(s => s.Player == player.Id && s.Kind == kind); // Twice in one day, so only the last counts.
        due.Add(new(kind, player.Id, club.Id, other?.Id, Home.Today.Date, weight, fee, isLoan, wasReleased));
    }

    /// <summary>One of the game's emails has arrived with this article. On the main thread.</summary>
    internal static void Told(NewsEmail news, NewsArticle article)
    {
        if (article.Player is not { } player) return;
        var (told, today) = (Notes.Kept.Value.NewsTold, Home.Today.Date);
        told.Add(new(player.Id, article.Kind, today.AddDays(Quiet)));
        // The others only have a line in the list of deals.
        foreach (var offer in news.Offers) if (offer != null && offer.UserId != player.Id) told.Add(new(offer.UserId, article.Kind, today));
    }

    // Once the day is over

    /// <param name="send">Gets each article that is sent.</param>
    internal void SendDue(Action<NewsArticle> send)
    {
        var (notes, today) = (Notes.Kept.Value, Home.Today.Date);
        var stories = notes.NewsDue.OrderBy(s => s.Kind == NewsKind.Rumour).ThenBy(s => s.Weight).ThenByDescending(s => s.Fee).ToList();
        notes.NewsDue.Clear(); // First, so that one that can't be sent isn't tried again every day.
        notes.NewsTold.RemoveAll(t => t.Until < today.AddDays(-1));
        notes.NewsSent.RemoveAll(day => day <= today.AddDays(-7) || day > today);
        var (outside, emails, deals) = (_outside, Interlocked.Exchange(ref _emails, 0), Interlocked.Exchange(ref _deals, 0));
        _outside = 0;
        if (!_on.Value) return;

        var room = Math.Min(MostADay, MostAWeek - notes.NewsSent.Count);
        var (sent, rumours, told, over, past) = (0, 0, 0, 0, 0);
        foreach (var story in stories)
        {
            if (IsTold(story, notes.NewsTold)) { told++; continue; }
            if (sent >= room || story.Kind == NewsKind.Rumour && rumours >= MostRumoursADay) { over++; continue; }
            try
            {
                if (DataPlayers.Get(story.Player) is not { } player || Team(story.Club) is not { } club || !IsStillTrue(story, player)) { past++; continue; }
                send(NewsArticle.OfStory(story, player, club, Team(story.Other)).WithNumbers());
            }
            catch (Exception e)
            {
                Plugin.Logger.LogError($"An article about another club could not be sent: {e}");
                continue;
            }
            sent++;
            if (story.Kind == NewsKind.Rumour) rumours++;
            notes.NewsSent.Add(today);
            notes.NewsTold.Add(new(story.Player, story.Kind, today.AddDays(Quiet)));
        }
        Plugin.Logger.LogDebug($"News about other clubs on {today:yyyy-MM-dd}: {sent} articles sent. Held back: {outside} outside the chosen ranks, {told} told already, {past} no longer true, {over} over the limit, "
            + $"and of the game's own {emails} emails and {deals} deals.");
    }

    /// <summary>A player whose name was in any news isn't a rumour as well.</summary>
    private static bool IsTold(NewsStory story, List<NewsTold> all) => all.Any(t => t.Player == story.Player && t.Until >= story.Day && story.Kind switch
    {
        NewsKind.Rumour => true,
        null => t.Kind == null,
        _ => t.Kind is NewsKind.Transfers or NewsKind.Signing,
    });

    /// <summary>A rumour rests on the transfer list, the only sign of a move the game keeps for other clubs: they agree on a deal at once.</summary>
    private bool IsStillTrue(NewsStory story, DataPlayer player) => !player.Retired && story.Kind switch
    {
        null => _farewells.Value && string.IsNullOrEmpty(player.TeamId) && !DataOffers.HasAgreedPendingDeal(player),
        NewsKind.Rumour => player.TeamId == story.Club && !player.WillRetire && DataOffers.IsInPriceList(player) && !DataOffers.HasAgreedPendingDeal(player),
        _ => player.TeamId == story.Club,
    };
}
