using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

/// <summary>
/// Who has played together, at every club, and the friendships that come from it. Once a week the game's own list of results is read, and nothing else:
/// no match is opened and the game isn't changed.
/// </summary>
internal static partial class PersonCharacter
{
    private enum Tie { Grown, Chosen, Starting }

    // A bond is a row of numbers. There are thousands of them, and the file is written with every save.
    private const int BondSeries = 0, BondWon = 1, BondTitles = 2, BondTried = 3, BondApart = 4, BondLength = 5;

    /// <summary>Two friends or two rivals.</summary>
    private abstract class Pair : Unread
    {
        public string A { get; set; } = "";
        public string B { get; set; } = "";

        internal string Key => PairKey(A, B);
        internal bool Is(string id) => A == id || B == id;
        internal string With(string id) => A == id ? B : A;
        protected bool HasBoth => !string.IsNullOrEmpty(A) && !string.IsNullOrEmpty(B) && A != B;
    }

    /// <summary>Finds the pairs of a player without going through all of them.</summary>
    private sealed class PairIndex<T> where T : Pair
    {
        private Dictionary<string, List<T>>? _rows;
        private int _indexed;

        internal IReadOnlyList<T> Of(List<T> pairs, string id)
        {
            if (_rows == null || _indexed != pairs.Count)
            {
                (_rows, _indexed) = (new(), pairs.Count);
                foreach (var pair in pairs)
                    foreach (var one in new[] { pair.A, pair.B })
                    {
                        if (!_rows.TryGetValue(one, out var rows)) _rows.Add(one, rows = new());
                        rows.Add(pair);
                    }
            }
            return _rows.TryGetValue(id, out var found) ? found : Array.Empty<T>();
        }

        internal void Clear() => _rows = null;
    }

    private sealed class Friend : Pair
    {
        /// <summary>A starting pair is never saved.</summary>
        public Tie Tie { get; set; }
        /// <summary>Friend or Best. A record from before there were levels has none and is of best friends.</summary>
        public Feeling Level { get; set; } = Feeling.Best;
        /// <summary>The first day of the present level.</summary>
        public int Since { get; set; }

        internal bool Valid(int today) => HasBoth && Tie is Tie.Grown or Tie.Chosen
            && Level is Feeling.Friend or Feeling.Best && Since > 0 && Since <= today;
    }

    /// <summary>For the psychologist's next letter.</summary>
    private sealed class FriendNote : Unread
    {
        public string A { get; set; } = "";
        public string B { get; set; } = "";
        public bool Lost { get; set; }
        /// <summary>They were friends and are best friends now.</summary>
        public bool Best { get; set; }
        public int Day { get; set; }
        /// <summary>The day of the letter that told it, or 0.</summary>
        public int Told { get; set; }

        internal bool Valid(int today) => !string.IsNullOrEmpty(A) && !string.IsNullOrEmpty(B) && Day > 0 && Day <= today && Told >= 0 && Told <= today;
    }

    private sealed partial class DuoSection
    {
        /// <summary>The first day that isn't counted yet, or 0 before the first count.</summary>
        public int To { get; set; }
        /// <summary>By both ids: series, won, titles, draws so far, and the day they were first seen apart or 0.</summary>
        public Dictionary<string, int[]> Bonds { get; set; } = new();
        public List<Friend> Friends { get; set; } = new();
        /// <summary>Pairs that were changed or removed. They don't come back by themselves.</summary>
        public HashSet<string> Removed { get; set; } = new();
        public List<FriendNote> News { get; set; } = new();

        private bool BondsFit(int today) => To >= 0 && To <= today && Removed != null && Bonds != null
            && Bonds.All(b => b.Key.Split('|').Length == 2 && b.Value is { Length: BondLength } n && n.All(v => v >= 0) && n[BondWon] <= n[BondSeries] && n[BondApart] <= today)
            && Friends != null && Friends.All(f => f?.Valid(today) == true && (f.Tie != Tie.Grown || Bonds.ContainsKey(f.Key)))
            // How many friends somebody may have is a rule for new ones only.
            && UniqueIds(Friends.Select(f => f.Key)) && UniqueIds(Friends.Where(f => f.Level == Feeling.Best).SelectMany(f => new[] { f.A, f.B }))
            && News != null && News.All(n => n?.Valid(today) == true);

        private readonly PairIndex<Friend> _index = new();

