using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PersonTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

internal static class PersonOfferTests
{
    private const string Mod = PlusTests.Mod;

    internal static void Register()
    {
        Test("a free agent, a loan and another club's signing", OtherDeals);
        Test("academy renewal and bench wage", Academy);
        Test("a short contract at the rival wage", () => PlusClauseTests.ShortBid(18, 100, true));
        Test("a long contract at the rival wage", () => PlusClauseTests.ShortBid(24, 100, false));
        Test("a long contract at 110 percent", () => PlusClauseTests.ShortBid(24, 110, true));
        Test("watchlist with a scout, removal, save and 30 days", Watch);
        Test("all combinations of the contract switches", Switches);
        Test("game window price only with a visible line", () => Window(false));
        Test("game window without room for the line", () => Window(true));
        Test("bonus returns to the ordinary price halfway", Bonus);
        Test("the wage and each extra shown before sending", Page);
        Test("clause and length in the wage the game scores", Wage);
        Test("a starting place cannot be replaced by wages", () => Place(true));
        Test("a starting place with characters switched off", () => Place(false));
        Test("only reachable terms on a star's deal page", Deal);
        Test("dated line-ups and a star at 1150 against 1700", Star);
        Test("a rival's wage for 24 months", () => PlusClauseTests.PersonBid(true));
        Test("the same rival with characters off halfway", () => PlusClauseTests.PersonBid(false));
        Test("new player in a freed place", Freed);
        Test("switch on during a day", During);
        Test("rule and unknown sections survive saves", Sections);
        Test("missing contract hook leaves no file", Missing);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("person: " + name, Mod, () => Run(run), opens: true);

        static IEnumerable<Wait> Run(Func<IEnumerable<Wait>> run)
        {
            foreach (var wait in Fresh(null)) yield return wait;
            foreach (var wait in LoanContractDateTests.WithCleanCareer(run)) yield return wait;
        }
    }

    internal static void Character(DataPlayer player, int aim, int roots)
    {
        var row = (int[])Ask("PersonCharacter", "Row", player.Id)!;
        row[0] = 100 * roots;
        row[1] = 100 * aim;
        row[8] = (row[8] & ~3) | (roots == 0 ? 1 : 0) | (aim == 0 ? 2 : 0);
    }

    private static IEnumerable<Wait> OtherDeals()
    {
        Enable();
        PlusOfferTests.On(PlusPlaceTests.Stars, PlusPlaceTests.Places, "ReleaseClauses");
        var stars = PlusPlaceTests.Best(3);
        var (free, loan, other) = (stars[0], stars[1], stars[2]);
        foreach (var p in stars) Character(p, 1, -1);
        var engine = ContractEngine.Instance;
        engine.EndContract(free, false, DepartureReason.ReleasedByClub);
        yield return Wait.Pause(.3f);
        free.DaysAsFreeAgent = 60;
        var offer = PlusOfferTests.Offer(free, free.ComputeWage(GlobalValues.TeamId, false) * 3)!;
        engine.CreateSigningContractEmail(offer);
        Check(PlusPlaceTests.IsAgreed(offer), "star gate for a free agent");
        engine.CreateContractOffer(loan, TypeContract.LOAN, 24, 0, loan.ComputeWage(GlobalValues.TeamId, false) * 3,
            GlobalValues.CurrentDate.AddDays(1), 0, 0, 0, 0, false);
        var borrowed = DataOffers.ContractOffers.Snapshot().Last(o => o.UserId == loan.Id);
        Same(NegotiationEngine.GetDurationWageMult(24, TypeContract.LOAN), NegotiationEngine.GetDurationWageMult(borrowed), "loan wage");
        engine.CreateSigningContractEmail(borrowed);
        Check(PlusPlaceTests.IsAgreed(borrowed), "a loan was refused");
        var buyer = Experiments.Rivals().First(t => t.Id != other.TeamId && !t.IsAcademy && t.GetAllPlayers().Count < 9);
        var ai = PlusTests.Offer(other, buyer.Id);
        PlusOfferTests.Near(1, PlusOfferTests.Share(ai), "AI wage");
        ContractEngine.CreateNewContractPlayer(ai);
        Same((buyer.Id, 9000), (other.TeamId, other.Salary), "AI contract");
    }

