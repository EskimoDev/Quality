using System;
using System.Collections.Generic;
using HarmonyLib;

namespace QualityLib;

/// <summary>The shop, which sells basecamps, gear and furniture.</summary>
public static class Shop
{
    /// <summary>
    /// Return true to turn the shop off. The club's gear and basecamp stay owned and installed but add nothing, nothing can be bought,
    /// sold or installed, the Shop and Basecamp pages only say so, and nobody asks for new peripherals or a better office. Chats and
    /// promises about those two that are still open are dropped without a penalty. The new-career tutorial keeps the shop.
    /// </summary>
    public static event Func<bool>? TurnedOff
    {
        add
        {
            Plugin.Need(Mark("turning the shop off"), OffPatches);
            _off += value;
        }
        remove => _off -= value;
    }
    private static Func<bool>? _off;
    private static readonly Type[] OffPatches =
    {
        typeof(GearOffPatch), typeof(ShopClosedPatch), typeof(GearChatPatch), typeof(GearDialogPatch), typeof(GearPromisePatch),
        typeof(GearWaitingPatch), typeof(GearLoadPatch),
    };

    /// <summary>
    /// True while a mod has turned the shop off. Always false during the tutorial, and where the game can't be patched for all of it:
    /// half of it would drop requests while the gear still counted.
    /// </summary>
    public static bool IsOff => _off != null && !GlobalValues.IsTutorial && Plugin.IsAttached(typeof(FramePatch))
        && Array.TrueForAll(OffPatches, Plugin.IsAttached) && Ask.Any(_off);

    /// <summary>Return true to make everything in the shop free.</summary>
    public static event Func<bool>? Free
    {
        add { Plugin.Need(Mark("free shop"), typeof(CartTotalPatch), typeof(PurchasePatch), typeof(PaymentPatch)); _free += value; }
        remove => _free -= value;
    }
    private static Func<bool>? _free;

    /// <summary>Return true to sell every item, whatever the level of the club's basecamp.</summary>
    public static event Func<bool>? Unlocked
    {
        add { Plugin.Need(Mark("unlocking the shop"), typeof(ShopLockPatch)); _unlocked += value; }
        remove => _unlocked -= value;
    }
    private static Func<bool>? _unlocked;

    /// <summary>Show Best unlocked and the extra controls in the game's order window.</summary>
    public static event Func<bool>? BestUnlocked
    {
        add { NeedCart(); Plugin.Need(Mark("shop shortcuts"), typeof(PurchasePatch)); _best += value; }
        remove => _best -= value;
    }
    private static Func<bool>? _best;
    internal static bool ShowBest => _best != null && !GlobalValues.IsTutorial && !IsOff && Ask.Any(_best);

    /// <summary>Start each shop category on the page with the best unlocked item.</summary>
    public static event Func<bool>? BestPage
    {
        add { NeedCart(); Plugin.Need(Mark("shop categories"), typeof(ShopPagePatch)); _page += value; }
        remove => _page -= value;
    }
    private static Func<bool>? _page;
    internal static bool Jump => !GlobalValues.IsTutorial && !IsOff && Ask.Any(_page);

    /// <summary>Tick a better item, basecamps included, when it is added on a shop card. The player can still untick it.</summary>
    public static event Func<bool>? AutoInstall
    {
        add { NeedCart(); Plugin.Need(Mark("auto-install in the shop"), typeof(ShopCardPatch)); _auto += value; }
        remove => _auto -= value;
    }
    private static Func<bool>? _auto;
    internal static bool TickUpgrades => !GlobalValues.IsTutorial && !IsOff && Ask.Any(_auto);

    /// <summary>Offer better gear after a new basecamp. Return the setter for the offer's tick, or null to stay off.</summary>
    public static event Func<Action<bool>?>? AfterBasecamp
    {
        add { NeedCart(); Plugin.Need(Mark("basecamp offers"), typeof(PurchasePatch)); _offer += value; }
        remove => _offer -= value;
    }
    private static Func<Action<bool>?>? _offer;
    internal static Action<bool>? Offer => GlobalValues.IsTutorial || IsOff ? null :Ask.First(_offer, one => one(), (Action<bool>?)null);

    /// <summary>True while any shortcut is on. The cart is only kept in order then.</summary>
    internal static bool IsOn => !GlobalValues.IsTutorial && !IsOff && (Ask.Any(_best) || Ask.Any(_page) || Ask.Any(_auto) || Offer != null);
    private static void NeedCart() => Plugin.Need(Mark("shop shortcuts"), typeof(OrderPatch), typeof(CartAddPatch), typeof(ClearCartPatch), typeof(RowTickPatch));

    internal static bool IsFree => Ask.Any(_free);
    internal static bool IsUnlocked => !IsOff && Ask.Any(_unlocked);
    internal static bool Buying;
}

/// <summary>The lock is only on the item's card, so the card is changed to one that is for sale.</summary>
[HarmonyPatch(typeof(ShopItemView), nameof(ShopItemView.Init))]
internal static class ShopLockPatch
{
    private static readonly List<(ShopItemView View, bool Available, float Alpha)> Unlocked = new();

    private static void Postfix(ShopItemView __instance)
    {
        try
        {
            // The shop reuses a card for different items.
            Unlocked.RemoveAll(card => card.View == null || card.View == __instance);
            if (!__instance._lockedContainer.activeSelf || !Shop.IsUnlocked) return;
            Unlocked.Add((__instance, __instance._availableContainer.activeSelf, __instance._cg.alpha));
            __instance._lockedContainer.SetActive(false);
            __instance._availableContainer.SetActive(true);
            __instance._cg.alpha = 1f;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not unlock a shop item: {e}"); }
    }

    internal static void Refresh()
    {
        if (Unlocked.Count == 0 || Shop.IsUnlocked) return;
        foreach (var (view, available, alpha) in Unlocked)
        {
            if (view == null) continue;
            view._lockedContainer.SetActive(true);
            view._availableContainer.SetActive(available);
            view._cg.alpha = alpha;
        }
        Unlocked.Clear();
    }
}

[HarmonyPatch(typeof(DataShopItems), nameof(DataShopItems.GetCartTotal))]
internal static class CartTotalPatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(ref int __result)
    {
        if (__result > 0 && Shop.IsFree) __result = 0;
    }
}

[HarmonyPatch(typeof(ShopEngine), nameof(ShopEngine.BuyBucket))]
internal static class PurchasePatch
{
    private static void Prefix(out DataShopItem? __state)
    {
        __state = null;
        Shop.Buying = Shop.IsFree;
        try { __state = ShopOffer.NewCamp(); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check the basecamp purchase: {e}"); }
    }

    private static void Postfix(DataShopItem? __state)
    {
        ShopCart.Purchased();
        if (__state != null) Ui.Safely("checking the new basecamp", () => ShopOffer.Bought(__state));
    }

    private static void Finalizer() => Shop.Buying = false;
}

/// <summary>A purchase works out its own bill, so drop that payment. Money for a traded-in basecamp still arrives.</summary>
[HarmonyPatch(typeof(FinancesEventEngine), nameof(FinancesEventEngine.FinanceOperation))]
internal static class PaymentPatch
{
    private static bool Prefix(int sum) => !Shop.Buying || sum >= 0;
}
