using System;
using System.Collections.Concurrent;
using System.Linq;
using HarmonyLib;

namespace QualityLib;

/// <summary>A new contract that has just started: a signing, a renewal, a loan, or the return from one.</summary>
public sealed class Signing
{
    internal Signing(DataUser person, DataTeam? from, DataTeam? to, ContractOffer contract) => (Person, From, To, Contract) = (person, from, to, contract);

    /// <summary>The player or staff member. Use TryCast&lt;DataPlayer&gt;() to tell which.</summary>
    public DataUser Person { get; }
    /// <summary>The team they were in, or null if they had none.</summary>
    public DataTeam? From { get; }
    public DataTeam? To { get; }
    public ContractOffer Contract { get; }

    public bool IsRenewal => From != null && From.Id == To?.Id;
    public bool IsLoan => Contract.TypeContract == TypeContract.LOAN;

    /// <summary>The contract replaced by this one. The old offer can be missing or older than the start day.</summary>
    public DateTime? PreviousStart { get; internal init; }
    public string? PreviousOfferId { get; internal init; }
    public bool IsLoanReturn { get; internal init; }
}

/// <summary>Someone who has left a club without a new one.</summary>
public sealed class Departure
{
    internal Departure(DataUser person, DataTeam? from, DepartureReason reason) => (Person, From, Reason) = (person, from, reason);

    /// <summary>The player or staff member. Use TryCast&lt;DataPlayer&gt;() to tell which.</summary>
    public DataUser Person { get; }
    /// <summary>The team they were in.</summary>
    public DataTeam? From { get; }
    /// <summary>Why, in the game's own words: ContractExpired, ReleasedByClub, Retired or LoanReturnFailed.</summary>
    public DepartureReason Reason { get; }
}

/// <summary>
/// Tells mods what has happened in the game. Except for ContractStarted and MatchStarting, events arrive on the next frame, when the game has finished with them, so it is safe to change
/// things. If your code throws, that is logged under its name and the other mods still get the event.
/// </summary>
public static class GameEvents
{
    /// <summary>A career is open and ready, whether loaded or new. Not raised again after watching a match.</summary>
    public static event Action? CareerOpened;

    /// <summary>A match has its final result. Covers every team, not just the player's.</summary>
    public static event Action<DataMatch>? MatchFinished;

    /// <summary>Someone's new contract has started, at any club.</summary>
    public static event Action<Signing>? Signed;

    /// <summary>Like Signed, but immediately, before even a save on the same frame. Only update your own records here.
    /// This can run on the game's day thread. The game may still be working on the move.</summary>
    public static event Action<Signing>? ContractStarted;

    /// <summary>True if the game could be changed for ContractStarted, Left, Retired, DayAdvance.After and CareerData. Check after subscribing to Left
    /// and Retired. What it covers can change with the game.</summary>
    public static bool CanTrackContracts => Plugin.IsAttached(typeof(FramePatch)) && Plugin.IsAttached(typeof(DayBegunPatch))
        && Plugin.IsAttached(typeof(SignedPatch)) && Plugin.IsAttached(typeof(LoanContractReturnPatch))
        && Plugin.IsAttached(typeof(StrandedStaffPatch)) && Plugin.IsAttached(typeof(LeftPatch)) && Plugin.IsAttached(typeof(RetiredPatch))
        && Plugin.IsAttached(typeof(SaveStartedPatch)) && Plugin.IsAttached(typeof(SaveWrittenPatch))
        && Plugin.IsAttached(typeof(BackupPatch)) && Plugin.IsAttached(typeof(RestorePatch));

    // The game is only changed for these once a mod asks for them.

    /// <summary>Someone has left any club without a new one: their contract ran out, they were released, or they retired.</summary>
    public static event Action<Departure>? Left
    {
        add { Plugin.Need(Mark("departure events for mods"), typeof(StrandedStaffPatch), typeof(LeftPatch)); _left += value; }
        remove => _left -= value;
    }
    private static Action<Departure>? _left;

    /// <summary>A club, also the player's own, has put someone on the transfer list. DataOffers.IsPricelistLoanListing says whether it is for a loan.</summary>
    public static event Action<DataUser>? Listed
    {
        add { Plugin.Need(Mark("transfer list events for mods"), typeof(ListedPatch)); _listed += value; }
        remove => _listed -= value;
    }
    private static Action<DataUser>? _listed;

    /// <summary>A player has retired, at any club or without one. If they were at a club, Left is raised too.</summary>
    public static event Action<DataPlayer>? Retired
    {
        add { Plugin.Need(Mark("retirement events for mods"), typeof(RetiredPatch)); _retired += value; }
        remove => _retired -= value;
    }
    private static Action<DataPlayer>? _retired;