    private static IEnumerable<Wait> Academy()
    {
        Enable();
        PlusOfferTests.On(PlusPlaceTests.Stars, PlusPlaceTests.Places);
        var academy = Experiments.Academy();
        var player = academy.GetAllPlayers().Snapshot().First(p => !p.Retired && !p.WillRetire
            && !ContractEngine.IsOnLoan(p) && !DataOffers.HasActiveNegotiations(p));
        player.BirthDate = GlobalValues.CurrentDate.AddYears(-20); // At 24 the game refuses the academy outright.
        if (player.Contract is not { IsContract: true }) ComingUpTests.Hire(player);
        Same(academy.Id, player.TeamId, "team before renewal");
        Character(player, 1, 1);
        var wage = Math.Max(30000, 3 * player.ComputeWage(GlobalValues.TeamId, false));
        var offer = PlusOfferTests.Offer(player, wage, academy: true) ?? throw new TestFailed("no academy renewal");
        Same(academy.Id, MemberContract.ResolveDestinationTeamId(offer), "team on the renewal");
        Sent(offer, PlusPlaceTests.Promised("Academy", "Academy", 0d));
        Check(!Negotiations.IsRefused(offer), "required a main-team place at the academy");
        ContractEngine.Instance.CreateSigningContractEmail(offer);
        Check(PlusPlaceTests.IsAgreed(offer), "the academy player didn't agree to renew");
        foreach (var wait in BenchWage()) yield return wait;
    }

    internal static IEnumerable<Wait> BenchWage()
    {
        var bench = PlusOfferTests.Renewing();
        DataFinances.WageBudget = 10_000_000;
        GlobalValues.DataTeam.MainSquad.Remove(bench.Id);
        bench.JoinDate = GlobalValues.CurrentDate.AddDays(-90);
        bench.BenchedSinceDate = GlobalValues.CurrentDate.AddDays(-40);
        // Keep the cap on raises from giving both offers the same wage.
        bench.Contract.Salary = Math.Max(10000, bench.ComputeWage(GlobalValues.TeamId, true));
        Character(bench, 0, 0);
        var basis = bench.ComputeWage(GlobalValues.TeamId, true);
        var ordinary = bench.ComputeWage(GlobalValues.TeamId, false);
        Check(ordinary < basis, $"game gave no bench cut: {ordinary} against {basis}");
        PopupCreator.Instance.ShowOffer(bench);
        yield return PlusOfferTests.Opened();
        yield return Wait.Pause(.5f); // A new button can only be clicked once it has been rendered.
        PlusOfferTests.Field("Contract months").text = "24";
        PlusOfferTests.Field("Contract wage").text = $"{basis}";
        yield return Wait.Pause(.4f);
        PlusOfferTests.Press("Send");
        yield return PlusOfferTests.Left();
        var sent = DataOffers.ContractOffers.Snapshot().Last(o => o.UserId == bench.Id);
        Same((int)Math.Round(basis / 100d) * 100, (int)Math.Round(ordinary * NegotiationEngine.GetDurationWageMult(sent)), "bench cut");
        Set(Mod, "QPPersonality", false);
        PlusOfferTests.Near(1, PlusOfferTests.Share(sent), "ordinary bench wage with Personality off");
    }

    private static IEnumerable<Wait> Watch()
    {
        SkipIf(DataStaffs.GetMyStaffByRole(StaffRole.Scout) == null, "needs a scout");
        var player = Experiments.Players().First(p => !p.Retired && !DataSavedUsers.IsSaved(p));
        var id = player.Id;
        DataSavedUsers.Toggle(player);
        PlusPlaceTests.Days(30);
        DataStandings.Ledger.Matches.Clear(); // A friend from the career's own results would take one of the four rows.
        Enable();
        PlusPlaceTests.Days(2);
        DataSavedUsers.Toggle(player);
        PlusPlaceTests.Days(1);
        DataSavedUsers.Toggle(player);
        PlusPlaceTests.Days(15);
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        PlusPlaceTests.Days(14);
        foreach (var wait in PersonWordsTests.Page(DataPlayers.Get(id))) yield return wait;
        int Count(string text) => PersonWordsTests.Words().Count(t => t.text.Contains(text) && GamePartsTests.IsSeen(t));
        yield return Wait.Until(() => Count(": not known yet") == 4, "too early on day 29", 5f);
        PlusPlaceTests.Days(1);
        yield return Wait.Until(() => Count("Known since") == 2, "length and terms on day 30", 5f);
        Same(2, Count(": not known yet"), "other traits");
    }

