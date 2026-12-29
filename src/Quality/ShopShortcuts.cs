using BepInEx.Configuration;
using QualityLib;

namespace Quality;

internal static class ShopShortcuts
{
    internal static void AddPage(ConfigFile file)
    {
        const string section = "Shop";
        var off = file.Bind(section, "TurnOff", false, "Turn off the shop. Gear and basecamps add nothing and nobody asks for them.");
        var best = file.Bind(section, "BestUnlocked", true, "Show Best unlocked and the extra controls in the cart.");
        var page = file.Bind(section, "BestShopPage", true, "Open categories on the page of the best unlocked item.");
        var install = file.Bind(section, "AutoInstall", true, "Start with Auto-install ticked for better gear.");
        var ask = file.Bind(section, "AskAfterBasecamp", true, "Offer better gear after buying a basecamp.");

        Shop.TurnedOff += () => off.Value;
        Shop.BestUnlocked += () => best.Value;
        Shop.BestPage += () => page.Value;
        Shop.AutoInstall += () => install.Value;
        Shop.AfterBasecamp += () => ask.Value ? value => ask.Value = value : null;

        ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Shop"))
            .Toggle(T("Turn off the shop"), off, T("Nothing to buy and no requests for gear or a better office. Your gear adds nothing while this is on, but you keep all of it."))
            .Toggle(T("Best unlocked button"), best, T("Fill the cart with better gear and see what it replaces. Nothing is bought until you press Purchase."))
            .Toggle(T("Open categories at the best page"), page, T("Start on the page of the best unlocked item. All and Favorites stay as they are."))
            .Toggle(T("Auto-install from the start"), install, T("Tick items you add by hand if their level is higher than what you have installed. You can still untick them."))
            .Toggle(T("Ask after a new basecamp"), ask, T("Offer to show better gear when a new basecamp unlocks it."));
    }
}
