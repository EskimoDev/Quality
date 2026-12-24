using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>The card under the mouse in a graph: what the ERS history puts in it, where it is, and that it goes away.</summary>
internal static class GraphCardTests
{
    private const string Mod = "eskimodev.quality", Gone = "quality-test-gone";

    internal static void Register()
    {
        Tests.BuiltIn("graph card: a month on the team page", Mod, Small);
        Tests.BuiltIn("graph card: a month on the large graph", Mod, Large);
        Tests.BuiltIn("graph card: only for points that have one", Mod, OnlyWithCard);
    }

    private static RectTransform? Card => Active<RectTransform>().SingleOrDefault(r => r.name == "GraphCard");
    private static TMP_Text[] Words() => Card is { } card ? card.GetComponentsInChildren<TMP_Text>().ToArray() : Array.Empty<TMP_Text>();
    internal static string[] Texts() => Words().Select(t => t.text).ToArray();
    private static RectTransform[] Faces() => Card is { } card ? card.GetComponentsInChildren<RectTransform>().Where(r => r.name == "Face").OrderBy(r => r.position.x).ToArray() : Array.Empty<RectTransform>();

    // Only on the page or in the window that is open. The game can keep other pages, such as Home, active outside the view.
    private static RectTransform[] Parts(string name)
    {
        Transform? open = ModMenu.IsOpen ? Overlay.Root : Active<RectTransform>().FirstOrDefault(r => r.name == GamePages.Current);
        return open == null ? Array.Empty<RectTransform>() : open.GetComponentsInChildren<RectTransform>().Where(r => r.name == name).ToArray();
    }
    private static RectTransform[] Areas() => Parts("Reach").OrderBy(r => r.position.x).ToArray();

    /// <summary>Also the ones that are hidden.</summary>
    private static int Cards() => Resources.FindObjectsOfTypeAll<RectTransform>().Count(r => r.name == "GraphCard");

    private static void Enter(RectTransform area)
    {
        var pointer = new PointerEventData(EventSystem.current);
        foreach (var part in area.GetComponentsInChildren<Selectable>()) part.OnPointerEnter(pointer);
    }

    internal static void Show(int at) => Enter(Areas()[at]); // For pictures only.

    private static void Exit(RectTransform area)
    {
        var pointer = new PointerEventData(EventSystem.current);
        foreach (var part in area.GetComponentsInChildren<Selectable>()) part.OnPointerExit(pointer);
    }

    /// <summary>Puts the mouse on a point, looks at the card and leaves again.</summary>
    private static IEnumerable<Wait> Point(int at, Action look)
    {
        var area = Areas()[at];
        Enter(area);
        yield return Wait.Until(() => Card != null, $"the card of point {at + 1}", 5f);
        look();
        Exit(area);
        yield return Wait.Until(() => Card == null, $"the card of point {at + 1} to go", 5f);
    }

    private static (DataTeam Team, DataTeam Rival) Pick()
    {
        var table = DataTeams.ERSTable().Snapshot();
        var at = table.FindIndex(20, t => t.Id != GlobalValues.TeamId && t.GetMainSquadPlayers().Count == 5);
        return (table[at], table[at + 1]);
    }

    /// <summary>Two made-up teams' points: the rival overtakes in March and falls back in April. Nobody is known before March, and then one of the five has left the game.</summary>
    private static void MakeUp(ErsHistoryTests.PastYears past, DataTeam team, DataTeam rival)
    {
        var kept = SeasonArchive.Now.Years[past.First];
        kept.Points[team.Id] = "3000,,3500,,,,,,,,,";
        kept.Points[rival.Id] = "2000,,4000,3000,,,,,,,,";
        kept.People.Add(Gone);
        kept.LineUps![team.Id] = $",,0.1.2.3.{kept.People.Count - 1},,,,,,,,,";
    }

