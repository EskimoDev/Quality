using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Home with fixed places. Positions are measured on screen, against the columns the game had before.</summary>
internal static class HomeGridTests
{
    private const string Mod = "eskimodev.quality";
    internal const string Start = "game.organization=1/1/1/M, game.featured=1/2/1/S, game.today=1/2/2/M, game.results=1/2/4/S, game.ranking=1/3/1/M";
    internal const string First ="Grid test one", Second = "Grid test two";

    private static ConfigEntry<bool> _on = null!;
    private static ConfigEntry<string> _layout = null!;

    internal static void Register()
    {
        Tests.BuiltIn("home grid: layouts as text", Mod, AsText);
        Tests.BuiltIn("home grid: random moves", Mod, RandomMoves);
        Tests.BuiltIn("home grid: every part is in its place", Mod, () => Arranged(InPlace), fresh: true);
        Tests.BuiltIn("home grid: invitations beside the matches of others", Mod, () => Arranged(Invited), fresh: true);
        Tests.BuiltIn("home grid: the game gets its page back", Mod, () => Arranged(GivenBack), fresh: true);
        Tests.BuiltIn("home grid: a saved layout with mistakes", Mod, () => Arranged(Mistakes), fresh: true);
        Tests.BuiltIn("home grid: two pages", Mod, () => Arranged(TwoPages), fresh: true);
        Tests.BuiltIn("home grid: columns that scroll", Mod, () => Arranged(ColumnsScroll), fresh: true);
        Tests.BuiltIn("home grid: the wheel over a list, columns", Mod, () => Arranged(WheelInColumn), fresh: true);
        Tests.BuiltIn("home grid: the wheel over a list, pages", Mod, () => Arranged(WheelOnPage), fresh: true);
        Tests.BuiltIn("home grid: panels from before",Mod, () => Arranged(FromBefore), fresh: true);
        Tests.BuiltIn("home grid: a panel fails", Mod, () => Arranged(OneFails), fresh: true);
    }

    internal static HomeWindow_rd2 Home => Active<HomeWindow_rd2>()[0];

    /// <summary>Arranges Home with settings of the tests' own, off at first, and puts back what was there.</summary>
    internal static IEnumerable<Wait> Arranged(Func<IEnumerable<Wait>> run)
    {
        var config = ConfigOf(Plugin.Id);
        _on = config.Bind("Home grid tests", "Arranged", false, "Only for the tests.");
        _layout = config.Bind("Home grid tests", "Layout", "", "Only for the tests.");
        var before = (HomePanels.Arranged, HomePanels.CarryOver);
        var panels = HomePanels.All.ToList();
        try
        {
            (_on.Value, _layout.Value) = (false, "");
            HomePanels.Arrange(Plugin.Id, () => _on.Value, () => _layout.Value, text => _layout.Value = text, Start, keepShown: false, turnOff: () => Turn(false));
            foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
            Check(HomeGrid.Layer == null && Named("QualityGrid").Length == 0, "Home is arranged with the option off");
            foreach (var wait in run()) yield return wait;
        }
        finally
        {
            // The panels of a test go first. One that fails would only log it again.
            HomePanels.All.Clear();
            HomePanels.All.AddRange(panels);
            _on.Value = false;
            HomePanels.Refresh();
            (HomePanels.Arranged, HomePanels.CarryOver) = before;
            HomePanels.Refresh();
        }
    }

    internal static void Turn(bool on, string? layout = null)
    {
        if (layout != null) _layout.Value = layout;
        _on.Value = on;
        HomePanels.Refresh();
    }

    internal static RectTransform[] Named(string name) => Active<RectTransform>().Where(r => r.name == name).ToArray();

    // What is seen.

    /// <summary>A box in the units of the page, whatever the resolution. The y goes down.</summary>
    internal static Rect On(RectTransform rect)
    {
        var page = Home.transform;
        var low = page.InverseTransformPoint(rect.TransformPoint(new Vector3(rect.rect.xMin, rect.rect.yMin)));
        var high = page.InverseTransformPoint(rect.TransformPoint(new Vector3(rect.rect.xMax, rect.rect.yMax)));
        return new Rect(low.x, -high.y, high.x - low.x, high.y - low.y);
    }

