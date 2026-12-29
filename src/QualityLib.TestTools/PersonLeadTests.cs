using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PersonMatterTests;
using static QualityLib.TestTools.PersonRoleTests;
using static QualityLib.TestTools.PersonTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>QP Personality: how an agreement about a role begins and ends, by the team, the wage and the letters in the game.</summary>
internal static class PersonLeadTests
{
    private const string Mod = PlusTests.Mod, Store = "PersonCharacter";

    internal static void Register()
    {
        Test("the leader's contract starts while the day is worked out", DuringDay);
        Test("the first day of the leader's contract in the game", RealDay);
        Test("an ordinary offer after the leader's window was closed", Closed);
        Test("the game's promises before the leader's offer", Promises);
        Test("a full academy team on the leader's first day", Full);
        Test("a renewal while the leader waits", RenewedWaiting);
        Test("the leader waits over a save and nine weeks off", WaitsOverSave);
        Test("a leader who can't move for 8 weeks", Overdue);
        Test("a leader brought back to the main team", BroughtBack);
        Test("a leader brought back with five promised starts", BroughtBackFull);
        Test("a leader renewed at the academy and brought back", RenewedThere);
        foreach (var what in new[] { "loaned", "released", "expired", "retired" }) Test($"another leader after one {what}", () => Gone(what));
        Test("stepping back without a promise", StepWithout);
        Test("stepping back, then five promised starts and a waiting bid", StepFull);
        foreach (var what in new[] { "loaned", "academy", "older" }) Test($"stepping back for a talent {what}", () => StepKept(what));
        Test("a cover as IGL with the part off for a while", CoverOff);
        Test("a cover as IGL with nobody willing", NobodyWilling);
        Test("only the leader may join the academy", MayJoin);
        Test("who has roles", WhoHasRoles);
        Test("a leader in an academy match and a new season", Season);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("person: " + name, Mod, () => Run(run), opens: true);

        static IEnumerable<Wait> Run(Func<IEnumerable<Wait>> run)
        {
            Set(Mod, "OfferPage", false); // These look at the game's contract window.
            foreach (var wait in Fresh(null)) yield return wait;
            foreach (var wait in LoanContractDateTests.WithCleanCareer(run)) yield return wait;
        }
    }

    private static string Academy => GlobalValues.DataTeam.GetAcademyTeam().Id;
    private static int Notices(DataPlayer player) => PlusPlaceTests.Mails(player.Nick + NoticeMail);
    private static int Letters => PlusPlaceTests.Mails(RoleMail);

    /// <summary>Someone who would lead the academy team.</summary>
    /// <param name="place">Promised in the contract they have now, or null.</param>
    private static DataPlayer Willing(string? place = null)
    {
        var player = Veterans()[0];
        Enable();
        Lean(player, 3, 1);
        if (place == null) return player;
        PlusOfferTests.On(PlusPlaceTests.Places);
        Give(player, place);
        PastMatches();
        return player;
    }

    private static void Give(DataPlayer player, string place)
    {
        PlusTests.Add(player);
        var terms = PlusTests.Terms(player)!;
        HarmonyLib.AccessTools.Method(terms.GetType(), "Take").Invoke(terms, new[] { PlusPlaceTests.Promised(place, place, 0d) });
    }

    // The matches the career really played would count too.
    private static void PastMatches()
    {
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(3);
        DayAdvance.HasBegun();
    }

    private static void BringBack(DataPlayer player)
    {
        Same(SquadCardAddResult.PromotedToFirstTeam, PlayerSquadCard.TryAdd(GlobalValues.TeamId, player), "the call to the main team");
        Same(GlobalValues.TeamId, player.TeamId, "the team after the call");
    }

    // The first day

    private static IEnumerable<Wait> DuringDay()
    {
        var player = Willing();
        var offer = Agreed(player);
        var calendar = CalendarController.Instance;
        calendar._dayInProgress = true;
        try
        {
            Begin(offer);
            yield return Wait.Pause(.3f);
            Same(GlobalValues.TeamId, player.TeamId, "the team while the day is worked out");
        }
        finally { calendar._dayInProgress = false; }
        DayAdvance.HasBegun();
        Same(Academy, player.TeamId, "the team after the day");
    }

