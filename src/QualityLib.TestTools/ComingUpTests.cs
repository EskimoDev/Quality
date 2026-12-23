using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>The Home panel with everything that runs out. Each date is followed until the game itself settles it.</summary>
internal static class ComingUpTests
{
    private const string Mod = "eskimodev.quality", Title = "Coming Up";

    internal static void Register()
    {
        Tests.BuiltIn("home: coming up, contracts", Mod, ContractEnds, fresh: true, applies: StatsTests.HomeApplies);
        Tests.BuiltIn("home: coming up, loans", Mod, LoansEnd, fresh: true, applies: StatsTests.HomeApplies);
        Tests.BuiltIn("home: coming up, promises", Mod, PromisesRunOut, fresh: true, applies: StatsTests.HomeApplies);
        Tests.BuiltIn("home: coming up, the whole list", Mod, WholeList, fresh: true, applies: StatsTests.HomeApplies);
    }

    private static RectTransform? Find() =>
        Active<RectTransform>().FirstOrDefault(r => r.name == "QualityPanel" && r.GetChild(1).GetComponent<TMP_Text>().text == Title);

    private static RectTransform[] Rows(Component? of) => of == null ? Array.Empty<RectTransform>()
        : of.GetComponentsInChildren<RectTransform>().Where(r => r.name == "Row").OrderByDescending(r => r.position.y).ToArray();

    private static string[] Texts(Component of) => of.GetComponentsInChildren<TMP_Text>().Select(t => t.text).ToArray();

    /// <summary>The days the panel gives for this, or null if it isn't there.</summary>
    internal static string? DaysOf(DataUser person, string what) => Rows(Find()).Select(r => Texts(r))
        .FirstOrDefault(t => t[0] == LinkFormatter.DisplayName(person) && t[1] == what)?[2];

    /// <summary>Leaves Home and comes back, as a player does after changing something elsewhere.</summary>
    internal static IEnumerable<Wait> ReopenHome()
    {
        GamePages.Open("squad");
        yield return PageReady("squad", 0.5f);
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
    }

    internal static IEnumerable<Wait> NextDay()
    {
        // Clearing what holds up the day also drops the promises.
        var promises = DataTalks.Promises.Snapshot();
        Situation.Clear();
        foreach (var promise in promises) DataTalks.Promises.Add(promise);
        foreach (var wait in QualityTests.AdvanceWithoutPause(skip: false)) yield return wait;
        foreach (var wait in ReopenHome()) yield return wait;
    }

    /// <summary>Gives a player at the academy a contract. The test tools fill an empty academy with people who have none.</summary>
    internal static void Hire(DataPlayer player) => ContractEngine.CreateNewContractPlayer(
        new ContractOffer(GlobalValues.CurrentDate, 24, player, GlobalValues.TeamId, 1000, 0, TypeContract.FULLTIME, 0) { ToAcademy = true });

    private static IEnumerable<Wait> ContractEnds()
    {
        const string what = "academy contract ends";
        var academy = Experiments.Academy();
        var player = academy.GetAllPlayers()[0];
        Hire(player);
        Same(academy.Id, player.TeamId, "the player's team");
        player.Contract.EndDate = GlobalValues.CurrentDate.AddDays(3);
        foreach (var wait in ReopenHome()) yield return wait;
        Check(Find() == null, "the panel is there with the option off");

        Set(Mod, "ComingUp", true);
        Same("3 days", DaysOf(player, what), "the days left");
        Set(Mod, "ComingUpContractDays", 2);
        Same(null, DaysOf(player, what), "the days left of a contract that ends later than the panel looks");
        Set(Mod, "ComingUpContractDays", 180);
        Set(Mod, "ComingUpContracts", false);
        Same(null, DaysOf(player, what), "the days left with contracts turned off");
        Set(Mod, "ComingUpContracts", true);

        foreach (var left in new[] { "2 days", "1 day" })
        {
            foreach (var wait in NextDay()) yield return wait;
            Same(academy.Id, player.TeamId, "the player's team before the contract ends");
            Same(left, DaysOf(player, what), "the days left");
        }
        foreach (var wait in NextDay()) yield return wait;
        if (player.TeamId == academy.Id) Same("today", DaysOf(player, what), "a contract the game holds");
        SkipIf(player.TeamId == academy.Id, "the game holds the contract until a tournament is over");
        Same(null, DaysOf(player, what), "the days left after the player has gone");

        Set(Mod, "ComingUp", false);
        Check(Find() == null, "the panel stayed with the option off");
    }

