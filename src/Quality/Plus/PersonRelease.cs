using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

/// <summary>
/// Somebody who likes short contracts asks to go early after a request that ended badly. The game releases them, books the pay-off and gives the reasons.
/// Quality only halves the sum while its own call runs, and never books anything itself.
/// </summary>
internal static partial class PersonCharacter
{
    private enum Going { Waiting, Asking, Released, Stays, Over }

    private sealed class Exit : Question
    {
        public string Id { get; set; } = "";
        public string Person { get; set; } = "";
        /// <summary>The request that ended badly. The letter comes a week after its notice.</summary>
        public string Plea { get; set; } = "";
        public int Day { get; set; }
        /// <summary>The last day to write the letter, and then to answer it.</summary>
        public int Until { get; set; }
        /// <summary>The end of the contract it is about.</summary>
        public long Ends { get; set; }
        public Going State { get; set; }
        /// <summary>What was paid, and on which day they left.</summary>
        public int Sum { get; set; }
        public int Left { get; set; }

        internal override void Open() => OpenRelease(this);

        internal bool Waits => State is Going.Waiting or Going.Asking;

        internal bool Valid(int today) => !string.IsNullOrWhiteSpace(Id) && !string.IsNullOrWhiteSpace(Person) && Plea != null && Subject != null && Enum.IsDefined(State)
            && Day > 0 && Day <= today && Until >= Day && Until <= LastDay && Ends > 0 && Ends <= DateTime.MaxValue.Ticks && Sent >= 0 && Sent <= today && SentTicks >= 0
            && Sum >= 0 && Left >= 0 && Left <= today;
    }

    /// <summary>No contract with you after a release at half the price. Written down before the game releases them, so it also says that one was begun.</summary>
    private sealed class Ban : Unread
    {
        public string Person { get; set; } = "";
        public int Day { get; set; }
        public int End { get; set; }
        public int Sum { get; set; }
        public bool Done { get; set; }

        internal bool Valid(int today) => !string.IsNullOrWhiteSpace(Person) && Day > 0 && Day <= today && End >= Day && End <= LastDay && Sum >= 0;
    }

    // Half the price

    private static bool _halves; // The hook is there.
    [ThreadStatic] private static IntPtr _releasing; // The contract our own call is ending.

