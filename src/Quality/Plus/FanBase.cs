using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using QualityLib;

namespace Quality;

/// <summary>The fans of every club, how well known players are, and what stickers bring your club.</summary>
internal static partial class Finances
{
    private const double MostFans = 15_000_000, LoyalPart = 0.4, StarPull = 0.05;
    private const int Year = 12, FewestMonths = 3; // Months of viewers that are kept, and how many it takes on both sides to compare them.
    private const int Star = 80, Noted = 70; // From where on a player moves fans, and from where on we remember the club.
    private const int LastingCeiling = 95; // The game gives it only to the greatest careers.
    private const int Near = 5; // A popularity this close to the right one stays.

    private sealed class Crowd
    {
        public double Loyal { get; set; }
        public double Casual { get; set; }
        /// <summary>The viewers of each whole month, up to twelve, the newest last.</summary>
        public List<long> Months { get; set; } = new();
        /// <summary>The fans at each count of the last twelve months, by month as 202603. The first one is from before the first count.</summary>
        public Dictionary<int, double> Past { get; set; } = new();

        internal double All => Loyal + Casual;
        internal double Monthly => Months.Count == 0 ? 0 : Months.TakeLast(Year / 2).Average();
        internal bool Valid() => double.IsFinite(All) && Loyal >= 0 && Casual >= 0 && Months != null && Months.Count <= Year && Months.All(m => m >= 0)
            && Past != null && Curve().All(m => m.Valid());

        /// <summary>The curve of a club you didn't have. Nobody noted what moved its fans.</summary>
        internal List<FanMonth> Curve() => Past.OrderBy(p => p.Key).Select(p => new FanMonth { Month = p.Key, All = p.Value }).ToList();

        internal void Remember(int from, int month, double before)
        {
            if (Past.Count == 0) Past[from] = Math.Round(before);
            Past[month] = Math.Round(All);
            foreach (var old in Past.Keys.Where(m => m < month - 100).ToList()) Past.Remove(old); // A year ago.
        }

        /// <summary>Casual fans come and go. The more a club has, the fewer come.</summary>
        /// <returns>How many came, or left if it is below zero.</returns>
        internal double Move(double part)
        {
            var before = Casual;
            Casual *= 1 + (part > 0 ? part * Math.Max(0, 1 - All / MostFans) : part);
            return Casual - before;
        }

        internal double LoyalSpend => Loyal * 0.02;
        internal double CasualSpend => Casual * 0.004;
    }

    /// <summary>The part of the casual fans that comes and goes with a player.</summary>
    private static double Pull(int fame) => StarPull * Math.Max(0, fame - Star) / (100 - Star);

    /// <summary>The fans of a club and how many of them are loyal, or null while there are none.</summary>
    internal static (double All, double Loyal)? FansOf(DataTeam club)
    {
        lock (Gate) return IsActive && _open!.Fans.GetValueOrDefault(club.Id) is { } crowd ? (crowd.All, crowd.Loyal) : null;
    }

    private static double Fans(DataTeam club) => _open?.Fans.GetValueOrDefault(club.Id)?.All ?? FirstFans(club, Place(club));

    private static double FirstFans(DataTeam club, int place) => Math.Clamp(9_000_000 * Math.Pow(place, -0.7) * Math.Pow(club.PRRating / 90.0, 2), 2_000, MostFans);

    /// <summary>Clubs with a team, by their place. One we know stays, even while it is short of players.</summary>
    private static List<(DataTeam Team, int Place)> Clubs(Book book) => DataTeams.ERSTable().Snapshot().Select((t, i) => (Team: t, Place: i + 1))
        .Where(t => !t.Team.IsAcademy && !t.Team.IsDisbanded && (t.Team.MainSquad?.Count >= 5 || t.Team.Id == GlobalValues.TeamId || book.Fans.ContainsKey(t.Team.Id))).ToList();

    /// <summary>Clubs that have no fans yet get their first ones. Nothing is counted for the time before.</summary>
    private static void StartFans(Book book)
    {
        var (today, first) = (Date(Today), FirstWholeMonth());
        var to = new DateTime(today.Year, today.Month, 1);
        var months = Math.Clamp((to.Year - first.Year) * Year + to.Month - first.Month, 0, Year);
        var viewers = Watched(to.AddMonths(-months), months).Clubs;
        var clubs = Clubs(book);
        foreach (var (team, place) in clubs)
        {
            var crowd = Join(book, team, place);
            crowd.Months = viewers.GetValueOrDefault(team.Id)?.ToList() ?? new(new long[months]);
        }
        book.Titles = Finished(90).Select(t => t.Id).ToHashSet();
        book.Stars = StarsIn(Members(clubs), book);
    }