    private static IEnumerable<Wait> RealDay()
    {
        var player = Willing();
        var wage = (int)Math.Ceiling(player.Salary * .9m);
        var offer = Agreed(player);
        offer.TransferDate = GlobalValues.CurrentDate.AddDays(1);
        if (!DataOffers.ContractTransfers.Contains(offer)) ContractEngine.Instance.AddToTransfer(offer);
        Check(DataOffers.ContractTransfers.Contains(offer), "the game didn't book the contract");
        var tomorrow = new DateTime(GlobalValues.CurrentDate.Ticks).Date.AddDays(1);
        DataTalks.Promises.Clear(); // NextDay puts back promises whose talks it ended, and the game can fail on those.
        foreach (var wait in ComingUpTests.NextDay()) yield return wait;
        Same(tomorrow, new DateTime(GlobalValues.CurrentDate.Ticks).Date, "the first day");
        SkipIf(offer._isActiveNegolations, "the game holds the contract until a tournament is over");
        SkipIf(PlayerSquadCard.RefuseIfLanHolds(GlobalValues.DataTeam, GlobalValues.DataTeam.GetAcademyTeam()), "a LAN tournament holds the squad");
        Same(wage, player.Salary, "the wage after the first day");
        Same(Academy, player.TeamId, "the team after the first day");
        Check(!GlobalValues.DataTeam.FullSquad.Contains(player.Id), "the player is in both teams");
        PlusPlaceTests.Days(1); // A second real day in a row makes the game log an error in its talks, also without this.
        Same(Academy, player.TeamId, "the team a day later");
    }

    private static IEnumerable<Wait> Closed()
    {
        var player = Willing();
        DataFinances.WageBudget = 10_000_000;
        Check(Opens(player), "the leader's window didn't open"); // And closes it unsent.
        var offer = PlusOfferTests.Offer(player, player.ComputeWage(GlobalValues.TeamId, false) * 80 / 100) ?? throw new TestFailed("the game made no offer");
        ContractEngine.Instance.CreateSigningContractEmail(offer);
        var reply = Offers.Pending.FirstOrDefault(o => o.Kind == OfferKind.Haggling && o.Offer.Id == offer.Id && o.Offer.CounterOffer > 0);
        SkipIf(reply == null, "the player didn't name a wage");
        reply!.Email.Content.Actions.Confirm();
        yield return Wait.Until(() => Window.gameObject.activeInHierarchy, "the contract window for the reply", 5f);
        yield return Wait.Pause(.3f);
        Window._wageTxt.text = $"{3 * reply.Offer.CounterOffer}";
        Window.CreateOffer();
        var sent = DataOffers.ContractOffers.Snapshot().Single(o => o.UserId == player.Id && o._isActiveNegolations);
        ContractEngine.Instance.CreateSigningContractEmail(sent);
        Check(PlusPlaceTests.IsAgreed(sent), "three times the wage wasn't enough");
        Begin(sent);
        yield return Wait.Pause(.3f);
        PlusPlaceTests.Days(2);
        Same(GlobalValues.TeamId, player.TeamId, "the team after an ordinary renewal");
    }

    private static IEnumerable<Wait> Promises()
    {
        var player = Willing();
        var promise = ComingUpTests.Promise(player);
        try
        {
            Ask(Store, "OfferLead", player);
            Check(IsAsked && !Window.gameObject.activeSelf, "the offer opened without a question");
            Check(Question._description.text.Contains(PromiseExtention.GetDescription(promise)), "the question doesn't say what was promised");
            Question.Close();
            yield return Wait.Pause(.2f);
            Check(!Window.gameObject.activeSelf && DataTalks.HasPromiseFromUser(player.Id), "No opened the offer or ended the promise");
            Ask(Store, "OfferLead", player);
            Question.ClickButtonYes();
            yield return Wait.Pause(.2f);
            Check(Window.gameObject.activeSelf, "Yes didn't open the offer");
            Check(DataTalks.HasPromiseFromUser(player.Id), "opening the offer ended the promise");
            Window.gameObject.SetActive(false);
            Set(Mod, "QPPersonality", false);
            Ask(Store, "OfferLead", player);
            Check(!IsAsked && !Window.gameObject.activeSelf, "a question with the part off");
        }
        finally
        {
            Question.gameObject.SetActive(false);
            Window.gameObject.SetActive(false);
        }
    }

