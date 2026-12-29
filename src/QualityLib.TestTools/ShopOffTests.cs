using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Situation;
using static QualityLib.TestTools.Tests;
using static TypeShopItem;

namespace QualityLib.TestTools;

/// <summary>The option that turns the shop off.</summary>
internal static class ShopOffTests
{
    private const string Mod = "eskimodev.quality";
    private const string Setting = "TurnOff";
    private static readonly DialogSubject[] Subjects = { DialogSubject.purchasing_new_peripherals, DialogSubject.player_complaints_about_office };
    private static int Money => DataFinances.Get(BudgetType.OPERATIONAL);
    private static PopupOrder Order => PopupCreator.Instance._orderPopup;

    internal static void Register()
    {
        TestCommands.Register("shopoffpic", "After fresh, take the shot-shopoff pictures of the Shop page, the Basecamp page and the setting.", _ => Pictures());
        // Run them with "test shop off:".
        Tests.Register("shop off: off by default", Mod, Default);
        Tests.Register("shop off: gear adds nothing, and again when back on", Mod, Gear, fresh: true);
        Tests.Register("shop off: nothing is bought or sold", Mod, Blocked, fresh: true);
        Tests.Register("shop off: no complaints", Mod, NoComplaints, fresh: true);
        Tests.Register("shop off: open chats and promises are dropped", Mod, Dropped, fresh: true);
        Tests.Register("shop off: the Shop and Basecamp pages", Mod, Pages, fresh: true);
        Tests.Register("shop off: unrelated chats, queued chats and promises stay", Mod, Unrelated, fresh: true);
        Tests.Register("shop off: installing and confirming an order are blocked", Mod, InventoryAndOrder, fresh: true);
        Tests.Register("shop off: nothing is agreed or bought over a skip", Mod, Skip, fresh: true);
        Tests.Register("shop off: Continue in the same frame", Mod, SameFrame, fresh: true);
        Tests.Register("shop off: the top 20 by strength is worked out again", Mod, Ranking, fresh: true);
        Tests.Register("shop off: gear counts while a save loads", Mod, Loading, fresh: true);

        var harmony = new Harmony(Plugin.Id + ".shopoff");
        harmony.Patch(AccessTools.Method(typeof(DataUser), nameof(DataUser.ApplyMentalShift)),
            prefix: new HarmonyMethod(typeof(ShopOffTests), nameof(Shifting)));
        harmony.Patch(AccessTools.Method(typeof(SlotController), nameof(SlotController.MigrateMarketWageScale)),
            prefix: new HarmonyMethod(typeof(ShopOffTests), nameof(Migrating)));
    }

    // Who the game has tried to punish for an ignored chat or a broken promise. Morale alone may not move.
    private static readonly List<string> Penalized = new();
    private static AttributeType? _watched;
    private static float _atMigration;

    private static void Shifting(DataUser __instance, MentalChangeReason reason)
    {
        if (reason is MentalChangeReason.IgnoredDialog or MentalChangeReason.PromiseFailed) Penalized.Add(__instance.Id);
    }

    private static void Migrating()
    {
        if (_watched is { } type) _atMigration = DataShopItems.GetTotalBonus(type);
    }

    private static void DueToday(DialogSubject subject)
    {
        foreach (var promise in DataTalks.Promises.Snapshot().Where(p => p.Subject == subject)) promise.FinishDate = GlobalValues.CurrentDate;
    }

    private static bool Promised(DialogSubject subject) => DataTalks.Promises.Snapshot().Any(p => p.Subject == subject);

    private static void Queue(DialogSubject subject, DataUser user, TypeAuthor author) =>
        DataTalks.Pools.Add(new TalkDialogPool(DataChatDialogs.ReturnChatDialogIdBySubject(subject), user, author, ""));

    private static DataTalk Raise(DialogSubject subject, DataUser author)
    {
        TalkEventEngine.Instance.CreateDialogBySubject(subject, author, "");
        return DataTalks.Talks.Snapshot().Single(t => !t.IsEnd && t.UserId == author.Id);
    }