    private static Crowd Join(Book book, DataTeam team, int place)
    {
        if (book.Fans.TryGetValue(team.Id, out var crowd)) return crowd;
        return book.Fans[team.Id] = NewCrowd(team, place);
    }

    private static Crowd NewCrowd(DataTeam team, int place)
    {
        var all = FirstFans(team, place);
        return new() { Loyal = all * LoyalPart, Casual = all * (1 - LoyalPart) };
    }

    /// <summary>The month that just ended: stars, titles and viewers move the fans, then the players' popularity follows, then your fans buy.</summary>
    private static void CountMonth(Book book, DataTeam mine)
    {
        var clock = Stopwatch.StartNew();
        var from = Date(Today).AddMonths(-1);
        var (viewers, mvps) = Watched(from, 1);
        var clubs = Clubs(book);
        var here = clubs.Select(c => c.Team.Id).ToHashSet();
        foreach (var gone in book.Fans.Keys.Where(id => !here.Contains(id)).ToList()) book.Fans.Remove(gone);
        var known = Math.Min(Year, book.Fans.Values.Select(c => c.Months.Count).DefaultIfEmpty().Max());
        foreach (var (team, place) in clubs)
            if (!book.Fans.ContainsKey(team.Id)) Join(book, team, place).Months = new(new long[known]);

        var members = Members(clubs);
        var (had, why) = (book.Fans.ToDictionary(f => f.Key, f => f.Value.All), new List<FanMove>());
        MoveWithStars(book, members, mine.Id, why);
        var places = new Dictionary<string, double>();
        foreach (var tournament in CountTitles(book, mine.Id, why))
        {
            if (tournament.MVPId is { Length: > 0 } best) mvps[best] = mvps.GetValueOrDefault(best) + (long)(book.Fans.GetValueOrDefault(DataPlayers.Get(best)?.TeamId ?? "")?.Monthly ?? 0) / 2;
            foreach (var final in tournament.FinalList.Snapshot())
                if (final?.TeamId is { } id) places[id] = Math.Max(places.GetValueOrDefault(id), Worth(final.Place));
        }

        // The game starts in the middle of a month. Half a month can't be compared with a whole one.
        var whole = from >= FirstWholeMonth();
        foreach (var (id, crowd) in book.Fans)
        {
            if (whole) crowd.Months = crowd.Months.Append(viewers.GetValueOrDefault(id)?[0] ?? 0).TakeLast(Year).ToList();
            if (crowd.Move(Trend(crowd.Months)) is < 0 and var lost && id == mine.Id) why.Add(new() { Kind = FanReason.Slump, Change = lost });
            crowd.Loyal += crowd.Casual * 0.005 - crowd.Loyal * 0.0075;
            crowd.Remember(MonthOf(from), MonthOf(Date(Today)), had[id]);
        }
        if (whole)
            MoveFame(members.Select(m => (m.Player, Seen: m.Crowd.Monthly * (0.5 + m.Player.PrRating / 200.0) * (m.Starts ? 1 : 0.5) * (1 + places.GetValueOrDefault(m.Club) / 2)
                + 2.0 * mvps.GetValueOrDefault(m.Player.Id))));
        book.Stars = StarsIn(members, book);

        if (book.Fans.GetValueOrDefault(mine.Id) is { } ours)
        {
            Remember(book, from, had[mine.Id], ours.All, why);
            Pay(Rounded((ours.LoyalSpend + ours.CasualSpend) * PartOn(book, from, 1)), T($"Merchandise for {ours.All:N0} fans"), $"[QP:fans:{MonthOf(from)}]");
        }
        Plugin.Logger.LogInfo($"QP Finances counted the fans of {book.Fans.Count} clubs in {clock.ElapsedMilliseconds} ms.");
    }

    private static DateTime FirstWholeMonth()
    {
        var start = new DateTime(GlobalValues.StartGameDate.Ticks);
        var month = new DateTime(start.Year, start.Month, 1);
        return start.Day == 1 ? month : month.AddMonths(1);
    }

