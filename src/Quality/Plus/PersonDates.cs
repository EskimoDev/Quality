using System.Collections.Generic;
using System;
using System.Linq;
using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

internal static partial class PersonCharacter
{
    private static Member? Find(string id) => Current?.Clubs.GetValueOrDefault(GlobalValues.TeamId)?.Members.GetValueOrDefault(id);
    private static Matter? Live(string id) => Has(id) && Find(id) is { Away: false } member ? member.Open : null;
    internal static bool Judging(string id)
    {
        lock (Gate) return Live(id) is { State: not Stage.Waiting };
    }

    internal static void Lowered(string id, int price) => Change(_ =>
    {
        if (Live(id) is not { Cause: Cause.Promise, State: Stage.Notice } m) return;
        Find(id)!.Open = null;
        Receipt(m, m.Place == PlusPlace.Starter ? T($"Agreed: rotation, ${price:N0} paid.") : T($"Agreed: promise ended, ${price:N0} paid."));
    });

    /// <summary>Whether an open warning about a promise is this part's to judge.</summary>
    internal static bool Warned(string id)
    {
        lock (Gate) return Live(id) is { Cause: Cause.Promise, State: Stage.Notice };
    }

    private static bool PlacesRest => !PlusPlaces.IsOn || !PlusContracts.IsActive;

    private static void Delay(Matter m, int days)
    {
        m.Until += days;
        if (m.Started > 0) m.Started += days;
    }

    private static void MoreMaps(Club club, PlusContracts.CountedMatch match)
    {
        if (PlacesRest || Cheats.Loyal) return;
        foreach (var (id, played) in match.Played)
        {
            if (club.Members.GetValueOrDefault(id)?.Open is not { } matter || match.Day < Date(matter.Began)) continue;
            if (matter is { Cause: Cause.Promise, State: Stage.Notice } or { State: Stage.Start })
            {
                matter.NextMaps += match.Maps;
                matter.NextPlayed += played;
            }
        }
    }

    private static bool FinalElsewhere(Club club, Matter matter) =>
        club.Members.Any(m => m.Value.Open is { Row: 3 } other && other != matter && Has(m.Key));