    internal static bool IsSeen(Component part) => part.gameObject.activeInHierarchy && GamePartsTests.IsSeen(part);

    private static string Title(RectTransform panel) => panel.GetChild(1).GetComponent<TMP_Text>().text;

    private static RectTransform Panel(string title) =>
        Named("QualityPanel").FirstOrDefault(r => Title(r) == title) ?? throw new TestFailed($"{title} isn't on Home");

    internal static void Near(float expected, float actual, string what) => Check(Mathf.Abs(expected - actual) <= 2f, $"{what} should be about {expected:0.0} but is {actual:0.0}");

    /// <summary>The middle of the game's three columns, and where the first place starts. Taken from the page as the game has it.</summary>
    internal static (float[] Middles, float Top) Columns()
    {
        var title = Home.ranksScrollRect.transform.parent.Find("titleHolder").GetComponent<RectTransform>();
        // Any box of the middle column will do. The holder itself may be off and was never laid out then.
        var column = Home.todayMatchesHolder.parent;
        var middle = Enumerable.Range(0, column.childCount).Select(i => column.GetChild(i).GetComponent<RectTransform>()).First(r => r.gameObject.activeSelf && r.rect.width >= 460f); // The game's boxes there are 470 wide.
        return (new[] { Home.orgRt, middle, Home.ranksScrollRect.GetComponent<RectTransform>() }.Select(r => On(r).center.x).ToArray(), On(title).center.y - 17f);
    }

    internal static void IsAt((float[] Middles, float Top) columns, string id, int column, int place, int size)
    {
        var panel = HomeGrid.Find(id) ?? throw new TestFailed($"{id} isn't drawn");
        Check(IsSeen(panel), $"{id} can't be seen");
        var at = On(panel);
        Near(columns.Middles[column], at.center.x, $"the middle of {id}");
        Near(columns.Top + place * 200f, at.yMin, $"the top of {id}");
        Near(size * 200f, at.height, $"the height of {id}");
    }

    internal static void IsIn(Component part, string id)
    {
        var (inner, outer) = (On(part.GetComponent<RectTransform>()), On(HomeGrid.Find(id)!));
        Check(IsSeen(part), $"{part.name} can't be seen");
        Check(inner.xMin >= outer.xMin - 2f && inner.xMax <= outer.xMax + 2f && inner.yMin >= outer.yMin - 2f, $"{part.name} at {inner} isn't in {id} at {outer}");
    }

    internal static void AllInPlace((float[] Middles, float Top) columns)
    {
        IsAt(columns, "game.organization", 0, 0, 2);
        IsAt(columns, "game.featured", 1, 0, 1);
        IsAt(columns, "game.today", 1, 1, 2);
        IsAt(columns, "game.results", 1, 3, 1);
        IsAt(columns, "game.ranking", 2, 0, 2);
        IsIn(Home.orgRt, "game.organization");
        IsIn(Home.ranksScrollRect, "game.ranking");
        Check(On(Home.ranksScrollRect.GetComponent<RectTransform>()).yMax <= On(HomeGrid.Find("game.ranking")!).yMax, "the ranking is higher than its place");
        Check(IsSeen(Home.taskTxt) && IsSeen(Home.activeTourneyHolder), "the next task or the tournaments are gone");
        Check(!IsSeen(Home.featuredMatch) && !IsSeen(Home.recentMatchesHolder) && !IsSeen(Home.todayMatchesHolder), "a part of the game's middle column shows through");
        Same(5, Named("QualityPanel").Count(IsSeen), "panels on Home");
    }

    private static IEnumerable<Wait> InPlace()
    {
        Set(Mod, "RankingGraphOpen", false); // So the game's own list has to be there.
        var columns = Columns();
        Turn(true);
        yield return Wait.Pause(0.2f);
        AllInPlace(columns);
        Check(Home.bgContoller._featuredLights.All(light => light == null || !light.isActiveAndEnabled || light.intensity < 0.01f), "the lights of the featured match are on");

        var panel = HomeGrid.Find("game.ranking")!;
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        AllInPlace(columns);
        Check(HomeGrid.Find("game.ranking") == panel, "the panels were drawn again although nothing changed");

        foreach (var wait in ComingUpTests.NextDay()) yield return wait;
        AllInPlace(columns);
    }

