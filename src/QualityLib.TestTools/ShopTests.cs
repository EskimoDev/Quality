using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Localization.Settings;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;
using static TypeShopItem;

namespace QualityLib.TestTools;

internal static class ShopTests
{
    private const string Mod = "eskimodev.quality";
    private static ShopWindow_v2 Page => MainWindows._instance._shop.Cast<ShopWindow_v2>();
    private static PopupOrder Order => PopupCreator.Instance._orderPopup;
    private static int Money => DataFinances.Get(BudgetType.OPERATIONAL);

    internal static void Register()
    {
        TestCommands.Register("shoppic", "After fresh, buy a basecamp and take seven shop pictures.", _ => Pictures());
        Tests.Register("shop: category pages and history", Mod, Pages, fresh: true);
        Tests.Register("shop: the first camp from its card", Mod, FirstCamp, fresh: true);
        Tests.Register("shop: rewards in storage and in the cart", Mod, Rewards, fresh: true);
        Tests.Register("shop: something better after the cart was filled", Mod, BetterLater, fresh: true);
        Tests.Register("shop: Clear takes the ticks off", Mod, ClearedTicks, fresh: true);
        Tests.Register("shop: a tick from before Clear", Mod, OldTick, fresh: true);
        Tests.Register("shop: Clear between two offers", Mod, TwoOffers, fresh: true);
        Tests.Register("shop: new camp without a trade-in, one unticked item and Not now", Mod, Decline, fresh: true);
        Tests.Register("shop: Show items, owned gear and nothing better", Mod, Accept, fresh: true);
        Tests.Register("shop: save and load a full cart", Mod, Reload, fresh: true);
        Tests.Register("shop: hand picks and the original cart", Mod, HandPicks, fresh: true);
        Tests.Register("shop: best unlocked, trade-in and a short budget", Mod, Budget, fresh: true);
        Tests.Register("shop: free, unlocked and one tick per category", Mod, Free, fresh: true);
    }

    private static IEnumerable<Wait> Open(bool best)
    {
        Set(Mod, "Cheats:Enabled", false);
        Set(Mod, "BestUnlocked", best);
        Set(Mod, "BestShopPage", false);
        Set(Mod, "AutoInstall", false);
        Set(Mod, "AskAfterBasecamp", false);
        // The test career has a PC and a table in storage, and Best unlocked rightly skips those.
        foreach (var item in DataShopItems.Owned.Snapshot().Where(i => !DataShopItems.Equipped.Contains(i))) DataShopItems.RemoveFromOwned(item);
        Career.AddMoney(BudgetType.OPERATIONAL, 100_000_000 - Money);
        Check(GamePages.Open("shop"), "could not open the shop");
        yield return Wait.Until(() => GamePages.Current == "shop" && Page._itemViews.Count > 0, "shop cards");
        yield return Wait.Pause(0.5f);
    }

    private static List<DataShopItem> Stock(TypeShopItem type) => DataShopItems.All.Snapshot()
        .Where(i => i.Type == type && i.Price > 0 && !DataShopItems.Owned.Contains(i)).OrderBy(i => i.RatingItem).ToList();

    private static void Press(Component root, string name) => NativeTests.Press(root.GetComponentsInChildren<Button>()
        .Single(b => b.name == name).GetComponent<RectTransform>());

    private static void Add(DataShopItem item)
    {
        var card = Page._itemViews[0];
        card.Init(item);
        Check(card._addToCartBtn.activeInHierarchy, $"the game won't sell {item.Model}");
        NativeTests.Press(card._addToCartBtn.GetComponent<RectTransform>());
        Check(DataShopItems.InCart.Contains(item), $"the card didn't add {item.Model}");
    }

    private static List<ShopShortItemPrefab> Rows() => Order._items.Snapshot()
        .Where(r => r.gameObject.activeInHierarchy && r != Order._tradeInRow).ToList();

    // What is drawn, as a text style can add a tag that isn't in the text itself.
    private static void NoTags(Component root)
    {
        foreach (var label in root.GetComponentsInChildren<TMP_Text>())
        {
            label.ForceMeshUpdate(true, false);
            var info = label.textInfo;
            var drawn = string.Concat(Enumerable.Range(0, info.characterCount).Select(i => info.characterInfo[i].character));
            Check(!drawn.Contains("<font") && !label.text.Contains("<font"), $"{label.name} shows a tag: {drawn}");
        }
    }

    private static TMP_Text Label(string name) => Order.GetComponentsInChildren<TMP_Text>().Single(t => t.name == name);

    private static void Tidy()
    {
        NoTags(Order);
        var rows = Rows();
        foreach (var row in rows)
        {
            var line = row.GetComponentsInChildren<TMP_Text>().SingleOrDefault(t => t.name == "Replaces");
            if (line == null) continue;
            line.ForceMeshUpdate(true, false);
            Same(1, line.textInfo.lineCount, $"lines below {row._item.Model}");
            var height = row.GetComponent<RectTransform>().rect.height;
            Check(height is > 60f and < 90f, $"the row of {row._item.Model} is {height} high");
        }
        var items = Label("Items");
        items.ForceMeshUpdate(true, false);
        Same(1, items.textInfo.lineCount, "lines for the number of items");
        HomeGridTests.Near(At(rows[0]._autoApply).x, At(AllTick()).x, "Auto-install all beside the ticks of the rows");
        HomeGridTests.Near(At(items).y, At(AllTick()).y, "the number of items beside Auto-install all");

        static Vector3 At(Component part)
        {
            var rect = part.GetComponent<RectTransform>();
            return Order.transform.InverseTransformPoint(rect.TransformPoint(rect.rect.center));
        }
    }

    private static RectTransform? Offer => Active<RectTransform>().SingleOrDefault(r => r.name == "Basecamp offer");

    private static DataShopItem Install(TypeShopItem type, float level)
    {
        var item = Stock(type).Single(i => Mathf.Approximately(i.RatingItem, level));
        DataShopItems.AddToOwned(item);
        BasecampEngine.Instance.Apply(item);
        return item;
    }