        /// <summary>The saved friendships of this player. Call <see cref="Changed"/> after adding, removing or changing the level of one.</summary>
        internal IReadOnlyList<Friend> Of(string id) => _index.Of(Friends, id);

        internal void Changed() => _index.Clear();

        // Friendships go by the calendar, so a pause changes nothing. What happened at the last club is no news at the next one.
        private void ResumeBonds()
        {
            if (Club != GlobalValues.TeamId) News.Clear();
        }
    }

    private static string PairKey(string one, string other) => string.CompareOrdinal(one, other) < 0 ? $"{one}|{other}" : $"{other}|{one}";

    private static (string, string) BothOf(string key) => (key[..key.IndexOf('|')], key[(key.IndexOf('|') + 1)..]);

    private static int PointsOf(int[] bond) => bond[BondSeries] + bond[BondWon] + TitlePoints * bond[BondTitles];

    private static int DayNumber(Il2CppSystem.DateTime date) => (int)(date.Ticks / TimeSpan.TicksPerDay);

    /// <summary>Your academy counts as your club. Somebody on loan is where they play.</summary>
    private static string TeamOf(DataPlayer player) => player.TeamId is not { Length: > 0 } team ? "" : DataTeam.IsOwnedByUser(team) ? GlobalValues.TeamId : team;

    private static bool AreTogether(DataPlayer one, DataPlayer other) => TeamOf(one) is { Length: > 0 } team && team == TeamOf(other);

    // Who is close to whom

    internal enum Feeling { Nemesis = -2, Rival, None, Friend, Best }

    private static Friend? SavedBest(DuoSection duos, string id) => duos.Of(id).FirstOrDefault(f => f.Level == Feeling.Best);

    /// <summary>The best friendship of this player, also while it rests because one of the two is neutral.</summary>
    private static Friend? BestRow(DuoSection duos, string id)
    {
        if (SavedBest(duos, id) is { } friend) return friend;
        return PersonSettings.Pairs.Value && PersonDuoList.PartnerOf(id) is { } other && !duos.Removed.Contains(PairKey(id, other)) && SavedBest(duos, other) == null
            ? new() { A = id, B = other, Tie = Tie.Starting } : null;
    }

    /// <summary>All friendships of this player, each pair once. A starting pair can have become friends while that setting was off.</summary>
    private static IEnumerable<Friend> FriendRows(DuoSection duos, string id)
    {
        var rows = duos.Of(id);
        return BestRow(duos, id) is { Tie: Tie.Starting } best ? rows.Where(f => f.Key != best.Key).Prepend(best) : rows;
    }

    private static Feeling FriendLevel(DuoSection duos, string one, string other) => FriendRows(duos, one).FirstOrDefault(f => f.Is(other))?.Level ?? Feeling.None;

    /// <summary>Whether two players are friends at any level, also while it rests.</summary>
    private static bool AreFriends(string one, string other) => AskPart(DuoName, () => FriendLevel(Current!.Sections!.Duos!, one, other)) != Feeling.None;

    /// <summary>Whether friends and rivals of this player count now. Those of somebody neutral rest.</summary>
    private static bool CanFeel(string id) => Has(id) && !Neutral(id);

    /// <summary>What two players are to each other, at any club. Ask <see cref="Visible"/> before a page names it.</summary>
    internal static Feeling BondOf(string one, string other)
    {
        lock (Gate)
        {
            if (one == other || !CanFeel(one) || !CanFeel(other)) return Feeling.None;
            return FeudWith(one, other) is not Feeling.None and var feud ? feud : AskPart(DuoName, () => FriendLevel(Current!.Sections!.Duos!, one, other));
        }
    }

    internal static bool AreRivals(string one, string other) => BondOf(one, other) < Feeling.None;

    /// <summary>All friends and rivals of this player, the best friend first and a nemesis last.</summary>
    internal static List<(string Id, Feeling Level)> BondsOf(string id)
    {
        lock (Gate)
        {
            if (!CanFeel(id)) return new();
            var friends = AskPart(DuoName, () => FriendRows(Current!.Sections!.Duos!, id).Select(f => (Id: f.With(id), f.Level)).ToList()) ?? new();
            return friends.Concat(FeudsOf(id).Select(f => (Id: f.With(id), f.Level))).Where(b => CanFeel(b.Id)).OrderByDescending(b => b.Level).ToList();
        }
    }