    private static IEnumerable<Wait> Turn(bool off)
    {
        // A career may load with the option still on from the test before, and the settings are reset without a frame in between.
        // Let a frame see it off first, so that turning it on is a change.
        if (off)
        {
            Set(Mod, Setting, false);
            yield return Wait.Pause(0.1f);
        }
        Set(Mod, Setting, off);
        yield return Wait.Pause(0.4f);
        Same(off, Shop.IsOff, "whether the shop is off");
    }

    private static IEnumerable<Wait> Default()
    {
        Same(false, (bool)ConfigOf(Mod)[new ConfigDefinition("Shop", Setting)].DefaultValue, "the default");
        Check(!Shop.IsOff, "the shop is off without the option");
        yield break;
    }

    private static DataShopItem Install(TypeShopItem type)
    {
        var item = DataShopItems.All.Snapshot().Where(i => i.Type == type && i.Price > 0 && !DataShopItems.Owned.Contains(i))
            .OrderBy(i => i.RatingItem).Last();
        DataShopItems.AddToOwned(item);
        BasecampEngine.Instance.Apply(item);
        return item;
    }

    private static string Lists() => string.Join(",", DataShopItems.Owned.Snapshot().Select(i => i.Id)) + "|"
        + string.Join(",", DataShopItems.Equipped.Snapshot().Select(i => i.Id));

    private static IEnumerable<Wait> Gear()
    {
        Install(MOUSE);
        Install(KEYBOARD);
        DataShopItems.InvalidateBonusCache();
        var own = Player();
        var other = DataTeams.List.Cast<Il2CppSystem.Collections.Generic.List<DataTeam>>().Snapshot().Where(t => !DataTeam.IsOwnedByUser(t.Id))
            .Select(t => t.GetAllPlayers().Snapshot().FirstOrDefault()).First(p => p != null)!;
        var types = Enum.GetValues<AttributeType>().Where(t => own.GetEffectiveAttribute(t, true) > own.GetEffectiveAttribute(t, false)).ToList();
        Check(types.Count > 0, "the new gear gives the player no bonus, so there is nothing to test");

        float[] Read(DataPlayer player) => types.Select(t => player.GetEffectiveAttribute(t, true)).ToArray();
        float[] Bare(DataPlayer player) => types.Select(t => player.GetEffectiveAttribute(t, false)).ToArray();
        var with = Read(own);
        var power = own.CalculatePower();
        var computer = Read(other);
        var computerPower = other.CalculatePower();
        var lists = Lists();
        var money = Money;

        foreach (var wait in Turn(true)) yield return wait;
        Check(Bare(own).SequenceEqual(Read(own)), "the player still has a gear bonus");
        Check(own.CalculatePower() < power, "the player's strength still counts the gear");
        Check(computer.SequenceEqual(Read(other)), "a computer club's player changed");
        Same(computerPower, other.CalculatePower(), "a computer club's player's strength");
        Same(lists, Lists(), "owned and installed items");
        Same(money, Money, "money");

        foreach (var wait in Turn(false)) yield return wait;
        Check(with.SequenceEqual(Read(own)), "the bonus didn't come back");
        Same(power, own.CalculatePower(), "the player's strength afterwards");
        Same(lists, Lists(), "owned and installed items afterwards");
    }

