using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class LibraryTests
{
    private const string Quality = "eskimodev.quality";

    internal static void Register()
    {
        Tests.Register("offers: buyer keeps no unused money", Quality, BuyerBudget);
        // Not a test, because the player only moves about two weeks later.
        TestCommands.Register("sale", "Has every offer accepted, sells a player for far more than the buyer has, and follows the deal until he moves.", _ => ExpensiveSale());
        Tests.Register("cheats: morale on signing day", Quality, Newcomer, fresh: true);
        Tests.Register("cheats: shop locks return", Quality, ShopLocks, fresh: true);
        Tests.Register("money: only move what fits", Quality, FullBudget);
        Tests.Register("hotkeys: first page wins", Quality, SharedKey);
        Tests.Register("rules: adding a rule during a check", Quality, AddedRule);
        Tests.Register("library: mods that need a newer one", Quality, Outdated);
        Tests.Register("library: first matching page on each lookup", Quality, PageLookup);
        Tests.Register("library: the game knows the version of the files", Quality, SameVersion);
        Tests.Register("library: broken ranking and invitation rules", Quality, BrokenRules);
        Tests.Register("events: an event inside a handler", Quality, NextFrame);
        Tests.Register("windows: opening another on close", Quality, OnClose);
        Tests.Register("windows: slider with saving off", Quality, SliderSaving);
        Tests.Register("windows: close when the settings can't be saved", Quality, CloseWithoutSaving);
        Tests.Register("saved data: ids differing only in case", Quality, SameId);
        Tests.Register("example: monthly stop in another career", Quality, MonthlyStop);
    }

    /// <summary>Sells a player for far more than the buyer has, and follows the deal until the day he moves.</summary>
    private static IEnumerable<Wait> ExpensiveSale()
    {
        const int price = 90_000_000;
        Set(Quality, "Cheats:Enabled", true);
        Set(Quality, "OffersAccepted", true);
        var (_, sold) = Experiments.Sell(price, 1);
        Same(1, sold, "sales agreed");
        var deal = DataOffers.ContractTransfers.Snapshot().Last(o => o.TeamOutput == GlobalValues.TeamId && o.TransferPrice == price);
        var (player, buyer) = (deal.User, DataTeams.Get(deal.TeamInput));
        Check(buyer.TransferBudget < price, $"{buyer.Name} still has ${buyer.TransferBudget:N0} although the player hasn't moved");
        var before = Situation.Budget(BudgetType.TRANSFER);
        for (var day = 0; day < 25 && player.TeamId == GlobalValues.TeamId; day++)
        {
            Situation.Clear(); // Also closes offers, but an agreed deal is kept elsewhere.
            foreach (var wait in BuiltInCommands.Advance(skip: false)) yield return wait;
        }
        Same(buyer.Id, player.TeamId, $"the club of the player after the day he was to move");
        var income = Situation.Budget(BudgetType.TRANSFER) - before;
        Check(income > price * 0.8, $"the club only got ${income:N0} of ${price:N0}"); // Other small costs can fall in the same days.
        Check(buyer.TransferBudget is >= 0 and < price, $"{buyer.Name} has ${buyer.TransferBudget:N0} left");
    }

    private static IEnumerable<Wait> BuyerBudget()
    {
        Set(Quality, "Cheats:Enabled", true);
        Set(Quality, "OffersAccepted", true);
        var buyer = Experiments.Rivals().First(t => !DataTeam.IsOwnedByUser(t));
        var before = buyer.TransferBudget;
        var offer = new ContractOffer { TeamInput = buyer.Id, TeamOutput = GlobalValues.TeamId, TransferPrice = 500_000 };
        try
        {
            buyer.TransferBudget = 100;
            var restore = Negotiations.Begin(offer);
            try
            {
                Same(offer.TransferPrice, buyer.TransferBudget, "money available for the answer");
                offer.CounterOffer = 200; // A different quote ends this attempt.
            }
            finally { Negotiations.End(restore); }
            Same(100, buyer.TransferBudget, "budget after a counteroffer");
            restore = Negotiations.Begin(offer);
            try { Negotiations.End(Negotiations.Begin(new ContractOffer())); }
            finally { Negotiations.End(restore); }
            Same(100, buyer.TransferBudget, "budget after a nested reply");
            Negotiations.EndMove(Negotiations.BeginMove(offer));
            Same(100, buyer.TransferBudget, "budget after an abandoned sale");
            restore = Negotiations.BeginMove(offer);
            try { buyer.TransferBudget -= offer.TransferPrice; }
            finally { Negotiations.EndMove(restore); }
            Same(0, buyer.TransferBudget, "budget after paying the fee");
        }
        finally { buyer.TransferBudget = before; }
        yield break;
    }

    private static IEnumerable<Wait> Newcomer()
    {
        Set(Quality, "Cheats:Enabled", true);
        Set(Quality, "MoraleHeld", true);
        var club = GlobalValues.DataTeam;
        var player = Experiments.Players().First(p => p.MentalStatus != null);
        Check(!People.IsMoraleHeld(player.MentalStatus), "another club's player was protected");
        player.MentalStatus._currentStatus = MentalStatusType.Burnout;
        ContractEngine.CreateNewContractPlayer(new ContractOffer(GlobalValues.CurrentDate, 24, player, club.Id, 9000, 0, TypeContract.FULLTIME, 0));
        Same(club.Id, player.TeamId, "the new club");
        Check(People.IsMoraleHeld(player.MentalStatus), "the new player was missed on signing day");
        yield return Wait.Pause(0.1f);
        player.MentalStatus.ShiftStatus(-1, MentalChangeReason.MoraleRecovery);
        Same(MentalStatusType.Charged, player.MentalStatus.CurrentStatus, "the new player's morale");
    }

    private static IEnumerable<Wait> ShopLocks()
    {
        Set(Quality, "Cheats:Enabled", true);
        GamePages.Open("home");
        yield return Wait.Pause(0.4f);
        Check(GamePages.Open("shop"), "the shop didn't open");
        yield return Wait.Until(() => BuiltInCommands.Active<ShopItemView>().Length > 0, "the shop's items");
        yield return Wait.Pause(0.4f);
        var view = BuiltInCommands.Active<ShopItemView>().First();
        var mouse = DataShopItems.GetBestOf(TypeShopItem.MOUSE);
        view.Init(mouse);
        Check(view._lockedContainer.activeSelf, "the best mouse was already unlocked");
        var before = (view._availableContainer.activeSelf, view._cg.alpha);
        Set(Quality, "ShopUnlocked", true);
        view.Init(mouse);
        Check(!view._lockedContainer.activeSelf, "the mouse stayed locked");
        Set(Quality, "ShopUnlocked", false);
        yield return Wait.Pause(0.1f);
        Check(view._lockedContainer.activeSelf, "the mouse stayed unlocked");
        Same(before, (view._availableContainer.activeSelf, view._cg.alpha), "the locked card");
        GamePages.Open("home");
        yield return Wait.Pause(0.4f);
    }

    private static IEnumerable<Wait> FullBudget()
    {
        var club = DataFinances.Club;
        var before = (club.TransferBudget, club.UnlocatedBudget);
        try
        {
            club.TransferBudget = int.MaxValue - 10;
            club.UnlocatedBudget = 40;
            Same(10, Money.Allocate(BudgetType.TRANSFER), "amount moved");
            Same(int.MaxValue, club.TransferBudget, "the full budget");
            Same(0, Money.Allocate(BudgetType.TRANSFER), "amount moved again");
            Same(30, Money.Unallocated, "money left over");
        }
        finally
        {
            (club.TransferBudget, club.UnlocatedBudget) = before;
            DataFinances.OnChangeBudget?.Invoke();
        }
        yield break;
    }

    private static IEnumerable<Wait> SharedKey()
    {
        GamePages.Open("home");
        yield return Wait.Pause(0.4f);
        Set(Quality, "Page hotkeys:Enabled", true);
        Set(Quality, "Page hotkeys:Talk", KeyCode.F2);
        Hotkeys.Run(key => key == KeyCode.F2);
        yield return Wait.Pause(0.4f);
        Same("inbox", MainWindows._instance._currentWindowName, "page on the shared key");
        Hotkeys.Run(key => key == KeyCode.F2);
        yield return Wait.Pause(0.4f);
        Same("inbox", MainWindows._instance._currentWindowName, "page when the first is already open");
        Set(Quality, "Page hotkeys:Mail", KeyCode.None);
        Hotkeys.Run(key => key == KeyCode.F2);
        yield return Wait.Pause(0.4f);
        Same("talk", MainWindows._instance._currentWindowName, "page after clearing the first key");
        GamePages.Open("home");
        yield return Wait.Pause(0.4f);
    }

    private static IEnumerable<Wait> AddedRule()
    {
        var rules = new Rules<Action>("test");
        var calls = "";
        rules.Add(Plugin.Id, () => { calls += "a"; rules.Add(Plugin.Id, () => calls += "c"); });
        rules.Add(Plugin.Id, () => calls += "b");
        rules.Each(run => run());
        Same("ab", calls, "first check");
        calls = "";
        rules.Each(run => run());
        Same("abc", calls, "second check");
        yield break;
    }

    private static IEnumerable<Wait> BrokenRules()
    {
        int BrokenPoints(DataTeam team) => throw new InvalidOperationException("test ranking rule");
        bool BrokenInvite(DataTeam team) => throw new InvalidOperationException("test invitation rule");
        int Higher(DataTeam team) => 1500;
        int Lower(DataTeam team) => 500;
        bool Invite(DataTeam team) => true;
        Career.MinimumRankingPoints += BrokenPoints;
        Career.MinimumRankingPoints += Higher;
        Career.MinimumRankingPoints += Lower;
        Career.AlwaysInvited += BrokenInvite;
        Career.AlwaysInvited += Invite;
        try
        {
            Same(1500, Career.MinimumFor(GlobalValues.DataTeam), "the highest minimum");
            Check(Career.IsAlwaysInvited(GlobalValues.DataTeam), "the invitation was lost");
            var errors = Errors.Take();
            Same(2, errors.Count, "errors logged");
            Check(errors.Any(e => e.Contains("test ranking rule")) && errors.Any(e => e.Contains("test invitation rule")), "wrong errors logged");
        }
        finally
        {
            Career.MinimumRankingPoints -= BrokenPoints;
            Career.MinimumRankingPoints -= Higher;
            Career.MinimumRankingPoints -= Lower;
            Career.AlwaysInvited -= BrokenInvite;
            Career.AlwaysInvited -= Invite;
        }
        yield break;
    }

    private static IEnumerable<Wait> NextFrame()
    {
        var club = GlobalValues.DataTeam;
        var renewal = new Signing(BuiltInCommands.Player(), club, club, new ContractOffer());
        var frames = new List<int>();
        void Signed(Signing signing)
        {
            if (signing != renewal) return;
            frames.Add(Time.frameCount);
            if (frames.Count == 1) GameEvents.Started(renewal);
        }
        GameEvents.Signed += Signed;
        try
        {
            GameEvents.Started(renewal);
            yield return Wait.Until(() => frames.Count == 2, "both events", 2f);
            Same(frames[0] + 1, frames[1], "frame of the second event");
        }
        finally { GameEvents.Signed -= Signed; }
    }

    private static IEnumerable<Wait> OnClose()
    {
        var next = ModMenu.Window(Plugin.Id, "From OnClosed");
        var first = ModMenu.Window(Plugin.Id, "First").OnClosed(() => ModMenu.Open(next));
        ModMenu.Open(first);
        ModMenu.Open(ModMenu.Window(Plugin.Id, "Replacement"));
        yield return Wait.Pause(0f);
        int Windows() => Overlay.Root.GetComponentsInChildren<RectTransform>().Count(t => t.name == "ModOptionsWindow");
        Same(1, Windows(), "windows open");
        Check(MenuWindow.Current?.Page == next, "the window opened by OnClosed was lost");
        ModMenu.Close();
        yield return Wait.Pause(0f);
        Same(0, Windows(), "windows left behind");
    }

    private static IEnumerable<Wait> SliderSaving()
    {
        var file = ConfigOf(Quality);
        var days = (ConfigEntry<int>)file[file.Keys.Single(k => k.Key == "LongestSkip")];
        Check(!file.SaveOnConfigSet, "the test started with saving on");
        ModMenu.Open(ModMenu.Window(Plugin.Id, "Saving").Slider("Days", days, 7, 365));
        yield return Wait.Pause(0f);
        try
        {
            Overlay.Root.GetComponentsInChildren<Slider>().Single().value = 20;
            Same(20, days.Value, "the slider setting");
            Check(!file.SaveOnConfigSet, "the slider turned saving on");
        }
        finally
        {
            file.SaveOnConfigSet = false;
            ModMenu.Close();
        }
        Check(!file.SaveOnConfigSet, "closing the window turned saving on");
    }

    /// <summary>A settings file that is locked or read-only, for example by a sync program.</summary>
    private static IEnumerable<Wait> CloseWithoutSaving()
    {
        var file = ConfigOf(Quality);
        var days = (ConfigEntry<int>)file[file.Keys.Single(k => k.Key == "LongestSkip")];
        ModMenu.Open(ModMenu.Window(Plugin.Id, "Locked").Slider("Days", days, 7, 365));
        yield return Wait.Pause(0f);
        try
        {
            file.SaveOnConfigSet = true;
            using (new FileStream(file.ConfigFilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Overlay.Root.GetComponentsInChildren<Slider>().Single().value = 21;
                ModMenu.Close();
            }
        }
        finally { file.SaveOnConfigSet = false; }
        yield return Wait.Pause(0f);
        Same(0, Overlay.Root.GetComponentsInChildren<RectTransform>().Count(t => t.name == "ModOptionsWindow"), "windows left behind");
        Check(Errors.Take().Any(e => e.Contains("saving the settings")), "the failed save was not logged");
    }

    private static IEnumerable<Wait> SameId()
    {
        // EventTests already owns Plugin.Id.
        var refused = false;
        try { _ = new CareerData<object>(Plugin.Id.ToUpperInvariant()); }
        catch (ArgumentException) { refused = true; }
        Check(refused, "two mods could write to the same career file");
        yield break;
    }

    private static IEnumerable<Wait> MonthlyStop()
    {
        const string example = "example.mod";
        SkipIf(!OtherMods.IsLoaded(example), "the example mod isn't installed");
        foreach (var wait in BuiltInCommands.Fresh(null)) yield return wait;
        SkipIf(GlobalValues.CurrentDate.Day != 1, "the clean career must start on the first of a month");
        var file = ConfigOf(example);
        var stop = (ConfigEntry<bool>)file[file.Keys.Single(k => k.Key == "StopMonthly")];
        var before = (file.SaveOnConfigSet, stop.Value);
        try
        {
            file.SaveOnConfigSet = false;
            stop.Value = true;
            Check(DayAdvance.ShouldStop() && !DayAdvance.ShouldStop(), "the first career didn't stop exactly once");
            foreach (var wait in BuiltInCommands.Fresh(null)) yield return wait;
            Check(DayAdvance.ShouldStop(), "the earlier career's stop was remembered");
        }
        finally { (stop.Value, file.SaveOnConfigSet) = (before.Value, before.SaveOnConfigSet); }
    }

    /// <summary>The loader, the problem report and other mods' dependencies go by the version in the code, not by the one of the file.</summary>
    private static IEnumerable<Wait> SameVersion()
    {
        var plugins = BepInEx.Unity.IL2CPP.IL2CPPChainloader.Instance.Plugins;
        foreach (var id in new[] { QualityLib.Plugin.Id, Quality })
        {
            var plugin = plugins[id];
            var file = System.Diagnostics.FileVersionInfo.GetVersionInfo(plugin.Location).ProductVersion!.Split('+')[0];
            Same($"{plugin.Metadata.Name} {file}", $"{plugin}", "the name and version the loader shows");
        }
        yield break;
    }

    private static IEnumerable<Wait> PageLookup()
    {
        Check(ModPages.All.Count > 1, "need several registered pages");
        foreach (var page in ModPages.All)
            Same(ModPages.All.Find(p => p.Name == page.Name), ModPages.FindPage(page.Name), "selected page");
        Check(ModPages.FindPage("home") == null, "Home was taken for a mod page");
        // Two with one name. No frame passes in between, so the game never sees them.
        var (one, two) = (new ModPage { Name = "test.same" }, new ModPage { Name = "test.same" });
        ModPages.All.Add(one);
        ModPages.All.Add(two);
        try { Check(ReferenceEquals(one, ModPages.FindPage("test.same")), "the second of two pages with one name was selected"); }
        finally { ModPages.All.Remove(one); ModPages.All.Remove(two); }
        Check(ModPages.FindPage(null) == null, "a page was selected without a window");
        yield break;
    }

    private static IEnumerable<Wait> Outdated()
    {
        // What the loader writes, with the names of the mods first.
        var old = $"Could not load [Quality 9.0.0] because the following dependencies are installed with an incompatible version: {QualityLib.Plugin.Id} (>=9.0.0). Update the listed plugin(s) to a version that satisfies the requirement.";
        var other = "Could not load [Another mod 1.0.0] because the following dependencies are installed with an incompatible version: someone.else (>=2.0.0).";
        var missing = "Could not load [Third mod 1.0.0] because it has missing dependencies: someone.else (>=2.0.0). Install the listed plugin(s) and restart the game.";
        Same("Quality 9.0.0", string.Join(", ", GameCheck.Outdated(new[] { other, old, missing, old })), "the mods that need a newer QualityLib");
        Same(0, GameCheck.Outdated(BepInEx.Unity.IL2CPP.IL2CPPChainloader.Instance.DependencyErrors).Count, "mods left out now");
        yield break;
    }
}