    private static IEnumerable<Wait> Switches()
    {
        Enable();
        PlusTests.Enable();
        var player = PlusOfferTests.Renewing();
        Character(player, -1, 0);
        var offer = PlusOfferTests.Offer(player, 10000)!;
        var basis = player.ComputeWage(offer.TeamInput, false);
        var switches = new[] { "SigningBonus", "TitleBonus", "ReleaseClauses", PlusPlaceTests.Places, PlusPlaceTests.Stars, "LoanOptions" };
        for (var mask = 0; mask < 64; mask++)
        {
            bool On(int bit) => (mask & (1 << bit)) != 0;
            for (var i = 0; i < switches.Length; i++) Set(Mod, switches[i], On(i));
            Sent(offer, PlusOfferTests.NewTerms(On(0) ? 500 : 0, On(1) ? 500 : 0, .05));
            var wage = 10000 - (On(0) ? 500 : 0) - (On(1) ? 500 : 0) + (On(2) ? 1000 : 0);
            Same(wage, (int)Math.Round(basis * NegotiationEngine.GetDurationWageMult(offer)), $"switches {mask}");
            Check(!Negotiations.IsRefused(offer), "star rule at renewal");
        }
        Set(Mod, "QPContracts", false);
        PlusOfferTests.Near(1, PlusOfferTests.Share(offer), "terms rested");
        yield break;
    }

    private static IEnumerable<Wait> Window(bool hide)
    {
        Set(Mod, "OfferPage", false); // The game's own window.
        Enable();
        var player = PlusOfferTests.Renewing();
        Character(player, 0, 1);
        var basis = player.ComputeWage(GlobalValues.TeamId, true);
        PopupCreator.Instance.ShowOffer(player);
        var popup = PlusOfferTests.Popup;
        yield return Wait.Pause(.5f);
        popup._wageTxt.text = $"{basis}";
        popup._durationTxt.text = "12";
        yield return Wait.Pause(.3f);
        var line = popup.GetComponentsInChildren<TMPro.TMP_Text>().FirstOrDefault(t => t.text.Contains("24 months or more"));
        var shown = line?.text;
        if (line != null && hide) line.text = ""; // As when the game's advice replaces it before Send.
        if (!hide && line != null) Check(line.text.Contains("+") && !line.isTextOverflowing, "extra isn't visible");
        popup.CreateOffer();
        if (line != null && hide) // The line may be in the title, which the game doesn't fill again.
        {
            line.text = shown;
            Ask("PersonCharacter", "ClearTalk");
        }
        var sent = DataOffers.ContractOffers.Snapshot().Single(o => o.UserId == player.Id && o._isActiveNegolations);
        if (line == null || hide) PlusOfferTests.Near(1, PlusOfferTests.Share(sent), "silent change");
        else Same((int)Math.Round(basis * 1.1 / 100) * 100,
            (int)Math.Round(player.ComputeWage(sent.TeamInput, false) * NegotiationEngine.GetDurationWageMult(sent)), "visible wage");
        Set(Mod, "QPPersonality", false);
        PlusOfferTests.Near(1, PlusOfferTests.Share(sent), "off before the answer");
        ContractEngine.Instance.CreateSigningContractEmail(sent);
        if (!hide) SkipIf(line == null, "the native window had no room");
    }