    private static void Purchase(bool free = false)
    {
        var before = Money;
        var cart = DataShopItems.InCart.Snapshot();
        Check(cart.Count > 0, "nothing to purchase");
        var old = DataShopItems.Equipped.Snapshot().Where(i => i.Type != BOOTCAMP).ToList();
        var rows = Rows();
        Same(cart.Count, rows.Count, "order rows");
        var ticks = rows.Where(r => r._autoApply.isOn).Select(r => r._item).ToList();
        Check(cart.All(i => !DataShopItems.Owned.Contains(i)), "charging again for an owned item");
        var bill = free ? 0 : cart.Sum(i => i.Price) - DataShopItems.GetTradeInCredit();
        Same(bill, DataShopItems.GetCartTotal(), "unrounded ORDER total");
        Same("$" + StringUtils.ToAbbreviatedString(bill), Order._totalPrice.text, "displayed ORDER total");
        Check(DataShopItems.CanAffordCart(), "order still too expensive");
        Press(Order, "Purchase");
        Same(bill, before - Money, "dollars paid");
        Same(0, DataShopItems.InCart.Count, "items left in the cart");
        Check(cart.All(i => DataShopItems.Owned.Contains(i)), "missing purchase");
        foreach (var item in cart.Where(i => i.Type != BOOTCAMP))
            Same(ticks.Any(t => t.Id == item.Id), DataShopItems.Equipped.Contains(item), $"installation of {item.Model}");
        foreach (var item in old)
        {
            Check(DataShopItems.Owned.Contains(item), $"lost {item.Model}");
            Same(!ticks.Any(t => t.Type == item.Type), DataShopItems.Equipped.Contains(item), $"old {item.Type} still in use");
        }
        Check(!Order.gameObject.activeSelf, "Purchase left ORDER open");
    }

    private static IEnumerable<Wait> Pages()
    {
        foreach (var wait in Open(false)) yield return wait;
        Install(BOOTCAMP, 4f);
        Page.Sort(DRINK.ToString());
        Same(0, Page._pagination.CurrentPage, "ordinary category with all four settings off");
        var next = Stock(BOOTCAMP).First(i => Mathf.Approximately(i.RatingItem, 4.5f));
        DataShopItems.AddToCart(next);
        Page.ShowCart();
        yield return Wait.Pause(0.4f);
        Purchase();
        yield return Wait.Pause(0.5f);
        Check(Offer == null && !Order.gameObject.activeSelf, "offer with all shortcuts off");

        Check(GamePages.Open("home"), "could not open Home");
        yield return PageReady("home", 0.5f, "shop");
        Check(GamePages.Open("shop"), "could not reopen shop");
        yield return PageReady("shop", 0.5f);
        Set(Mod, "BestShopPage", true);
        Page.Sort(DRINK.ToString());
        yield return Wait.Pause(0.3f);
        Same(4, Page._pagination.CurrentPage, "page at a 4.5 star camp");
        Check(Page._itemViews.Snapshot().Any(v => v.gameObject.activeInHierarchy && v._addToCartBtn.activeInHierarchy
            && Mathf.Approximately(v._item.RatingItem, 4.7f)), "last open drink missing from page five");
        Page._pagination.SetPage(1);
        yield return Wait.Pause(0.3f);
        Same(1, Page._pagination.CurrentPage, "manual page selection");
        Page.Sort(ALL.ToString());
        Same(0, Page._pagination.CurrentPage, "All");
        foreach (var drink in Stock(DRINK)) DataShopItems.AddToFavorite(drink);
        Page.Sort(FAVORITE.ToString());
        Same(0, Page._pagination.CurrentPage, "Favorites");
        Page.Sort(MOUSE.ToString());
        MainWindows._instance.GoBack();
        yield return PageReady("home", 0.5f, "shop");
        Same("home", GamePages.Current, "Back from a category");
        MainWindows._instance.GoForward();
        yield return PageReady("shop", 0.5f);
        Same("shop", GamePages.Current, "Forward to the shop");
        Same(ALL, Page._currentSortType, "category after Forward");
    }

    private static IEnumerable<Wait> Decline()
    {
        foreach (var wait in Open(true)) yield return wait;
        Set(Mod, "AskAfterBasecamp", true);
        var starter = DataShopItems.Equipped.Snapshot().Single(i => i.Type == BOOTCAMP);
        var camp = Stock(BOOTCAMP).First();
        DataShopItems.AddToCart(camp);
        var before = Money;
        Press(Page, "Best unlocked");
        yield return Wait.Pause(0.4f);
        Same(0, DataShopItems.GetTradeInCredit(), "starter credit");
        Check(DataShopItems.InCart.Contains(camp) && Offer == null, "lost camp or early offer");
        var gear = DataShopItems.InCart.Snapshot().Where(i => i.Type != BOOTCAMP).ToList();
        Same(9, gear.Count, "starter gear");
        Check(Rows().Where(r => r._item.Type != BOOTCAMP).All(r => r.GetComponentsInChildren<TMP_Text>().Any(t => t.name == "Replaces")), "a ticked item doesn't say what it replaces");
        Tidy();
        NoTags(Page.GetComponentsInChildren<Button>().Single(b => b.name == "Best unlocked"));
        var row = Rows().First(r => r._item.Type != BOOTCAMP);
        var skipped = row._item;
        NativeTests.Press(row._autoApply.GetComponent<RectTransform>());
        yield return Wait.Pause(0.3f);
        Same(before, Money, "money before Purchase");
        Purchase();
        Check(DataShopItems.Equipped.Contains(starter) && !DataShopItems.Equipped.Contains(camp), "unticked camp replaced the starter");
        Check(!DataShopItems.Equipped.Contains(skipped) && gear.Where(i => i.Id != skipped.Id).All(i => DataShopItems.Equipped.Contains(i)),
            "one unticked item changed other installs");
        var paid = Money;
        yield return Wait.Pause(0.6f);
        Check(Offer != null && !Order.gameObject.activeSelf, "offer missing after Purchase");
        NoTags(Offer!);
        NativeTests.Press(Offer!.GetComponentInChildren<Toggle>().GetComponent<RectTransform>());
        Press(Offer!, "Not now");
        yield return Wait.Pause(0.6f);
        Same(paid, Money, "another charge after declining");
        Check(Offer == null && !Order.gameObject.activeSelf && DataShopItems.InCart.Count == 0, "declining opened an order or another offer");

        DataShopItems.AddToCart(Stock(BOOTCAMP).First(i => i.RatingItem > camp.RatingItem));
        Page.ShowCart();
        yield return Wait.Pause(0.4f);
        Purchase();
        yield return Wait.Pause(0.6f);
        Check(Offer == null, "another offer after unticking Ask after every new basecamp");
    }

