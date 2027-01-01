using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>Quality Plus's page for a contract offer and the two bonuses, with the result looked up in the game.</summary>
internal static class PlusOfferTests
{
    internal const string PageName = "eskimodev.quality.contract", Signing = "SigningBonus", Title = "TitleBonus";

    internal static void Register()
    {
        TestCommands.Register("contractpage", "contractpage signing|renewal|counter: with Quality Plus and QP Contracts on, opens the page for a contract offer to a free agent or one of your players, or for a player's counter-offer. Changes the open career.", Command);
        Test("an offer through the page, with a signing bonus", Send);
        Test("without terms the game asks the same", NoTerms);
        Test("a counter-offer keeps the terms and is converted without them", Reply);
        Test("a bonus the budget can't pay isn't sent", Refused);
        Test("the signing bonus is paid once", PaidOnce);
        Test("an agreed signing bonus, with its switch and QP Contracts off", SigningOff);
        Test("title bonuses by tier, once each", Titles);
        Test("an agreed title bonus, with its switch and QP Contracts off", TitleOff);
        Test("off, and for staff, the game's window opens", GamesWindow);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("plus: " + name, Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    private static IEnumerable<Wait> Command(string[] words)
    {
        Check(InCareer, "open a test career first");
        if (ContractForm.Current == null) Popup.gameObject.SetActive(false); // The game's own window may still be open from before.
        switch (words.SingleOrDefault())
        {
            case "signing": PopupCreator.Instance.ShowOffer(FreeAgent()); break;
            case "renewal": PopupCreator.Instance.ShowOffer(Renewing()); break;
            case "counter": Counter(null).Email.Content.Actions.Confirm(); break;
            default: throw new TestFailed("give signing, renewal or counter");
        }
        yield return Opened();
        yield return Wait.Pause(0.5f); // The game fills in its cards a moment later.
    }

    internal static ContractOfferPopup Popup => PopupCreator.Instance._popupContractOffer;
    internal static ContractForm Form => ContractForm.Current ?? throw new TestFailed("no form is open behind the page");
    internal static RectTransform? Page => Active<RectTransform>().FirstOrDefault(r => r.name == PageName);
    internal static TMP_InputField? Find(string name) => Page?.GetComponentsInChildren<TMP_InputField>().FirstOrDefault(f => f.name == name);
    internal static TMP_InputField Field(string name) => Find(name) ?? throw new TestFailed($"there is no field {name}");
    internal static int Operating => DataFinances.Club.OperationalBudget;

    internal static Wait Opened() => Wait.Until(() => ModPages.IsShown && GamePages.Current == PageName && ContractForm.Current is { Ready: true } && Find("Contract wage") != null, "the page for the contract", 10f);
    internal static Wait Left() => Wait.Until(() => GamePages.Current != PageName && !Popup.gameObject.activeSelf, "the page to close", 5f);

    internal static void Press(string caption)
    {
        Canvas.ForceUpdateCanvases();
        var button = Page?.GetComponentsInChildren<Button>().FirstOrDefault(b => Caption(b).Equals(caption, StringComparison.OrdinalIgnoreCase)) ?? throw new TestFailed($"there is no button {caption}");
        NativeTests.Press(button.GetComponent<RectTransform>());
    }

    private static DataPlayer FreeAgent() => DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot()
        .First(p => string.IsNullOrEmpty(p.TeamId) && !p.Retired && !p.WillRetire && !string.IsNullOrEmpty(p.Nick) && !DataOffers.HasActiveNegotiations(p));
    internal static DataPlayer Renewing() => Players(20).First(p => !p.WillRetire && !DataOffers.HasActiveNegotiations(p));

    internal static void On(params string[] terms)
    {
        Enable();
        foreach (var term in terms) Set(Mod, term, true);
    }

    /// <summary>Terms as the page makes them.</summary>
    internal static object NewTerms(int signing, int title, double less = 0d, bool academy = false)
    {
        var type = TrainingPageTests.QualityType("PlusContracts+Terms") ?? throw new TestFailed("Quality has no terms");
        var terms = Activator.CreateInstance(type)!;
        Fill("Signing", signing);
        Fill("Title", title);
        type.GetProperty("Academy")!.SetValue(terms, academy);
        return terms;

        void Fill(string name, int amount)
        {
            var property = type.GetProperty(name)!;
            property.SetValue(terms, Activator.CreateInstance(property.PropertyType, amount, amount > 0 ? less : 0d));
        }
    }

    /// <summary>Gives a contract that has begun a title bonus.</summary>
    internal static void AddTitle(DataPlayer player, int sum, bool academy = false)
    {
        Add(player);
        HarmonyLib.AccessTools.Method(Terms(player)!.GetType(), "Take").Invoke(Terms(player), new[] { NewTerms(0, sum, academy: academy) });
    }

    /// <summary>Has the game make an offer to one of your players.</summary>
    internal static ContractOffer? Offer(DataPlayer player, int wage, bool academy = false)
    {
        var months = academy ? Math.Max(24, NegotiationEngine.GetMinAcceptableContractMonths(player)) : 24;
        ContractEngine.Instance.CreateContractOffer(player, TypeContract.FULLTIME, months, 0, wage, GlobalValues.CurrentDate.AddDays(1), 0, 0, 0, 0, academy);
        return Experiments.Newest(DataOffers.ContractOffers) is { } offer && offer.UserId == player.Id ? offer : null;
    }

    /// <summary>A player who named a wage in the answer to an offer with these terms.</summary>
    /// <param name="off">Whether QP Contracts is off while they answer.</param>
    internal static PendingOffer Counter(object? terms, bool off = false)
    {
        foreach (var player in Players(20).Where(p => !DataOffers.HasActiveNegotiations(p)))
        {
            if (Offer(player, player.ComputeWage(GlobalValues.TeamId, false) * 80 / 100) is not { } offer) continue;
            if (terms != null) Ask(Store, "Offered", offer, terms, null);
            if (off) Set(Mod, "QPContracts", false);
            ContractEngine.Instance.CreateSigningContractEmail(offer);
            if (off) Set(Mod, "QPContracts", true);
            if (Offers.Pending.FirstOrDefault(o => o.Kind == OfferKind.Haggling && o.Offer.Id == offer.Id && o.Offer.CounterOffer > 0) is { } reply) return reply;
        }
        throw new TestFailed("nobody answered with a wage");
    }

    /// <summary>How much of the usual wage the game goes by for this offer.</summary>
    internal static double Share(ContractOffer offer) => NegotiationEngine.GetDurationWageMult(offer) / NegotiationEngine.GetDurationWageMult(offer.DurationMonth);

    internal static void Near(double expected, double actual, string what) => Check(Math.Abs(expected - actual) < 0.001, $"{what} should be {expected:0.000} but is {actual:0.000}");

    private static IEnumerable<Wait> Send()
    {
        On(Signing, Title);
        DataFinances.Club.OperationalBudget = 1_000_000;
        var player = Renewing();
        var (usual, budget) = (player.ComputeWage(GlobalValues.TeamId, false), Operating);
        PopupCreator.Instance.ShowOffer(player);
        yield return Opened();
        yield return Wait.Pause(0.5f);
        Check(Popup.GetComponent<CanvasGroup>() is { alpha: 0f }, "the game's window is visible");
        Field("Contract wage").text = $"{usual}";
        Field("Contract months").text = "24";
        var bonus = Math.Max(24, player.Salary / 2);
        Field("Term signing").text = $"{bonus}";
        Same(($"{usual}", "24"), (Popup._wageTxt.text, Popup._durationTxt.text), "the wage and the months in the game's window");
        Press("Send");
        yield return Left();

        var sent = DataOffers.ContractOffers.Snapshot().Single(o => o.UserId == player.Id && o._isActiveNegolations);
        Same((usual, 24), (sent.Salary, sent.DurationMonth), "the wage and the months that were sent");
        var asked = usual * (double)NegotiationEngine.GetDurationWageMult(24);
        var share = 1d - Math.Min(0.1, bonus / 24d * 1.2 / asked);
        Near(share, Share(sent), "the share of the usual wage the game goes by");
        Same(budget, Operating, "the operating budget before the player agrees");
        Set(Mod, Signing, false);
        Near(share, Share(sent), "the share of an offer already sent, with the switch of the signing bonus off");
        Set(Mod, "QualityPlus", false);
        Near(1d, Share(sent), "the share with Quality Plus off");
    }

    private static IEnumerable<Wait> NoTerms()
    {
        On(Signing, Title);
        var offer = Offer(Renewing(), 1_000) ?? throw new TestFailed("the game made no offer");
        Near(1d, Share(offer), "the share for an offer without terms");
        yield break;
    }

    private static IEnumerable<Wait> Reply()
    {
        On(Signing);
        DataFinances.Club.OperationalBudget = 1_000_000;
        var reply = Counter(NewTerms(1_200, 0, 0.1));
        var (player, without) = (reply.Person.Cast<DataPlayer>(), reply.Offer.CounterOffer);
        var named = (int)Math.Round(without * 0.9);
        reply.Email.Content.Actions.Confirm();
        yield return Opened();
        yield return Wait.Pause(0.5f);
        Same("1,200", Field("Term signing").text, "the signing bonus of the last offer");
        Same(named, Form.NamedWage, "the wage the player named");
        Field("Contract wage").text = $"{named}";
        Field("Contract months").text = "24";
        Field("Term signing").text = "";
        Press("Send");
        yield return Left();
        var sent = DataOffers.ContractOffers.Snapshot().Single(o => o.UserId == player.Id && o._isActiveNegolations);
        Same(without, sent.CounterOffer, "the wage that has to be met without the bonus");
        Near(1d, Share(sent), "the share after the bonus was taken out");
        Check(!reply.Email.IsActive, "the answer is still waiting");
    }

    private static IEnumerable<Wait> Refused()
    {
        On(Signing);
        DataFinances.Club.OperationalBudget = 50;
        var player = Renewing();
        PopupCreator.Instance.ShowOffer(player);
        yield return Opened();
        yield return Wait.Pause(0.5f);
        var before = OfferWindowTests.State();
        Field("Contract wage").text = $"{player.Salary}";
        Field("Term signing").text = "100";
        Press("Send");
        yield return Wait.Pause(0.3f);
        Same(PageName, GamePages.Current, "the page after a refusal");
        Same(before, OfferWindowTests.State(), "offers, mail and money after a refusal");
        MainWindows._instance.GoBack();
        yield return Left();
        Same(before, OfferWindowTests.State(), "offers, mail and money after leaving");
    }

    /// <summary>A renewal with a signing bonus, up to its first day.</summary>
    /// <param name="off">Whether QP Contracts is switched off after they agreed.</param>
    private static DataPlayer Renew(int bonus, bool off = false)
    {
        var player = Renewing();
        var offer = Offer(player, player.Salary) ?? throw new TestFailed("the game made no offer");
        Ask(Store, "Offered", offer, NewTerms(bonus, 0), null);
        offer.Points = 100;
        ContractEngine.Instance.AddToTransfer(offer);
        SkipIf(!DataOffers.ContractTransfers.Contains(offer), "the game didn't book the renewal");
        if (off) Set(Mod, "QPContracts", false);
        GlobalValues.CurrentDate = offer.TransferDate;
        ContractEngine.CreateNewContractPlayer(offer);
        offer.IsActiveNegolations = false; // As the game does after signing.
        return player;
    }

    private static IEnumerable<Wait> PaidOnce()
    {
        On(Signing);
        DataFinances.Club.OperationalBudget = 100_000;
        var id = Renew(5_000).Id;
        yield return Wait.Pause(0.3f);
        Same(95_000, Operating, "the operating budget after signing");
        DayAdvance.HasBegun();
        Same(95_000, Operating, "the operating budget after the next check");
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        DayAdvance.HasBegun();
        Same(95_000, Operating, "the operating budget after loading");
        ContractEngine.Instance.FirePlayer(DataPlayers.Get(id));
        yield return Wait.Pause(0.3f);
        Check(Operating <= 95_000, "the bonus came back with a release");
    }

    private static IEnumerable<Wait> SigningOff()
    {
        On(Signing);
        DataFinances.Club.OperationalBudget = 100_000;
        Set(Mod, Signing, false);
        Renew(5_000);
        yield return Wait.Pause(0.3f);
        Same(95_000, Operating, "the operating budget with only the switch of the signing bonus off");
        Renew(5_000, off: true);
        yield return Wait.Pause(0.3f);
        DayAdvance.HasBegun();
        Same(95_000, Operating, "the operating budget with QP Contracts off");
        Set(Mod, "QPContracts", true);
        DayAdvance.HasBegun();
        Same(90_000, Operating, "the operating budget with QP Contracts on again");
    }

    /// <summary>Lets one of your teams win a made-up tournament nobody has numbers for.</summary>
    /// <param name="days">How many days ago it started.</param>
    internal static DataTournament Win(TournamentType tier, int days = 0, string? team = null)
    {
        var tournament = new DataTournament { Id = $"quality-plus-{Guid.NewGuid():N}", Name = "Test tournament", State = TournamentState.Finished, Tier = tier };
        tournament.DateEnd = GlobalValues.CurrentDate.AddDays(tournament.DayLength - days);
        tournament.FinalList ??= new();
        tournament.FinalList.Add(new TournamentFinalData { TeamId = team ?? GlobalValues.TeamId, Place = 1 });
        GameEvents.HasFinished(tournament);
        return tournament;
    }

    private static IEnumerable<Wait> Titles()
    {
        On(Title);
        foreach (var player in Players(2)) AddTitle(player, 1_000);
        DataFinances.Club.OperationalBudget = 3_000; // Too little for both of them.

        var major = Win(TournamentType.Major);
        yield return Wait.Pause(0.3f);
        Same(-1_000, Operating, "the operating budget after a Major nobody with the bonus played in");
        GameEvents.HasFinished(major);
        yield return Wait.Pause(0.3f);
        Same(-1_000, Operating, "the operating budget after the same Major again");
        Win(TournamentType.T1);
        yield return Wait.Pause(0.3f);
        Same(-3_000, Operating, "the operating budget after a tier 1 win");
        Win(TournamentType.T2);
        yield return Wait.Pause(0.3f);
        Same(-4_000, Operating, "the operating budget after a tier 2 win");
        Win(TournamentType.T3);
        yield return Wait.Pause(0.3f);
        Same(-4_000, Operating, "the operating budget after a tier 3 win");
    }

    private static IEnumerable<Wait> TitleOff()
    {
        On(Title);
        AddTitle(Players(1).Single(), 1_000);
        var before = Operating;
        Set(Mod, Title, false);
        Win(TournamentType.T1);
        yield return Wait.Pause(0.3f);
        Same(before - 1_000, Operating, "the operating budget after a win with only the switch of the title bonus off");
        Set(Mod, "QPContracts", false);
        Win(TournamentType.T1);
        yield return Wait.Pause(0.3f);
        Set(Mod, "QPContracts", true);
        DayAdvance.HasBegun();
        Same(before - 1_000, Operating, "the operating budget after a win with QP Contracts off");
    }

    private static IEnumerable<Wait> GamesWindow()
    {
        Set(Mod, "OfferPage", false); // With it on, ContractPageTests has the page.
        PopupCreator.Instance.ShowOffer(Renewing());
        yield return Wait.Pause(0.5f);
        IsGames("with Quality Plus off");
        On(Signing, Title);
        PopupCreator.Instance.ShowOffer(Experiments.Staff().First());
        yield return Wait.Pause(0.5f);
        IsGames("for staff");

        static void IsGames(string when)
        {
            Check(GamePages.Current != PageName, $"the page opened {when}");
            Check(Popup.gameObject.activeInHierarchy && Popup.GetComponent<CanvasGroup>() is not { alpha: 0f }, $"the game's window didn't open {when}");
            Popup.gameObject.SetActive(false);
        }
    }
}
