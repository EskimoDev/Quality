using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Scouting has to draw its rows once for each change, and they have to be the right ones.</summary>
internal static class ScoutingOnceTests
{
    private const string Mod = "eskimodev.quality", Option = "FasterScouting";
    private static int _draws;

    internal static void Register()
    {
        // MemberScouting.Refresh asks for the scout's level once each time it draws the rows. Nothing else in the game does.
        new Harmony(Plugin.Id + ".scouting").Patch(AccessTools.Method(typeof(ScoutingRow), nameof(ScoutingRow.GetScoutAbilityLevel)),
            postfix: new HarmonyMethod(typeof(ScoutingOnceTests), nameof(Drew)));
        Tests.BuiltIn("native: scouting once for players", Mod, Players);
        Tests.BuiltIn("native: scouting once for staff", Mod, Staff);
        Tests.BuiltIn("native: scouting once in the tutorial", Mod, Tutorial);
    }

    private static void Drew() => _draws++;

    /// <summary>How often the game drew the rows of Scouting during this.</summary>
    internal static int Drawn(Action change)
    {
        var before = _draws;
        change();
        return _draws - before;
    }

    /// <summary>Clicks the column the list is sorted by, which turns the order around.</summary>
    internal static void ChangeOrder(StringTableHeaderController headers) =>
        headers.OnClickHeader(headers._headers.FirstOrDefault(h => h.OrderBy == headers.OrderBy) ?? headers._headers[0]);

    private static IEnumerable<Wait> Players()
    {
        foreach (var on in new[] { false, true })
        {
            foreach (var wait in Open(on)) yield return wait;
            var page = Active<PlayerScouting>()[0];
            var (pages, once) = (page._pagination, on ? 1 : 2);
            Check(page._searchedUsers.Count > pages.ItemsPerPage, "the list has only one page, so this proves nothing");
            var name = page._searchedUsers[0].Nick;
            try
            {
                Draws(page, once, "a new order", () => ChangeOrder(page._sortHeaders));
                Draws(page, 1, "the second page", () => pages.SetPage(1));
                Same(1, pages.CurrentPage, "the page after its button");
                Draws(page, once, "a new order on the second page", () => ChangeOrder(page._sortHeaders));
                Same(0, pages.CurrentPage, "the page after a new order");
                Draws(page, once, "a search", () => page._searchInput.OnInputSubmit(name));
                Check(page._searchedUsers.Count > 0, $"the search didn't find {name}");
                Draws(page, once, "a search for nobody", () => page._searchInput.OnInputSubmit("no such player"));
                Draws(page, once, "an empty search", () => page._searchInput.Clear());
                Draws(page, 1, "no change", () => page.Renew());
            }
            finally { page._searchInput.Clear(); }
        }
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> Staff()
    {
        foreach (var on in new[] { false, true })
        {
            foreach (var wait in Open(on)) yield return wait;
            var window = Active<ScoutingWindow>()[0];
            try
            {
                window.ShowStaffs();
                yield return Ready(() => Active<StaffScouting>().Length > 0, 0.5f);
                var page = Active<StaffScouting>()[0];
                Draws(page, on ? 1 : 2, "a new order", () => ChangeOrder(page._sortHeaders));
            }
            finally { window.ShowPlayer(); } // The window remembers its tab, and the other tests need the players.
        }
        GamePages.Open("home");
    }

    /// <summary>In the tutorial the list is a few chosen players, and the only drawing is the one that is left out elsewhere.</summary>
    private static IEnumerable<Wait> Tutorial()
    {
        var known = DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot().Select(p => p.Id).ToHashSet();
        SkipIf(!TutorialRoster.ScoutingExtras.Append(TutorialRoster.FreeAgent).All(known.Contains), "this career doesn't have the tutorial's players");
        foreach (var on in new[] { false, true })
        {
            foreach (var wait in Open(on)) yield return wait;
            var page = Active<PlayerScouting>()[0];
            var all = page._searchedUsers.Count;
            try
            {
                GlobalValues.IsTutorial = true;
                Draws(page, 1, "the tutorial's list", () => page.Renew());
                Check(page._searchedUsers.Count < all, "the list isn't the tutorial's, so this proves nothing");
            }
            finally
            {
                GlobalValues.IsTutorial = false;
                page.Renew();
            }
        }
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> Open(bool on)
    {
        SkipIf(GameCheck.PartsOff.Contains("faster Scouting"), "another mod changes the same thing");
        Set(Mod, "ScoutingPage", false); // This is about the game's own page.
        Set(Mod, Option, on);
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        GamePages.Open("scouting");
        yield return PageReady("scouting", 0.5f);
        Same("scouting", GamePages.Current, "the open page");
    }

    /// <summary>Makes a change, counts how often the rows were drawn, and compares them with the page's list.</summary>
    private static void Draws<T>(MemberScouting<T> page, int times, string what, Action change) where T : DataUser
    {
        Same(times, Drawn(change), $"times the rows were drawn for {what} with the option {(Speed.FasterScouting ? "on" : "off")}");
        var (users, pages, rows) = (page._searchedUsers, page._pagination, page._views.Snapshot());
        for (var i = 0; i < rows.Count; i++)
        {
            var at = pages.StartIndex + i;
            Same(i < pages.ItemsPerPage && at < users.Count ? users[at].Id : null, rows[i]._user?.Id, $"row {i + 1} after {what}");
        }
        Same(users.Count == 0, page._noResults.activeSelf, $"the note that nobody was found after {what}");
    }
}
