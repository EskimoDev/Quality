using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>QP Finances. What the game has in its books and who is still a sponsor decide, not what Quality noted.</summary>
internal static class SponsorDealTests
{
    private const string Offer = ": choose our deal", Again = ": a new contract?", NoMore = " won't renew";

    internal static string FileHere => Path.Combine(BackupStorage.GetSlotPath(SlotController.CurrentSlot), "Mods", Mod + ".finances.json");
    internal static SponsorsEventEngine Engine => SponsorsEventEngine.Instance;
    internal static DateTime Now => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    internal static void Register()
    {
        TestCommands.Register("sponsordeal", "sponsordeal: switches QP Finances on, signs a sponsor and opens its email with the deals for a picture. Changes the open career, but doesn't save it.", Picture);
        Test("pays with no goal done, once a month", PaysOnce);
        Test("saving and loading in between", SavedBetween);
        Test("off is the game's own way", OffIsTheGame);
        Test("half of the monthly bonus", HalfBonus);
        Test("goals of the game rest, and rewards stay", GameGoals);
        Test("two careers after each other", TwoCareers);
        Test("a deal chosen in the email", Chosen);
        Test("the email says which goal Results changes", ResultsGoal);
        Test("a contract that ends", Ends);
        Test("damaged, newer and later files", BadFiles);
        Test("a sponsor who wants more reach", Reach);
        Test("off and on within a day keeps a title", SameDay);
        Test("a payday that was saved but not settled", Unsettled);
        Test("a payday without Quality", PaidByTheGame);
        Test("a goal above the limit says so", AboveLimit);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("finances sponsors " + name, Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    private static IEnumerable<Wait> Picture(string[] words)
    {
        Check(InCareer && words.Length == 0, "open a test career first, then use sponsordeal");
        ModMenu.Close();
        On();
        var sponsor = Sign();
        PlusPlaceTests.Days(1);
        yield return OpenOffer(sponsor);
    }

    internal static Wait OpenOffer(DataSponsor sponsor)
    {
        Emails.Open(DataEmails.Emails.Snapshot().Last(e => e.Subject == sponsor.Name + Offer));
        return PageReady("inbox", 0.5f);
    }

    // Steps

    internal static void On()
    {
        PlusAnswer.Yes();
        Set(Mod, "QualityPlus", true);
        Set(Mod, "QPFinances", true);
    }

    internal static List<DataSponsor> Ours() => GlobalValues.DataTeam.GetSponsors().Snapshot();

    /// <summary>One of a kind the club doesn't have yet.</summary>
    internal static DataSponsor? Free(Func<DataSponsor, bool>? which = null) => Ours().Count >= SponsorsEventEngine.MaxSponsors ? null
        : DataSponsors.List.Cast<Il2CppSystem.Collections.Generic.List<DataSponsor>>().Snapshot().FirstOrDefault(s => s.Status == SponsorStatus.Available
            && Ours().All(o => o.Type != s.Type) && which?.Invoke(s) != false);

    internal static DataSponsor Sign()
    {
        while (Ours().Count >= SponsorsEventEngine.MaxSponsors) Engine.FireSponsor(Ours()[0]);
        var sponsor = Free() ?? throw new TestFailed("there is no sponsor to sign");
        Engine.ContractSponsor(sponsor);
        Check(Engine.IsMySponsor(sponsor), "the game didn't sign the sponsor");
        return sponsor;
    }

    /// <summary>At least one sponsor with a goal that isn't done, so the game itself pays nothing for it.</summary>
    internal static DataSponsor Unfinished() => Ours().FirstOrDefault(s => !s.HasAllCompletedQuests()) ?? Sign();

    /// <summary>A new day as the game makes it: its own payment first, then the mods.</summary>
    internal static void NextDay()
    {
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        if (Now.Day == 20) Engine.SendPassiveIncome();
        DayAdvance.HasBegun();
    }

    internal static void ToThe(int day)
    {
        do NextDay();
        while (Now.Day != day);
    }

    /// <summary>What the books have from sponsors for today. A goal's reward has another text.</summary>
    internal static List<int> Income(string of = "") => DataFinances.Club.Transactions.Snapshot()
        .Where(t => t.TypeTransaction == FinanceType.SPONSOR && new DateTime(t.Date.Ticks).Date == Now && t.Description?.Contains(of == "" ? "" : $":{of}:") == true).Select(t => t.Amount).ToList();

    internal static int From(DataSponsor sponsor) => Income(sponsor.Id) is { Count: 1 } one ? one[0] : throw new TestFailed($"{Income(sponsor.Id).Count} payments from one sponsor today");

    private static void Choose(DataSponsor sponsor, string deal, int months, bool leaves = false)
    {
        var letter = JsonNode.Parse(File.ReadAllText(FileHere))!["Sponsors"]![sponsor.Id]!["Letter"]!.GetValue<int>();
        Check((bool)Ask("Finances", "Choose", sponsor.Id, letter, Choice("SponsorDeal", deal), months, leaves)!, "the email had nothing to answer");
    }

    // The tests

    private static IEnumerable<Wait> PaysOnce()
    {
        Unfinished();
        On();
        for (var month = 0; month < 2; month++)
        {
            ToThe(19);
            var before = DataFinances.Club.TotalBudget;
            NextDay();
            var sums = Ours().Select(From).ToList();
            Check(sums.All(s => s > 0), "a sponsor paid nothing");
            Same(before + sums.Sum(), DataFinances.Club.TotalBudget, $"all budgets after payday {month + 1}");
            var after = DataFinances.Club.TotalBudget;
            Engine.SendPassiveIncome();
            DayAdvance.HasBegun();
            Set(Mod, "QPFinances", false);
            Set(Mod, "QPFinances", true);
            DayAdvance.HasBegun();
            Same(after, DataFinances.Club.TotalBudget, "all budgets after payday was worked out again");
        }
        yield break;
    }

    private static IEnumerable<Wait> SavedBetween()
    {
        Unfinished();
        On();
        ToThe(19);
        SaveNow();
        var early = File.ReadAllBytes(FileHere);
        NextDay();
        var paid = Income().Count;
        Same(Ours().Count, paid, "payments");
        SaveNow();
        // Then with the file from the day before, as after a crash between the game's file and ours.
        foreach (var old in new[] { false, true })
        {
            foreach (var wait in Load(SlotController.CurrentSlot, () => { if (old) File.WriteAllBytes(FileHere, early); })) yield return wait;
            DayAdvance.HasBegun();
            Same(paid, Income().Count, old ? "payments with an older file" : "payments after loading");
        }
        ToThe(20);
        Same(Ours().Count, Income().Count, "payments in the month after");
    }

    private static IEnumerable<Wait> OffIsTheGame()
    {
        SponsorsEventEngine._lastPassiveIncomeStamp = 0; // The game keeps it from test to test.
        var sponsor = Unfinished();
        foreach (var other in Ours().Where(s => s.Id != sponsor.Id)) Engine.FireSponsor(other);
        On();
        ToThe(20);
        Check(From(sponsor) > 0, "no payment while it was on");
        Set(Mod, "QPFinances", false);
        ToThe(20);
        Same(0, Income().Count, "payments of a sponsor with an open goal while it was off");
        Trigger.SponsorGoalsMet();
        ToThe(20);
        Same(1, Income().Count, "the game's own payments once all goals are done");
        yield break;
    }

    private static IEnumerable<Wait> HalfBonus()
    {
        var money = FinancesEventEngine.Instance;
        var varies = money._monthlyVariancePercent;
        try
        {
            money._monthlyVariancePercent = new FloatRange { Min = 0f, Max = 0f };
            Set(Mod, "QPFinances", false);
            var whole = Bonus();
            On();
            var half = Bonus();
            Set(Mod, "QPFinances", false);
            Same(whole, Bonus(), "the bonus after switching off again");
            Check(whole > 0 && Math.Abs(whole / 2.0 - half) <= whole * 0.05, $"the bonus was {whole} and is {half} with it on");
        }
        finally { money._monthlyVariancePercent = varies; }
        yield break;

        int Bonus()
        {
            var before = DataFinances.Club.TotalBudget;
            money.SendMonthlyBonus();
            return DataFinances.Club.TotalBudget - before;
        }
    }

    private static IEnumerable<Wait> GameGoals()
    {
        var goals = Unfinished().SponsorQuests.Snapshot().Where(g => !g.IsCompleted).ToList();
        SkipIf(goals.Count < 2, "needs a sponsor with two open goals");
        goals[0].OnQuestCompleted(); // Earned before the option.
        On();
        goals[1].Quest.Current = goals[1].Quest.Target;
        Check(!goals[1].IsCompleted, "a goal of the game was completed while it was on");
        Check(goals[0].IsCompleted && !goals[0].IsClaimed && Engine.HasCompletedQuests(), "the reward from before is gone");
        goals[0].ClaimReward();
        Check(goals[0].IsClaimed, "the reward from before can't be claimed");
        Set(Mod, "QPFinances", false);
        Check(goals[1].IsCompleted && !goals[1].IsClaimed, "the goal didn't count again once it was off");
        yield break;
    }

    private static IEnumerable<Wait> TwoCareers()
    {
        // The first career has a sponsor on 60%.
        On();
        ToThe(12);
        var id = Sign().Id;
        NextDay();
        SaveNow();
        Choose(DataSponsors.Get(id), "Results", 12);
        ToThe(20);
        var low = From(DataSponsors.Get(id));
        SaveNow();
        // Its file is left in the slot of another career, which has a number of its own.
        foreach (var wait in Load(SlotController.CurrentSlot, () =>
        {
            var json = JsonNode.Parse(File.ReadAllText(FileHere))!;
            json["World"] = json["World"]!.GetValue<int>() == 1 ? 2 : 1;
            File.WriteAllText(FileHere, json.ToJsonString());
        })) yield return wait;
        ToThe(20);
        Check(From(DataSponsors.Get(id)) > low * 1.4, "the second career has the deal of the first");

        foreach (var wait in Fresh(null)) yield return wait;
        Check(!File.Exists(FileHere), "a new career has the file of the one before");
        Unfinished();
        ToThe(20);
        Same(Ours().Count, Income().Count, "payments in the third career");
    }

    private static IEnumerable<Wait> Chosen()
    {
        On();
        ToThe(12);
        var sponsor = Sign();
        var others = PlusPlaceTests.Mails(Offer);
        NextDay();
        Same(others + 1, PlusPlaceTests.Mails(Offer), "emails that ask for a deal");
        SaveNow();
        ToThe(20);
        var safe = From(sponsor);
        Choose(sponsor, "Results", 6);
        ToThe(20);
        // Nobody plays here, so no place adds anything.
        Check(Math.Abs(From(sponsor) - safe * 0.6) <= safe * 0.05, $"Results without a place pays {From(sponsor)}, and Safe paid {safe}");
        yield break;
    }

    private static IEnumerable<Wait> ResultsGoal()
    {
        On();
        var sponsor = Sign();
        NextDay();
        SaveNow();
        var offered = Goals("Offered");
        yield return OpenOffer(sponsor);
        var text = (offered.Count > 2 ? "Instead of the third goal: " : "One more goal: ") + "Finish 2 events in the top four.";
        yield return Wait.Until(() => Active<TMPro.TMP_Text>().Any(t => t.text?.Contains(text) == true), $"the email to say \"{text}\"", 5f);
        Choose(sponsor, "Results", 12);
        SaveNow();
        // 3 is a goal of places.
        Same(string.Join(" ", offered.Take(2).Append(3)), string.Join(" ", Goals("Goals")), "the kinds of goals in the contract");

        List<int> Goals(string of) => JsonNode.Parse(File.ReadAllText(FileHere))!["Sponsors"]![sponsor.Id]![of]!.AsArray().Select(g => g!["Kind"]!.GetValue<int>()).ToList();
    }

    private static IEnumerable<Wait> Ends()
    {
        On();
        var sponsor = Sign();
        NextDay();
        SaveNow();
        Choose(sponsor, "Safe", 6);
        for (var day = 0; day < 170 && !IsTold(); day++) NextDay();
        Check(IsTold(), "no email a month before the end");
        SaveNow();
        if (PlusPlaceTests.Mails(sponsor.Name + Again) > 0) Choose(sponsor, "Safe", 12, leaves: true);
        for (var day = 0; day < 20; day++) NextDay();
        Check(Engine.IsMySponsor(sponsor), "the sponsor left before the end");
        for (var day = 0; day < 15; day++) NextDay();
        Check(!Engine.IsMySponsor(sponsor) && sponsor.Status == SponsorStatus.Available, "the sponsor is still there after the end");
        yield break;

        bool IsTold() => PlusPlaceTests.Mails(sponsor.Name + Again) + PlusPlaceTests.Mails(sponsor.Name + NoMore) > 0;
    }

    private static IEnumerable<Wait> BadFiles()
    {
        var id = Unfinished().Id;
        On();
        SaveNow();
        var later = JsonNode.Parse(File.ReadAllText(FileHere))!;
        later["Saved"] = later["Saved"]!.GetValue<int>() + 400;
        foreach (var (text, errors) in new[] { ("{ \"World\": 0, \"Format\": 42 }", 0), (later.ToJsonString(), 0), ("{ \"Format\": 1 }", 1), ("{", 1) })
        {
            foreach (var wait in Load(SlotController.CurrentSlot, () => File.WriteAllText(FileHere, text))) yield return wait;
            Same(errors, Errors.Take().Count, $"errors with the file {text[..Math.Min(20, text.Length)]}");
            ToThe(20);
            Check(!DataSponsors.Get(id).HasAllCompletedQuests() && Income(id).Count == 0, "Quality paid by a file it can't use");
            SaveNow();
            Same(text, File.ReadAllText(FileHere), "the file after saving");
            foreach (var wait in Fresh(null)) yield return wait;
            Unfinished();
            SaveNow();
        }
    }

    private static IEnumerable<Wait> Reach()
    {
        var club = GlobalValues.DataTeam;
        var sponsor = Free(s => s.Tier == Tier.S);
        SkipIf(sponsor == null, "needs room for a free sponsor of the highest tier");
        On();
        foreach (var player in club.GetMainSquadPlayers().Snapshot()) player.PrRating = 0;
        sponsor!.Status = SponsorStatus.AwaitingResponse;
        Engine.ContractSponsor(sponsor);
        Check(!Engine.IsMySponsor(sponsor) && sponsor.Status == SponsorStatus.Unavailable, "a sponsor of the highest tier signed with an unknown club");
        Set(Mod, "QPFinances", false);
        sponsor.Status = SponsorStatus.AwaitingResponse;
        Engine.ContractSponsor(sponsor);
        Check(Engine.IsMySponsor(sponsor), "the game's yes didn't count while it was off");

        // Another mod can turn the no round. It used to come back as a no without an end.
        Engine.FireSponsor(sponsor);
        On();
        sponsor.Status = SponsorStatus.AwaitingResponse;
        Func<DataSponsor, bool> always = _ => true;
        Negotiations.SponsorAlwaysSigns += always;
        try { Engine.ContractSponsor(sponsor); }
        finally { Negotiations.SponsorAlwaysSigns -= always; }
        Check(Engine.IsMySponsor(sponsor), "another mod's yes didn't count");
        yield break;
    }

    private static IEnumerable<Wait> SameDay()
    {
        On();
        ToThe(12);
        var sponsor = Sign();
        NextDay();
        SaveNow();
        Choose(sponsor, "Results", 12);
        FanTests.Win(GlobalValues.DataTeam);
        NextDay();
        Set(Mod, "QPFinances", false);
        Set(Mod, "QPFinances", true);
        ToThe(20);
        var title = From(sponsor);
        ToThe(20);
        Check(title > From(sponsor) * 1.8, $"Results paid {title} with a title and {From(sponsor)} without");
        yield break;
    }

    private static IEnumerable<Wait> Unsettled()
    {
        Unfinished();
        On();
        ToThe(19);
        // The game's own day and save, before the mods hear of it.
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        Engine.SendPassiveIncome();
        Same(0, Income().Count, "payments before the day was settled");
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot, () => Set(Mod, "QPFinances", false))) yield return wait;
        Same(Ours().Count, Income().Count, "payments for the open day after loading with it off");
        var after = DataFinances.Club.TotalBudget;
        DayAdvance.HasBegun();
        Set(Mod, "QPFinances", true);
        DayAdvance.HasBegun();
        Same(after, DataFinances.Club.TotalBudget, "all budgets after switching on again");
    }

