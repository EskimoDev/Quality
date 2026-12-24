using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.HomeGridTests;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>The edit mode of Home. The tests press, move and let go at points on the screen, and the real mouse is ignored meanwhile.</summary>
internal static class HomeEditorTests
{
    private const string Mod = "eskimodev.quality";
    private const string Organization = "game.organization", Today = "game.today", Results = "game.results", Ranking = "game.ranking";
    internal const float Slid = 0.4f; // Longer than the panels take to their places.

    private static string Card => IdOf(First);

    internal static void Register()
    {
        Tests.BuiltIn("home editor: off without an arranged Home", Mod, () => Arranged(Off), fresh: true);
        Tests.BuiltIn("home editor: panels change places", Mod, () => Edited(Swap), fresh: true);
        Tests.BuiltIn("home editor: on and off Home", Mod, () => Edited(OnAndOff), fresh: true);
        Tests.BuiltIn("home editor: sizes, undo and reset", Mod, () => Edited(Sizes), fresh: true);
        Tests.BuiltIn("home editor: a drag that is called off", Mod, () => Edited(CalledOff), fresh: true);
        Tests.BuiltIn("home editor: the second page", Mod, () => Edited(SecondPage), fresh: true);
        Tests.BuiltIn("home editor: one screen or columns that scroll", Mod, () => Edited(Switch), fresh: true);
        Tests.BuiltIn("home editor: a column that scrolls", Mod, () => Edited(ScrolledColumn), fresh: true);
        Tests.BuiltIn("home editor: holding a panel at the edge", Mod, () => Edited(HeldAtEdge), fresh: true);
        Tests.BuiltIn("home editor: the wheel turns the page during a drag", Mod, () => Edited(WheelInHand), fresh: true);
        Tests.BuiltIn("home editor: the bar takes the place of the next task", Mod, () => Edited(TopOfPage), fresh: true);
        Tests.BuiltIn("home editor: the edge turns the page", Mod, () => Edited(EdgeTurns), fresh: true);
        Tests.BuiltIn("home editor: the wheel scrolls during a drag", Mod, () => Edited(WheelScrolls), fresh: true);
        Tests.BuiltIn("home editor: called off on the other page", Mod, () => Edited(CalledOffAfterTurn), fresh: true);
        Tests.BuiltIn("home editor: clicks, keys and days", Mod, () => Edited(Blocked), fresh: true);
        Tests.BuiltIn("home editor: many cards", Mod, () => Edited(ManyCards), fresh: true);
    }

    private static int _drawn, _clicked;

    /// <summary>Opens the edit mode on the start layout, with one panel of the tests' own beside the game's.</summary>
    private static IEnumerable<Wait> Edited(Func<(float[] Middles, float Top), IEnumerable<Wait>> run) => Arranged(() => Open(run));

    internal static IEnumerable<Wait> Open(Func<(float[] Middles, float Top), IEnumerable<Wait>> run)
    {
        Set(Mod, "RankingGraphOpen", false); // So the game's own list has to be there.
        (_drawn, _clicked) = (0, 0);
        HomePanels.All.Clear(); // Arranged puts them back.
        AddTestPanel(First, draw: panel =>
        {
            _drawn++;
            panel.Button("Count this", () => _clicked++);
        });
        HomePanels.Refresh();
        var columns = Columns();
        try
        {
            HomeEditor.ReadsMouse = false;
            Turn(true, HomeGridTests.Start);
            yield return Wait.Pause(0.2f);
            foreach (var wait in Edit()) yield return wait;
            foreach (var wait in run(columns)) yield return wait;
        }
        finally
        {
            HomeEditor.Close();
            HomeEditor.ReadsMouse = true;
        }
    }

    private static IEnumerable<Wait> Edit()
    {
        HomePanels.Edit();
        yield return Wait.Pause(0.2f);
        Same(1, Named(HomeEditor.Name).Length, "edit modes on screen");
    }

    // Points on the screen.

    private static Vector2 OnScreen(Vector3 world)
    {
        var canvas = Home.GetComponentInParent<Canvas>().rootCanvas;
        return RectTransformUtility.WorldToScreenPoint(canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera, world);
    }

    private static Vector2 At(float x, float y) => OnScreen(HomeGrid.Layer!.TransformPoint(new Vector3(x, -y)));

