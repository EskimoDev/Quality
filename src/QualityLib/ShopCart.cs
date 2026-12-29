using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QualityLib;

// Sort has applied the filters and gone to page zero. Paging itself never calls Sort.
[HarmonyPatch(typeof(ShopWindow_v2), nameof(ShopWindow_v2.Sort))]
internal static class ShopPagePatch
{
    private static void Postfix(ShopWindow_v2 __instance)
    {
        try
        {
            if (__instance._currentSortType is TypeShopItem.ALL or TypeShopItem.FAVORITE || !Shop.Jump) return;
            var items = __instance._dataItems.Snapshot();
            var available = ShopRules.Unlocked(items, DataShopItems.Owned.Snapshot(),
                DataShopItems.Equipped.Snapshot(), Shop.IsUnlocked).ToList();
            var size = __instance._pagination.ItemsPerPage;
            if (available.Count == 0 || size <= 0) return;
            var best = ShopRules.Best(available);
            var index = items.FindIndex(i => i.Pointer == best.Pointer);
            if (index >= size) __instance._pagination.SetPage(index / size);
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not open the best shop page: {e}"); }
    }
}

// A card calls AddToCart and the cart event can refill that same card before it returns.
[HarmonyPatch(typeof(ShopItemView), nameof(ShopItemView.AddToCart))]
internal static class ShopCardPatch
{
    private static void Prefix(ShopItemView __instance, out DataShopItem? __state)
    {
        __state = null;
        try
        {
            var item = __instance._item;
            if (Shop.TickUpgrades && !DataShopItems.InCart.Contains(item))
                __state = item;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check a shop card: {e}"); }
    }

    private static void Postfix(DataShopItem? __state)
    {
        try
        {
            if (__state == null || !DataShopItems.InCart.Contains(__state)) return;
            var same = DataShopItems.InCart.Snapshot().Where(i => i.Type == __state.Type).ToList();
            // The game's ClearCart leaves old ticks on the items, so also clear a stale one on a downgrade.
            __state.AutoApply = ShopRules.Tick(__state, DataShopItems.Equipped.Snapshot(), same);
            if (!__state.AutoApply) return;
            ShopCart.Added(__state, Pick.Ticked);
            foreach (var other in same)
                if (other.Pointer != __state.Pointer) other.AutoApply = false;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not tick a shop item: {e}"); }
    }
}

// ClearCart leaves the ticks on, also while the shortcuts are off. Without this, an item added again later could be ticked
// beside a better one. Nothing but a card and the shortcuts calls AddToCart, so loading a save doesn't come through here.
[HarmonyPatch(typeof(DataShopItems), nameof(DataShopItems.AddToCart))]
internal static class CartAddPatch
{
    private static void Prefix(DataShopItem? item)
    {
        try
        {
            if (item == null || DataShopItems.InCart.Contains(item)) return;
            if (Shop.IsOn) item.AutoApply = false;
            ShopCart.Added(item, item.AutoApply ? Pick.Ticked : Pick.ByHand); // Fill and a card's tick correct this.
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check an item for the cart: {e}"); }
    }
}

// So that a tick from a shortcut doesn't come back once the shortcuts are off. BuyBucket clears the cart after it has
// installed everything.
[HarmonyPatch(typeof(DataShopItems), nameof(DataShopItems.ClearCart))]
internal static class ClearCartPatch
{
    private static void Prefix()
    {
        try
        {
            if (!Shop.IsOn) return;
            foreach (var item in DataShopItems.InCart.Snapshot()) item.AutoApply = false;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not untick the cleared items: {e}"); }
    }
}

// A row calls this after the player's click, before it renews the order. Init and Fill don't. This only takes a note, also
// while the shortcuts are off, and changes nothing in the cart.
[HarmonyPatch(typeof(PopupOrder), nameof(PopupOrder.MarkedAsAuto))]
internal static class RowTickPatch
{
    private static void Prefix(DataShopItem? item)
    {
        try { if (item != null) ShopCart.Added(item, Pick.ByHand); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not note a tick in the order: {e}"); }
    }
}

/// <summary>Whose an item in the cart is. ByHand is the player's own, added or with its tick changed by hand. Ticked was added
/// by hand, but its tick is from Auto-install from the start or from before Clear. Automatic is a pick of the button.</summary>
internal enum Pick { ByHand, Ticked, Automatic }

internal static class ShopCart
{
    private static RectTransform? _button;
    private static float _next;
    private static (int Owned, int Equipped, bool Unlocked) _last;

    // A cart from a save has no entries. What has left the cart can stay in here, as adding it again replaces its entry.
    private static readonly Dictionary<IntPtr, Pick> Picks = new();
    private static int _career;

    private static Dictionary<IntPtr, Pick> InThisCareer()
    {
        if (_career != GameEvents.Career) Picks.Clear();
        _career = GameEvents.Career;
        return Picks;
    }

    internal static void Added(DataShopItem item, Pick how) => InThisCareer()[item.Pointer] = how;
    private static bool Is(DataShopItem item, Pick how) => InThisCareer().TryGetValue(item.Pointer, out var pick) && pick == how;
    private static bool IsAutomatic(DataShopItem item) => Is(item, Pick.Automatic);

    // Before ORDER is drawn and before the cart is filled. RemoveFromCart also takes the tick off.
    internal static void Tidy()
    {
        var equipped = DataShopItems.Equipped.Snapshot();
        foreach (var item in ShopRules.Obsolete(DataShopItems.InCart.Snapshot(), DataShopItems.Owned.Snapshot(), equipped, IsAutomatic))
            DataShopItems.RemoveFromCart(item);
        // An item added by hand stays, but it loses a tick the player didn't set once something at least as good is installed
        // or ticked, or the player ticked another one. From then on the tick is up to the player. Each round sees the ticks
        // the one before took off, so one of two equal items keeps its tick.
        var cart = DataShopItems.InCart.Snapshot();
        foreach (var item in cart.Where(i => Is(i, Pick.Ticked) && (ShopRules.Installed(equipped, i.Type)?.RatingItem >= i.RatingItem
                     || cart.Any(o => o.Pointer != i.Pointer && o.Type == i.Type && o.AutoApply
                         && (o.RatingItem >= i.RatingItem || Is(o, Pick.ByHand))))))
        {
            item.AutoApply = false;
            Added(item, Pick.ByHand);
        }
    }

    // A trade-in can change the unlock level without changing either list's count.
    internal static void Purchased() => _last = default;

    internal static ShopRules.Plan Plan() => ShopRules.Choose(DataShopItems.All.Snapshot(),
        DataShopItems.Owned.Snapshot(), DataShopItems.Equipped.Snapshot(), Shop.IsUnlocked);

    // As with page buttons, follow page, language and settings changes while the shop is open.
    internal static void Tick()
    {
        OrderPatch.CheckTurnedOn(); // Every frame, so that nobody can press Purchase first.
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 0.2f;
        ShopOffer.Tick();
        var show = GamePages.Current == "shop" && Shop.ShowBest;
        OrderPatch.CheckSettings();
        if (!show)
        {
            if (_button != null) _button.gameObject.SetActive(false);
            return;
        }
        try { Show(MainWindows._instance._shop.Cast<ShopWindow_v2>()); }
        catch
        {
            Ui.Remove(_button);
            _button = null;
            _next = Time.unscaledTime + 5f;
            throw;
        }
    }

    private static void Show(ShopWindow_v2 page)
    {
        var root = page.GetComponent<RectTransform>();
        var fresh = _button == null || !_button.gameObject.activeSelf;
        if (_button == null)
        {
            _button = Green(PopupCreator.Instance._orderPopup, root, "Best unlocked", () => { if (Shop.ShowBest) Fill(page); });
            _button.gameObject.AddComponent<StatusTooltip>();
        }

        var state = (DataShopItems.Owned.Count, DataShopItems.Equipped.Count, Shop.IsUnlocked);
        var button = _button.GetComponent<Button>();
        if (fresh || state != _last)
        {
            button.interactable = Plan().Upgrades.Count != 0;
            _last = state;
        }
        var tip = _button.GetComponent<StatusTooltip>();
        tip.enabled = !button.interactable;
        if (tip.enabled) tip.SetStatus(T("Nothing better is unlocked."));

        var tabs = page._allButton.transform.parent;
        var favorite = tabs.Find("Favorite").GetComponent<RectTransform>();
        var cart = tabs.Find("Cart").GetComponent<RectTransform>();
        var left = root.InverseTransformPoint(favorite.TransformPoint(favorite.rect.max)).x;
        var right = root.InverseTransformPoint(cart.TransformPoint(cart.rect.min)).x;
        var width = Caption(_button, T("Best unlocked"), 320f);
        if (width + 16f <= right - left)
        {
            var y = root.InverseTransformPoint(cart.TransformPoint(cart.rect.center)).y;
            Ui.Place(_button, right - root.rect.xMin - width - 8f, root.rect.yMax - y - 16f, width, 32f);
        }
        else
        {
            var pages = page._pagination.GetComponent<RectTransform>();
            var y = root.InverseTransformPoint(pages.TransformPoint(pages.rect.center)).y;
            // The cards' right edge, which also keeps it clear of the version in the corner.
            var edge = page._itemViews.Snapshot().Select(v => v.GetComponent<RectTransform>()).Select(card =>
                root.InverseTransformPoint(card.parent.TransformPoint(card.localPosition + new Vector3(card.rect.xMax, 0f, 0f))).x)
                .DefaultIfEmpty(root.rect.xMax).Max();
            edge = Mathf.Min(edge, root.rect.xMax - 16f);
            Ui.Place(_button, edge - root.rect.xMin - width, root.rect.yMax - y - 16f, width, 32f);
        }
        _button.gameObject.SetActive(true);
    }

    // A category as its tab calls it. The game's name for one item is another word, such as Mouse for Mice.
    internal static string TabName(TypeShopItem type)
    {
        var tab = MainWindows._instance._shop.Cast<ShopWindow_v2>()._allButton.transform.parent.GetComponentsInChildren<Button>(true)
            .FirstOrDefault(b => (b.onClick?.m_PersistentCalls?.m_Calls).Snapshot().Any(c => c.m_MethodName == nameof(ShopWindow_v2.Sort)
                && c.m_Arguments.m_StringArgument == type.ToString()));
        var name = tab == null ? null : tab.GetComponentInChildren<TMP_Text>(true)?.text;
        return string.IsNullOrEmpty(name) ? CreatorDataEmails.Emails.GetShopItemTypeName(type) : name;
    }

    internal static RectTransform Green(PopupOrder order, Transform parent, string name, Action click)
    {
        var source = order._buttons.transform.Find("Purchase").GetComponent<Button>();
        var copy = Native.Button(source, parent, name, "", click);
        var group = copy.GetComponent<CanvasGroup>();
        if (group != null)
        {
            group.interactable = true;
            group.alpha = 1f;
        }
        return copy;
    }

    internal static float Caption(RectTransform button, string caption, float limit)
    {
        var text = button.GetComponentInChildren<TMP_Text>(true);
        text.text = caption;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.enableAutoSizing = true;
        text.fontSizeMin = 9f;
        text.fontSizeMax = 16f;
        return Mathf.Clamp(Mathf.Ceil(text.GetPreferredValues(caption).x) + 22f, 120f, limit);
    }

    internal static void Fill(ShopWindow_v2 page)
    {
        if (GlobalValues.IsTutorial || Shop.IsOff || !page.gameObject.activeInHierarchy) return;
        var plan = Plan();
        if (plan.Upgrades.Count == 0) return;
        Tidy();
        var cart = DataShopItems.InCart.Snapshot();
        foreach (var item in plan.Upgrades)
        {
            var others = cart.Where(i => i.Type == item.Type && i.Pointer != item.Pointer).ToList();
            if (others.Any(i => i.RatingItem > item.RatingItem && !IsAutomatic(i))) continue;
            foreach (var old in others) DataShopItems.RemoveFromCart(old);
            var added = !DataShopItems.InCart.Contains(item);
            if (added) DataShopItems.AddToCart(item);
            // A cart from a save has lost its ticks. On anything else in the cart, a missing one is the player's choice.
            if (!added && InThisCareer().ContainsKey(item.Pointer)) continue;
            item.AutoApply = true;
            Added(item, Pick.Automatic);
        }
        page.ShowCart();
    }
}