    private static void Dates(Club club, int elapsed)
    {
        foreach (var (id, member) in club.Members.ToArray())
        {
            if (member.Away || member.Open is not { State: not Stage.Waiting } m || !Has(id)
                || DataPlayers.Get(id) is not { } player) continue;
            if (m.State == Stage.Keep)
            {
                var mate = DataPlayers.Get(m.Mate);
                var here = mate != null && PlusContracts.ClubOf(mate.TeamId) == GlobalValues.TeamId;
                if (mate == null || mate.Retired || Today > m.Until
                    || here && (mate.Contract == null || Date(Today).Ticks >= mate.Contract.EndDate.Ticks))
                    member.Open = null;
                else if (!here)
                {
                    member.Open = null;
                    if (!LetGo(mate, m)) continue;
                    // Letting the named player go is a new event, with its own receipt and date.
                    var gone = member.Open = NewMatter(Cause.Mate);
                    gone.Mate = m.Mate;
                    Miss(club, member, player, gone, PlusContracts.For(player));
                }
                else if (PlusClauses.BidFor(mate) != null) m.ThroughClause = true;
                else if (!DataOffers.ReturnIsUserInTransfers(mate)) m.ThroughClause = false; // An agreed sale can still fall through.
                continue;
            }
            if (m.State == Stage.Price)
            {
                if (Today > m.Until)
                {
                    if (m.Row == 3) m.State = Stage.Final;
                    else member.Open = null;
                }
                continue;
            }
            if (m.State == Stage.Academy)
            {
                var up = player.TeamId == GlobalValues.TeamId;
                if (Today > m.Until || up)
                {
                    if (Today <= m.Until) CalledUp(player);
                    member.Open = null;
                    Uncount(club, id); // Maps played without them while they were away count against nobody.
                }
                continue;
            }
            if (m is { Row: 3, State: not Stage.Start }) continue;
            var terms = PlusContracts.For(player);
            if (m.Renewal != "" && DataOffers.ContractTransfers.Snapshot().Any(o =>
                o.Id == m.Renewal && o.UserId == id && o._isActiveNegolations) && Pay(player, m))
            {
                Close(player, m);
                Receipt(m, T("Agreed: a new contract."));
                continue;
            }
            if (m.State == Stage.Notice && m.Cause == Cause.Role && player.IsIGL) { member.Open = null; continue; }
            if (PlacesRest && m is { Cause: Cause.Promise, State: Stage.Notice } or { State: Stage.Start })
            {
                Delay(m, elapsed);
                continue;
            }
            if (m is { State: Stage.Notice, Cause: Cause.Promise } && terms is { Warned: null }
                && (PlusContracts.Has(terms, PlusPlaces.BrokenId) || PlusContracts.Has(terms, "way-out")))
            {
                member.Open = null;
                continue;
            }
            if (m.State == Stage.Notice && Today >= m.Until && m.Reason == TransferRequestReason.BadStreak
                && TransferTriggerEngine.PlayerTeamLossStreak(player) < Losses)
            {
                member.Open = null;
                continue;
            }
            if (Today <= m.Until) continue;
            if (m.State == Stage.Notice)
            {
                if (m.Cause == Cause.Role)
                {
                    Expired(m);
                    member.Open = null;
                    player.ApplyMentalShift(-Step, MentalChangeReason.PromiseFailed);
                    continue;
                }
                if (m.Cause == Cause.Promise)
                {
                    if (m.NextMaps < PlusNumbers.FewestMaps && m.Until - m.Began < PlusNumbers.CountedDays)
                    {
                        m.Until += Week;
                        continue;
                    }
                    if (terms != null) terms.Warned = null;
                    m.Required = PlusPlaces.MapsFor(m.Place, m.NextMaps);
                    (m.Played, m.Maps) = (m.NextPlayed, m.NextMaps);
                    if (m.Maps < PlusNumbers.FewestMaps || m.Played >= m.Required)
                    {
                        member.Open = null;
                        continue;
                    }
                }
                Miss(club, member, player, m, terms);
                continue;
            }
            if (m.State == Stage.Start)
            {
                if (m.NextMaps < PlusNumbers.FewestMaps)
                {
                    // Too few maps to judge, but nobody else's date may wait for this one for ever.
                    if (Today - Math.Max(m.Started, m.Began) >= 2 * PlusNumbers.CountedDays) Close(player, m);
                    else m.Until += Week;
                    continue;
                }
                if (m.NextPlayed >= PlusPlaces.MapsFor(PlusPlace.Starter, m.NextMaps))
                {
                    Close(player, m);
                    continue;
                }
                if (terms != null) terms.Promise = new();
            }
            if (!PersonSettings.Firm.Value && m.Row != 3)
            {
                // Nothing is final then. The wish stands, and there is more time to settle.
                if (m.Longer) { (member.Open, member.WishEnd) = (null, 0); continue; }
                var deadline = m.Until;
                Expired(m);
                (m.Longer, m.State, m.Answer, m.Until) = (true, Stage.Remedy, "", Today + LongerDays);
                if (IsOurWish(member, player))
                {
                    player.WantsTransferExpiry = GlobalValues.CurrentDate.AddDays(LongerDays);
                    member.WishEnd = player.WantsTransferExpiry.Ticks;
                }
                Letter(player, m, deadline);
                GameParts.Refresh();
                continue;
            }
            if (FinalElsewhere(club, m)) { m.Until = Today; continue; }
            Expired(m);
            (m.Row, m.State, m.Answer) = (3, Stage.Final, "");
            EndTalks(player);
            Letter(player, m, m.Until);
            GameParts.Refresh();
        }
    }