    /// <summary>Where to press a panel that starts at a place, and where to let go so that it starts there.</summary>
    internal static Vector2 In(int column, int place) => At(HomeGrid.PlaceOf(column, place, 1).x + 150f, place * 200f + 80f);

    private static Vector2 Bar => At(300f, -60f);

    internal static Vector2 MiddleOf(RectTransform rect) => OnScreen(rect.TransformPoint(rect.rect.center));

    private static RectTransform CardOf(string id) => Named($"Card {id}").FirstOrDefault() ?? throw new TestFailed($"there is no card for {id}");

    internal static void Drag(Vector2 from, Vector2 to, bool letGo = true)
    {
        HomeEditor.Press(from);
        HomeEditor.Move((from + to) / 2f);
        HomeEditor.Move(to);
        Check(HomeEditor.IsDragging, "nothing was picked up");
        if (letGo) HomeEditor.Release(to);
    }

    /// <summary>A real click, which goes to whatever is in front.</summary>
    internal static void TapOn(RectTransform rect)
    {
        var at = MiddleOf(rect);
        Tap(at.x / Screen.width, 1f - at.y / Screen.height);
    }

    private static void TapHandle(string id, string part) =>
        TapOn(Named(part).FirstOrDefault(r => r.parent.name == $"Edit {id}") ?? throw new TestFailed($"{id} has no {part}"));

    private static void AtStart((float[] Middles, float Top) columns)
    {
        IsAt(columns, Organization, 0, 0, 2);
        IsAt(columns, "game.featured", 1, 0, 1);
        IsAt(columns, Today, 1, 1, 2);
        IsAt(columns, Results, 1, 3, 1);
        IsAt(columns, Ranking, 2, 0, 2);
    }

    private static bool HasButton() => Active<Button>().Any(b => IsSeen(b) && Caption(b).Equals("Edit Home", StringComparison.OrdinalIgnoreCase));

    // The tests.

    private static IEnumerable<Wait> Off()
    {
        yield return Wait.Pause(0.5f);
        Check(!HasButton(), "the button is there although Home isn't arranged");
        HomePanels.Edit();
        yield return Wait.Pause(0.2f);
        Same(0, Named(HomeEditor.Name).Length, "edit modes with the option off");

        Turn(true, HomeGridTests.Start);
        yield return Wait.Pause(0.8f);
        Check(HasButton(), "the button isn't there on an arranged Home");
    }

    private static IEnumerable<Wait> Swap((float[] Middles, float Top) columns)
    {
        var (organization, ranking) = (HomeGrid.Find(Organization), HomeGrid.Find(Ranking));
        Drag(In(0, 0), In(2, 0), letGo: false);
        yield return Wait.Pause(Slid);
        IsAt(columns, Ranking, 0, 0, 2); // It makes room before the other one is let go.
        HomeEditor.Release(In(2, 0));
        yield return Wait.Pause(Slid);
        Moved();
        Check(HomeGrid.Find(Organization) == organization && HomeGrid.Find(Ranking) == ranking, "a panel was drawn again although it only moved");

        HomeEditor.Close();
        Moved();
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        Moved();
        // Read again from what was saved.
        Turn(false);
        Turn(true);
        yield return Wait.Pause(0.2f);
        Moved();

        void Moved()
        {
            IsAt(columns, Organization, 2, 0, 2);
            IsAt(columns, Ranking, 0, 0, 2);
            IsAt(columns, Today, 1, 1, 2);
            IsIn(Home.orgRt, Organization);
            IsIn(Home.ranksScrollRect, Ranking);
        }
    }

