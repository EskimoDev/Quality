using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static QualityLib.TestTools.NativeCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Uses the copies of the game's interface parts with the mouse, the way a player would.</summary>
internal static class NativeTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Tests.Register("native: every part is a clean copy", Mod, Copies);
        Tests.Register("native: copies work with the mouse", Mod, () => Used(MenuStyle.EM26));
        Tests.Register("native: drawn parts work the same", Mod, () => Used(MenuStyle.System));
        Tests.Register("native: windows and questions", Mod, () => Windows(MenuStyle.EM26));
        Tests.Register("native: drawn windows", Mod, () => Windows(MenuStyle.System));
        Tests.Register("native: in the options menu", Mod, InMenu);
        Tests.Register("native: Escape in a window", Mod, EscapeKey);
        Tests.Register("native: page buttons leave with their page", Mod, Buttons);
        Tests.Register("native: a part that can't be copied", Mod, Broken);
        Tests.Register("native: a page stays as it is while the clock runs", Mod, Clock);
        Tests.Register("native: in the main menu and after it", Mod, MainMenu, fresh: true);
    }

    private static IEnumerable<Wait> Open(MenuStyle style)
    {
        Set(Mod, "Look:Style", style);
        Gallery();
        yield return Wait.Pause(0f);
        yield return Wait.Until(() => IsShown, "the page with parts");
        yield return Wait.Pause(0.3f);
        Heard.Clear();
    }

    private static IEnumerable<Wait> Copies()
    {
        foreach (var wait in Open(MenuStyle.EM26)) yield return wait;
        var drawn = Parts.Where(p => !p.Value.IsNative).Select(p => p.Key).ToList();
        Check(drawn.Count == 0, $"drawn instead of copied: {string.Join(", ", drawn)}");
        var allowed = new[] { nameof(StyledDropdown), nameof(ImageLoader), nameof(StatusTooltip), nameof(PaginationWithNumbers), nameof(PaginationButton), nameof(DiagramController), nameof(DiagramWithGradLine), nameof(LineWithGrad) };
        foreach (var (name, part) in Parts)
            foreach (var script in part.Rect.GetComponentsInChildren<MonoBehaviour>(true))
                if (script.GetIl2CppType() is var type && type.Namespace is not ("UnityEngine.UI" or "TMPro") && !allowed.Contains(type.Name)) throw new TestFailed($"{type.Name} is still on the {name}");
        // The words of the original would show through in another language or on another page.
        foreach (var (name, words) in new[] { ("toggle on", "Ticked"), ("button Green", "Green"), ("badge Red", "Red"), ("text box", "Some words") })
            Check(Parts[name].Rect.GetComponentsInChildren<TMP_Text>().Any(t => t.text.StartsWith(words)), $"the {name} doesn't say {words}");
    }

    private static IEnumerable<Wait> Used(MenuStyle style)
    {
        foreach (var wait in Open(style)) yield return wait;
        Same(style == MenuStyle.EM26, Parts["slider"].IsNative, "being a copy");

        Press(Parts["button Red"].Rect);
        Said("button Red");
        Press(Parts["toggle on"].Rect.GetComponentInChildren<Toggle>().GetComponent<RectTransform>());
        Said("toggle on False");
        Press(Parts["toggle off"].Rect, 0.5f); // On the words.
        Said("toggle off True");
        Same(true, ((NativeControl<bool>)Parts["toggle off"]).Value, "the ticked box");
        ((NativeControl<bool>)Parts["toggle off"]).Value = false;
        Said();

        Press(Parts["slider"].Rect, 0.75f);
        var slid = ((NativeControl<float>)Parts["slider"]).Value;
        Check(slid is > 70f and < 80f, $"a click at three quarters put the slider on {slid}");
        Check(Heard.Count > 0 && Heard[^1] == $"slider {slid:0}", "the slider didn't report it");
        Heard.Clear();

        Press(Parts["tabs"].Rect, 0.5f);
        Said("tab 1");
        Same(1, ((NativeControl<int>)Parts["tabs"]).Value, "the open tab");
        Press(Parts["tabs"].Rect, 0.5f);
        Said(); // It is open already.

        Press(Parts["dropdown"].Rect);
        yield return Wait.Pause(0.4f);
        PressWords("Hard");
        yield return Wait.Pause(0.3f);
        Said("dropdown 2");
        Same(2, ((NativeControl<int>)Parts["dropdown"]).Value, "the picked choice");
        Check(Parts["dropdown"].Rect.GetComponentsInChildren<TMP_Text>().Any(t => t.text == "Hard"), "the box doesn't show the choice");

        var typed = Parts["text box"].Rect.GetComponentInChildren<TMP_InputField>();
        typed.text = "Other words";
        typed.onEndEdit.Invoke(typed.text);
        typed.onEndEdit.Invoke(typed.text);
        Said("text box Other words"); // Once, as nothing changed the second time.
        var search = Parts["search box"].Rect.GetComponentInChildren<TMP_InputField>();
        search.text = "ab";
        Said("search box ab");
        if (style == MenuStyle.EM26)
        {
            Press(Native.Inside(Parts["search box"].Rect, "Clear btn"));
            Said("search box ");
        }

        var scroll = Parts["scroll"].Rect.GetComponentInChildren<ScrollRect>();
        var top = scroll.verticalNormalizedPosition;
        var wheel = new PointerEventData(EventSystem.current) { position = Middle(Parts["scroll"].Rect, 0.9f), scrollDelta = new Vector2(0f, -3f) };
        ExecuteEvents.ExecuteHierarchy(Hit(wheel.position), wheel, ExecuteEvents.scrollHandler);
        yield return Wait.Pause(0.1f);
        Check(top > 0.99f && scroll.verticalNormalizedPosition < 0.9f, $"the wheel moved the list from {top:0.00} to {scroll.verticalNormalizedPosition:0.00}");

        PressWords(style == MenuStyle.EM26 ? "5" : ">", Parts["page numbers"].Rect);
        Said(style == MenuStyle.EM26 ? "page 5" : "page 4");

        var pages = (NativePages)Parts["page numbers"];
        pages.Pages = 4;
        Same(4, pages.Page, "the open page when there are fewer");
        pages.Page = 2;
        Said();

        var table = Parts["table"].Rect;
        var (before, ratings) = (Order(table), Order(table, 1));
        PressWords("Rating", table);
        yield return BuiltInCommands.Ready(() => !Order(table).SequenceEqual(before), 0.1f);
        // By the numbers, because players with the same rating stay in the order they had.
        Check(Order(table, 1).SequenceEqual(ratings.AsEnumerable().Reverse()), $"a click on Rating changed {string.Join(", ", ratings)} to {string.Join(", ", Order(table, 1))}");
        PressWords("Rating", table);
        var first = Order(table)[0];
        PressWords(first, table);
        Said($"row {first}");
        Press(Native.Inside(Parts["card"].Rect, "Card photo"));
        Said("card");

        Parts["button Red"].Enabled = false;
        Press(Parts["button Red"].Rect);
        Said();

        // The cornered box, in place of the game's tooltip.
        var pointer = Hover(Parts["window button"].Rect);
        yield return Wait.Pause(0.2f);
        CheckTooltip("Opens a window of your own.", style == MenuStyle.EM26);
        ExecuteEvents.ExecuteHierarchy(Parts["window button"].Rect.gameObject, pointer, ExecuteEvents.pointerExitHandler);
        yield return Wait.Pause(0.2f);
        Check(Tooltips.Shown == null, "the tooltip stayed");

        // Nothing on a meter or photo catches the mouse, so the tooltip has to see to that.
        Parts["low meter"].Tooltip("Low");
        yield return Wait.Pause(0.1f);
        Hover(Parts["low meter"].Rect);
        yield return Wait.Pause(0.2f);
        CheckTooltip("Low", style == MenuStyle.EM26);
        // It goes with its part, also if the mouse never left.
        Parts["low meter"].Visible = false;
        yield return Wait.Pause(0.1f);
        Check(Tooltips.Shown == null, "the tooltip stayed without its part");
    }

    /// <summary>The box is there with the text, inside the screen and out of the mouse's way.</summary>
    internal static void CheckTooltip(string text, bool native = true)
    {
        var box = Tooltips.Shown ?? throw new TestFailed($"there is no tooltip \"{text}\"");
        Check(box.Exists && box.Rect.gameObject.activeInHierarchy, "the tooltip is hidden");
        Same(native, box.IsNative, "the tooltip being the game's box");
        var texts = box.Rect.GetComponentsInChildren<TMP_Text>().Select(t => t.text).ToList();
        Check(texts.Contains(text), $"the tooltip shows \"{string.Join(" | ", texts)}\" and not \"{text}\"");
        Check(!box.Rect.GetComponent<CanvasGroup>().blocksRaycasts, "the tooltip catches the mouse");
        var screen = box.Rect.parent.GetComponent<RectTransform>();
        foreach (var corner in new[] { box.Rect.rect.min, box.Rect.rect.max })
        {
            var at = (Vector2)screen.InverseTransformPoint(box.Rect.TransformPoint(corner));
            Check(at.x >= screen.rect.xMin - 1f && at.x <= screen.rect.xMax + 1f && at.y >= screen.rect.yMin - 1f && at.y <= screen.rect.yMax + 1f, $"the tooltip leaves the screen at {at}");
        }
        var game = TooltipController.Instance;
        Check(game == null || !game.tooltipRect.gameObject.activeInHierarchy, "the game's tooltip shows too");
    }

    private static IEnumerable<Wait> Windows(MenuStyle style)
    {
        foreach (var wait in Open(style)) yield return wait;
        try
        {
            Press(Parts["window button"].Rect);
            yield return Wait.Pause(0.4f);
            var window = Window!;
            Same(style == MenuStyle.EM26, window.IsNative, "being a copy");
            Check(window.IsOpen && GamePages.IsCovered() && !GamePages.Open("home"), "the page behind the window can be used");
            var behind = Hit(Middle(Parts["heading Buttons and badges"].Rect, 0.5f));
            Check(behind != null && behind.transform.IsChildOf(window.Rect), $"a click beside the window lands on {behind?.name}");
            Press(window.Content.Find("Dropdown").GetComponent<RectTransform>());
            yield return Wait.Pause(0.4f);
            PressWords("Three");
            yield return Wait.Pause(0.3f);
            Said("window dropdown 2");
            Press(window.Content.Find("Ask").GetComponent<RectTransform>());
            yield return Wait.Pause(0.5f);
            var question = PopupCreator.Instance._popupYesNo;
            Check(question.gameObject.activeInHierarchy && question._title.text == "Sell everyone?", "the question didn't open");
            Press(question.GetComponentsInChildren<Button>().Last().GetComponent<RectTransform>());
            yield return Wait.Pause(0.5f);
            Said("yes");
            Press(Native.Inside(window.Rect, "Close"));
            Said("window closed");
            yield return Wait.Pause(0f);
            Check(!window.IsOpen && !window.Exists && !GamePages.IsCovered(), "the window is still there");
            Check(GamePages.Open("home"), "the pages can't be used after the window");
        }
        finally
        {
            PopupCreator.Instance._popupYesNo.gameObject.SetActive(false);
            Window?.Close();
        }
    }

    /// <summary>The menu lies above everything of the game's, so its lists have to come along.</summary>
    private static IEnumerable<Wait> InMenu()
    {
        Set(Mod, "Look:Style", MenuStyle.EM26);
        var picked = -1;
        NativeControl<int> list = null!;
        ModMenu.Open(ModMenu.Window(Plugin.Id, "Parts in the menu").Panel(panel => panel.Box(200f, box =>
        {
            list = NativeUi.Dropdown(box, new[] { "First", "Second", "Third" }, 0, i => picked = i);
        })));
        try
        {
            yield return Wait.Pause(0.2f);
            Check(list.IsNative, "drawn instead of copied");
            Press(list.Rect);
            yield return Wait.Pause(0.4f);
            PressWords("Second");
            yield return Wait.Pause(0.3f);
            Same(1, picked, "the picked choice");
        }
        finally { ModMenu.Close(); }
    }

    private static IEnumerable<Wait> EscapeKey()
    {
        foreach (var wait in Open(MenuStyle.EM26)) yield return wait;
        OpenWindow();
        var window = Window!;
        void Escape() => NativeWindow.Tick(key => key == KeyCode.Escape);
        try
        {
            yield return Wait.Pause(0.4f);
            Press(window.Content.Find("Dropdown").GetComponent<RectTransform>());
            yield return Wait.Pause(0.4f);
            Check(StyledDropdown.IsListOpen, "the list didn't open");
            Escape();
            Check(window.IsOpen, "Escape closed the window behind an open list");
            StyledDropdown.CloseList();
            yield return Wait.Pause(0.2f);
            NativeUi.Ask("Really?", "A question in front.", () => { });
            yield return Wait.Pause(0.3f);
            Escape();
            Check(window.IsOpen, "Escape closed the window behind a question");
            PopupCreator.Instance._popupYesNo.Close();
            yield return Wait.Until(() => !PopupCreator.Instance._popupYesNo.gameObject.activeInHierarchy, "the question to close", 5f);
            Escape();
            Check(!window.IsOpen, "Escape didn't close the window");
            Said("window closed");
        }
        finally
        {
            PopupCreator.Instance._popupYesNo.gameObject.SetActive(false);
            window.Close();
        }
    }

    private static IEnumerable<Wait> Buttons()
    {
        ShowButtons = true;
        Set(Mod, "SquadPage", false); // The places of the buttons are for the game's own page.
        try
        {
            foreach (var style in new[] { MenuStyle.EM26, MenuStyle.System })
            {
                Set(Mod, "Look:Style", style);
                if (GamePages.Current != "home") MainWindows._instance.SwitchWindows("home");
                yield return Wait.Pause(0.3f);
                Check(Shown("Page button") == null && Shown("On the page") == null, "a Squad button is on Home");
                Heard.Clear();
                MainWindows._instance.SwitchWindows("squad");
                yield return Wait.Pause(0f);
                Check(Shown("Page button") != null && Shown("On the page") != null, "the buttons missed the first frame of Squad");
                yield return Wait.Pause(0.4f);
                Press(Shown("Page button")!);
                Press(Shown("On the page")!);
                Said("page button", "button on the page");
                GamePages.OpenTeam(Experiments.Rivals().First());
                yield return Wait.Pause(0f);
                yield return Wait.Pause(0f);
                Check(Shown("Page button") == null && Shown("On the page") != null, "a button for the own team is on another team's Squad");
                MainWindows._instance.SwitchWindows("squad");
                yield return Wait.Pause(0.3f);
                Check(Shown("Page button") != null, "the button didn't come back with the own team");
                ShowButtons = false;
                yield return Wait.Until(() => Shown("Page button") == null && Shown("On the page") == null, "the buttons to follow their own condition", 5f);
                ShowButtons = true;
                yield return Wait.Until(() => Shown("Page button") != null, "the buttons to come back", 5f);
                MainWindows._instance.SwitchWindows("home");
                yield return Wait.Pause(0f);
                Check(Shown("Page button") == null, "the button was still there a frame after Squad closed");
                // The game keeps the last pages far off to the side instead of closing them.
                var left = Shown("On the page");
                Check(left == null || Middle(left, 0.5f).x > Screen.width, "the button on the page is still on screen");
            }
        }
        finally { ShowButtons = false; }
    }

    /// <summary>The game's clock goes on while nothing happens. Drawing a page again for that would take what the player is typing away.</summary>
    private static IEnumerable<Wait> Clock()
    {
        foreach (var wait in Open(MenuStyle.EM26)) yield return wait;
        var button = Parts["button Green"];
        var date = GlobalValues.CurrentDate;
        try
        {
            GlobalValues.CurrentDate = date.AddMinutes(date.Hour == 23 ? -1 : 1);
            yield return Wait.Pause(0.2f);
            Check(button.Exists, "the page was drawn again after a minute");
        }
        finally { GlobalValues.CurrentDate = date; }
    }

    private static IEnumerable<Wait> Broken()
    {
        yield return Wait.Pause(0f);
        var asked = 0;
        for (var i = 0; i < 2; i++)
            Check(Native.Take("Test part", Overlay.Root, () => { asked++; throw new InvalidOperationException("the game changed"); }, _ => { }) == null, "a broken part was copied");
        Same(1, asked, "tries before it is drawn instead");
        Check(Native.Take("Nothing", Overlay.Root, () => null, _ => { }) == null, "nothing was copied");
        var button = NativeUi.Button(Overlay.Root, "Still fine", () => { });
        try { Check(button.IsNative, "one broken part took the others down"); }
        finally { button.Remove(); }
    }

    private static IEnumerable<Wait> MainMenu()
    {
        foreach (var wait in Open(MenuStyle.EM26)) yield return wait;
        foreach (var wait in BuiltInCommands.MainMenu()) yield return wait;
        Heard.Clear();
        var part = NativeUi.Button(Overlay.Root, "In the menu", () => Heard.Add("menu"));
        yield return Wait.Pause(0.2f);
        var picture = part.Rect.GetComponent<Image>().sprite;
        Check(part.IsNative && picture != null && picture.texture != null, "the copied button lost its picture in the main menu");
        part.Tooltip("Nothing shows this here.");
        Hover(part.Rect); // There may be no tooltips here, but it must not break either.
        Press(part.Rect);
        Said("menu");
        part.Remove();
        var window = NativeUi.Window("In the menu", 500f, 300f);
        yield return Wait.Pause(0.2f);
        Check(window.IsOpen && window.Content.gameObject.activeInHierarchy, "no window in the main menu");
        window.Close();
        NativeUi.Ask("In the menu", "Is there a question here too?", () => Heard.Add("menu yes"));
        yield return Wait.Pause(0.2f);
        Check(ModMenu.IsOpen, "no question in the main menu");
        Press(Shown("Yes") ?? throw new TestFailed("the question has no Yes"));
        Said("menu yes");
        Check(!ModMenu.IsOpen, "the question stayed open");
        foreach (var wait in BuiltInCommands.Fresh(null)) yield return wait;
        foreach (var wait in Open(MenuStyle.EM26)) yield return wait;
        Check(Parts.Values.All(p => p.IsNative), $"drawn after coming back: {string.Join(", ", Parts.Where(p => !p.Value.IsNative).Select(p => p.Key))}");
        Press(Parts["button Green"].Rect);
        Said("button Green");
    }

    private static RectTransform? Shown(string name) => BuiltInCommands.Active<Button>().FirstOrDefault(b => b.name == name)?.GetComponent<RectTransform>();

    private static List<string> Order(RectTransform table, int column = 0) => table.GetComponentsInChildren<RectTransform>().Where(r => r.name == "TableRow").OrderByDescending(r => r.anchoredPosition.y)
        .Select(r => r.GetComponentsInChildren<TMP_Text>().OrderBy(t => t.rectTransform.anchoredPosition.x).ElementAt(column).text).ToList();

    private static void Said(params string[] expected)
    {
        Same(string.Join("; ", expected), string.Join("; ", Heard), "what was reported");
        Heard.Clear();
    }

    internal static Vector2 Middle(RectTransform rect, float across)
    {
        var canvas = rect.GetComponentInParent<Canvas>().rootCanvas;
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        return RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(new Vector2(Mathf.Lerp(rect.rect.xMin, rect.rect.xMax, across), rect.rect.center.y)));
    }

    internal static PointerEventData Hover(RectTransform rect)
    {
        var pointer = new PointerEventData(EventSystem.current) { position = Middle(rect, 0.5f) };
        ExecuteEvents.ExecuteHierarchy(Hit(pointer.position), pointer, ExecuteEvents.pointerEnterHandler);
        return pointer;
    }

    internal static GameObject? Hit(Vector2 point)
    {
        var hits = new Il2CppSystem.Collections.Generic.List<RaycastResult>();
        EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, hits);
        return hits.Count > 0 ? hits[0].gameObject : null;
    }

    /// <summary>A click with everything a real one goes through: it only counts if nothing lies on top.</summary>
    /// <param name="on">A part of it to put the mouse on. Without one that is its middle.</param>
    internal static void Press(RectTransform rect, float across = 0.5f, RectTransform? on = null) => LetGo(Hold(rect, across, on));

    /// <summary>The first half of a click. A real one lasts some frames, and what was pressed has to be there until <see cref="LetGo"/>.</summary>
    internal static (GameObject Hit, PointerEventData Pointer) Hold(RectTransform rect, float across = 0.5f, RectTransform? on = null)
    {
        var point = Middle(on ?? rect, across);
        var hit = Hit(point);
        Check(hit != null && hit.transform.IsChildOf(rect), $"a click on {rect.name} lands on {(hit == null ? "nothing" : PathOf(hit.transform))}");
        var pointer = new PointerEventData(EventSystem.current) { position = point, pressPosition = point, button = PointerEventData.InputButton.Left, clickCount = 1 };
        var hits = new Il2CppSystem.Collections.Generic.List<RaycastResult>();
        EventSystem.current.RaycastAll(pointer, hits);
        pointer.pointerCurrentRaycast = pointer.pointerPressRaycast = hits[0];
        ExecuteEvents.ExecuteHierarchy(hit, pointer, ExecuteEvents.pointerDownHandler);
        return (hit!, pointer);
    }

    internal static void LetGo((GameObject Hit, PointerEventData Pointer) press)
    {
        Check(press.Hit != null, "what was pressed was gone before the mouse was let go");
        ExecuteEvents.ExecuteHierarchy(press.Hit, press.Pointer, ExecuteEvents.pointerUpHandler);
        ExecuteEvents.ExecuteHierarchy(press.Hit, press.Pointer, ExecuteEvents.pointerClickHandler);
    }

    private static void PressWords(string words, RectTransform? inside = null)
    {
        var text = BuiltInCommands.Active<TMP_Text>().Where(t => (inside == null || t.transform.IsChildOf(inside)) && System.Text.RegularExpressions.Regex.Replace(t.text, "<.*?>", "") == words)
            .Select(t => t.rectTransform).FirstOrDefault(t => Hit(Middle(t, 0.5f)) is { } hit && (hit.transform.IsChildOf(t) || t.IsChildOf(hit.transform)));
        Check(text != null, $"nothing to click says {words}");
        var target = text!;
        while (target.GetComponent<Selectable>() == null && target.parent != null && target.parent.TryCast<RectTransform>() is { } up && target != inside && !Hit(Middle(text!, 0.5f))!.transform.IsChildOf(target)) target = up;
        Press(target == text ? text! : target, 0.5f);
    }
}