    private static IEnumerable<Wait> CheckMonths(DataTeam team, int first)
    {
        yield return Wait.Until(() => !Active<TMP_Text>().Any(t => t.text.StartsWith("Still reading")), "the reading to end", 20f);
        if (Active<Button>().Any(b => b.name == "Tab Whole career")) Click("Tab Whole career");
        yield return Wait.Pause(0.2f);
        Same(0, Cards(), "cards before the mouse was over a month");

        var without = 0f;
        foreach (var wait in Point(0, () =>
        {
            Has(team.Name, $"{new DateTime(first, 1, 1):MMMM yyyy}", "about #1", $"about {3000:N0} points");
            Check(!Texts().Any(t => t.StartsWith("up ") || t.StartsWith("down ")), "the first month has a change");
            Same(0, Faces().Length, "photos while nobody is known");
            without = Card!.rect.height;
            OnScreen();
        })) yield return wait;

        var squad = team.GetMainSquadPlayers().Snapshot();
        foreach (var wait in Point(2, () =>
        {
            Has(team.Name, $"{new DateTime(first, 3, 1):MMMM yyyy}", "about #2", $"about {3500:N0} points");
            Same(Look.Bad, ColorOf("down 1"), "the colour of a lower rank");
            Same(Look.Accent, ColorOf("+500"), "the colour of more points");
            Same(string.Join(", ", squad.Take(4).Select(p => p.Nick).Append(Gone)), string.Join(", ", Faces().Select(f => f.GetComponentInChildren<TMP_Text>().text)), "the names below the photos");
            Check(Faces().All(f => f.GetComponentInChildren<ImageLoader>() != null), "someone has no place for a photo");
            Check(Card!.rect.height > without + 90f, "the card without photos leaves room for them");
            OnScreen();
        })) yield return wait;

        // The line-up stays until another one is known. There is only one card at a time.
        var april = Areas()[3];
        Enter(april);
        yield return Wait.Until(() => Card != null, "the card of April", 5f);
        yield return Wait.Pause(0.1f); // The card of March goes at the end of the frame.
        Same(1, Cards(), "cards after three months");
        Same(Look.Accent, ColorOf("up 1"), "the colour of a higher rank");
        Same(5, Faces().Length, "photos in April");
        Check(!Hit(), "the card catches the mouse");
        var before = Sizes();
        yield return Wait.Pause(1f);
        Same(before, Sizes(), "the size of the card and its photos a second later");
        Exit(april);
        yield return Wait.Until(() => Card == null, "the card of April to go", 5f);

        // Another time scale moves every month to another point.
        Click("Tab 1 year");
        yield return Wait.Pause(0.2f);
        var today = new DateTime(GlobalValues.CurrentDate.Ticks);
        var count = Areas().Length;
        foreach (var wait in Point(0, () => Has($"{new DateTime(today.Year, today.Month, 1).AddMonths(1 - count):MMMM yyyy}"))) yield return wait;
        foreach (var wait in Point(count - 1, () =>
        {
            Has($"{today:d MMMM yyyy}", $"{team.ERS:N0} points");
            Same(string.Join(", ", squad.Select(p => p.Nick)), string.Join(", ", Faces().Select(f => f.GetComponentInChildren<TMP_Text>().text)), "the line-up today");
            OnScreen();
        })) yield return wait;
        Click("Tab Whole career");
        yield return Wait.Pause(0.2f);

        // The mouse is still there when the page changes.
        Enter(Areas()[2]);
        yield return Wait.Until(() => Card != null, "the card before the page changes", 5f);
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        yield return Wait.Until(() => Cards() == 0, "nothing to be left of the card", 5f);

        static void Has(params string[] words)
        {
            var texts = Texts();
            foreach (var word in words) Check(texts.Contains(word), $"the card shows \"{string.Join(" | ", texts)}\" without {word}");
        }
        static Color ColorOf(string text) => Words().FirstOrDefault(t => t.text == text)?.color ?? throw new TestFailed($"the card shows \"{string.Join(" | ", Texts())}\" without {text}");
        static string Sizes() => string.Join(" ", Faces().Prepend(Card!).Select(r => $"{r.rect.width:0.0}x{r.rect.height:0.0}"));
    }