    private static IEnumerable<Wait> OnAndOff((float[] Middles, float Top) columns)
    {
        Drag(MiddleOf(CardOf(Card)), In(0, 2));
        yield return Wait.Pause(Slid);
        IsAt(columns, Card, 0, 2, 2);
        IsAt(columns, Organization, 0, 0, 2);
        Same(0, Named($"Card {Card}").Length, "cards of a panel that is on Home");

        Drag(In(0, 2), Bar);
        yield return Wait.Pause(Slid);
        Check(HomeGrid.Find(Card) == null, "the panel is still on Home after a drop on the bar");
        CardOf(Card);

        // One of the game's own, which must live on without its place.
        Drag(In(0, 0), Bar);
        yield return Wait.Pause(Slid);
        Check(HomeGrid.Find(Organization) == null && !IsSeen(Home.orgRt), "Organization still shows after a drop on the bar");
        Drag(MiddleOf(CardOf(Organization)), In(0, 1));
        yield return Wait.Pause(Slid);
        IsAt(columns, Organization, 0, 1, 2);
        IsIn(Home.orgRt, Organization);

        TapHandle(Results, "Minus");
        yield return Wait.Pause(Slid);
        Check(HomeGrid.Find(Results) == null, "the minus didn't take the panel off Home");
        CardOf(Results);
    }

    private static IEnumerable<Wait> Sizes((float[] Middles, float Top) columns)
    {
        var today = HomeGrid.Find(Today);
        TapHandle(Ranking, "Size Large");
        yield return Wait.Pause(Slid);
        IsAt(columns, Ranking, 2, 0, 4);
        IsIn(Home.ranksScrollRect, Ranking);
        Check(HomeGrid.Find(Today) == today, "another panel was drawn again for a new size");
        TapHandle(Results, "Minus");
        Drag(In(0, 0), In(0, 2));
        yield return Wait.Pause(Slid);
        IsAt(columns, Organization, 0, 2, 2);

        TapOn(Named("Undo")[0]);
        yield return Wait.Pause(Slid);
        IsAt(columns, Organization, 0, 0, 2);
        Check(HomeGrid.Find(Results) == null, "one undo took back two moves");
        TapOn(Named("Undo")[0]);
        TapOn(Named("Undo")[0]);
        yield return Wait.Pause(Slid);
        AtStart(columns);
        TapOn(Named("Undo")[0]); // Nothing is left to take back.
        yield return Wait.Pause(Slid);
        AtStart(columns);

        Drag(In(0, 0), In(2, 0));
        TapOn(Named("Reset")[0]);
        yield return Wait.Pause(0.2f);
        Click("The layout to start with");
        yield return Wait.Pause(Slid);
        AtStart(columns);
        TapOn(Named("Undo")[0]);
        yield return Wait.Pause(Slid);
        IsAt(columns, Organization, 2, 0, 2);

        TapOn(Named("Reset")[0]);
        yield return Wait.Pause(0.2f);
        Click("The game's own page");
        yield return Wait.Pause(Slid);
        Same(0, Named(HomeEditor.Name).Length, "edit modes on the game's own page");
        Check(HomeGrid.Layer == null && IsSeen(Home.orgRt) && IsSeen(Home.ranksScrollRect), "the game's own page isn't back");
    }

    private static IEnumerable<Wait> CalledOff((float[] Middles, float Top) columns)
    {
        Drag(In(0, 0), In(2, 0), letGo: false);
        yield return Wait.Pause(Slid);
        HomeEditor.Cancel();
        yield return Wait.Pause(Slid);
        AtStart(columns);

        Drag(In(0, 0), In(2, 0), letGo: false);
        HomeEditor.Release(new Vector2(-5f, 100f));
        yield return Wait.Pause(Slid);
        AtStart(columns);

        // The page is filled again in the middle of it.
        Drag(In(0, 0), In(2, 0), letGo: false);
        HomePanels.Refresh();
        yield return Wait.Pause(Slid);
        Check(!HomeEditor.IsDragging, "the drag went on with a panel that is gone");
        Same(1, Named(HomeEditor.Name).Length, "edit modes after Home was filled again");
        AtStart(columns);
        IsIn(Home.orgRt, Organization);

        // Closed in the middle of it.
        Drag(In(0, 0), Bar, letGo: false);
        HomeEditor.Close();
        yield return Wait.Pause(0.2f);
        AtStart(columns);
        IsIn(Home.orgRt, Organization);
        Turn(false);
        Turn(true);
        yield return Wait.Pause(0.2f);
        AtStart(columns);
    }

