using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Tests for what the library tells mods, and what it saves for them.</summary>
internal static class EventTests
{
    private const string Mod = "eskimodev.quality";

    /// <summary>One of everything a mod might keep.</summary>
    private sealed class Notes
    {
        public int Count { get; set; }
        public string Text = "";
        public Dictionary<string, List<double>> Lists { get; set; } = new();
    }

    private static readonly CareerData<Notes> Data = new(Plugin.Id);
    private static int _opened;
    private static readonly List<string> Finished = new();
    private static readonly List<Signing> Signings = new();

    internal static void Register()
    {
        GameEvents.CareerOpened += () => _opened++;
        GameEvents.MatchFinished += match => Finished.Add(match.Id);
        GameEvents.Signed += Signings.Add;

        TestCommands.Register("expect", "expect [more]: remembers today's unplayed matches, for reported. Add more to keep the ones from earlier days.", a => { if (a.Length > 0) Expect(); else StartCounting(); });
        TestCommands.Register("reported", "Checks that every match remembered with expect was reported as finished.", _ => CheckReported());

        Tests.BuiltIn("events: opening a career", Mod, CareerIsOpened, opens: true);
        Tests.BuiltIn("events: finished matches", Mod, MatchesFinish, fresh: true, after: CareerIsOpened,
            applies: () => SkipIf(OtherMods.Setting("com.gri.emskin", "GameplayChanges") == "true", "the Realism Pack's invitations hold the day until they are answered on its own page. Use expect and reported"));
        Tests.Register("events: signings and renewals", Mod, PeopleSign);
        // The rule does nothing until a test sets an answer.
        Offers.Register(Plugin.Id, offer => _answer?.Invoke(offer) ?? OfferReply.Leave);
        Tests.Register("offers: a bid for your player", Mod, BidsAreAnswered);
        Tests.Register("offers: agreed terms", Mod, TermsAreAnswered);
        Tests.BuiltIn("skip summary: money, matches and answers", Mod, SkipIsReported, fresh: true,
            applies: QualityTests.NeedsGameInvitations);
        Tests.Register("conditions: amounts are read", Mod, () => { AmountsAreRead(); return Enumerable.Empty<Wait>(); });
        Tests.BuiltIn("conditions: answers follow them", Mod, () => { AnswersFollowConditions(); return Enumerable.Empty<Wait>(); },
            applies: () => SkipIf(OtherMods.Setting("com.gri.emskin", "GameplayChanges") == "true", "the Realism Pack books travel itself"));
        Tests.Register("conditions: mistakes ask the player", Mod, () => { MistakesAsk(); return Enumerable.Empty<Wait>(); });
        Tests.Register("messages: shown, clicked and gone", Mod, MessagesShow);
        Tests.Register("windows: a mod's own window", Mod, OwnWindow);
        TestCommands.Register("message", "message <text>: shows a message in the corner for ten seconds.", a => Messages.Show(string.Join(' ', a), 10f, "Show me", () => ModMenu.Open(Window)));
        Tests.Register("saved data: kept with the career", Mod, DataIsKept, fresh: true);
        Tests.BuiltIn("saved data: a damaged file", Mod, DamagedData, fresh: true, after: DataIsKept);
    }

    private static IEnumerable<Wait> CareerIsOpened()
    {
        var before = _opened;
        foreach (var wait in BuiltInCommands.Fresh(null)) yield return wait;
        Same(1, _opened - before, "times a career was opened");
        Situation.Clear();
        yield return Wait.Until(() => GamePages.Open("squad"), "the loading screen to go away", 10f);
        yield return BuiltInCommands.PageReady("squad", 0.5f, "home");
        Same("squad", MainWindows._instance._currentWindowName, "the open page");
        GamePages.Open("home");
        yield return BuiltInCommands.PageReady("home", 0.5f);
        Same("home", MainWindows._instance._currentWindowName, "the open page");
        Same(1, _opened - before, "times a career was opened, after changing pages");
        foreach (var wait in FinishClean(() => Same(2, _opened - before, "times a career was opened, after going to the main menu and back"), InMenu)) yield return wait;

        static void InMenu()
        {
            var refused = false;
            try { _ = Data.Value; }
            catch (InvalidOperationException) { refused = true; }
            Check(refused, "career data could be read in the main menu");
        }
    }

