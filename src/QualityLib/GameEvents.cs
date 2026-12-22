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
}

/// <summary>
/// Tells mods what has happened in the game. Events arrive on the next frame, when the game has finished with them, so it is safe to change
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

    // The game, or another mod, can work out a day away from the main thread.
    private static readonly ConcurrentQueue<Action> Waiting = new();
    private static (IntPtr Club, IntPtr Teams) _open;

    internal static bool IsCareerOpen => _open.Club != IntPtr.Zero;

    /// <summary>Goes up whenever a career is opened or closed.</summary>
    internal static int Career { get; private set; }

    /// <summary>Goes up with every finished match and signing.</summary>
    internal static int Changes { get; private set; }

    internal static void Tick()
    {
        var state = SceneController.Instance?.CurrentState;
        if (state is GameState.MainMenu or GameState.Intro)
        {
            if (!IsCareerOpen) return;
            _open = default;
            Career++;
            Waiting.Clear();
            Skips.Forget();
            return;
        }

        if (state == GameState.Managing && GamePages.IsOpen && GlobalValues.DataTeam is { } club)
        {
            // Opening another save replaces both. Either could change for other reasons.
            var now = (Club: club.Pointer, Teams: DataTeams.List.Pointer);
            if (now.Club != _open.Club && now.Teams != _open.Teams)
            {
                _open = now;
                Career++;
                Waiting.Clear();
                Skips.Forget();
                Raise(CareerOpened, handler => handler());
                return;
            }
        }
        // Anything a handler adds waits for the next frame.
        for (var left = Waiting.Count; left > 0 && Waiting.TryDequeue(out var send); left--) send();
    }

    internal static void Finished(DataMatch match)
    {
        Changes++;
        if (IsCareerOpen && MatchFinished != null) Waiting.Enqueue(() => Raise(MatchFinished, handler => handler(match)));
    }

    internal static void Started(Signing signing)
    {
        Changes++;
        People.ContractChanged(signing);
        if (IsCareerOpen && Signed != null) Waiting.Enqueue(() => Raise(Signed, handler => handler(signing)));
    }

    private static void Raise<T>(T? handlers, Action<T> call) where T : Delegate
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

[HarmonyPatch(typeof(MemberContract), nameof(MemberContract.NewContract))]
internal static class SignedPatch
{
    private static void Prefix(ContractOffer? offer, out string? __state) => __state = GameEvents.IsCareerOpen ? offer?.User?.TeamId : null;

    private static void Postfix(ContractOffer? offer, string? __state)
    {
        if (!GameEvents.IsCareerOpen || offer?.User is not { } person) return;
        GameEvents.Started(new Signing(person, Team(__state), Team(person.TeamId), offer));
    }

    private static DataTeam? Team(string? id) => string.IsNullOrEmpty(id) ? null : DataTeams.Get(id);
}