    // The game's own page.

    private static (string Name, RectTransform Rect)[] TheirParts() => new[]
    {
        ("Organization", Home.orgRt), ("the title of key events", Home.eventsTitleRt), ("key events", Home.eventsRt), ("the ranking", Home.ranksScrollRect.GetComponent<RectTransform>()),
        ("the title of practice matches", Home.skrimsTitle.GetComponent<RectTransform>()), ("practice matches", Home.skrimsHolder),
        ("the title of tournaments", Home.upcomingTourneysTitle.GetComponent<RectTransform>()), ("tournaments", Home.upcomingTourneysHolder),
    };

    private static string[] Look() => TheirParts().Select(p =>
    {
        LayoutRebuilder.ForceRebuildLayoutImmediate(p.Rect.parent.GetComponent<RectTransform>());
        return $"{p.Name}: in {p.Rect.parent.GetInstanceID()} at {p.Rect.GetSiblingIndex()}, anchors {p.Rect.anchorMin} {p.Rect.anchorMax}, pivot {p.Rect.pivot}, "
            + $"position {p.Rect.anchoredPosition}, size {p.Rect.sizeDelta}, {(IsSeen(p.Rect) ? "seen" : "not seen")}";
    }).ToArray();

    private static void SameLook(string[] before) => Same(string.Join("\n", before), string.Join("\n", Look()), "the game's parts");

    private static IEnumerable<Wait> GivenBack()
    {
        // Without panels of ours, so that only the game's parts count.
        Set(Mod, "Home:Enabled", false);
        yield return Wait.Pause(0.2f);
        var before = Look();
        HomePanels.Refresh();
        SameLook(before);

        Turn(true);
        yield return Wait.Pause(0.2f);
        Check(Home.orgRt.IsChildOf(HomeGrid.Layer), "Organization didn't move, so this proves nothing");
        Turn(false);
        yield return Wait.Pause(0.2f);
        SameLook(before);
        Check(HomeGrid.Layer == null && Named("QualityGrid").Length == 0, "the grid stayed");

        // Switched off while another page is open.
        Turn(true);
        GamePages.Open("squad");
        yield return PageReady("squad", 0.5f);
        Turn(false);
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        SameLook(before);

        // After a day the game has other lines and matches, so its own page of that day is what counts.
        Turn(true);
        foreach (var wait in ComingUpTests.NextDay()) yield return wait;
        Turn(false);
        yield return Wait.Pause(0.2f);
        var after = Look();
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        SameLook(after);
        for (var i = 0; i < before.Length; i++)
        {
            // The parent, the order and the anchors are the same on every day.
            Same(before[i][..before[i].IndexOf(", position")], after[i][..after[i].IndexOf(", position")], "a part of the game after a day");
        }
    }

    // Layouts.

    internal static void AddTestPanel(string title, Func<bool>? isShown = null, Action<Panel>? draw = null) =>
        HomePanels.Add(Plugin.Id, title, HomeColumn.Left, isShown ?? (() => true), draw ?? (panel => panel.Note("Here")));

    internal static string IdOf(string title) => $"{Plugin.Id}.{title}";

    private static IEnumerable<Wait> Mistakes()
    {
        AddTestPanel(First);
        var columns = Columns();
        Turn(true, $"game.organization=1/1/1/M, gone.mod.panel=1/1/3/S, game.ranking=9/9/x, nonsense, {IdOf(First)}=1/2/1/M, game.results=1/2/2/S");
        yield return Wait.Pause(0.2f);
        IsAt(columns, "game.organization", 0, 0, 2);
        IsAt(columns, IdOf(First), 1, 0, 2);
        Check(IsSeen(Panel(First)), "the panel after the broken line can't be seen");
        Same(2, Named("QualityPanel").Count(IsSeen), "panels on Home");
        Check(!IsSeen(Home.ranksScrollRect), "the ranking is there although its line is broken");
    }