    private static bool HasResult(DataMatch match) => match.Team1Score + match.Team2Score > 0;

    private static readonly Dictionary<string, DataMatch> Scheduled = new();

    /// <summary>Remembers today's matches that still have to be played.</summary>
    private static void Expect()
    {
        foreach (var match in GlobalValues.TodayMatches.Snapshot().Where(m => !HasResult(m))) Scheduled[match.Id] = match;
    }

    private static void CheckReported()
    {
        var played = Scheduled.Values.Where(HasResult).Select(m => m.Id).ToList();
        Check(played.Count > 0, $"none of {Scheduled.Count} matches were played, so this proves nothing");
        var missed = played.Except(Finished).ToList();
        Check(missed.Count == 0, $"{missed.Count} of {played.Count} played matches were not reported");
        Same(Finished.Distinct().Count(), Finished.Count, "matches reported, without repeats");
        TestCommands.Print($"{played.Count} matches played, {Finished.Count} reported");
    }

    private static void StartCounting()
    {
        Scheduled.Clear();
        Finished.Clear();
        Expect();
    }

    private static IEnumerable<Wait> MatchesFinish()
    {
        StartCounting();
        for (var day = 0; day < 3; day++)
        {
            Situation.Clear();
            Expect();
            var today = GlobalValues.CurrentDate.Ticks / TimeSpan.TicksPerDay;
            foreach (var wait in QualityTests.AdvanceWithoutPause(skip: false)) yield return wait;
            Same(today + 1, GlobalValues.CurrentDate.Ticks / TimeSpan.TicksPerDay, "the day after Continue");
        }
        yield return Wait.Pause(0.2f);
        CheckReported();
    }

    private static IEnumerable<Wait> PeopleSign()
    {
        Signings.Clear();
        var club = GlobalValues.DataTeam;
        var newcomer = Experiments.Players().First();
        var (old, today) = (newcomer.TeamId, GlobalValues.CurrentDate);
        ContractEngine.CreateNewContractPlayer(new ContractOffer(today, 24, newcomer, club.Id, 9000, 0, TypeContract.FULLTIME, 0));
        yield return Wait.Pause(0.3f);
        Same(club.Id, newcomer.TeamId, "the new player's team");
        Same(1, Signings.Count, "signings reported");
        Same(newcomer.Id, Signings[0].Person.Id, "who signed");
        Same(old, Signings[0].From?.Id, "the team they came from");
        Same(club.Id, Signings[0].To?.Id, "the team they joined");
        Check(!Signings[0].IsRenewal && !Signings[0].IsLoan, "a transfer was reported as a renewal or a loan");

        Signings.Clear();
        ContractEngine.CreateNewContractPlayer(new ContractOffer(today, 24, newcomer, club.Id, 9500, 0, TypeContract.FULLTIME, 0));
        yield return Wait.Pause(0.3f);
        Same(1, Signings.Count, "renewals reported");
        Check(Signings[0].IsRenewal, "a renewal was not reported as one");
    }

    private static IEnumerable<Wait> SkipIsReported()
    {
        Situation.Clear();
        Tests.Set(Mod, "UnallocatedFunds", "Marketing");
        Tests.Set(Mod, "Summary", "Window");
        Career.AddMoney(BudgetType.UNALLOCATED, 7000);
        var (marketing, from) = (Situation.Budget(BudgetType.MARKETING), new DateTime(GlobalValues.CurrentDate.Ticks).Date);
        var previous = Skips.Last;
        foreach (var wait in QualityTests.AdvanceWithoutPause(skip: true)) yield return wait;
        yield return BuiltInCommands.Ready(() => Skips.Last != previous && ModMenu.IsOpen, 0.3f);
        Check(Skips.Last != previous, "no new skip report");
        var report = Skips.Last ?? throw new TestFailed("there is no report");
        var to = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
        Check(report.Days > 0, "no days were skipped");
        Same((from, to), (report.From, report.To), "the days covered");
        Same((marketing, Situation.Budget(BudgetType.MARKETING)), report.Budgets[BudgetType.MARKETING], "the marketing budget before and after");
        Same((7000, 0), report.Budgets[BudgetType.UNALLOCATED], "unallocated money before and after");
        Same(1, report.Done.Count(d => d.Text == "Moved $7,000 to Marketing"), "lines about the money that was moved");
        Check(ModMenu.IsOpen, "the summary didn't open");
        Check(BuiltInCommands.Active<TMPro.TextMeshProUGUI>().Any(t => t.text.Contains("Moved $7,000 to Marketing")), "the summary doesn't list what was done");
        ModMenu.Close();
    }