    private static IEnumerable<Wait> Blocked()
    {
        var installed = Install(MOUSE);
        Career.AddMoney(BudgetType.OPERATIONAL, 100_000_000 - Money);
        var wanted = DataShopItems.All.Snapshot().Where(i => i.Type == KEYBOARD && i.Price > 0 && !DataShopItems.Owned.Contains(i)).ToList();
        DataShopItems.AddToCart(wanted[0]);
        Check(GamePages.Open("shop"), "could not open the shop");
        yield return Wait.Pause(0.7f);
        var page = MainWindows._instance._shop.Cast<ShopWindow_v2>();
        page.ShowCart();
        yield return Wait.Pause(0.4f);
        Check(Order.gameObject.activeSelf, "the cart didn't open with the shop on");
        var lists = Lists();
        var money = Money;
        var cart = DataShopItems.InCart.Count;

        foreach (var wait in Turn(true)) yield return wait;
        Check(!Order.gameObject.activeSelf, "the open cart stayed open");
        page.ShowCart();
        yield return Wait.Pause(0.4f);
        Check(!Order.gameObject.activeSelf, "the cart opened");
        DataShopItems.AddToCart(wanted[1]);
        Same(cart, DataShopItems.InCart.Count, "items in the cart");
        ShopEngine.Instance.BuyBucket();
        BasecampEngine.Instance.SellItem(installed);
        yield return Wait.Pause(0.4f);
        Same(lists, Lists(), "owned and installed items");
        Same(money, Money, "money");

        foreach (var wait in Turn(false)) yield return wait;
        DataShopItems.AddToCart(wanted[1]);
        Same(cart + 1, DataShopItems.InCart.Count, "items in the cart with the shop on again");
        DataShopItems.ClearCart();
    }

    private static IEnumerable<Wait> NoComplaints()
    {
        foreach (var wait in Turn(true)) yield return wait;
        foreach (var subject in Subjects) TalkEventEngine.Instance.CreateDialogBySubject(subject, Player(), "");
        yield return Wait.Pause(0.4f);
        Same(0, OpenChats, "open chats");
        Same(0, DataTalks.Pools.Count, "queued chats");
        foreach (var subject in Subjects) TalkEventEngine.Instance.CreatePromise(Player(), subject, "", GlobalValues.CurrentDate);
        Same(0, DataTalks.Promises.Count, "promises");

        foreach (var wait in Turn(false)) yield return wait;
        TalkEventEngine.Instance.CreateDialogBySubject(Subjects[0], Player(), "");
        Same(1, OpenChats, "open chats with the shop on again");
    }

    private static IEnumerable<Wait> Dropped()
    {
        Set(Mod, "OfficeComplaints", "AskMe");
        var player = Player();
        foreach (var subject in Subjects)
        {
            // With the shop on, a promise broken today is punished. So the watch for it works.
            Penalized.Clear();
            TalkEventEngine.Instance.CreatePromise(player, subject, "", GlobalValues.CurrentDate);
            DueToday(subject);
            TalkEventEngine.Instance.CheckPromises();
            Check(Penalized.Contains(player.Id), $"a broken promise about {subject} was not punished, so this proves nothing");

            var talk = Raise(subject, player);
            TalkEventEngine.Instance.CreatePromise(player, subject, "", GlobalValues.CurrentDate);
            DueToday(subject);
            Queue(subject, player, talk.AuthorType);
            Check(Promised(subject), $"no promise about {subject} to test with");
            Check(DayIsHeld() && !talk.IsEnd, $"{subject} didn't stop the day with the shop on");
            var messages = talk.Messages.Count;

            // The promise is judged in the same frame, before anything else has had a chance to remove it.
            Penalized.Clear();
            Set(Mod, Setting, true);
            TalkEventEngine.Instance.CheckPromises();
            yield return Wait.Pause(0.4f);
            Check(!Penalized.Contains(player.Id), $"the player was punished over {subject}");
            Check(talk.IsEnd, $"the chat about {subject} still waits");
            Same(messages, talk.Messages.Count, $"messages in the chat about {subject}, as an outcome would add one");
            Check(talk.Messages.Snapshot().Where(m => ShopOff.About(m.Message.Subject)).All(m => m.IsRead),$"the chat about {subject} is still unread");
            Check(!Promised(subject), $"the promise about {subject} is still running");
            Same(0, DataTalks.Pools.Count, "queued chats");
            Check(ContinueIsUsable, $"Continue is still greyed out after {subject}");
            Check(!DayIsHeld(), $"something about {subject} still stops the day");

            foreach (var wait in Turn(false)) yield return wait;
            Check(talk.IsEnd && !Promised(subject), $"{subject} came back with the shop");
            Check(!Penalized.Contains(player.Id), $"the player was punished over {subject} afterwards");
        }
    }