    private static IEnumerable<Wait> Bonus()
    {
        Enable();
        PlusOfferTests.On(PlusOfferTests.Signing);
        var player = PlusOfferTests.Renewing();
        var basis = player.ComputeWage(GlobalValues.TeamId, true);
        Character(player, 0, -1);
        DataFinances.Club.OperationalBudget = 1_000_000;
        PopupCreator.Instance.ShowOffer(player);
        yield return PlusOfferTests.Opened();
        yield return Wait.Pause(.5f); // A new button can only be clicked once it has been rendered.
        PlusOfferTests.Field("Contract months").text = "24";
        PlusOfferTests.Field("Contract wage").text = $"{basis}";
        PlusOfferTests.Field("Term signing").text = $"{basis}";
        yield return Wait.Pause(.4f);
        PlusOfferTests.Press("Send");
        yield return PlusOfferTests.Left();
        var sent = DataOffers.ContractOffers.Snapshot().Single(o => o.UserId == player.Id && o._isActiveNegolations);
        Set(Mod, "QPPersonality", false);
        var usual = (double)player.ComputeWage(GlobalValues.TeamId, false) * NegotiationEngine.GetDurationWageMult(24);
        PlusOfferTests.Near(1 - Math.Min(.10, basis / 24d * 1.2 / usual), PlusOfferTests.Share(sent), "ordinary bonus price");
        ContractEngine.Instance.CreateSigningContractEmail(sent);
    }

    private static IEnumerable<Wait> Page()
    {
        Enable();
        PlusOfferTests.On("ReleaseClauses", PlusPlaceTests.Places);
        var player = PlusOfferTests.Renewing();
        Character(player, -1, 1);
        var basis = player.ComputeWage(GlobalValues.TeamId, true);
        PopupCreator.Instance.ShowOffer(player);
        yield return PlusOfferTests.Opened();
        var choices = PlusOfferTests.Page!.GetComponentsInChildren<UnityEngine.RectTransform>().Single(r => r.name == "Term place")
            .GetComponentInChildren<TMPro.TMP_Dropdown>();
        object? Known(string trait) => Ask("PersonCharacter", "Known", player.Id, Choice("PersonTrait", trait));
        Check(Known("Aim") != null && Known("Roots") != null && Known("Word") == null, "knowledge on opening");
        choices.value = 1;
        choices.value = 0;
        Check(Known("Word") != null, "choosing a place taught nothing");
        PlusOfferTests.Field("Contract months").text = "12";
        PlusOfferTests.Field("Contract wage").text = $"{basis}";
        yield return Wait.Pause(.4f);
        bool Says(string words) => PlusOfferTests.Page!.GetComponentsInChildren<TMPro.TMP_Text>().Any(t => t.text.Contains(words));
        Check(Says("After a missed deadline"), "missing warning");
        var extra = "+$" + Math.Round(basis * .1).ToString("N0", Translations.Culture);
        Check(Says("24 months or more") && Says("Release clause up to") && Says(extra), "missing explanations");
        PlusOfferTests.Field("Contract months").text = "24";
        PlusOfferTests.Field("Term clause").text = $"{player.TransferCost * 2}";
        yield return Wait.Pause(.4f);
        var wage = (int)Math.Round(basis * .96 / 100) * 100;
        Check(Says(wage.ToString("N0", Translations.Culture)) && !Says(extra), "stale price after editing");
        PlusOfferTests.Press("Send");
        yield return PlusOfferTests.Left();
        var sent = DataOffers.ContractOffers.Snapshot().Single(o => o.UserId == player.Id && o._isActiveNegolations);
        Same(wage, (int)Math.Round(player.ComputeWage(sent.TeamInput, false) * NegotiationEngine.GetDurationWageMult(sent)), "display and score differ");
        ContractEngine.Instance.CreateSigningContractEmail(sent);
    }

    private static void Sent(ContractOffer offer, object terms)
    {
        terms.GetType().GetProperty("Academy")!.SetValue(terms, offer.ToAcademy);
        terms.GetType().GetProperty("Reference")!.SetValue(terms, 10_000);
        Ask("PlusContracts", "Offered", offer, terms, null);
    }

