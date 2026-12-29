using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

internal static partial class PersonCharacter
{
    private static void AttachNotices()
    {
        AttachMail();
        AttachRoles();
        AttachFacts();
        AttachBreaks();
        AttachHold();
        AttachRequests();
        AttachDuos();
        AttachAcademy();
        AttachRivals();
        GameEvents.MatchFinished += match => Change(_ => CountMatch(match));
        Negotiations.ContractAgreed += offer => Change(_ =>
        {
            if (Comparing(offer.UserId) && Live(offer.UserId) is { } m && DataPlayers.Get(offer.UserId) is { } p
                && DataTeam.IsOwnedByUser(p.TeamId) && offer.TypeContract == TypeContract.FULLTIME
                && Fits(p, m, offer, PlusContracts.OpenTerms(offer))) m.Renewal = offer.Id;
        });
        Negotiations.Refuses += offer => RenewalAnswer(offer) == false;
        Negotiations.AlwaysAccepted += offer => RenewalAnswer(offer) == true;
        Offers.BidReceived += PriceBid;
        try
        {
            var harmony = new Harmony(Id);
            var isReplaced = false; // By another mod. One missing hook is enough to keep all of this off.
            void Hook(Type type, string method, string? before, string? after = null, string? last = null)
            {
                var target = AccessTools.Method(type, method);
                if (OtherMods.HasReplaced(target, "QP Personality"))
                {
                    isReplaced = true;
                    return;
                }
                harmony.Patch(target,
                    before == null ? null : new HarmonyMethod(typeof(PersonCharacter), before),
                    after == null ? null : new HarmonyMethod(typeof(PersonCharacter), after),
                    finalizer: last == null ? null : new HarmonyMethod(typeof(PersonCharacter), last));
            }
            Hook(typeof(TransferTriggerEngine), nameof(TransferTriggerEngine.TickBenchRestlessnessWeekly), nameof(Bench), nameof(RestoreBench));
            Hook(typeof(TransferTriggerEngine), nameof(TransferTriggerEngine.CheckBenchSitting), nameof(Bench), nameof(RestoreBench));
            Hook(typeof(TalkEventEngine), nameof(TalkEventEngine.FindBenchSittingCandidate), null, nameof(Candidate));
            Hook(typeof(TransferTriggerEngine), nameof(TransferTriggerEngine.CheckTransferRequest), null, nameof(Requested));
            Hook(typeof(DataTeam), nameof(DataTeam.SetIGL), nameof(Previous), nameof(Changed));
            Hook(typeof(DataTeam), nameof(DataTeam.AssignIGLBySkill), nameof(Filling), last: nameof(Filled));
            Hook(typeof(RosterBuyoutEmailActions), nameof(RosterBuyoutEmailActions.Confirm), nameof(Buying), last: nameof(BuyingDone));
            Hook(typeof(PlayerSquadCard), nameof(PlayerSquadCard.SetIGL), nameof(Ticked));
            Hook(typeof(PopupCreator), nameof(PopupCreator.ShowOffer), nameof(OtherOffer));
            Hook(typeof(ContractOfferPopup), nameof(ContractOfferPopup.SetupWindow), nameof(FillLead));
            Hook(typeof(ContractOfferPopup), nameof(ContractOfferPopup.CreateOffer), null, nameof(LeadSent));
            Hook(typeof(ContractOfferPopup), nameof(ContractOfferPopup.CreateOffer), null, nameof(OfferSent));
            Hook(typeof(TransferEmailActions), nameof(TransferEmailActions.Cancel), nameof(Refusing), nameof(Refused));
            Hook(typeof(TransferEmailActions), nameof(TransferEmailActions.GetCancelState), null, nameof(DeclineText));
            Hook(typeof(TransferEmailActions), nameof(TransferEmailActions.Confirm), nameof(ConfirmSale));
            Hook(typeof(TransferOfferPopup), nameof(TransferOfferPopup.CreateOffer), nameof(SendSale));
            Hook(typeof(ContractEngine), nameof(ContractEngine.AddToTransfer), nameof(BeforeDeal));
            Hook(typeof(ContractEmailActions), nameof(ContractEmailActions.Confirm), nameof(ConfirmTerms));
            HooksAttached = !isReplaced;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Could not watch notices. {e}");
        }
    }