    // While the move waits

    private static IEnumerable<Wait> Full()
    {
        var player = Willing();
        var offer = Agreed(player);
        var academy = GlobalValues.DataTeam.GetAcademyTeam();
        foreach (var free in DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot()
                     .Where(p => string.IsNullOrEmpty(p.TeamId) && !p.Retired).Take(10 - academy.FullSquad.Count)) academy.AddUser(free);
        Same(10, academy.FullSquad.Count, "players at the academy");
        Begin(offer);
        yield return Wait.Pause(.3f);
        PlusPlaceTests.Days(3);
        Same(GlobalValues.TeamId, player.TeamId, "the team while the academy is full");
        academy.RemoveUser(academy.GetAllPlayers().Snapshot().Last());
        PlusPlaceTests.Days(1);
        Same(academy.Id, player.TeamId, "the team once there is room");
    }

    /// <summary>The contract has begun, but the player is on holiday.</summary>
    private static void BeginAway(DataPlayer player, ContractOffer offer)
    {
        player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Vacation;
        Begin(offer);
    }

    private static IEnumerable<Wait> RenewedWaiting()
    {
        var player = Willing();
        BeginAway(player, Agreed(player));
        yield return Wait.Pause(.3f);
        PlusPlaceTests.Days(1);
        ContractEngine.CreateNewContractPlayer(PlusTests.Offer(player, GlobalValues.TeamId));
        yield return Wait.Pause(.3f);
        player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        PlusPlaceTests.Days(60);
        Same(GlobalValues.TeamId, player.TeamId, "the team after a newer contract");
        Same(9000, player.Salary, "the wage of the newer contract");
    }

    private static IEnumerable<Wait> WaitsOverSave()
    {
        var player = Willing();
        var id = player.Id;
        BeginAway(player, Agreed(player));
        yield return Wait.Pause(.3f);
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        player = DataPlayers.Get(id);
        var wage = player.Salary;
        Set(Mod, "QPPersonality", false);
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(63);
        player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        DayAdvance.HasBegun();
        Same(GlobalValues.TeamId, player.TeamId, "a move with the part off");
        Enable();
        PlusPlaceTests.Days(1);
        Same(Academy, player.TeamId, "the team after the save and the pause");
        Same(wage, player.Salary, "the wage after the save and the pause");
    }

    // The end of the agreement

    private static IEnumerable<Wait> Overdue()
    {
        var player = Willing();
        var wage = player.Salary;
        BeginAway(player, Agreed(player));
        yield return Wait.Pause(.3f);
        var letters = Letters;
        PlusPlaceTests.Days(56);
        Check(player.Salary < wage, "the wage came back within 8 weeks");
        Same(letters, Letters, "letters within 8 weeks");
        PlusPlaceTests.Days(1);
        Same((wage, letters + 1), (player.Salary, Letters), "the wage and the letters after 8 weeks");
        player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        PlusPlaceTests.Days(3);
        Same(GlobalValues.TeamId, player.TeamId, "a move after the agreement ended");
        Same(letters + 1, Letters, "one letter only");
    }

    private static IEnumerable<Wait> BroughtBack()
    {
        var player = Willing("Starter");
        var wage = player.Salary;
        var offer = Agreed(player);
        yield return Wait.Pause(.5f); // The page of QP Contracts closes.
        Begin(offer);
        yield return Wait.Pause(.3f);
        Same(Academy, player.TeamId, "the leader's team");
        Check(player.Salary < wage, "the leader's wage isn't lower, so this proves nothing");
        PlusPlaceTests.Days(3);
        var (letters, notices) = (Letters, Notices(player));
        BringBack(player);
        PlusPlaceTests.Days(1);
        Same((wage, letters + 1), (player.Salary, Letters), "the wage and the letters after the return");
        PlusPlaceTests.Play(12, PlusPlaceTests.Other(player));
        yield return Wait.Pause(.3f);
        PlusPlaceTests.ToMonday();
        Same(notices + 1, Notices(player), "notices about the promised start, which should be back");
        Same(letters + 1, Letters, "one letter only");
    }

