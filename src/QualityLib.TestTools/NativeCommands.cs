using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using BepInEx;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static QualityLib.TestTools.TestCommands;

namespace QualityLib.TestTools;

/// <summary>For finding out which of the game's own interface parts can be copied.</summary>
internal static class NativeCommands
{
    internal static void Register()
    {
        TestCommands.Register("homeedit", "homeedit [end]: opens or ends the edit mode of Home.", a => { if (a.Length > 0) HomeEditor.Close(); else HomePanels.Edit(); return BuiltInCommands.Paused(0.4f); });
        TestCommands.Register("homemouse", "homemouse press|move|release <x> <y>: what the mouse does in the edit mode of Home. Both go from 0 to 1, starting at the top left. After a press the real mouse is ignored until the release.", a =>
        {
            var at = new Vector2(float.Parse(a[1]) * Screen.width, (1f - float.Parse(a[2])) * Screen.height);
            HomeEditor.ReadsMouse = a[0] == "release";
            (a[0] switch { "press" => HomeEditor.Press, "move" => HomeEditor.Move, _ => (Action<Vector2>)HomeEditor.Release })(at);
            return BuiltInCommands.Paused(0.4f);
        });
        TestCommands.Register("homecost", "homecost <times>: how long all panels of Home take to draw again, as after a new day.", a =>
        {
            var times = Enumerable.Range(0, int.Parse(a[0])).Select(_ =>
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                HomePanels.Refresh();
                return clock.Elapsed.TotalMilliseconds;
            }).ToList();
            Print($"{(HomeGrid.Layer != null ? "arranged" : "as the game has it")}: first {times[0]:0.0} ms, then {times.Skip(1).Average():0.0} ms on average, worst {times.Skip(1).Max():0.0} ms");
            if (HomeGrid.Layer is not { } layer) return;
            var layout = HomeGrid.Layout;
            foreach (var known in HomeGrid.All)
            {
                var size = layout.Find(known.Id) is { } spot ? (HomeSize)spot.Size : known.Sizes[0];
                var box = Ui.Empty(layer, "Cost");
                Ui.Place(box, 0f, 0f, HomeGrid.Width, (int)size * HomeGrid.Height);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                for (var i = 0; i < 3; i++) known.Draw(box, size);
                Print($"{known.Id} {size}: {clock.Elapsed.TotalMilliseconds / 3:0.0} ms");
                UnityEngine.Object.DestroyImmediate(box.gameObject);
            }
        });
        TestCommands.Register("homelayout", "homelayout [layout]: arranges Home this way, or shows how it is arranged.", a =>
        {
            if (a.Length > 0) HomeGrid.Change(HomeLayout.Parse(string.Join(' ', a)));
            Print(HomeGrid.Layout.ToString());
            return BuiltInCommands.Paused(0.4f);
        });
        TestCommands.Register("census", "census <type> [text]: lists every loaded interface part of this type, such as Button, TMP_Dropdown or ToggleWithValue, grouped by how it looks.", a => Census(a[0], string.Join(' ', a.Skip(1))));
        TestCommands.Register("gallery", "Opens a page with a copy of each of the game's interface parts.", _ => Gallery());
        TestCommands.Register("gallerywindow", "Opens a window with the game's parts in it.", _ => OpenWindow());
        TestCommands.Register("point", "point <object or tooltip>: puts the mouse over something, as far as it knows, such as to show its tooltip.", a =>
        {
            var wanted = string.Join(' ', a);
            var target = BuiltInCommands.Active<RectTransform>().FirstOrDefault(r => r.name == wanted)
                ?? BuiltInCommands.Active<StatusTooltip>().FirstOrDefault(t => t._statusText?.Replace('\n', ' ') == wanted)?.GetComponent<RectTransform>();
            if (target == null) Fail("there is no such object on screen");
            ExecuteEvents.ExecuteHierarchy(target!.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerEnterHandler);
        });
        TestCommands.Register("tips", "Lists the tooltips of what is on screen, for point.", _ => { foreach (var t in BuiltInCommands.Active<StatusTooltip>().Select(t => $"[{t.name}] {t._statusText}").Distinct()) TestCommands.Print(t); });
        TestCommands.Register("gallerycost", "Says how long each of those parts takes to make.", _ => Cost());
        PageButtons.Add(Plugin.Id, "squad", "Page button", () => Heard.Add("page button"), () => ShowButtons && MainWindows._instance._currentWindow.TryCast<SquadWindow>()?._team?.Id == GlobalValues.TeamId);
        PageButtons.Add(Plugin.Id, "squad", "On the page", () => Heard.Add("button on the page"), () => ShowButtons, ButtonColor.Cyan, new Vector2(1200f, 20f));
        TestCommands.Register("card", "card <number>: shows the card of one point of the graph.", a => GraphCardTests.Show(int.Parse(a[0])));
        TestCommands.Register("pagebuttons", "pagebuttons on|off: shows two extra buttons on Squad.", a => ShowButtons = a[0] == "on");
        TestCommands.Register("dump", "dump <part of a path> [depth]: writes the first loaded object whose path contains this to test-dump.txt, also when it is off.", a => Dump(a[0].Replace('?', ' '), a.Length > 1 ? int.Parse(a[1]) : 8));
    }

    private static ModPage? _page;
    private static readonly Sorting By = new(2, down: true);

    /// <summary>What the parts on the page have reported.</summary>
    internal static readonly List<string> Heard = new();
    internal static readonly Dictionary<string, NativePart> Parts = new();
    internal static readonly Dictionary<string, double> Took = new();
    internal static NativeWindow? Window;
    internal static bool ShowButtons;

    /// <summary>A page with one of everything, to look at, to time and to test.</summary>
    internal static void Gallery()
    {
        _page ??= ModPages.Add(Plugin.Id, "native", _ => "The game's own parts", (_, panel) => panel.Box(900f, Fill));
        _page.Open();
        _page.Refresh();
    }

    internal static bool IsShown => _page != null && GamePages.Current == _page.Name && Parts.Count > 0 && Parts.Values.All(p => p.Exists);

    internal static void Fill(RectTransform box)
    {
        Parts.Clear();
        if (GlobalValues.DataTeam == null) return; // The career is closing.
        var player = GlobalValues.DataTeam.GetAllPlayers().Snapshot()[0];
        var colors = Enum.GetValues<ButtonColor>();
        const float right = 800f;

        Title(0f, 0f, "Buttons and badges");
        for (var i = 0; i < colors.Length; i++)
        {
            var color = colors[i];
            Add($"button {color}", () => NativeUi.Button(box, $"{color}", () => Heard.Add($"button {color}"), color).Place(i % 4 * 134f, 48f + i / 4 * 56f));
            Add($"badge {color}", () => NativeUi.Badge(box, $"{color}", color).Place(560f + i % 2 * 92f, 48f + i / 2 * 32f));
        }
        Add("window button", () => NativeUi.Button(box, "Window", OpenWindow).Place(500f, 178f, 120f, 44f).Tooltip("Opens a window of your own."));

        Title(0f, 180f, "Things to set");
        Add("toggle on", () => NativeUi.Toggle(box, "Ticked", true, v => Heard.Add($"toggle on {v}")).Place(0f, 226f, 180f));
        Add("toggle off", () => NativeUi.Toggle(box, "Not ticked", false, v => Heard.Add($"toggle off {v}")).Place(190f, 226f, 180f));
        Add("slider", () => NativeUi.Slider(box, 30f, 0f, 100f, v => Heard.Add($"slider {v:0}"), whole: true).Place(400f, 236f, 300f));
        Add("dropdown", () => NativeUi.Dropdown(box, new[] { "Easy", "Normal", "Hard" }, 1, i => Heard.Add($"dropdown {i}")).Place(0f, 284f));
        Add("long dropdown", () => NativeUi.Dropdown(box, Enumerable.Range(1, 40).Select(i => $"Choice {i}").ToArray(), 20, i => Heard.Add($"long dropdown {i}")).Place(220f, 284f));
        Add("search box", () => NativeUi.SearchBox(box, v => Heard.Add($"search box {v}"), "Search").Place(440f, 288f, 260f));
        Add("text box", () => NativeUi.TextBox(box, "Some words", v => Heard.Add($"text box {v}")).Place(0f, 346f));
        Add("empty text box", () => NativeUi.TextBox(box, "", v => Heard.Add($"empty text box {v}"), "Type here").Place(370f, 346f, 330f));

        Title(0f, 412f, "Tabs, tables and page numbers");
        Add("tabs", () => NativeUi.Tabs(box, new[] { "Players", "Staff", "Free agents" }, 0, i => Heard.Add($"tab {i}")).Place(0f, 450f));
        Add("table", () => Table(box).Place(0f, 500f));
        Add("page numbers", () => NativeUi.PageNumbers(box, 17, 3, p => Heard.Add($"page {p}")).Place(120f, 762f));

        Title(right, 0f, "Panels and graphs");
        Add("graph", () => NativeUi.Graph(box, "A graph", new[] { ("Jan", 12.0), ("Feb", 30.0), ("Mar", 22.0), ("Apr", 41.0), ("May", 35.0), ("Jun", 38.0) }, 736f, 250f).Place(right, 48f));
        Add("panel", () => NativeUi.Panel(box, "A panel with a title").Place(right, 320f, 400f, 250f));
        Add("stars", () => NativeUi.Stars(box, 3.5f).Place(right + 20f, 380f, 126f, 33f));
        Add("meter", () => NativeUi.Meter(box, 0.85f).Place(right + 20f, 430f, 300f));
        Add("low meter", () => NativeUi.Meter(box, 0.2f).Place(right + 20f, 460f, 300f));
        Add("logo", () => NativeUi.Logo(box, GlobalValues.DataTeam, open: true).Place(right + 20f, 496f));
        Add("photo", () => NativeUi.Photo(box, player, open: true).Place(right + 90f, 496f));
        Add("flag", () => NativeUi.Flag(box, player.Country).Place(right + 160f, 496f));
        Add("plain panel", () => NativeUi.Panel(box).Place(right, 590f, 400f, 146f));
        Add("scroll", () =>
        {
            var list = NativeUi.Scroll(box, 370f, 116f, 10 * 40f).Place(right + 15f, 605f);
            for (var i = 0; i < 10; i++) NativeUi.Toggle(list.Content, $"Line {i + 1} of a long list", i % 3 == 0, v => Heard.Add($"line {v}")).Place(0f, i * 40f);
            return list;
        });
        Add("bubble", () => NativeUi.Bubble(box, 280f, panel =>
        {
            panel.Table(new("", 44f), new("In a bubble"), new("Rating", 70f, Right: true));
            foreach (var someone in GlobalValues.DataTeam.GetAllPlayers().Snapshot().Take(2)) panel.Row(new Cell[] { Cell.Player(someone.Id), someone.Nick, $"{someone.Rating:0.0}" });
        }).Place(right + 440f, 740f));
        Add("card", () => NativeUi.PlayerCard(box, player, () => Heard.Add("card"), ("Active", ButtonColor.Green), ("Calm", ButtonColor.Yellow)).Place(right + 440f, 320f));

        void Title(float x, float y, string text) => Add($"heading {text}", () => NativeUi.Heading(box, text).Place(x, y));
        void Add(string name, Func<NativePart> make)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Parts[name] = make();
            Took[name] = watch.Elapsed.TotalMilliseconds;
        }
    }

    private static NativeTable Table(RectTransform box)
    {
        var table = NativeUi.Table(box, 700f, new Column[] { new("", 50f), new("Player"), new("Rating", 110f, Right: true), new("Age", 90f, Right: true), new("Role", 120f, Right: true) }, By);
        var players = GlobalValues.DataTeam.GetAllPlayers().Snapshot();
        foreach (var player in players.Take(5))
            table.Row(new Cell[] { Cell.Player(player.Id), player.Nick, player.Rating.ToString("0.0"), $"{player.Age}", player.MainRole.ToString() }, marked: player == players[0], onClick: () => Heard.Add($"row {player.Nick}"));
        return table;
    }

    internal static void OpenWindow()
    {
        var window = Window = NativeUi.Window("A window of your own", 700f, 420f);
        window.Closed += () => Heard.Add("window closed");
        NativeUi.Heading(window.Content, "Every part works here too");
        NativeUi.Dropdown(window.Content, new[] { "One", "Two", "Three" }, 0, i => Heard.Add($"window dropdown {i}")).Place(0f, 60f);
        NativeUi.Slider(window.Content, 0.4f, 0f, 1f, v => Heard.Add($"window slider {v:0.0}")).Place(0f, 130f, 400f);
        NativeUi.Toggle(window.Content, "Tick me", false, v => Heard.Add($"window toggle {v}")).Place(0f, 170f);
        NativeUi.Button(window.Content, "Ask", () => NativeUi.Ask("Sell everyone?", "This is the game's own question window, with your words.", () => Heard.Add("yes")), ButtonColor.Cyan).Place(180f, 280f, 130f);
        NativeUi.Button(window.Content, "Close", window.Close, ButtonColor.Red).Place(330f, 280f, 130f);
    }

    /// <summary>Makes each part many times, and says what one costs once there is a first copy.</summary>
    private static IEnumerable<Wait> Cost()
    {
        Gallery();
        yield return Wait.Until(() => IsShown, "the page");
        foreach (var (name, first) in Took.ToList()) Print($"{name}: {first:0.00} ms on this drawing, {Parts[name].Rect.GetComponentsInChildren<Transform>(true).Length} objects{(Parts[name].IsNative ? "" : ", DRAWN")}");
        var whole = Took.Values.Sum();
        var totals = new Dictionary<string, double>();
        const int times = 30;
        for (var i = 0; i < times; i++)
        {
            var box = Ui.Empty(Overlay.Root, "Cost");
            Fill(box);
            foreach (var (name, took) in Took) totals[name] = totals.GetValueOrDefault(name) + took;
            Ui.Remove(box);
            yield return Wait.Pause(0f);
        }
        Print("Average of " + times + ": " + string.Join(", ", totals.Select(t => $"{t.Key} {t.Value / times:0.00}")));
        Print($"The whole page: {whole:0.0} ms the first time, {totals.Values.Sum() / times:0.0} ms after that");

        // The options menu is made of the same parts, or of drawn ones in the System style.
        var style = Look.Style;
        foreach (var look in new[] { MenuStyle.EM26, MenuStyle.System })
        {
            Look.Style = look;
            foreach (var page in ModMenu.Pages.SelectMany(p => p.SubPages).Where(p => p.Rows.Count > 0).OrderByDescending(p => p.Rows.Count).Take(3))
            {
                ModMenu.Open(page);
                yield return Wait.Pause(0f);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                for (var i = 0; i < 10; i++) ModMenu.Refresh();
                Print($"The {page.Title} page of the menu, {page.Rows.Count} rows, {look}: {watch.Elapsed.TotalMilliseconds / 10:0.0} ms");
                ModMenu.Close();
                yield return Wait.Pause(0f);
            }
        }
        Look.Style = style;

        Parts.Clear();
        Gallery();
        yield return Wait.Until(() => IsShown, "the page");

        // How much longer a frame takes with all of it on screen than with the same page empty.
        var limit = Application.targetFrameRate;
        Application.targetFrameRate = -1;
        var frames = new List<float>[] { new(), new() };
        try
        {
            for (var round = 0; round < 6; round++)
            {
                foreach (var part in Parts.Values) part.Visible = round % 2 == 1;
                yield return Wait.Pause(0.3f);
                for (var i = 0; i < 200; i++) { yield return Wait.Pause(0f); frames[round % 2].Add(Time.unscaledDeltaTime * 1000f); }
            }
        }
        finally { Application.targetFrameRate = limit; }
        float Usual(List<float> all) => all.OrderBy(f => f).ElementAt(all.Count / 2);
        Print($"A frame takes {Usual(frames[0]):0.00} ms with the page empty and {Usual(frames[1]):0.00} ms with every part on it");
    }

    internal static string PathOf(Transform item)
    {
        var path = item.name;
        for (var up = item.parent; up != null; up = up.parent) path = up.name + "/" + path;
        return path;
    }

    private static string TypeName(Component part) => part.GetIl2CppType().Name;

    private static void Census(string type, string text)
    {
        var found = Resources.FindObjectsOfTypeAll<MonoBehaviour>().Where(b => b != null && TypeName(b) == type).ToList();
        Print($"{found.Count} of {type}");
        string Look(MonoBehaviour part)
        {
            var image = part.GetComponent<Image>();
            var rect = part.transform.TryCast<RectTransform>();
            var others = string.Join(" ", part.GetComponents<Component>().Select(TypeName).Where(n => n is not ("RectTransform" or "CanvasRenderer") && n != type));
            return FormattableString.Invariant($"{image?.sprite?.name ?? "-"} | {part.name} | {rect?.rect.width:0}x{rect?.rect.height:0} | {others}");
        }
        foreach (var group in found.GroupBy(Look).OrderByDescending(g => g.Count()))
        {
            var first = group.OrderByDescending(p => p.gameObject.activeInHierarchy).First();
            var line = $"{group.Count()}x {group.Key} | {PathOf(first.transform)}{(first.gameObject.activeInHierarchy ? "" : " (off)")}";
            if (line.Contains(text, StringComparison.OrdinalIgnoreCase)) Print(line);
        }
    }

    private static void Dump(string path, int depth)
    {
        var root = Resources.FindObjectsOfTypeAll<RectTransform>().Where(r => PathOf(r).Contains(path, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(r => r.gameObject.activeInHierarchy).ThenBy(r => PathOf(r).Length).FirstOrDefault();
        if (root == null) Fail($"nothing is called {path}");
        var lines = new List<string> { PathOf(root!) };
        Show(root!, 0);
        File.AppendAllLines(Path.Combine(Paths.BepInExRootPath, "test-dump.txt"), lines.Append(""));
        Print($"{lines.Count} lines about {lines[0]}");

        void Show(Transform item, int level)
        {
            var rect = item.TryCast<RectTransform>();
            var parts = item.GetComponents<Component>().Select(TypeName).Where(n => n is not ("RectTransform" or "CanvasRenderer"));
            var words = item.GetComponent<TMP_Text>();
            var image = item.GetComponent<Image>();
            lines.Add(FormattableString.Invariant($"{new string(' ', level * 2)}{item.name}{(item.gameObject.activeSelf ? "" : " (off)")} {rect?.rect.width:0}x{rect?.rect.height:0} at {rect?.anchoredPosition.x:0},{rect?.anchoredPosition.y:0} anchors {rect?.anchorMin.x:0.##},{rect?.anchorMin.y:0.##}-{rect?.anchorMax.x:0.##},{rect?.anchorMax.y:0.##} [{string.Join(" ", parts)}]")
                + (words == null ? "" : FormattableString.Invariant($" '{words.text}' {words.fontSize} {words.font?.name} #{ColorUtility.ToHtmlStringRGBA(words.color)}"))
                + (image == null ? "" : $" image {image.sprite?.name ?? "none"} {image.type} #{ColorUtility.ToHtmlStringRGBA(image.color)}{(image.enabled ? "" : " (off)")}{(image.raycastTarget ? " ray" : "")} {(image.material == null || image.material.name.StartsWith("Default UI") ? "" : "material " + image.material.name)} x{image.pixelsPerUnitMultiplier}"));
            if (level < depth) for (var i = 0; i < item.childCount; i++) Show(item.GetChild(i), level + 1);
        }
    }
}
