using System;
using System.Collections.Generic;
using System.Linq;
using static QualityLib.TestTools.Experiments;
using static QualityLib.TestTools.Situation;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>
/// Tests for everything Quality does. Each checks that nothing happens on the default setting as well, so a test can't pass just because
/// the game would have done the same by itself.
/// </summary>
internal static class QualityTests
{
    private const string Quality = "eskimodev.quality";
    private const string Iamgri = "com.gri.emskin";

    internal static void NeedsGameInvitations() => SkipIf(HasRealismPack, "the Realism Pack's invitations hold the day until they are answered on its own page");

    private static void InvitationsApply() => SkipIf(HasRealismPack, "the Realism Pack has invitations of its own");

    private static bool HasRealismPack => OtherMods.Setting(Iamgri, "GameplayChanges") == "true";

    internal static void Register()
    {
        Now("library: every part is attached", () => { var off = GameCheck.PartsOff.Where(p => !(HasRealismPack && p == "faster transfer market")).ToList(); Check(off.Count == 0, "not attached: " + string.Join(", ", off)); });

        Now("library: Continue stays locked for other mods", ContinueStaysLocked);
        Now("library: says what a game update broke", UpdateMessages);

        Now("skip day: unallocated funds", Funds);
        Now("skip day: income emails", Income, applies: () => SkipIf(OtherMods.Setting(Iamgri, "AutoAllocate") == "true", "the iamgri mod shares out this income itself"));
        Now("skip day: legal cases", LegalCases);
        Now("skip day: a fine you can't afford is left to you", UnaffordableFine);
        Now("skip day: sponsor goals", SponsorGoalRewards);
        Chat("flights", "BusinessClassFlights", StaffRole.EventManager, DialogSubject.business_class_tickets);
        Chat("hotels", "FiveStarHotels", StaffRole.EventManager, DialogSubject.five_star_hotel);
        Chat("promotional events", "PromotionalEvents", StaffRole.EventManager, DialogSubject.training_stopped_due_to_event, DialogSubject.photoshoot, DialogSubject.charity_stream, DialogSubject.social_media_promotion);
        Chat("staff requests", "StaffRequests", StaffRole.CEO, DialogSubject.technical_training_of_the_team, DialogSubject.psychology_training_of_the_team, DialogSubject.physio_training_of_the_team,
            DialogSubject.sponsors_needed, DialogSubject.sponsors_better, DialogSubject.increase_the_transfer_budget, DialogSubject.purchasing_new_peripherals);
        Now("skip day: benched players", () => ChatIsAnswered("BenchedPlayers", () => TalkEventEngine.Instance.CreateDialogBySubject(DialogSubject.bench_sitting, BuiltInCommands.Player(), "")));
        Now("skip day: scout tips", ScoutTips, applies: () => SkipIf(HasRealismPack, "the Realism Pack doesn't raise this chat"));
        Now("skip day: training plans", TrainingPlans);

        Now("tournaments: main team", () => InvitationsAreAnswered(GlobalValues.DataTeam, "Main team tournaments", t => t.IsParticipant), fresh: true, applies: InvitationsApply);
        Now("tournaments: academy", () => InvitationsAreAnswered(Academy(), "Academy tournaments", t => t.IsAcademyParticipant), fresh: true, applies: InvitationsApply);
        Now("cheats: both teams in one tournament", BothTeamsEnter, fresh: true, applies: InvitationsApply);
        Now("tournaments: one of two invitations is taken", OneIsTaken, fresh: true, applies: InvitationsApply);
        Now("cheats: both teams win against each other", BothWin);
        Now("menu: reset covers every setting", ResetCoversAll);
        Now("settings: a choice that doesn't exist", UnknownChoice);

        Now("cheats: match results", MatchResults, fresh: true);
        Now("cheats: offers accepted", OffersAccepted);
        Now("cheats: selling at any price", Selling);
        Now("cheats: sponsors sign", SponsorsSign);
        Tests.BuiltIn("cheats: no injuries", Quality, () => { Cheat("NoInjuries", Injuries); return Enumerable.Empty<Wait>(); }, fresh: true);
        Now("cheats: scouting", () => Cheat("FullyScouted", () => Hidden().SkillsHidden + Hidden().Missing));
        Now("cheats: loyal players", () => Cheat("LoyalPlayers", () => Unrest() is var (raises, bench, leave) ? raises + bench + leave : 0));
        Now("cheats: free shop", FreeShop);
        Tests.BuiltIn("cheats: whole shop unlocked", Quality, ShopUnlocked, fresh: true,
            applies: () => SkipIf(OtherMods.IsLoaded(Iamgri), "the iamgri mod's shop page has a lock of its own")); // The free shop test buys the best basecamp, which unlocks everything.
        Now("cheats: morale, form, fitness and cohesion", Condition);
        Now("cheats: money and people", MoneyAndPeople);
        Now("cheats: ranking points", RankingPoints);
        Now("cheats: set off events", SetOffEvents, applies: () => SkipIf(OtherMods.Setting(Iamgri, "AutoAllocate") == "true", "the iamgri mod shares out media revenue itself"));

        Tests.BuiltIn("skipping: 7 days, longer, and to a date", Quality, Skipping, fresh: true, applies: NeedsGameInvitations);
        Tests.BuiltIn("speed: a week ends the same", Quality, Bench.SameResults, opens: true,
            applies: () => SkipIf(GameCheck.PartsOff.Contains("faster transfer market"), "another mod has its own version of this"));
        Now("speed: pause between days", PauseBetweenDays);
        Tests.Register("menu: every page opens", Quality, MenuPages);
        Tests.Register("menu: button on the Settings page", Quality, SettingsPageButton);
        Tests.Register("cheat mode: button on screen", Quality, CheatModeButton);
        Tests.Register("hotkeys: every game page opens", Quality, GamePagesOpen);
    }