    private static List<DataPlayer> FiveStarters(params DataPlayer[] except)
    {
        var five = PlusTests.Players(20).Where(p => except.All(e => e.Id != p.Id)).Take(5).ToList();
        SkipIf(five.Count < 5, "too few players for five promised starts");
        foreach (var each in five) Give(each, "Starter");
        return five;
    }

    // "Rotation instead" pays from the operating budget.
    private static void Settle(DataPlayer player)
    {
        DataFinances.Club.OperationalBudget = 1_000_000;
        Ask("PlusPlaces", "Settle", player);
        Check(DataFinances.Get(BudgetType.OPERATIONAL) < 1_000_000, "the rotation instead can't be agreed");
    }

    private static IEnumerable<Wait> BroughtBackFull()
    {
        var player = Willing("Starter");
        var wage = player.Salary;
        var offer = Agreed(player);
        yield return Wait.Pause(.5f);
        Begin(offer);
        yield return Wait.Pause(.3f);
        FiveStarters(player);
        var notices = Notices(player);
        BringBack(player);
        PlusPlaceTests.Days(8);
        Same(wage, player.Salary, "the wage after the return");
        Same(notices + 1, Notices(player), "notices about a sixth start");
        Settle(player);
    }

    private static IEnumerable<Wait> RenewedThere()
    {
        var player = Willing();
        Begin(Agreed(player));
        yield return Wait.Pause(.3f);
        Same(Academy, player.TeamId, "the leader's team");
        ComingUpTests.Hire(player);
        yield return Wait.Pause(.3f);
        Same(Academy, player.TeamId, "the team after the renewal");
        var wage = player.Salary;
        PlusPlaceTests.Days(1);
        BringBack(player);
        PlusPlaceTests.Days(1);
        Same(wage, player.Salary, "the wage of the newer contract");
    }

    private static IEnumerable<Wait> Gone(string what)
    {
        var players = Veterans();
        Enable();
        foreach (var each in players) Lean(each, 3, 1);
        var (player, next) = (players[0], players[1]);
        Begin(Agreed(player));
        yield return Wait.Pause(.3f);
        Same(Academy, player.TeamId, "the leader's team");
        Check(!Opens(next), "a second leader");
        switch (what)
        {
            case "loaned": ComingUpTests.Lend(player, GlobalValues.DataTeam.GetAcademyTeam(), DataTeams.Get(Rival())); break;
            case "released": ContractEngine.Instance.FirePlayer(player); break;
            case "retired": player.WillRetire = true; goto case "expired";
            case "expired": ContractEngine.Instance.EndContract(player, false, DepartureReason.ContractExpired); break;
        }
        yield return Wait.Pause(.3f);
        var letters = Letters;
        PlusPlaceTests.Days(1);
        Same(letters, Letters, "letters about a leader who has gone");
        Check(Opens(next), "nobody can follow the leader");
    }

    // Stepping back

    /// <summary>Someone who has stepped back for the first of the others.</summary>
    private static (DataPlayer Player, List<DataPlayer> Others) SteppedBack(bool promised)
    {
        Enable();
        PlusOfferTests.On(PlusPlaceTests.Places);
        var player = PlusOfferTests.Renewing();
        player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        if (promised) Give(player, "Starter");
        PastMatches();
        var others = PlusTests.Players(20).Where(p => p.Id != player.Id).ToList();
        foreach (var each in GlobalValues.DataTeam.GetAllPlayers().Snapshot()) each.BirthDate = GlobalValues.CurrentDate.AddYears(-25);
        player.BirthDate = GlobalValues.CurrentDate.AddYears(-32);
        others[0].BirthDate = GlobalValues.CurrentDate.AddYears(-19);
        Lean(player, 3, 1);
        Ask(Store, "AgreeStep", player, others[0].Id);
        return (player, others);
    }

    // Enough for the rotation and not for a start.
    private static void Third(DataPlayer player, DataPlayer other)
    {
        PlusPlaceTests.Play(4, player);
        PlusPlaceTests.Play(8, other);
    }

