using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class PageHistoryTests
{
    private const string Mod = "eskimodev.quality";
    private const string DatePanelTitle = nameof(PageHistoryTests);
    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    internal static void Register()
    {
        BuiltIn("page history: Home refreshes without adding a Back step", Mod, FromHome, fresh: true);
        BuiltIn("page history: a skip from Finances keeps Finances in Back", Mod, FromFinances, fresh: true);
    }

    private static IEnumerable<Wait> FromHome()
    {
        var shown = false;
        HomePanels.Add(Plugin.Id, DatePanelTitle, HomeColumn.Middle, () => shown, panel => panel.Note(DateText()));
        var entry = HomePanels.All.Last();
        try
        {
            foreach (var wait in OpenTrail()) yield return wait;
            Check(DatePanel() == null, "the test panel is visible with its option off");
            shown = true;
            HomePanels.Refresh();
            Check(DateIsShown(), "Home doesn't show the starting game date");

            for (var skip = 0; skip < 2; skip++)
            {
                foreach (var wait in LongSkip("home", before =>
                    Same(before, MainWindows._instance._historyBack.Count, "Back entries after a long skip from Home")))
                    yield return wait;
                yield return Wait.Until(DateIsShown, "the new game date in the Home panel", 5f);
            }

            MainWindows._instance.GoBack();
            yield return PageReady("finances", 0.5f);
            Same("finances", GamePages.Current, "the page after one Back from Home");
        }
        finally
        {
            HomePanels.All.Remove(entry);
            HomePanels.Refresh();
        }

        static RectTransform? DatePanel() => Active<RectTransform>().FirstOrDefault(r => r.name == "QualityPanel"
            && r.GetChild(1).GetComponent<TMP_Text>().text == DatePanelTitle);
        static string DateText() => Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        static bool DateIsShown() => DatePanel()?.GetComponentsInChildren<TMP_Text>().Any(t => t.text == DateText()) == true;
    }

    private static IEnumerable<Wait> FromFinances()
    {
        foreach (var wait in LongSkip("finances", before =>
            Same(before + 1, MainWindows._instance._historyBack.Count, "Back entries after Finances changes to Home")))
            yield return wait;

        MainWindows._instance.GoBack();
        yield return PageReady("finances", 0.5f);
        Same("finances", GamePages.Current, "the page after Back");
        MainWindows._instance.GoForward();
        yield return PageReady("home", 0.5f);
        Same("home", GamePages.Current, "the page after Forward");

        // A reopen outside the day's outcome still goes through the game's usual history.
        MainWindows._instance.SwitchWindows("home");
        MainWindows._instance.GoBack();
        Same("home", GamePages.Current, "the page after Back from an ordinary Home reopen");
    }

    private static IEnumerable<Wait> OpenTrail()
    {
        foreach (var page in new[] { "squad", "finances", "home" })
            foreach (var wait in Open(page)) yield return wait;
    }

    private static IEnumerable<Wait> Open(string page)
    {
        if (GamePages.Current != page) Check(GamePages.Open(page), $"could not open {page}");
        yield return PageReady(page, 0.5f);
        Same(page, GamePages.Current, "the open page");
    }

    private static IEnumerable<Wait> LongSkip(string page, Action<int> checkHistory)
    {
        Set(Mod, "Cheats:Enabled", true);
        Set(Mod, "Summary", "Off");
        for (var attempt = 0; attempt < 5; attempt++)
        {
            if (Active<PopupStartDebugMatch>().FirstOrDefault() is { } match)
            {
                match.FastResult();
                yield return Wait.Pause(0.3f);
                if (match.gameObject.activeInHierarchy) match.Close();
                yield return Ready(() => InCareer && !GamePages.IsCovered(), 1f);
            }

            Situation.Clear();
            // A short skip can open a prompt page. Put the same trail back before trying again.
            if (GamePages.Current != page)
                foreach (var wait in page == "home" ? OpenTrail() : Open(page)) yield return wait;
            var from = Today;
            Set(Mod, "SkipToDate", from.AddDays(2).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            var before = MainWindows._instance._historyBack.Count;
            foreach (var wait in Advance(skip: true)) yield return wait;
            if ((Today - from).Days < 2) continue;
            yield return PageReady("home", 0.5f);
            Same("home", GamePages.Current, "the page at the end of a long skip");
            checkHistory(before);
            yield break;
        }
        SkipIf(true, $"no skip of at least two days started on {page} in five attempts");
    }
}