    private static void UpdateMessages()
    {
        string[] none = Array.Empty<string>(), some = { "free shop", "match results" };
        Same(GameCheck.TestedOn, GameCheck.Version, "the game version");
        Check(GameCheck.Describe(GameCheck.TestedOn, none, none) == null, "there is a message although nothing is wrong");
        Same(("Game version 1.2 is newer than Quality. Not working: free shop, match results", true), GameCheck.Describe("1.2", some, none)!.Value, "the message after an update");
        Same(("Tested on game version 1.1.4.8. You have 1.2, and every part is still in place.", false), GameCheck.Describe("1.2", none, none)!.Value, "the message after a harmless update");
        Same(("Off, because another mod changes the same thing: match results", true), GameCheck.Describe(GameCheck.TestedOn, none, some[1..])!.Value, "the message with a clashing mod");
    }

    private static void Now(string name, Action run, bool fresh = false, Action? applies = null) =>
        Tests.BuiltIn(name, Quality, () => { run(); return Enumerable.Empty<Wait>(); }, fresh, applies);

    private static void Set(string setting, object value) => Tests.Set(Quality, setting, value);

    /// <summary>The day must be held, and Continue greyed out, while the setting still asks the player.</summary>
    private static void AsksFirst(string what)
    {
        Check(DayIsHeld(), $"{what} didn't hold the day up on Ask me");
        CalendarController.Instance.SetButtonActive(false);
        Check(!ContinueIsUsable, $"Continue could be pressed with {what} waiting on Ask me");
    }

    private static void IsSettled(string what)
    {
        Check(ContinueIsUsable, $"Continue stayed greyed out although {what} has an answer");
        Check(!DayIsHeld(), $"{what} still held the day up");
    }

    /// <summary>Another mod may grey out Continue, for example while it saves. Only a prompt with an answer may undo that.</summary>
    private static void ContinueStaysLocked()
    {
        CalendarController.Instance.SetButtonActive(false);
        Check(!ContinueIsUsable, "Continue was unlocked although no prompt was waiting");
        CalendarController.Instance.SetButtonActive(true);
    }

    // Skip day

    private static void Funds()
    {
        foreach (var (choice, budget) in new[] { ("Transfers", BudgetType.TRANSFER), ("Wages", BudgetType.WAGE), ("Marketing", BudgetType.MARKETING), ("Operating", BudgetType.OPERATIONAL) })
        {
            Set("UnallocatedFunds", "AskMe");
            Career.AddMoney(BudgetType.UNALLOCATED, 5000);
            AsksFirst("unallocated money");
            var before = Budget(budget);
            Set("UnallocatedFunds", choice);
            IsSettled("unallocated money");
            Same(before + 5000, Budget(budget), $"the {choice} budget");
            Same(0, Budget(BudgetType.UNALLOCATED), "unallocated money");
        }
    }

    private static void Income()
    {
        Set("UnallocatedFunds", "Transfers"); // The bonus itself arrives as unallocated money.
        Check(Trigger.MediaRevenue(), "no media revenue could be sent");
        AsksFirst("an income email");
        Same(1, WaitingEmails, "emails waiting");
        Set("IncomeEmails", "Confirm");
        IsSettled("an income email");
        Same(0, WaitingEmails, "emails waiting");
    }

    private static int SendFine()
    {
        Check(Trigger.LegalCase(), "no legal case could be sent");
        return DataEmails.Emails.Snapshot().Last(e => e.IsActive).Content.Cast<LawsuitEmailContent>().LawsuitData.FineAmount;
    }