    private static IEnumerable<Wait> SecondPage((float[] Middles, float Top) columns)
    {
        Same(2, Named("Dot").Length, "dots while editing");
        var dot = At(HomeGrid.Layer!.sizeDelta.x + 14f, 410f);
        Drag(In(1, 3), dot, letGo: false);
        yield return Wait.Pause(0.2f);
        Check(IsSeen(Home.ranksScrollRect), "the page turned at once");
        yield return Wait.Pause(0.7f);
        Check(!IsSeen(Home.ranksScrollRect), "the page didn't turn");
        HomeEditor.Move(In(0, 1));
        HomeEditor.Release(In(0, 1));
        yield return Wait.Pause(Slid);
        IsAt(columns, Results, 0, 1, 1);

        HomeEditor.Close();
        IsAt(columns, Results, 0, 1, 1);
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        Check(IsSeen(HomeGrid.Find(Organization)!), "Home didn't open on the first page");
        Named("Dot").OrderBy(d => d.position.y).First().GetComponent<Button>().onClick.Invoke();
        IsAt(columns, Results, 0, 1, 1);
    }

    private static IEnumerable<Wait> Switch((float[] Middles, float Top) columns)
    {
        Turn(true, $"game.organization=1/1/1/M, game.featured=1/2/1/S, game.today=1/2/2/M, game.ranking=1/3/1/M, {Card}=2/1/2/M, game.results=2/2/4/S");
        yield return Wait.Pause(Slid);
        TapOn(Named("Tab Columns scroll")[0]);
        yield return Wait.Pause(Slid);
        AllThere();
        Same(0, Named("Dot").Length, "dots beside columns that scroll");
        Same(3, Named("Free place").Length, "outlines below the columns");

        TapOn(Named("Undo")[0]);
        yield return Wait.Pause(Slid);
        IsAt(columns, Organization, 0, 0, 2);
        Same(2, Named("Dot").Length, "dots after the switch was taken back");
        HomeGrid.Shown = 1;
        yield return Wait.Pause(Slid);
        IsAt(columns, Card, 0, 1, 2);
        IsAt(columns, Results, 1, 3, 1);

        TapOn(Named("Tab Columns scroll")[0]);
        yield return Wait.Pause(Slid);
        AllThere();
        // Read again from what was saved.
        Turn(false);
        Turn(true);
        yield return Wait.Pause(0.2f);
        AllThere();
        Same(0, Named("Dot").Length, "dots after Home was arranged again");

        foreach (var wait in Edit()) yield return wait;
        TapOn(Named("Tab One screen")[0]);
        yield return Wait.Pause(Slid);
        AllThere(); // They all fit on the first page.
        Same(2, Named("Dot").Length, "dots while editing one screen");

        void AllThere()
        {
            AtStart(columns);
            IsAt(columns, Card, 0, 2, 2);
            IsIn(Home.orgRt, Organization);
            IsIn(Home.ranksScrollRect, Ranking);
        }
    }

    /// <summary>The left column gets seven places: Organization, the test's own panel, the results and today's matches.</summary>
    private static string Long => $"scroll, game.organization=1/1/1/M, {Card}=1/1/3/M, game.results=1/1/5/S, game.today=1/1/6/M, game.ranking=1/3/1/M";

    private static void ScrollToEnd()
    {
        for (var i = 0; i < 60; i++) HomeGrid.Turn(In(0, 1), -1f);
    }

    // The places below are those on the screen, so they show how far the column is scrolled too.
    private static IEnumerable<Wait> ScrolledColumn((float[] Middles, float Top) columns)
    {
        Turn(true, Long);
        yield return Wait.Pause(Slid);
        ScrollToEnd();
        yield return Wait.Pause(0.2f);
        IsAt(columns, Results, 0, 0, 1);
        IsAt(columns, Today, 0, 1, 2);
        IsAt(columns, Ranking, 2, 0, 2);
        EmptyAt(3);
        Check((MiddleOf(Named($"Edit {Today}")[0]) - MiddleOf(HomeGrid.Find(Today)!)).magnitude < 5f, "the outline didn't follow its panel");

        Drag(In(2, 0), In(0, 1)); // Between the two.
        yield return Wait.Pause(Slid);
        IsAt(columns, Results, 0, 0, 1);
        IsAt(columns, Ranking, 0, 1, 2);
        IsAt(columns, Today, 0, 3, 2);
        IsIn(Home.ranksScrollRect, Ranking);

        ScrollToEnd();
        yield return Wait.Pause(0.2f);
        EmptyAt(3);
        Drag(MiddleOf(CardOf("game.featured")), In(0, 3));
        yield return Wait.Pause(Slid);
        IsAt(columns, Today, 0, 1, 2);
        IsAt(columns, "game.featured", 0, 3, 1);

        TapHandle("game.featured", "Minus");
        yield return Wait.Pause(Slid);
        Check(HomeGrid.Find("game.featured") == null, "the minus in a scrolled column didn't take the panel off Home");
        TapOn(Named("Undo")[0]);
        yield return Wait.Pause(Slid);
        HomeEditor.Close();
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        IsAt(columns, Organization, 0, 0, 2);
        IsAt(columns, Card, 0, 2, 2);

        void EmptyAt(int place)
        {
            var middle = At(HomeGrid.PlaceOf(0, 0, 1).center.x, place * 200f + 97f);
            Check(Named("Free place").Any(r => (MiddleOf(r) - middle).magnitude < 5f), "there is no empty outline below the last panel");
        }
    }

