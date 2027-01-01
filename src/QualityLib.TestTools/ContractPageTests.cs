using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PersonMatterTests;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>Quality's contract page with QP Contracts off, by the offers the game has afterwards, and the photos of staff.</summary>
internal static class ContractPageTests
{
    private const string Mod = PlusTests.Mod, OwnPage = "OfferPage";

    internal static void Register()
    {
        Test("an agreed bid without Quality Plus", Agreed);
        Test("a reply to a counter-offer without Quality Plus", Reply);
        Test("Decline without Quality Plus", Decline);
        Test("a free agent without Quality Plus", () => NewContract(FreeAgent()));
        Test("a renewal without Quality Plus", () => NewContract(PlusOfferTests.Renewing()));
        Test("QP Contracts switched off between two rounds", SwitchedOff);
        Test("QP Contracts switched off with a counter-offer open", () => SwitchedWhileOpen(false));
        Test("QP Contracts switched on with a counter-offer open", () => SwitchedWhileOpen(true));
        Test("the option switched off with the page open", OffWhileOpen);
        Test("the game's window with the option off", Off);
        Person("the contract length they want, with QP Contracts off", () => Length(friend: false));
        Person("the wage with a best friend and QP Contracts off", () => Length(friend: true));
        Person("the academy leader's offer, with QP Contracts off", Lead);
        Tests.BuiltIn("native: the photos of staff are whole", QualityLib.Plugin.Id, Photos);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("contract page: " + name, Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);

        static void Person(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("contract page: " + name, Mod, () => AfterReset(run), opens: true);

        static IEnumerable<Wait> AfterReset(Func<IEnumerable<Wait>> run)
        {
            foreach (var wait in Fresh(null)) yield return wait;
            foreach (var wait in LoanContractDateTests.WithCleanCareer(run)) yield return wait;
        }
    }

    private static ContractOfferPopup Popup => PlusOfferTests.Popup;
    private static string Money(long sum) => "$" + sum.ToString("N0", Translations.Culture);
    private static string Digits(string name) => string.Concat(PlusOfferTests.Field(name).text.Where(char.IsDigit));
    private static List<string> Words() => PlusOfferTests.Page!.GetComponentsInChildren<TMP_Text>().Select(t => t.text ?? "").ToList();

    private static ContractOffer Sent(DataUser player) =>
        DataOffers.ContractOffers.Snapshot().Single(o => o.UserId == player.Id && o._isActiveNegolations);

    private static DataPlayer FreeAgent()
    {
        return DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot()
            .First(p => string.IsNullOrEmpty(p.TeamId) && !p.Retired && !p.WillRetire && !string.IsNullOrEmpty(p.Nick) && !DataOffers.HasActiveNegotiations(p));
    }

    /// <summary>The switches of the parts stay on without QP Contracts, so nothing of them may come with the page.</summary>
    private static void SwitchesOn()
    {
        foreach (var part in new[] { PlusOfferTests.Signing, PlusOfferTests.Title, PlusPlaceTests.Places, PlusClauseTests.Clauses, "LoanOptions" }) Set(Mod, part, true);
    }

    private static IEnumerable<Wait> Shown()
    {
        yield return PlusOfferTests.Opened();
        yield return Wait.Pause(0.5f); // A new button can only be clicked once it has been rendered.
        Check(Popup.GetComponent<CanvasGroup>() is { alpha: 0f }, "the game's window is visible");
    }

    private static void NothingOfQualityPlus()
    {
        var words = Words();
        foreach (var row in new[] { "Terms", "Promised place", "Release clause", "Option to buy", "Operating budget" })
            Check(!words.Contains(row), $"the page has \"{row}\" without QP Contracts");
        foreach (var field in new[] { "Term signing", "Term title", "Term clause" })
            Check(PlusOfferTests.Find(field) == null, $"the page has the field {field} without QP Contracts");
        Check(!words.Any(w => w.StartsWith("Your scout:")), "the page has a scout's advice of Quality Plus");
    }

    private static void IsGames(string what)
    {
        Check(GamePages.Current != PlusOfferTests.PageName, $"the page opened for {what} with the option off");
        Check(Popup.gameObject.activeInHierarchy && Popup.GetComponent<CanvasGroup>() is not { alpha: 0f }, $"the game's window didn't open for {what}");
        Popup.gameObject.SetActive(false);
    }

    /// <summary>A club has agreed to your bid.</summary>
    internal static PendingOffer AgreedBid()
    {
        DataFinances.TransferBudget = 5_000_000;
        Func<ContractOffer, bool> yes = _ => true;
        Negotiations.AlwaysAccepted += yes;
        try
        {
            foreach (var player in OfferWindowTests.Targets().Where(p => !p.WillRetire && !DataOffers.HasActiveNegotiations(p)).Take(20))
            {
                ContractEngine.Instance.CreateTransferOffer(player, TypeContract.FULLTIME, 0, 100_000, GlobalValues.CurrentDate.AddDays(20), false);
                if (Experiments.Newest(DataOffers.TransferOffers) is not { } bid || bid.UserId != player.Id) continue;
                ContractEngine.Instance.CreateSigningTransferEmail(bid);
                if (Offers.Pending.FirstOrDefault(o => o.Kind == OfferKind.BidAgreed && o.Offer.Id == bid.Id) is { } agreed) return agreed;
            }
        }
        finally { Negotiations.AlwaysAccepted -= yes; }
        throw new TestFailed("no club agreed to a bid");
    }

    private static IEnumerable<Wait> Agreed()
    {
        SwitchesOn();
        var agreed = AgreedBid();
        var player = agreed.Person.Cast<DataPlayer>();
        agreed.Email.Content.Actions.Confirm();
        foreach (var wait in Shown()) yield return wait;
        Check(Words().Contains(Money(agreed.Price)) && Words().Contains("Transfer budget"), "the agreed fee or the transfer budget is missing");
        NothingOfQualityPlus();
        var starts = PlusOfferTests.Form.StartDate.Date;
        foreach (var wait in Send(player, player.ComputeWage(GlobalValues.TeamId, false) * 2)) yield return wait;
        var sent = Sent(player);
        Same((starts, agreed.Price), (new DateTime(sent.TransferDate.Ticks).Date, sent.TransferPrice), "the start date and the fee that were sent");
        Same((GlobalValues.TeamId, false), (sent.TeamInput, sent.ToAcademy), "where the player was sent");
    }

    private static IEnumerable<Wait> NewContract(DataPlayer player)
    {
        SwitchesOn();
        DataFinances.WageBudget = 10_000_000;
        PopupCreator.Instance.ShowOffer(player);
        foreach (var wait in Shown()) yield return wait;
        NothingOfQualityPlus();
        foreach (var wait in Send(player, player.ComputeWage(GlobalValues.TeamId, false))) yield return wait;
    }

    /// <summary>Types a wage and 24 months and sends them.</summary>
    private static IEnumerable<Wait> Send(DataPlayer player, int wage)
    {
        DataFinances.WageBudget = 10_000_000;
        PlusOfferTests.Field("Contract wage").text = $"{wage}";
        PlusOfferTests.Field("Contract months").text = "24";
        yield return Wait.Pause(0.4f);
        PlusOfferTests.Press("Send");
        yield return PlusOfferTests.Left();
        var sent = Sent(player);
        Same((wage, 24), (sent.Salary, sent.DurationMonth), "the wage and the length that were sent");
        PlusOfferTests.Near(1d, PlusOfferTests.Share(sent), "the share of the usual wage the game goes by");
        Enable(); // Quality Plus, to see what it kept.
        Check(Ask(Store, "OpenTerms", sent) == null, "Quality Plus kept terms with the offer");
    }

    private static IEnumerable<Wait> Reply()
    {
        SwitchesOn();
        Set(Mod, "FillCounterOffers", true);
        var reply = PlusOfferTests.Counter(null);
        var player = reply.Person.Cast<DataPlayer>();
        var asked = reply.Offer is { PendingPlayerDemand: PlayerDemand.MinimumWage, PlayerDemandResolved: false, PlayerDemandValue: > 0 } demand
            ? demand.PlayerDemandValue : reply.Offer.CounterOffer;
        var earlier = reply.Offer.Salary;
        reply.Email.Content.Actions.Confirm();
        foreach (var wait in Shown()) yield return wait;
        Same(asked, PlusOfferTests.Form.NamedWage, "the wage the player named");
        Same($"{asked}", Digits("Contract wage"), "the wage filled in for the counter-offer");
        Check(Words().Contains($"{Money(asked)} a month"), "the page doesn't show the asked wage");
        NothingOfQualityPlus();
        foreach (var wait in Send(player, asked)) yield return wait;
        Same(earlier, Sent(player).PrevTransferPrice, "the last wage the game keeps");
    }

    /// <summary>The wage is left as it was filled in. With QP Contracts it has the signing bonus's 10% off, without it none.</summary>
    private static IEnumerable<Wait> SwitchedWhileOpen(bool to)
    {
        PlusOfferTests.On(PlusOfferTests.Signing);
        Set(Mod, "FillCounterOffers", true);
        DataFinances.Club.OperationalBudget = 1_000_000;
        DataFinances.WageBudget = 10_000_000;
        var reply = PlusOfferTests.Counter(PlusOfferTests.NewTerms(1_200, 0, 0.1));
        reply.Offer.PendingPlayerDemand = PlayerDemand.None; // A minimum wage would be the same in both modes.
        var (player, without, earlier) = (reply.Person, reply.Offer.CounterOffer, reply.Offer.Salary);
        int Wage(bool withPlus) => withPlus ? (int)Math.Round(without * (1d - 0.1)) : without;

        Set(Mod, "QPContracts", !to);
        reply.Email.Content.Actions.Confirm();
        foreach (var wait in Shown()) yield return wait;
        Same($"{Wage(!to)}", Digits("Contract wage"), "the wage before the switch");
        var old = ContractForm.Current;
        Set(Mod, "QPContracts", to);
        yield return Wait.Until(() => ContractForm.Current is { Ready: true } form && form != old, "the window to be opened afresh", 5f);
        yield return Wait.Pause(0.5f);
        Same($"{Wage(to)}", Digits("Contract wage"), "the wage after the switch");
        PlusOfferTests.Press("Send");
        yield return PlusOfferTests.Left();
        var sent = Sent(player);
        Same((Wage(to), without), (sent.Salary, sent.CounterOffer), "the wage that was sent and the one that has to be met");
        Same(earlier, sent.PrevTransferPrice, "the last wage the game keeps");
    }

    private static IEnumerable<Wait> OffWhileOpen()
    {
        var player = PlusOfferTests.Renewing();
        PopupCreator.Instance.ShowOffer(player);
        foreach (var wait in Shown()) yield return wait;
        Set(Mod, OwnPage, false);
        yield return Wait.Pause(0.5f);
        Same(PlusOfferTests.PageName, GamePages.Current, "the page after the option was switched off");
        foreach (var wait in Send(player, player.ComputeWage(GlobalValues.TeamId, false))) yield return wait;
    }

    private static IEnumerable<Wait> Decline()
    {
        var reply = PlusOfferTests.Counter(null);
        var player = reply.Person;
        var offers = DataOffers.ContractOffers.Count;
        reply.Email.Content.Actions.Confirm();
        foreach (var wait in Shown()) yield return wait;
        PlusOfferTests.Press("Decline");
        yield return PlusOfferTests.Left();
        Check(!reply.Email.IsActive, "the answer is still waiting");
        Check(!DataOffers.ContractOffers.Snapshot().Any(o => o.UserId == player.Id && o._isActiveNegolations) && DataOffers.ContractOffers.Count <= offers,
            "declining left an offer out");
    }

    private static IEnumerable<Wait> SwitchedOff()
    {
        PlusOfferTests.On(PlusOfferTests.Signing);
        DataFinances.Club.OperationalBudget = 1_000_000;
        var reply = PlusOfferTests.Counter(PlusOfferTests.NewTerms(1_200, 0, 0.1));
        var (player, without) = (reply.Person, reply.Offer.CounterOffer);
        var named = (int)Math.Round(without * 0.9);
        Set(Mod, "QPContracts", false);
        reply.Email.Content.Actions.Confirm();
        foreach (var wait in Shown()) yield return wait;
        NothingOfQualityPlus();
        PlusOfferTests.Field("Contract wage").text = $"{named}";
        PlusOfferTests.Field("Contract months").text = "24";
        yield return Wait.Pause(0.4f);
        PlusOfferTests.Press("Send");
        yield return PlusOfferTests.Left();
        // As in the game's window, see PlusRuleTests.
        var sent = Sent(player);
        Same((named, without), (sent.Salary, sent.CounterOffer), "the wage that was sent and the one that has to be met");
        PlusOfferTests.Near(1d, PlusOfferTests.Share(sent), "the share with QP Contracts off");
        Set(Mod, "QPContracts", true);
        Check(Ask(Store, "OpenTerms", sent) == null, "Quality Plus kept terms with the offer");
    }

    private static IEnumerable<Wait> Off()
    {
        Set(Mod, OwnPage, false);
        var agreed = AgreedBid();
        agreed.Email.Content.Actions.Confirm();
        yield return Wait.Pause(0.5f);
        IsGames("an agreed bid");
        PopupCreator.Instance.ShowOffer(PlusOfferTests.Renewing());
        yield return Wait.Pause(0.5f);
        IsGames("a renewal");
        Set(Mod, OwnPage, true);
        PopupCreator.Instance.ShowOffer(PlusOfferTests.Renewing());
        foreach (var wait in Shown()) yield return wait;
    }

    private static IEnumerable<Wait> Length(bool friend)
    {
        PersonTests.Enable();
        var player = PlusOfferTests.Renewing();
        PersonOfferTests.Character(player, 0, friend ? 0 : 1);
        DataPlayer? mate = null;
        if (friend)
        {
            mate = GlobalValues.DataTeam.GetAllPlayers().Snapshot().First(p => p.Id != player.Id
                && !p.Retired && p.Contract is { IsContract: true, TypeContract: TypeContract.FULLTIME });
            DuoTests.Friends(player.Id, mate.Id);
        }
        var basis = player.ComputeWage(GlobalValues.TeamId, true);
        DataFinances.WageBudget = 10_000_000;
        PopupCreator.Instance.ShowOffer(player);
        foreach (var wait in Shown()) yield return wait;
        PlusOfferTests.Field("Contract months").text = "12";
        PlusOfferTests.Field("Contract wage").text = $"{basis}";
        yield return Wait.Pause(0.4f);
        Check(mate == null ? Words().Any(w => w.Contains("24 months or more") && w.Contains("+"))
            : Words().Any(w => w.Contains($"Best friend here: {mate.Nick}")), "the page doesn't say why the wage changes");
        NothingOfQualityPlus();
        PlusOfferTests.Press("Send");
        yield return PlusOfferTests.Left();
        var sent = Sent(player);
        Same((int)Math.Round(basis * (friend ? 0.95 : 1.1) / 100) * 100, (int)Math.Round(player.ComputeWage(sent.TeamInput, false) * NegotiationEngine.GetDurationWageMult(sent)),
            "the wage the game goes by after the line was shown");
    }

    private static IEnumerable<Wait> Lead()
    {
        var player = PersonRoleTests.Veterans()[0];
        PersonTests.Enable();
        Lean(player, 3, 1);
        DataFinances.WageBudget = 10_000_000;
        var wage = (int)Math.Ceiling(player.Salary * .9m);
        Ask("PersonCharacter", "OfferLead", player);
        foreach (var wait in Shown()) yield return wait;
        Same($"{wage}", Digits("Contract wage"), "the wage filled in to lead the academy team");
        Check(Words().Contains($"{Money(wage)} a month"), "the page doesn't show the wage to lead the academy team");
        NothingOfQualityPlus();
        PlusOfferTests.Press("Send");
        yield return PlusOfferTests.Left();
        var offer = Sent(player);
        ContractEngine.Instance.CreateSigningContractEmail(offer);
        Check(PlusPlaceTests.IsAgreed(offer), "the player didn't agree");
        PersonRoleTests.Begin(offer);
        yield return Wait.Pause(0.3f);
        Same(GlobalValues.DataTeam.GetAcademyTeam().Id, player.TeamId, "the leader's team");
    }

    private static IEnumerable<Wait> Photos()
    {
        var staff = GlobalValues.DataTeam.GetAllStaffs().Snapshot().FirstOrDefault(s => s.Role != StaffRole.Coach);
        SkipIf(staff == null, "needs someone on the staff who isn't a coach");
        var player = GlobalValues.DataTeam.GetAllPlayers().Snapshot().First();
        Check(!IsEnlarged(staff!), "the photo of staff is cut off");
        Check(IsEnlarged(player), "the photo of a player isn't enlarged");
        if (DataStaffs.GetMyStaffByRole(StaffRole.Coach) is { } coach) Check(IsEnlarged(coach), "the photo of a coach isn't enlarged");
        yield break;

        // Whether the photo reaches out of the square that cuts it off. A whole one also keeps its shape.
        static bool IsEnlarged(DataUser person)
        {
            var face = NativeUi.Face(Overlay.Root, person, 50f);
            try
            {
                var frame = face.Rect.Find("Picture").Cast<RectTransform>();
                var photo = frame.Find("Photo").Cast<RectTransform>();
                var (low, high) = (frame.InverseTransformPoint(photo.TransformPoint(photo.rect.min)), frame.InverseTransformPoint(photo.TransformPoint(photo.rect.max)));
                var isOut = low.x < frame.rect.xMin - 0.5f || low.y < frame.rect.yMin - 0.5f || high.x > frame.rect.xMax + 0.5f || high.y > frame.rect.yMax + 0.5f;
                Check(photo.GetComponent<Image>().preserveAspect, "the photo is pressed into its square");
                return isOut;
            }
            finally { face.Remove(); }
        }
    }
}