    /// <summary>The id of the best friend this player has now, or null.</summary>
    internal static string? PartnerOf(string id)
    {
        lock (Gate)
            return AskPart(DuoName, () => BestRow(Current!.Sections!.Duos!, id)?.With(id) is { } other && CanFeel(id) && CanFeel(other) ? other : null);
    }

    /// <summary>The one at your club who counts for a contract. A rival counts before a friend, and nothing adds up.</summary>
    internal static (Feeling Level, DataPlayer Mate)? Strongest(DataPlayer player)
    {
        lock (Gate)
        {
            if (!CanFeel(player.Id)) return null;
            var first = GlobalValues.DataTeam.GetAllPlayersAndAcademy().Snapshot().Where(IsWith).Select(p => (Level: BondOf(player.Id, p.Id), Mate: p))
                .Where(b => b.Level != Feeling.None).OrderBy(b => b.Level < Feeling.None ? (int)b.Level : Feeling.Best - b.Level)
                .ThenByDescending(b => b.Mate.Rating).ThenBy(b => b.Mate.Id, StringComparer.Ordinal).FirstOrDefault();
            return first.Mate == null ? null : first;
        }
    }

    /// <summary>Whom a contract names for it, or null if nobody counts or one of the two is hidden.</summary>
    internal static string? BondRow(DataPlayer player)
    {
        if (Strongest(player) is not var (level, mate) || !Visible(player.Id) || !Visible(mate.Id)) return null;
        return level switch
        {
            Feeling.Best => T($"Best friend here: {mate.Nick}"),
            Feeling.Friend => T($"Friend here: {mate.Nick}"),
            Feeling.Rival => T($"Rival here: {mate.Nick}"),
            _ => T($"Nemesis here: {mate.Nick}")
        };
    }

    /// <summary>Whether both friends are under contract with you, main team or academy, and neither is on loan.</summary>
    private static bool HasFriendHere(DataPlayer player) => PartnerOf(player.Id) is { } id && DataPlayers.Get(id) is { } other && IsWithYou(player) && IsWithYou(other);

    private static bool IsWithYou(DataPlayer player) => !player.Retired && DataTeam.IsOwnedByUser(player.TeamId ?? "") && !ContractEngine.IsOnLoan(player);

    // The count

    private static void SettleBonds(Sections sections)
    {
        var duos = sections.Duos!;
        duos.News.RemoveAll(n => !Recent(n.Day, NewsMonths));
        var isWeek = duos.To == 0 || Today - duos.To >= Week;
        FadeFriends(duos, isWeek);
        if (!isWeek || CountBonds(duos, sections.Facts, RivalsActive ? sections.Rivals : null) is not { } counted) return;
        DropBonds(duos);
        MakeBest(duos);
        MakeFriends(duos, counted);
    }