    private static IEnumerable<Wait> Invited()
    {
        Turn(true);
        yield return Wait.Pause(0.2f);
        var matches = Named("Match").Count(IsSeen);
        Check(matches > 0, "other teams should play on this day");
        Check(!IsSeen(Home.skrimsHolder), "there are invitations already");
        try
        {
            // The game switches this on for a day without a match or training of our own.
            Home.skrimsHolder.gameObject.SetActive(true);
            HomePanels.Refresh();
            yield return Wait.Pause(0.2f);
            Check(IsSeen(Home.skrimsHolder) && Home.skrimsHolder.IsChildOf(HomeGrid.Find(HomeGrid.Today)!), "the invitations aren't in the panel of today's matches");
            Same(matches, Named("Match").Count(IsSeen), "matches below the invitations");
            var highest = Named("Match").Where(IsSeen).Min(match => On(match).yMin);
            Check(On(Home.skrimsHolder).yMax <= highest, "the matches start before the invitations end");
        }
        finally { Home.skrimsHolder.gameObject.SetActive(false); }
    }

    private static IEnumerable<Wait> TwoPages()
    {
        var drawn = 0;
        AddTestPanel(Second, draw: panel => { drawn++; panel.Note("Here"); });
        var columns = Columns();
        Turn(true, Start);
        Check(Named("Dot").Length == 0, "there are dots with one page");

        Turn(true, $"{Start}, {IdOf(Second)}=2/1/2/M");
        Same(2, Named("Dot").Length, "dots");
        Same(0, drawn, "times the panel was drawn before its page is shown");
        Named("Dot").OrderByDescending(d => d.position.y).Last().GetComponent<Button>().onClick.Invoke();
        Same(1, drawn, "times the panel was drawn");
        Check(IsSeen(Panel(Second)), "the panel of the second page can't be seen");
        Near(columns.Top + 200f, On(Panel(Second)).yMin, "the top of the panel on the second page");
        Check(!IsSeen(Home.orgRt), "Organization shows on the second page");

        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        Same(0, HomeGrid.Shown, "the page after coming back");
        Check(IsSeen(Home.orgRt), "Organization isn't back on the first page");
        Check(!Named("QualityPanel").Any(p => Title(p) == Second), "the second page still shows");
    }

    private static IEnumerable<Wait> ColumnsScroll()
    {
        var drawn = 0;
        for (var i = 0; i < 3; i++) AddTestPanel($"Filler {i}");
        AddTestPanel(Second, draw: panel => { drawn++; panel.Note("Here"); });
        var columns = Columns();
        Turn(true, $"scroll, game.organization=1/1/1/M, {IdOf("Filler 0")}=1/1/3/M, {IdOf("Filler 1")}=1/1/5/M, {IdOf("Filler 2")}=1/1/7/M, {IdOf(Second)}=1/1/9/M, game.ranking=1/3/1/M");
        yield return Wait.Pause(0.2f);
        AtTop();
        Same(0, Named("Dot").Length, "dots beside columns that scroll");
        Same(0, drawn, "times the panel far below was drawn at once");
        Same(1, Named("Scrollbar").Count(r => r.parent.name == "Column"), "scroll bars beside the columns, of which one is long");

        var filler = HomeEditorTests.MiddleOf(HomeGrid.Find(IdOf("Filler 0"))!);
        for (var i = 0; i < 60; i++) HomeGrid.Turn(filler, -1f);
        yield return Wait.Pause(0.2f);
        AtEnd();
        Same(1, drawn, "times the last panel was drawn");
        IsAt(columns, "game.ranking", 2, 0, 2); // The other columns stay.

        HomePanels.Refresh();
        yield return Wait.Pause(0.2f);
        Same(2, drawn, "times the last panel was drawn after a refresh");
        AtEnd();

        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        AtTop();

        void AtTop()
        {
            IsAt(columns, "game.organization", 0, 0, 2);
            IsAt(columns, IdOf("Filler 0"), 0, 2, 2);
            IsAt(columns, "game.ranking", 2, 0, 2);
            IsIn(Home.orgRt, "game.organization");
        }
        void AtEnd() => IsAt(columns, IdOf(Second), 0, 2, 2); // Its lower edge is at that of the places.
    }