    private static IEnumerable<Wait> FirstCamp()
    {
        foreach (var wait in Open(true)) yield return wait;
        var starter = DataShopItems.Equipped.Snapshot().Single(i => i.Type == BOOTCAMP);
        var camp = Stock(BOOTCAMP).First();
        Add(camp);
        foreach (var wait in Cart()) yield return wait;
        Check(!Rows().Single()._autoApply.isOn, "a camp was ticked with Auto-install from the start off");
        Press(Order, "Clear");
        foreach (var wait in CloseCart()) yield return wait;

        Set(Mod, "AutoInstall", true);
        Add(camp);
        foreach (var wait in Cart()) yield return wait;
        Same(0, DataShopItems.GetTradeInCredit(), "starter credit");
        Purchase();
        Check(DataShopItems.Equipped.Contains(camp) && !DataShopItems.Equipped.Contains(starter), "the first camp wasn't installed");
        yield return Wait.Pause(0.4f);
        DataShopItems.AddToCart(Stock(BOOTCAMP).First(i => i.RatingItem > camp.RatingItem));
        Check(DataShopItems.GetTradeInCredit() > 0, "no trade-in for the first camp");
        DataShopItems.ClearCart();
    }

    private static IEnumerable<Wait> Rewards()
    {
        foreach (var wait in Open(true)) yield return wait;
        Install(BOOTCAMP, 1f);
        var drink = Stock(DRINK).Single(i => Mathf.Approximately(i.RatingItem, 4.5f));
        Claim(drink);
        Press(Page, "Best unlocked");
        yield return Wait.Pause(0.4f);
        var cart = DataShopItems.InCart.Snapshot();
        Check(cart.Count == 8 && cart.All(i => i.Type != DRINK), "a worse drink than the one in storage");
        foreach (var wait in CloseCart()) yield return wait;

        var mouse = cart.Single(i => i.Type == MOUSE);
        Claim(mouse);
        Set(Mod, "BestUnlocked", false);
        foreach (var wait in Cart()) yield return wait;
        Check(DataShopItems.InCart.Contains(mouse), "the cart changed with all four settings off");
        var bill = DataShopItems.GetCartTotal();
        // Switched on in the options menu, which opens over ORDER. Two frames are less than the time between two looks at the settings.
        Set(Mod, "BestUnlocked", true);
        yield return Wait.Pause(0f);
        yield return Wait.Pause(0f);
        Check(Rows().Count == 7 && !DataShopItems.InCart.Contains(mouse), "ORDER still charges for the reward");
        Same(bill - mouse.Price, DataShopItems.GetCartTotal(), "bill without the reward");
        Same("$" + StringUtils.ToAbbreviatedString(bill - mouse.Price), Order._totalPrice.text, "displayed total without the reward");
        Check(Order.transform.Find("Container/Shop shortcuts") != null, "no extra controls after switching on");
        foreach (var wait in CloseCart()) yield return wait;

        var keyboard = cart.Single(i => i.Type == KEYBOARD);
        Claim(keyboard);
        yield return Wait.Pause(0.4f);
        Press(Page, "Best unlocked");
        yield return Wait.Pause(0.4f);
        Check(Rows().Count == 6 && !DataShopItems.InCart.Contains(keyboard), "Best unlocked still charges for the reward");
        Purchase();
        Check(new[] { drink, mouse, keyboard }.All(i => DataShopItems.Owned.Contains(i) && !DataShopItems.Equipped.Contains(i)), "a reward left storage");
    }

    private static void Claim(DataShopItem item)
    {
        new ItemReward(item.Id, item.Type).Claim();
        Check(DataShopItems.Owned.Contains(item), $"the reward didn't give {item.Model}");
    }

    private static DataShopItem At(TypeShopItem type, float level) => Stock(type).Single(i => Mathf.Approximately(i.RatingItem, level));

