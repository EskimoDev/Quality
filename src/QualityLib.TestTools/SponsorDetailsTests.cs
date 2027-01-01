using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlayerCareerTests;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.SponsorDealTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

internal static partial class SponsorsPageTests
{
    internal static void RegisterDetails()
    {
        Test("preview and actual payments", Preview);
        Test("asks through the game", Request);
        Test("unavailable, same type and full", Blocked);
        Test("old reward, tabs and switch", OldReward);
        Test("signed contract window", ContractWindow);
    }

    private static ChooseOfSponsors Chooser => Window._overview._sponsors;
    private static Transform? Details => Window.transform.Find("Quality overview");
    private static RectTransform InDetails(string name) => Details?.GetComponentsInChildren<RectTransform>().FirstOrDefault(r => r.name == name)
        ?? throw new TestFailed($"missing {name} on Overview");
    private static bool Wants(DataSponsor sponsor) => Ask("Finances", "Wants", sponsor) is true;
    private static string Money(int amount) => (string)Ask("Deal", "Money", (long)amount)!;
    private static bool Seen(Component item) => item.gameObject.activeInHierarchy && item.GetComponentsInParent<CanvasGroup>().All(g => g.alpha > 0.01f);

    private static IEnumerable<Wait> SelectBrand(DataSponsor brand)
    {
        Chooser.ChooseSponor(brand);
        yield return Wait.Pause(Calm);
        Check(Texts(Details).Contains(brand.Name.ToUpperInvariant()), $"no details for {brand.Name}");
        Check(!Seen(Chooser._revenue) && Chooser._questViews.Snapshot().All(v => !Seen(v)), "old income or goals are visible");
    }

    private static IEnumerable<Wait> Preview()
    {
        On();
        ToThe(12);
        var brand = Free(s => s.Tier == Tier.D && Wants(s)) ?? throw new TestFailed("no interested sponsor");
        foreach (var wait in Open(Overview)) yield return wait;
        SaveNow();
        var book = File.ReadAllText(FileHere);
        var before = (brand.Status, brand.ResponseDate.Ticks, brand.NextDateAvailable.Ticks, DataFinances.Club.Transactions.Count);
        Same(Roll(false), Roll(true), "game rolls and ids after a preview");
        foreach (var wait in SelectBrand(brand)) yield return wait;
        Same(before, (brand.Status, brand.ResponseDate.Ticks, brand.NextDateAvailable.Ticks, DataFinances.Club.Transactions.Count), "looking changed the sponsor or the books");
        SaveNow();
        Same(book, File.ReadAllText(FileHere), "looking changed the saved book");

        // Between the game's change of date and settlement, just when a real answer arrives.
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        brand = Free(s => s.Tier == Tier.D && Wants(s)) ?? throw new TestFailed("no interested sponsor today");
        foreach (var wait in SelectBrand(brand)) yield return wait;
        var shown = Texts(Details);
        string Guaranteed(string kind) => shown.SkipWhile(t => t != kind).Skip(2).First();
        Check(shown.Contains("Interested today") && shown.Any(t => t.Contains("turn you down")), "today's interest looks certain");
        var events = int.Parse(Regex.Match(shown.First(t => t.StartsWith("Play ")), @"\d+").Value);
        brand.Status = SponsorStatus.AwaitingResponse;
        Engine.ContractSponsor(brand);
        Check(Engine.IsMySponsor(brand), "an interested sponsor did not sign today");
        DayAdvance.HasBegun();
        yield return Wait.Pause(Calm);
        foreach (var wait in Press(InDetails("Tabs").GetChild(Offers))) yield return wait;
        Same(3, Starting("Deal ").Length, "offered deals");
        foreach (var kind in new[] { "Safe", "Audience", "Results" })
            Same(Guaranteed(kind), Texts(Part($"Deal {kind}")).First(t => t.StartsWith("$")), $"guaranteed amount on {kind}");
        foreach (var wait in Press(Starting("Tab ")[Overview])) yield return wait;
        Check(Answer(brand, "Safe", 12), "no offer to sign");
        yield return Wait.Pause(Calm);
        Check(Texts(Details).Contains("Safe deal"), "settlement did not refresh Overview");
        foreach (var wait in Press(InDetails("View contract"))) yield return wait;
        var actual = Texts(Contract());
        static string[] Goals(string[] texts) => texts.Where(t => t.StartsWith("Play ") || t.Contains("last day")).ToArray();
        Check(Goals(actual).SequenceEqual(Goals(shown)), "the signed goals differ from the preview");
        foreach (var wait in Press(CloseButton())) yield return wait;
        for (var i = 0; i < events; i++) FanTests.Win(GlobalValues.DataTeam);
        NextDay();
        var bonus = DataFinances.Club.Transactions.Snapshot().Single(t => t.Description?.Contains($"[QP:goal:{brand.Id}:") == true).Amount;
        Check(shown.Any(t => t.Contains(Money(bonus))), "the goal paid a different bonus");
        ToThe(20);
        Same(Guaranteed("Safe"), Money(From(brand)), "first Safe payment");

        (int, string) Roll(bool look)
        {
            var scope = MyRandom.OpenScope(917, 1);
            try
            {
                if (look) Ask("Finances", "Preview", brand);
                return (MyRandom.Range(0, 1000000), MyRandom.NewId());
            }
            finally { scope.Dispose(); }
        }
    }