    private static IEnumerable<Wait> Wage()
    {
        Enable();
        PlusOfferTests.On("ReleaseClauses");
        var player = PlusOfferTests.Renewing();
        var offer = PlusOfferTests.Offer(player, 10000)!;
        var basis = player.ComputeWage(offer.TeamInput, false);
        int Asked() => (int)Math.Round(basis * NegotiationEngine.GetDurationWageMult(offer));
        void CheckWage(int months, int expected)
        {
            offer.DurationMonth = months;
            Same(expected, Asked(), "wage the game scores");
            Same(expected, Asked(), "second look");
        }
        Character(player, -1, 1);
        var terms = PlusOfferTests.NewTerms(0, 0);
        var clause = terms.GetType().GetProperty("Clause")!;
        clause.SetValue(terms, Activator.CreateInstance(clause.PropertyType, 2 * player.TransferCost, .04d));
        Sent(offer, terms);
        CheckWage(24, 9600);
        Sent(offer, PlusOfferTests.NewTerms(0, 0));
        CheckWage(24, 11000);
        CheckWage(12, 12000);
        Set(Mod, "ReleaseClauses", false);
        CheckWage(12, 11000);
        Character(player, 0, -1);
        var shortest = Math.Max(18, NegotiationEngine.GetMinAcceptableContractMonths(player));
        CheckWage(18, 10000);
        CheckWage(shortest, 10000);
        CheckWage(24, shortest >= 24 ? 10000 : 11000);
        Set(Mod, "QPPersonality", false);
        PlusOfferTests.Near(1, PlusOfferTests.Share(offer), "ordinary wage again");
        yield break;
    }

    private static IEnumerable<Wait> Place(bool on)
    {
        Enable();
        PlusOfferTests.On(PlusPlaceTests.Places);
        var player = PlusPlaceTests.Best(1).Single();
        Character(player, 1, 0);
        var offer = PlusOfferTests.Offer(player, Math.Max(30000, 3 * player.ComputeWage(GlobalValues.TeamId, false)))!;
        Sent(offer, PlusPlaceTests.Promised("Rotation", "Starter", -.25));
        Set(Mod, PlusPlaceTests.Places, false);
        Check(!Negotiations.IsRefused(offer), "refused with promises off");
        Set(Mod, PlusPlaceTests.Places, true);
        Set(Mod, "QPPersonality", on);
        ContractEngine.Instance.CreateSigningContractEmail(offer);
        Same(!on, PlusPlaceTests.IsAgreed(offer), "three times the wage instead of a start");
        yield break;
    }

    private static IEnumerable<Wait> Deal()
    {
        Enable();
        PlusOfferTests.On(PlusPlaceTests.Stars, PlusPlaceTests.Places);
        var star = PlusPlaceTests.Best(1).Single();
        SkipIf(CaliberGate.CaliberRankOf(star.Rating, CaliberGate.BuildActiveRatingsDesc()) >= 25, "no top 25 target");
        Character(star, 1, 0);
        DataTeams.Get(star.TeamId).ERS = 1700;
        foreach (var points in new[] { 1150, 900 })
        {
            GlobalValues.DataTeam.ERS = points;
            foreach (var wait in DealPageTests.FromProfile(star)) yield return wait;
            yield return DealPageTests.Opened(); // Until then the window still has the texts from the last visit.
            yield return Wait.Pause(.5f);
            bool Says(string text) => Active<TMPro.TMP_Text>().Any(t => t.text?.Contains(text) == true);
            Check(Says("To join ") && Says("Ranking points"), "missing joining rows");
            Same(points == 1150, Says("The full wage"), "full wage route");
            Same(points == 900, Says("No terms are enough today"), "firm refusal");
            MainWindows._instance.GoBack();
            yield return Wait.Pause(.5f);
        }
        GlobalValues.DataTeam.ERS = 1150;
        var offer = PlusOfferTests.Offer(star, 3 * star.ComputeWage(GlobalValues.TeamId, false))!;
        Sent(offer, PlusPlaceTests.Promised("Starter", "Starter", 0d));
        ContractEngine.Instance.CreateSigningContractEmail(offer);
        Check(PlusPlaceTests.IsAgreed(offer), "promised starter on full wage refused");
    }