    private static IEnumerable<Wait> BetterLater()
    {
        foreach (var wait in Open(true)) yield return wait;
        Install(BOOTCAMP, 1f);
        Press(Page, "Best unlocked");
        yield return Wait.Pause(0.4f);
        var picks = DataShopItems.InCart.Snapshot();
        Same(9, picks.Count, "picks at one star");
        foreach (var wait in CloseCart()) yield return wait;

        // One better reward stays in storage, then the button is pressed again.
        var drink = At(DRINK, 4.5f);
        Claim(drink);
        yield return Wait.Pause(0.4f);
        Press(Page, "Best unlocked");
        yield return Wait.Pause(0.4f);
        Check(Rows().Count == 8 && Rows().All(r => r._item.Type != DRINK), "the weaker drink stayed after a better reward");
        foreach (var wait in CloseCart()) yield return wait;

        // One is installed, then the cart is only opened again.
        var mouse = At(MOUSE, 4.5f);
        Claim(mouse);
        BasecampEngine.Instance.Apply(mouse);
        foreach (var wait in Cart()) yield return wait;
        Check(Rows().Count == 7 && Rows().All(r => r._item.Type != MOUSE), "the weaker mouse stayed after a better one was installed");
        foreach (var wait in CloseCart()) yield return wait;

        // The player's own rows stay, even a weaker one, and a better one replaces the pick.
        var spare = Stock(MOUSE).First();
        Add(spare);
        Install(BOOTCAMP, 2f);
        var keyboard = At(KEYBOARD, 2.2f);
        Add(keyboard);
        foreach (var wait in Cart()) yield return wait;
        Same(keyboard.Id, Rows().Single(r => r._item.Type == KEYBOARD)._item.Id, "keyboard after a better one was added by hand");
        Check(Rows().Where(r => r._item.Type is KEYBOARD or MOUSE).All(r => !r._autoApply.isOn), "a tick on an item added by hand");
        Same(8, Rows().Count, "rows with two added by hand");
        Purchase();
        Check(DataShopItems.Equipped.Contains(mouse) && DataShopItems.Owned.Contains(drink), "a better reward is gone");
        Check(picks.Where(i => i.Type is DRINK or MOUSE or KEYBOARD).All(i => !DataShopItems.Owned.Contains(i)), "paid for a beaten pick");
        yield return Wait.Pause(0.4f);

        // A tick from Auto-install from the start goes too, but the row and the player's next tick stay.
        Set(Mod, "BestUnlocked", false);
        Set(Mod, "AutoInstall", true);
        var second = At(DRINK, 2.2f);
        Add(second);
        Check(second.AutoApply, "Auto-install from the start didn't tick the drink");
        BasecampEngine.Instance.Apply(drink);
        foreach (var wait in Cart()) yield return wait;
        Check(!Rows().Single()._autoApply.isOn, "an automatic tick would replace the better drink");
        NativeTests.Press(Rows().Single()._autoApply.GetComponent<RectTransform>());
        yield return Wait.Pause(0.3f);
        Check(Rows().Single()._autoApply.isOn, "the player's own tick was taken off");
        Press(Order, "Clear");
        foreach (var wait in CloseCart()) yield return wait;

        // Unticked and ticked again before the better one is installed, on the row and then with Auto-install all.
        Set(Mod, "BestUnlocked", true);
        var types = picks.Select(i => i.Type).Where(t => t is not (DRINK or MOUSE or KEYBOARD)).Take(2).ToList();
        foreach (var type in types)
        {
            var weak = Stock(type).Last(i => i.RatingItem < 2.25f);
            var strong = Stock(type).Last();
            Claim(strong);
            Add(weak);
            Check(weak.AutoApply, $"Auto-install from the start didn't tick {weak.Model}");
            foreach (var wait in Cart()) yield return wait;
            for (var click = 0; click < 2; click++)
            {
                NativeTests.Press(type == types[0] ? Rows().Single()._autoApply.GetComponent<RectTransform>() : AllTick());
                yield return Wait.Pause(0.3f);
                Same(click == 1, weak.AutoApply, $"the tick of {weak.Model} after a click");
            }
            foreach (var wait in CloseCart()) yield return wait;
            BasecampEngine.Instance.Apply(strong);
            foreach (var wait in Cart()) yield return wait;
            Check(Rows().Single()._autoApply.isOn, $"the player's own tick on {weak.Model} was taken off");
            Purchase();
            Check(DataShopItems.Equipped.Contains(weak), $"{weak.Model} stayed in storage");
            yield return Wait.Pause(0.4f);
        }
    }

    private static IEnumerable<Wait> OldTick()
    {
        foreach (var wait in Open(true)) yield return wait;
        Install(BOOTCAMP, 1f);
        Press(Page, "Best unlocked");
        yield return Wait.Pause(0.4f);
        var weaker = DataShopItems.InCart.Snapshot().Single(i => i.Type == MOUSE);
        Set(Mod, "BestUnlocked", false);
        yield return Wait.Pause(0.4f);
        Press(Order, "Clear");
        foreach (var wait in CloseCart()) yield return wait;

        Install(BOOTCAMP, 1.5f);
        Set(Mod, "BestUnlocked", true);
        yield return Wait.Pause(0.6f);
        Press(Page, "Best unlocked");
        yield return Wait.Pause(0.4f);
        var better = DataShopItems.InCart.Snapshot().Single(i => i.Type == MOUSE);
        Check(better.RatingItem > weaker.RatingItem, "no better mouse after the second camp");
        foreach (var wait in CloseCart()) yield return wait;

        // Added while everything is off, so the tick from before Clear is still on it.
        Set(Mod, "BestUnlocked", false);
        Add(weaker);
        Check(weaker.AutoApply && better.AutoApply, "the ticks changed with all four settings off");
        Set(Mod, "BestUnlocked", true);
        foreach (var wait in Cart()) yield return wait;
        Same(better.Id, Rows().Single(r => r._item.Type == MOUSE && r._autoApply.isOn)._item.Id, "the only ticked mouse");
        Purchase();
        Check(DataShopItems.Equipped.Contains(better) && DataShopItems.Owned.Contains(weaker), "the weaker mouse was installed or the player's row is gone");
    }

    private static IEnumerable<Wait> TwoOffers()
    {
        foreach (var wait in Open(false)) yield return wait;
        Set(Mod, "AskAfterBasecamp", true);
        Install(BOOTCAMP, 1f);
        foreach (var wait in Buy(2f)) yield return wait;
        var weaker = DataShopItems.InCart.Snapshot().Single(i => i.Type == MOUSE);
        Press(Order, "Clear");
        foreach (var wait in CloseCart()) yield return wait;

        foreach (var wait in Buy(3f)) yield return wait;
        var better = DataShopItems.InCart.Snapshot().Single(i => i.Type == MOUSE);
        Check(better.RatingItem > weaker.RatingItem, "no better mouse after the second offer");
        foreach (var wait in CloseCart()) yield return wait;
        Add(weaker);
        foreach (var wait in Cart()) yield return wait;
        Same(better.Id, Rows().Single(r => r._item.Type == MOUSE && r._autoApply.isOn)._item.Id, "the only ticked mouse");
        Purchase();
        Check(DataShopItems.Equipped.Contains(better) && DataShopItems.Owned.Contains(weaker), "the weaker mouse was installed or the player's row is gone");

        static IEnumerable<Wait> Buy(float level)
        {
            DataShopItems.AddToCart(At(BOOTCAMP, level));
            foreach (var wait in Cart()) yield return wait;
            Purchase();
            yield return Wait.Until(() => Offer != null, $"the offer at {level} stars", 5f);
            yield return Wait.Pause(0.6f); // The window has to be drawn before it takes a click.
            Press(Offer!, "Show items");
            yield return Wait.Pause(0.4f);
        }
    }

