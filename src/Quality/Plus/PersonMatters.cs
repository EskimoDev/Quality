using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;

namespace Quality;

internal static partial class PersonCharacter
{
    private enum Cause { Promise, Bench, Rank, Bid, Request, Role, Mate }
    private enum Stage { Waiting, Notice, Remedy, Final, Price, Keep, Start }

    private sealed class Matter
    {
        public string Id { get; set; } = "";
        public Cause Cause { get; set; }
        public Stage State { get; set; }
        public int Began { get; set; }
        public int Until { get; set; }
        public int Row { get; set; }
        public int Played { get; set; }
        public int Maps { get; set; }
        public int Required { get; set; }
        public int NextPlayed { get; set; }
        public int NextMaps { get; set; }
        public int Missed { get; set; }
        public int Monthly { get; set; }
        public int Reduced { get; set; }
        public int Wage { get; set; }
        public int Clause { get; set; }
        public int Price { get; set; }
        public string Mate { get; set; } = "";
        public bool ThroughClause { get; set; }
        public PlusPlace Place { get; set; }
        public TransferRequestReason Reason { get; set; }
        public string Answer { get; set; } = "";
        public string Accepted { get; set; } = "";
        public string Loan { get; set; } = "";
        public string Renewal { get; set; } = "";
        public string Subject { get; set; } = "";
        /// <summary>The day a start was promised to settle it, or 0.</summary>
        public int Started { get; set; }
        /// <summary>With nothing final, the eight weeks are over and the longer time runs.</summary>
        public bool Longer { get; set; }
        public int Sent { get; set; }
        public long SentTicks { get; set; }
        public bool Stop { get; set; }
        public bool Paid { get; set; }
        public bool Rewarded { get; set; }

        internal bool Valid => !string.IsNullOrEmpty(Id) && Enum.IsDefined(Cause) && Enum.IsDefined(State)
            && Enum.IsDefined(Place) && Row is >= 0 and <= 3 && Began > 0 && Until >= Began
            && Played >= 0 && Maps >= Played && Required >= 0 && Wage >= 0 && Clause >= 0 && Price >= 0
            && NextPlayed >= 0 && NextMaps >= NextPlayed && Enum.IsDefined(Reason) && Until <= DateTime.MaxValue.Ticks / TimeSpan.TicksPerDay
            && (State != Stage.Price || Price > 0) && (State != Stage.Keep || !string.IsNullOrEmpty(Mate))
            && (State != Stage.Final || Row == 3) && (State != Stage.Remedy || Row is 1 or 2)
            && (Row == 0 || Missed > 0 && Missed >= Began);
    }

    private sealed class Member
    {
        public Matter? Open { get; set; }
        /// <summary>One that waits until the open one is over.</summary>
        public Matter? Later { get; set; }
        public List<int> Wishes { get; set; } = new();
        public int LastBid { get; set; }
        public int LastMate { get; set; }
        public int KeptSince { get; set; }
        public bool Mark { get; set; }
        public PlusPlace KeptPlace { get; set; }
        public bool EnoughMaps { get; set; }
        public bool Away { get; set; }
        /// <summary>The wage agreed for the time after a loan, or 0.</summary>
        public int Monthly { get; set; }
        public long WishEnd { get; set; }
        public TransferRequestReason WishReason { get; set; }
        /// <summary>The last day of the time as IGL for someone who only covers. It stays after that, for the day they can be asked again.</summary>
        public int CoverUntil { get; set; }
        public bool Reminded { get; set; }
        /// <summary>The young player this one gave up a promised start for, or empty.</summary>
        public string StepsBack { get; set; } = "";
        /// <summary>What was promised before that. Only counts while StepsBack is set.</summary>
        public PlusContracts.Promise? GivenUp { get; set; }
    }

    /// <summary>The one player who leads the academy team, from the offer until they leave it.</summary>
    private sealed class Leader
    {
        public string Id { get; set; } = "";
        public string Offer { get; set; } = "";
        /// <summary>The contract has begun, but the move can still be waiting for a free place.</summary>
        public bool Due { get; set; }
        /// <summary>That day, or 0.</summary>
        public int Since { get; set; }
        /// <summary>The wage and the promised place from before. They come back if the agreement ends in the main team.</summary>
        public int Wage { get; set; }
        public PlusContracts.Promise Promise { get; set; } = new();
        public bool Moved { get; set; }
        public string Talent { get; set; } = "";
        /// <summary>The first day the talent had too few maps for a notice, or 0.</summary>
        public int BenchSince { get; set; }
    }

    /// <summary>Who got the IGL role since the last day was counted. Only the last one of a day counts.</summary>
    private sealed class NewIgl
    {
        public string Id { get; set; } = "";
        /// <summary>The day they got it, or 0 if nobody saw it.</summary>
        public int Day { get; set; }
        /// <summary>The game picked them for an empty role.</summary>
        public bool Filled { get; set; }
        /// <summary>The manager took the role from the IGL of the last day, whoever got it after that.</summary>
        public bool Taken { get; set; }
        /// <summary>A roster buyout took the settled IGL out of the five, not the manager.</summary>
        public bool Bought { get; set; }
        /// <summary>Their Voice from the agreement this keeps, or null. Setting them to neutral since then changes nothing about it.</summary>
        public int? Voice { get; set; }
    }

