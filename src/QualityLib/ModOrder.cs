using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;

namespace QualityLib;

/// <summary>
/// Which mod is asked first when several can answer the same prompt. The player decides on a page of its own, which is only there when two
/// or more mods have rules.
/// </summary>
internal static class ModOrder
{
    internal static readonly List<RuleList> Kinds = new();

    private static readonly List<string> Known = new(); // Mods with rules, in the order they registered.
    private static readonly MenuPage Page = new(Plugin.Id, Mark("Mod order"), null);
    private static ConfigEntry<string>? _saved;
    private static List<string> _order = new(); // The saved mods, also those that are gone, and then the rest.

    internal static void Load(ConfigFile file)
    {
        _saved = file.Bind(Mark("Mod order"), "Order", "", "Ids of the mods that answer prompts, separated by commas. The first is asked first. Mods that aren't listed come last. Easier to change in the menu.");
        _saved.SettingChanged += (_, _) => Apply();
        Page.Resets(_saved);
        Apply();
    }

    /// <summary>Lower is asked earlier. The library's own rules aren't in the list and come first.</summary>
    internal static int Place(string modId) => _order.IndexOf(modId);

    internal static void Join(string modId)
    {
        if (modId == Plugin.Id || Known.Contains(modId)) return;
        Known.Add(modId);
        if (!_order.Contains(modId)) _order.Add(modId);
        Refresh();
    }

    private static void Apply()
    {
        var saved = (_saved?.Value ?? "").Split(',').Select(id => id.Trim()).Where(id => id != "" && id != Plugin.Id);
        _order = saved.Union(Known).ToList();
        foreach (var kind in Kinds) kind.Sort();
        Refresh();
    }

    private static List<string> Mods => _order.Where(Known.Contains).ToList();

    /// <summary>Puts a mod just before or after its neighbour on the page. Mods that are gone keep their place among the others.</summary>
    private static void Move(string modId, int by)
    {
        var mods = Mods;
        var to = mods.IndexOf(modId) + by;
        if (_saved == null || to < 0 || to >= mods.Count) return;
        var order = _order.Where(id => id != modId).ToList();
        order.Insert(order.IndexOf(mods[to]) + (by > 0 ? 1 : 0), modId);
        _saved.Value = string.Join(", ", order);
    }

    /// <summary>
    /// Fills the page again and keeps it last in the menu, after QualityLib's own page. Only the rows are replaced: "Reset page" is going through
    /// the page's settings when it gets here.
    /// </summary>
    internal static void Refresh()
    {
        ModMenu.Pages.Remove(ProblemReport.Page);
        ModMenu.Pages.Remove(Page);
        ModMenu.Pages.Add(ProblemReport.Page);
        Page.Rows.Clear();
        var mods = Mods;
        if (mods.Count < 2) return;
        ModMenu.Pages.Add(Page);

        Page.Note(T("These mods can answer prompts for you or add to the menu on a person. If two of them answer the same prompt, the higher mod decides. The next mod only gets a turn if it leaves the prompt alone. A change works at once."));
        for (var i = 0; i < mods.Count; i++)
        {
            var mod = mods[i];
            var name = OtherMods.NameOf(mod);
            Page.Header($"{i + 1}. {name}").Note(T($"Has rules for: {string.Join(", ", Kinds.Where(k => k.Has(mod)).Select(k => T(k.About!)))}."));
            if (i > 0) Page.Button(T($"Ask {name} earlier"), T("Move up"), () => Move(mod, -1));
            if (i < mods.Count - 1) Page.Button(T($"Ask {name} later"), T("Move down"), () => Move(mod, 1));
        }

        var shared = Kinds.Select(k => (Kind: k, Names: mods.Where(k.Has).Select(OtherMods.NameOf).ToList())).Where(s => s.Names.Count > 1).ToList();
        if (shared.Count > 0) Page.Header(T("Handled by more than one mod"));
        foreach (var (kind, names) in shared)
        {
            var about = T(kind.About!);
            Page.Note($"{char.ToUpper(about[0], Translations.Culture)}{about[1..]}: {string.Join(T(", then "), names)}.{(kind.AllRun ? " " + T("All of them count, in this order.") : "")}");
        }

        Page.Header(T("Not in this list")).Note(T("Hotkeys, and changes that don't say which mod they come from, such as match results and longer skips. The order here doesn't change those."));
    }
}