    internal static bool HooksAttached { get; private set; }

    // A mixed squad is possible with "Only players the game creates". The native check reads the weekly
    // counter directly. Leave the other players to it, then undo the weekly tick for our players only.
    private static bool Bench(DataTeam team, out List<(DataPlayer Player, int Weeks)>? __state)
    {
        __state = null;
        try
        {
            if (!Active || team?.Id != GlobalValues.TeamId) return true;
            if (!NewOnly.Value) return false;
            var squad = team.GetAllPlayers().Snapshot();
            var covered = squad.Where(p => Has(p.Id)).Select(p => (p, p.BenchRestlessnessWeeks)).ToList();
            if (covered.Count == squad.Count) return false;
            __state = covered;
            foreach (var (p, _) in covered) p.BenchRestlessnessWeeks = 0;
            return true;
        }
        catch (Exception e)
        {
            RestoreBench(__state);
            __state = null;
            Plugin.Logger.LogError(e);
            return true;
        }
    }

    private static void RestoreBench(List<(DataPlayer Player, int Weeks)>? __state)
    {
        if (__state == null) return;
        foreach (var (player, weeks) in __state)
            try { player.BenchRestlessnessWeeks = weeks; }
            catch (Exception e) { Plugin.Logger.LogError(e); }
    }

    private static void Candidate(ref DataPlayer? __result)
    {
        try { if (Active && __result != null && Own(__result)) __result = null; }
        catch (Exception e) { Plugin.Logger.LogError(e); }
    }

    private static void Requested(DataPlayer player, ref TransferRequestReason __result)
    {
        if (__result == TransferRequestReason.None) return;
        var reason = __result;
        var held = false;
        Change(book =>
        {
            if (!Own(player)) return;
            // With enough series written down, a request after bad results takes its place.
            if (reason == TransferRequestReason.BadStreak && book.Sections is { Requests: not null, Facts: { } facts } && facts.Series.Count >= KeptSeries)
            {
                held = true;
                return;
            }
            var club = Here(book);
            if (!Recent(club.LastRequest, HalfYear) && !club.Members.Values.Any(m => m.Open?.Cause == Cause.Request || m.Later?.Cause == Cause.Request))
            {
                var notice = Queue(club, player, Cause.Request);
                if (notice != null) notice.Reason = reason;
            }
            held = true;
        });
        if (held) __result = TransferRequestReason.None;
    }

    private static void Previous(DataTeam __instance, out DataPlayer? __state)
    {
        __state = null;
        try
        {
            if (Active && __instance.Id == GlobalValues.TeamId)
                __state = __instance.GetAllPlayers().Snapshot().FirstOrDefault(p => p.IsIGL);
        }
        catch (Exception e) { Plugin.Logger.LogError(e); }
    }

    private static void Changed(DataTeam __instance, DataPlayer? __state) => Change(book =>
    {
        if (__instance.Id != GlobalValues.TeamId) return;
        var club = Here(book);
        // A letter can ask for the role again now, or have nothing left to ask. The game is still changing the squad.
        if (_filling && OpenSwaps(book.Sections).Count > 0) EmailCards.QueueRefresh();
        if (club.Igl == "") club.Igl = __state?.Id ?? "";
        if (Igl(__instance) is not { } now || _filling && club.Next?.Id == now.Id) return;
        // SettleIgl compares once the day has passed.
        var taken = now.Id != club.Igl && (club.Next is { Taken: true } || !_filling && __state?.Id == club.Igl);
        // Only if the settled IGL still had the role. Whoever you benched before the buyout stays benched by you.
        var bought = _filling && (club.Next is { Bought: true }
            || _buying && book.Sections?.Talk is { } talk && (club.Next?.Id ?? club.Igl) is var last && (last == "" || last == Holder(talk).Id)); // Empty on the first day with characters.
        club.Next = new() { Id = now.Id, Day = Today, Filled = _filling, Taken = taken, Bought = bought, Voice = AgreedVoice(now.Id) };
    });