    private static IEnumerable<Wait> HeldAtEdge((float[] Middles, float Top) columns)
    {
        Turn(true, Long);
        yield return Wait.Pause(Slid);
        var x = HomeGrid.PlaceOf(0, 0, 1).x + 150f;
        Drag(In(2, 0), At(x, 790f), letGo: false);
        yield return Wait.Pause(3f);
        HomeEditor.Release(At(x, 790f));
        yield return Wait.Pause(Slid);
        IsAt(columns, Ranking, 0, 1, 2); // The last one, with the empty place below it.

        Drag(In(0, 1), At(x, 10f), letGo: false);
        yield return Wait.Pause(3f);
        HomeEditor.Release(At(x, 10f));
        yield return Wait.Pause(Slid);
        IsAt(columns, Ranking, 0, 0, 2);
        IsAt(columns, Organization, 0, 2, 2);

        // With fixed places nothing scrolls, and the page only turns after half a second.
        Turn(true, HomeGridTests.Start);
        yield return Wait.Pause(Slid);
        Drag(In(0, 0), At(x, 790f), letGo: false);
        yield return Wait.Pause(0.2f);
        IsAt(columns, Ranking, 2, 0, 2);
        HomeEditor.Release(At(x, 790f));
        yield return Wait.Pause(Slid);
        IsAt(columns, Organization, 0, 2, 2);
    }

    /// <summary>The ranking stays on the first page in the tests that turn it.</summary>
    private static void OnPage(int number, string when)
    {
        Check(HomeEditor.IsDragging, $"the drag ended {when}");
        Same(number, IsSeen(Home.ranksScrollRect) ? 1 : 2, $"the page {when}");
    }

    private static IEnumerable<Wait> WheelInHand((float[] Middles, float Top) columns)
    {
        Drag(In(1, 3), Bar, letGo: false);
        HomeEditor.Wheel(Bar, -1f);
        OnPage(1, "after the wheel over the bar");
        HomeEditor.Move(In(0, 1));
        HomeEditor.Wheel(In(0, 1), -1f); // Draws the second page for the first time.
        OnPage(2, "after the wheel");
        HomeEditor.Wheel(In(0, 1), 1f);
        OnPage(2, "after the rest of the same turn");
        yield return Wait.Pause(Slid);
        HomeEditor.Wheel(In(0, 1), 1f);
        OnPage(1, "after the wheel back");
        yield return Wait.Pause(Slid);
        HomeEditor.Wheel(In(0, 1), -1f);
        HomeEditor.Release(In(0, 1));
        yield return Wait.Pause(Slid);
        IsAt(columns, Results, 0, 1, 1);
        Check(!IsSeen(Home.ranksScrollRect), "the page turned back after the panel was let go");

        // Held, but not moved yet.
        HomeEditor.Press(In(0, 1));
        HomeEditor.Wheel(In(0, 1), 1f);
        OnPage(1, "after the wheel with a panel that hasn't moved");
        HomeEditor.Release(In(0, 1));
        yield return Wait.Pause(Slid);
        IsAt(columns, Results, 0, 1, 1);
        IsAt(columns, Ranking, 2, 0, 2);
    }