    private static IEnumerable<Wait> Pages()
    {
        foreach (var name in new[] { "shop", "basecamp" })
        {
            Check(GamePages.Open(name), $"could not open {name}");
            yield return Wait.Pause(0.8f);
            var windows = MainWindows._instance;
            var window = (name == "shop" ? windows._shop : windows._basecamp).GetComponent<RectTransform>();
            var before = Enumerable.Range(0, window.childCount).Select(i => window.GetChild(i)).Select(c => (Child: c, Look: LookOf(c))).ToList();

            foreach (var wait in Turn(true)) yield return wait;
            Check(window.Find(ShopOff.Name) is { } notice && notice.gameObject.activeInHierarchy, $"no notice on {name}");
            foreach (var (child, _) in before) Same((0f, false, false), LookOf(child), $"{child.name} on {name}");

            foreach (var wait in Turn(false)) yield return wait;
            yield return Wait.Pause(0.5f);
            Check(window.Find(ShopOff.Name) is not { } left || !left.gameObject.activeSelf, $"the notice stayed on {name}");
            foreach (var (child, look) in before) Same(look, LookOf(child), $"{child.name} on {name} afterwards");

            Check(GamePages.Open("home"), "could not open Home");
            yield return Wait.Pause(0.5f);
        }

        // Both pages are visited while the shop is off, and it is switched on again from Home, as the game keeps the pages.
        var seen = new Dictionary<string, (List<(Transform Child, (float, bool, bool) Look)> Children, int Clickable)>();
        foreach (var name in new[] { "shop", "basecamp" })
        {
            Check(GamePages.Open(name), $"could not open {name}");
            yield return Wait.Pause(0.8f);
            var window = Window(name);
            seen[name] = (Enumerable.Range(0, window.childCount).Select(i => window.GetChild(i))
                .Where(c => c.name != ShopOff.Name).Select(c => (c, LookOf(c))).ToList(), Clickable(window));
            Check(seen[name].Clickable > 0, $"nothing to click on {name}, so this proves nothing");
            Check(GamePages.Open("home"), "could not open Home");
            yield return Wait.Pause(0.5f);
        }
        foreach (var wait in Turn(true)) yield return wait;
        foreach (var name in seen.Keys)
        {
            Check(GamePages.Open(name), $"could not open {name}");
            yield return Wait.Pause(0.8f);
            Check(Window(name).Find(ShopOff.Name) is { } notice && notice.gameObject.activeInHierarchy, $"no notice on {name} when opened");
            Same(0, Clickable(Window(name)), $"buttons that can be clicked on {name} with the shop off");
            Check(GamePages.Open("home"), "could not open Home");
            yield return Wait.Pause(0.5f);
        }
        foreach (var wait in Turn(false)) yield return wait;
        foreach (var (name, (children, clickable)) in seen)
        {
            Check(GamePages.Open(name), $"could not open {name}");
            yield return Wait.Pause(0.8f);
            var window = Window(name);
            Check(window.Find(ShopOff.Name) is not { } left || !left.gameObject.activeSelf, $"the notice is back on {name}");
            foreach (var (child, look) in children) Same(look, LookOf(child), $"{child.name} on {name} when opened again");
            Same(clickable, Clickable(window), $"buttons that can be clicked on {name} when opened again");
            Check(GamePages.Open("home"), "could not open Home");
            yield return Wait.Pause(0.5f);
        }

        static RectTransform Window(string name)
        {
            var windows = MainWindows._instance;
            return (name == "shop" ? windows._shop : windows._basecamp).GetComponent<RectTransform>();
        }

        static int Clickable(RectTransform window) => window.GetComponentsInChildren<Button>().Count(CanClick);

        static (float Alpha, bool Interactable, bool Blocks) LookOf(Transform child) =>
            child.GetComponent<CanvasGroup>() is { } group ? (group.alpha, group.interactable, group.blocksRaycasts) : (1f, true, true);
    }