    private static IEnumerable<Wait> Star()
    {
        Enable();
        var mate = PlusPlaceTests.WithPromise("Starter");
        PlusOfferTests.On("ReleaseClauses", PlusPlaceTests.Stars);
        var star = PlusPlaceTests.Best(1).Single();
        SkipIf(CaliberGate.CaliberRankOf(star.Rating, CaliberGate.BuildActiveRatingsDesc()) >= 25, "no top 25 target");
        Character(star, -1, 0);
        GlobalValues.DataTeam.ERS = 1150;
        DataTeams.Get(star.TeamId).ERS = 1700;
        var offer = PlusOfferTests.Offer(star, star.ComputeWage(GlobalValues.TeamId, false) * 3)!;
        var terms = PlusOfferTests.NewTerms(0, 0);
        var clause = terms.GetType().GetProperty("Clause")!;
        clause.SetValue(terms, Activator.CreateInstance(clause.PropertyType, star.TransferCost, .12d));
        Ask("PlusContracts", "Offered", offer, terms, null);
        for (var i = 0; i < 10; i++)
        {
            if (i == 9)
            {
                Check(Negotiations.IsRefused(offer), "nine maps were enough");
                GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
            }
            var map = new MapOverallRecord(MapType.Mirage, GlobalValues.CurrentDate) { Id = Guid.NewGuid().ToString() };
            foreach (var id in new[] { star.Id, mate.Id }) map._playerStats[id] = new MapRecord(MapType.Mirage, map.Id, false);
            MapStatsStorage.Add(map);
            var match = new DataMatch { Id = Guid.NewGuid().ToString(), Date = GlobalValues.CurrentDate, IsMatchOver = true,
                Team1Id = star.TeamId, Team2Id = GlobalValues.TeamId, Type = TypeMatch.QUALIFICATION, SeriesType = SeriesType.Bo1 };
            match.AddMapStats(map);
            MatchStorage.Add(match);
            var row = new StandingsMatch { Date = match.Date, MatchId = match.Id, WinnerId = match.Team1Id, LoserId = match.Team2Id, WinnerLineup = new(), LoserLineup = new() };
            row.WinnerLineup.Add(star.Id);
            row.WinnerLineup.Add(mate.Id);
            DataStandings.Ledger.Matches.Add(row);
        }
        Set(Mod, "QPPersonality", false);
        Check(Negotiations.IsRefused(offer), "a team-mate counted while off");
        Enable();
        Check(!Negotiations.IsRefused(offer) && !Negotiations.IsRefused(offer), "ten maps and a clause were not enough");
        ContractEngine.Instance.CreateSigningContractEmail(offer);
        Check(PlusPlaceTests.IsAgreed(offer), "the game didn't agree");
        yield break;
    }

    private static IEnumerable<Wait> Freed()
    {
        var list = DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>();
        var removed = list.Snapshot().First(p => string.IsNullOrEmpty(p.TeamId)); // The game never leaves a gap in a squad, and day rules read those.
        DataPlayers.Remove(removed.Id);
        string added;
        try
        {
            Enable();
            var fresh = PlayerGeneration.Instance.TriggerNewPlayerManual();
            added = fresh.Id;
            list = DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>();
            Check(list[list.Count - 1].Id != fresh.Id, "fixture added at the end");
            DayAdvance.HasBegun();
        }
        finally { DataPlayers.Add(removed); }
        SaveNow();
        Check(PersonTests.People().TryGetProperty(added, out _), "missed the new player");
        yield break;
    }

    private static IEnumerable<Wait> During()
    {
        var calendar = CalendarController.Instance;
        var id = PlusTests.Players(1).Single().Id;
        calendar._dayInProgress = true;
        try
        {
            Enable();
            Check(!(bool)Ask("PersonCharacter", "Has", id)!, "read the list during the day");
        }
        finally { calendar._dayInProgress = false; }
        DayAdvance.HasBegun();
        SaveNow();
        Check(PersonTests.People().GetProperty(id)[10].GetInt32() == 1, "first day missed or missing rule");
        yield break;
    }