    /// <summary>A panel with a list that is longer than its place.</summary>
    private static void AddLongPanel() => AddTestPanel(Second, draw: panel => { for (var i = 0; i < 40; i++) panel.Note("A long panel"); });

    private static bool IsAtEnd(ScrollRect list) => list.verticalNormalizedPosition < 0.001f;

    private static void TurnToEnd(ScrollRect list, Vector2 mouse)
    {
        HomeGrid.Turn(mouse, -1f);
        Check(list.verticalNormalizedPosition is > 0.001f and < 0.999f, "the wheel didn't move the list by a step");
        for (var i = 0; i < 200 && !IsAtEnd(list); i++) HomeGrid.Turn(mouse, -1f);
        Check(IsAtEnd(list), "the wheel didn't bring the list to its end");
    }

    private static IEnumerable<Wait> WheelInColumn()
    {
        AddLongPanel();
        AddTestPanel(First);
        AddTestPanel("Filler");
        var columns = Columns();
        Turn(true, $"scroll, {IdOf(Second)}=1/1/1/M, {IdOf(First)}=1/1/3/M, {IdOf("Filler")}=1/1/5/M");
        yield return Wait.Pause(0.2f);
        var list = Panel(Second).GetComponentInChildren<ScrollRect>();
        var mouse = HomeEditorTests.MiddleOf(list.viewport);
        TurnToEnd(list, mouse);
        IsAt(columns, IdOf(Second), 0, 0, 2); // The column waited for the list.

        HomeGrid.Turn(mouse, -1f);
        var top = On(Panel(Second)).yMin;
        Check(top < columns.Top - 10f, "the column is stuck on a list that is at its end");
        HomeGrid.Turn(mouse, 1f);
        Check(!IsAtEnd(list), "the list doesn't go back up");
        Near(top, On(Panel(Second)).yMin, "the top of the panel while its list goes back up");
    }

    private static IEnumerable<Wait> WheelOnPage()
    {
        AddLongPanel();
        AddTestPanel(First);
        Turn(true, $"{IdOf(Second)}=1/1/1/M, {IdOf(First)}=2/1/1/M");
        yield return Wait.Pause(0.4f);
        var list = Panel(Second).GetComponentInChildren<ScrollRect>();
        var mouse = HomeEditorTests.MiddleOf(list.viewport);
        TurnToEnd(list, mouse);
        HomeGrid.Turn(mouse, -1f);
        Check(IsSeen(Panel(Second)), "the end of a turn that moved a list turned the page");
        yield return Wait.Pause(0.4f);
        HomeGrid.Turn(mouse, -1f);
        Check(IsSeen(Panel(First)) && !Named("QualityPanel").Any(p => Title(p) == Second), "a new turn over a list at its end didn't turn the page");
    }

    private static IEnumerable<Wait> FromBefore()
    {
        Set(Mod, "Home:Enabled", false); // Quality's own panels could fill the second page.
        var shown = true;
        AddTestPanel(First, () => shown);
        HomePanels.CarryOver = true;
        Turn(true, "");
        HomeGrid.Shown = 1;
        Check(IsSeen(Panel(First)), "a panel that was on isn't on the second page");
        Same("", _layout.Value, "the saved layout"); // Only the player's changes are kept.

        shown = false;
        HomePanels.Refresh();
        Check(!Named("QualityPanel").Any(p => Title(p) == First), "a panel that is off is on the second page");

        HomeGrid.Shown = 0;
        HomeGrid.Change(HomeGrid.Layout.Without("game.results").AddFree(IdOf(First), 1));
        yield return Wait.Pause(0.2f);
        Check(IsSeen(Panel(First)), "the panel isn't there after a change by the player");
        Check(HomeGrid.Find("game.results") == null, "a panel that was taken off is still there");
        Turn(false);
        Turn(true);
        Check(IsSeen(Panel(First)), "the change by the player wasn't kept");
    }

