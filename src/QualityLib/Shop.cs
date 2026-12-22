using System;
using HarmonyLib;

namespace QualityLib;

/// <summary>The shop, which sells basecamps, gear and furniture.</summary>
public static class Shop
{
    /// <summary>Return true to make everything in the shop free.</summary>
    public static event Func<bool>? Free
    {
        add { Plugin.Need("free shop", typeof(CartTotalPatch), typeof(PurchasePatch), typeof(PaymentPatch)); _free += value; }
        remove => _free -= value;
    }
    private static Func<bool>? _free;

    /// <summary>Return true to sell every item, whatever the level of the club's basecamp.</summary>
    public static event Func<bool>? Unlocked
    {
        add { Plugin.Need("unlocking the shop", typeof(ShopLockPatch)); _unlocked += value; }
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
    private static void Postfix(ShopItemView __instance)
    {
        try
        {
            if (!__instance._lockedContainer.activeSelf || !Shop.IsUnlocked) return;
            __instance._lockedContainer.SetActive(false);
            __instance._availableContainer.SetActive(true);
            __instance._cg.alpha = 1f;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not unlock a shop item: {e}"); }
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