    private static IEnumerable<Wait> Missing()
    {
        Set(Mod, "QualityPlus", true);
        var hooks = (HashSet<Type>)typeof(QualityLib.Plugin).GetField("Complete", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        var hook = hooks.Single(t => t.Name == "SignedPatch" && t == typeof(SignedPatch));
        hooks.Remove(hook);
        try { Set(Mod, "QPPersonality", true); }
        finally { hooks.Add(hook); }
        SaveNow();
        Check(!File.Exists(FileHere), "wrote without contract tracking");
        yield break;
    }

    private static IEnumerable<Wait> Sections()
    {
        Enable();
        SaveNow();
        var slot = SlotController.CurrentSlot;
        var file = File.ReadAllText(FileHere).Insert(1, "\"Later\":{\"days\":[3,5]},");
        foreach (var wait in Load(slot, () => File.WriteAllText(FileHere, file))) yield return wait;
        SaveNow();
        foreach (var wait in Load(slot)) yield return wait;
        SaveNow();
        using var saved = JsonDocument.Parse(File.ReadAllBytes(FileHere));
        Same(5, saved.RootElement.GetProperty("Later").GetProperty("days")[1].GetInt32(), "lost later section");
        var newer = file.Replace("\"Rule\":1", "\"Rule\":99");
        foreach (var wait in Load(slot, () => File.WriteAllText(FileHere, newer))) yield return wait;
        Check(((string)Ask("PersonCharacter", "get_Status")!).Contains("newer"), "no newer rule warning");
        SaveNow();
        Same(newer, File.ReadAllText(FileHere), "changed newer file");
    }
}

internal static partial class PlusClauseTests
{
    /// <param name="percent">The wage on the page, as a share of the rival's.</param>
    internal static IEnumerable<Wait> ShortBid(int months, int percent, bool stays)
    {
        PersonTests.Enable();
        PlusOfferTests.On(Clauses, PlusPlaceTests.Places);
        var buyer = Buyer();
        var player = PlusTests.Players(20).First(p => !p.WillRetire && GlobalValues.DataTeam.MainSquad.Contains(p.Id) && !DataOffers.HasActiveNegotiations(p));
        // The shortest contract the game accepts depends on the age. The example needs 18 months or less.
        for (var age = 20; age < 36 && NegotiationEngine.GetMinAcceptableContractMonths(player) > 18; age++)
            player.BirthDate = GlobalValues.CurrentDate.AddYears(-age).AddDays(-1);
        Check(NegotiationEngine.GetMinAcceptableContractMonths(player) <= 18, "no age accepts 18 months");
        // $12,000 as in the example, or more for someone who is worth more. In thousands, so that 110 percent is exact.
        var rival = Math.Max(12000, (player.ComputeWage(buyer.Id, false) + 999) / 1000 * 1000);
        player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        PersonOfferTests.Character(player, 0, -1);
        Clause(player);
        ContractEngine.Instance.CreateAIOfferToUserPlayer(buyer, player, Fee, 24, TypeContract.FULLTIME, 0,
            GlobalValues.CurrentDate.AddDays(14), BuyerUrgency.Medium, rival);
        PopupCreator.Instance.ShowOffer(player);
        yield return PlusOfferTests.Opened();
        yield return Wait.Pause(.5f);
        PlusOfferTests.Field("Contract months").text = $"{months}";
        PlusOfferTests.Field("Contract wage").text = $"{rival / 100 * percent}"; PlusOfferTests.Field("Term clause").text = ""; // The old one can be below today's value.
        yield return Wait.Pause(.4f);
        Check(PageWords().Contains((months == 18 ? rival : rival / 100 * 110).ToString("N0", Translations.Culture)), "rival comparison");
        PlusOfferTests.Press("Send");
        yield return PlusOfferTests.Left();
        PlusPlaceTests.Days(7);
        Finish(player);
        Same(stays ? GlobalValues.TeamId : buyer.Id, player.TeamId, "short preference after a rival bid");
    }

    internal static IEnumerable<Wait> PersonBid(bool on)
    {
        PersonTests.Enable();
        var player = Ours();
        PlusOfferTests.On(PlusPlaceTests.Places);
        PersonOfferTests.Character(player, 0, 1);
        var buyer = Buyer();
        var wage = Math.Max(player.Salary, player.ComputeWage(buyer.Id, false));
        Bid(player, buyer);
        foreach (var wait in Answer(player, (int)Math.Ceiling(wage * .90m))) yield return wait;
        if (!on) Set(PlusTests.Mod, "QPPersonality", false);
        PlusPlaceTests.Days(7);
        Finish(player);
        Same(on ? GlobalValues.TeamId : buyer.Id, player.TeamId, "club after the decision");
    }
}