    private static void AmountsAreRead()
    {
        foreach (var (text, amount) in new (string, long?)[] { ("50000", 50_000), ("$50,000", 50_000), ("200K", 200_000), ("1.5m", 1_500_000), ("1,500K", 1_500_000), ("0,5M", null), ("1,5M", null), ("50,00", null), ("1,0000", null), ("1.5.5", null), ("50KK", null), ("1" + new string('0', 24) + "M", null), (new string('9', 60), null), ("0", 0), ("", null), ("lots", null), ("-5", null), ("K", null) })
            Same(amount, Conditions.Read(text), $"\"{text}\" as an amount");
    }

    private static void AnswersFollowConditions()
    {
        Career.AddMoney(BudgetType.OPERATIONAL, 3_000_000);
        var operating = Situation.Budget(BudgetType.OPERATIONAL);

        // A hotel is only accepted with enough money. Otherwise it is left to the player, or declined.
        Tests.Set(Mod, "FiveStarHotels", "Accept");
        Tests.Set(Mod, "FiveStarHotelsIf", "Operating budget");
        Tests.Set(Mod, "FiveStarHotelsAmount", "900M");
        void Hotel() { Situation.Clear(); BuiltInCommands.Chat(DialogSubject.five_star_hotel, StaffRole.EventManager); }
        Hotel();
        Check(Situation.DayIsHeld() && Situation.OpenChats == 1, "a hotel was accepted although there wasn't enough money");
        Tests.Set(Mod, "FiveStarHotelsOtherwise", "Decline");
        Check(!Situation.DayIsHeld(), "a hotel still held the day up with Decline as the other answer");
        var normal = operating - Situation.Budget(BudgetType.OPERATIONAL); // The game books an ordinary hotel instead.
        operating = Situation.Budget(BudgetType.OPERATIONAL);
        Tests.Set(Mod, "FiveStarHotelsAmount", "lots");
        Tests.Set(Mod, "FiveStarHotelsOtherwise", "AskMe");
        Hotel();
        Check(Situation.DayIsHeld(), "a hotel was accepted with an amount that can't be read");
        Tests.Set(Mod, "FiveStarHotelsAmount", "1M");
        Check(!Situation.DayIsHeld(), "a hotel was not accepted although there was enough money");
        Check(operating - Situation.Budget(BudgetType.OPERATIONAL) > normal, "the five-star hotel was not paid for");

        // A small fine is paid, a large one goes to court.
        Tests.Set(Mod, "LegalCases", "PayFine");
        Tests.Set(Mod, "LegalCasesIf", "The fine");
        Tests.Set(Mod, "LegalCasesIs", false);
        Tests.Set(Mod, "LegalCasesAmount", "1");
        Check(Trigger.LegalCase(), "no legal case could be sent");
        Check(Situation.DayIsHeld(), "a fine over the limit was answered before anyone chose what to do then");
        Tests.Set(Mod, "LegalCasesOtherwise", "GoToCourt");
        foreach (var (limit, paid) in new[] { ("900M", true), ("1", false) })
        {
            Situation.Clear();
            Tests.Set(Mod, "LegalCasesAmount", limit);
            Check(Trigger.LegalCase(), "no legal case could be sent");
            var before = Situation.Budget(BudgetType.OPERATIONAL);
            Check(!Situation.DayIsHeld(), "a legal case still held the day up");
            Same(paid, Situation.Budget(BudgetType.OPERATIONAL) < before, $"whether a fine was paid with a limit of {limit}");
        }
    }