    private static void LegalCases()
    {
        Career.AddMoney(BudgetType.OPERATIONAL, 10_000_000);
        var fine = SendFine();
        AsksFirst("a legal case");
        var before = Budget(BudgetType.OPERATIONAL);
        Set("LegalCases", "PayFine");
        IsSettled("a legal case");
        Check(Math.Abs(before - Budget(BudgetType.OPERATIONAL) - fine / 2) <= 1, $"paid {before - Budget(BudgetType.OPERATIONAL):N0} for a claim of {fine:N0}, not half");

        Set("LegalCases", "GoToCourt");
        SendFine();
        before = Budget(BudgetType.OPERATIONAL);
        IsSettled("a legal case");
        Same(before, Budget(BudgetType.OPERATIONAL), "the operating budget after going to court");
    }

    private static void UnaffordableFine()
    {
        Set("LegalCases", "PayFine");
        var had = Budget(BudgetType.OPERATIONAL);
        Career.AddMoney(BudgetType.OPERATIONAL, -had);
        SendFine();
        Check(DayIsHeld(), "a fine the club can't pay was answered");
        Same(0, Budget(BudgetType.OPERATIONAL), "the operating budget");
        Career.AddMoney(BudgetType.OPERATIONAL, had);
    }

    private static void SponsorGoalRewards()
    {
        Set("UnallocatedFunds", "Transfers");
        Set("Cheats:Enabled", true);
        Set("SponsorsAccept", true);
        AskSponsors(3); // So that there are goals.
        Situation.Clear();
        Check(Trigger.SponsorGoalsMet() > 0, "the sponsors have no goals to complete");
        AsksFirst("a sponsor goal");
        Set("SponsorGoalRewards", "Confirm");
        IsSettled("a sponsor goal");
        Check(!SponsorsEventEngine.Instance.HasCompletedQuests(), "a sponsor goal is still unclaimed");
    }

    private static void Chat(string name, string setting, StaffRole from, params DialogSubject[] subjects) => Now($"skip day: {name}", () =>
    {
        Career.AddMoney(BudgetType.OPERATIONAL, 10_000_000);
        foreach (var subject in subjects) ChatIsAnswered(setting, () => BuiltInCommands.Chat(subject, from), subject.ToString());
    }, applies: () => SkipIf(HasRealismPack && from == StaffRole.EventManager && subjects.Length == 1, "the Realism Pack books travel itself"));

    private static void ChatIsAnswered(string setting, Action raise, string what = "a chat")
    {
        foreach (var answer in new[] { "Decline", "Accept" })
        {
            Set(setting, "AskMe");
            raise();
            Same(1, OpenChats, $"open chats after raising {what}");
            AsksFirst(what);
            Same(1, OpenChats, $"open chats with {what} on Ask me");
            Set(setting, answer);
            IsSettled($"{what} on {answer}");
            Same(0, OpenChats, $"open chats after {answer}");
            Situation.Clear();
        }
    }

    private static void ScoutTips()
    {
        Check(Trigger.ScoutTip(), "there is no scout to give a tip");
        AsksFirst("a scout tip");
        Set("ScoutTips", "Decline");
        IsSettled("a scout tip");

        Set("ScoutTips", "Accept");
        Trigger.ScoutTip();
        Check(DayIsHeld(), "accepting a scout tip didn't stop the day");
        Check(PopupCreator.Instance._popupTransferOffer.gameObject.activeInHierarchy, "accepting a scout tip didn't open the offer window");
        Same(0, OpenChats, "open chats after accepting");
    }

    private static void TrainingPlans()
    {
        var players = GlobalValues.DataTeam.GetAllPlayersAndAcademy().Snapshot();
        var trainers = Training.Roles.Select(r => DataStaffs.GetMyStaffByRole(r)).Where(t => t != null).ToList();
        Check(trainers.Count > 0, "the club employs nobody who trains players");
        int Plans() => trainers.Sum(t => players.Count(p => Training.PlanFor(p, t).Count > 0));

        DataTrainings.Trainings.Clear();
        DayIsHeld();
        Same(0, Plans(), "plans with auto-fill off");

        var own = Training.SkillsFor(trainers[0].Role).Take(1).ToList();
        Training.SetPlan(players[0], trainers[0], own);
        Set("TrainingPlans", "FillEmpty");
        Check(!DayIsHeld(), "something else held the day up");
        Same(trainers.Count * players.Count, Plans(), "plans after filling the empty ones");
        Same(1, Training.PlanFor(players[0], trainers[0]).Count, "skills in the plan the player made");

        Set("TrainingPlans", "WeakestSkills");
        DayIsHeld();
        Same(Training.PlanSize, Training.PlanFor(players[0], trainers[0]).Count, "skills in the replaced plan");
        Check(DataStaffs.GetMyStaffByRole(StaffRole.Coach) is not { } coach || players.All(p => p.MainRole == PlayerMainRole.AWPer || !Training.PlanFor(p, coach).Contains(AttributeType.Awp)), "someone who isn't an AWPer trains the AWP");
    }

    // Tournaments