    private static IEnumerable<Wait> Request()
    {
        On();
        LowerPopularity();
        // A very good event manager leaves no bad luck.
        DataStaffs.GetMyStaffByRole(StaffRole.EventManager)?.Attributes.SetValue(AttributeType.Eventorganization, 1, false, false);
        foreach (var wait in Open(Overview)) yield return wait;
        var unlucky = Free(s => s.Tier == Tier.D && !Wants(s)) ?? throw new TestFailed("no unlucky sponsor");
        foreach (var wait in SelectBrand(unlucky)) yield return wait;
        Check(Texts(Details).Any(t => t.Contains("big enough")) && !Texts(Details).Any(t => t.Contains("short")), "bad luck cost points");
        var brand = Free(s => s.Tier == Tier.S)!;
        foreach (var wait in SelectBrand(brand)) yield return wait;
        Check(Texts(Details).Any(t => t.Contains("points short")) && Texts(Details).Any(t => t.Contains("say no today")), "no shortfall or warning");
        NativeTests.Press(InDetails("Ask sponsor"));
        var question = PopupCreator.Instance._popupYesNo;
        yield return Wait.Until(() => question.gameObject.activeInHierarchy, "the game's confirmation", 5f);
        Same(SponsorStatus.Available, brand.Status, "sent before confirmation");
        question.ClickButtonYes();
        yield return Wait.Until(() => brand.Status == SponsorStatus.AwaitingResponse && Texts(Details).Contains("Already asked"), "the game's request", 5f);
        Check(brand.ResponseDate.Ticks > GlobalValues.CurrentDate.Ticks && !CanAsk(), "no response date or can ask twice");
        PopupCreator.Instance._offerSendedPopup.gameObject.SetActive(false);
    }

    private static bool CanAsk() => InDetails("Ask sponsor").GetComponentInChildren<Button>(true).interactable;

    private static IEnumerable<Wait> Blocked()
    {
        On();
        if (Ours().Count == 0) SignOne();
        var all = DataSponsors.List.Cast<Il2CppSystem.Collections.Generic.List<DataSponsor>>().Snapshot();
        var same = all.First(s => s.Status == SponsorStatus.Available && s.Type == Ours()[0].Type);
        foreach (var wait in Open(Overview)) yield return wait;
        foreach (var wait in SelectBrand(same)) yield return wait;
        Check(!CanAsk() && Texts(Details).Any(t => t.Contains(Ours()[0].Name)), "a second sponsor of the same type");
        var other = Free()!;
        other.Status = SponsorStatus.Unavailable;
        other.NextDateAvailable = GlobalValues.CurrentDate.AddDays(37);
        foreach (var wait in SelectBrand(other)) yield return wait;
        Check(!CanAsk() && Texts(Details).Any(t => t.StartsWith("You can ask again")), "unavailable sponsor can be asked");
        other.Status = SponsorStatus.Available;
        var pending = all.Where(s => s != other && s.Status == SponsorStatus.Available).Take(5).ToList();
        foreach (var sponsor in pending) sponsor.Status = SponsorStatus.AwaitingResponse;
        foreach (var wait in SelectBrand(other)) yield return wait;
        Check(!CanAsk() && Texts(Details).Contains("Five sponsors are still deciding."), "sixth request");
        foreach (var sponsor in pending) sponsor.Status = SponsorStatus.Available;
        while (Ours().Count < 6) SignOne();
        var seventh = all.First(s => s.Status == SponsorStatus.Available && Ours().All(o => o.Type != s.Type));
        foreach (var wait in SelectBrand(seventh)) yield return wait;
        Check(!CanAsk() && Texts(Details).Contains("You already have six sponsors."), "seventh sponsor");
    }