    private static IEnumerable<Wait> PaidByTheGame()
    {
        SponsorsEventEngine._lastPassiveIncomeStamp = 0; // The game keeps it from test to test.
        Unfinished();
        On();
        ToThe(19);
        SaveNow();
        var early = File.ReadAllBytes(FileHere);
        Set(Mod, "QPFinances", false);
        Trigger.SponsorGoalsMet();
        NextDay();
        Same(1, Income().Count, "the game's own payments");
        SaveNow();
        var after = DataFinances.Club.TotalBudget;
        // The file from the day before is what a day without Quality leaves.
        foreach (var wait in Load(SlotController.CurrentSlot, () =>
        {
            File.WriteAllBytes(FileHere, early);
            Set(Mod, "QPFinances", true);
        })) yield return wait;
        DayAdvance.HasBegun();
        Same(1, Income().Count, "payments after the game had paid");
        Same(after, DataFinances.Club.TotalBudget, "all budgets after the game had paid");
        ToThe(20);
        Same(Ours().Count, Income().Count, "payments in the month after");
    }

    private static IEnumerable<Wait> AboveLimit()
    {
        const string nothing = "Sponsor goal reached: no bonus";
        On();
        var id = Sign().Id;
        NextDay();
        SaveNow();
        Choose(DataSponsors.Get(id), "Safe", 12);
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot, () =>
        {
            var json = JsonNode.Parse(File.ReadAllText(FileHere))!;
            json["Extras"] = new JsonArray(new JsonObject { ["Day"] = json["Counted"]!.GetValue<int>(), ["Sum"] = 1_000_000_000 });
            json["Sponsors"]![id]!["Events"] = 50;
            File.WriteAllText(FileHere, json.ToJsonString());
        })) yield return wait;
        NextDay();
        Same(1, PlusPlaceTests.Mails(nothing), "emails about a goal without a bonus");
        Same(0, Income("goal").Count, "bonuses above the limit");
        NextDay();
        Same(1, PlusPlaceTests.Mails(nothing), "emails a day later");
    }
}