    /// <summary>A tier 4 that ends in time must not be turned down for a tier 3 that is itself turned down to wait for a tier 2.</summary>
    private static void OneIsTaken()
    {
        var today = GlobalValues.CurrentDate.Date;
        var all = Invitations.Scheduled.ToList();
        DataTournament Next(TournamentType tier) => all.Where(t => t.Tier == tier && t.State == TournamentState.Upcoming).OrderBy(t => t.DateStart.Ticks).First();
        var (fourth, third, second) = (Next(TournamentType.T4), Next(TournamentType.T3), Next(TournamentType.T2));
        var before = all.Select(t => (Tournament: t, t.State, t.DateEnd)).ToList();
        try { Take(); }
        finally
        {
            // Later tests share this career.
            foreach (var entered in new[] { fourth, third }) entered.RemoveParticipant(GlobalValues.TeamId);
            foreach (var (tournament, state, end) in before) (tournament.State, tournament.DateEnd) = (state, end);
        }

        void Take()
        {
            foreach (var other in all.Where(t => t.Id != fourth.Id && t.Id != third.Id && t.Id != second.Id)) other.State = TournamentState.Finished;
            fourth.DateEnd = today.AddDays(6);
            third.DateEnd = today.AddDays(12);
            second.DateEnd = second.DateEnd.AddDays((today.AddDays(9).Ticks - second.DateRegistration.Date.Ticks) / (double)TimeSpan.TicksPerDay);
            foreach (var tier in new[] { "Tier2", "Tier3", "Tier4" }) Set($"Main team tournaments:{tier}", "Accept");
            Set("Cheats:Enabled", true);
            Set("Cheats:MainTeamAlwaysInvited", true);
            Trigger.Invitation(GlobalValues.DataTeam, fourth);
            Trigger.Invitation(GlobalValues.DataTeam, third);
            DayIsHeld();
            Check(fourth.IsParticipant, "the tier 4 that ends in time was turned down");
            Check(!third.IsParticipant, "the tier 3 was taken although a tier 2 opens before it ends");
        }
    }

    private static void BothWin()
    {
        var (main, academy) = (GlobalValues.TeamId, Academy().Id);
        Set("Cheats:Enabled", true);
        foreach (var outcome in new[] { "Win", "Lose" })
        {
            Set("MainTeamMatches", outcome);
            Set("AcademyMatches", outcome);
            Check(Matches.Wins(main, academy) is { } wins && Matches.Wins(academy, main) == !wins, $"in a watched match both teams are told the same when both are set to {outcome}");
        }
    }

    private static void ResetCoversAll()
    {
        var known = ModMenu.Pages.Where(p => p.ModId == Quality).SelectMany(p => p.SubPages.Append(p)).SelectMany(p => p.Settings).Select(s => s.Definition).ToHashSet();
        var missing = Tests.ConfigOf(Quality).Select(s => s.Key).Where(k => !known.Contains(k)).ToList();
        Check(missing.Count == 0, "Reset page forgets " + string.Join(", ", missing.Select(m => $"{m.Section}: {m.Key}")));
    }

    private static void UnknownChoice()
    {
        var file = Tests.ConfigOf(Quality);
        var tier = file.First(s => s.Key.Section == "Main team tournaments" && s.Key.Key == "Tier1").Value;
        tier.SetSerializedValue("99");
        Same("99", tier.GetSerializedValue(), "what the loader makes of 99");
        file.Save();
        file.Reload();
        Same("AskMe", tier.GetSerializedValue(), "the choice after reading the settings again");
    }

    private static void BothTeamsEnter()
    {
        foreach (var section in new[] { "Main team tournaments", "Academy tournaments" }) Set($"{section}:WaitDays", 0);
        foreach (var section in new[] { "Main team tournaments", "Academy tournaments" })
            foreach (var tier in new[] { "Major", "Tier1", "Tier2", "Tier3", "Tier4" }) Set($"{section}:{tier}", "Accept");
        foreach (var together in new[] { false, true })
        {
            Situation.Clear();
            Set("Cheats:Enabled", together);
            Set("Cheats:BothTeamsTogether", together);
            var tournament = Invitations.Scheduled.First(t => t.State == TournamentState.Upcoming && !t.IsParticipant && !t.IsAcademyParticipant);
            var academy = Academy();
            Trigger.Invitation(academy, tournament);
            Trigger.Invitation(GlobalValues.DataTeam, tournament);
            Situation.DayIsHeld();
            Check(tournament.IsParticipant, "the main team was not signed up");
            Same(together, tournament.IsAcademyParticipant, $"the academy in the same tournament with the cheat {(together ? "on" : "off")}");
            // Leaves both free for the next one.
            foreach (var team in new[] { GlobalValues.DataTeam, academy }) tournament.RemoveParticipant(team.Id);
        }
    }