    /// <summary>Someone in the player's main team is injured or ill. PhysicalStatus.CurrentStatus says which.</summary>
    public static event Action<DataUser>? Injured
    {
        add { Plugin.Need(Mark("injury events for mods"), typeof(InjuredPatch)); _injured += value; }
        remove => _injured -= value;
    }
    private static Action<DataUser>? _injured;

    /// <summary>A tournament is over, whoever played in it. FinalList has the teams that won a prize, and Place 1 is the winner.</summary>
    public static event Action<DataTournament>? TournamentFinished
    {
        add { Plugin.Need(Mark("tournament events for mods"), typeof(TournamentFinishedPatch)); _tournamentFinished += value; }
        remove => _tournamentFinished -= value;
    }
    private static Action<DataTournament>? _tournamentFinished;

    /// <summary>Once per series of the player's main team in the open career, skipped, with the quick result, or watched. Not raised for a walkover, a resumed match or
    /// the window before the match. Runs immediately, which can be on the game's day thread. Only update your own records here.</summary>
    public static event Action<DataMatch>? MatchStarting
    {
        add { Plugin.Need(Mark("match events for mods"), typeof(MatchSkippedPatch), typeof(MatchPlayedPatch)); _matchStarting += value; }
        remove => _matchStarting -= value;
    }
    private static Action<DataMatch>? _matchStarting;
    private static volatile ConcurrentDictionary<string, byte>? _starts;

    // The game, or another mod, can work out a day away from the main thread.
    private static readonly ConcurrentQueue<Action> Waiting = new();
    private static (IntPtr Club, IntPtr Teams) _open;

    public static bool IsCareerOpen => _open.Club != IntPtr.Zero;

    /// <summary>
    /// The open career's team list once it is all there, or zero. <see cref="IsCareerOpen"/> stays true while another save loads over it.
    /// </summary>
    internal static IntPtr LoadedTeams => IsCareerOpen && !WorldHandover.InProgress
        && SceneController.Instance?.CurrentState is not (null or GameState.Loading)
        && DataTeams.List is { } teams && teams.Pointer == _open.Teams ? _open.Teams : default;

    /// <summary>Goes up whenever a career is opened or closed.</summary>
    internal static int Career { get; private set; }

    /// <summary>Goes up with every finished match and signing.</summary>
    internal static int Changes { get; private set; }

    // The same career and mod files, with another team. Invalidate same-day squad and match lookups.
    internal static void ChangedClub(DataTeam club)
    {
        _open.Club = club.Pointer;
        Changes++;
        RecentMatches.Forget();
        Skips.Forget();
    }

    internal static void Tick()
    {
        var state = SceneController.Instance?.CurrentState;
        if (state == GameState.Loading) return;
        if (state is GameState.MainMenu or GameState.Intro)
        {
            if (!IsCareerOpen) return;
            _open = default;
            _starts = null;
            Career++;
            Waiting.Clear();
            Skips.Forget();
            GamePages.Forget();
            ModPages.Forget();
            GameParts.Forget();
            TeamButtons.Clear();
            PlayerTabs.Forget();
            TopPlayerEmails.Forget();
            EmailCards.Forget();
            ReportEmails.Forget();
            Statistics.Forget();
            ForgetNumbers();
            return;
        }

        if (state == GameState.Managing && GamePages.IsOpen && GlobalValues.DataTeam is { } club)
        {
            // Opening another save replaces both. Either could change for other reasons.
            var now = (Club: club.Pointer, Teams: DataTeams.List.Pointer);
            if (now.Club != _open.Club && now.Teams != _open.Teams)
            {
                _open = now;
                _starts = new();
                Career++;
                Waiting.Clear();
                Skips.Forget();
                GamePages.Forget();
                EmailCards.Forget();
                ReportEmails.Forget();
                ForgetNumbers(); // Going back to a backup never passes the main menu. Statistics does this itself, as it has to know whether a career was open.
                Raise(CareerOpened, handler => handler());
                return;
            }
        }
        // Anything a handler adds waits for the next frame.
        for (var left = Waiting.Count; left > 0 && Waiting.TryDequeue(out var send); left--) send();
    }

    /// <summary>Lets go of what was worked out or read for a career that is closed. Nobody asks for it again, and it is several megabytes.</summary>
    private static void ForgetNumbers()
    {
        MailPage.Forget();
        MailWindow.Forget();
        RecentMatches.Forget();
        InDepth.Forget();
        PlayerSearch.Forget();
        Seasons.Forget();
        Ratings.Tournament.Forget();
        SquadSeasonPatch.Forget();
        CareerFile.CloseAll();
    }