    /// <summary>
    /// Adds the days since the last count and returns what they brought, or null if the game has no list. Everything is read before anything is added, so an
    /// error can't leave half a week that is counted again.
    /// </summary>
    /// <param name="rivals">Gets the matches and finals since its own first day, or null while rivalries are off.</param>
    private static Dictionary<string, int[]>? CountBonds(DuoSection duos, FactSection? facts, RivalSection? rivals)
    {
        if (DataStandings.Ledger is not { Matches: { } matches } ledger) return null;
        var from = duos.To;
        var results = rivals is { From: > 0 } ? new RivalCount() : null;
        var champions = new Dictionary<string, string>();
        foreach (var ended in ledger.Events.Snapshot())
            if (DayNumber(ended.EndDate) is var day && day >= from && day < Today && ended.TournamentId is { Length: > 0 } id
                && DataTournaments.Get(id)?.FinalList.Snapshot().FirstOrDefault(f => f.Place == 1)?.TeamId is { Length: > 0 } champion)
            {
                champions[id] = champion;
                if (results != null && day >= rivals!.From) results.Ended[id] = ended.Tier is TournamentType.Major or TournamentType.T1;
            }

        var counted = new Dictionary<string, int[]>();
        var added = new Dictionary<string, int>(); // Since 0.21 last counted.
        var finals = new Dictionary<string, StandingsMatch>();
        var seen = new HashSet<string>();
        foreach (var row in matches.Snapshot())
        {
            var day = DayNumber(row.Date);
            if (day >= Today || day < from && champions.Count == 0 || row.TournamentId is not { Length: > 0 } tournament) continue;
            // The five who won the title are those of the champion's last win. That can be before the days to count.
            if (champions.TryGetValue(tournament, out var champion) && row.WinnerId == champion
                && (!finals.TryGetValue(tournament, out var last) || day >= DayNumber(last.Date))) finals[tournament] = row;
            if (day < from || string.IsNullOrEmpty(row.MatchId) || !seen.Add(row.MatchId)) continue;
            if (results != null && day >= rivals!.From) results.Matches.Add(row);
            foreach (var won in new[] { true, false })
                foreach (var pair in PairsIn(won ? row.WinnerLineup : row.LoserLineup))
                {
                    var bond = In(counted, pair);
                    bond[BondSeries]++;
                    if (won) bond[BondWon]++;
                    if (from == 0 && facts != null && day >= facts.PairsTo) added[pair] = added.GetValueOrDefault(pair) + 1;
                }
        }
        foreach (var (tournament, final) in finals)
        {
            foreach (var pair in PairsIn(final.WinnerLineup)) In(counted, pair)[BondTitles]++;
            if (results?.Ended.ContainsKey(tournament) == true) results.Finals.Add(final);
        }

        duos.To = Today;
        if (rivals != null) rivals.Count = results; // SettleRivals uses it up this same morning.
        foreach (var (pair, more) in counted)
        {
            var bond = In(duos.Bonds, pair);
            for (var i = BondSeries; i <= BondTitles; i++) bond[i] += more[i];
        }
        if (from != 0 || facts == null) return counted;
        // 0.21 counted series only, but for longer than the game keeps its list.
        foreach (var (pair, series) in facts.Pairs)
        {
            if (pair.Split('|') is not { Length: 2 }) continue;
            var bond = In(duos.Bonds, pair);
            bond[BondSeries] = Math.Max(bond[BondSeries], series + added.GetValueOrDefault(pair));
        }
        (facts.Pairs, facts.PairsTo) = (new(), Today);
        return counted;

        static int[] In(Dictionary<string, int[]> bonds, string pair)
        {
            if (!bonds.TryGetValue(pair, out var bond)) bonds.Add(pair, bond = new int[BondLength]);
            return bond;
        }
    }

    private static List<string> FiveIn(Il2CppSystem.Collections.Generic.List<string> side) => side.Snapshot().Where(id => !string.IsNullOrEmpty(id) && !id.Contains('|')).Distinct().ToList();

    private static IEnumerable<string> PairsIn(Il2CppSystem.Collections.Generic.List<string> side)
    {
        var five = FiveIn(side);
        for (var i = 0; i < five.Count; i++)
            for (var j = i + 1; j < five.Count; j++) yield return PairKey(five[i], five[j]);
    }

    /// <summary>Forgets who hardly played together before they parted, who parted long ago, and who is gone. FadeFriends sees to grown friendships.</summary>
    private static void DropBonds(DuoSection duos)
    {
        var teams = new Dictionary<string, string?>(); // Null for someone who is gone.
        string? TeamNow(string id)
        {
            if (!teams.TryGetValue(id, out var team)) teams.Add(id, team = DataPlayers.Get(id) is { Retired: false } player ? TeamOf(player) : null);
            return team;
        }
        var friends = duos.Friends.Where(f => f.Tie == Tie.Grown).Select(f => f.Key).ToHashSet();
        foreach (var (pair, bond) in duos.Bonds.ToList())
        {
            if (friends.Contains(pair)) continue;
            var (a, b) = BothOf(pair);
            if (TeamNow(a) is not { } one || TeamNow(b) is not { } other) duos.Bonds.Remove(pair);
            else if (one != "" && one == other) bond[BondApart] = 0;
            else if (bond[BondSeries] < FewestTogether || bond[BondApart] > 0 && !Recent(bond[BondApart], 2 * DriftMonths)) duos.Bonds.Remove(pair);
            else if (bond[BondApart] == 0) bond[BondApart] = Today;
        }
    }

    // Friends