    private static IEnumerable<Wait> ClearedTicks()
    {
        foreach (var wait in Open(true)) yield return wait;
        Install(BOOTCAMP, 1f);
        Press(Page, "Best unlocked");
        yield return Wait.Pause(0.4f);
        var weaker = DataShopItems.InCart.Snapshot().Single(i => i.Type == MOUSE);
        Press(Order, "Clear");
        foreach (var wait in CloseCart()) yield return wait;

        Install(BOOTCAMP, 2f);
        yield return Wait.Pause(0.4f);
        Press(Page, "Best unlocked");
        yield return Wait.Pause(0.4f);
        var better = DataShopItems.InCart.Snapshot().Single(i => i.Type == MOUSE);
        Check(better.RatingItem > weaker.RatingItem, "no better mouse after the second camp");
        foreach (var wait in CloseCart()) yield return wait;
        Add(weaker);
        foreach (var wait in Cart()) yield return wait;
        Same(1, Rows().Count(r => r._item.Type == MOUSE && r._autoApply.isOn), "ticked mice");
        Purchase();
        Check(DataShopItems.Equipped.Contains(better), "the weaker mouse was installed");
        yield return Wait.Pause(0.4f);

        // Without the button, the game's Clear keeps the tick as it always did.
        Set(Mod, "BestUnlocked", false);
        var last = Stock(MOUSE).Last();
        DataShopItems.AddToCart(last);
        foreach (var wait in Cart()) yield return wait;
        NativeTests.Press(Rows().Single()._autoApply.GetComponent<RectTransform>());
        yield return Wait.Pause(0.3f);
        Press(Order, "Clear");
        DataShopItems.AddToCart(last);
        yield return Wait.Pause(0.3f);
        Check(Rows().Single()._autoApply.isOn, "Clear works differently with all four settings off");
        Order.gameObject.SetActive(false);

        // That tick is an old one as soon as a setting is on again.
        DataShopItems.ClearCart();
        Set(Mod, "BestUnlocked", true);
        DataShopItems.AddToCart(last);
        foreach (var wait in Cart()) yield return wait;
        Check(!Rows().Single()._autoApply.isOn, "a tick from before Clear came back");
        Order.gameObject.SetActive(false);
        DataShopItems.ClearCart();
    }

    private static IEnumerable<Wait> Cart()
    {
        Page.ShowCart();
        yield return Wait.Pause(0.4f);
    }

    private static IEnumerable<Wait> CloseCart()
    {
        Order.gameObject.SetActive(false);
        yield return Wait.Pause(0.4f);
    }

    private static IEnumerable<Wait> Accept()
    {
        foreach (var wait in Open(false)) yield return wait;
        Set(Mod, "AskAfterBasecamp", true);
        Install(BOOTCAMP, 3.5f);
        Install(DRINK, 3.7f);
        var owned = Stock(MOUSE).Single(i => Mathf.Approximately(i.RatingItem, 4.2f));
        DataShopItems.AddToOwned(owned);
        var camp = Stock(BOOTCAMP).Single(i => Mathf.Approximately(i.RatingItem, 4f));
        DataShopItems.AddToCart(camp);
        Page.ShowCart();
        yield return Wait.Pause(0.4f);
        Purchase();
        var before = Money;
        yield return Wait.Pause(0.6f);
        Check(Offer != null && DataShopItems.InCart.Count == 0, "missing offer or premature fill");
        Press(Offer!, "Show items");
        yield return Wait.Pause(0.4f);
        Same(before, Money, "Show items spent money");
        var gear = DataShopItems.InCart.Snapshot();
        Same(8, gear.Select(i => i.Type).Distinct().Count(), "categories in the second order");
        Check(Offer == null && Order.gameObject.activeSelf && gear.Count == 8 &&
            gear.All(i => i.Type != MOUSE && Mathf.Approximately(i.RatingItem, 4.2f)), "wrong gear or owned mouse charged again");
        foreach (var wait in CloseCart()) yield return wait;
        var reward = gear[0];
        gear.Remove(reward);
        Claim(reward);
        foreach (var wait in Cart()) yield return wait;
        Check(Rows().Count == 7 && !DataShopItems.InCart.Contains(reward), "an order from Show items still charges for the reward");
        Purchase();
        Check(gear.All(i => DataShopItems.Equipped.Contains(i)), "missing upgrades from Show items");
        Check(DataShopItems.Owned.Contains(owned) && !DataShopItems.Equipped.Contains(owned), "stored mouse changed");
        BasecampEngine.Instance.Apply(owned);
        BasecampEngine.Instance.Apply(reward);
        Set(Mod, "BestUnlocked", true);
        yield return Wait.Pause(0.6f);
        Check(Offer == null && !Page.GetComponentsInChildren<Button>().Single(b => b.name == "Best unlocked").IsInteractable(),
            "another offer or active button with all nine best items installed");
    }

