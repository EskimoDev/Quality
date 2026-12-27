using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>"Send feedback" in the options menu. No test may open a real browser: replace <see cref="Feedback.Browse"/> before pressing a link.</summary>
internal static class FeedbackTests
{
    private const string Quality = "eskimodev.quality";

    internal static void Register()
    {
        Test("the button is only on Quality's pages", Placement);
        Test("the window opens over the settings", Opens);
        Test("every button opens its link", Links);
    }

    private static void Test(string name, Func<IEnumerable<Wait>> run) => Tests.Register($"feedback: {name}", Quality, () => Run(run));

    private static IEnumerable<Wait> Run(Func<IEnumerable<Wait>> run)
    {
        var (style, real) = (Look.Style, Feedback.Browse);
        Feedback.Browse = link => throw new TestFailed($"a link was opened by surprise: {link}");
        try
        {
            foreach (var look in new[] { MenuStyle.EM26, MenuStyle.System })
            {
                ModMenu.Close();
                Look.Style = look;
                foreach (var wait in run()) yield return wait;
            }
        }
        finally
        {
            ModMenu.Close();
            Look.Style = style;
            Feedback.Browse = real;
        }
    }

    private static IEnumerable<Wait> Placement()
    {
        // A page of another mod. The test tools have one, unless it was switched off.
        var other = ModMenu.Page(Plugin.Id, "Menu demo");
        if (other.Rows.Count == 0) other.Note("A page of another mod.");

        var seen = new HashSet<string>();
        ModMenu.Open(); // "Mod order" joins the list when the menu opens.
        foreach (var page in ModMenu.Pages.SelectMany(p => p.SubPages.Prepend(p)).ToList())
        {
            if (page.Rows.Count == 0 && page.SubPages.Count > 0) continue;
            ModMenu.Open(page);
            yield return Wait.Pause(0f);
            var buttons = Named("Feedback");
            var expected = page.ModId is Quality or Quality + ".plus" or QualityLib.Plugin.Id;
            Same(expected ? 1 : 0, buttons.Count, $"the number of feedback buttons on {page.ModId}, {page.Title}");
            if (!expected) continue;
            seen.Add(page.ModId);
            seen.Add(page.Title);

            var button = buttons[0].GetComponent<RectTransform>();
            var (body, box) = (button.parent, button.parent.parent.TryCast<RectTransform>()!);
            var at = Area(button, box);
            var window = box.rect;
            Check(at.Left >= window.xMin && at.Right <= window.xMax && at.Bottom >= window.yMin && at.Top <= window.yMax, $"the button is outside the window on {page.Title}");
            Check(at.Right - at.Left is >= 219f and <= 261f, $"the button is {at.Right - at.Left:0} wide on {page.Title}");
            var others = new List<Transform> { box.Find("Close"), MenuWindow.Current!.Hint };
            if (body.Find("Reset") is { } reset && reset != null) others.Add(reset);
            foreach (var part in others) Check(!Overlap(at, Area(part.TryCast<RectTransform>()!, box)), $"the button overlaps {part.name} on {page.Title}");
            Check(Shots.Fits(button.GetComponentInChildren<TMP_Text>()), $"the caption is cut off on {page.Title}");
        }
        Check(seen.Contains(Quality), "no page of Quality was checked");
        Check(seen.Contains(QualityLib.Plugin.Id), "no page of QualityLib was checked");
        Check(seen.Contains("Mod order"), "Mod order was not checked");

        ModMenu.Open(ModMenu.Window(Quality, "Feedback test").Note("A window.").WindowAction("Do it", () => { }, () => true));
        yield return Wait.Pause(0f);
        Same(0, Named("Feedback").Count, "the number of feedback buttons in a window of the mod");
    }

