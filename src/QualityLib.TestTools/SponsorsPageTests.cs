using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlayerCareerTests;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.SponsorDealTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>Clicks on the Sponsors page of QP Finances. What sponsors pay and who still asks decides, not what the page says it did.</summary>
internal static partial class SponsorsPageTests
{
    private const string Usage = "sponsorspage my|offers|overview|refused|deal example|six|none or sponsorspage cost";
    private const float Calm = 0.4f;
    private const int Overview = 0, Mine = 1, Offers = 2;

    internal static void Register()
    {
        TestCommands.Register("sponsorspage", Usage + ": switches QP Finances on, gives the club four, six or no sponsors, two of them with an offer, and opens that tab for a picture. cost: how long drawing all three tabs takes with six, without the first time. Changes the open career, but doesn't save it.", Command);
        Test("comes and goes", ComesAndGoes);
        Test("none, four and six sponsors", Counts);
        Test("a deal signed there", Signs);
        Test("a double click signs one", DoubleClick);
        Test("not now answers nothing", NotNow);
        Test("an answer in the email counts there too", Emailed);
        Test("the email opens the offer", FromEmail);
        Test("draws in time", Cost);

    }

    private static void Test(string name, Func<IEnumerable<Wait>> run) => Tests.BuiltIn("finances page " + name, Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);

    private static IEnumerable<Wait> Command(string[] words)
    {
        if (InCareer && words.Length == 1 && words[0] == "cost")
        {
            ModMenu.Close();
            foreach (var wait in Cost()) yield return wait;
            yield break;
        }
        Check(InCareer && words.Length == 2 && words[0] is "my" or "offers" or "overview" or "refused" or "deal" && words[1] is "example" or "six" or "none"
            && !(words[0] == "deal" && words[1] == "none"), "open a test career first, then use " + Usage);
        ModMenu.Close();
        Prepare(words[1]);
        foreach (var wait in Open(words[0] switch { "overview" or "refused" => Overview, "offers" => Offers, _ => Mine })) yield return wait;
        if (words[0] == "overview" && Free(s => s.Tier == Tier.D && Wants(s)) is { } brand)
            foreach (var wait in SelectBrand(brand)) yield return wait;
        if (words[0] == "refused" && Free(s => s.Tier == Tier.S) is { } proud)
        {
            LowerPopularity();
            foreach (var wait in SelectBrand(proud)) yield return wait;
        }
        if (words[0] == "deal")
        {
            foreach (var wait in Press(Part($"Sponsor {Ours().First().Id}"))) yield return wait;
            foreach (var wait in Press(Part("View contract"))) yield return wait;
        }
    }

    // Sponsors

    private static void LowerPopularity()
    {
        // Even with full points for fans, viewers and rating, 75 is short of tier S.
        foreach (var player in GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot()) player.PrRating = 0;
    }

    private static void Prepare(string what)
    {
        On();
        foreach (var sponsor in Ours()) Engine.FireSponsor(sponsor);
        if (what == "none")
        {
            NextDay();
            return;
        }
        var settled = Enumerable.Range(0, what == "six" ? 4 : 2).Select(_ => SignOne()).ToList();
        NextDay();
        var deals = new[] { "Results", "Safe", "Audience" };
        for (var i = 0; i < settled.Count; i++) Answer(settled[i], deals[i % deals.Length], i % 2 == 0 ? 12 : 6);
        ToThe(20); // So that they have paid once.
        SignOne();
        SignOne();
        NextDay();
    }

    /// <summary>Some say no, so this asks until one signs.</summary>
    private static DataSponsor SignOne()
    {
        var asked = new HashSet<string>();
        while (Free(s => !asked.Contains(s.Id)) is { } sponsor && asked.Add(sponsor.Id))
        {
            Engine.ContractSponsor(sponsor);
            if (Engine.IsMySponsor(sponsor)) return sponsor;
        }
        throw new TestFailed("no sponsor signs");
    }

    private static object Sight(DataSponsor of) => ((IEnumerable)Ask("Finances", "Sights")!).Cast<object>().First(s => Read<DataSponsor>(s, "Sponsor").Id == of.Id);

    /// <summary>As the buttons in the email do.</summary>
    private static bool Answer(DataSponsor sponsor, string deal, int months) =>
        (bool)Ask("Finances", "Choose", sponsor.Id, Read<int>(Sight(sponsor), "Letter"), Choice("SponsorDeal", deal), months, false)!;

    // The page

    private static SponsorsWindow Window => MainWindows._instance._sponsors.Cast<SponsorsWindow>();
    private static Transform? Page => Window.transform.Find("QualityPart");

    private static RectTransform[] Starting(string name) =>
        Page == null ? Array.Empty<RectTransform>() : Page.GetComponentsInChildren<RectTransform>().Where(r => r.name.StartsWith(name)).ToArray();