    internal static void Finished(DataMatch match)
    {
        Changes++;
        if (IsCareerOpen && MatchFinished != null) Waiting.Enqueue(() => Raise(MatchFinished, handler => handler(match)));
    }

    internal static void IsStarting(DataMatch? match)
    {
        // The game sets both flags before saving a watched match. A series can also resume between maps.
        if (_starts is not { } starts || match == null || string.IsNullOrWhiteSpace(match.Id) || match.Type == TypeMatch.TRAINING
            || match.Team1Id != GlobalValues.TeamId && match.Team2Id != GlobalValues.TeamId) return;
        if (!starts.TryAdd(match.Id, 0) || match.IsMatchOver || match.ByTechicalIssue || match.MapStatsIds is { Count: > 0 }) return;
        Raise(_matchStarting, handler => handler(match));
    }

    internal static void Started(Signing signing)
    {
        Changes++;
        People.ContractChanged(signing);
        if (IsCareerOpen && Signed != null) Waiting.Enqueue(() => Raise(Signed, handler => handler(signing)));
        if (IsCareerOpen && ContractStarted != null && SceneController.Instance?.CurrentState == GameState.Managing)
            Raise(ContractStarted, handler => handler(signing));
    }

    internal static void HasLeft(MemberContract contract, string? from, DepartureReason reason)
    {
        // Like the game, which records nothing for someone who had no team.
        if (!IsCareerOpen || _left == null || string.IsNullOrEmpty(from)) return;
        // Without that patch there is no telling a repair during loading from a real departure.
        if (StrandedStaffPatch.Repairing || !Plugin.IsAttached(typeof(StrandedStaffPatch))) return;
        Ui.Safely("a departure event", () =>
        {
            if (contract.ResolveOwner() is not { } person) return;
            var departure = new Departure(person, SignedPatch.Team(from), reason);
            Waiting.Enqueue(() => Raise(_left, handler => handler(departure)));
        });
    }

    internal static void HasListed(DataUser person)
    {
        if (IsCareerOpen && _listed != null) Waiting.Enqueue(() => Raise(_listed, handler => handler(person)));
    }

    internal static void HasRetired(DataPlayer player)
    {
        if (IsCareerOpen && _retired != null) Waiting.Enqueue(() => Raise(_retired, handler => handler(player)));
    }

    internal static void IsInjured(DataUser person)
    {
        if (IsCareerOpen && _injured != null) Waiting.Enqueue(() => Raise(_injured, handler => handler(person)));
    }

    internal static void HasFinished(DataTournament tournament)
    {
        if (IsCareerOpen && _tournamentFinished != null) Waiting.Enqueue(() => Raise(_tournamentFinished, handler => handler(tournament)));
    }

    /// <summary>Runs something on the main thread in the next frame, unless the career is closed by then. Can be called from any thread.</summary>
    internal static void NextFrame(string what, Action run)
    {
        if (IsCareerOpen) Waiting.Enqueue(() => Ui.Safely(what, run));
    }

    internal static void Raise<T>(T? handlers, Action<T> call) where T : Delegate
    {
        if (handlers == null) return;
        foreach (var handler in handlers.GetInvocationList().Cast<T>())
        {
            try { call(handler); }
            catch (Exception e) { Plugin.Logger.LogError($"{handler.Method.DeclaringType?.FullName}: a game event failed. {e}"); }
        }
    }
}

[HarmonyPatch(typeof(MatchesEngine), nameof(MatchesEngine.RecordMatchResults))]
internal static class MatchFinishedPatch
{
    private static void Postfix(DataMatch? match)
    {
        if (match != null) GameEvents.Finished(match);
    }
}

/// <summary>Only the calendar calls this, for a match of the main team that a skip passes.</summary>
[HarmonyPatch(typeof(MatchesEngine), nameof(MatchesEngine.ResolveSeries))]
internal static class MatchSkippedPatch
{
    private static void Prefix(DataMatch? match) => Ui.Safely("the start of a match", () => GameEvents.IsStarting(match));
}

/// <summary>The quick result and a watched match. Both play the current one.</summary>
[HarmonyPatch]
internal static class MatchPlayedPatch
{
    private static System.Collections.Generic.IEnumerable<System.Reflection.MethodBase> TargetMethods() => new System.Reflection.MethodBase[]
    {
        AccessTools.Method(typeof(MatchesEngine), nameof(MatchesEngine.FastSimulation)),
        AccessTools.Method(typeof(PopupStartDebugMatch), nameof(PopupStartDebugMatch.StartSimulation)),
    };

    private static void Prefix() => Ui.Safely("the start of a match", () => GameEvents.IsStarting(GlobalValues.CurrentMatch));
}