    private static IEnumerable<Wait> TopOfPage((float[] Middles, float Top) columns)
    {
        var parts = new Component[] { Home.taskTxt, Home.activeTourneyHolder };
        Check(!parts.Any(IsSeen), "the next task or the tournaments show behind the bar");
        HomePanels.Refresh(); // Draws everything again, and the bar with it.
        yield return Wait.Pause(0.2f);
        Check(!parts.Any(IsSeen), "the next task or the tournaments show behind the bar after a change");
        HomeEditor.Close();
        yield return Wait.Pause(0.2f);
        Check(parts.All(IsSeen), "the next task or the tournaments didn't come back");
    }

    private static IEnumerable<Wait> EdgeTurns((float[] Middles, float Top) columns)
    {
        var x = HomeGrid.PlaceOf(0, 0, 1).x + 150f;
        var (top, title, bottom, below) = (At(x, 0f), At(x, 20f), At(x, 790f), At(x, 815f));
        Drag(In(1, 3), bottom, letGo: false);
        yield return Wait.Pause(0.3f);
        HomeEditor.Move(In(0, 1)); // Only passed through.
        yield return Wait.Pause(0.3f);
        HomeEditor.Move(bottom);
        yield return Wait.Pause(0.3f);
        OnPage(1, "before half a second at the bottom");
        yield return Wait.Pause(0.4f);
        OnPage(2, "after half a second at the bottom");

        HomeEditor.Wheel(bottom, 1f);
        OnPage(1, "after the wheel at the bottom");
        yield return Wait.Pause(0.8f);
        OnPage(1, "while the mouse stays at the bottom");
        HomeEditor.Move(In(0, 1));
        yield return Wait.Pause(0.1f);
        HomeEditor.Move(below);
        yield return Wait.Pause(0.8f);
        OnPage(2, "after the mouse came back, below the places");

        HomeEditor.Move(Bar);
        yield return Wait.Pause(0.8f);
        OnPage(2, "after holding the panel over the bar");
        HomeEditor.Move(title);
        yield return Wait.Pause(0.8f);
        OnPage(2, "while the panel is held over the first place by its title");
        HomeEditor.Move(top);
        yield return Wait.Pause(0.3f);
        OnPage(2, "before half a second at the top");
        yield return Wait.Pause(0.4f);
        OnPage(1, "after half a second at the top");
        HomeEditor.Release(In(2, 3));
        yield return Wait.Pause(Slid);
        IsAt(columns, Results, 2, 3, 1);
    }

    private static IEnumerable<Wait> WheelScrolls((float[] Middles, float Top) columns)
    {
        Turn(true, Long);
        yield return Wait.Pause(Slid);
        Drag(In(2, 0), In(0, 1), letGo: false);
        for (var i = 0; i < 60; i++) HomeEditor.Wheel(In(0, 1), -1f);
        yield return Wait.Pause(Slid);
        Check(HomeEditor.IsDragging, "the wheel ended the drag");
        HomeEditor.Release(In(0, 1));
        yield return Wait.Pause(Slid);
        IsAt(columns, Ranking, 0, 1, 2); // The last one, with the empty place below it.

        // Held, but not moved yet.
        HomeEditor.Press(In(0, 1));
        for (var i = 0; i < 60; i++) HomeEditor.Wheel(In(0, 1), 1f);
        HomeEditor.Release(In(0, 1));
        yield return Wait.Pause(Slid);
        IsAt(columns, Organization, 0, 0, 2);
        IsAt(columns, Ranking, 0, 2, 2);
    }

    private static IEnumerable<Wait> CalledOffAfterTurn((float[] Middles, float Top) columns)
    {
        foreach (var callOff in new Action[] { HomeEditor.Cancel, () => HomeEditor.Release(new Vector2(-5f, 100f)) })
        {
            Drag(In(0, 0), In(2, 1), letGo: false);
            HomeEditor.Wheel(In(2, 1), -1f);
            OnPage(2, "after the wheel");
            callOff();
            yield return Wait.Pause(Slid);
            AtStart(columns);
            IsIn(Home.orgRt, Organization);
        }

        // From the second page to the first. Escape also ends the edit mode.
        Turn(true, $"{HomeGridTests.Start}, {Card}=2/1/1/M");
        HomeGrid.Shown = 1;
        yield return Wait.Pause(Slid);
        Drag(In(0, 0), In(0, 2), letGo: false); // Free on the first page, so the ranking stays there.
        HomeEditor.Wheel(In(0, 2), 1f);
        OnPage(1, "after the wheel back");
        Hotkeys.Run(key => key == KeyCode.Escape);
        yield return Wait.Pause(Slid);
        Check(!HomeEditor.IsOpen, "Escape didn't end the edit mode");
        IsAt(columns, Card, 0, 0, 2);
        HomeGrid.Shown = 0;
        AtStart(columns);
    }