    /// <summary>Whatever is chosen for "otherwise", a condition that can't be read must never answer for the player.</summary>
    private static void MistakesAsk()
    {
        Career.AddMoney(BudgetType.OPERATIONAL, 3_000_000);
        foreach (var (setting, value) in new[] { ("Amount", "50KK"), ("Amount", ""), ("Amount", "lots"), ("If", "The fien") })
        {
            void Condition(string key, string fact, string otherwise)
            {
                Tests.Set(Mod, key + "If", fact);
                Tests.Set(Mod, key + "Amount", "50K");
                Tests.Set(Mod, key + "Otherwise", otherwise);
                Tests.Set(Mod, key + setting, value);
            }
            var what = $"{setting} set to \"{value}\"";

            Situation.Clear();
            Tests.Set(Mod, "LegalCases", "PayFine");
            Condition("LegalCases", "The fine", "GoToCourt");
            Check(Trigger.LegalCase(), "no legal case could be sent");
            var before = Situation.Budget(BudgetType.OPERATIONAL);
            Check(Situation.DayIsHeld() && Situation.WaitingEmails == 1, $"a legal case was answered with {what}");
            Same(before, Situation.Budget(BudgetType.OPERATIONAL), $"the operating budget with {what}");

            if (OtherMods.Setting("com.gri.emskin", "GameplayChanges") == "true") continue; // The Realism Pack books travel itself.
            foreach (var (key, chat) in new[] { ("FiveStarHotels", DialogSubject.five_star_hotel), ("BusinessClassFlights", DialogSubject.business_class_tickets) })
            {
                Situation.Clear();
                Tests.Set(Mod, key, "Accept");
                Condition(key, "Operating budget", "Decline");
                BuiltInCommands.Chat(chat, StaffRole.EventManager);
                Check(Situation.DayIsHeld() && Situation.OpenChats == 1, $"{key} was answered with {what}");
            }
        }
    }

    private static readonly MenuPage Window = ModMenu.Window(Plugin.Id, "Transfer list").Header("Players").Note("Two players are listed.").Button("First player", "Remove", () => { });

    private static IEnumerable<Wait> MessagesShow()
    {
        var clicked = 0;
        Messages.Show("Stays for a while", 30f, "Do it", () => clicked++);
        System.Threading.Tasks.Task.Run(() => Messages.Show("From another thread", 1f));
        yield return Wait.Until(() => Messages.Count == 2, "two messages", 3f);
        yield return Wait.Until(() => Messages.Count == 1, "the short message to go away", 3f);
        Overlay.Root.Find("Message").Find("Action").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
        yield return Wait.Until(() => Messages.Count == 0, "the clicked message to go away", 3f);
        Same(1, clicked, "times the button's code ran");
        for (var i = 0; i < 6; i++) Messages.Show($"Message {i}", 2f);
        yield return Wait.Pause(0.2f);
        Same(4, Messages.Count, "messages at once");
        yield return Wait.Until(() => Messages.Count == 0, "every message to go away", 5f);
    }

    private static IEnumerable<Wait> OwnWindow()
    {
        var listed = 2;
        var window = ModMenu.Window("test", "Players for sale");
        void Fill()
        {
            window.Clear().Note(() => $"{listed} listed");
            for (var i = 0; i < listed; i++) window.Button($"Player {i}", "Remove", () => { listed--; Fill(); ModMenu.Refresh(); });
        }
        bool Shows(string text) => BuiltInCommands.Active<TMPro.TextMeshProUGUI>().Any(t => string.Equals(t.text, text, StringComparison.OrdinalIgnoreCase));

        Fill();
        ModMenu.Open(window);
        yield return BuiltInCommands.Ready(() => MenuWindow.Current?.Page == window && Shows("2 listed"), 0.1f);
        Check(Shows("Players for sale") && Shows("2 listed") && Shows("Player 1"), "the window doesn't show its title and rows");
        Check(!Shows("Skip day"), "the window lists the options pages");
        BuiltInCommands.Click("Player 1");
        yield return BuiltInCommands.Ready(() => Shows("1 listed") && !Shows("Player 1"), 0.1f);
        Check(Shows("1 listed") && !Shows("Player 1"), "the window didn't change after a click");
        ModMenu.Close();
        ModMenu.Open();
        yield return BuiltInCommands.Ready(() => ModMenu.IsOpen && MenuWindow.Current?.Page != window, 0.1f);
        Check(!Shows("Players for sale"), "the menu opened the window instead of the options");
        ModMenu.Close();
    }

