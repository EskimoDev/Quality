using System;
using System.Collections.Generic;
using HarmonyLib;

namespace QualityLib;

/// <summary>The shop, which sells basecamps, gear and furniture.</summary>
public static class Shop
{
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

    internal static bool IsFree => Ask.Any(_free);
    internal static bool IsUnlocked => Ask.Any(_unlocked);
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
    private static void Prefix() => Shop.Buying = Shop.IsFree;
    private static void Finalizer() => Shop.Buying = false;
}

/// <summary>A purchase works out its own bill, so drop that payment. Money for a traded-in basecamp still arrives.</summary>
[HarmonyPatch(typeof(FinancesEventEngine), nameof(FinancesEventEngine.FinanceOperation))]
internal static class PaymentPatch
{
    private static bool Prefix(int sum) => !Shop.Buying || sum >= 0;
}
