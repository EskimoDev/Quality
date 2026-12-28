using System;
using System.Collections.Generic;
using System.Linq;
using static TypeShopItem;

namespace QualityLib;

// A decision about a snapshot. Nothing here changes a list, a tick or an item.
internal static class ShopRules
{
    internal sealed record Plan(List<DataShopItem> Upgrades, List<TypeShopItem> Installed, List<TypeShopItem> Owned);

    internal static DataShopItem Best(IEnumerable<DataShopItem> items) =>
        items.OrderByDescending(i => i.RatingItem).ThenBy(i => i.Price).First();

    internal static DataShopItem? Installed(IEnumerable<DataShopItem> equipped, TypeShopItem type) =>
        equipped.FirstOrDefault(i => i.Type == type);

    internal static float CampLevel(IEnumerable<DataShopItem> owned, IEnumerable<DataShopItem> equipped) =>
        owned.Concat(equipped).Where(i => i.Type == BOOTCAMP).Select(i => i.RatingItem).DefaultIfEmpty().Max();

    // The cards offer the next two tenths of a star for gear and the next half star for camps.
    // Compare in tenths so that adding to a float can't shut out the last item.
    internal static IEnumerable<DataShopItem> Unlocked(IEnumerable<DataShopItem> items, List<DataShopItem> owned,
        List<DataShopItem> equipped, bool all)
    {
        var level = CampLevel(owned, equipped);
        var tenths = MathF.Round(level * 10);
        return items.Where(i => i.Price > 0 && (all || MathF.Round(i.RatingItem * 10) <= tenths + (i.Type == BOOTCAMP ? 5 : 2)));
    }

    internal static Plan Choose(IEnumerable<DataShopItem> items, List<DataShopItem> owned,
        List<DataShopItem> equipped, bool all)
    {
        var plan = new Plan(new(), new(), new());
        foreach (var group in Unlocked(items, owned, equipped, all).Where(i => i.Type != BOOTCAMP).GroupBy(i => i.Type))
        {
            var best = Best(group);
            if (Installed(equipped, group.Key)?.RatingItem >= best.RatingItem) plan.Installed.Add(group.Key);
            else if (owned.Any(i => i.Type == group.Key && i.RatingItem >= best.RatingItem)) plan.Owned.Add(group.Key);
            else plan.Upgrades.Add(best);
        }
        return plan;
    }

    // Nobody pays for what they own already. An automatic pick also goes once its slot has something at least as good,
    // owned, installed or added to the cart by hand. Filling the cart leaves one pick for a slot, so two can't rule each other out.
    internal static List<DataShopItem> Obsolete(List<DataShopItem> cart, List<DataShopItem> owned,
        List<DataShopItem> equipped, Func<DataShopItem, bool> isAutomatic)
    {
        var had = owned.Concat(equipped).ToList();
        return cart.Where(i => had.Any(o => o.Pointer == i.Pointer) || (isAutomatic(i) &&
            had.Concat(cart).Any(o => o.Pointer != i.Pointer && o.Type == i.Type && o.RatingItem >= i.RatingItem))).ToList();
    }

    internal static bool Tick(DataShopItem added, IEnumerable<DataShopItem> equipped, List<DataShopItem> same)
    {
        if (Installed(equipped, added.Type)?.RatingItem >= added.RatingItem) return false;
        return Best(same.Where(i => i.AutoApply || i.Pointer == added.Pointer)).Pointer == added.Pointer;
    }

    internal static IEnumerable<DataShopItem> ToRemove(IEnumerable<DataShopItem> cart, int total, int budget)
    {
        foreach (var item in cart.Where(i => i.Type != BOOTCAMP).OrderByDescending(i => i.Price))
        {
            if (total <= 0 || total <= budget) yield break;
            yield return item;
            total -= item.Price;
        }
    }
}