    private static IEnumerable<Wait> Unrelated()
    {
        var squad = GlobalValues.DataTeam.GetAllPlayers().Snapshot().Take(3).ToList();
        var outsider = DataTeams.List.Cast<Il2CppSystem.Collections.Generic.List<DataTeam>>().Snapshot().Where(t => !DataTeam.IsOwnedByUser(t.Id))
            .Select(t => t.GetAllPlayers().Snapshot().FirstOrDefault()).First(p => p != null)!;
        var (id, otherId) = (squad[0].Id, squad[1].Id);

        var other = Raise(DialogSubject.bench_sitting, squad[1]);
        TalkEventEngine.Instance.CreatePromise(squad[2], DialogSubject.contract_renewal, "", GlobalValues.CurrentDate);
        Check(Promised(DialogSubject.contract_renewal), "no unrelated promise to test with");
        var target = Raise(Subjects[0], squad[0]);
        // The game drops this one as soon as it tidies up its chats, which switching the shop off must not make it do.
        Check(!DataTalks.CanBeAnswered((DataUser)outsider), "another club's player can be answered, so this proves nothing");
        Queue(DialogSubject.bench_sitting, outsider, other.AuthorType);
        Queue(Subjects[0], squad[0], target.AuthorType);
        Queue(DialogSubject.bench_sitting, squad[2], other.AuthorType);

        string Others() =>
            string.Join(";", DataTalks.Talks.Snapshot().Where(t => t.UserId != id)
                .Select(t => $"{t.UserId},{t.IsEnd}," + string.Join("/", t.Messages.Snapshot().Select(m => $"{m.IdDialog}:{m.IsRead}"))))
            + "|" + string.Join(";", DataTalks.Pools.Snapshot()
                .Where(p => DataChatDialogs.ReturnChatDialogById(p.IdDialog) is not { } dialog || !ShopOff.About(dialog.Subject))
                .Select(p => $"{p.IdDialog}:{p.UserId}"))
            + "|" + string.Join(";", DataTalks.Promises.Snapshot().Select(p => $"{p.AuthorId}:{p.Subject}:{p.FinishDate.Ticks}"));

        var before = Others();
        foreach (var wait in Turn(true)) yield return wait;
        Check(target.IsEnd, "the chat about gear still waits");
        Same(before, Others(), "unrelated chats, queued chats and promises");
        Check(!other.IsEnd, "the unrelated chat was ended");

        foreach (var wait in Turn(false)) yield return wait;
        for (var i = DataTalks.Pools.Count - 1; i >= 0; i--)
            if (DataTalks.Pools[i].UserId == outsider.Id) DataTalks.Pools.RemoveAt(i);
        before = Others();
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        Same(before, Others(), "unrelated chats, queued chats and promises after saving and loading");
        Check(DataTalks.Talks.Snapshot().Single(t => t.UserId == id).IsEnd, "the old question opened again");
        Check(!DataTalks.Talks.Snapshot().Single(t => t.UserId == otherId).IsEnd, "the unrelated chat is closed after loading");
        Raise(Subjects[0], DataPlayers.Get(id));
    }

