using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.HomeGridTests;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>
/// Another shape of screen while a page is open. The tests make only the page larger for a moment, as the game does then. The real resolution
/// and full screen stay, because all copies of the game share those settings.
/// </summary>
internal static class HomeResizeTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Tests.BuiltIn("home resize: the panels follow the columns", Mod, () => Arranged(Follow), fresh: true);
        Tests.BuiltIn("home resize: while Home is edited", Mod, () => Arranged(WhileEdited), fresh: true);
        Tests.BuiltIn("home resize: the game's own page", Mod, () => Arranged(TheirPage), fresh: true);
        Tests.BuiltIn("home resize: other pages", Mod, OtherPages);
    }

    private static RectTransform Page => Home.GetComponent<RectTransform>();

    /// <summary>Runs something while a page is larger.</summary>
    private static IEnumerable<Wait> Larger(RectTransform page, Func<IEnumerable<Wait>> run)
    {
        var (size, before) = (page.sizeDelta, page.rect.size);
        try
        {
            page.sizeDelta = size + new Vector2(400f, 200f);
            yield return Wait.Pause(0.3f);
            Check(page.rect.width > before.x + 390f && page.rect.height > before.y + 190f, "the page didn't get larger, so this proves nothing");
            foreach (var wait in run()) yield return wait;
        }
        finally { if (page != null) page.sizeDelta = size; }
        yield return Wait.Pause(0.3f);
    }

    // The game's columns on its own page, before Home is arranged.
    private static (float[] Middles, float Top) _normal, _large;

    private static IEnumerable<Wait> Measure()
    {
        Set(Mod, "RankingGraphOpen", false); // So the game's own list has to be there.
        yield return Wait.Pause(0.2f);
        _normal = Columns();
        var corner = Corner();
        foreach (var wait in Larger(Page, MeasureLarge)) yield return wait;

        IEnumerable<Wait> MeasureLarge()
        {
            _large = Columns();
            // A layer that nobody moves keeps its distance to the corner of the page.
            var moved = Corner() - corner;
            SkipIf(Mathf.Abs(_large.Top - _normal.Top - moved.y) < 10f && _large.Middles.Zip(_normal.Middles, (large, normal) => Mathf.Abs(large - normal - moved.x)).All(by => by < 10f),
                "the game's columns keep their distance to the corner of the page, so nothing can get out of place");
            yield break;
        }

        static Vector2 Corner() => new(Page.rect.xMin, -Page.rect.yMax);
    }

    private static IEnumerable<Wait> Follow()
    {
        foreach (var wait in Measure()) yield return wait;
        Turn(true, Start);
        yield return Wait.Pause(0.2f);
        AllInPlace(_normal);
        foreach (var wait in Larger(Page, InLarge)) yield return wait;
        AllInPlace(_normal);

        var panel = HomeGrid.Find(HomeGrid.Ranking);
        yield return Wait.Pause(0.3f);
        Check(HomeGrid.Find(HomeGrid.Ranking) == panel, "the panels are drawn again although the size stays the same");

        static IEnumerable<Wait> InLarge()
        {
            AllInPlace(_large);
            yield break;
        }
    }

    private static IEnumerable<Wait> WhileEdited()
    {
        foreach (var wait in Measure()) yield return wait;
        foreach (var wait in HomeEditorTests.Open(_ => Edited())) yield return wait;
    }

    private static IEnumerable<Wait> Edited()
    {
        HomeEditorTests.Drag(HomeEditorTests.In(0, 0), HomeEditorTests.In(2, 0));
        yield return Wait.Pause(HomeEditorTests.Slid);
        Changed(_normal);

        // In the middle of the next drag.
        HomeEditorTests.Drag(HomeEditorTests.In(1, 3), HomeEditorTests.In(0, 2), letGo: false);
        foreach (var wait in Larger(Page, InLarge)) yield return wait;
        yield return Wait.Pause(HomeEditorTests.Slid);
        Changed(_normal);

        // The change from before can still be taken back, and it is the only one.
        HomeEditorTests.TapOn(Named("Undo")[0]);
        yield return Wait.Pause(HomeEditorTests.Slid);
        HomeEditor.Close(); // The bar takes the place of the next task and the tournaments until then.
        yield return Wait.Pause(0.2f);
        AllInPlace(_normal);

        static IEnumerable<Wait> InLarge()
        {
            yield return Wait.Pause(HomeEditorTests.Slid);
            Check(!HomeEditor.IsDragging, "the drag goes on although the places have moved");
            Same(1, Named(HomeEditor.Name).Length, "edit modes on screen");
            Changed(_large);
            Check((HomeEditorTests.MiddleOf(Named($"Edit {HomeGrid.Today}")[0]) - HomeEditorTests.MiddleOf(HomeGrid.Find(HomeGrid.Today)!)).magnitude < 5f, "the outline isn't over its panel");
        }

        static void Changed((float[] Middles, float Top) columns)
        {
            IsAt(columns, HomeGrid.Ranking, 0, 0, 2);
            IsAt(columns, HomeGrid.Featured, 1, 0, 1);
            IsAt(columns, HomeGrid.Today, 1, 1, 2);
            IsAt(columns, HomeGrid.Results, 1, 3, 1);
            IsAt(columns, HomeGrid.Organization, 2, 0, 2);
            IsIn(Home.orgRt, HomeGrid.Organization);
            IsIn(Home.ranksScrollRect, HomeGrid.Ranking);
        }
    }

    /// <summary>With the option off there is no layer, and the tabs beside the ranking stay on the line of its title.</summary>
    private static IEnumerable<Wait> TheirPage()
    {
        Set(Mod, "RankingGraphOpen", false);
        yield return Wait.Pause(0.2f);
        Level();
        foreach (var wait in Larger(Page, InLarge)) yield return wait;
        Level();

        static IEnumerable<Wait> InLarge()
        {
            Level();
            yield break;
        }

        static void Level()
        {
            Check(HomeGrid.Layer == null && Named("QualityGrid").Length == 0, "Home is arranged with the option off");
            var (tabs, list) = (On(Named(HomePanels.TabMark).Single()), Home.ranksScrollRect.GetComponent<RectTransform>());
            Near(On(list.parent.Find("titleHolder").GetComponent<RectTransform>()).center.y, tabs.center.y, "the middle of the tabs beside the title");
            Near(On(list).xMax, tabs.xMax, "the right end of the tabs");
        }
    }

    /// <summary>A page of a mod, and Statistics with Quality's page in it. What scrolls there has to fill the page.</summary>
    private static IEnumerable<Wait> OtherPages()
    {
        try
        {
            var page = ModPages.All.Single(p => p.Name == $"{Mod}.tactic-results");
            page.Open();
            yield return PageReady(page.Name, 0.5f);
            var window = page.Window!.GetComponent<RectTransform>();
            foreach (var wait in Fills(window, () => window)) yield return wait;

            GamePages.Open("home");
            yield return PageReady("home", 0.5f);
            GamePages.Open("statistic");
            yield return PageReady("statistic", 0.5f);
            window = MainWindows._instance._statistic.GetComponent<RectTransform>();
            yield return Wait.Until(() => Part() != null, "Quality's page on Statistics", 5f);
            foreach (var wait in Fills(window, () => Part()!)) yield return wait;

            RectTransform? Part() => Named(GameParts.Name).FirstOrDefault(r => r.IsChildOf(window));
        }
        finally { GamePages.Open("home"); }
    }

    private static IEnumerable<Wait> Fills(RectTransform window, Func<RectTransform> holder)
    {
        IsFilled();
        foreach (var wait in Larger(window, InLarge)) yield return wait;
        IsFilled();

        IEnumerable<Wait> InLarge()
        {
            IsFilled();
            yield break;
        }

        void IsFilled()
        {
            var box = holder();
            var list = box.Find("Scroll").GetComponent<RectTransform>();
            Near(box.rect.width - 80f, list.rect.width, $"the width of what scrolls on {GamePages.Current}");
            Near(box.rect.height - 32f, list.rect.height, $"the height of what scrolls on {GamePages.Current}");
        }
    }
}
