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

        Tests.Register("events: opening a career", Mod, CareerIsOpened);
        Tests.Register("events: finished matches", Mod, MatchesFinish, fresh: true);
        Tests.Register("events: signings and renewals", Mod, PeopleSign, fresh: true);
        // The rule does nothing until a test sets an answer.
        Offers.Register(Plugin.Id, offer => _answer?.Invoke(offer) ?? OfferReply.Leave);
        Tests.Register("offers: a bid for your player", Mod, BidsAreAnswered, fresh: true);
        Tests.Register("offers: agreed terms", Mod, TermsAreAnswered, fresh: true);
        Tests.Register("messages: shown, clicked and gone", Mod, MessagesShow);
        Tests.Register("windows: a mod's own window", Mod, OwnWindow);
        TestCommands.Register("message", "message <text>: shows a message in the corner for ten seconds.", a => Messages.Show(string.Join(' ', a), 10f, "Show me", () => ModMenu.Open(Window)));
        Tests.Register("saved data: kept with the career", Mod, DataIsKept, fresh: true);
        Tests.Register("saved data: a damaged file", Mod, DamagedData, fresh: true);
    }

    private static IEnumerable<Wait> CareerIsOpened()
    {
        var before = _opened;
        foreach (var wait in BuiltInCommands.Fresh(null)) yield return wait;
        Same(1, _opened - before, "times a career was opened");
        GamePages.Open("squad");
        yield return Wait.Pause(0.5f);
        GamePages.Open("home");
        yield return Wait.Pause(0.5f);
        Same(1, _opened - before, "times a career was opened, after changing pages");
        foreach (var wait in BuiltInCommands.MainMenu()) yield return wait;
        var refused = false;
        try { _ = Data.Value; }
        catch (InvalidOperationException) { refused = true; }
        Check(refused, "career data could be read in the main menu");
        foreach (var wait in BuiltInCommands.Fresh(null)) yield return wait;
        Same(2, _opened - before, "times a career was opened, after going to the main menu and back");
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
        SkipIf(OtherMods.Setting("com.gri.emskin", "GameplayChanges") == "true", "the Realism Pack's invitations hold the day until they are answered on its own page. Use expect and reported");
        StartCounting();
        for (var day = 0; day < 3; day++)
        {
            Situation.Clear();
            Expect();
            foreach (var wait in BuiltInCommands.Advance(skip: false)) yield return wait;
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
        for (var i = 0; i < 6; i++) Messages.Show($"Message {i}", 0.5f);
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
        bool Shows(string text) => BuiltInCommands.Active<TMPro.TextMeshProUGUI>().Any(t => t.text == text);

        Fill();
        ModMenu.Open(window);
        yield return Wait.Pause(0.1f);
        Check(Shows("Players for sale") && Shows("2 listed") && Shows("Player 1"), "the window doesn't show its title and rows");
        Check(!Shows("Skip day"), "the window lists the options pages");
        BuiltInCommands.Click("Player 1");
        yield return Wait.Pause(0.1f);
        Check(Shows("1 listed") && !Shows("Player 1"), "the window didn't change after a click");
        ModMenu.Close();
        ModMenu.Open();
        yield return Wait.Pause(0.1f);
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
        throw new TestFailed("no club would bid");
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
        foreach (var wait in BuiltInCommands.MainMenu()) yield return wait;
        Check(BackupStorage.Restore("quality-test", slot), "the backup could not be restored");
        foreach (var wait in BuiltInCommands.Load(slot)) yield return wait;
        Same(7, Data.Value.Count, "the count after going back to a backup");

        foreach (var wait in BuiltInCommands.Fresh(null)) yield return wait;
        Same(0, Data.Value.Count, "the count in a career that never had any");
    }

    private static IEnumerable<Wait> DamagedData()
    {
        var slot = SlotController.CurrentSlot;
        Data.Value.Count = 3;
        Save();
        var file = Data.FilePath;
        foreach (var wait in BuiltInCommands.MainMenu()) yield return wait;
        File.WriteAllText(file, "{ \"Count\": 3, ");
        foreach (var wait in BuiltInCommands.Load(slot)) yield return wait;
        Same(0, Data.Value.Count, "the count when the file can't be read");
        Check(File.Exists(file + ".unreadable"), "the damaged file was not kept");
        Same(1, Errors.Take().Count, "errors logged");
    }
}
