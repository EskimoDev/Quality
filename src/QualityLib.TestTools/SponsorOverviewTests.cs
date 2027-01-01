using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlayerCareerTests;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.SponsorDealTests;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static partial class SponsorsPageTests
{
    internal static void RegisterOverview()
    {
        Test("fires and signs again", Fire);
        Test("tutorial and drawing failure", Fallback);
        Test("search and page numbers", Search);
        Test("returns after the pages were hidden", Returns);
        Test("two or three goals", GoalChanges);
    }

    private static IEnumerable<Wait> Fire()
    {
        Prepare("none");
        var brand = SignOne();
        NextDay();
        ToThe(20);
        Check(From(brand) > 0, "the first contract never paid");
        foreach (var wait in Open(Overview)) yield return wait;
        foreach (var wait in SelectBrand(brand)) yield return wait;
        Check(!Seen(Chooser._fireBtn.transform), "the game's Fire is still visible");
        NativeTests.Press(InDetails("Sponsor details"), 0.02f);
        var question = PopupCreator.Instance._popupYesNo;
        Check(!question.gameObject.activeInHierarchy, "a click went through the card");
        NativeTests.Press(InDetails("Fire sponsor"));
        yield return Wait.Until(() => question.gameObject.activeInHierarchy, "confirmation before firing", 5f);
        Check(Engine.IsMySponsor(brand), "fired before confirmation");
        question.ClickButtonYes();
        yield return Wait.Until(() => !Engine.IsMySponsor(brand) && !Texts(Details).Contains("Fire"), "the sponsor to leave", 5f);
        NextDay();
        Engine.ContractSponsor(brand);
        NextDay();
        Check(Answer(brand, "Results", 12), "no second contract");
        foreach (var wait in Open(Mine)) yield return wait;
        var card = Part($"Sponsor {brand.Id}");
        Check(Texts(card).Contains("Not paid yet"), "the card kept the old payment");
        Check(Texts(Page).TakeWhile(t => t != "Last payments").Last() == Money(0), "the total kept the old payment");
        foreach (var wait in Press(card)) yield return wait;
        foreach (var wait in Press(Part("View contract"))) yield return wait;
        Check(Texts(Contract()).Contains("Not paid yet"), "the window kept the old payment");
        foreach (var wait in Press(CloseButton())) yield return wait;
    }

    private static IEnumerable<Wait> Fallback()
    {
        Prepare("none");
        var brand = Free()!;
        foreach (var wait in Open(Overview)) yield return wait;
        foreach (var wait in SelectBrand(brand)) yield return wait;
        Check(!Seen(Chooser._offerBtn.transform), "the game's Offer is still visible");
        try
        {
            GlobalValues.IsTutorial = true;
            GameParts.Refresh();
            yield return Wait.Pause(Calm);
            Original();
        }
        finally
        {
            GlobalValues.IsTutorial = false;
            GameParts.Refresh();
        }
        foreach (var wait in SelectBrand(brand)) yield return wait;
        var draw = AccessTools.Method(AccessTools.TypeByName("Quality.SponsorDetails"), "Draw");
        var harmony = new Harmony(Plugin.Id + ".broken-overview");
        harmony.Patch(draw, postfix: new HarmonyMethod(typeof(SponsorsPageTests), nameof(BreakDrawing)));
        try
        {
            Chooser.ChooseSponor(brand);
            yield return Wait.Pause(Calm);
            Check(Errors.Take().Single().Contains("on purpose"), "the drawing error was not logged");
            Original(buttons: true);
        }
        finally { harmony.Unpatch(draw, HarmonyPatchType.Postfix, harmony.Id); }
        foreach (var wait in SelectBrand(brand)) yield return wait;
        Set(Mod, "QPFinances", false);
        yield return Wait.Pause(Calm);
        Original();

        static void Original(bool buttons = false)
        {
            Check(Details == null && ShowsGames() && Seen(Chooser.infoGo.transform) && Window._topMenu._topbuttons.Snapshot().All(Seen), "the game's panel or tabs are missing");
            var offer = Chooser._offerBtn.transform;
            Check(Seen(offer) && offer.GetComponentsInParent<CanvasGroup>().All(g => g.blocksRaycasts && g.interactable), "the game lost Offer");
            ScreenButtons.Refresh();
            var bar = Texts(Active<RectTransform>().FirstOrDefault(t => t.name == "ScreenButtons"));
            foreach (var label in new[] { "My sponsors", "Offers" })
                Same(buttons, bar.Contains(label, StringComparer.OrdinalIgnoreCase), $"button for {label} in the top bar");
        }
    }

    private static void BreakDrawing() => throw new InvalidOperationException("drawing failed on purpose");

    private static IEnumerable<Wait> Search()
    {
        On();
        foreach (var wait in Open(Overview)) yield return wait;
        var pages = Chooser._pagination;
        Check(Chooser._sponosrs.Count > pages.ItemsPerPage, "no second page of sponsors");
        var first = pages.CurrentPage;
        var brand = ClickRow();
        yield return Wait.Pause(Calm);
        Selected(brand);
        if (pages.TryCast<PaginationWithNumbers>() is { } numbers)
        {
            var next = numbers._pagButtons.Snapshot().First(b => Seen(b) && b.currentNum == first + 2);
            NativeTests.Press(next.GetComponent<RectTransform>());
        }
        else pages.ShiftPage(1);
        yield return Wait.Pause(Calm);
        Same(first + 1, pages.CurrentPage, "second page");
        Check(!Rows().Any(r => r.Sponsor.Id == brand.Id), "the list didn't move");
        Selected(brand);
        var other = ClickRow();
        yield return Wait.Pause(Calm);
        Selected(other);
        Chooser._searchText.text = other.Name;
        yield return Wait.Pause(Calm);
        Check(Chooser._sponosrs.Count <= pages.ItemsPerPage && Rows().Any(r => r.Sponsor.Id == other.Id), "search didn't narrow the list to the selected brand");
        Selected(other);
        Chooser._searchText.text = "";
        yield return Wait.Pause(Calm);
        Check(Chooser._sponosrs.Count > pages.ItemsPerPage, "clearing search didn't bring the pages back");
        Selected(other);

        static IEnumerable<ChooseSponsorPrefab> Rows() => Chooser._sponsorViews.Snapshot().Where(r => Seen(r.btn) && r.Sponsor != null);
        static DataSponsor ClickRow()
        {
            var row = Rows().First(r => r.Sponsor.Id != Chooser._currentSponsor?.Id);
            NativeTests.Press(row.btn.GetComponent<RectTransform>());
            return row.Sponsor;
        }
        static void Selected(DataSponsor brand) => Check(Chooser._currentSponsor?.Id == brand.Id && Texts(Details).Contains(brand.Name.ToUpperInvariant()), "list and card disagree");
    }

    private static IEnumerable<Wait> Returns()
    {
        Prepare("none");
        var brand = Free()!;
        foreach (var wait in Open(Overview)) yield return wait;
        foreach (var wait in SelectBrand(brand)) yield return wait;
        var pages = MainWindows._instance.gameObject;
        pages.SetActive(false);
        try
        {
            Engine.ContractSponsor(brand);
            NextDay();
            yield return Wait.Pause(Calm);
            Check(GamePages.Current == null && Details == null, "the page didn't go away");
        }
        finally { pages.SetActive(true); }
        yield return Wait.Pause(Calm);
        Check(Texts(Details).Contains(brand.Name.ToUpperInvariant()) && Texts(Details).Contains("View contract") && !Seen(Chooser._revenue), "missing new deal after the page returned");
    }

    private static IEnumerable<Wait> GoalChanges()
    {
        Prepare("none");
        var brand = Free(s => s.Tier == Tier.D && Wants(s)) ?? throw new TestFailed("no interested sponsor");
        foreach (var wait in Open(Overview)) yield return wait;
        brand.Country = "";
        foreach (var wait in SelectBrand(brand)) yield return wait;
        var two = Texts(Details);
        Check(two.Count(t => t.Contains("last day")) == 1 && two.Any(t => t.Contains("Results adds a top-four goal")), "Results didn't add a goal");
        var squad = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot();
        var star = squad.First(p => p.Contract is { IsContract: true } && !ContractEngine.IsOnLoan(p) && !two.Any(t => t.StartsWith(p.Nick + " is still")));
        foreach (var player in squad) player.PrRating = player.Id == star.Id ? 100 : 0;
        brand.Country = DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot()
            .Where(p => !p.Retired && !string.IsNullOrEmpty(p.Country)).GroupBy(p => p.Country).First(g => g.Count() >= 10).Key;
        foreach (var wait in SelectBrand(brand)) yield return wait;
        var three = Texts(Details);
        Check(three.Contains($"{star.Nick} is still with you on the last day"), "preview kept the old star");
        Check(three.Count(t => t.Contains("last day")) == 2 && three.Any(t => t.Contains("Results replaces the last goal")), "Results promised a fourth goal");
    }
}