    /// <summary>Friends of a year who go on playing together, if both have the place free. Nobody is replaced.</summary>
    private static void MakeBest(DuoSection duos)
    {
        foreach (var friend in duos.Friends.Where(f => f.Level == Feeling.Friend && !Recent(f.Since, BestMonths)
                && duos.Bonds.GetValueOrDefault(f.Key) is { } bond && bond[BondApart] == 0 && PointsOf(bond) >= BestPoints)
            .OrderByDescending(f => PointsOf(duos.Bonds[f.Key])).ThenBy(f => f.Key, StringComparer.Ordinal).ToList())
        {
            var (a, b) = (friend.A, friend.B);
            if (!CanFeel(a) || !CanFeel(b) || BestRow(duos, a) != null || BestRow(duos, b) != null) continue;
            (friend.Level, friend.Since) = (Feeling.Best, Today);
            duos.Changed();
            if (IsYours(a) && IsYours(b)) duos.News.Add(new() { A = a, B = b, Best = true, Day = Today });
        }
    }

    private static bool HasRoom(DuoSection duos, string id) => FriendRows(duos, id).Count(f => f.Level == Feeling.Friend) < MostFriends;

    /// <param name="counted">What this count brought. A title in it is another chance for two who didn't click before.</param>
    private static void MakeFriends(DuoSection duos, Dictionary<string, int[]> counted)
    {
        foreach (var (pair, bond) in duos.Bonds.Where(b => b.Value[BondApart] == 0 && PointsOf(b.Value) >= FriendPoints)
            .OrderByDescending(b => PointsOf(b.Value)).ThenBy(b => b.Key, StringComparer.Ordinal).ToList())
        {
            var chances = bond[BondTried] == 0 ? 1 : counted.GetValueOrDefault(pair)?[BondTitles] ?? 0;
            var (a, b) = BothOf(pair);
            if (chances == 0 || duos.Removed.Contains(pair) || !CanFeel(a) || !CanFeel(b) || FeudWith(a, b) != Feeling.None || FriendLevel(duos, a, b) != Feeling.None
                || !HasRoom(duos, a) || !HasRoom(duos, b)) continue;
            var clicked = false;
            for (; chances > 0 && !clicked; chances--) clicked = Clicks(Current!.Seed, pair, ++bond[BondTried]);
            if (!clicked) continue;
            duos.Friends.Add(new() { A = a, B = b, Level = Feeling.Friend, Since = Today });
            duos.Changed();
            if (IsYours(a) && IsYours(b)) duos.News.Add(new() { A = a, B = b, Day = Today });
        }
    }

    // From the career's seed, so loading again gives the same answer.
    private static bool Clicks(int seed, string pair, int draw)
    {
        return Roll(seed, $"{pair}|{draw}") < 1d / FriendOdds;
    }

    private static double Roll(int seed, string key)
    {
        var state = (ulong)(uint)seed << 32 | (uint)Seed(17, key);
        return Next(ref state);
    }

    private static bool IsYours(string id) => DataPlayers.Get(id) is { } player && DataTeam.IsOwnedByUser(player.TeamId ?? "");

    /// <param name="all">Once a week, with the count. On other days only pairs with someone who is with you or was yesterday.</param>
    private static void FadeFriends(DuoSection duos, bool all)
    {
        var yours = all ? null : GlobalValues.DataTeam.GetAllPlayersAndAcademy().Snapshot().Select(p => p.Id).Concat(duos.Here ?? new()).ToHashSet();
        foreach (var friend in duos.Friends.ToList())
        {
            var (a, b) = (friend.A, friend.B);
            if (yours != null && !yours.Contains(a) && !yours.Contains(b)) continue;
            if (DataPlayers.Get(a) is not { Retired: false } one || DataPlayers.Get(b) is not { Retired: false } other) EndFriend(duos, friend);
            else if (friend.Tie == Tie.Grown)
            {
                var bond = duos.Bonds[friend.Key];
                if (FadeExpired(duos, friend)) continue;
                if (AreTogether(one, other)) bond[BondApart] = 0;
                else if (bond[BondApart] == 0) bond[BondApart] = Today;
            }
        }
    }

    /// <summary>
    /// A year apart, and a year at this level, takes one level. An open matter between the two can delay it. Once due, a reunion during that delay
    /// doesn't reset the date.
    /// </summary>
    private static bool FadeExpired(DuoSection duos, Friend friend)
    {
        var apart = duos.Bonds[friend.Key][BondApart];
        if (apart == 0 || Recent(apart, DriftMonths) || Recent(friend.Since, DriftMonths)) return false;
        if (HasMatter((one, other) => friend.Is(one) && friend.Is(other))) return true;
        if (friend.Level == Feeling.Best)
        {
            (friend.Level, friend.Since) = (Feeling.Friend, Today);
            duos.Changed();
        }
        else
        {
            EndFriend(duos, friend);
            if (IsYours(friend.A) || IsYours(friend.B)) duos.News.Add(new() { A = friend.A, B = friend.B, Lost = true, Day = Today });
        }
        return true;
    }