    private static IEnumerable<Wait> OldReward()
    {
        Set(Mod, "QPFinances", false);
        var brand = Unfinished();
        var goal = brand.SponsorQuests.Snapshot().First(g => !g.IsCompleted);
        goal.OnQuestCompleted();
        foreach (var wait in Visit()) yield return wait;
        Chooser.ChooseSponor(brand);
        static string[] Conditions() => Chooser._questViews.Snapshot().Where(v => Seen(v._condition)).Select(v => v._condition.text).ToArray();
        var old = Conditions();
        Check(old.Length > 0 && old.All(t => !string.IsNullOrWhiteSpace(t)), "no game goals before switching on");
        Check(Details == null && Seen(Chooser.infoGo.transform), "the game lost its details with finances off");
        On();
        yield return Wait.Pause(Calm);
        foreach (var wait in SelectBrand(brand)) yield return wait;
        var tabs = Details!.GetComponentsInChildren<RectTransform>().Where(t => t.name.StartsWith("Tab ")).ToArray();
        Same(3, tabs.Length, "Overview tabs");
        var (at, scale) = (tabs[0].position, tabs[0].lossyScale);
        void SameTabs()
        {
            var other = Starting("Tab ");
            Same(3, other.Length, "tabs");
            Check(Vector3.Distance(at, other[0].position) < 1f && Vector3.Distance(scale, other[0].lossyScale) < 0.01f, "tabs moved or changed size");
        }
        foreach (var wait in Press(InDetails("Claim reward"))) yield return wait;
        Check(goal.IsClaimed && !Texts(Details).Contains("Reward earned under the old rules"), "the old reward stayed open");
        foreach (var wait in Press(InDetails("Tabs").GetChild(Offers))) yield return wait;
        SameTabs();
        foreach (var wait in Press(Starting("Tab ")[Mine])) yield return wait;
        SameTabs();
        foreach (var wait in Press(Starting("Tab ")[Overview])) yield return wait;
        Check(!Chooser._shirtController.gameObject.activeSelf, "the shirt came back behind the selected sponsor");
        Set(Mod, "QPFinances", false);
        yield return Wait.Pause(Calm);
        Check(Details == null && ShowsGames() && Seen(Chooser.infoGo.transform) && Window._topMenu._topbuttons.Snapshot().All(Seen), "the game did not get the open page back");
        Check(Conditions().SequenceEqual(old), "the old goals didn't return");
        Check(Seen(Chooser._fireBtn.transform), "the game lost Fire after switching off");
    }

    private static RectTransform Contract() => Active<RectTransform>().First(r => r.name == "Sponsor contract");
    private static RectTransform CloseButton() => Contract().GetComponentsInChildren<RectTransform>().First(r => r.name == "Close contract");

    private static IEnumerable<Wait> ContractWindow()
    {
        Prepare("six");
        // Put income above the annual estimate. No events before payday, so only the goal bonuses use up room.
        FinancesEventEngine.Instance.FinanceOperation(100_000_000, FinanceType.STICKERS, "Test income", DataFinances.Club);
        for (var i = 0; i < 12; i++) FanTests.Win(GlobalValues.DataTeam);
        NextDay();
        foreach (var wait in Open(Mine)) yield return wait;
        var books = DataFinances.Club.Transactions.Snapshot();
        var income = books.Where(t => t.Amount > 0 && t.Date.Ticks >= Now.AddDays(-364).Ticks
            && t.TypeTransaction is not (FinanceType.TRANSFER or FinanceType.LOAN or FinanceType.CREDIT or FinanceType.ACADEMY_TRANSFER or FinanceType.WAGE)
            && t.Description?.Contains("[QP:advance:") != true).Sum(t => (long)t.Amount);
        var bonuses = books.Where(t => t.Description?.Contains("[QP:goal:") == true).Sum(t => t.Amount);
        Check(bonuses > 0, "no goal bonuses paid");
        var left = Money((int)(income / 25) - bonuses);
        var paid = Ours().Where(s => books.Any(t => t.Description?.Contains($"[QP:sponsor:{s.Id}:") == true)).ToList();
        Check(paid.Count >= 3, "expected payments on three kinds of deal");
        foreach (var brand in paid.Take(3))
        {
            foreach (var wait in Press(Part($"Sponsor {brand.Id}"))) yield return wait;
            foreach (var wait in Press(Part("View contract"))) yield return wait;
            var text = Texts(Contract());
            var payment = books.Last(t => t.Description?.Contains($"[QP:sponsor:{brand.Id}:") == true);
            Check(text.Any(t => t.Contains(Money(payment.Amount)) && t.Contains("20")), "the last payment differs from the books");
            Check(text.Any(t => t.Contains("4%") && t.Contains($"{left} is left.")), "wrong remaining limit");
            Check(text.Any(t => t.StartsWith("Today,")) && text.Any(t => t.Contains("Renewal,")) && text.Any(t => t.StartsWith("Play ")), "missing timeline or goals");
            NativeTests.Press(CloseButton());
            yield return Wait.Pause(Calm);
            Check(!Active<RectTransform>().Any(r => r.name == "Sponsor contract"), "Close left the contract open");
        }
    }
}
