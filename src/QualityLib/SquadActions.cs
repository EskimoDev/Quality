using System;
using System.Collections.Generic;
using System.Linq;

namespace QualityLib;

/// <summary>What the player can do with someone on Squad.</summary>
public enum SquadStep
{
    /// <summary>From the five to the bench.</summary>
    Bench,
    /// <summary>From the bench to the five.</summary>
    Start,
    /// <summary>From the academy to the bench of the main team.</summary>
    CallUp,
    /// <summary>From the main team to the academy.</summary>
    ToAcademy,
    /// <summary>Makes them the in-game leader.</summary>
    MakeIgl,
    /// <summary>Opens the game's window for a contract offer.</summary>
    ContractTalks,
    /// <summary>Opens the game's window for the transfer list.</summary>
    TransferList,
    /// <summary>Opens the game's question before a release.</summary>
    Release,
    /// <summary>In place of <see cref="Release"/> for someone on loan: opens the game's question before they go back.</summary>
    EndLoan,
}

/// <summary>One thing the player can do with someone on Squad. Get them from <see cref="SquadActions.For"/>.</summary>
public sealed class SquadAction
{
    private readonly Action _run;

    internal SquadAction(SquadStep move, string? whyNot, Action run) => (Move, WhyNot, _run) = (move, whyNot, run);

    public SquadStep Move { get; }

    /// <summary>
    /// Why it can't be done now, in the player's language, or null. The game has a few more reasons, such as a LAN tournament that holds the squad.
    /// Those it tells the player itself, after <see cref="Run"/>.
    /// </summary>
    public string? WhyNot { get; }

    /// <summary>
    /// Does it the way a click on the game's own button does, with every question, refusal and hook that belongs to that. So it can end with
    /// nothing done, or be done only once the player has said yes.
    /// </summary>
    public void Run()
    {
        if (WhyNot != null) return;
        _run();
        GameParts.Refresh(GamePart.Squad); // The game doesn't fill its page again after a new leader.
    }
}

/// <summary>
/// The moves on the game's Squad page, for a page of your own in its place. See <see cref="GamePart.Squad"/>. Everything goes through the buttons
/// of the game's page behind it, so nothing here changes a list by itself.
/// </summary>
public static class SquadActions
{
    private const int Starters = 5, Places = 10;

    /// <summary>
    /// What can be done with this player from where they are now, in the order of <see cref="SquadStep"/>. Empty if Squad isn't open, if they
    /// aren't on it, or if it shows another club.
    /// </summary>
    public static IReadOnlyList<SquadAction> For(DataPlayer player)
    {
        var actions = new List<SquadAction>();
        if (Page() is not { } page || CardOf(page, player.Id) is not { _isOurTeam: true }) return actions;
        var team = page._team;
        var (id, from, career) = (player.Id, player.TeamId, GameEvents.Career);
        if (player.TeamId != team.Id) Add(SquadStep.CallUp, HasNoPlace(team) ? T("The main team has no free place.") : null, card => card.ClickAdd());
        else
        {
            var starters = team.GetMainSquadPlayers().Snapshot();
            var starts = starters.Any(p => p.Id == id);
            if (starts) Add(SquadStep.Bench, null, card => card.ClickRemove());
            else Add(SquadStep.Start, starters.Count >= Starters ? T("The team already has five starters. Bench someone first.") : null, card => card.ClickAdd());
            if (!team.IsAcademy && team.GetAcademyTeam() is { } academy) Add(SquadStep.ToAcademy, WhyNoAcademy(player, academy), card => card.ClickAddToAcademy());
            Add(SquadStep.MakeIgl, player.IsIGL ? T("Already the in-game leader.") : starts ? null : T("Only a starter can be the in-game leader."), card => card.SetIGL());
        }

        // The menu on a right-click knows when these can't be done, and why.
        foreach (var item in UserContextMenuBuilder.BuildItems(player).Snapshot())
        {
            SquadStep? move = item.Label switch
            {
                "Contract" => SquadStep.ContractTalks, "Sell" => SquadStep.TransferList, "Fire" => SquadStep.Release, "Contract_ReturnLoanee" => SquadStep.EndLoan, _ => null,
            };
            if (move is { } known) actions.Add(new(known, item.Enabled ? null : Hint(item), () => Choose(item.Label)));
        }
        return actions.OrderBy(a => a.Move).ToList();

        void Add(SquadStep move, string? whyNot, Action<PlayerSquadCard> click) => actions.Add(new(move, whyNot, () =>
        {
            // Found again, as the game can have filled its cards with others since.
            if (IsStillThere() && CardOf(Page()!, id) is { _isOurTeam: true } card) click(card);
            else Plugin.Logger.LogWarning($"Squad: {move} was not possible, as the player's card is gone.");
        }));

        void Choose(string label)
        {
            // The menu of now, as the first one can be from before a deal.
            if (IsStillThere() && DataPlayers.Get(id) is { } now && UserContextMenuBuilder.BuildItems(now).Snapshot().Find(i => i.Label == label) is { Enabled: true } item) item.OnClick?.Invoke();
        }

        bool IsStillThere() => GameEvents.Career == career && Page()?._team?.Id == team.Id && DataPlayers.Get(id)?.TeamId == from;
    }

