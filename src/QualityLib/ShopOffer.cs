using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QualityLib;

internal static class ShopOffer
{
    private static (int Career, DataShopItem Camp)? _waiting;

    private static NativeWindow? _open;

    /// <summary>Closes an offer that is still on screen, and forgets one that was about to be shown.</summary>
    internal static void Close()
    {
        _waiting = null;
        if (_open is { IsOpen: true } window) window.Close();
        _open = null;
    }

    internal static DataShopItem? NewCamp()
    {
        _waiting = null;
        if (Shop.Offer == null || GamePages.Current != "shop" || !PopupCreator.Instance._orderPopup.gameObject.activeInHierarchy) return null;
        var camp = DataShopItems.InCart.Snapshot().FirstOrDefault(i => i.Type == TypeShopItem.BOOTCAMP);
        if (camp == null || DataShopItems.Owned.Contains(camp)) return null;
        return camp.RatingItem > ShopRules.CampLevel(DataShopItems.Owned.Snapshot(), DataShopItems.Equipped.Snapshot())
            ? camp : null;
    }

    internal static void Bought(DataShopItem camp)
    {
        if (DataShopItems.InCart.Count == 0 && DataShopItems.Owned.Contains(camp))
            _waiting = (GameEvents.Career, camp);
    }

    // Purchase closes ORDER after BuyBucket returns. Consume the request before opening any UI.
    internal static void Tick()
    {
        if (_waiting is not { } pending) return;
        _waiting = null;
        if (pending.Career != GameEvents.Career || GamePages.Current != "shop" || Shop.Offer is not { } setAsk) return;
        var order = PopupCreator.Instance._orderPopup;
        if (order.gameObject.activeInHierarchy)
        {
            _waiting = pending;
            return;
        }
        if (DataShopItems.InCart.Count != 0 || !DataShopItems.Owned.Contains(pending.Camp)) return;
        var upgrades = ShopCart.Plan().Upgrades;
        if (upgrades.Count == 0) return;
        var total = Shop.IsFree ? 0 : upgrades.Sum(i => i.Price);
        var window = new NativeWindow(T("NEW BASECAMP"), 600f, 350f, gameOnly: true);
        try { Show(window, order, pending.Camp, upgrades.Count, total, setAsk); }
        catch { window.Close(); throw; }
        _open = window;
    }

    private static void Show(NativeWindow window, PopupOrder order, DataShopItem camp, int count, int total, Action<bool> setAsk)
    {
        var parent = window.Content;
        window.Rect.name = "Basecamp offer";
        var source = order._items[0]._autoApplyRoot.GetComponentInChildren<TMP_Text>(true);
        var budget = DataFinances.Get(BudgetType.OPERATIONAL);
        var name = ShopOrder.Label(order._items[0]._nameModel, parent, "Basecamp");
        name.fontSize = 20f;
        var y = ShopOrder.Write(name, CreatorDataEmails.Emails.ShopItemModel(camp), 0f, 0f, 540f);
        var categories = T(count, "Better items for 1 category", $"Better items for {count} categories");
        var price = T(count, "One item", $"All {count} items");
        var isShort = total > 0 && total > budget;
        var details = categories + "\n" + price + "   " + ShopOrder.Money(total) + "\n" + ShopOrder.Balance(budget, total, isShort);
        if (isShort) details += "\n" + ShopOrder.Short(budget, total);
        y += ShopOrder.Write(ShopOrder.Label(source, parent, "Offer"), details, 0f, y, 540f) + 8f;
        y += ShopOrder.Write(ShopOrder.Label(source, parent, "Reminder"), T("Nothing is bought until you press Purchase."), 0f, y, 540f);

        var ask = ShopOrder.Tick(order, parent, "Ask again", setAsk);
        ask.SetIsOnWithoutNotify(true);
        var width = ShopOrder.TickCaption(ask, T("Ask after every new basecamp"), 540f);
        Ui.Place(ask.transform.parent.GetComponent<RectTransform>(), 0f, y, width, 40f);
        y += 52f;

        var cancel = Native.Button(order._buttons.transform.Find("Clear").GetComponent<Button>(), parent, "Not now", "", window.Close);
        var show = ShopCart.Green(order, parent, "Show items", () =>
        {
            if (!window.IsOpen) return;
            window.Close();
            ShopCart.Fill(MainWindows._instance._shop.Cast<ShopWindow_v2>());
        });
        var right = ShopCart.Caption(show, T("Show items"), 260f);
        var left = ShopCart.Caption(cancel, T("Not now"), 260f);
        Ui.Place(show, 540f - right, y, right, 36f);
        Ui.Place(cancel, 524f - right - left, y, left, 36f);
        Ui.SetHeight(parent, y + 36f);
        Ui.SetHeight(parent.parent.GetComponent<RectTransform>(), y + 122f);
    }
}