    private static IEnumerable<Wait> LoansEnd()
    {
        var club = GlobalValues.DataTeam;
        var player = club.GetAllPlayers().Snapshot().Last(p => !ContractEngine.IsOnLoan(p));
        var borrower = Experiments.Rivals().First();
        var guest = Experiments.Players().First(p => p.TeamId != borrower.Id && !ContractEngine.IsOnLoan(p));
        var owner = DataTeams.Get(guest.TeamId);
        Lend(player, club, borrower);
        Lend(guest, owner, club);
        Same((borrower.Id, club.Id), (player.TeamId, guest.TeamId), "where the two are on loan");
        player.Contract.EndDate = GlobalValues.CurrentDate.AddDays(2);
        guest.Contract.EndDate = GlobalValues.CurrentDate.AddDays(4);
        var (back, returns) = ($"back from {borrower.Name}", $"returns to {owner.Name}");

        foreach (var wait in ReopenHome()) yield return wait;
        Check(Find() == null, "the panel is there with the option off");
        Set(Mod, "ComingUp", true);
        Same(("2 days", "4 days"), (DaysOf(player, back), DaysOf(guest, returns)), "the days left of both loans");
        foreach (var wait in NextDay()) yield return wait;
        Same(("1 day", "3 days"), (DaysOf(player, back), DaysOf(guest, returns)), "the days left of both loans");

        foreach (var wait in NextDay()) yield return wait;
        SkipIf(player.TeamId == borrower.Id, "the game holds the loan until a tournament is over");
        Same(club.Id, player.TeamId, "the player's team after the loan");
        Same((null, "2 days"), (DaysOf(player, back), DaysOf(guest, returns)), "the days left after one loan has ended");

        foreach (var wait in NextDay()) yield return wait;
        foreach (var wait in NextDay()) yield return wait;
        SkipIf(guest.TeamId == club.Id, "the game holds the loan until a tournament is over");
        Same(null, DaysOf(guest, returns), "the days left after the other loan has ended");
    }

    internal static void Lend(DataPlayer who, DataTeam from, DataTeam to) => ContractEngine.CreateNewContractPlayer(
        new ContractOffer(GlobalValues.CurrentDate, 6, who, to.Id, 5000, 0, TypeContract.LOAN, 6) { TeamOutput = from.Id });

    private static IEnumerable<Wait> PromisesRunOut()
    {
        const string what = "promise runs out";
        var club = GlobalValues.DataTeam;
        var players = club.GetAllPlayers().Snapshot().Where(p => !ContractEngine.IsOnLoan(p)).Take(2).ToList();
        var (kept, broken) = (players[0], players[1]);
        var due = new DateTime(Promise(kept).FinishDate.Ticks).Date; // The game's own deadline.
        Promise(broken).FinishDate = GlobalValues.CurrentDate.AddDays(2);

        foreach (var wait in ReopenHome()) yield return wait;
        Check(Find() == null, "the panel is there with the option off");
        // Only the promises, so that others can't push them off the panel.
        Set(Mod, "ComingUpContracts", false);
        Set(Mod, "ComingUpLoans", false);
        Set(Mod, "ComingUpTournaments", false);
        Set(Mod, "ComingUpDays", 365);
        Set(Mod, "ComingUp", true);
        Same((Left(), "2 days"), (DaysOf(kept, what), DaysOf(broken, what)), "the days left of both promises");
        foreach (var wait in NextDay()) yield return wait;
        Same((Left(), "1 day"), (DaysOf(kept, what), DaysOf(broken, what)), "the days left of both promises");

        // Renewing the contract keeps the first promise. The second one's day has come.
        ContractEngine.CreateNewContractPlayer(new ContractOffer(GlobalValues.CurrentDate, 24, kept, club.Id, 9000, 0, TypeContract.FULLTIME, 0));
        foreach (var wait in NextDay()) yield return wait;
        Check(!DataTalks.HasPromiseFromUser(kept.Id), "the game didn't count the renewal");
        Check(!DataTalks.HasPromiseFromUser(broken.Id), "the game didn't break the promise on its last day");
        Same((null, null), (DaysOf(kept, what), DaysOf(broken, what)), "the days left of settled promises");

        string Left()
        {
            var days = (due - new DateTime(GlobalValues.CurrentDate.Ticks).Date).Days;
            return days == 1 ? "1 day" : $"{days} days";
        }
    }