    private static IEnumerable<Wait> Opens()
    {
        var page = ModMenu.Page(Quality, "Quality").SubPage("Skip day");
        ModMenu.Open(page);
        yield return Wait.Pause(0.2f);
        var menu = MenuWindow.Current!;
        var content = Named("Feedback")[0].transform.parent.GetComponentsInChildren<ScrollRect>().OrderByDescending(s => s.GetComponent<RectTransform>().rect.width).First().content;
        content.anchoredPosition = new Vector2(0f, 120f);
        yield return Wait.Pause(0.2f);
        var scrolled = content.anchoredPosition.y;
        Check(scrolled > 1f, "the page didn't scroll, so its position can't be checked");

        Press("Feedback");
        Press("Feedback");
        yield return Wait.Pause(0.2f);
        Same(1, Windows(), "the number of feedback windows after two presses");
        Check(MenuWindow.Current == menu && menu.Page == page, "the settings changed");
        Check(content != null && content.gameObject.activeInHierarchy && Mathf.Abs(content.anchoredPosition.y - scrolled) < 0.5f, "the page underneath was drawn again or scrolled");

        Hotkeys.Run(key => key == KeyCode.Escape);
        yield return Wait.Pause(0.2f);
        Same(0, Windows(), "the number of feedback windows after Escape");
        Check(MenuWindow.Current == menu, "Escape closed the settings too");
        Hotkeys.Run(key => key == KeyCode.Escape);
        yield return Wait.Pause(0.2f);
        Check(!ModMenu.IsOpen, "the second Escape left the settings open");

        foreach (var name in new[] { "X", "Close" })
        {
            ModMenu.Open(page);
            yield return Wait.Pause(0f);
            Press("Feedback");
            yield return Wait.Pause(0f);
            Inside(name).onClick.Invoke();
            yield return Wait.Pause(0f);
            Same(0, Windows(), $"the number of feedback windows after {name}");
            Check(ModMenu.IsOpen, $"{name} closed the settings too");
        }

        Press("Feedback");
        ModMenu.Refresh();
        yield return Wait.Pause(0f);
        Same(0, Windows(), "the number of feedback windows after the settings were drawn again");
        Press("Feedback");
        yield return Wait.Pause(0f);
        Same(1, Windows(), "the number of feedback windows when opened again");
        ModMenu.Close();
        yield return Wait.Pause(0f);
        Same(0, Windows(), "the number of feedback windows after closing the settings");
        Check(!ModMenu.IsOpen, "the settings stayed open");
    }

    private static IEnumerable<Wait> Links()
    {
        var opened = new List<string>();
        Feedback.Browse = opened.Add; // Run puts the real one back, also when this fails.
        ModMenu.Open(ModMenu.Page(Quality, "Quality").SubPage("Skip day"));
        yield return Wait.Pause(0f);
        Press("Feedback");
        yield return Wait.Pause(0.2f);

        var window = MenuWindow.Current!.FeedbackWindow!;
        Check(window.GetComponentsInChildren<Image>().Any(i => i.color.a is > 0.5f and < 1f && i.rectTransform.rect.width >= Overlay.Root.rect.width - 1f), "the settings behind the window aren't darkened");
        var texts = window.GetComponentsInChildren<TMP_Text>();
        foreach (var title in new[] { "Quality's thread on Discord", "Not on that Discord yet?", "Nexus Mods" })
            Check(texts.Any(t => t.text == title), $"the row \"{title}\" is missing");
        foreach (var text in texts) Check(Shots.Fits(text), $"cut off in the window: {text.text}");

        var content = Inside("Thread").transform.parent.TryCast<RectTransform>()!;
        var parts = Enumerable.Range(0, content.childCount).Select(i => content.GetChild(i).TryCast<RectTransform>()!).ToList();
        for (var i = 0; i < parts.Count; i++)
            for (var j = i + 1; j < parts.Count; j++)
                Check(!Overlap(Area(parts[i], content), Area(parts[j], content)), $"parts {i} and {j} of the window overlap");

        foreach (var (name, link) in new[] { ("Thread", Feedback.Thread), ("Discord", Feedback.Discord), ("Nexus", Feedback.Nexus) })
        {
            opened.Clear();
            Inside(name).onClick.Invoke();
            Same(link, string.Join(" ", opened), $"what {name} opens");
            Same(1, Windows(), $"the number of feedback windows after {name}");
        }
    }

    private static List<Button> Named(string name) => Overlay.Root.GetComponentsInChildren<Button>().Where(b => b.name == name).ToList();

    private static void Press(string name) => (Named(name).FirstOrDefault() ?? throw new TestFailed($"there is no button {name}")).onClick.Invoke();

    /// <summary>A button of the feedback window. The settings behind it have a Close too.</summary>
    private static Button Inside(string name) => MenuWindow.Current?.FeedbackWindow?.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == name)
        ?? throw new TestFailed($"the feedback window has no button {name}");

    private static int Windows() => Overlay.Root.GetComponentsInChildren<RectTransform>().Count(r => r.name == "FeedbackWindow");

    private static (float Left, float Right, float Bottom, float Top) Area(RectTransform part, RectTransform within)
    {
        var size = part.rect;
        Vector2 low = within.InverseTransformPoint(part.TransformPoint(new Vector3(size.xMin, size.yMin, 0f)));
        Vector2 high = within.InverseTransformPoint(part.TransformPoint(new Vector3(size.xMax, size.yMax, 0f)));
        return (low.x, high.x, low.y, high.y);
    }

    private static bool Overlap((float Left, float Right, float Bottom, float Top) a, (float Left, float Right, float Bottom, float Top) b) =>
        Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left) > 1f && Math.Min(a.Top, b.Top) - Math.Max(a.Bottom, b.Bottom) > 1f;
}