    private static bool _buying; // The game's roster buyout is choosing the five.
    private static void Buying() => _buying = true;
    private static void BuyingDone() => _buying = false;

    private static void DeclineText(TransferEmailActions __instance, EmailActionState __result)
    {
        try
        {
            if (Active && __result is { Visible: true } && __instance.Content?.ContractData is { } offer && BringsNotice(offer))
                __result.Text = T("Decline: 4 weeks to fix it");
        }
        catch (Exception e) { Plugin.Logger.LogError(e); }
    }

    private static void Refusing(TransferEmailActions __instance, out ContractOffer? __state)
    {
        __state = null;
        try
        {
            if (Active && __instance.Content?.ContractData is { _isActiveNegolations: true } offer && BringsNotice(offer))
                __state = offer;
        }
        catch (Exception e) { Plugin.Logger.LogError(e); }
    }

    private static void Refused(ContractOffer? __state) => Change(book =>
    {
        if (__state is not { _isActiveNegolations: false } offer || offer.User?.TryCast<DataPlayer>() is not { } player
            || Queue(Here(book), player, Cause.Bid) is not { } matter) return;
        var buyer = DataTeams.Get(offer.TeamInput);
        matter.Wage = Math.Max(offer.Salary, player.ComputeWage(buyer.Id, false));
        matter.Place = PlusCharacter.PlaceAt(player, buyer);
        matter.Price = offer.CounterOffer > 0 ? offer.CounterOffer : offer.TransferPrice;
    });

    internal static bool BringsNotice(ContractOffer offer)
    {
        lock (Gate)
        {
            if (Current is not { } book || Cheats.Loyal || offer.TypeContract != TypeContract.FULLTIME
                || offer.User?.TryCast<DataPlayer>() is not { } player || !Own(player) || player.TeamId != offer.TeamOutput
                || DataTeams.Get(offer.TeamInput) is not { } buyer || DataTeam.IsOwnedByUser(buyer)
                || player.TransferCost <= 0 || (offer.CounterOffer > 0 ? offer.CounterOffer : offer.TransferPrice) < player.TransferCost) return false;
            var person = book.Clubs.GetValueOrDefault(GlobalValues.TeamId)?.Members.GetValueOrDefault(player.Id);
            var place = TeamPage.PlaceOf(buyer);
            return person?.Open == null && !Recent(person?.LastBid ?? 0, HalfYear)
                && place > 0 && (place <= Top || place < TeamPage.PlaceOf(GlobalValues.DataTeam)) && !HasFriendHere(player);
        }
    }

    private static bool Own(DataPlayer player) => !player.Retired && player.TeamId == GlobalValues.TeamId && Has(player.Id);
    private static DateTime Date(int day) => new((long)day * TimeSpan.TicksPerDay);
    private static bool Recent(int day, int months) => day > 0 && Date(day).AddMonths(months) > Date(Today);

    internal static bool Official(DataMatch match) => (match.Team1Id == GlobalValues.TeamId || match.Team2Id == GlobalValues.TeamId)
        && match.IsMatchOver && match.Type != TypeMatch.TRAINING;

