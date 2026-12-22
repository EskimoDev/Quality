using System.Linq;
using BepInEx.Configuration;

namespace QualityLib.TestTools;

/// <summary>An example page with every kind of row.</summary>
internal static class DemoPage
{
    private enum Speed { Slow, Normal, Fast }

    internal static void Add(ConfigFile file)
    {
        var speed = file.Bind("Demo", "Speed", Speed.Normal, "");
        var map = file.Bind("Demo", "Map", "Map 1", new ConfigDescription("", new AcceptableValueList<string>(Enumerable.Range(1, 20).Select(n => $"Map {n}").ToArray())));
        var on = file.Bind("Demo", "Switch", true, "");
        var volume = file.Bind("Demo", "Volume", 40, "");
        var scale = file.Bind("Demo", "Scale", 1f, "");
        var name = file.Bind("Demo", "Name", "Quality", "");

        var page = ModMenu.Page(Plugin.Id, "Menu demo")
            .Note("Every kind of row a mod can add. This page is part of the test tools, not the Quality download, and is long enough to scroll.")
            .Header("Lists")
            .EnumChoice("Short list", speed)
            .Choice("Long list", map, help: "Lists with more than eight choices scroll.")
            .Header("Other controls")
            .Toggle("Switch", on, "An on/off setting.")
            .Slider("Volume", volume, 0, 100, v => $"{v}%")
            .Slider("Scale", scale, 0.5f, 2f, help: "A slider for decimal numbers.")
            .Text("Name", name, "Saved when you press Enter or click elsewhere.")
            .Button("Action", "Run it", () => TestCommands.Print("demo button pressed"))
            .Header("Extra rows")
            .OnChanged(() => TestCommands.Print($"demo changed: {speed.Value}, {map.Value}, {on.Value}, {volume.Value}, {scale.Value:0.00}, {name.Value}"));
        for (var i = 1; i <= 8; i++) page.Toggle($"Row {i}", file.Bind("Demo", $"Row{i}", false, ""));
        page.SubPage("Sub-page").Note("A mod can split its options into sub-pages.").Toggle("Show more", on).Group(() => on.Value, p => p.Note("This row is only shown while the switch above is on."));
        page.EnumChoice("Last list", file.Bind("Demo", "Last", Speed.Normal, ""), help: "Its list opens upwards, to stay inside the window.");
    }
}