    private static Func<PendingOffer, OfferReply>? _answer;

    /// <summary>Has a club bid for one of the player's people, and returns the offer as it waits in the inbox.</summary>
    private static PendingOffer Bid(DataPlayer player)
    {
        foreach (var buyer in Experiments.Rivals().Take(40).ToList())
        {
            ContractEngine.Instance.CreateAIOfferToUserPlayer(buyer, player, 400_000, 24, TypeContract.FULLTIME, 0, GlobalValues.CurrentDate.AddDays(5), BuyerUrgency.Low, 5000);
            if (Offers.Pending.FirstOrDefault(o => o.Person.Id == player.Id) is { } offer) return offer;
        }
        throw new TestFailed($"no club would bid for {player.Nick} on {new DateTime(GlobalValues.CurrentDate.Ticks):d MMM yyyy}, in talks: {DataOffers.HasActiveNegotiations(player)}, on loan: {ContractEngine.IsOnLoan(player)}, waiting offers: {Offers.Pending.Count()}");
    }

    /// <summary>Answers what is waiting, as Continue would, and says whether an offer is left. Something else may still hold the day up.</summary>
    private static bool OffersRemain()
    {
        CalendarController.Instance.CheckForEvents();
        return Offers.Pending.Any();
    }

    private static bool IsAgreed(DataUser person) => DataOffers.ContractTransfers.Snapshot().Any(o => o.UserId == person.Id);

    private static IEnumerable<Wait> BidsAreAnswered()
    {
        var players = GlobalValues.DataTeam.GetAllPlayers().Snapshot().ToList();
        try
        {
            Situation.Clear();
            var asked = new List<PendingOffer>();
            _answer = offer => { asked.Add(offer); return OfferReply.Leave; };
            var bid = Bid(players[0]);
            Check(Situation.DayIsHeld() && Offers.Pending.Any(), "a bid didn't hold the day up without an answer");
            Same(OfferKind.BidForYours, bid.Kind, "the kind of offer");
            Same(400_000, bid.Price, "the price");
            Same(GlobalValues.TeamId, bid.From?.Id, "the club they are at");
            Check(asked.Count > 0, "the rule was not asked");

            _answer = _ => OfferReply.Decline;
            Check(!OffersRemain(), "a declined bid is still waiting");
            Check(!IsAgreed(players[0]), "a declined bid was agreed");

            _answer = null;
            Bid(players[1]);
            _answer = offer => offer.Price >= 300_000 ? OfferReply.Accept : OfferReply.Decline;
            Check(!OffersRemain(), "an accepted bid is still waiting");
            Check(IsAgreed(players[1]), "the accepted sale was not agreed");
            var deal = DataOffers.ContractTransfers.Snapshot().First(o => o.UserId == players[1].Id);
            Same(400_000, deal.TransferPrice, "the fee agreed");

            _answer = null;
            Bid(players[2]);
            _answer = _ => OfferReply.Ask(900_000);
            Check(!OffersRemain(), "the bid is still waiting after a counter offer");
            Check(!IsAgreed(players[2]), "a counter offer was agreed at once");
            Same(900_000, DataOffers.TransferOffers.Snapshot().Last(o => o.UserId == players[2].Id).TransferPrice, "the price asked");
        }
        finally { _answer = null; }
        yield return Wait.Pause(0.1f);
        Check(!PopupCreator.Instance._popupTransferOffer.gameObject.activeInHierarchy, "a window was left open");
        Check(MainWindows._instance._currentWindowName != "transfers", "the transfers page was opened");
    }

