using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Entries of mods in the menu on a player or staff member. The game builds and draws the menu, as after a right-click.</summary>
internal static class PersonMenuTests
{
    private const string Mod = "eskimodev.quality", Caption = "Test star";
    private const int Extra = 8;
    private const float RowHeight = 30f;

    private static Func<DataUser, bool>? _shown;
    private static string? _reason;
    private static bool _many, _broken, _failsOnClick;

    internal static void Register()
    {
        // The entries stay away until a test asks for them.
        PersonMenu.Add(Plugin.Id, "Test broken", _ => { }, _ => _broken ? throw new InvalidOperationException("broken on purpose, when shown") : false);
        PersonMenu.Add(Plugin.Id, "Test broken reason", _ => { }, _ => _broken, _ => throw new InvalidOperationException("broken on purpose, when asked why not"));
        PersonMenu.Add(Plugin.Id, Caption, Star, person => _shown?.Invoke(person) == true, _ => _reason);
        for (var i = 1; i <= Extra; i++) PersonMenu.Add(Plugin.Id, $"Test row {i}", _ => { }, _ => _many);

        Test("the right people, and the right person", RightPerson);
        Test("greyed out with its reason", GreyedOut);
        Test("a broken entry is left out", Broken);
        Test("in the order of the mods", InOrder);
        Test("stays on the screen with more rows", OnScreen);
        Test("Career opens the player's career", Career);
        Test("Contracts opens with the person ticked", Contracts, fresh: true);
    }

    private static void Test(string name, Func<IEnumerable<Wait>> run, bool fresh = false)
    {
        Tests.BuiltIn($"person menu: {name}", Mod, Run, fresh);

        IEnumerable<Wait> Run()
        {
            try { foreach (var wait in run()) yield return wait; }
            finally
            {
                UserContextMenu.Hide();
                ModMenu.Close();
                (_shown, _reason, _many, _broken, _failsOnClick) = (null, null, false, false, false);
            }
        }
    }

    private static void Star(DataUser person)
    {
        if (_failsOnClick) throw new InvalidOperationException("broken on purpose, when clicked");
        DataSavedUsers.Toggle(person);
    }

    private static DataPlayer Own() => GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().First();
    private static DataStaff Staff() => GlobalValues.DataTeam.GetAllStaffs().Snapshot().First();
    private static DataPlayer Rival() => Experiments.Players().First(p => !string.IsNullOrEmpty(p.TeamId) && !DataTeam.IsOwnedByUser(p.TeamId));

    private static void Open(DataUser person, float x = 0.5f, float y = 0.5f)
    {
        Check(Overlay.HasFont(), "the game's font isn't there yet");
        UserContextMenuBuilder.ShowFor(person, new Vector2(x * Screen.width, y * Screen.height), Ui.Font, null);
        Check(UserContextMenu.IsOpen, "the game's menu didn't open");
    }

    private static List<UserContextMenu.Row> Rows() => UserContextMenu._rows.Snapshot().Where(r => r.Go.activeSelf).ToList();
    private static int Place(string caption) => Rows().FindIndex(r => r.Label.text == caption);
    private static UserContextMenu.Row Row(string caption) => Rows().FirstOrDefault(r => r.Label.text == caption) ?? throw new TestFailed($"{caption} isn't in the menu");

    private static IEnumerable<Wait> RightPerson()
    {
        var (player, staff, rival) = (Own(), Staff(), Rival());
        Open(player);
        Same(-1, Place(Caption), "place of an entry that isn't shown");

        foreach (var person in new DataUser[] { player, staff, rival })
        {
            _shown = p => p.Id == person.Id;
            var others = new DataUser[] { player, staff, rival }.Where(p => p.Id != person.Id).ToList();
            foreach (var other in others)
            {
                Open(other);
                Same(-1, Place(Caption), "place of an entry for someone else");
            }

            var own = UserContextMenuBuilder.BuildItems(person).Count;
            Open(person);
            Check(Place(Caption) >= own, $"the entry is at {Place(Caption)}, among the game's own {own}");
            var before = others.Select(DataSavedUsers.IsSaved).ToList();
            var saved = DataSavedUsers.IsSaved(person);
            Row(Caption).Button.onClick.Invoke();
            try
            {
                Same(!saved, DataSavedUsers.IsSaved(person), "whether the person is starred after the click");
                Check(before.SequenceEqual(others.Select(DataSavedUsers.IsSaved)), "the click starred someone else");
                Check(!UserContextMenu.IsOpen, "the menu stayed open after the click");
            }
            finally { if (DataSavedUsers.IsSaved(person) != saved) DataSavedUsers.Toggle(person); }
        }
        yield break;
    }