    private static void InvitationsAreAnswered(DataTeam team, string section, Func<DataTournament, bool> isIn)
    {
        var next = Invitations.Scheduled.Where(t => t.State == TournamentState.Upcoming).OrderBy(t => t.DateStart.Ticks).ToList();
        // Worst first, because a team that is signed up only switches to a better tier.
        var before = new List<DataTournament>();
        foreach (var (type, key) in new[] { (TournamentType.T4, "Tier4"), (TournamentType.T3, "Tier3"), (TournamentType.T2, "Tier2") })
        {
            var tournament = next.First(t => t.Tier == type && !isIn(t));
            Set($"{section}:WaitDays", 0);
            Trigger.Invitation(team, tournament);
            AsksFirst($"a {key} invitation");
            Check(!isIn(tournament), $"{team.Name} was signed up on Ask me");

            Set($"{section}:{key}", "Decline");
            IsSettled($"a {key} invitation");
            Check(!isIn(tournament), $"{team.Name} was signed up on Decline");

            Trigger.Invitation(team, tournament);
            Set($"{section}:{key}", "Accept");
            IsSettled($"a {key} invitation");
            Check(isIn(tournament), $"{team.Name} was not signed up on Accept");
            Check(!before.Any(isIn), $"{team.Name} is still in a worse tournament as well");
            before.Add(tournament);
        }

        Trigger.Invitation(team, next.First(t => t.Tier == TournamentType.T3 && !before.Contains(t)));
        IsSettled("an invitation to a worse tier");
        Check(isIn(before[^1]), $"{team.Name} left a better tournament for a worse one");
    }

    // Cheats

    /// <summary>For cheats that stop something: it must happen with the cheat off, and with all cheats off, but never with it on.</summary>
    private static void Cheat(string setting, Func<int> howOften)
    {
        Check(howOften() > 0, "nothing happened with cheats off, so this test proves nothing");
        Set("Cheats:Enabled", true);
        Set(setting, true);
        Same(0, howOften(), $"times it happened with {setting} on");
        Set("Cheats:Enabled", false);
        Check(howOften() > 0, $"{setting} still worked with cheats turned off");
    }

    private static void MatchResults()
    {
        // Earlier tournament tests can leave an academy with their own squad. Start from the clean save.
        var rival = DataTeams.ERSTable().Snapshot().First(t => !DataTeam.IsOwnedByUser(t) && !MatchesEngine.CannotFieldFive(t));
        foreach (var (team, setting) in new[] { (GlobalValues.DataTeam, "MainTeamMatches"), (Academy(), "AcademyMatches") })
        {
            Check(!MatchesEngine.CannotFieldFive(team), $"{team.Name} has fewer than five players in the clean squad");
            foreach (var first in new[] { true, false })
                foreach (var wins in new[] { true, false })
                {
                    Set(setting, wins ? "Win" : "Lose");
                    // Feed the same result into both runs. The game can roll all losses for a weak squad even with cheats off.
                    Set("Cheats:Enabled", false);
                    Same(!wins, Won(), $"whether {team.Name} won with cheats off");
                    Set("Cheats:Enabled", true);
                    Same(wins, Won(), $"whether {team.Name} won on {(wins ? "Win" : "Lose")}");

                    bool Won()
                    {
                        var match = new DataMatch
                        {
                            Team1Id = first ? team.Id : rival.Id, Team2Id = first ? rival.Id : team.Id,
                            SeriesType = SeriesType.Bo3, Date = GlobalValues.CurrentDate,
                        };
                        var result = MatchesEngine.ForceSeries(match, first != wins);
                        var maps = MatchesEngine.Instance.GenerateSeriesMaps(match, result, 0).Snapshot();
                        var won = maps.Count(map => map.GetTeamScore(team.Id) > map.GetTeamScore(rival.Id));
                        Check(maps.Count is 2 or 3 && (won == 2 || maps.Count - won == 2), "the game didn't finish the best-of-three");
                        return won == 2;
                    }
                }
            Set(setting, "Normal");
        }
        Set("Cheats:Enabled", false);
    }

    private static void OffersAccepted()
    {
        var offers = new (string What, Func<List<Reply>> Make)[]
        {
            ("transfer", () => Bids(1, 12)), ("loan", () => Bids(1, 12, loan: true)), ("staff", () => Bids(1, 12, staff: true)),
            ("contract", () => Terms(100, 12, 12)), ("staff contract", () => Terms(100, 12, 12, staff: true)),
        };
        foreach (var (what, make) in offers)
        {
            if (what == "contract" && HasRealismPack) continue; // It has players refuse an absurd wage whatever Quality says.
            Set("Cheats:Enabled", false);
            Same(0, make().Count(r => r == Reply.Yes), $"absurd {what} offers accepted without cheats");
            Situation.Clear();
            Set("Cheats:Enabled", true);
            Set("OffersAccepted", true);
            var replies = make();
            Check(replies.Count > 0, $"no {what} offers could be made");
            Same(replies.Count, replies.Count(r => r == Reply.Yes), $"{what} offers accepted");
            Situation.Clear();
        }
    }

