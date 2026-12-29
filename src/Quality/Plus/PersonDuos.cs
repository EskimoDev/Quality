using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

/// <summary>What a friendship does: one of the two leaves, and the other wants to follow or to join.</summary>
internal static partial class PersonCharacter
{
    private const string DuoName = "Duos";

    /// <summary>Where the wish to follow is. No = turned down, and what follows from that is still to come.</summary>
    private enum Follow { Waiting, Letter, Talks, Booked, Time, No, Over }

    /// <summary>One who left and the friend who stays. It is kept for 12 months, for the cards of its letters.</summary>
    private sealed class Parting : Question
    {
        public string Id { get; set; } = "";
        public string Stays { get; set; } = "";
        public string Left { get; set; } = "";
        /// <summary>The club they left for.</summary>
        public string Club { get; set; } = "";
        /// <summary>The morning after. A step of morale lost then is found again by it, so it never moves.</summary>
        public int Day { get; set; }
        /// <summary>The Aim it is judged by. A later change can't rewrite it.</summary>
        public int Aim { get; set; }
        /// <summary>The contract of the one who stays. A new one is an answer too.</summary>
        public string Contract { get; set; } = "";
        public Follow State { get; set; }
        /// <summary>The last day of the present state.</summary>
        public int Until { get; set; }
        public int Price { get; set; }
        /// <summary>The latest reason of the club, and in the end the one that counted.</summary>
        public NoSale? Why { get; set; }
        /// <summary>Whether you said no yourself.</summary>
        public bool SaidNo { get; set; }
        public bool Sold { get; set; }
        /// <summary>Whether a step came back at the end.</summary>
        public bool Back { get; set; }
        /// <summary>The notice after a no.</summary>
        public string Notice { get; set; } = "";

        internal override void Open() => OpenDuo(this);

        internal bool Valid(int today) => !string.IsNullOrWhiteSpace(Id) && !string.IsNullOrWhiteSpace(Stays) && !string.IsNullOrWhiteSpace(Left) && Stays != Left
            && !string.IsNullOrWhiteSpace(Club) && Day > 0 && Day <= today && IsVoice(Aim) && Contract != null && Enum.IsDefined(State)
            && Until >= Day && Until <= today + AgreementDays && Price >= 0 && (Why is not { } why || Enum.IsDefined(why)) && Notice != null && Subject != null;
    }

    /// <summary>A friend at another club, while the two are apart.</summary>
    private sealed class Joining : Unread
    {
        public string Mine { get; set; } = "";
        public string Friend { get; set; } = "";
        /// <summary>The first day of that, or 0 while they aren't apart.</summary>
        public int Since { get; set; }
        /// <summary>They were apart already when this part began.</summary>
        public bool Before { get; set; }
        /// <summary>Not looked at again before this day.</summary>
        public int Next { get; set; }
        /// <summary>The day of the latest letter, and the last day it makes them easier to convince.</summary>
        public int Sent { get; set; }
        public long SentTicks { get; set; }
        public int Until { get; set; }

        internal bool Valid(int today) => !string.IsNullOrWhiteSpace(Mine) && !string.IsNullOrWhiteSpace(Friend) && Mine != Friend && Since >= 0 && Since <= today
            && Next >= 0 && Next <= today + Week && Sent >= 0 && Sent <= today && Until >= 0 && Until <= today + DoorDays;
    }

    private sealed partial class DuoSection : StepSection
    {
        /// <summary>Who was with you when the last day was counted, or null before the first.</summary>
        public List<string>? Here { get; set; }
        /// <summary>The sale through a release clause that is booked for each of them, by the id of the game's offer.</summary>
        public Dictionary<string, string> ClauseSales { get; set; } = new();
        /// <summary>Those the game has released for your roster buyout since then.</summary>
        public HashSet<string> Freed { get; set; } = new();
        public bool Started { get; set; }
        public List<Parting> Partings { get; set; } = new();
        public List<Joining> Joins { get; set; } = new();