    private static IEnumerable<Wait> OneFails()
    {
        AddTestPanel(First, draw: _ => throw new InvalidOperationException("on purpose"));
        AddTestPanel(Second, draw: panel => { for (var i = 0; i < 40; i++) panel.Note("A long panel"); });
        Turn(true, $"{IdOf(First)}=1/1/1/M, {IdOf(Second)}=1/2/1/M, game.organization=1/3/1/M");
        yield return Wait.Pause(0.2f);
        Check(Errors.Take().Any(e => e.Contains("on purpose")), "the log doesn't say which panel failed"); // Also keeps this one from failing the test.
        Check(Panel(First).GetComponentsInChildren<TMP_Text>().Any(t => t.text.Contains("could not be drawn")), "the panel doesn't say that it failed");
        IsIn(Home.orgRt, "game.organization");
        var list = Panel(Second).GetComponentInChildren<ScrollRect>();
        Check(list != null && list.content.rect.height > list.viewport.rect.height, "a panel that is too high doesn't scroll");
        Check(On(list!.viewport).yMax <= On(Panel(Second)).yMax, "a panel that is too high leaves its place");
    }

    // The rules for places, which need no page.

    private static IEnumerable<Wait> AsText()
    {
        Same(Start, HomeLayout.Parse(Start).ToString(), "the layout there and back");
        Same("", HomeLayout.Parse("").ToString(), "an empty layout");
        Same("", HomeLayout.Parse("none").ToString(), "a Home without panels");
        Same("a=1/1/1/M, d=2/3/4/S", HomeLayout.Parse("a=1/1/1/M, b=1/1/2/S, a=1/2/1/S, c=1/1/4/L, =1/1/1/S, e=3/1/1/S, f=1/1/1/X, g, d=2/3/4/S").ToString(), "a layout with mistakes");
        yield break;
    }

    private static IEnumerable<Wait> RandomMoves()
    {
        var random = new System.Random(26);
        var sizes = new[] { 1, 2, 4 };
        for (var round = 0; round < 300; round++)
        {
            var layout = HomeLayout.Parse(Start);
            var history = new List<string> { layout.ToString() };
            for (var move = 0; move < 40; move++)
            {
                var before = layout;
                var isOld = random.Next(4) > 0 && before.Spots.Count > 0;
                var id = isOld ? before.Spots[random.Next(before.Spots.Count)].Id : $"panel{random.Next(12)}";
                var size = sizes[random.Next(3)];
                switch (random.Next(4))
                {
                    case 0: layout = before.Resize(id, size); break;
                    case 1 when before.Find(id) == null: layout = before.AddFree(id, size); break;
                    default: layout = before.Drop(id, random.Next(HomeLayout.Pages), random.Next(HomeLayout.Columns), random.Next(HomeLayout.Places), size); break;
                }
                history.Add(layout.ToString());

                var taken = new HashSet<(int, int, int)>();
                foreach (var spot in layout.Spots)
                    for (var place = spot.Place; place < spot.Place + spot.Size; place++)
                        Check(place is >= 0 and < HomeLayout.Places && taken.Add((spot.Page, spot.Column, place)), $"{spot.Id} is over another panel or outside: {string.Join(" > ", history.TakeLast(2))}");
                Same(layout.Spots.Count, layout.Spots.Select(s => s.Id).Distinct().Count(), "different panels");
                foreach (var lost in before.Spots.Where(s => layout.Find(s.Id) == null))
                    Check(!HasRoom(lost, taken), $"{lost.Id} got lost although there is room: {string.Join(" > ", history.TakeLast(2))}");
            }
        }
        yield break;

        // A panel that has to go looks from its own page on, so a free place on the page before doesn't count.
        static bool HasRoom(HomeSpot lost, HashSet<(int, int, int)> taken) =>
            Enumerable.Range(lost.Page, HomeLayout.Pages - lost.Page).Any(page => Enumerable.Range(0, HomeLayout.Columns).Any(column =>
                Enumerable.Range(0, HomeLayout.Places - lost.Size + 1).Any(start => Enumerable.Range(start, lost.Size).All(place => !taken.Contains((page, column, place))))));
    }
}