    private static void Selling()
    {
        Same(0, Sell(90_000_000, 2).Sold, "players sold for $90M without cheats");
        Situation.Clear();
        Set("Cheats:Enabled", true);
        Set("OffersAccepted", true);
        var (asked, sold) = Sell(90_000_000, 2);
        Check(asked > 0, "no club could bid");
        Same(asked, sold, "players sold for $90M");
    }

    private static void SponsorsSign()
    {
        Same(0, AskSponsors(3), "sponsors that signed without cheats");
        Set("Cheats:Enabled", true);
        Set("SponsorsAccept", true);
        Check(AskSponsors(3) > 0, "no sponsor signed");
    }

    private static void FreeShop()
    {
        Career.AddMoney(BudgetType.OPERATIONAL, -Budget(BudgetType.OPERATIONAL));
        var (bill, _, bought) = Shopping();
        Check(bill > 0 && !bought, $"without cheats the bill was {bill:N0} and the items were {(bought ? "" : "not ")}bought");
        Set("Cheats:Enabled", true);
        Set("FreeShop", true);
        Same((0, 0, true), Shopping(), "bill, payment and delivery in the free shop");
    }

    private static IEnumerable<Wait> ShopUnlocked()
    {
        int Locked() => BuiltInCommands.Active<ShopItemView>().Count(v => v._lockedContainer.activeSelf);
        IEnumerable<Wait> ShowBest()
        {
            GamePages.Open("home");
            yield return BuiltInCommands.PageReady("home", 0.4f, "shop");
            Check(GamePages.Open("shop"), "the shop didn't open");
            yield return Wait.Until(() => BuiltInCommands.Active<ShopItemView>().Length > 0, "the shop's items");
            yield return BuiltInCommands.Ready(() => GamePages.IsOpen && MainWindows._instance._currentWindowName == "shop"
                && BuiltInCommands.Active<ShopItemView>().Length > 0, 0.4f);
            // The most expensive items are on the last page.
            var views = BuiltInCommands.Active<ShopItemView>();
            Check(views.Length > 0, "the shop's items disappeared");
            foreach (var view in views) view.Init(DataShopItems.GetBestOf(TypeShopItem.MOUSE));
        }

        foreach (var wait in ShowBest()) yield return wait;
        Check(Locked() > 0, "nothing was locked without cheats, so this test proves nothing");
        Set("Cheats:Enabled", true);
        Set("ShopUnlocked", true);
        foreach (var wait in ShowBest()) yield return wait;
        Check(BuiltInCommands.Active<ShopItemView>().Length > 0, "no shop items to check");
        Same(0, Locked(), "locked items");
        GamePages.Open("home");
        yield return BuiltInCommands.PageReady("home", 0.4f);
    }

    private static void Condition()
    {
        var team = GlobalValues.DataTeam;
        var players = team.GetAllPlayers().Snapshot();
        var before = Sadden();
        Check(before > 0, "morale didn't drop without cheats, so this test proves nothing");
        SpoilCondition();
        Check(Cohesion() < 0.9f && team.GetTeamPhysicalState() < 0.9f, "the team's condition couldn't be spoiled");

        Set("Cheats:Enabled", true);
        Check(players.All(p => p.Form == 20), "form changed with every switch off");
        Set("FormHeld", true);
        Check(players.All(p => p.Form == 100), "form isn't at its best");
        Same(MentalStatusType.Burnout, players[0].MentalStatus.CurrentStatus, "morale with only form on");
        Set("MoraleHeld", true);
        Check(players.All(p => p.MentalStatus.CurrentStatus == MentalStatusType.Charged), "morale isn't at its best");
        Same(0, Sadden(), "people whose morale dropped");
        Set("FitnessHeld", true);
        Same(1f, team.GetTeamPhysicalState(), "fitness");
        Check(Cohesion() < 0.9f, "cohesion changed before its switch was on");
        Set("FullCohesion", true);
        Same(1f, Cohesion(), "cohesion");
    }