    private static IEnumerable<Wait> Blocked((float[] Middles, float Top) columns)
    {
        Drag(MiddleOf(CardOf(Card)), In(0, 2));
        yield return Wait.Pause(Slid);
        var button = HomeGrid.Find(Card)!.GetComponentsInChildren<Button>().First().GetComponent<RectTransform>();
        TapOn(button);
        Same(0, _clicked, "clicks that reached a panel while editing");
        Check(!Named(HomePanels.TabMark).Any(IsSeen), "the tabs of the ranking show while editing");

        var day = GlobalValues.CurrentDate.Ticks;
        CalendarController.Instance.ClickContinue(false);
        CalendarController.Instance.ClickContinue(true);
        yield return Wait.Pause(0.5f);
        Check(!CalendarController.Instance.IsDayInProgress && GlobalValues.CurrentDate.Ticks == day, "a day began while editing");

        Set(Mod, "Page hotkeys:Enabled", true);
        Set(Mod, "Page hotkeys:Mail", KeyCode.F2);
        Hotkeys.Run(key => key == KeyCode.F2);
        yield return Wait.Pause(0.4f);
        Same("home", GamePages.Current, "the page after a page hotkey while editing");

        Hotkeys.Run(key => key == KeyCode.Escape);
        yield return Wait.Pause(0.2f);
        Same("home", GamePages.Current, "the page after Escape");
        Same(0, Named(HomeEditor.Name).Length, "edit modes after Escape");
        Check(Named(HomePanels.TabMark).Any(IsSeen), "the tabs of the ranking aren't back");
        Same(0, Named("Dot").Length, "dots after editing, with an empty second page");
        TapOn(button);
        Same(1, _clicked, "clicks on the panel after editing");

        foreach (var wait in Edit()) yield return wait;
        TapOn(Named("Done")[0]);
        yield return Wait.Pause(0.2f);
        Same(0, Named(HomeEditor.Name).Length, "edit modes after Done");

        foreach (var wait in Edit()) yield return wait;
        Check(GamePages.Open("squad"), "another page can't be opened while editing");
        yield return PageReady("squad", 0.5f);
        Check(!HomeEditor.IsOpen, "the edit mode goes on behind another page");
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        Same(0, Named(HomeEditor.Name).Length, "edit modes after another page was open");
        IsAt(columns, Card, 0, 2, 2);

        // The same key and call do something now, so the checks above prove something.
        Hotkeys.Run(key => key == KeyCode.F2);
        yield return Wait.Pause(0.4f);
        Same("inbox", GamePages.Current, "the page after a page hotkey");
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        foreach (var wait in ComingUpTests.NextDay()) yield return wait;
        Check(GlobalValues.CurrentDate.Ticks > day, "no day passed after editing");
    }

    private static IEnumerable<Wait> ManyCards((float[] Middles, float Top) columns)
    {
        for (var i = 0; i < 14; i++) AddTestPanel($"Many {i}");
        HomePanels.Refresh();
        yield return Wait.Pause(0.2f);
        var drawn = _drawn;
        var last = CardOf(IdOf("Many 13"));
        var view = last.parent.parent.GetComponent<RectTransform>();
        Check(!IsInside(), "all cards fit, so this proves nothing");
        for (var i = 0; i < 20; i++) HomeEditor.Wheel(MiddleOf(view), -1f);
        Check(IsInside(), "the wheel didn't bring the last card into view");
        Drag(MiddleOf(last), In(2, 2));
        yield return Wait.Pause(Slid);
        IsAt(columns, IdOf("Many 13"), 2, 2, 2);
        Same(drawn, _drawn, "times another card was drawn");

        bool IsInside() => MiddleOf(last).x < OnScreen(view.TransformPoint(new Vector3(view.rect.xMax, 0f))).x;
    }
}