    private static IEnumerable<Wait> Reload()
    {
        foreach (var wait in Open(true)) yield return wait;
        Install(BOOTCAMP, 3.5f);
        DataShopItems.AddToCart(Stock(BOOTCAMP).Single(i => Mathf.Approximately(i.RatingItem, 4f)));
        Press(Page, "Best unlocked");
        yield return Wait.Pause(0.4f);
        var ids = DataShopItems.InCart.Snapshot().Select(i => i.Id).ToArray();
        Same(10, ids.Length, "full cart");
        var bill = DataShopItems.GetCartTotal();
        var before = Money;
        var slot = SlotController.CurrentSlot;
        SaveNow();
        Order.gameObject.SetActive(false); // The cart and its ticks stay, so only loading can lose them.
        foreach (var wait in Load(slot)) yield return wait;
        Same(before, Money, "loading an unpaid cart");
        Check(ids.SequenceEqual(DataShopItems.InCart.Snapshot().Select(i => i.Id)), "cart contents or order changed on load");
        Same(bill, DataShopItems.GetCartTotal(), "bill after loading");
        Check(GamePages.Open("shop"), "could not reopen shop after load");
        yield return PageReady("shop", 0.5f);
        Page.ShowCart();
        yield return Wait.Pause(0.5f);
        var gear = Rows().Where(r => r._item.Type != BOOTCAMP).ToList();
        Same(9, gear.Count, "gear rows after loading");
        Check(gear.All(r => !r._autoApply.isOn && !r.GetComponentsInChildren<TMP_Text>().Any(t => t.name == "Replaces")),
            "loading should leave gear unticked without replacement notes");
        var items = gear.Select(r => r._item).ToList();
        Check(items.All(i => !i.AutoApply), "loading kept a tick that no row shows");
        // Two rows get the player's own choice before the first press: one is ticked, one is ticked and unticked again.
        var (kept, left) = (items[0], items[1]);
        foreach (var item in new[] { kept, left, left })
        {
            NativeTests.Press(Rows().Single(r => r._item.Id == item.Id)._autoApply.GetComponent<RectTransform>());
            yield return Wait.Pause(0.3f);
        }
        Check(kept.AutoApply && !left.AutoApply, "the clicks on two rows");
        foreach (var wait in CloseCart()) yield return wait;
        Press(Page, "Best unlocked");
        yield return Wait.Pause(0.4f);
        Check(Rows().Count == 10 && Rows().All(r => r._autoApply.isOn != (r._item.Id == left.Id)), "Best unlocked left its items unticked after loading, or ticked the player's");
        // What Purchase goes by, as a row and Auto-install all could show something else.
        Same(8, items.Count(i => i.AutoApply), "items Purchase would install after the first press");
        foreach (var wait in CloseCart()) yield return wait;
        Claim(Stock(kept.Type).Last());
        foreach (var wait in Cart()) yield return wait;
        Check(Rows().Count == 10 && DataShopItems.InCart.Contains(kept) && kept.AutoApply, "a better reward took the player's own row");
        // One is unticked, so the first click ticks them all.
        foreach (var ticked in new[] { 9, 0 })
        {
            NativeTests.Press(AllTick());
            yield return Wait.Pause(0.3f);
            Same(ticked, items.Count(i => i.AutoApply), "ticked items after a click on Auto-install all");
        }
        foreach (var wait in CloseCart()) yield return wait;
        Press(Page, "Best unlocked");
        yield return Wait.Pause(0.4f);
        Check(Rows().Where(r => r._item.Type != BOOTCAMP).All(r => !r._autoApply.isOn), "Best unlocked changed the player's ticks");
        Same(0, items.Count(i => i.AutoApply), "items Purchase would install after the second press");
        NativeTests.Press(AllTick());
        yield return Wait.Pause(0.3f);
        Purchase();
        Check(items.All(i => DataShopItems.Equipped.Contains(i)), "Auto-install all after load");
    }

    private static RectTransform AllTick() => Order.transform.Find("Container/Shop shortcuts/Auto-install all")
        .GetComponentInChildren<Toggle>().GetComponent<RectTransform>();

    private static IEnumerable<Wait> Pictures()
    {
        Check(InCareer, "run fresh before shoppic");
        using var settings = new Tests.Settings();
        var locale = LocalizationSettings.SelectedLocale;
        var language = Translations.Language;
        try
        {
            foreach (var wait in TestCommands.Run("language en")) yield return wait;
            foreach (var wait in Open(true)) yield return wait;
            Set(Mod, "BestShopPage", true);
            Set(Mod, "AutoInstall", true);
            Set(Mod, "AskAfterBasecamp", true);
            Install(BOOTCAMP, 4f);
            Category(DRINK);
            foreach (var wait in Shot("category")) yield return wait;
            Press(Page, "Best unlocked");
            foreach (var wait in Shot("order")) yield return wait;
            Clear();

            yield return Wait.Pause(0.4f);
            foreach (var wait in AddCamp()) yield return wait;
            Press(Page, "Best unlocked");
            yield return Wait.Until(() => Order._tradeInRow.gameObject.activeInHierarchy && DataShopItems.InCart.Count == 10, "a camp, its trade-in and nine items", 5f);
            foreach (var wait in Shot("camp")) yield return wait;
            Clear();

            Install(MOUSE, 4.2f);
            DataShopItems.AddToOwned(Stock(DRINK).Single(i => Mathf.Approximately(i.RatingItem, 4.2f)));
            Career.AddMoney(BudgetType.OPERATIONAL, -Money);
            yield return Wait.Pause(0.4f);
            Press(Page, "Best unlocked");
            yield return Wait.Pause(0.3f);
            Career.AddMoney(BudgetType.OPERATIONAL, DataShopItems.GetCartTotal() / 2);
            yield return Wait.Until(() => Order._noMoney.activeInHierarchy && DataShopItems.InCart.Count == 7, "short order with two skips", 5f);
            foreach (var wait in Shot("short")) yield return wait;
            Clear();

            Career.AddMoney(BudgetType.OPERATIONAL, 10_000_000 - Money);
            yield return Wait.Pause(0.4f);
            foreach (var wait in AddCamp()) yield return wait;
            Page.ShowCart();
            yield return Wait.Pause(0.5f);
            Press(Order, "Purchase");
            yield return Wait.Until(() => Offer != null, "basecamp offer", 5f);
            foreach (var wait in Shot("offer")) yield return wait;
            Press(Offer!, "Not now");
            yield return Wait.Pause(0.4f);
            ModMenu.Open(ModMenu.Page(Mod, "Quality").SubPage("Shop"));
            foreach (var wait in Shot("settings")) yield return wait;
            ModMenu.Close();

            foreach (var wait in TestCommands.Run("language de")) yield return wait;
            Press(Page, "Best unlocked");
            foreach (var wait in Shot("order-de")) yield return wait;
        }
        finally
        {
            ModMenu.Close();
            Order.gameObject.SetActive(false);
            if (LocalizationSettings.SelectedLocale != locale) LocalizationSettings.SelectedLocale = locale;
            Translations.Language = language;
        }

        static void Clear()
        {
            Press(Order, "Clear");
            Order.gameObject.SetActive(false);
        }

        static IEnumerable<Wait> AddCamp()
        {
            Category(BOOTCAMP);
            yield return Wait.Pause(0.5f);
            var card = Page._itemViews.Snapshot().Single(v => v.gameObject.activeInHierarchy && Mathf.Approximately(v._item.RatingItem, 4.5f));
            NativeTests.Press(card._addToCartBtn.GetComponent<RectTransform>());
        }

        static void Category(TypeShopItem type)
        {
            var tab = Page._allButton.transform.parent.GetComponentsInChildren<Button>().FirstOrDefault(b =>
                (b.onClick?.m_PersistentCalls?.m_Calls).Snapshot().Any(c => c.m_MethodName == nameof(ShopWindow_v2.Sort)
                    && c.m_Arguments.m_StringArgument == type.ToString()));
            if (tab != null) NativeTests.Press(tab.GetComponent<RectTransform>());
            else Page.Sort(type.ToString());
        }

        static IEnumerable<Wait> Shot(string name)
        {
            yield return Wait.Pause(0.7f);
            foreach (var wait in TestCommands.Run("shot shop-" + name)) yield return wait;
        }
    }

