using System;
using HarmonyLib;

namespace QualityLib;

/// <summary>The shop, which sells basecamps, gear and furniture.</summary>
public static class Shop
{
    /// <summary>Return true to make everything in the shop free.</summary>
    public static event Func<bool>? Free;

    internal static bool IsFree => Ask.Any(Free);
    internal static bool Buying;
}

[HarmonyPatch(typeof(DataShopItems), nameof(DataShopItems.GetCartTotal))]
internal static class CartTotalPatch
{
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