        protected override bool Fits(int today) => base.Fits(today) && BondsFit(today) && FollowsFit(today) && BenchFits(today);

        internal override void Resume(Passed passed, int days)
        {
            ResumeBonds();
            ResumeFollows(passed, days);
            ResumeBench(passed, days);
        }

        private bool FollowsFit(int today) => ClauseSales != null && Freed != null
            && Partings != null && Partings.All(p => p?.Valid(today) == true) && UniqueIds(Partings.Select(p => p.Id))
            && Joins != null && Joins.All(j => j?.Valid(today) == true);

        private void ResumeFollows(Passed passed, int days)
        {
            // Nobody saw who left in between. Switched off and on within a day, the last evening still counts.
            if (passed == Passed.Gap || days > 0) (Here, Freed) = (WithYou(), new());
            if (passed == Passed.Pause)
            {
                foreach (var row in Partings.Where(p => p.State != Follow.Over)) row.Until += days;
                foreach (var row in Joins)
                {
                    if (row.Since > 0) row.Since += days;
                    if (row.Next > 0) row.Next += days;
                    if (row.Until >= Day) row.Until += days;
                }
                return;
            }
            foreach (var row in Partings) row.State = Follow.Over; // A sale that is booked is the game's now.
            foreach (var row in Joins) row.Until = 0;
            if (Club != GlobalValues.TeamId) Joins.Clear();
        }
    }