    private static IEnumerable<Wait> HandPicks()
    {
        foreach (var wait in Open(false)) yield return wait;
        Check(!Page.GetComponentsInChildren<Button>().Any(b => b.name == "Best unlocked"), "button with shortcuts off");
        var mice = Stock(MOUSE);
        Add(mice[0]);
        Page.ShowCart();
        yield return Wait.Pause(0.4f);
        Check(Order.transform.Find("Container/Shop shortcuts") == null, "extra controls with shortcuts off");
        Purchase();
        Check(DataShopItems.Owned.Contains(mice[0]) && !DataShopItems.Equipped.Contains(mice[0]), "the first mouse should be in storage");
        yield return Wait.Pause(0.4f);

        Set(Mod, "AutoInstall", true);
        Set(Mod, "BestUnlocked", true);
        Add(mice[1]);
        Page.ShowCart();
        yield return Wait.Pause(0.4f);
        var old = DataShopItems.Equipped.Snapshot().Single(i => i.Type == MOUSE);
        Check(Order.GetComponentsInChildren<TMP_Text>().Any(t => t.name == "Replaces" && t.text.Contains(old.Model)), "missing installed mouse");
        Purchase();
        Check(DataShopItems.Equipped.Contains(mice[1]) && DataShopItems.Owned.Contains(old), "the upgrade should leave the old mouse in storage");
    }

    private static IEnumerable<Wait> Budget()
    {
        foreach (var wait in Open(true)) yield return wait;
        var camp = Install(BOOTCAMP, 1f);
        var next = Stock(BOOTCAMP).First(i => Mathf.Approximately(i.RatingItem, 1.5f));
        DataShopItems.AddToCart(next);
        var mouse = Stock(MOUSE).First();
        DataShopItems.AddToCart(mouse);
        var owned = Stock(DRINK).Single(i => Mathf.Approximately(i.RatingItem, 1.2f));
        DataShopItems.AddToOwned(owned);
        var credit = DataShopItems.GetTradeInCredit();
        Check(credit > 0, "no trade-in");
        Career.AddMoney(BudgetType.OPERATIONAL, -Money);
        Press(Page, "Best unlocked");
        yield return Wait.Pause(0.4f);
        Check(Order.gameObject.activeSelf && Order._tradeInRow.gameObject.activeInHierarchy, "missing order or trade-in");
        Check(!DataShopItems.Owned.Contains(next) && DataShopItems.InCart.Contains(next), "the button changed the basecamp purchase");
        var gear = DataShopItems.InCart.Snapshot().Where(i => i.Type != BOOTCAMP).ToList();
        Same(8, gear.Select(i => i.Type).Distinct().Count(), "upgraded slots");
        Same(8, gear.Count, "gear after replacing the mouse");
        Check(!DataShopItems.InCart.Contains(mouse), "kept the weaker mouse");
        Check(gear.Any(i => i.Type == MOUSE) && gear.All(i => i.Type != DRINK && Mathf.Approximately(i.RatingItem, 1.2f)),
            "owned gear, duplicate mouse or unlocks from an unpaid camp");
        Check(!DataShopItems.CanAffordCart() && !Order._buttons.transform.Find("Purchase").GetComponent<Button>().IsInteractable(), "Purchase available while short");
        Tidy();
        var drinks = Page._allButton.transform.parent.Find("Drinks").GetComponent<TMP_Text>().text;
        Check(Label("Budget").text.Contains(drinks), $"the owned drink isn't called {drinks} as on its tab: {Label("Budget").text}");
        Check(!Label("Budget").text.Contains("-$") && !Label("Shortage").text.Contains("-$"), "a negative amount while short");
        Press(Order, "Clear");
        Same(0, DataShopItems.InCart.Count, "Clear while short");
        Order.gameObject.SetActive(false);
        yield return Wait.Pause(0.4f);

        var dearest = gear.OrderByDescending(i => i.Price).Take(2).ToList();
        var kept = gear.Except(dearest).ToList();
        var bill = next.Price - credit + kept.Sum(i => i.Price);
        Career.AddMoney(BudgetType.OPERATIONAL, bill);
        // Pick the best one by hand and leave it unticked.
        var pick = kept[0];
        DataShopItems.AddToCart(pick);
        Page.ShowCart();
        yield return Wait.Pause(0.4f);
        Check(!Rows().Single()._autoApply.isOn, "Clear left a tick behind");
        Order.gameObject.SetActive(false);
        yield return Wait.Pause(0.4f);
        DataShopItems.AddToCart(next);
        Press(Page, "Best unlocked");
        yield return Wait.Pause(0.4f);
        Press(Order, "Fit to budget");
        yield return Wait.Pause(0.2f);
        Purchase();
        Same(0, Money, "money after the trade-in and trimmed order");
        Check(DataShopItems.Equipped.Contains(next) && !DataShopItems.Owned.Contains(camp), "trade-in didn't go through");
        Check(DataShopItems.Owned.Contains(pick) && !DataShopItems.Equipped.Contains(pick), "the existing best pick lost its unticked choice");
        Check(dearest.All(i => !DataShopItems.Owned.Contains(i)) && kept.Skip(1).All(i => DataShopItems.Equipped.Contains(i)),
            "the wrong items were installed");

        // Compare with the last mouse a real card will sell at a half star.
        yield return Wait.Pause(0.4f);
        var card = Page._itemViews[0];
        var last = Stock(MOUSE).Last(i =>
        {
            card.Init(i);
            return card._availableContainer.activeSelf && !card._lockedContainer.activeSelf && card._addToCartBtn.activeSelf;
        });
        Page.Refresh();
        Press(Page, "Best unlocked");
        yield return Wait.Pause(0.4f);
        Check(DataShopItems.InCart.Contains(last), "the shortcut and the shop card disagree after a trade-in");
        Set(Mod, "BestUnlocked", false);
        yield return Wait.Pause(0.5f);
        Check(Order.transform.Find("Container/Shop shortcuts") == null, "the controls stayed after switching off");
        Check(Order._items.Snapshot().Where(r => r.gameObject.activeInHierarchy).All(r =>
            Mathf.Approximately(r.GetComponent<RectTransform>().rect.height, 60f)), "switching off left tall rows");
        Check(!Order._buttons.transform.Find("Clear").GetComponent<Button>().IsInteractable(), "Clear stayed enabled while short");
        Order.gameObject.SetActive(false);
        DataShopItems.ClearCart();
    }