    /// <summary>Made by the game, from an answer in Talk.</summary>
    internal static DataTalkPromise Promise(DataPlayer player)
    {
        player.Contract.StartDate = GlobalValues.CurrentDate.AddDays(-30);
        DataFinances.WageBudget = 10_000_000;
        TalkEventEngine.Instance.CreateDialogBySubject(DialogSubject.contract_renewal, player, "");
        Set(Mod, "RenewalRequests", "Agree");
        Check(!Situation.DayIsHeld(), "the request wasn't answered");
        Set(Mod, "RenewalRequests", "AskMe");
        return DataTalks.Promises.Snapshot().Single(p => p.AuthorId == player.Id);
    }

    private static IEnumerable<Wait> WholeList()
    {
        foreach (var player in Experiments.Academy().GetAllPlayers().Snapshot()) Hire(player);
        var club = GlobalValues.DataTeam;
        var people = club.GetAllMembers().Snapshot().Concat(club.GetAcademyTeam().GetAllMembers().Snapshot())
            .Where(p => p.Contract is { IsContract: true, TypeContract: TypeContract.FULLTIME } && p.TryCast<DataStaff>()?.Role != StaffRole.CEO).ToList();
        SkipIf(people.All(p => p.TryCast<DataStaff>() == null), "the club has no staff besides the CEO");
        foreach (var person in people) person.Contract.EndDate = GlobalValues.CurrentDate.AddDays(20);
        // One of each kind on top, to see where a click goes.
        var (staff, first) = (people.First(p => p.TryCast<DataStaff>() != null), people.First(p => p.TryCast<DataPlayer>() != null));
        staff.Contract.EndDate = GlobalValues.CurrentDate.AddDays(5);
        first.Contract.EndDate = GlobalValues.CurrentDate.AddDays(6);

        foreach (var wait in ReopenHome()) yield return wait;
        Set(Mod, "ComingUpLoans", false);
        Set(Mod, "ComingUpPromises", false);
        Set(Mod, "ComingUpTournaments", false);
        Set(Mod, "ComingUp", true);
        Same(6, Rows(Find()).Length, "rows on the panel");
        Same($"{LinkFormatter.DisplayName(staff)}, {LinkFormatter.DisplayName(first)}", string.Join(", ", Rows(Find()).Take(2).Select(r => Texts(r)[0])), "who comes first");
        Rows(Find())[0].GetComponent<Button>().onClick.Invoke();
        yield return Wait.Until(() => Active<Staff>().Length > 0, "the staff member's page after a click", 10f);
        foreach (var wait in ReopenHome()) yield return wait;

        var more = $"and {people.Count - 6} more";
        var button = Find()!.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == more) ?? throw new TestFailed($"there is no button \"{more}\"");
        button.onClick.Invoke();
        yield return Wait.Until(() => ModMenu.IsOpen, "the window after a click", 10f);
        Same(people.Count, Rows(Overlay.Root).Length, "rows in the window");
        Rows(Overlay.Root)[1].GetComponent<Button>().onClick.Invoke();
        yield return Wait.Until(() => Active<Player>().Any(p => p._player?.Id == first.Id), "the player's page after a click in the window", 10f);
        Check(!ModMenu.IsOpen, "the window stayed open");
    }
}