    private static void AttachDuos()
    {
        AttachDuoMail();
        AttachBench();
        AttachWilling();
        try
        {
            var harmony = new Harmony(Id + ".duos");
            var departure = AccessTools.Method(typeof(MemberContract), nameof(MemberContract.AddDeparture));
            if (!OtherMods.HasReplaced(departure, "Releases during a roster buyout"))
                harmony.Patch(departure, postfix: new HarmonyMethod(typeof(PersonCharacter), nameof(FreedForBuyout)));
            var show = AccessTools.Method(typeof(ContractFirePopup), nameof(ContractFirePopup.Init));
            if (!OtherMods.HasReplaced(show, "The line about a friend before a release"))
                harmony.Patch(show, postfix: new HarmonyMethod(typeof(PersonCharacter), nameof(Releasing)));
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not attach the friendship release hooks. {e}"); }
    }

    // Who is with you

    /// <summary>Under contract with your club, in the squad or the academy, and not on loan either way.</summary>
    internal static bool IsWith(DataPlayer? player) => player is { Retired: false, Contract: { IsContract: true } contract }
        && contract.TypeContract != TypeContract.LOAN && DataTeam.IsOwnedByUser(player.TeamId ?? "");

    private static List<string> WithYou() => GlobalValues.DataTeam.GetAllPlayersAndAcademy().Snapshot().Where(IsWith).Select(p => p.Id).Distinct().ToList();

    /// <summary>A release clause has sold this player. Whether they leave by it shows once they have gone.</summary>
    internal static void SoldByClause(string id, ContractOffer sale) => Change(book => WithPart(book, DuoName, sections => sections.Duos!.ClauseSales[id] = sale.Id));

    /// <summary>The game's public departure event is queued, so record the release while Confirm is still running.</summary>
    private static void FreedForBuyout(MemberContract __instance, string? teamOutputId, DepartureReason reason)
    {
        if (!_buying || reason != DepartureReason.ReleasedByClub) return;
        try
        {
            if (!string.IsNullOrEmpty(teamOutputId) && DataTeam.IsOwnedByUser(teamOutputId)
                && __instance.ResolveOwner()?.TryCast<DataPlayer>() is { } player)
                Change(book => WithPart(book, DuoName, sections => sections.Duos!.Freed.Add(player.Id)));
        }
        catch (Exception e) { Plugin.Logger.LogError(e); }
    }

    private static DataPlayer? BestOf(string id) => PartnerOf(id) is { Length: > 0 } friend ? DataPlayers.Get(friend) : null;

    private static string ContractOf(DataPlayer player) => $"{player.Contract.StartDate.Ticks} {player.Contract.CurrentOffer?.Id}";

    private static bool InFive(Sections sections, string id) => sections.Facts?.Series.Count(s => s.Five.Contains(id)) >= RegularStarts;

    /// <summary>A promise to keep this same friend has its own cost, and no other comes on top.</summary>
    private static bool IsPromised(string stays, string leaves) =>
        Find(stays)?.Open is { } matter && matter.Mate == leaves && (matter.State == Stage.Keep || matter.Cause == Cause.Mate);

    // One leaves

    private sealed record Goodbye(DataPlayer Left, DataPlayer Stays, Feeling Level, bool Step, bool Letter);

    /// <summary>Who has left friends behind since the last day was counted, and what that brings. Best friends come first, as nobody loses two steps a day.</summary>
    private static List<Goodbye> Goodbyes(Sections sections, DuoSection duos)
    {
        var list = new List<Goodbye>();
        if (Cheats.Loyal || duos.Here is not { } before) return list;
        var left = before.Select(id => DataPlayers.Get(id)).Where(p => p is { Retired: false } && !DataTeam.IsOwnedByUser(p.TeamId ?? "")
            && !(ContractEngine.IsOnLoan(p) && PlusContracts.ClubOf(p.Contract.LoanParentTeamId) == GlobalValues.TeamId)).ToList();
        foreach (var group in left.GroupBy(p => PlusContracts.ClubOf(p.TeamId)))
        {
            if (group.Key != "" && group.Count() >= PlusNumbers.MostStarters) continue; // The whole five was sold.
            foreach (var player in group)
            {
                var friends = BondsOf(player.Id).Where(b => b.Level > Feeling.None && before.Contains(b.Id) && IsWith(DataPlayers.Get(b.Id)) && !IsPromised(b.Id, player.Id)).ToList();
                if (friends.Count == 0) continue;
                var reason = player.Contract?.Departures.Snapshot().LastOrDefault(d => PlusContracts.ClubOf(d.TeamOutput) == GlobalValues.TeamId
                    && d.TransferDate.Ticks >= Date(Today - 1).Ticks)?.Departure ?? DepartureReason.None;
                if (reason == DepartureReason.Retired) continue;
                var released = reason == DepartureReason.ReleasedByClub || AskPart(RequestName, () => ReleasedByUs(player.Id, Today - 1));
                if (released && duos.Freed.Contains(player.Id)) continue;
                var ownWay = reason == DepartureReason.ContractExpired
                    || !released && duos.ClauseSales.TryGetValue(player.Id, out var sale)
                        && player.Contract?.CurrentOffer is { TypeContract: TypeContract.FULLTIME } signed && signed.Id == sale
                        && DataTeam.IsOwnedByUser(signed.TeamOutput ?? "") && PlusContracts.ClubOf(MemberContract.ResolveDestinationTeamId(signed)) == group.Key;
                foreach (var (id, level) in friends)
                {
                    var starts = Trait(id, PersonTrait.Aim) > 0 && InFive(sections, id);
                    list.Add(new(player, DataPlayers.Get(id), level, !ownWay, level == Feeling.Best && !released && group.Key != "" && !starts && !Refuses(id)));
                }
            }
        }
        return list.OrderByDescending(g => g.Level).ToList();
    }

    /// <summary>One step, held by how close the two are.</summary>
    private static Loss? LoseFriendStep(string id, Feeling level)
    {
        if (LoseStep(id) is not { } loss) return null;
        if (level == Feeling.Friend) loss.HeldUntil = Today + FriendHoldDays;
        return loss;
    }

    private static void SettleDuos(Sections sections)
    {
        SettleBonds(sections); // Who is friends with whom comes first.
        if (sections.Duos is not { } duos) return;
        var (goodbyes, first) = (Goodbyes(sections, duos), !duos.Started);
        // From here on nobody is judged twice, whatever fails below.
        (duos.Here, duos.Started, duos.Freed) = (WithYou(), true, new());
        foreach (var id in duos.ClauseSales.Keys.Where(id => DataPlayers.Get(id) is not { } player || !IsWith(player) || !DataOffers.ReturnIsUserInTransfers(player)).ToList())
            duos.ClauseSales.Remove(id);
        foreach (var (left, stays, level, step, letter) in goodbyes)
        {
            var loss = step ? LoseFriendStep(stays.Id, level) : null;
            // The same again if this morning is settled once more from an earlier file. The letter and the wage in the game are found by it.
            var key = $"{GlobalValues.TeamId}-{Today}-{stays.Id}-{left.Id}";
            if (letter && !duos.Partings.Exists(p => p.Id == key))
                duos.Partings.Add(new()
                {
                    Id = key, Stays = stays.Id, Left = left.Id, Club = PlusContracts.ClubOf(left.TeamId), Day = Today,
                    Aim = Trait(stays.Id, PersonTrait.Aim), Contract = ContractOf(stays), Until = Today + DuoDays
                });
            else if (loss != null) loss.Way = Way.Never;
        }
        foreach (var row in duos.Partings.Where(p => p.State != Follow.Over).ToList()) GoOn(row);
        duos.Partings.RemoveAll(p => p.State == Follow.Over && !Recent(p.Sent, Year)); // Also one that never wrote.
        SettleJoins(duos, first);
        SettleBench(duos);
    }

    // The wish to follow

    private static string TagOf(Parting row) => $"[QP:{row.Id}]";

    /// <summary>The move that is booked, while the player is still yours. A loan there is no sale.</summary>
    private static ContractOffer? SaleOf(Parting row) => !IsWith(DataPlayers.Get(row.Stays)) ? null : DataOffers.ContractTransfers.Snapshot().LastOrDefault(o => o._isActiveNegolations
        && o.UserId == row.Stays && o.TypeContract == TypeContract.FULLTIME && PlusContracts.ClubOf(MemberContract.ResolveDestinationTeamId(o)) == row.Club);

    private static bool HasMoved(Parting row) => PlusContracts.ClubOf(DataPlayers.Get(row.Left)?.TeamId) != row.Club;

    /// <summary>Our file can be one save behind the game's on the same day. What the game has booked already is the answer then, and no other is taken.</summary>
    private static void CatchUp(Parting row)
    {
        var isNew = row.State == Follow.Waiting;
        if (row.State is Follow.Waiting or Follow.Letter or Follow.Talks or Follow.Time && SaleOf(row) is { } sale) (row.State, row.Price) = (Follow.Booked, sale.TransferPrice);
        else if (row.State is Follow.Waiting or Follow.Letter && PaidFor(row) is { } day) GiveTime(row, day);
        if (isNew && row.State != Follow.Waiting) FindWish(row);
    }

    /// <summary>The day the wage for more time was booked, or null.</summary>
    private static int? PaidFor(Parting row) => DataFinances.Club?.Transactions.Snapshot()
        .FirstOrDefault(t => t.Description?.EndsWith(TagOf(row), StringComparison.Ordinal) == true) is { } paid ? DayNumber(paid.Date) : null;

    /// <summary>Once a day.</summary>
    private static void GoOn(Parting row)
    {
        var player = DataPlayers.Get(row.Stays);
        CatchUp(row);
        if (row.State == Follow.Booked)
        {
            row.Sold = player?.Contract is { IsContract: true, TypeContract: TypeContract.FULLTIME } && PlusContracts.ClubOf(player.TeamId) == row.Club;
            if (row.Sold)
            {
                End(row);
                if (!Cheats.Loyal) WriteEnd(row);
            }
            // With the cheat a deal that fell through waits like the rest. It is never booked again, and the step comes back once the cheat is off.
            else if (SaleOf(row) != null || Cheats.Loyal && IsWith(player)) return;
            else if (IsWith(player)) Remain(row, NoSale.Fell);
            else End(row);
            return;
        }
        if (Cheats.Loyal)
        {
            row.Until++;
            return;
        }
        if (!IsWith(player) || ContractOf(player!) != row.Contract)
        {
            End(row);
            return;
        }
        switch (row.State)
        {
            case Follow.Waiting:
                if (HasMoved(row) || Refuses(row.Stays) || Today > row.Until) End(row);
                // A letter about yesterday can come in the week after a notice, but not on the morning of another one. After that it waits its week too.
                else if (!Busy(row.Stays) && Today - Here(Current!).LastNotice >= (row.Day == Today ? 1 : Week))
                {
                    (row.State, row.Until) = (Follow.Letter, Today + DuoDays);
                    WriteWish(row);
                    Asked(Here(Current!));
                }
                break;
            case Follow.Letter:
                if (HasMoved(row)) Remain(row, NoSale.Left);
                else if (Today > row.Until)
                {
                    TurnDown(row, false);
                    goto case Follow.No;
                }
                break;
            case Follow.Talks:
                if (HasMoved(row)) Remain(row, NoSale.Left);
                else if (Today > row.Until) Remain(row, row.Why ?? NoSale.Now);
                else if (Date(Today).DayOfWeek == DayOfWeek.Monday) TrySale(player!, row);
                break;
            case Follow.Time:
                if (HasMoved(row)) Remain(row, NoSale.Left);
                else if (Today >= row.Until)
                {
                    StartTalks(player!, row);
                    WriteOpen(row);
                    TrySale(player!, row);
                }
                break;
            case Follow.No:
                if (row.Aim > 0) End(row);
                else if (row.Aim < 0)
                {
                    if (Notify(player!) is { } notice) row.Notice = notice.Id;
                    if (row.Notice != "" || Today > row.Until) End(row);
                }
                else if (row.Day != Today) // At most one step a day.
                {
                    End(row);
                    if (LoseStep(row.Stays) is { } more) more.Way = Way.Never;
                }
                break;
        }
    }

    /// <summary>Whatever step is still lost doesn't come back from here.</summary>
    private static void End(Parting row)
    {
        row.State = Follow.Over;
        if (StepOn(row.Stays, row.Day) is { Returned: false } loss) loss.Way = Way.Never;
        if (Current?.Sections?.Duos is { } duos && duos.Of(row.Stays).FirstOrDefault(f => f.Is(row.Left)) is { Tie: Tie.Grown } friend)
            FadeExpired(duos, friend);
    }

    private static bool GiveBack(Parting row)
    {
        if (StepOn(row.Stays, row.Day) is not { Returned: false } loss) return false;
        GiveStep(loss);
        return loss.ReturnedOn == Today;
    }

    /// <summary>No sale. The player stays, and a letter says why.</summary>
    private static void Remain(Parting row, NoSale why)
    {
        (row.Back, row.Why) = (GiveBack(row), why);
        End(row);
        WriteEnd(row);
    }

    private static void TurnDown(Parting row, bool saidNo) => (row.State, row.Until, row.SaidNo) = (Follow.No, Today + DuoDays, saidNo);

    /// <param name="paid">The day of the wage. The 26 weeks count from it.</param>
    private static void GiveTime(Parting row, int paid)
    {
        (row.State, row.Until) = (Follow.Time, Math.Clamp(paid, row.Day, Today) + AgreementDays);
        GiveBack(row);
    }

    private static void StartTalks(DataPlayer player, Parting row) =>
        (row.State, row.Until, row.Price, row.Why) = (Follow.Talks, Today + SearchDays, player.TransferCost, null);

    private static void TrySale(DataPlayer player, Parting row)
    {
        // Begun. If an error stops it here, the next look asks the game whether the sale is booked and never books another.
        row.State = Follow.Booked;
        row.Why = DataTeams.Get(row.Club) is { } buyer && Named(row.Stays) == null && PlusClauses.BidFor(player) == null ? PlusSale.Sell(player, buyer, row.Price) : NoSale.Now;
        if (row.Why != null) row.State = Follow.Talks;
    }

    /// <summary>Whether only the friend's club may buy this player now. A bid from before goes on.</summary>
    internal static bool IsPromisedElsewhere(string id)
    {
        lock (Gate) return !Cheats.Loyal && AskPart(DuoName, () => Current!.Sections!.Duos!.Partings.Exists(p => p.Stays == id && p.State == Follow.Talks));
    }

    private enum FollowAnswer { Talk, Time, No }

    private static bool CanTalk(DataPlayer player) => player.TransferCost > 0 && !DataOffers.HasActiveNegotiations(player) && !DataOffers.ReturnIsUserInTransfers(player)
        && PlusClauses.BidFor(player) == null && Named(player.Id) == null;

    private static bool IsOpen(Parting row) => row.State == Follow.Letter && Today <= row.Until && !Cheats.Loyal
        && IsWith(DataPlayers.Get(row.Stays)) && ContractOf(DataPlayers.Get(row.Stays)) == row.Contract;

    /// <param name="price">The price and the wage on the card. If one has changed since, only the card does.</param>
    private static void AnswerWish(string id, FollowAnswer answer, int price, int wage)
    {
        if (CalendarController.Instance is { IsDayInProgress: true }) return;
        Change(book => WithPart(book, DuoName, sections =>
        {
            if (sections.Duos!.Partings.Find(p => p.Id == id) is not { } row || DataPlayers.Get(row.Stays) is not { } player) return;
            if (row.State == Follow.Letter) CatchUp(row);
            if (!IsOpen(row)) return;
            switch (answer)
            {
                case FollowAnswer.Talk or FollowAnswer.Time when HasMoved(row): // Nobody to follow any more, so nothing is paid.
                    Remain(row, NoSale.Left);
                    break;
                case FollowAnswer.Talk when CanTalk(player) && player.TransferCost == price:
                    StartTalks(player, row);
                    TrySale(player, row);
                    break;
                case FollowAnswer.Time when player.Salary == wage:
                    if (DataFinances.Club.OperationalBudget < wage) return;
                    PlusTerms.Book(wage, T($"More time agreed with {player.Nick}"), TagOf(row));
                    if (PlusContracts.IsBooked(TagOf(row))) GiveTime(row, Today);
                    break;
                case FollowAnswer.No:
                    TurnDown(row, true);
                    break;
            }
        }));
        EmailCards.Refresh();
        GameParts.Refresh();
    }

    // The wish to join

    private static void SettleJoins(DuoSection duos, bool first)
    {
        var apart = new HashSet<Joining>();
        foreach (var id in duos.Here!)
        {
            if (BestOf(id) is not { Retired: false, Contract: { IsContract: true } } friend || string.IsNullOrEmpty(friend.TeamId) || DataTeam.IsOwnedByUser(friend.TeamId)) continue;
            var row = duos.Joins.Find(j => j.Mine == id && j.Friend == friend.Id);
            if (row == null) duos.Joins.Add(row = new() { Mine = id, Friend = friend.Id });
            if (row.Since == 0) (row.Since, row.Before) = (Today, first);
            apart.Add(row);
        }
        foreach (var row in duos.Joins.Where(j => !apart.Contains(j))) row.Since = 0;
        // A letter that is out keeps its terms, also if the two couldn't become friends any more. It ends with a move.
        foreach (var row in duos.Joins.Where(j => j.Until != 0 && !CanKeepDoor(j))) row.Until = 0;
        duos.Joins.RemoveAll(j => j.Since == 0 && Today > j.Until && !Recent(j.Sent, Year));
        if (Cheats.Loyal) return;
        foreach (var row in duos.Joins.Where(j => j.Since > 0).OrderBy(j => j.Since))
        {
            var wait = Trait(row.Friend, PersonTrait.Aim) < 0 && !row.Before ? BuilderJoinDays : JoinDays;
            if (Today < row.Since + wait || Today < row.Next || HasWritten(duos, row)) continue;
            if (!MayAsk(Here(Current!))) return;
            var friend = DataPlayers.Get(row.Friend);
            if (!MayJoin(friend))
            {
                row.Next = Today + Week;
                continue;
            }
            (row.Sent, row.Until) = (Today, Today + DoorDays);
            WriteJoin(row);
            Asked(Here(Current!));
        }
    }

    /// <summary>Whether one of these two has written about the other in the last 12 months, whoever it was.</summary>
    private static bool HasWritten(DuoSection duos, Joining row)
    {
        var pair = PairKey(row.Mine, row.Friend);
        return duos.Joins.Exists(j => Recent(j.Sent, Year) && PairKey(j.Mine, j.Friend) == pair) || duos.Partings.Exists(p => Recent(p.Sent, Year) && PairKey(p.Stays, p.Left) == pair);
    }

    private static bool MayJoin(DataPlayer player) => !player.WillRetire && !Refuses(player.Id) && !ContractEngine.IsOnLoan(player) && !Busy(player.Id)
        && MarketBook.MayManagerBuy(player) == MarketVerdict.Allowed
        && (Trait(player.Id, PersonTrait.Aim) <= 0 || PlusCharacter.PlaceAt(player, GlobalValues.DataTeam) == PlusPlace.Starter);

    /// <summary>Whether a letter about a friend at your club makes this player easier to convince today.</summary>
    private static bool HasDoor(string id) => AskPart(DuoName, () => Current!.Sections!.Duos!.Joins.Exists(j => j.Friend == id && Today <= j.Until && CanKeepDoor(j)));

    /// <summary>What a letter or a friend at your club takes off the bar of a star. With a rival there it is nothing.</summary>
    internal static double JoinCut(DataPlayer player)
    {
        lock (Gate)
        {
            var level = Strongest(player)?.Level ?? Feeling.None;
            return level < Feeling.None ? 0d : HasDoor(player.Id) ? DoorLess : level switch { Feeling.Best => BestDoor, Feeling.Friend => FriendDoor, _ => 0d };
        }
    }

    private static bool CanKeepDoor(Joining row) => IsWith(DataPlayers.Get(row.Mine))
        && DataPlayers.Get(row.Friend) is { Retired: false } friend && !DataTeam.IsOwnedByUser(friend.TeamId ?? "");

    // What the other parts ask

    private static bool DuoLetterDue() => !Cheats.Loyal && Current?.Sections is { Duos: { } duos } sections
        && (duos.Day != Today && Goodbyes(sections, duos).Exists(g => g.Letter && !Busy(g.Stays.Id))
            || duos.Partings.Exists(p => p.State == Follow.Waiting && !Busy(p.Stays)));

    private static bool DuoBusy(string id) =>
        Current?.Sections?.Duos?.Partings.Exists(p => p.Stays == id && p.State is Follow.Letter or Follow.Talks or Follow.Booked) == true;

    /// <summary>Whether something open keeps this player's friendship from being changed.</summary>
    private static bool Tied(string id) => DataPlayers.Get(id) is { } player && (DataOffers.HasActiveNegotiations(player) || DataOffers.ReturnIsUserInTransfers(player))
        || HasMatter((one, other) => one == id || other == id);

    /// <summary>Whether a wish to follow or to join is open between two such players.</summary>
    private static bool HasMatter(Func<string, string, bool> between) => AskPart(DuoName, () => Current!.Sections!.Duos is { } duos
        && (duos.Partings.Exists(p => p.State != Follow.Over && between(p.Stays, p.Left))
            || duos.Joins.Exists(j => Today <= j.Until && between(j.Mine, j.Friend) && CanKeepDoor(j))));

    private static (string Event, string Happened)? DuoNotice(Matter matter)
    {
        if (Current?.Sections?.Duos?.Partings.Find(p => p.Notice == matter.Id) is not { } row || !IsShown(row)) return null;
        var text = T($"You said no to {DataPlayers.Get(row.Stays).Nick} following {DataPlayers.Get(row.Left).Nick}.");
        return (text, text);
    }

    // Before a sale, a release or a bid

    /// <summary>What the friends of somebody you let go would do, or null if there is nothing to say. Hidden ones are left out.</summary>
    internal static string? DuoWarning(string leaves, bool released)
    {
        lock (Gate)
            return AskPart(DuoName, () =>
            {
                if (Cheats.Loyal || DataPlayers.Get(leaves) is not { } player || !IsWith(player) || !Visible(leaves)) return null;
                var stay = BondsOf(leaves).Where(b => b.Level > Feeling.None && Visible(b.Id) && IsWith(DataPlayers.Get(b.Id)) && !IsPromised(b.Id, leaves)).ToList();
                var lines = stay.Where(b => b.Level == Feeling.Best).Select(b => BestLine(DataPlayers.Get(b.Id), player)).ToList();
                var names = string.Join(", ", stay.Where(b => b.Level == Feeling.Friend).Select(b => Nick(b.Id)));
                if (names != "") lines.Add(T($"Friends who stay: {names}. Each can lose one step of morale."));
                return lines.Count == 0 ? null : string.Join("\n", lines);
            });

        string BestLine(DataPlayer friend, DataPlayer player)
        {
            // Nobody follows a player who has no club yet.
            if (released || !TraitShown(friend.Id, PersonTrait.Aim)) return T($"{friend.Nick} stays without {player.Nick}: down one step.");
            var aim = Trait(friend.Id, PersonTrait.Aim);
            return aim < 0 ? T($"{friend.Nick} stays without {player.Nick}: down one step, and will want to follow.")
                : aim > 0 && InFive(Current!.Sections!, friend.Id) ? T($"{friend.Nick} stays without {player.Nick}: down one step, and stays for the starting place.")
                : T($"{friend.Nick} stays without {player.Nick}: down one step, and may want to follow.");
        }
    }

    private static void Releasing(ContractFirePopup __instance, DataUser __0)
    {
        try
        {
            if (Active && __0?.TryCast<DataPlayer>() is { } player && DuoWarning(player.Id, true) is { } line) __instance._description.text += "\n\n" + line;
        }
        catch (Exception e) { Plugin.Logger.LogError(e); }
    }

    /// <summary>For a bid: who at your club counts for this player, and the best friend they would leave at their own.</summary>
    internal static List<string> DuoBid(DataPlayer player, bool loan)
    {
        lock (Gate)
        {
            var lines = new List<string>();
            if (!Visible(player.Id)) return lines;
            if (Strongest(player) is var (level, mate) && Visible(mate.Id) && (!loan || level < Feeling.None)) lines.Add(BidLine(level, mate, loan));
            if (!loan && BestOf(player.Id) is { } friend && Visible(friend.Id) && !string.IsNullOrEmpty(player.TeamId) && PlusContracts.ClubOf(friend.TeamId) == PlusContracts.ClubOf(player.TeamId))
                lines.Add(TraitShown(player.Id, PersonTrait.Aim) && Trait(player.Id, PersonTrait.Aim) < 0
                    ? T($"Comes alone, and would like {friend.Nick} to follow.") : T($"Friends with {friend.Nick}. Comes alone."));
            return lines;
        }
    }

    private static string BidLine(Feeling level, DataPlayer mate, bool loan) => level switch
    {
        Feeling.Best => T($"Best friend of {mate.Nick}: asks {BestLess:P0} less."),
        Feeling.Friend => T($"Friend of {mate.Nick}: asks {FriendLess:P0} less."),
        Feeling.Rival => loan ? T($"Rival of {mate.Nick}. Defeats together cost morale.")
            : T($"Rival of {mate.Nick}: asks {RivalMore:P0} more, and defeats together cost morale."),
        _ => loan ? T($"Nemesis of {mate.Nick}. Defeats together cost morale.") : T($"Nemesis of {mate.Nick}: won't sign while {mate.Nick} is with you.")
    };
}