    /// <summary>Back from the academy in time, so the rotation is promised from today. PlusPlaces judges it like any other promise.</summary>
    private static void CalledUp(DataPlayer player)
    {
        // A contract signed since then can promise as much already. That one stays.
        if (PlacesRest || PlusContracts.Start(player) is not { } terms || terms.Promise.Place >= PlusPlace.Rotation) return;
        (terms.Promise, terms.Warned) = (new(PlusPlace.Rotation, PlusCharacter.Expects(player)), null);
        PlusContracts.Run(() => PlusContracts.Recount(player.Id));
        Emails.Send(T($"{player.Nick}: back in the main team"),
            T($"You called me up. From today the agreement is a place in the rotation, {PlusNumbers.RotationMaps}% of the maps.") + "\n\n" + Emails.Link(player),
            EmailAuthorFactory.Create(player));
    }

    // A clause, retirement and a contract that ran out break no word. A sale, a loan and a release do.
    private static bool LetGo(DataPlayer mate, Matter m) => !m.ThroughClause && mate.Contract?.Departures.Snapshot()
        .LastOrDefault(d => PlusContracts.ClubOf(d.TeamOutput) == GlobalValues.TeamId && d.TransferDate.Ticks >= Date(m.Began).Ticks)
        ?.Departure is not (DepartureReason.ContractExpired or DepartureReason.Retired);

    /// <summary>A warning QP Contracts gave before this part was on. True if the consequences are this part's.</summary>
    internal static bool Broken(DataPlayer player, PlusContracts.Terms terms, (int Played, int Of) maps)
    {
        var done = false;
        Change(book =>
        {
            if (!Has(player.Id) || Cheats.Loyal || PlusContracts.Has(terms, PlusPlaces.BrokenId)) return;
            var club = Here(book);
            var member = club.For(player.Id);
            member.KeptSince = 0;
            Learn(player.Id, PersonTrait.Word);
            Miss(club, member, player, Promised(member, terms, maps), terms);
            done = true;
        });
        return done;
    }

    private static int MissedRow(Club club, Member member, DataPlayer player, Matter m)
    {
        if (!PersonSettings.Firm.Value) return 2;
        var earlier = member.Wishes.Any(d => Recent(d, Year));
        var mark = m.Cause == Cause.Promise && member.Mark;
        var row = Math.Clamp(2 - Trait(player.Id, PersonTrait.Word) + (earlier ? 1 : 0) - (mark ? 1 : 0), 1, 3);
        return row == 3 && FinalElsewhere(club, m) ? 2 : row;
    }

    private static int CutClause(PlusContracts.Terms terms) =>
        Math.Max(RoundClause, (int)Math.Round((double)PlusPlaces.ClauseIfBroken(terms) / RoundClause) * RoundClause);

    private static void Miss(Club club, Member member, DataPlayer player, Matter m, PlusContracts.Terms? terms)
    {
        var deadline = m.Until;
        Expired(m);
        var row = MissedRow(club, member, player, m);
        member.Wishes.RemoveAll(d => !Recent(d, Year));
        var promise = m.Cause == Cause.Promise;
        if (promise) member.Mark = false;
        member.Wishes.Add(Today);
        m.Missed = Today;
        m.Row = row;
        m.State = row == 3 ? Stage.Final : Stage.Remedy;
        m.Answer = "";
        m.Renewal = "";
        m.Until = Today + PlusNumbers.CountedDays;
        m.Monthly = player.Salary;
        if (promise && terms != null)
        {
            var before = PlusTerms.Less(terms);
            terms.Promise = new();
            if (m.Place == PlusPlace.Starter && before > PlusTerms.Less(terms))
                m.Monthly = PlusCharacter.Quote.Round(player.Salary * (1 - PlusTerms.Less(terms)) / (1 - before));
        }
        if (terms != null && PlusClauses.Has(terms))
        {
            m.Clause = terms.Clause.Amount;
            m.Reduced = CutClause(terms);
            terms.Clause = terms.Clause with { Amount = m.Reduced };
        }
        // QP Contracts alone must not punish the same contract again.
        if (terms != null && (promise || m.Clause > 0)) PlusContracts.Once(terms, PlusPlaces.BrokenId);
        player.ApplyMentalShift(-PlusNumbers.BrokenMorale, MentalChangeReason.PromiseFailed);
        if (!promise || m.Clause == 0)
        {
            var reason = m.Reason == TransferRequestReason.None ? TransferRequestReason.MoraleCollapse : m.Reason;
            if (People.AskToLeave(player, PlusNumbers.WishDays, reason))
                (member.WishEnd, member.WishReason) = (player.WantsTransferExpiry.Ticks, reason);
        }
        EndTalks(player);
        Letter(player, m, deadline);
        GameParts.Refresh();
    }