    private static void MoneyAndPeople()
    {
        var budgets = new[] { BudgetType.TRANSFER, BudgetType.WAGE, BudgetType.OPERATIONAL, BudgetType.MARKETING }.ToDictionary(b => b, Budget);
        var before = budgets[BudgetType.TRANSFER];
        Career.AddMoney(BudgetType.TRANSFER, 1_000_000);
        Same(before + 1_000_000, Budget(BudgetType.TRANSFER), "the transfer budget");
        Career.AddMoney(BudgetType.TRANSFER, int.MaxValue);
        Check(Budget(BudgetType.TRANSFER) > 0, "too much money made the budget negative");
        foreach (var budget in new[] { BudgetType.WAGE, BudgetType.OPERATIONAL, BudgetType.MARKETING }) Career.AddMoney(budget, int.MaxValue);
        Check(DataFinances.TotalBudget > 0, "too much money made the total negative, which the game takes for bankruptcy");
        // Full budgets take no more money, which later tests in the same career need to add.
        foreach (var (budget, amount) in budgets) Career.AddMoney(budget, amount - Budget(budget));
        Same(string.Join(", ", budgets.Values), string.Join(", ", budgets.Keys.Select(Budget)), "the budgets after taking the money away again");

        var players = GlobalValues.DataTeam.GetAllPlayers().Snapshot();
        Same(players.Count, Career.MaxPlayers(GlobalValues.DataTeam), "players changed");
        Check(players.All(p => p.Attributes.GetValue(AttributeType.Rifle) >= Attributes.MaxValue), "a player's rifle skill isn't at its maximum");
        Check(Career.MaxStaff(GlobalValues.DataTeam) > 0, "no staff changed");
        SpoilCondition();
        Check(Career.MakeAvailable(GlobalValues.DataTeam) >= players.Count, "not everyone came back");
    }

    private static void RankingPoints()
    {
        var team = GlobalValues.DataTeam;
        Career.RefreshRanking();
        var usual = team.ERS;
        Set("Cheats:Enabled", true);
        Set("MainTeamRankingPoints", 2500);
        Career.RefreshRanking();
        Check(team.ERS >= 2500, $"the main team has {team.ERS} points, not 2500");
        Same(1, DataTeams.GetFullSquadERSPlace(team), "the main team's place");
        Set("Cheats:Enabled", false);
        Career.RefreshRanking();
        Same(usual, team.ERS, "points after turning cheats off");
    }

    private static void SetOffEvents()
    {
        Check(Trigger.LegalCase(), "no legal case");
        Check(Trigger.MediaRevenue(), "no media revenue");
        Same(2, WaitingEmails, "emails waiting");
        Check(Trigger.ScoutReport(), "no scout report");
        Check(Trigger.ScoutTip(), "no scout tip");
        Same(1, OpenChats, "open chats");
        Check(Trigger.Invitation(GlobalValues.DataTeam) != null, "no invitation");
        Same(1, Invitations.Pending.Count(), "invitations waiting");
    }

    // Over several days, and on screen

    // Quality reapplies Speed on every setting change. Change the setting itself,
    // only while advancing, so the comparison weeks and other mods keep their defaults.
    internal static IEnumerable<Wait> AdvanceWithoutPause(bool skip)
    {
        // Keep the normal pause while iamgri saves between days.
        var skin = OtherMods.IsLoaded(Iamgri);
        var config = Tests.ConfigOf(Quality);
        var pause = config[config.Keys.Single(k => k.Section == "Speed" && k.Key == "PauseBetweenDays")];
        var before = pause.BoxedValue;
        try
        {
            if (!skin) pause.BoxedValue = 0;
            Same(skin ? 0.2f : 0f, Speed.PauseBetweenDays, "the pause during simulation");
            foreach (var wait in BuiltInCommands.Advance(skip)) yield return wait;
        }
        finally { if (!skin) pause.BoxedValue = before; }
    }

    private static void PauseBetweenDays()
    {
        Same(0.2f, Speed.PauseBetweenDays, "the default pause");
        foreach (var ms in new[] { 200, 0, 1000, 200 })
        {
            Set("Speed:PauseBetweenDays", ms);
            Same(ms / 1000f, Speed.PauseBetweenDays, "seconds between days");
            var wait = new UnityEngine.WaitForSeconds(1f);
            DayPause.Shorten(wait);
            Same(ms / 1000f, wait.m_Seconds, "the game's one-second pause");
        }
    }

    /// <summary>Skips, and checks how many days it took. Things Quality leaves to the player, such as a bid for someone, may end it early, so those are cleared and it starts again.</summary>
    private static IEnumerable<Wait> SkipLasts(Func<int> days, string what)
    {
        int Day() => (int)(GlobalValues.CurrentDate.Ticks / TimeSpan.TicksPerDay);
        for (var attempt = 1; ; attempt++)
        {
            Situation.Clear();
            var (from, expected) = (Day(), days());
            foreach (var wait in AdvanceWithoutPause(skip: true)) yield return wait;
            var stopped = Day() - from;
            if (stopped == expected) yield break;
            if (attempt == 4 || stopped > expected || WaitingEmails + OpenChats == 0) Same(expected, stopped, $"days in {what}");
        }
    }

    /// <summary>So that only its length can end a skip.</summary>
    internal static void AnswerEverything()
    {
        Set("UnallocatedFunds", "Transfers");
        foreach (var setting in new[] { "ScoutTips", "BusinessClassFlights", "FiveStarHotels", "PromotionalEvents", "StaffRequests", "BenchedPlayers" }) Set(setting, "Decline");
        Set("LegalCases", "GoToCourt");
        Set("IncomeEmails", "Confirm");
        Set("SponsorGoalRewards", "Confirm");
        foreach (var tier in new[] { "Major", "Tier1", "Tier2", "Tier3", "Tier4" }) Set(tier, "Decline");
    }

