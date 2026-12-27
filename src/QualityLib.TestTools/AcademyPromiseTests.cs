using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Clicks the academy button on the squad cards of players with and without a promise, and follows where they end up.</summary>
internal static class AcademyPromiseTests
{
    private const string Mod = "eskimodev.quality"; // Its automatic answer makes the promises.

    internal static void Register()
    {
        BuiltIn("native: promises are asked about before an academy move", Mod, () => LoanContractDateTests.WithCleanCareer(Asked), fresh: true);
        BuiltIn("native: promises don't hold up other academy moves", Mod, () => LoanContractDateTests.WithCleanCareer(NotAsked), fresh: true);
    }

    private static PopupYesNo Question => PopupCreator.Instance._popupYesNo;
    private static bool IsAsked => Question.gameObject.activeInHierarchy;

    private static IEnumerable<Wait> Asked()
    {
        var players = Prepare(2);
        var (healthy, away) = (players[0], players[1]);
        var promises = players.Select(ComingUpTests.Promise).ToList();
        away.PhysicalStatus.CurrentStatus = PhysicalStatusType.Vacation;
        try
        {
            foreach (var wait in OpenSquad()) yield return wait;
            foreach (var (player, promise) in players.Zip(promises))
            {
                Click(player);
                Check(IsAsked, "the game didn't ask before the move");
                var text = Question._description.text;
                Check(text.Contains(LinkFormatter.DisplayName(player)), $"the question doesn't name the player: {text}");
                Check(text.Contains(PromiseExtention.GetDescription(promise)), $"the question doesn't say what was promised: {text}");
                Check(text.Contains(Translations.Date(new DateTime(promise.FinishDate.Ticks), "d MMM yyyy")), $"the question doesn't say until when: {text}");

                Question.Close();
                yield return Wait.Pause(0.1f);
                Same(GlobalValues.TeamId, player.TeamId, "the player's team after No");
                Check(DataTalks.HasPromiseFromUser(player.Id), "the promise was gone after No");

                Click(player);
                Check(IsAsked, "the game didn't ask again on the next click");
                Question.ClickButtonYes();
                if (player == away)
                {
                    Check(IsAsked && Question._description.text != text, "the game's own question about the holiday didn't come");
                    Same(GlobalValues.TeamId, player.TeamId, "the player's team before the answer about the holiday");
                    Question.ClickButtonYes();
                }
                Settle(player);
                Check(!DataTalks.HasPromiseFromUser(player.Id), "the game kept the promise, so there is nothing to ask about any more");
                yield return Wait.Pause(0.1f);
            }
        }
        finally { CloseWindows(); }
    }

    private static IEnumerable<Wait> NotAsked()
    {
        var players = Prepare(3);
        var (plain, moved, off) = (players[0], players[1], players[2]);
        ComingUpTests.Promise(moved);
        ComingUpTests.Promise(off);
        var enabled = AcademyPromises.Enabled;
        try
        {
            foreach (var wait in OpenSquad()) yield return wait;
            Click(plain);
            Settle(plain);
            yield return Wait.Pause(0.1f);

            Card(moved).MovePlayerToAcademy(); // As another mod would.
            Settle(moved);
            yield return Wait.Pause(0.1f);

            AcademyPromises.Enabled = false;
            Click(off);
            Settle(off);
            Check(!DataTalks.HasPromiseFromUser(off.Id), "the game kept the promise, so the fix isn't needed any more");
        }
        finally
        {
            AcademyPromises.Enabled = enabled;
            CloseWindows();
        }
    }

    /// <summary>Healthy players of the main team, young enough for the academy.</summary>
    internal static List<DataPlayer> Prepare(int count)
    {
        var (club, academy) = (GlobalValues.DataTeam, Experiments.Academy());
        SkipIf(academy.FullSquad.Count + count > 10, "the academy has no room");
        SkipIf(PlayerSquadCard.RefuseIfLanHolds(club, academy), "a LAN tournament holds the squad");
        var players = club.GetAllPlayers().Snapshot().Where(p => !ContractEngine.IsOnLoan(p)).Take(count).ToList();
        Same(count, players.Count, "players to move");
        foreach (var player in players)
        {
            player.BirthDate = GlobalValues.CurrentDate.AddMonths(-240);
            player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        }
        return players;
    }

    internal static IEnumerable<Wait> OpenSquad()
    {
        GamePages.Open("squad");
        yield return PageReady("squad", 0.5f);
        Active<SquadWindow>().First().Renew();
    }

    // A card without a player keeps the last one it had.
    internal static PlayerSquadCard Card(DataPlayer player) =>
        Active<PlayerSquadCard>().FirstOrDefault(c => c._content.activeSelf && c._addToAcademy.activeSelf && c._player?.Id == player.Id)
        ?? throw new TestFailed($"{player.Nick} has no card with an academy button");

    private static void Click(DataPlayer player) =>
        (Card(player)._addToAcademy.GetComponentInChildren<Button>(true) ?? throw new TestFailed("the academy button isn't a button")).onClick.Invoke();

    internal static void Settle(DataPlayer player)
    {
        Check(!IsAsked, "there was a question too many");
        if (CoreBreakWarning.IsOpen) CoreBreakWarning.Confirm(); // The game's own warning about ranking points.
        Same(GlobalValues.DataTeam.GetAcademyTeam().Id, player.TeamId, "the player's team after the move");
    }

    private static void CloseWindows()
    {
        Question.Close();
        if (CoreBreakWarning.IsOpen) CoreBreakWarning.Close();
    }
}