    // An offer the player hasn't answered yet gets the game's own refusal.
    private static void EndTalks(DataPlayer player)
    {
        if (!Final(player.Id) && !Refuses(player.Id)) return;
        foreach (var talk in Offers.Pending.Where(o => o.Kind != OfferKind.BidForYours && o.Offer.UserId == player.Id).ToList())
        {
            ContractEngine.Instance.DeactivatedOffer(talk.Offer);
            DataEmails.Deactivate(talk.Email);
        }
    }

    // An expired request can have been replaced by the game, including on the day of a move.
    private static bool IsOurWish(Member member, DataPlayer player) => member.WishEnd != 0 && player.WantsTransfer
        && player.WantsTransferExpiry.Ticks == member.WishEnd && player.WantsTransferReason == member.WishReason;

    private static void ClearWish(Member member, DataPlayer player)
    {
        if (IsOurWish(member, player))
            (player.WantsTransfer, player.WantsTransferExpiry, player.WantsTransferReason) = (false, default, TransferRequestReason.None);
        member.WishEnd = 0;
    }

    // Without this part for more than 8 weeks nobody could keep a date.
    internal static void CloseOutdated() => Change(book =>
    {
        if (!book.Outdated) return;
        foreach (var club in book.Clubs.Values)
            foreach (var (id, member) in club.Members)
            {
                member.Later = null;
                if (member.Open is not { } matter || DataPlayers.Get(id) is not { } player) continue;
                if (matter is { Cause: Cause.Promise, State: Stage.Notice } && PlusContracts.For(player) is { } terms) terms.Warned = null;
                Close(member, player, matter);
            }
        book.Outdated = false;
    });

    // Our file can be one save behind the game's on the same day. Their mood history still knows the step then.
    private static void Reward(DataPlayer player, MentalChangeReason reason)
    {
        if (StepsToday(player, reason) == 0) player.ApplyMentalShift(Step, reason);
    }

    private static int StepsToday(DataPlayer player, MentalChangeReason reason, bool rising = true) =>
        player.MentalStatus._history.Snapshot().Count(c => c.Reason == reason && c.IsRising == rising && c.Date.Date.Ticks == Date(Today).Ticks);

    private static void Close(DataPlayer player, Matter m, Stage? agreement = null) => Close(Find(player.Id)!, player, m, agreement);

    private static void Close(Member member, DataPlayer player, Matter m, Stage? agreement = null)
    {
        ClearWish(member, player);
        if (m.Row is 1 or 2 && m.Clause > 0 && (PlusContracts.Resting(player) ?? PlusContracts.For(player)) is { } terms && terms.Clause.Amount == m.Reduced)
            terms.Clause = terms.Clause with { Amount = m.Clause };
        if (agreement is { } stage)
        {
            m.State = stage;
            m.Until = Today + AgreementDays;
        }
        else member.Open = null;
        GameParts.Refresh();
    }
}