    // A shared observation, separate windows. Contracts may discard a player's maps when a promise changes.
    internal static PlusContracts.CountedMatch? CountMatch(DataMatch match, IEnumerable<DataUser>? promises = null)
    {
        if (promises == null && !Official(match)) return null;
        var day = LoanWatch.DateOf(match.Date);
        PlusContracts.CountedMatch? seen = null;
        Change(book =>
        {
            if (day < Date(book.CountFrom) || day > Date(Today)) return;
            var club = Here(book);
            seen = club.Matches.Find(m => m.Id == match.Id);
            // A move to the academy doesn't hide the maps someone with a promise or an open matter misses.
            if (seen == null && Observe(GlobalValues.DataTeam.GetAllPlayers().Snapshot()
                .Concat((GlobalValues.DataTeam.GetAcademyTeam()?.GetAllPlayers()).Snapshot().Where(p => club.Members.GetValueOrDefault(p.Id)?.Open != null
                    || PlusPlaces.ShareOf(PlusContracts.For(p)?.Promise.Place ?? PlusPlace.None) > 0))) is { } fresh)
            {
                club.Matches.Add(fresh);
                MoreMaps(club, fresh);
                seen = fresh;
            }
        });
        if (promises == null) return seen;
        if (seen == null) return Observe(promises);
        var result = new PlusContracts.CountedMatch { Id = match.Id, Day = day, Maps = seen.Maps };
        foreach (var p in promises)
            if (seen.Played.TryGetValue(p.Id, out var n)) result.Played[p.Id] = n;
        return result;

        PlusContracts.CountedMatch? Observe(IEnumerable<DataUser> people)
        {
            var maps = match.MapStats.Snapshot().Where(m => m?._playerStats is { Count: > 0 }).ToList();
            if (maps.Count == 0) return null;
            var counted = new PlusContracts.CountedMatch { Id = match.Id, Day = day, Maps = maps.Count };
            foreach (var p in people)
            {
                var played = maps.Count(m => m._playerStats.ContainsKey(p.Id));
                if (played > 0 || p.PhysicalStatus is not { CurrentStatus: not (PhysicalStatusType.Active or PhysicalStatusType.OnEvent) })
                    counted.Played[p.Id] = played;
            }
            return counted;
        }
    }

    internal static void Warning(DataPlayer player, PlusContracts.Terms terms, (int Played, int Of) maps) => Change(book =>
    {
        if (!Has(player.Id)) return;
        var member = Here(book).For(player.Id);
        member.KeptSince = 0;
        if (member.Open is { State: not Stage.Waiting }) return;
        var warning = Promised(member, terms, maps);
        if (!Busy(player.Id)) Begin(player, warning);
    });

    private static Matter Promised(Member member, PlusContracts.Terms terms, (int Played, int Of) maps)
    {
        var matter = NewMatter(Cause.Promise);
        (matter.Place, matter.Played, matter.Maps) = (terms.Promise.Place, maps.Played, maps.Of);
        matter.Required = PlusPlaces.MapsFor(matter.Place, maps.Of);
        if (member.Open is { Cause: not Cause.Promise } other) member.Later ??= other; // A refused bid or a request still gets its turn.
        return member.Open = matter;
    }

    private static Matter NewMatter(Cause cause) => new()
    {
        Id = Guid.NewGuid().ToString("N"), Cause = cause, Began = Today, Until = Today
    };

    private static Matter? Queue(Club club, DataPlayer player, Cause cause)
    {
        var member = club.For(player.Id);
        if (member.Open != null) return null;
        return member.Open = NewMatter(cause);
    }

    private static void Begin(DataPlayer player, Matter matter)
    {
        Asked(Here(Current!));
        (matter.State, matter.Began, matter.Until) = (Stage.Notice, Today, Today + PlusNumbers.WarnedDays);
        if (matter.Cause == Cause.Promise && PlusContracts.For(player) is { } terms) terms.Warned ??= Date(Today); // The way out needs it.
        Learn(player.Id, PersonTrait.Word);
        Letter(player, matter);
        GameParts.Refresh();
    }