    private static void AttachRelease()
    {
        try
        {
            var sum = AccessTools.Method(typeof(MemberContract), nameof(MemberContract.ReturnPenaltyAmountSum));
            if (OtherMods.HasReplaced(sum, "Releasing a player at half the price")) return;
            new Harmony(Id + ".release").Patch(sum, postfix: new HarmonyMethod(typeof(PersonCharacter), nameof(Halve)));
            _halves = true;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not halve the price of a release. The letter opens the game's own window instead. {e}"); }
    }

    private static void Halve(MemberContract __instance, ref int __result)
    {
        if (_releasing != IntPtr.Zero && __instance.Pointer == _releasing) __result = HalfOf(__result);
    }

    private static int HalfOf(int sum) => sum / 2;

    private static T AtHalf<T>(DataPlayer player, Func<T> run)
    {
        _releasing = player.Contract.Pointer;
        try { return run(); }
        finally { _releasing = IntPtr.Zero; }
    }

    /// <summary>The game's price, and half of it, or null if the hook doesn't work. Nothing is changed.</summary>
    private static (int Full, int? Half) PriceOf(DataPlayer player)
    {
        var full = player.Contract.ReturnPenaltyAmountSum();
        return (full, _halves && AtHalf(player, player.Contract.ReturnPenaltyAmountSum) == HalfOf(full) ? HalfOf(full) : null);
    }

    // Who, and when

    private static int RefusalEnd(int day) => (int)(Date(day).AddMonths(RefusalMonths).Ticks / TimeSpan.TicksPerDay);

    private static bool MayGo(DataPlayer player, string speaker)
    {
        if (player.Id == speaker || !Own(player) || player.Contract is not { TypeContract: TypeContract.FULLTIME } contract || ContractEngine.IsOnLoan(player)
            || Trait(player.Id, PersonTrait.Roots) >= 0 || Neutral(player.Id)) return false;
        var end = LoanWatch.DateOf(contract.EndDate);
        return end > Date(Today) && end <= Date(Today).AddMonths(ReleaseMonths) && !Busy(player.Id);
    }

    private static void ChooseRelease(RequestSection part, Plea plea)
    {
        if (Recent(part.LastRelease, Year) || part.Exits.Exists(e => e.Waits)) return;
        var player = GlobalValues.DataTeam.GetAllPlayers().Snapshot().Where(p => MayGo(p, plea.Speaker))
            .OrderByDescending(p => p.Rating).ThenBy(p => p.Id, StringComparer.Ordinal).FirstOrDefault();
        if (player == null) return;
        part.Exits.Add(new()
        {
            Id = $"{Today}-{player.Id}", Person = player.Id, Plea = plea.Id, Day = Today, Until = Today + NoticeWait + Week + ReleaseDays, Ends = player.Contract.EndDate.Ticks
        });
    }

    private static void SettleRelease(RequestSection part)
    {
        part.Refusals.RemoveAll(r => Today > r.End);
        part.Exits.RemoveAll(e => !e.Waits && !Recent(e.Day, Year));
        if (part.Exits.Find(e => e.Waits) is not { } exit) return;
        var player = DataPlayers.Get(exit.Person);
        // They left, were lent out or signed something new. A release on the squad page is one of these.
        if (player == null || !Own(player) || player.Contract.EndDate.Ticks != exit.Ends) exit.State = Going.Over;
        else if (exit.State == Going.Asking)
        {
            if (Today > exit.Until) KeepContract(exit);
        }
        else
        {
            var plea = part.Pleas.Find(p => p.Id == exit.Plea);
            if (plea?.Course == Course.Owed || Today < (plea?.NoticeDay > 0 ? plea.NoticeDay : exit.Day) + Week) return;
            var club = Here(Current!);
            if (Today > exit.Until || !MayGo(player, plea?.Speaker ?? "")) exit.State = Going.Over;
            else if (MayAsk(club))
            {
                (exit.State, exit.Until, part.LastRelease) = (Going.Asking, Today + ReleaseDays, Today);
                Asked(club);
                SendRelease(exit);
            }
        }
    }

    private static void KeepContract(Exit exit)
    {
        exit.State = Going.Stays;
        if (LoseStep(exit.Person) is { } loss) loss.Way = Way.Never; // Only the game's own recovery brings it back.
        GameParts.Refresh();
    }

    // The answers

    private static Exit? OpenExit(string id) => Current?.Sections?.Requests?.Exits.Find(e => e.Id == id && e.State == Going.Asking);

    /// <summary>Why the game or the club can't release them now, or null.</summary>
    private static string? WhyNotRelease(DataPlayer player, int price) =>
        GlobalValues.WatchingMatch || GlobalValues.SuspendedUserMatch != null ? T("Not during a match.")
        : MarketBook.MayRelease(player) != MarketVerdict.Allowed ? T("A deal for this player is open.")
        : DataFinances.Club.OperationalBudget < price ? T("The operating budget can't pay this.") : null;

    private static bool CanRelease(Exit exit, DataPlayer player, int price) => !Cheats.Loyal && Today <= exit.Until && Own(player)
        && player.Contract.EndDate.Ticks == exit.Ends && WhyNotRelease(player, price) == null;

    private static void StandBy(string id)
    {
        if (CalendarController.Instance is { IsDayInProgress: true }) return;
        Change(book => WithPart(book, RequestName, _ =>
        {
            if (!Cheats.Loyal && OpenExit(id) is { } exit && IsOwn(exit.Person)) KeepContract(exit);
        }));
        EmailCards.Refresh();
    }

    private static void AskRelease(string id)
    {
        if (CalendarController.Instance is { IsDayInProgress: true }) return;
        DataPlayer player;
        (int Full, int? Half) price;
        lock (Gate)
        {
            if (OpenExit(id) is not { } exit || DataPlayers.Get(exit.Person) is not { } person) return;
            (player, price) = (person, PriceOf(person));
            if (!CanRelease(exit, player, price.Half ?? price.Full))
            {
                EmailCards.Refresh();
                return;
            }
        }
        if (price.Half is not { } half)
        {
            PopupCreator.Instance.ShowFirePopup(player);
            return;
        }
        var text = T($"{player.Nick} leaves today and can't sign with you until {Date(RefusalEnd(Today)):d MMMM yyyy}.");
        if (player.Age >= RetiringAge) text += "\n" + T($"{player.Nick} may retire.");
        if (DuoWarning(player.Id, true) is { } friend) text += "\n\n" + friend;
        IglWindow.Ask(T($"Release {player.Nick} for ${half:N0}?"), text, () => AskRelease(id),
            (T("Cancel"), ButtonColor.Red, 188f, true, null),
            // The game's own warning comes next, if the team would lose ranking points.
            (T("Release"), ButtonColor.Green, 188f, true, () => CoreBreakWarning.Guard(player, CoreBreakDoor.Release, (Action)(() => Release(id, half)))));
    }

    /// <param name="half">What the question said. At another price by now nothing happens.</param>
    private static void Release(string id, int half)
    {
        if (CalendarController.Instance is { IsDayInProgress: true }) return;
        Change(book => WithPart(book, RequestName, sections =>
        {
            var part = sections.Requests!;
            if (OpenExit(id) is not { } exit || DataPlayers.Get(exit.Person) is not { } player || PriceOf(player).Half != half || !CanRelease(exit, player, half)) return;
            part.Refusals.RemoveAll(r => r.Person == player.Id);
            var refusal = new Ban { Person = player.Id, Day = Today, End = RefusalEnd(Today), Sum = half };
            part.Refusals.Add(refusal); // Begun.

            long before = DataFinances.Club.TotalBudget;
            Exception? error = null;
            try
            {
                AtHalf(player, () =>
                {
                    ContractEngine.Instance.FirePlayer(player);
                    return true;
                });
            }
            catch (Exception e) { error = e; }

            // Whatever went wrong, it is never tried again: the money may have gone already.
            var left = !DataTeam.IsOwnedByUser(player.TeamId ?? "");
            var paid = before - DataFinances.Club.TotalBudget;
            if (left) (refusal.Done, exit.State, exit.Sum, exit.Left) = (true, Going.Released, half, Today);
            else
            {
                exit.State = Going.Over;
                part.Refusals.Remove(refusal);
            }
            if (!left || paid != half || error != null)
                Plugin.Logger.LogError($"A release for {half} didn't go as planned. Left: {left}, paid: {paid}. Nothing more is tried. {error}");
        }));
        GamePages.Refresh();
        GameParts.Refresh();
        EmailCards.Refresh();
    }

    /// <summary>
    /// A release that was only begun when the game stopped. Gone from the club means it happened. Still there means it didn't, and the letter stays open,
    /// unless the money has been booked.
    /// </summary>
    private static void CheckReleases(Sections sections)
    {
        if (sections.Requests is not { } part) return;
        try
        {
            foreach (var refusal in part.Refusals.Where(r => !r.Done).ToList())
            {
                var exit = part.Exits.Find(e => e.Person == refusal.Person && e.State == Going.Asking);
                if (DataPlayers.Get(refusal.Person) is not { } player || !DataTeam.IsOwnedByUser(player.TeamId ?? ""))
                {
                    refusal.Done = true;
                    if (exit != null) (exit.State, exit.Sum, exit.Left) = (Going.Released, refusal.Sum, refusal.Day);
                    continue;
                }
                var isPaid = refusal.Sum > 0 && DataFinances.Club.Transactions.Snapshot().Any(t => t.TypeTransaction == FinanceType.CONTRACT
                    && t.Amount == -refusal.Sum && LoanWatch.DateOf(t.Date) == Date(refusal.Day));
                if (isPaid && exit != null) exit.State = Going.Over;
                part.Refusals.Remove(refusal);
                Plugin.Logger.LogWarning($"A release on {Date(refusal.Day):yyyy-MM-dd} was only begun when the game stopped. The player is still there"
                    + (isPaid ? ", but the money was booked, so it isn't tried again." : ", and the letter stays open."));
            }
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Could not check a release. {RequestName} rests until the career is opened again. {e}");
            sections.Requests = null;
        }
    }

    // Afterwards

    /// <summary>For 12 months, at any club of yours. Someone who is yours again has signed after all.</summary>
    private static Ban? ReleaseWith(string id) => AskPart(RequestName, () => Current!.Sections!.Requests!.Refusals.Find(r => r.Person == id && Today <= r.End))
        is { } refusal && !DataTeam.IsOwnedByUser(DataPlayers.Get(id)?.TeamId ?? "") ? refusal : null;

    private static bool ReleasedByUs(string id, int day) => AskPart(RequestName, () => Current!.Sections!.Requests!.Refusals.Exists(r => r.Person == id && r.Day == day));
}
