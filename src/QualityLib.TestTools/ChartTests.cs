using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Sorted tables, graphs and bar charts, in both styles.</summary>
internal static class ChartTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Tests.Register("charts: sorting a table", Mod, Sorted);
        Tests.Register("charts: sorting rows with check boxes", Mod, SortedCheckRows);
        Tests.Register("charts: numbers under the mouse", Mod, UnderMouse);
        Tests.Register("charts: bars", Mod, Bars);
    }

    private static RectTransform[] Boxes(string name) => Active<RectTransform>().Where(r => r.name == name && r.IsChildOf(Overlay.Root)).ToArray();

    /// <summary>The first text of each row, from top to bottom on the screen.</summary>
    private static string Rows() => string.Join(" ", Boxes("Row").OrderByDescending(r => r.position.y).Select(r => r.GetComponentInChildren<TMP_Text>().text));

    private static IEnumerable<Wait> Sorted()
    {
        foreach (var style in new[] { MenuStyle.EM26, MenuStyle.System })
        {
            Set(Mod, "Look:Style", style);
            var sorting = new Sorting(1, down: true);
            var plain = false;
            ModMenu.Open(ModMenu.Window("test", "Sorting").Panel(panel =>
            {
                if (plain) panel.Table(new("Name"), new("Fee", 100f, Right: true), new("Maps", 80f, Right: true));
                else panel.SortedTable(sorting, new("Name"), new("Fee", 100f, Right: true), new("Maps", 80f, Right: true));
                panel.Row(new Cell[] { "Bea", new("$900") { Number = 900 }, "10" }).Row(new Cell[] { "Cy", "-", "9" }).Row(new Cell[] { "Al", new("$1,200") { Number = 1200 }, "9" });
            }));
            yield return Ready(() => Boxes("Row").Length == 3, 0.1f);
            Same("Al Bea Cy", Rows(), "highest fee first");
            var places = Boxes("Row").Select(r => r.anchoredPosition.y).OrderBy(y => y).ToArray();
            Click("Sort Fee");
            Same("Bea Al Cy", Rows(), "lowest fee first, with no fee still last");
            Click("Sort Maps");
            Same("Bea Cy Al", Rows(), "most maps first, equal ones as they were added");
            Click("Sort Name");
            Same("Al Bea Cy", Rows(), "names from A");
            Click("Sort Name");
            Same("Cy Bea Al", Rows(), "names from Z");
            Check(places.SequenceEqual(Boxes("Row").Select(r => r.anchoredPosition.y).OrderBy(y => y)), "the rows didn't keep to the same places");
            ModMenu.Refresh();
            Same("Cy Bea Al", Rows(), "the order after drawing the page again");

            plain = true;
            ModMenu.Refresh();
            Same("Bea Cy Al", Rows(), "a plain table");
            Check(!Active<Button>().Any(b => b.name.StartsWith("Sort ")), "a plain table can be sorted");
            ModMenu.Close();
        }
    }

    private static IEnumerable<Wait> SortedCheckRows()
    {
        var sorting = new Sorting(2, down: true);
        var ticked = new HashSet<string>();
        ModMenu.Open(ModMenu.Window("test", "Check boxes").Panel(panel =>
        {
            panel.SortedTable(sorting, new("", 42f), new("Name"), new("Offer", 100f, Right: true));
            foreach (var name in new[] { "Al", "Bea", "Cy" })
                panel.CheckRow(() => new Cell[] { name, ticked.Contains(name) ? "7" : "-" }, () => ticked.Contains(name), on => { if (on) ticked.Add(name); else ticked.Remove(name); });
        }));
        yield return Ready(() => Boxes("Row").Length == 3, 0.1f);
        Same("Al Bea Cy", Rows(), "rows with nothing to sort by");
        var last = Boxes("Row").Single(r => r.GetComponentInChildren<TMP_Text>().text == "Cy");
        last.GetComponentInChildren<Button>().onClick.Invoke();
        Same("Cy", string.Join(" ", ticked), "who is ticked");
        Check(last.GetComponentsInChildren<TMP_Text>().Any(t => t.text == "7"), "the row didn't change after the tick");
        Same("Al Bea Cy", Rows(), "the order while ticking");
        Click("Sort Offer");
        Same("Cy Al Bea", Rows(), "the order with the new number");
        ModMenu.Close();
    }

    private static IEnumerable<Wait> UnderMouse()
    {
        foreach (var style in new[] { MenuStyle.EM26, MenuStyle.System })
        {
            Set(Mod, "Look:Style", style);
            ModMenu.Open(ModMenu.Window("test", "Graph").Panel(panel => panel.Graph(new[] { ("a", 1.0), ("", 3.0), ("c", 2.0) }, v => $"{v:0} pts")));
            yield return Ready(() => Boxes("Reach").Length == 3, 0.1f);
            Same("", Visible(), "numbers shown without the mouse");
            var pointer = new PointerEventData(EventSystem.current);
            var expected = new[] { "a: 1 pts", "3 pts", "c: 2 pts" };
            var areas = Boxes("Reach").OrderBy(r => r.position.x).ToArray();
            for (var i = 0; i < areas.Length; i++)
            {
                // The game tells every box around the one under the mouse.
                var parts = areas[i].GetComponentsInChildren<Selectable>();
                foreach (var part in parts) part.OnPointerEnter(pointer);
                yield return Wait.Pause(0f);
                Same(expected[i], Visible(), $"the number shown over point {i + 1}");
                foreach (var part in parts) part.OnPointerExit(pointer);
                yield return Wait.Pause(0f);
                Same("", Visible(), "numbers left behind by the mouse");
            }
            ModMenu.Close();
        }

        // Both the box and its text have to be visible.
        static string Visible() => string.Join(", ", Boxes("Value").Where(Seen).Select(r => r.GetComponentInChildren<TMP_Text>()).Where(t => Seen(t.rectTransform)).Select(t => t.text));
        static bool Seen(RectTransform rect) => rect.GetComponent<CanvasRenderer>().GetColor().a > 0f;
    }

    private static IEnumerable<Wait> Bars()
    {
        foreach (var style in new[] { MenuStyle.EM26, MenuStyle.System })
        {
            Set(Mod, "Look:Style", style);
            ModMenu.Open(ModMenu.Window("test", "Bars").Panel(panel => panel.BarChart(new[] { ("Jan", 10.0), ("Feb", -5.0), ("Mar", 0.0) }, v => $"{v:0}K")).Button("Below", "Nothing", () => { }));
            yield return Ready(() => Boxes("Bar").Length == 3, 0.1f);
            var bars = Boxes("Bar").OrderBy(r => r.position.x).ToArray();
            Same(3, bars.Length, "bars");
            Check(Mathf.Abs(bars[0].rect.height - 2f * bars[1].rect.height) < 0.1f, "10 isn't twice as tall as 5");
            Check(Mathf.Abs(bars[0].anchoredPosition.y - bars[0].rect.height - bars[1].anchoredPosition.y) < 0.1f, "a negative bar doesn't start where the others stand");
            Check(bars[2].rect.height <= 1f, "0 has a bar");
            var texts = Boxes("BarChart").Single().GetComponentsInChildren<TMP_Text>().Select(t => t.text).ToArray();
            foreach (var text in new[] { "10K", "-5K", "0K", "Jan", "Feb", "Mar" }) Check(texts.Contains(text), $"{text} isn't in the chart");
            var (panel, below) = (Boxes("Panel").Single(), Boxes("Below").First(r => r.parent.name == "Content"));
            Check(-below.anchoredPosition.y >= -panel.anchoredPosition.y + panel.rect.height && panel.rect.height > 100f, "the next row is drawn over the chart");
            ModMenu.Close();
        }
    }
}