    private static IEnumerable<Wait> InventoryAndOrder()
    {
        var mice = DataShopItems.All.Snapshot().Where(i => i.Type == MOUSE && i.Price > 0 && !DataShopItems.Owned.Contains(i))
            .OrderBy(i => i.RatingItem).ToList();
        var (weak, strong) = (mice[0], mice[^1]);
        DataShopItems.AddToOwned(weak);
        BasecampEngine.Instance.Apply(weak);
        DataShopItems.AddToOwned(strong);
        Career.AddMoney(BudgetType.OPERATIONAL, 100_000_000 - Money);
        var wanted = DataShopItems.All.Snapshot().Where(i => i.Type == KEYBOARD && i.Price > 0 && !DataShopItems.Owned.Contains(i)).OrderBy(i => i.Price).First();
        DataShopItems.ClearCart();
        DataShopItems.AddToCart(wanted);

        Check(GamePages.Open("basecamp"), "could not open the basecamp");
        yield return Wait.Pause(0.7f);
        var basecamp = MainWindows._instance._basecamp.Cast<Basecamp_v2>();
        basecamp.ShowType(MOUSE);
        yield return Wait.Pause(0.4f);
        InventoryItemView Card() => basecamp._items.Snapshot().FirstOrDefault(v => v.gameObject.activeInHierarchy && v._item != null && v._item.Id == strong.Id)
            ?? throw new TestFailed("the better mouse is not in the inventory");
        var card = Card();
        var lists = Lists();
        var money = Money;
        var cart = DataShopItems.InCart.Count;

        foreach (var wait in Turn(true)) yield return wait;
        card.Equip();
        Order.Confirm();
        yield return Wait.Pause(0.4f);
        Same(lists, Lists(), "owned and installed items");
        Same(money, Money, "money");
        Same(cart, DataShopItems.InCart.Count, "items in the cart");

        // The same two do something with the shop on.
        foreach (var wait in Turn(false)) yield return wait;
        yield return Wait.Pause(0.4f);
        basecamp.ShowType(MOUSE);
        yield return Wait.Pause(0.4f);
        Card().Equip();
        yield return Wait.Pause(0.4f);
        Check(DataShopItems.Equipped.Contains(strong), "the better mouse was not installed with the shop on");
        Check(GamePages.Open("shop"), "could not open the shop");
        yield return Wait.Pause(0.7f);
        MainWindows._instance._shop.Cast<ShopWindow_v2>().ShowCart();
        yield return Wait.Pause(0.4f);
        Order.Confirm();
        yield return Wait.Pause(0.4f);
        Check(DataShopItems.Owned.Contains(wanted), "the order was not bought with the shop on");
    }

    private static IEnumerable<Wait> Skip()
    {
        const DialogSubject subject = DialogSubject.player_complaints_about_office;
        QualityTests.AnswerEverything();
        var author = GlobalValues.DataTeam.GetAllStaffs().Snapshot().First();
        var budget = FinancesEventEngine.Instance.GetBudgetTypeByFinance(FinanceType.SHOP);
        Career.AddMoney(budget, 100_000_000);

        // With the shop on, Agree gives the promise. So the office upgrade is affordable.
        Set(Mod, "OfficeComplaints", "AskMe");
        Raise(subject, author);
        Set(Mod, "OfficeComplaints", "Agree");
        Check(!DayIsHeld() && Promised(subject), "Agree did not promise the office with the shop on, so this proves nothing");
        foreach (var promise in DataTalks.Promises.Snapshot()) DataTalks.RemovePromise(promise);

        Set(Mod, "OfficeComplaints", "AskMe");
        var talk = Raise(subject, author);
        var messages = talk.Messages.Count;
        Queue(subject, author, talk.AuthorType);
        Set(Mod, "OfficeComplaints", "Agree");
        DataShopItems.ClearCart();
        var lists = Lists();
        var money = Budget(budget);
        var from = GlobalValues.CurrentDate.Ticks;
        var month = new DateTime(from).Month;

        foreach (var wait in Turn(true)) yield return wait;
        foreach (var wait in Advance(skip: true)) yield return wait;
        var days = (GlobalValues.CurrentDate.Ticks - from) / TimeSpan.TicksPerDay;
        Check(days >= 2, $"the skip passed only {days} day, so it shows too little");
        Check(talk.IsEnd, "the complaint still waits");
        Same(messages, talk.Messages.Count, "messages in the complaint");
        Check(!Promised(subject), "an office was promised");
        Same(0, DataTalks.Pools.Snapshot().Count(p => DataChatDialogs.ReturnChatDialogById(p.IdDialog) is { } dialog && ShopOff.About(dialog.Subject)), "queued complaints");
        Same(lists, Lists(), "owned and installed items");
        Same(0, DataShopItems.InCart.Count, "items in the cart");
        // A new month brings income and costs of its own.
        if (new DateTime(GlobalValues.CurrentDate.Ticks).Month == month) Same(money, Budget(budget), "the shop budget");
    }