    /// <summary>The maps of someone without a promised place who hardly played in the last 8 weeks, or null.</summary>
    private static (int Maps, int Played)? TooFew(Book book, Club club, DataPlayer p)
    {
        if (Today - book.CountFrom < PlusNumbers.CountedDays
            || PlusPlaces.IsOn && PlusContracts.For(p)?.Promise.Place is not (null or PlusPlace.None)) return null;
        var matches = club.Matches.Where(m => m.Played.ContainsKey(p.Id)).ToArray();
        var maps = matches.Sum(m => m.Maps);
        var played = matches.Sum(m => m.Played[p.Id]);
        return maps >= PlusNumbers.FewestMaps && played < PlusPlaces.MapsFor(PlusPlace.Rotation, maps) ? (maps, played) : null;
    }

    private static void Notices(Book book, int elapsed)
    {
        if (GlobalValues.DataTeam is not { } team) return;
        var club = Here(book);
        var today = Date(Today);
        foreach (var match in MatchStorage.GetByDateRange(new(today.AddDays(-PlusNumbers.LongestGap).Ticks),
            new(today.AddDays(1).AddTicks(-1).Ticks), null).Snapshot()) CountMatch(match);
        club.Matches.RemoveAll(m => m.Day <= today.AddDays(-PlusNumbers.CountedDays));
        if (Cheats.Loyal)
        {
            // Nothing is overdue on the day the cheat goes off. Reconcile has already moved the dates of someone on loan.
            foreach (var member in club.Members.Values)
                if (member is { Away: false, Open: { } open }) Delay(open, elapsed);
            return;
        }
        Dates(club, elapsed);
        var squad = team.GetAllPlayers().Snapshot().Where(Own).OrderByDescending(p => p.Rating).ToArray();
        var month = today.Year * Year + today.Month;
        if (!club.Ranks.ContainsKey(month))
        {
            club.Ranks.Add(month, TeamPage.PlaceOf(team));
            club.Ranks.Remove(month - Year - Looks);
            bool Down(int key)
            {
                var was = club.Ranks.GetValueOrDefault(key - Year);
                var now = club.Ranks.GetValueOrDefault(key);
                return was > 0 && now >= was + Fall && now >= 2 * was;
            }
            var fallen = Enumerable.Range(0, Looks).All(i => Down(month - i));
            if (fallen && club.LastFall == 0 && squad.FirstOrDefault(p => Trait(p.Id, PersonTrait.Aim) < 0) is { } best)
            {
                if (Queue(club, best, Cause.Rank) is { } matter)
                {
                    (matter.Required, matter.Maps) = (club.Ranks[month - Year], club.Ranks[month]);
                    club.LastFall = month;
                }
            }
            if (!fallen) club.LastFall = 0;
        }
        if (!MayAsk(club)) return;
        foreach (var p in squad.OrderBy(p => club.Members.GetValueOrDefault(p.Id)?.Open?.Began ?? int.MaxValue))
        {
            if (Busy(p.Id)) continue;
            var member = club.For(p.Id);
            if (member.Open == null) (member.Open, member.Later) = (member.Later, null);
            if (member.Open == null && TooFew(book, club, p) is var (maps, played) && !WaitsLonger(club, p.Id)
                && Queue(club, p, Cause.Bench) is { } bench) (bench.Maps, bench.Played) = (maps, played);
            if (member.Open is not { State: Stage.Waiting } waiting) continue;
            if (waiting.Cause == Cause.Promise && PlacesRest) continue;
            if (waiting.Cause == Cause.Role && p.IsIGL) { member.Open = null; continue; }
            if (waiting.Cause == Cause.Request)
            {
                club.LastRequest = Today;
                waiting.Wage = p.ComputeWage(team.Id, false);
                waiting.Place = PlusCharacter.PlaceAt(p, team);
            }
            if (waiting.Cause == Cause.Bid) member.LastBid = Today;
            Begin(p, waiting);
            break;
        }
    }
}