    private static IEnumerable<Wait> TermsAreAnswered()
    {
        try
        {
            Situation.Clear();
            Tests.Set(Mod, "Cheats:Enabled", true);
            Tests.Set(Mod, "OffersAccepted", true);
            foreach (var (answer, joins) in new[] { (OfferReply.Decline, false), (OfferReply.Accept, true) })
            {
                _answer = null;
                foreach (var person in Experiments.Players().Take(12).ToList())
                {
                    ContractEngine.Instance.CreateContractOffer(person, TypeContract.FULLTIME, 24, 1, 20_000, GlobalValues.CurrentDate.AddDays(3), 0, 0, 0, 0, false);
                    if (Experiments.Newest(DataOffers.ContractOffers) is { } made && made.UserId == person.Id) ContractEngine.Instance.CreateSigningContractEmail(made);
                    if (Offers.Pending.Any()) break;
                }
                var terms = Offers.Pending.FirstOrDefault() ?? throw new TestFailed("nobody answered an offer of terms");
                SkipIf(terms.Kind == OfferKind.Haggling && OtherMods.Setting("com.gri.emskin", "GameplayChanges") == "true", "with the Realism Pack this player wants to haggle");
                Same(OfferKind.TermsAgreed, terms.Kind, "the kind of offer");
                Same(20_000, terms.Wage, "the wage");
                Check(Situation.DayIsHeld() && Offers.Pending.Any(), "agreed terms didn't hold the day up without an answer");
                _answer = _ => answer;
                Check(!OffersRemain(), $"terms are still waiting after {(joins ? "accepting" : "declining")}");
                Same(joins, IsAgreed(terms.Person), "whether the signing was agreed");
            }
        }
        finally { _answer = null; }
        yield return Wait.Pause(0.1f);
        Check(MainWindows._instance._currentWindowName != "transfers", "the transfers page was opened");
    }

    private static void Save()
    {
        var career = Path.Combine(BackupStorage.GetSlotPath(SlotController.CurrentSlot), "SlotData.mpack");
        var before = File.GetLastWriteTimeUtc(career);
        SlotController.AutoSave();
        SaveWriter.WaitForPendingSave();
        Check(File.GetLastWriteTimeUtc(career) > before, "the game didn't save the career");
    }

    private static IEnumerable<Wait> DataIsKept()
    {
        var slot = SlotController.CurrentSlot;
        Same(0, Data.Value.Count, "the count in a new career");
        Data.Value.Count = 7;
        Data.Value.Text = "Zoë \"one\"";
        Data.Value.Lists["a"] = new() { 1.5, 2 };
        Save();
        Check(File.Exists(Data.FilePath), "the save has no file for the mod");
        BackupStorage.Create("quality-test", BackupType.Manual, slot, GlobalValues.CurrentDate, "Quality test");

        Data.Value.Count = 8; // Not saved, so it has to be gone after loading.
        foreach (var wait in BuiltInCommands.Load(slot)) yield return wait;
        Same(7, Data.Value.Count, "the count after loading");
        Same("Zoë \"one\"", Data.Value.Text, "the text after loading");
        Same(3.5, Data.Value.Lists["a"].Sum(), "the list after loading");

        Data.Value.Count = 9;
        Save();
        foreach (var wait in BuiltInCommands.Load(slot, () => Check(BackupStorage.Restore("quality-test", slot), "the backup could not be restored"))) yield return wait;
        Same(7, Data.Value.Count, "the count after going back to a backup");

        foreach (var wait in FinishClean(() => Same(0, Data.Value.Count, "the count in a career that never had any"))) yield return wait;
    }

    private static IEnumerable<Wait> DamagedData()
    {
        var slot = SlotController.CurrentSlot;
        Data.Value.Count = 3;
        Save();
        var file = Data.FilePath;
        Check(!File.Exists(file + ".unreadable"), "an old copy of the damaged file is already there");
        foreach (var wait in BuiltInCommands.Load(slot, () => File.WriteAllText(file, "{ \"Count\": 3, "))) yield return wait;
        Same(0, Data.Value.Count, "the count when the file can't be read");
        Check(File.Exists(file + ".unreadable"), "the damaged file was not kept");
        Same(1, Errors.Take().Count, "errors logged");
    }
}