    private static RectTransform Part(string name) => Starting(name).FirstOrDefault(r => r.name == name) ?? throw new TestFailed($"there is no {name} on the page");

    private static IEnumerable<Wait> Press(Component part)
    {
        (part.GetComponentInChildren<Button>(true) ?? throw new TestFailed($"{part.name} can't be clicked")).onClick.Invoke();
        yield return Wait.Pause(Calm);
    }

    private static IEnumerable<Wait> Visit()
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        GamePages.Open("sponsors");
        yield return PageReady("sponsors", 0.5f);
    }

    private static IEnumerable<Wait> Open(int tab)
    {
        foreach (var wait in Visit()) yield return wait;
        yield return Wait.Until(() => Starting("Tab ").Length >= 3, "Quality's Sponsors page", 10f);
        foreach (var wait in Press(Starting("Tab ")[tab])) yield return wait;
    }

    /// <summary>Whether the game's own list of sponsors can be seen and used.</summary>
    private static bool ShowsGames() => Page == null && Window._overview.GetComponentsInParent<CanvasGroup>().All(g => g.alpha > 0.9f && g.interactable);

    // The tests

    private static IEnumerable<Wait> ComesAndGoes()
    {
        Set(Mod, "QPFinances", false);
        foreach (var wait in Visit()) yield return wait;
        Check(ShowsGames(), "the game's own page isn't there with the option off");
        var shirt = Window._overview._sponsors._shirtController;
        var (place, size) = (shirt.transform.position, shirt.shirtGo.transform.localScale);
        On();
        foreach (var wait in Open(Mine)) yield return wait;
        Check(Page != null, "the page isn't there with the option on");
        foreach (var wait in Press(Starting("Tab ")[Overview])) yield return wait;
        Check(ShowsGames(), "the game's own Overview can't be reached");
        Check(Vector3.Distance(size, shirt.shirtGo.transform.localScale) < 0.01f && Vector3.Distance(place, shirt.transform.position) < 0.05f, "the shirt isn't back in its place on Overview");
        foreach (var wait in Visit()) yield return wait;
        Check(Page != null, "the page didn't come back after another one was open");
        Set(Mod, "QPFinances", false);
        yield return Wait.Pause(Calm);
        Check(ShowsGames(), "the game's own page didn't come back when the option was switched off");
    }

    private static IEnumerable<Wait> Counts()
    {
        foreach (var what in new[] { "none", "example", "six" })
        {
            Prepare(what);
            foreach (var wait in Open(Mine)) yield return wait;
            var cards = Starting("Sponsor ");
            Same(Ours().Count, cards.Length, $"cards with {what}");
            foreach (var sponsor in Ours())
            {
                var card = Part($"Sponsor {sponsor.Id}");
                Check(Texts(card).Contains(sponsor.Name.ToUpperInvariant()), $"the card of {sponsor.Name} doesn't have its name");
                Check(card.GetComponentsInChildren<RectTransform>().First(r => r.name == "Logo").GetComponentsInChildren<Image>().Any(i => i.sprite != null), $"the card of {sponsor.Name} has no logo");
            }
            Same(what == "none" ? 0 : 2, Starting("Offer ").Length, $"offers on the right with {what}");
            foreach (var wait in Press(Starting("Tab ")[Offers])) yield return wait;
            Same(what == "none" ? 0 : 3, Starting("Deal ").Length, $"deals to pick with {what}");
        }
    }

    private static IEnumerable<Wait> Signs()
    {
        On();
        ToThe(12);
        var sponsor = SignOne();
        NextDay();
        var whole = Read<int>(Sight(sponsor), "Base");
        foreach (var wait in Open(Offers)) yield return wait;
        foreach (var wait in Press(Part("Deal Results"))) yield return wait;
        foreach (var wait in Press(Part("Length 6"))) yield return wait;
        Check(Texts(Part("What you sign")).Any(t => t.StartsWith("Results, 6 months")), $"the line beside Sign says {string.Join(" | ", Texts(Part("What you sign")))}");
        foreach (var wait in Press(Part("Sign"))) yield return wait;
        Check(!Answer(sponsor, "Safe", 12), "the email could still be answered");
        ToThe(20);
        // Nobody plays here, so no place adds anything.
        Check(Math.Abs(From(sponsor) - whole * 0.6) <= whole * 0.05, $"a Results deal pays {From(sponsor)} of {whole}");
    }

    private static IEnumerable<Wait> DoubleClick()
    {
        On();
        var sponsors = new[] { SignOne(), SignOne() };
        NextDay();
        foreach (var wait in Open(Offers)) yield return wait;
        string Asking() => sponsors.First(s => Texts(Part("Stage")).Contains(s.Name.ToUpperInvariant())).Id;
        var first = Asking();
        Part("Sign").GetComponentInChildren<Button>(true).onClick.Invoke();
        yield return Wait.Until(() => Asking() != first, "the next offer", 5f);
        Part("Sign").GetComponentInChildren<Button>(true).onClick.Invoke();
        yield return Wait.Pause(Calm);
        Same(1, sponsors.Count(s => Answer(s, "Audience", 6)), "offers that still wait after a double click on Sign");
    }

    private static IEnumerable<Wait> NotNow()
    {
        On();
        ToThe(12);
        var sponsor = SignOne();
        NextDay();
        foreach (var wait in Open(Offers)) yield return wait;
        foreach (var wait in Press(Part("Deal Results"))) yield return wait;
        foreach (var wait in Press(Part("Not now"))) yield return wait;
        Check(Starting("Sponsor ").Length > 0, "Not now doesn't lead to My sponsors");
        var whole = Read<int>(Sight(sponsor), "Base");
        ToThe(20);
        Check(Math.Abs(From(sponsor) - whole) <= whole * 0.05, $"without an answer it pays {From(sponsor)} of {whole}");
        Check(Answer(sponsor, "Audience", 12), "the email can't be answered any more");
    }

    private static IEnumerable<Wait> Emailed()
    {
        On();
        var sponsor = SignOne();
        NextDay();
        foreach (var wait in Open(Offers)) yield return wait;
        Check(Starting("Deal ").Length == 3, "there are no deals to pick");
        Check(Answer(sponsor, "Safe", 6), "the email had nothing to answer");
        yield return Wait.Pause(Calm);
        Same(0, Starting("Deal ").Length, "deals to pick after the answer in the email");
    }

    private static IEnumerable<Wait> FromEmail()
    {
        On();
        SignOne();
        var sponsor = SignOne(); // Not the only one that asks.
        NextDay();
        yield return OpenOffer(sponsor);
        Button? open = null;
        yield return Wait.Until(() => (open = Active<Button>().FirstOrDefault(b => b.name == "Open the offer")) != null, "the button in the email", 5f);
        open!.onClick.Invoke();
        yield return PageReady("sponsors", 0.5f);
        yield return Wait.Until(() => Starting("Stage").Length > 0, "the offer", 5f);
        Check(Texts(Part("Stage")).Contains(sponsor.Name.ToUpperInvariant()), "the page shows the offer of somebody else");
    }

    private static readonly List<double> Spent = new();
    private static readonly HashSet<string> Timed = new();
    private static void Began(out long __state) => __state = Stopwatch.GetTimestamp();
    private static void Ended(long __state) => Spent.Add((Stopwatch.GetTimestamp() - __state) * 1000d / Stopwatch.Frequency);

    private static IEnumerable<Wait> Cost()
    {
        Prepare("six");
        foreach (var tab in new[] { Mine, Offers })
        {
            foreach (var wait in Open(tab)) yield return wait;
            foreach (var wait in InTime("SponsorsPage", $"The Sponsors page, tab {tab}", Visit)) yield return wait;
        }
        foreach (var wait in Open(Overview)) yield return wait;
        var brand = DataSponsors.List.Cast<Il2CppSystem.Collections.Generic.List<DataSponsor>>().Snapshot().First(s => s.Status == SponsorStatus.Available);
        foreach (var wait in SelectBrand(brand)) yield return wait;
        foreach (var wait in InTime("SponsorsPage", "Sponsors Overview", () => SelectBrand(brand), "DrawOverview")) yield return wait;
    }

    /// <summary>Only what Quality draws. Open the page once before: the first time reads the logos and draws the signs, so it doesn't count.</summary>
    /// <param name="visit">Makes the page draw again.</param>
    internal static IEnumerable<Wait> InTime(string page, string what, Func<IEnumerable<Wait>> visit, string method = "Draw")
    {
        const int times = 6;
        const double most = 70;
        var key = $"{page}.{method}";
        if (!Timed.Contains(key))
        {
            var draw = AccessTools.Method(AccessTools.TypeByName($"Quality.{page}"), method) ?? throw new TestFailed($"Quality.{key} is gone");
            new Harmony(Plugin.Id + ".pagecost").Patch(draw, prefix: new HarmonyMethod(typeof(SponsorsPageTests), nameof(Began)), postfix: new HarmonyMethod(typeof(SponsorsPageTests), nameof(Ended)));
            Timed.Add(key);
        }
        Spent.Clear();
        for (var i = 0; i < times; i++)
            foreach (var wait in visit()) yield return wait;
        Check(Spent.Count >= times, $"{what} was drawn {Spent.Count} times");
        var middle = Spent.OrderBy(s => s).ElementAt(Spent.Count / 2);
        TestCommands.Print($"{what}: {Spent.Count} later drawings, {middle:0.0} ms in the middle, {Spent.Max():0.0} ms at most");
        Check(middle < most, $"{what} takes {middle:0.0} ms to draw");
    }
}