    /// <summary>Their points start again from 0.</summary>
    private static void EndFriend(DuoSection duos, Friend friend)
    {
        duos.Friends.Remove(friend);
        duos.Bonds.Remove(friend.Key);
        duos.Changed();
    }

    private static void DropFriend(Book book, string id) => WithPart(book, DuoName, sections =>
    {
        foreach (var friend in sections.Duos!.Of(id)) EndFriend(sections.Duos, friend);
    });

    // What the player sees

    /// <summary>A friend or rival as the pages show them: why, since when and how it is going.</summary>
    internal sealed record Relation(Feeling Level, DataPlayer Player, string Why, string Since, string Going);

    /// <summary>Everybody the pages name beside this player: the best friend, the nemesis, then friends and rivals by points. Hidden players are left out.</summary>
    internal static List<Relation> Relations(string id)
    {
        lock (Gate)
        {
            if (!CanFeel(id) || !Visible(id) || DataPlayers.Get(id) is not { } player) return new();
            var friends = AskPart(DuoName, () =>
            {
                var duos = Current!.Sections!.Duos!;
                return FriendRows(duos, id).OrderByDescending(f => duos.Bonds.GetValueOrDefault(f.Key) is { } bond ? PointsOf(bond) : 0)
                    .ThenBy(f => f.Key, StringComparer.Ordinal).Select(f => RelationOf(duos, f, player)).OfType<Relation>().ToList();
            }) ?? new();
            return friends.Concat(RivalRelations(player)).OrderBy(r => r.Level switch { Feeling.Best => 0, Feeling.Nemesis => 1, Feeling.Friend => 2, _ => 3 }).ToList();
        }
    }

    /// <summary>The other one of a pair, or null if the pages say nothing about them.</summary>
    private static DataPlayer? ShownMate(string id) => CanFeel(id) && Visible(id) ? DataPlayers.Get(id) : null;

    private static Relation? RelationOf(DuoSection duos, Friend friend, DataPlayer player)
    {
        if (ShownMate(friend.With(player.Id)) is not { } mate) return null;
        var bond = friend.Tie == Tie.Grown ? duos.Bonds[friend.Key] : null;
        var going = AreTogether(player, mate) ? T("In the same team") : bond?[BondApart] > 0 ? T($"Apart since {Date(bond[BondApart]):MMMM yyyy}") : "";
        if (friend.Tie == Tie.Starting) return new(friend.Level, mate, T("Publicly known duo"), T("Comes with Quality"), going);
        var since = T($"Since {Date(friend.Since):MMMM yyyy}");
        if (bond == null) return new(friend.Level, mate, T("Chosen by you"), since, going);
        var (series, titles) = (bond[BondSeries], bond[BondTitles]);
        return new(friend.Level, mate, titles == 0 ? T($"{series} series together")
            : T(titles, $"{series} series and 1 title together", $"{series} series and {titles} titles together"), since, going);
    }

    /// <summary>The psychologist's letter goes out today and tells what is new.</summary>
    private static void TellFriendNews(Book book) => WithPart(book, DuoName, sections =>
    {
        foreach (var news in sections.Duos!.News.Where(n => n.Told == 0)) news.Told = Today;
    });

    /// <summary>What the letter of that day says about friends. Hidden and neutral players are left out, also in an old letter.</summary>
    private static string FriendNews(int day)
    {
        return AskPart(DuoName, () =>
        {
            var (made, best, lost) = (Names(n => !n.Lost && !n.Best), Names(n => n.Best), Names(n => n.Lost));
            return string.Join(" ", new[] { made == "" ? "" : T($"New friends: {made}."), best == "" ? "" : T($"New best friends: {best}."),
                lost == "" ? "" : T($"Lost touch: {lost}.") }.Where(line => line != ""));
        }) ?? "";

        string Names(Func<FriendNote, bool> which) => string.Join(", ", Current!.Sections!.Duos!.News.Where(n => n.Told == day && which(n) && ShowWords(n.A) && ShowWords(n.B))
            .Select(n => T($"{DataPlayers.Get(n.A)?.Nick} and {DataPlayers.Get(n.B)?.Nick}")));
    }

    // The cheat "Choose partners"