    private static IEnumerable<Wait> StepWithout()
    {
        var (player, others) = SteppedBack(promised: false);
        ContractEngine.CreateNewContractPlayer(PlusTests.Offer(others[0], Rival()));
        yield return Wait.Pause(.3f);
        var (letters, notices) = (Letters, Notices(player));
        PlusPlaceTests.Days(1);
        Third(player, others[1]);
        yield return Wait.Pause(.3f);
        PlusPlaceTests.ToMonday();
        Same((letters, notices), (Letters, Notices(player)), "letters and notices about a start nobody promised");

        // The bench counts again. Nobody else is available, so nobody else has a turn.
        PlusPlaceTests.Days(60);
        foreach (var each in GlobalValues.DataTeam.GetAllPlayers().Snapshot().Where(p => p.Id != player.Id && p.Id != others[1].Id))
            each.PhysicalStatus.CurrentStatus = PhysicalStatusType.Injured;
        PlusPlaceTests.Play(12, others[1]);
        yield return Wait.Pause(.3f);
        PlusPlaceTests.Days(8);
        Same(notices + 1, Notices(player), "notices about the bench");
    }

    private static IEnumerable<Wait> StepFull()
    {
        var (player, others) = SteppedBack(promised: true);
        var (id, talent) = (player.Id, others[0].Id);
        FiveStarters(player, others[0]);
        SaveNow();
        var record = Read();
        var (club, today) = (record["Clubs"]![GlobalValues.TeamId]!, record["Saved"]!.GetValue<int>());
        club["LastNotice"] = today;
        club["Members"]![id]!["Later"] = new JsonObject
        {
            ["Id"] = "waiting", ["Cause"] = 3, ["Began"] = today, ["Until"] = today, ["Wage"] = 9000, ["Price"] = 1000, ["Place"] = "Starter"
        };
        foreach (var wait in Load(SlotController.CurrentSlot, () => File.WriteAllText(FileHere, record.ToJsonString()))) yield return wait;
        player = DataPlayers.Get(id);
        var notices = Notices(player);
        ContractEngine.CreateNewContractPlayer(PlusTests.Offer(DataPlayers.Get(talent), Rival()));
        yield return Wait.Pause(.3f);
        PlusPlaceTests.Days(7);
        Same(notices + 1, Notices(player), "notices about a sixth start");
        Settle(player);
        PlusPlaceTests.Days(7);
        Same(notices + 2, Notices(player), "notices once the refused bid has its turn");
    }

    private static IEnumerable<Wait> StepKept(string what)
    {
        var (player, others) = SteppedBack(promised: true);
        var talent = others[0];
        var team = GlobalValues.DataTeam;
        switch (what)
        {
            case "loaned": ComingUpTests.Lend(talent, team, DataTeams.Get(Rival())); break;
            case "older": talent.BirthDate = GlobalValues.CurrentDate.AddYears(-23); break;
            case "academy":
                var academy = Experiments.Academy();
                SkipIf(academy.FullSquad.Count >= 10, "the academy has no room");
                team.RemoveUser(talent);
                academy.AddUser(talent);
                DataOffers.MoveSellerSide(talent.Id, team.Id, academy.Id);
                break;
        }
        yield return Wait.Pause(.3f);
        var (letters, notices) = (Letters, Notices(player));
        PlusPlaceTests.Days(1);
        Third(player, others[1]);
        yield return Wait.Pause(.3f);
        PlusPlaceTests.ToMonday();
        Same((letters, notices), (Letters, Notices(player)), "letters and notices while the talent still belongs to the club");
    }

    // The end of a cover

    private static DataPlayer Covers(DataPlayer first, DataPlayer other)
    {
        Enable();
        Lean(first, 3, 0);
        Lean(other, 3, -1);
        DayAdvance.HasBegun();
        GlobalValues.DataTeam.SetIGL(other.Id);
        Check(other.IsIGL, "the cover didn't start");
        return other;
    }

    private static IEnumerable<Wait> CoverOff()
    {
        var (first, other) = Five();
        Covers(first, other);
        PlusPlaceTests.Days(40);
        Set(Mod, "QPPersonality", false);
        PlusPlaceTests.Days(60);
        Check(other.IsIGL, "the role went back with the part off");
        Enable();
        PlusPlaceTests.Days(49);
        Check(other.IsIGL, "the days with the part off counted");
        PlusPlaceTests.Days(1);
        Check(first.IsIGL && !other.IsIGL, "the role didn't go back after 90 days");
        yield break;
    }