    private static IEnumerable<Wait> SameFrame()
    {
        var player = Player();
        Set(Mod, "OfficeComplaints", "AskMe");
        Set(Mod, "StaffRequests", "AskMe");

        // Nothing here yields between switching the shop off and the day check, so no frame passes.
        var talk = Raise(DialogSubject.player_complaints_about_office, player);
        var messages = talk.Messages.Count;
        Set(Mod, Setting, true);
        Check(!DayIsHeld(), "a complaint still stops the day on Ask me");
        Check(talk.IsEnd, "the complaint still waits");
        Same(messages, talk.Messages.Count, "messages after Ask me");

        foreach (var wait in Turn(false)) yield return wait;
        talk = Raise(DialogSubject.purchasing_new_peripherals, player);
        messages = talk.Messages.Count;
        Set(Mod, "StaffRequests", "Decline");
        Set(Mod, Setting, true);
        Check(!DayIsHeld(), "a request for gear still stops the day");
        Same(messages, talk.Messages.Count, "messages, as a request for gear must not be answered");

        foreach (var wait in Turn(false)) yield return wait;
        Queue(DialogSubject.purchasing_new_peripherals, player, talk.AuthorType);
        Set(Mod, Setting, true);
        Check(!DayIsHeld(), "a queued chat alone still stops the day");
        Same(0, DataTalks.Pools.Count, "queued chats");
    }

    private static IEnumerable<Wait> Ranking()
    {
        const string nobody = "quality-not-a-player";
        // The career may have loaded with the option still on from the test before; let a frame see it off.
        foreach (var wait in Turn(false)) yield return wait;
        DataPlayer.BeginTop20PowerCache();
        foreach (var off in new[] { true, false })
        {
            // Stays only as long as the game's list is not made again.
            DataPlayer._top20PowerIdsCache.Add(nobody);
            foreach (var wait in Turn(off)) yield return wait;
            Check(!DataPlayer._top20PowerIdsCache.Contains(nobody), $"the top 20 was not worked out again when the shop was switched {(off ? "off" : "on")}");
        }
    }

    private static IEnumerable<Wait> Loading()
    {
        Install(MOUSE);
        Install(KEYBOARD);
        DataShopItems.InvalidateBonusCache();
        var type = Enum.GetValues<AttributeType>().First(t => DataShopItems.GetTotalBonus(t) > 0f);
        foreach (var wait in Turn(true)) yield return wait;
        Same(0f, DataShopItems.GetTotalBonus(type), "the gear bonus with the shop off");
        SaveNow();

        _atMigration = -1f;
        _watched = type;
        try
        {
            foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        }
        finally { _watched = null; }
        yield return Wait.Pause(0.4f);
        Check(Shop.IsOff, "the setting did not last over loading");
        Check(_atMigration > 0f, $"the gear bonus while wages are brought up to date should be there but is {_atMigration}");
        Same(0f, DataShopItems.GetTotalBonus(type), "the gear bonus once the career is there");
    }

    private static IEnumerable<Wait> Pictures()
    {
        Check(InCareer, "run fresh before shopoffpic");
        using var settings = new Tests.Settings();
        var language = Translations.Language;
        try
        {
            // The question about Quality Plus can come a moment after the career opens, and covers the pages.
            yield return Wait.Pause(3f);
            if (ModMenu.IsOpen && Overlay.Root.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == "Close") is { } notHere)
            {
                notHere.onClick.Invoke(); // "Not here".
                yield return Wait.Pause(0.4f);
            }
            foreach (var wait in TestCommands.Run("language en")) yield return wait;
            foreach (var wait in Turn(true)) yield return wait;
            foreach (var name in new[] { "shop", "basecamp" })
            {
                Check(GamePages.Open(name), $"could not open {name}");
                yield return Wait.Pause(1f);
                foreach (var wait in TestCommands.Run("shot shopoff-" + name)) yield return wait;
            }
            ModMenu.Open(ModMenu.Page(Mod, "Quality").SubPage("Shop"));
            yield return Wait.Pause(0.7f);
            foreach (var wait in TestCommands.Run("shot shopoff-settings")) yield return wait;
        }
        finally
        {
            ModMenu.Close();
            Translations.Language = language;
        }
    }
}
