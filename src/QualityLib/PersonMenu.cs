using System;
using HarmonyLib;

namespace QualityLib;

/// <summary>Extra entries in the menu the game opens on a right-click on a player or staff member.</summary>
public static class PersonMenu
{
    private sealed record Entry(string ModId, string Caption, Action<DataUser> OnClick, Func<DataUser, bool>? IsShown, Func<DataUser, string?>? WhyNot);

    private static readonly Rules<Entry> Registered = new("person menu", Mark("entries in the menu on a person"), allRun: true);
    private static (Il2CppSystem.Collections.Generic.List<UserContextMenuItem> Items, DataUser Person)? _built;

    /// <summary>Adds an entry below the game's own. Call it when your mod loads.</summary>
    /// <param name="onClick">Gets the player or staff member the menu is about. The menu has closed by then.</param>
    /// <param name="isShown">Asked each time the menu opens. Leave it out to show the entry for everyone.</param>
    /// <param name="whyNot">Why the entry can't be used for this person now, or null if it can. The entry is then grey, with the reason beside it under the mouse.</param>
    public static void Add(string modId, string caption, Action<DataUser> onClick, Func<DataUser, bool>? isShown = null, Func<DataUser, string?>? whyNot = null)
    {
        Plugin.Need(Mark("entries in the menu on a person"), typeof(PersonMenuBuiltPatch), typeof(PersonMenuShownPatch));
        Registered.Add(modId, new(modId, caption, onClick, isShown, whyNot));
    }

    internal static void Built(DataUser? person, Il2CppSystem.Collections.Generic.List<UserContextMenuItem>? items) =>
        _built = person != null && items != null ? (items, person) : null;

    /// <summary>The same window also shows menus that aren't about a person, so only the list that was just made for one is filled.</summary>
    internal static void Fill(IntPtr shown)
    {
        if (_built is not var (items, person)) return;
        _built = null;
        if (items.Pointer != shown) return;
        Registered.Each(entry =>
        {
            if (entry.IsShown?.Invoke(person) == false) return;
            var reason = entry.WhyNot?.Invoke(person);
            items.Add(new UserContextMenuItem
            {
                Label = Translations.Of(entry.ModId).Text(entry.Caption),
                Enabled = reason == null,
                DisabledHint = reason,
                OnClick = (Il2CppSystem.Action)(Action)(() => Ui.Safely($"{entry.ModId}: {entry.Caption}", () => entry.OnClick(person))),
            });
        });
    }
}

[HarmonyPatch(typeof(UserContextMenuBuilder), nameof(UserContextMenuBuilder.BuildItems))]
internal static class PersonMenuBuiltPatch
{
    private static void Postfix(DataUser __0, Il2CppSystem.Collections.Generic.List<UserContextMenuItem> __result) =>
        Ui.Safely("the menu on a person", () => PersonMenu.Built(__0, __result));
}

/// <summary>In between, the game translates every label. A mod's caption isn't in its tables, so the entries are added after that.</summary>
[HarmonyPatch(typeof(UserContextMenu), nameof(UserContextMenu.Show))]
internal static class PersonMenuShownPatch
{
    private static void Prefix(Il2CppSystem.Collections.Generic.IReadOnlyList<UserContextMenuItem> __3) =>
        Ui.Safely("the menu on a person", () => PersonMenu.Fill(__3?.Pointer ?? IntPtr.Zero));
}