    private static void OnScreen()
    {
        var card = Card!;
        var screen = card.parent.GetComponent<RectTransform>();
        var (low, high) = (screen.InverseTransformPoint(card.TransformPoint(card.rect.min)), screen.InverseTransformPoint(card.TransformPoint(card.rect.max)));
        Check(low.x >= screen.rect.xMin && low.y >= screen.rect.yMin && high.x <= screen.rect.xMax && high.y <= screen.rect.yMax, $"the card is from {low} to {high}, outside {screen.rect}");
    }

    /// <summary>Whether a click in the middle of the card would reach the card.</summary>
    private static bool Hit()
    {
        var card = Card!;
        var canvas = card.GetComponentInParent<Canvas>().rootCanvas;
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        var pointer = new PointerEventData(EventSystem.current) { position = RectTransformUtility.WorldToScreenPoint(camera, card.TransformPoint(card.rect.center)) };
        var hits = new Il2CppSystem.Collections.Generic.List<RaycastResult>();
        EventSystem.current.RaycastAll(pointer, hits);
        for (var i = 0; i < hits.Count; i++) if (hits[i].gameObject.transform.IsChildOf(card)) return true;
        return false;
    }

    private static IEnumerable<Wait> Small()
    {
        var (team, rival) = Pick();
        using var past = new ErsHistoryTests.PastYears(team, rival);
        MakeUp(past, team, rival);
        try
        {
            foreach (var wait in TeamPageTests.OpenPage(team)) yield return wait;
            foreach (var wait in CheckMonths(team, past.First)) yield return wait;
        }
        finally { GamePages.Open("home"); }
    }

    private static IEnumerable<Wait> Large()
    {
        var (team, rival) = Pick();
        using var past = new ErsHistoryTests.PastYears(team, rival);
        MakeUp(past, team, rival);
        try
        {
            foreach (var wait in TeamNavigationTests.OpenOrganization(team)) yield return wait;
            yield return Wait.Until(() => Button() != null, "Whole career on Organization", 5f);
            Button()!.onClick.Invoke();
            yield return Wait.Until(() => GamePages.Current == "eskimodev.quality.ers-history" && Areas().Length > 0, "the ERS history", 5f);
            foreach (var wait in CheckMonths(team, past.First)) yield return wait;
        }
        finally { GamePages.Open("home"); }

        static Button? Button() => Active<OrganizationWindow>().SelectMany(page => page.GetComponentsInChildren<Button>()).FirstOrDefault(b => b.name == "Whole career");
    }

    private static IEnumerable<Wait> OnlyWithCard()
    {
        var made = 0;
        ModMenu.Open(ModMenu.Window("test", "Cards").Panel(panel => panel.Graph(new List<GraphPoint>
        {
            new("a", 1) { Tip = "text a", Card = card => { made++; card.Numbers(("12", "card a")); } }, new("b", 3) { Tip = "text b" }, new("c", 2) { Card = _ => { } },
        })));
        yield return Ready(() => Areas().Length == 3, 0.1f);
        Same(0, made + Cards(), "cards made before the mouse was over a point");

        for (var time = 0; time < 2; time++)
            foreach (var wait in Point(0, () =>
            {
                Check(Texts().Contains("card a"), "the card isn't filled");
                Same("", Visible(), "the text shown beside the card");
            })) yield return wait;
        Same(1, made, "times the card was filled for one point");

        foreach (var (at, text) in new[] { (1, "text b"), (2, "") })
        {
            Enter(Areas()[at]);
            yield return Wait.Pause(0.1f);
            Same(text, Visible(), $"the text of point {at + 1}");
            Check(Card == null, $"point {at + 1} has nothing for a card, but shows one");
            Exit(Areas()[at]);
            yield return Wait.Pause(0.1f);
        }

        Enter(Areas()[0]);
        yield return Wait.Until(() => Card != null, "the card before the window closes", 5f);
        ModMenu.Close();
        yield return Wait.Until(() => Cards() == 0, "nothing to be left of the card", 5f);

        static string Visible() => string.Join(", ", Parts("Value").Where(Seen).Select(r => r.GetComponentInChildren<TMP_Text>()).Where(t => Seen(t.rectTransform)).Select(t => t.text));
        static bool Seen(RectTransform rect) => rect.GetComponent<CanvasRenderer>().GetColor().a > 0f;
    }
}