    private static IEnumerable<Wait> NobodyWilling()
    {
        var (first, other) = Five();
        Covers(first, other);
        foreach (var each in GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot()) Lean(each, 3, -1);
        PlusPlaceTests.Days(120);
        Check(other.IsIGL, "the cover ended without anybody to follow");
        Lean(first, 3, 1);
        PlusPlaceTests.Days(1);
        Check(first.IsIGL && !other.IsIGL, "the role didn't go to someone willing");
        yield break;
    }

    // Who it is about

    private static IEnumerable<Wait> MayJoin()
    {
        var players = Veterans();
        Enable();
        var (player, other) = (players[0], players[1]);
        Lean(player, 3, 1);
        var offer = Agreed(player);
        Check(ContractEngine.RefusesAcademyDestination(player, true), "the age limit was gone before the move");
        Begin(offer);
        yield return Wait.Pause(.3f);
        Check(!ContractEngine.RefusesAcademyDestination(player, true), "the leader can't get a new contract at the academy");
        Check(ContractEngine.RefusesAcademyDestination(other, true), "another player of 32 may join too");
        Check(WillingnessCalculator.RefusesAcademyOutright(player), "other clubs' academies may take the leader");
        Set(Mod, "QPPersonality", false);
        Check(ContractEngine.RefusesAcademyDestination(player, true), "the age limit is gone with the part off");
    }

    private static IEnumerable<Wait> WhoHasRoles()
    {
        var players = Veterans();
        var (player, lent) = (players[0], players[1]);
        var foreign = Experiments.Players().First(p => !p.Retired);
        foreign.BirthDate = GlobalValues.CurrentDate.AddYears(-32);
        bool Has(DataPlayer who) => (bool)Ask(Store, "HasRoles", who)!;
        Check(!Has(player), "roles with the part off");
        Enable();
        Check(Has(player) && Has(lent), "no roles for your own players");
        Check(!Has(foreign), "roles for a player of another club");
        ComingUpTests.Lend(lent, GlobalValues.DataTeam, DataTeams.Get(Rival()));
        Check(!Has(lent), "roles for someone out on loan");
        var (team, academy) = (GlobalValues.DataTeam, GlobalValues.DataTeam.GetAcademyTeam());
        team.RemoveUser(player);
        academy.AddUser(player);
        Same("", Read<string>(Ask(Store, "LeadRole", player)!, "Button"), "the button for someone at the academy");
        Check(!Opens(player), "the offer opened for someone at the academy");
        yield break;
    }

    // Up to a year of skipped days, so this one takes more than two minutes.
    private static IEnumerable<Wait> Season()
    {
        var player = Willing();
        var id = player.Id;
        Begin(Agreed(player));
        yield return Wait.Pause(.3f);
        var academy = GlobalValues.DataTeam.GetAcademyTeam();
        Same(academy.Id, player.TeamId, "the leader's team");
        if (!academy.MainSquad.Contains(id))
        {
            if (academy.MainSquad.Count >= 5) academy.MainSquad.RemoveAt(0);
            academy.MainSquad.Add(id);
        }
        var match = new DataMatch { Team1Id = academy.Id, Team2Id = Rival(), SeriesType = SeriesType.Bo3, Date = GlobalValues.CurrentDate };
        var maps = MatchesEngine.Instance.GenerateSeriesMaps(match, MatchesEngine.ResolveSeries(match), 0).Snapshot();
        Check(maps.Count > 0 && maps.All(m => m._playerStats.ContainsKey(id)), "the leader didn't play for the academy team");

        var year = new DateTime(GlobalValues.CurrentDate.Ticks).Year;
        foreach (var wait in NewYearFacts.WithoutTournaments(new DateTime(year + 1, 1, 5))) yield return wait;
        player = DataPlayers.Get(id);
        SkipIf(player.Retired, "the leader retired");
        Same(Academy, player.TeamId, "the leader's team in the new season");
    }
}