[HarmonyPatch(typeof(MemberContract), nameof(MemberContract.NewContract))]
internal static class SignedPatch
{
    private static void Prefix(MemberContract __instance, ContractOffer? offer, out (string Team, DateTime? Start, string? Id)? __state)
    {
        __state = null;
        try
        {
            if (!GameEvents.IsCareerOpen) return;
            var team = offer?.User?.TeamId ?? "";
            __state = (team, null, null);
            if (__instance.IsContract) __state = (team, new DateTime(__instance.StartDate.Ticks).Date, __instance.CurrentOffer?.Id);
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not read the former team for a signing: {e}"); }
    }

    private static void Postfix(ContractOffer? offer, (string Team, DateTime? Start, string? Id)? __state, bool __runOriginal)
    {
        if (!__runOriginal || __state is not { } before || !GameEvents.IsCareerOpen) return;
        Ui.Safely("a signing event", () =>
        {
            if (offer?.User is { } person) GameEvents.Started(new Signing(person, Team(before.Team), Team(person.TeamId), offer)
            {
                PreviousStart = before.Start, PreviousOfferId = before.Id, IsLoanReturn = LoanContractReturnPatch.Returning == person.Pointer
            });
        });
    }

    internal static DataTeam? Team(string? id) => string.IsNullOrEmpty(id) ? null : DataTeams.Get(id);
}

/// <summary>The game notes every departure without a new contract here, in the same step as it takes the person out of the team.</summary>
[HarmonyPatch(typeof(MemberContract), nameof(MemberContract.AddDeparture))]
internal static class LeftPatch
{
    private static void Postfix(MemberContract __instance, string? teamOutputId, DepartureReason reason) => GameEvents.HasLeft(__instance, teamOutputId, reason);
}

/// <summary>Every listing goes through here, whoever makes it. The answer is false for someone who may not be listed or already is.</summary>
[HarmonyPatch(typeof(MarketBook), nameof(MarketBook.List))]
internal static class ListedPatch
{
    private static void Postfix(DataUser? man, bool __result)
    {
        if (__result && man != null) GameEvents.HasListed(man);
    }
}

/// <summary>
/// Loading an older save can release academy staff the club has no room for. That is a repair, not news. Going back to a backup loads it while
/// the career is still open, so checking for an open career isn't enough.
/// </summary>
[HarmonyPatch(typeof(SlotController), nameof(SlotController.ReleaseStrandedAcademyStaff))]
internal static class StrandedStaffPatch
{
    [ThreadStatic] private static int _depth;
    internal static bool Repairing => _depth > 0;

    private static void Prefix(out bool __state) { _depth++; __state = true; }
    private static void Finalizer(bool __state) { if (__state) _depth--; }
}

/// <summary>Every retirement ends up here, and the game may ask again for someone who has already retired.</summary>
[HarmonyPatch(typeof(RetirementRoll), nameof(RetirementRoll.ForceRetire))]
internal static class RetiredPatch
{
    private static void Prefix(DataPlayer? player, out bool __state)
    {
        __state = false;
        try { __state = player is { Retired: false }; }
        catch (Exception e) { Plugin.Logger.LogError($"Could not read retirement status: {e}"); }
    }

    private static void Postfix(DataPlayer? player, bool __state)
    {
        if (!__state) return;
        Ui.Safely("a retirement event", () =>
        {
            if (player is { Retired: true }) GameEvents.HasRetired(player);
        });
    }
}

/// <summary>The daily chance of an injury or illness. The game only takes it for the main team, and InjuryPatch can turn it into a no.</summary>
[HarmonyPatch(typeof(UserEventEngine), nameof(UserEventEngine.TryStartUserClubSpell))]
internal static class InjuredPatch
{
    private static void Postfix(DataUser? user, bool __result)
    {
        if (__result && user != null) GameEvents.IsInjured(user);
    }
}

/// <summary>By now the prizes are paid, and the places, the MVP and the new ranking are known.</summary>
[HarmonyPatch(typeof(DataTournament), nameof(DataTournament.Finish))]
internal static class TournamentFinishedPatch
{
    private static void Prefix(DataTournament __instance, out bool __state)
    {
        __state = false;
        try { __state = __instance.State != TournamentState.Finished; }
        catch (Exception e) { Plugin.Logger.LogError($"Could not read tournament status: {e}"); }
    }

    private static void Postfix(DataTournament __instance, bool __state)
    {
        if (!__state) return;
        Ui.Safely("a tournament finish event", () =>
        {
            if (__instance.State == TournamentState.Finished) GameEvents.HasFinished(__instance);
        });
    }
}