    private static IEnumerable<Wait> Skipping()
    {
        AnswerEverything();
        foreach (var wait in SkipLasts(() => 7, "a normal skip")) yield return wait;
        Set("Cheats:Enabled", true);
        Set("LongestSkip", 9);
        foreach (var wait in SkipLasts(() => 9, "a longer skip")) yield return wait;
        foreach (var wait in SkipLasts(() => { Set("SkipToDate", new DateTime(GlobalValues.CurrentDate.Ticks).AddDays(3).ToString("yyyy-MM-dd")); return 3; }, "a skip to a date")) yield return wait;

        Situation.Clear();
        Set("SkipToDate", "");
        Set("ScoutTips", "AskMe");
        Trigger.ScoutTip();
        CalendarController.Instance.SetButtonActive(false);
        Check(!ContinueIsUsable, "a skip could start with a prompt waiting");
    }

    private static IEnumerable<Wait> MenuPages()
    {
        Set("Cheats:Enabled", true);
        Set("CheatMode", true);
        Set("Page hotkeys:Enabled", true); // So that every row is shown.
        var pages = ModMenu.Pages.Concat(ModMenu.Pages.SelectMany(p => p.SubPages)).Where(p => p.Rows.Count > 0).ToList();
        Check(pages.Count >= 4, $"only {pages.Count} pages have options");
        foreach (var page in pages)
        {
            ModMenu.Open(page);
            yield return BuiltInCommands.Ready(() => MenuWindow.Current?.Page == page, 0.1f);
            Check(ModMenu.IsOpen, $"the {page.Title} page didn't open");
            var content = Overlay.Root.GetComponentsInChildren<UnityEngine.RectTransform>().Select(r => r.name).ToHashSet();
            var missing = page.Rows.Where(r => r.IsVisible).OfType<ControlRow>().Where(r => !content.Contains(r.Label)).Select(r => r.Label).ToList();
            Check(missing.Count == 0, $"missing from the {page.Title} page: {string.Join(", ", missing)}");
        }
        ModMenu.Close();
        Check(!ModMenu.IsOpen, "the menu didn't close");
    }

    private static IEnumerable<Wait> SettingsPageButton()
    {
        UnityEngine.UI.Button? Shown() => BuiltInCommands.Active<UnityEngine.UI.Button>().FirstOrDefault(b => b.name == "ModOptionsButton");
        yield return Wait.Pause(0.5f);
        Check(Shown() == null, "the Quality button is on screen outside Settings");
        Check(GamePages.Open("settings"), "Settings didn't open");
        yield return Wait.Until(() => Shown() != null, "the Quality button", 3f);
        Shown()!.onClick.Invoke();
        Check(ModMenu.IsOpen, "the Quality button didn't open the menu");
        ModMenu.Close();
        GamePages.Open("home");
        yield return Wait.Until(() => Shown() == null, "the Quality button to go away", 3f);
    }

    private static IEnumerable<Wait> CheatModeButton()
    {
        bool Shown() => BuiltInCommands.Active<UnityEngine.UI.Button>().Any(b => b.name == "Cheats");
        yield return Wait.Pause(0.6f);
        Check(!Shown(), "the Cheats button is on screen with cheat mode off");
        Set("Cheats:Enabled", true);
        Set("CheatMode", true);
        yield return Wait.Until(Shown, "the Cheats button", 3f);
        BuiltInCommands.Active<UnityEngine.UI.Button>().First(b => b.name == "Cheats").onClick.Invoke();
        Check(ModMenu.IsOpen, "the Cheats button didn't open the menu");
        yield return BuiltInCommands.Ready(() => ModMenu.IsOpen && !Shown(), 0.6f);
        ModMenu.Close();
    }

    private static IEnumerable<Wait> GamePagesOpen()
    {
        GamePages.Open("home");
        var pages = GamePages.Names.Keys.Where(n => n != "home").Append("home").ToList();
        yield return BuiltInCommands.PageReady("home", 0.4f, pages[0]);
        for (var i = 0; i < pages.Count; i++)
        {
            var name = pages[i];
            Check(GamePages.Open(name), $"{name} didn't open");
            yield return BuiltInCommands.PageReady(name, 0.4f, pages.ElementAtOrDefault(i + 1));
            Same(name, MainWindows._instance._currentWindowName, "the open page");
        }
        ModMenu.Open();
        yield return BuiltInCommands.Ready(() => ModMenu.IsOpen, 0.2f);
        Check(ModMenu.IsOpen, "the options menu didn't open");
        Check(!GamePages.Open("squad"), "a page opened behind the options menu");
        ModMenu.Close();
    }
}