    private static IEnumerable<Wait> Free()
    {
        foreach (var wait in Open(true)) yield return wait;
        Set(Mod, "Cheats:Enabled", true);
        Set(Mod, "ShopUnlocked", true);
        Set(Mod, "BestShopPage", true);
        Page.Sort(MOUSE.ToString());
        Same(4, Page._pagination.CurrentPage, "whole shop unlocked at the starter camp");
        Set(Mod, "FreeShop", true);
        Career.AddMoney(BudgetType.OPERATIONAL, -Money);
        Press(Page, "Best unlocked");
        yield return Wait.Pause(0.4f);
        var cart = DataShopItems.InCart.Snapshot();
        Check(cart.Count == 9 && cart.All(i => i.Type != BOOTCAMP && Mathf.Approximately(i.RatingItem, 5f)), "wrong stock with both cheats");
        Check(!Order._noMoney.activeSelf && !Order.GetComponentsInChildren<Button>().Any(b => b.name == "Fit to budget"), "shortage for a free order");
        var extra = Stock(MOUSE).First();
        DataShopItems.AddToCart(extra);
        yield return Wait.Pause(0.2f);
        var all = AllTick();
        NativeTests.Press(all);
        yield return Wait.Pause(0.2f);
        Check(!Order.GetComponentsInChildren<TMP_Text>().Any(t => t.name == "Replaces"), "an unticked item still shows a replacement");
        NativeTests.Press(all);
        yield return Wait.Pause(0.2f);
        Purchase(free: true);
        Same(0, Money, "free order");
        Check(DataShopItems.Owned.Contains(extra) && !DataShopItems.Equipped.Contains(extra), "weaker mouse should be in storage");
        Check(cart.All(i => DataShopItems.Equipped.Contains(i)), "best gear not installed");

        Set(Mod, "Cheats:Enabled", false);
        Set(Mod, "AskAfterBasecamp", true);
        Career.AddMoney(BudgetType.OPERATIONAL, 100_000_000);
        DataShopItems.AddToCart(Stock(BOOTCAMP).First());
        Page.ShowCart();
        yield return Wait.Pause(0.4f);
        Purchase();
        yield return Wait.Pause(0.6f);
        Check(Offer == null && DataShopItems.InCart.Count == 0, "offer with level five gear already installed");

        Set(Mod, "Cheats:Enabled", true);
        var old = Install(BOOTCAMP, 1f);
        var next = At(BOOTCAMP, 1.5f);
        DataShopItems.AddToCart(next);
        var credit = DataShopItems.GetTradeInCredit();
        Check(credit > 0, "no trade-in for the free order");
        // With as much money as the credit, no credit, twice the credit and a loss all give another balance.
        Career.AddMoney(BudgetType.OPERATIONAL, credit - Money);
        Same(credit, Money, "money before the free order");
        foreach (var wait in Cart()) yield return wait;
        var balance = "$" + StringUtils.ToAbbreviatedString(credit * 2);
        Same(Translations.Of(QualityLib.Plugin.Id).Text($"Left afterwards: {balance}"), Label("Budget").text.Split('\n')[^1].Trim(), "the balance ORDER promises");
        Press(Order, "Purchase");
        Same(credit * 2, Money, "money after the free order");
        Check(DataShopItems.Equipped.Contains(next), "the new camp isn't in use");
        Check(!DataShopItems.Owned.Contains(old) && !DataShopItems.Equipped.Contains(old), "the old camp is still there");
    }
}