    /// <summary>
    /// Why these two can't change places now, in the player's language, or null. It works for a starter and someone on the bench of the same
    /// team, in any order.
    /// </summary>
    public static string? WhyNoSwap(DataPlayer one, DataPlayer other)
    {
        if (Page() is not { } page || PairOf(page, one, other) is not { } pair) return T("Only a starter and someone on the bench of the same team can change places.");
        // The game asks before it calls someone back, and nobody should sit on the bench while it waits for the answer.
        if (pair.Leaves.PhysicalStatus?.CurrentStatus == PhysicalStatusType.Vacation) return T($"{pair.Leaves.Nick} is on vacation. Bench them on their own.");
        return pair.Enters.PhysicalStatus?.CurrentStatus == PhysicalStatusType.Vacation
            ? T($"{pair.Enters.Nick} is on vacation. To call them back, bench a starter first and then make them a starter.") : null;
    }

    /// <summary>
    /// Puts the starter on the bench and the other one in their place, the way clicks on the game's own buttons do. It doesn't ask, so ask the
    /// player first. If the game refuses the second step, the first player starts again.
    /// </summary>
    /// <returns>Whether they have changed places.</returns>
    public static bool Swap(DataPlayer one, DataPlayer other)
    {
        if (WhyNoSwap(one, other) != null || Page() is not { } page || PairOf(page, one, other) is not { } pair) return false;
        var (team, wasIgl) = (page._team, pair.Leaves.IsIGL);
        Click(pair.Leaves, card => card.ClickRemove());
        if (!Starts(team, pair.Leaves)) Click(pair.Enters, card => card.ClickAdd());
        var isDone = Starts(team, pair.Enters);
        if (!isDone && !Starts(team, pair.Leaves))
        {
            // Straight back to how it was, without the questions that belong to a new decision.
            team.AddPlayerToMainSquad(pair.Leaves.Id);
            if (wasIgl && !pair.Leaves.IsIGL) team.SetIGL(pair.Leaves.Id);
            page.Renew();
            Plugin.Logger.LogWarning(Starts(team, pair.Leaves) ? "Squad: a swap was refused, so the first player starts again." : "Squad: a swap was refused, and the first player couldn't be put back.");
        }
        GameParts.Refresh(GamePart.Squad);
        return isDone;

        static void Click(DataPlayer player, Action<PlayerSquadCard> click)
        {
            try
            {
                // Found again each time, as the game fills its cards after every move.
                if (Page() is { } now && CardOf(now, player.Id) is { } card) click(card);
            }
            catch (Exception e) { Plugin.Logger.LogError($"Squad: a step of a swap failed: {e}"); }
        }
    }

    private static bool Starts(DataTeam team, DataPlayer player) => team.GetMainSquadPlayers().Snapshot().Any(p => p.Id == player.Id);

    private static (DataPlayer Leaves, DataPlayer Enters)? PairOf(SquadWindow page, DataPlayer one, DataPlayer other)
    {
        var team = page._team;
        if (one.TeamId != team.Id || other.TeamId != team.Id || CardOf(page, one.Id) is not { _isOurTeam: true } || CardOf(page, other.Id) is not { _isOurTeam: true }) return null;
        var starts = Starts(team, one);
        if (starts == Starts(team, other)) return null;
        return starts ? (one, other) : (other, one);
    }

    private static SquadWindow? Page() => MainWindows._instance is { } windows && windows != null && windows._currentWindow is { } current && current != null
        && current.TryCast<SquadWindow>() is { _team: not null } page ? page : null;

    private static PlayerSquadCard? CardOf(SquadWindow page, string id) =>
        page.GetComponentsInChildren<PlayerSquadCard>(true).FirstOrDefault(card => card._player?.Id == id && card.gameObject.activeSelf && card._content != null && card._content.activeSelf);

    /// <summary>The game counts players who have agreed to come, too.</summary>
    private static bool HasNoPlace(DataTeam team) => team.FullSquad.Count + AiMarketRules.CountPendingIncomingTransfers(team) >= Places;

    private static string? WhyNoAcademy(DataPlayer player, DataTeam academy) =>
        PlayerSquadCard.CanSendToAcademy(player, academy, true) ? null
        : HasNoPlace(academy) ? T("The academy has no free place.") : T("Too old for the academy.");

    /// <summary>Why an entry of the menu on a right-click is grey.</summary>
    internal static string Hint(UserContextMenuItem item) =>
        string.IsNullOrEmpty(item.DisabledHint) ? T("The game doesn't allow this now.") : UserContextMenuBuilder.Localize(item.DisabledHint, item.DisabledHintArgs);
}