    private sealed class Club
    {
        /// <summary>The IGL when the last day was counted, whether they only cover, and who had the role before the cover.</summary>
        public string Igl { get; set; } = "";
        public bool Covering { get; set; }
        public string Before { get; set; } = "";
        public NewIgl? Next { get; set; }
        public Leader? Lead { get; set; }
        public Dictionary<string, Member> Members { get; set; } = new();
        public Dictionary<string, string> Receipts { get; set; } = new();
        public Dictionary<int, int> Ranks { get; set; } = new();
        public List<PlusContracts.CountedMatch> Matches { get; set; } = new();
        public int LastNotice { get; set; }
        public int LastRequest { get; set; }
        public int LastFall { get; set; }

        internal bool Valid() => Members != null && Receipts != null && Ranks != null && Matches != null && Igl != null && Before != null
            && Next is null or { Id: not null, Day: >= 0, Voice: null or >= -1 and <= 1 } && (Lead == null || !string.IsNullOrEmpty(Lead.Id) && !string.IsNullOrEmpty(Lead.Offer) && Lead.Talent != null
                && Lead is { BenchSince: >= 0, Since: >= 0, Wage: >= 0, Promise: { Valid: true } })
            && Members.Values.All(p => p is { CoverUntil: >= 0, StepsBack: not null, GivenUp: not { Valid: false } })
            && Members.All(p => !string.IsNullOrEmpty(p.Key) && p.Value?.Wishes != null && p.Value.Open is not { Valid: false } && p.Value.Later is not { Valid: false }
                && (p.Value.WishEnd == 0 || p.Value.Open is { Row: > 0 } && p.Value.WishReason != TransferRequestReason.None))
            && Matches.All(m => m != null && m.Maps > 0 && m.Played != null && m.Played.Values.All(n => n >= 0 && n <= m.Maps));

        internal Member For(string id)
        {
            if (!Members.TryGetValue(id, out var member)) Members.Add(id, member = new());
            return member;
        }
    }

    private static Club Here(Book book)
    {
        var id = GlobalValues.TeamId;
        if (!book.Clubs.TryGetValue(id, out var club)) book.Clubs.Add(id, club = new());
        return club;
    }

    private static void Reconcile(Book book)
    {
        var gap = Today - book.CountedTo;
        var paused = book.Paused || gap > PlusNumbers.LongestGap;
        if (paused || book.CountFrom == 0) book.CountFrom = Today;
        foreach (var (team, club) in book.Clubs)
        {
            // Keep ids even while paused. A late match callback after loading must not count a map twice.
            if (paused) foreach (var match in club.Matches) match.Played.Clear();
            foreach (var (id, member) in club.Members.ToArray())
            {
                var player = DataPlayers.Get(id);
                var away = player?.Contract is { TypeContract: TypeContract.LOAN } loan
                    && PlusContracts.ClubOf(loan.LoanParentTeamId) == team;
                if (!book.People.ContainsKey(id) || player == null || player.Retired
                    || !away && PlusContracts.ClubOf(player.TeamId) != team)
                {
                    if (player != null) ClearWish(member, player);
                    club.Members.Remove(id);
                    continue;
                }
                // Whoever let the named team-mate go in a pause broke no word.
                if (paused && member.Open is { State: Stage.Keep } keep && PlusContracts.ClubOf(DataPlayers.Get(keep.Mate)?.TeamId) != team) member.Open = null;
                if (paused || away || member.Away || team != GlobalValues.TeamId)
                {
                    if (member.Open is { } matter) Delay(matter, gap);
                    if (member.KeptSince > 0) member.KeptSince += gap;
                    if (member.CoverUntil > 0) member.CoverUntil += gap;
                }
                member.Away = away;
            }
            if (paused && club.Lead is { Since: > 0 } lead) lead.Since += gap; // Nobody could be moved in a pause.
            if (paused || team != GlobalValues.TeamId) ForgetIgl(club, team, gap);
        }
        (book.CountedTo, book.Paused, book.Unseen) = (Today, false, false);
    }

    private static void CountDay(Book book)
    {
        var elapsed = book.Paused ? 0 : Today - book.CountedTo;
        Resume(book);
        Reconcile(book);
        if (elapsed > PlusNumbers.LongestGap) elapsed = 0;
        // A day without promised places neither counts nor starts the 26 weeks again.
        if (PlacesRest)
            foreach (var member in Here(book).Members.Values)
                if (member is { Away: false, KeptSince: > 0 }) member.KeptSince += elapsed;
        SettleChanges(book, () =>
        {
            SettleIgl(Here(book));
            Notices(book, elapsed);
            CheckRoles(book);
        });
    }
}