    /// <summary>The viewers of each club by month, and of the matches a player was the MVP of.</summary>
    private static (Dictionary<string, long[]> Clubs, Dictionary<string, long> Mvps) Watched(DateTime from, int months)
    {
        var (clubs, mvps) = (new Dictionary<string, long[]>(), new Dictionary<string, long>());
        if (months == 0) return (clubs, mvps);
        foreach (var match in MatchStorage.GetByDateRange(new(from.Ticks), new(from.AddMonths(months).Ticks - 1), null).Snapshot())
        {
            var viewers = match.ViewersTotal;
            if (viewers <= 0) continue;
            var date = new DateTime(match.Date.Ticks);
            var month = (date.Year - from.Year) * Year + date.Month - from.Month;
            if (month < 0 || month >= months) continue;
            Add(match.Team1Id, month, viewers);
            Add(match.Team2Id, month, viewers);
            if (match.MVPId is { Length: > 0 } best) mvps[best] = mvps.GetValueOrDefault(best) + viewers;
        }
        return (clubs, mvps);

        void Add(string? id, int month, int viewers)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (!clubs.TryGetValue(id, out var sums)) clubs.Add(id, sums = new long[months]);
            sums[month] += viewers;
        }
    }

    /// <summary>What the viewers of the last half year, against the one before, do to casual fans. Shorter early in a career.</summary>
    private static double Trend(List<long> months)
    {
        var half = months.Count / 2;
        if (half < FewestMonths) return 0;
        double now = months.TakeLast(half).Sum(), before = months.SkipLast(half).TakeLast(half).Sum();
        return Math.Clamp(0.1 * (before > 0 ? now / before - 1 : now > 0 ? 1 : 0), -0.08, 0.08);
    }

    // Players

    private static List<(DataPlayer Player, string Club, Crowd Crowd, bool Starts)> Members(List<(DataTeam Team, int Place)> clubs)
    {
        var members = new List<(DataPlayer, string, Crowd, bool)>();
        foreach (var (team, _) in clubs)
        {
            var (id, starters) = (team.Id, team.MainSquad.Snapshot().ToHashSet());
            var crowd = _open!.Fans[id];
            foreach (var player in team.GetAllPlayers().Snapshot()) members.Add((player, id, crowd, starters.Contains(player.Id)));
        }
        return members;
    }

    /// <summary>Where the best-known players are. One without a club stays in it, so that the next club gets the fans.</summary>
    private static Dictionary<string, string> StarsIn(List<(DataPlayer Player, string Club, Crowd Crowd, bool Starts)> members, Book book)
    {
        var stars = new Dictionary<string, string>();
        foreach (var (player, club, _, _) in members)
            if (player.PrRating >= Noted) stars[player.Id] = club;
        foreach (var id in book.Stars.Keys)
            if (!stars.ContainsKey(id) && DataPlayers.Get(id) is { Retired: false } player && player.PrRating >= Noted) stars.Add(id, "");
        return stars;
    }

    /// <param name="why">Gets what it did to the fans of your club.</param>
    private static void MoveWithStars(Book book, List<(DataPlayer Player, string Club, Crowd Crowd, bool Starts)> members, string mine, List<FanMove> why)
    {
        var now = new Dictionary<string, string>();
        foreach (var member in members) now[member.Player.Id] = member.Club;
        foreach (var (id, before) in book.Stars)
        {
            var club = now.GetValueOrDefault(id, "");
            if (club == before || DataPlayers.Get(id) is not { PrRating: > Star } player) continue;
            var pull = Pull(player.PrRating);
            var (left, came) = (book.Fans.GetValueOrDefault(before)?.Move(-pull), book.Fans.GetValueOrDefault(club)?.Move(pull));
            if (before == mine && left is { } lost) why.Add(new() { Kind = FanReason.Leaves, Name = player.Nick ?? "", Change = lost });
            if (club == mine && came is { } won) why.Add(new() { Kind = FanReason.Signs, Name = player.Nick ?? "", Change = won });
        }
    }

    /// <summary>The tournaments that ended since the last time, after their winners got their new fans.</summary>
    private static List<DataTournament> CountTitles(Book book, string mine, List<FanMove> why)
    {
        var finished = Finished(90);
        var fresh = finished.Where(t => book.Titles.Add(t.Id)).ToList();
        foreach (var tournament in fresh)
            if (tournament.FinalList.Snapshot().FirstOrDefault(f => f?.Place == 1)?.TeamId is { } winner
                && book.Fans.GetValueOrDefault(winner)?.Move(tournament.Tier switch { TournamentType.Major => 0.05, TournamentType.T1 => 0.02, _ => 0.01 }) is { } came && winner == mine)
                why.Add(new() { Kind = FanReason.Title, Name = tournament.Name ?? "", Change = came });
        book.Titles.IntersectWith(finished.Select(t => t.Id));
        return fresh;
    }

    /// <summary>
    /// The most watched player should be the best known one, and so on down the list. Everybody moves a little towards that. What some gain others lose,
    /// so the average of the world stays as the game left it. The greatest careers don't fall here, and get back half of what the game takes.
    /// </summary>
    private static void MoveFame(IEnumerable<(DataPlayer Player, double Seen)> players)
    {
        var all = players.Select(p => (p.Player, p.Seen, Fame: p.Player.PrRating)).OrderByDescending(p => p.Seen).ThenByDescending(p => p.Fame).ToList();
        var ladder = all.Select(p => p.Fame).OrderByDescending(f => f).ToList();
        var (up, down) = (new List<(DataPlayer Player, int Fame, int Step)>(), new List<(DataPlayer Player, int Fame, int Step)>());
        foreach (var (player, fame, gap) in all.Select((p, i) => (p.Player, p.Fame, Gap: ladder[i] - p.Fame)).Where(p => Math.Abs(p.Gap) >= Near).OrderByDescending(p => Math.Abs(p.Gap)))
        {
            if (gap < 0 && fame < Star || gap < 0 && DataPlayer.GetPrCeilingByCareer(player.Id) < LastingCeiling)
            {
                var step = Math.Min(Math.Min(2, -gap / Near), fame - DataPlayer.GetPrFloorByRating(player.Rating));
                if (step > 0) down.Add((player, fame, step));
                continue;
            }
            var room = DataPlayer.GetPrCeilingByCareer(player.Id) - fame;
            if (room <= 0) continue;
            if (gap > 0) up.Add((player, fame, Math.Min(room, Math.Min(3, gap / Near))));
            else if (Date(Today).Month % 2 == 0) up.Insert(0, (player, fame, 1));
        }
        var sum = Math.Min(up.Sum(p => p.Step), down.Sum(p => p.Step));
        Move(up, 1);
        Move(down, -1);

        void Move(List<(DataPlayer Player, int Fame, int Step)> list, int way)
        {
            var left = sum;
            foreach (var (player, fame, most) in list)
            {
                if (left == 0) return;
                var step = Math.Min(most, left);
                player.PrRating = fame + way * step;
                left -= step;
            }
        }
    }

    // Stickers

    /// <summary>
    /// The game makes a payout once for each Major, in the month after it. Your club's gets another sum here, wherever the game has written it. Payouts
    /// from before keep theirs.
    /// </summary>
    private static void NewStickers(DataTeam team, StickerPayout? __result)
    {
        try
        {
            if (__result is not { TotalViewers: > 0 } payout || !IsActive || team == null || team.Id != GlobalValues.TeamId) return;
            var matches = payout.Matches.Snapshot();
            if (matches.Count == 0) return;
            double fans;
            lock (Gate) fans = Fans(team);
            var stage = payout.StageReached switch
            {
                ViewershipStage.Stage2 => 1.1,
                ViewershipStage.Stage3 => 1.2,
                ViewershipStage.Quarter => 1.3,
                ViewershipStage.Semi => 1.35,
                ViewershipStage.Final => StickerMoney.WonTitle(payout) ? 1.5 : 1.4,
                _ => 1
            };
            var viewers = payout.TotalViewers;
            var amount = (int)Math.Round(Math.Min(int.MaxValue, (0.12 * viewers / matches.Count + 0.02 * fans) * stage));
            if (amount <= 0) return;
            // This one can fail, so it comes first. Then nothing has changed yet.
            var stickers = StickerMoney.SplitOfMonth(payout, amount);
            (payout.Amount, payout.Remaining, payout.Stickers) = (amount, amount, stickers);
            var left = amount;
            for (var i = 0; i < matches.Count; i++)
            {
                var part = i == matches.Count - 1 ? left : Math.Min(left, (int)Math.Round((double)amount * matches[i].ViewersTotal / viewers));
                matches[i].Amount = part;
                left -= part;
            }
        }
        catch (Exception e) { Plugin.Logger.LogError(e); }
    }
}
