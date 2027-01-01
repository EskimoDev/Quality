using System;
using System.Collections.Generic;
using System.Linq;

namespace Quality;

/// <summary>
/// One player's career on their last day. It is worked out once and kept with the email, so an old email still has its numbers. Teams are ids.
/// What isn't known is null or missing, never 0. The internal members are only worked out from the others, so they aren't saved.
/// </summary>
/// <param name="Name">The real name.</param>
/// <param name="LastClub">The one they last left. It can be an academy.</param>
/// <param name="WasFree">Whether they had no club on the last day.</param>
/// <param name="Next">Coach or analyst, if they become one.</param>
/// <param name="Since">The first year with anything in it, or the save's first if they were at a club then.</param>
/// <param name="IsWhole">Whether everything they ever played is in here. If not, they had a career before the save began.</param>
/// <param name="Seasons">Oldest first. A year without a map and without an honour has no row.</param>
/// <param name="Unread">Years that couldn't be read in time, so their maps are missing in the rows and in the numbers.</param>
/// <param name="Clubs">Oldest first, by club and not by academy, as the game doesn't note moves between the two.</param>
/// <param name="Wins">Every title and MVP award, Majors first and the newest first within a tier.</param>
/// <param name="Podiums">Second and third places, the biggest first. Only for someone with few titles.</param>
/// <param name="Numbers">Null without a map.</param>
/// <param name="Home">Their time at the user's club, or null if they were never there.</param>
internal sealed record CareerRecord(string Player, string Nick, string Name, int? Age, DateTime LastDay, string? LastClub, bool WasFree, StaffRole? Next,
    int? Since, bool IsWhole, List<CareerSeason> Seasons, List<int> Unread, List<CareerStay> Clubs, List<CareerWin> Wins, List<CareerWin> Podiums, CareerNumbers? Numbers, CareerHome? Home)
{
    internal IEnumerable<CareerWin> Titles => Wins.Where(w => w.IsTitle);
    internal int Majors => Titles.Count(w => w.Tier == TournamentType.Major);
    /// <summary>International titles up to the last day. They are looked up each time, so an older email has them too.</summary>
    internal IReadOnlyList<CupWin> Cups { get; init; } = Array.Empty<CupWin>();
    internal int MvpAwards => Wins.Count(w => w.Mvp) + Cups.Count(c => c.Mvp);
    internal IEnumerable<CareerWin> WonIn(int year) => Wins.Where(w => w.Year == year);

    /// <summary>The move with the highest fee, or null if none is known. Loans don't count.</summary>
    internal CareerStay? BiggestTransfer => Clubs.Where(c => c.Fee != null).OrderByDescending(c => c.Fee).FirstOrDefault();
}

/// <param name="Rating">The EMTV rating.</param>
/// <param name="Top20">The place in that year's top 20.</param>
/// <param name="IsBest">At most one season is, and none in a career of fewer than three.</param>
internal sealed record CareerSeason(int Year, int? Maps, double? Rating, int? Top20, bool IsBest);

/// <param name="Place">Null for an MVP award where the place isn't known.</param>
/// <param name="Team">Who they played for then. It can be an academy.</param>
internal sealed record CareerWin(int Year, TournamentType Tier, string Name, string Logo, int? Place, bool Mvp, string? Team)
{
    /// <summary>A win below tier 2 is no title, as in the Hall of fame. It is only here for its MVP award.</summary>
    internal bool IsTitle => Place == 1 && Tier is TournamentType.Major or TournamentType.T1 or TournamentType.T2;
}

/// <summary>From joining a club to leaving it.</summary>
/// <param name="Team">Empty for a time without a club.</param>
/// <param name="From">Null if they were there before the first move that is known.</param>
/// <param name="Fee">Null for a free move, or if it isn't known.</param>
/// <param name="Loans">Times at other clubs in between.</param>
internal sealed record CareerStay(string Team, DateTime? From, DateTime To, int? Fee, List<CareerLoan> Loans);

internal sealed record CareerLoan(string Team, DateTime From, DateTime To);

/// <summary>The sum of the seasons, so qualifiers aren't in it. Only the best map is the game's own count, which has them.</summary>
/// <param name="Headshots">Null while a year is missing, as is MapsWon.</param>
internal sealed record CareerNumbers(int Maps, int Kills, int Deaths, double Rating, int? ClutchesWon, int? Headshots, int? MapsWon, CareerMap? BestMap)
{
    internal double KillsToDeaths => (double)Kills / Math.Max(1, Deaths);
}

/// <summary>The map they won most often.</summary>
/// <param name="Name">The game's own, such as Mirage.</param>
internal sealed record CareerMap(string Name, int Maps, int Won);

/// <summary>Main team and academy together, over every stay.</summary>
/// <param name="Seasons">How many years they played a map for it. Null for none or while a year is missing, as are Maps and Rating.</param>
/// <param name="Titles">Null for none, or if the team of a title isn't known. The same goes for the Majors among them and the awards.</param>
internal sealed record CareerHome(string Team, List<CareerPeriod> Periods, int? Seasons, int? Maps, double? Rating, int? Titles, int? Majors, int? MvpAwards);

/// <param name="From">As in <see cref="CareerStay"/>.</param>
internal sealed record CareerPeriod(DateTime? From, DateTime To);