    private static IEnumerable<Wait> GreyedOut()
    {
        var player = Own();
        var saved = DataSavedUsers.IsSaved(player);
        _shown = _ => true;
        _reason = "Not today";
        Open(player);
        var row = Row(Caption);
        Check(!row.Button.interactable, "the entry can be clicked");
        Same("Not today", row.Hover.Hint, "the reason under the mouse");
        row.Button.onClick.Invoke();
        Same(saved, DataSavedUsers.IsSaved(player), "whether the player is starred after a click on a grey entry");

        _reason = null;
        Open(player);
        Check(Row(Caption).Button.interactable && string.IsNullOrEmpty(Row(Caption).Hover.Hint), "the entry stayed grey");
        yield break;
    }

    private static IEnumerable<Wait> Broken()
    {
        var player = Own();
        _shown = _ => true;
        Open(player);
        var whole = Rows().Count;

        _broken = true;
        Open(player);
        Same(whole, Rows().Count, "rows with two broken entries");
        Same((-1, -1), (Place("Test broken"), Place("Test broken reason")), "places of the broken entries");
        Same(2, Errors.Take().Count, "errors logged"); // Also keeps these from failing the test.

        _failsOnClick = true;
        Row(Caption).Button.onClick.Invoke();
        Check(!UserContextMenu.IsOpen, "the menu stayed open after a click that failed");
        Same(1, Errors.Take().Count, "errors logged for the click");
        yield break;
    }

    private static IEnumerable<Wait> InOrder()
    {
        var player = Own();
        _shown = _ => true;
        foreach (var first in new[] { Mod, Plugin.Id })
        {
            Set(QualityLib.Plugin.Id, "Order", $"{first}, {(first == Mod ? Plugin.Id : Mod)}");
            Open(player);
            Check(Place("Career") >= 0 && Place(Caption) >= 0, "an entry is missing");
            Same(first == Mod, Place("Career") < Place(Caption), $"whether Quality comes first with {first} on top");
        }
        yield break;
    }

    private static IEnumerable<Wait> OnScreen()
    {
        var player = Own();
        Open(player);
        var before = UserContextMenu._containerRT.rect.height;
        _many = true;
        foreach (var x in new[] { 0f, 0.5f, 1f })
            foreach (var y in new[] { 0f, 0.5f, 1f })
            {
                Open(player, x, y);
                var (menu, area) = (UserContextMenu._containerRT, UserContextMenu._rootRT.rect);
                var (at, size) = (menu.anchoredPosition, menu.rect.size); // The top left corner, from the middle of the screen.
                Check(Mathf.Abs(size.y - before - Extra * RowHeight) < 1f, $"the menu grew by {size.y - before} for {Extra} more rows");
                var last = Rows()[^1].Go.GetComponent<RectTransform>();
                Check(last.anchoredPosition.y - last.rect.height >= -size.y - 1f, "the last row is outside the menu");
                Check(at.x >= -area.width / 2f - 1f && at.x + size.x <= area.width / 2f + 1f && at.y <= area.height / 2f + 1f && at.y - size.y >= -area.height / 2f - 1f,
                    $"opened at {x}, {y} the menu is partly off the screen: {size} at {at} in {area.size}");
            }
        yield break;
    }

    private static IEnumerable<Wait> Career()
    {
        const string page = "eskimodev.quality.player-career";
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        foreach (var player in new[] { Rival(), Own() })
        {
            Open(player);
            Row("Career").Button.onClick.Invoke();
            yield return Wait.Until(() => GamePages.Current == page && MainWindows._instance._nameWindow.text.Contains(player.Nick), $"the career of {player.Nick}", 5f);
        }
        Open(Staff());
        Same(-1, Place("Career"), "place of Career for a staff member");
        Set(Mod, "PlayerCareer", false);
        Open(Own());
        Same(-1, Place("Career"), "place of Career with the option off");
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> Contracts()
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        Open(Rival());
        Same(-1, Place("Contracts"), "place of Contracts for someone at another club");

        var free = (ContractRenewals.Read() ?? throw new TestFailed("could not read the test club")).Members.Where(m => m.Blocked == null && m.Wage > 0).ToList();
        var player = free.First(m => m.Group == ContractRenewals.Group.MainTeam);
        var staff = free.First(m => m.Group == ContractRenewals.Group.Staff);
        foreach (var person in new DataUser[] { DataPlayers.Get(player.Id), DataStaffs.Get(staff.Id) })
        {
            var offers = DataOffers.ContractOffers.Count;
            Open(person);
            Row("Contracts").Button.onClick.Invoke();
            Check(ModMenu.IsOpen, "the Contracts window didn't open");
            Same(offers, DataOffers.ContractOffers.Count, "offers after only opening the window");
            yield return Wait.Pause(0f);
            Press("Send offers");
            // Who was ticked shows in who gets an offer.
            Same(offers + 1, DataOffers.ContractOffers.Count, "offers after sending");
            Same(person.Id, DataOffers.ContractOffers[offers].UserId, "who got the offer");
            ModMenu.Close();

            Open(person);
            Check(!Row("Contracts").Button.interactable, "Contracts can be used for someone already in talks");
            Same("Already in talks", Row("Contracts").Hover.Hint, "the reason under the mouse");
        }
    }
}