    /// <param name="Taken">The nick of the partner they have already, or empty.</param>
    internal sealed record PartnerChoice(DataPlayer Player, int Series, string Taken);

    /// <summary>Whether a partner can be named here. Somebody whose best friend is hidden or neutral has one already, but the page doesn't say so.</summary>
    internal static bool HasNoPartner(string id) { lock (Gate) return AskPart(DuoName, () => BestRow(Current!.Sections!.Duos!, id) == null); }

    /// <summary>The players of the same team, or why nobody can be chosen.</summary>
    internal static (List<PartnerChoice> Mates, string Problem) PartnerChoices(DataPlayer player)
    {
        lock (Gate)
        {
            if (Neutral(player.Id)) return (new(), T("A neutral player has no partner."));
            if (IsBlocked(player.Id)) return (new(), OpenDeal);
            var team = TeamOf(player);
            var mates = AskPart(DuoName, () => (team == "" ? null : team == GlobalValues.TeamId ? GlobalValues.DataTeam.GetAllPlayersAndAcademy()
                    : DataTeams.Get(team)?.GetAllPlayers()).Snapshot()
                .Where(p => p is { Retired: false } && p.Id != player.Id && p.Id != PartnerOf(player.Id) && CanFeel(p.Id) && !Hidden(p.Id) && !AreRivals(player.Id, p.Id))
                .Select(p => (Player: p, Partner: BestRow(Current!.Sections!.Duos!, p.Id)?.With(p.Id)))
                .Where(p => p.Partner == null || !Hidden(p.Partner) && !Neutral(p.Partner) && Has(p.Partner)) // The row would name them, and their pages don't.
                .Select(p => new PartnerChoice(p.Player, Current!.Sections!.Duos!.Bonds.GetValueOrDefault(PairKey(player.Id, p.Player.Id))?[BondSeries] ?? 0,
                    p.Partner == null ? "" : DataPlayers.Get(p.Partner)?.Nick ?? "?")).ToList()) ?? new();
            return (mates, mates.Exists(m => m.Taken == "") ? "" : T("Nobody in this team is free."));
        }
    }

    internal static string OpenDeal => T("A deal or letter about one of them is open.");

    /// <summary>An open deal, or a letter, search or time about them or the partner they have.</summary>
    internal static bool IsBlocked(string id)
    {
        lock (Gate) return Tied(id) || PartnerOf(id) is { } partner && Tied(partner);
    }

    /// <summary>The same for one friendship.</summary>
    internal static bool IsBlocked(string id, string other)
    {
        lock (Gate) return Tied(id) || Tied(other);
    }

    /// <summary>Makes these two best friends from today. The best friend this player had before is removed.</summary>
    internal static bool ChoosePartner(DataPlayer player, DataPlayer other)
    {
        var done = false;
        var (id, chosen) = (player.Id, other.Id);
        Change(book => WithPart(book, DuoName, sections =>
        {
            var duos = sections.Duos!;
            if (!Cheats.Partners || id == chosen || !CanFeel(id) || !CanFeel(chosen) || !AreTogether(player, other) || AreRivals(id, chosen)
                || BestRow(duos, chosen) != null || IsBlocked(id) || IsBlocked(chosen)) return;
            if (BestRow(duos, id)?.With(id) is { } before) Separate(duos, id, before);
            Separate(duos, id, chosen); // They may be friends already.
            duos.Removed.Remove(PairKey(id, chosen));
            duos.Friends.Add(new() { A = id, B = chosen, Tie = Tie.Chosen, Since = Today });
            duos.Changed();
            done = true;
        }));
        if (done) PersonTab.Redraw();
        return done;
    }

    /// <summary>Ends one friendship, whatever its level.</summary>
    internal static bool RemoveFriend(string id, string other)
    {
        var done = false;
        Change(book => WithPart(book, DuoName, sections =>
        {
            if (!Cheats.Partners || IsBlocked(id, other) || FriendLevel(sections.Duos!, id, other) == Feeling.None) return;
            Separate(sections.Duos!, id, other);
            done = true;
        }));
        if (done) PersonTab.Redraw();
        return done;
    }

    // Their points stay, but only the cheat can make them friends again.
    private static void Separate(DuoSection duos, string id, string other)
    {
        var pair = PairKey(id, other);
        duos.Friends.RemoveAll(f => f.Key == pair);
        duos.Removed.Add(pair);
        duos.Changed();
    }
}
