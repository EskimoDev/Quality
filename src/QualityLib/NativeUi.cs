using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>The colours the game has buttons and badges in. Grey is for buttons that matter less, such as one in every row of a list.</summary>
public enum ButtonColor { Green, Cyan, Red, Yellow, Orange, Purple, Blue, Grey }

/// <summary>The icons of the rows in the game's Contract box.</summary>
public enum ContractIcon { Document, Coins, Calendar, Envelope }

/// <summary>A row of <see cref="NativeUi.ContractBox"/>.</summary>
/// <param name="Color">The colour of the value, or null for the game's.</param>
public sealed record ContractLine(ContractIcon Icon, string Label, string Value, Color? Color = null);

/// <summary>Something made with <see cref="NativeUi"/>.</summary>
public class NativePart
{
    private readonly float _glow;

    internal NativePart(RectTransform rect, bool isNative, float glow = 0f) => (Rect, IsNative, _glow) = (rect, isNative, glow);

    /// <summary>The part itself, to move, size or add to in ways of your own.</summary>
    public RectTransform Rect { get; }

    /// <summary>True for a copy of the game's own part, false if the library had to draw it.</summary>
    public bool IsNative { get; private protected set; }

    /// <summary>False once it was removed, or the page it was on is gone.</summary>
    public bool Exists => Rect != null;

    /// <summary>Greys a button or control out, so that the player can't use it.</summary>
    public bool Enabled
    {
        get => Rect.GetComponentsInChildren<Selectable>(true).FirstOrDefault()?.interactable ?? true;
        set
        {
            foreach (var control in Rect.GetComponentsInChildren<Selectable>(true)) control.interactable = value;
            var group = Rect.GetComponent<CanvasGroup>() ?? Rect.gameObject.AddComponent<CanvasGroup>();
            group.alpha = value ? 1f : 0.45f;
        }
    }

    public bool Visible { get => Rect.gameObject.activeSelf; set => Rect.gameObject.SetActive(value); }

    public void Remove() => Ui.Remove(Rect);

    internal void Put(float x, float y, float? width, float? height)
    {
        var size = Rect.sizeDelta;
        Ui.Place(Rect, x - _glow, y - _glow, width + 2f * _glow ?? size.x, height + 2f * _glow ?? size.y);
    }

    internal Vector2 Seen => Rect.sizeDelta - 2f * _glow * Vector2.one;
}

/// <summary>Words on the page, such as a heading or a badge.</summary>
public sealed class NativeText : NativePart
{
    private readonly TMP_Text _text;

    internal NativeText(RectTransform rect, bool isNative, TMP_Text text, float glow = 0f) : base(rect, isNative, glow) => _text = text;

    public string Text { get => _text.text; set => _text.text = value; }
}

/// <summary>The numbers below a long table.</summary>
public sealed class NativePages : NativePart
{
    private readonly Action<int, int> _set;
    private int _page, _pages;

    internal NativePages(RectTransform rect, bool isNative, int page, int pages, Action<int, int> set) : base(rect, isNative)
    {
        (_page, _pages, _set) = (page, pages, set);
        Set(page, pages);
    }

    /// <summary>The open page, counted from 1. Changing it from code doesn't call your action.</summary>
    public int Page { get => _page; set => Set(value, _pages); }

    /// <summary>How many there are. If there are fewer than before, the last one opens.</summary>
    public int Pages { get => _pages; set => Set(_page, value); }

    private void Set(int page, int pages)
    {
        _pages = Math.Max(1, pages);
        _page = Math.Clamp(page, 1, _pages);
        _set(_page, _pages);
    }

    internal void Picked(int page) => _page = page;
}

/// <summary>A button of the game's.</summary>
public sealed class NativeButton : NativePart
{
    private readonly TMP_Text _text;

    internal NativeButton(RectTransform rect, bool isNative, float glow, TMP_Text text) : base(rect, isNative, glow) => _text = text;

    public string Caption { get => _text.text; set => _text.text = value; }
}

/// <summary>A place that scrolls.</summary>
public sealed class NativeScroll : NativePart
{
    internal NativeScroll(RectTransform rect, bool isNative, RectTransform content) : base(rect, isNative) => Content = content;

    /// <summary>Where your parts go. Its size is in <c>sizeDelta</c>.</summary>
    public RectTransform Content { get; }

    /// <summary>How tall everything in it is together.</summary>
    public float ContentHeight { get => Content.sizeDelta.y; set => Ui.SetHeight(Content, value); }
}

/// <summary>Something the player sets, such as a slider or a list.</summary>
public sealed class NativeControl<T> : NativePart
{
    private readonly Func<T> _get;
    private readonly Action<T> _set;

    internal NativeControl(RectTransform rect, bool isNative, Func<T> get, Action<T> set) : base(rect, isNative) => (_get, _set) = (get, set);

    /// <summary>What it is set to now. Changing it from code doesn't call your action.</summary>
    public T Value { get => _get(); set => _set(value); }
}

/// <summary>
/// The game's own interface parts for your mod: real copies, so they look, light up and work the way the player knows. If one can't be
/// copied, because of a game update or in the main menu, or the player chose the System style, the library draws its own instead and
/// everything keeps working.
/// <code>
/// panel.Box(60f, box => NativeUi.Slider(box, volume, 0, 100, v => volume = v).Place(0, 10, 300, 40));
/// </code>
/// Every part starts at the top left of where you put it, in the size the game uses. <see cref="Place{T}"/> moves it. Sizes are for a
/// screen 1920 wide, and the game scales them.
/// </summary>
public static partial class NativeUi
{
    /// <summary>Moves a part, counted from the top left corner of what it is in. A button's glow lies outside its size, as in the game.</summary>
    public static T Place<T>(this T part, float x, float y, float? width = null, float? height = null) where T : NativePart
    {
        part.Put(x, y, width, height);
        return part;
    }

    /// <summary>
    /// Shows a text in a small box like <see cref="Bubble"/> while the mouse is over the part. It is as wide as the text needs, and long texts
    /// wrap.
    /// </summary>
    public static T Tooltip<T>(this T part, string text) where T : NativePart
    {
        CatchMouse(part);
        var tip = part.Rect.GetComponent<StatusTooltip>() ?? part.Rect.gameObject.AddComponent<StatusTooltip>();
        tip.SetStatus(text);
        Tooltips.Take(tip);
        return part;
    }

    /// <summary>Lets the player click a part that isn't a button, such as a text or a picture.</summary>
    public static T Clickable<T>(this T part, Action onClick) where T : NativePart
    {
        CatchMouse(part);
        var button = part.Rect.GetComponent<Button>() ?? part.Rect.gameObject.AddComponent<Button>();
        button.onClick.AddListener((UnityAction)(() => Ui.Safely("a click", onClick)));
        return part;
    }

    /// <summary>The mouse only notices things that can be clicked or say that they catch it.</summary>
    private static void CatchMouse(NativePart part)
    {
        if (part.Rect.GetComponentsInChildren<Graphic>(true).Any(g => g.raycastTarget)) return;
        var catcher = part.Rect.GetComponent<Graphic>();
        if (catcher == null) (catcher = part.Rect.gameObject.AddComponent<Image>()).color = Color.clear;
        catcher.raycastTarget = true;
    }

    /// <summary>A button. Without a width in <see cref="Place{T}"/> it is as wide as its caption needs.</summary>
    public static NativeButton Button(Transform into, string caption, Action onClick, ButtonColor color = ButtonColor.Green)
    {
        Ready();
        const float glow = 8f, height = 44f;
        var rect = Native.Take("Button", into, () => Native.Question?.GetComponentsInChildren<Button>(true).LastOrDefault(), model =>
        {
            model.GetComponent<Button>().onClick = new Button.ButtonClickedEvent();
            var words = model.GetComponentInChildren<TMP_Text>(true);
            (words.fontStyle, words.textWrappingMode) = (words.fontStyle | FontStyles.UpperCase, TextWrappingModes.NoWrap);
            Ui.Fill(words.rectTransform, 15f);
        });
        var native = rect != null;
        TMP_Text text;
        if (rect == null) (rect, text) = Ui.Button(into, caption, caption, Ui.Kind.Main, onClick);
        else
        {
            rect.name = caption;
            text = rect.GetComponentInChildren<TMP_Text>(true);
            rect.GetComponent<Button>().onClick.AddListener((UnityAction)(() => Ui.Safely(caption, onClick)));
            Tint(rect.GetComponent<Image>(), color);
        }
        text.text = caption;
        var width = Mathf.Max(120f, Mathf.Ceil(text.GetPreferredValues(caption.ToUpperInvariant(), 1000f, 0f).x) + 40f);
        return new NativeButton(rect, native, native ? glow : 0f, text).Place(0f, 0f, width, height);
    }

    /// <summary>A tick box with a caption behind it. A click on the words works too.</summary>
    public static NativeControl<bool> Toggle(Transform into, string caption, bool on, Action<bool> onChanged)
    {
        Ready();
        var rect = Native.Take("Toggle", into, () => Native.Page<SettingsWindow>()?._fullScreen?.transform.parent, model =>
        {
            var box = model.GetComponentInChildren<Toggle>(true);
            box.onValueChanged = new Toggle.ToggleEvent();
            box.group = null;
            var row = model.GetComponent<Button>();
            (row.onClick, row.enabled) = (new Button.ButtonClickedEvent(), true); // In the game only the box itself can be clicked.
            var words = model.GetComponentInChildren<TMP_Text>(true);
            words.name = "Caption";
            words.textWrappingMode = TextWrappingModes.NoWrap;
            Native.Size(model, 300f, 40f);
        });
        var native = rect != null;
        if (rect == null)
        {
            rect = Ui.Box(into, "Toggle", Color.clear);
            Native.Size(rect, 300f, 40f);
            var frame = Ui.Framed(rect, "Background", Ui.Kind.Field);
            Ui.Place(frame, 8f, 5f, 30f, 30f);
            var mark = Ui.Text(frame, "<b>X</b>", 20f, Look.Accent, TextAlignmentOptions.Center);
            Ui.Fill(mark.rectTransform, 0f);
            frame.gameObject.AddComponent<Toggle>().graphic = mark;
            var words = Ui.Text(rect, "", 20f, Look.Text);
            words.name = "Caption";
            Ui.Fill(words.rectTransform, 0f);
            words.rectTransform.offsetMin = new Vector2(50f, 0f);
            rect.gameObject.AddComponent<Button>();
        }
        Native.Inside(rect, "Caption").GetComponent<TMP_Text>().text = caption;
        var toggle = rect.GetComponentInChildren<Toggle>(true);
        toggle.SetIsOnWithoutNotify(on);
        toggle.onValueChanged.AddListener((UnityAction<bool>)(Action<bool>)(v => Ui.Safely(caption, () => onChanged(v))));
        rect.GetComponent<Button>().onClick.AddListener((UnityAction)(() => toggle.isOn = !toggle.isOn));
        return new(rect, native, () => toggle.isOn, toggle.SetIsOnWithoutNotify);
    }

    /// <summary>A slider. Your action runs for every step while the player drags it.</summary>
    /// <param name="whole">Only whole numbers.</param>
    public static NativeControl<float> Slider(Transform into, float value, float min, float max, Action<float> onChanged, bool whole = false)
    {
        Ready();
        var rect = Native.Take("Slider", into, () => Native.Page<SettingsWindow>()?._musicSlider, model =>
        {
            model.GetComponent<Slider>().onValueChanged = new Slider.SliderEvent();
            Native.Size(model, 188f, 20f);
        });
        var native = rect != null;
        if (rect == null) Native.Size(rect = Ui.Slider(into), 188f, 20f);
        var slider = rect.GetComponent<Slider>();
        (slider.minValue, slider.maxValue, slider.wholeNumbers) = (min, max, whole);
        slider.SetValueWithoutNotify(value);
        slider.onValueChanged.AddListener((UnityAction<float>)(Action<float>)(v => Ui.Safely("a slider", () => onChanged(v))));
        return new(rect, native, () => slider.value, v => slider.SetValueWithoutNotify(v));
    }

    /// <summary>A box that opens a list to pick one thing from.</summary>
    /// <param name="selected">Which one is chosen, counted from 0.</param>
    public static NativeControl<int> Dropdown(Transform into, IReadOnlyList<string> choices, int selected, Action<int> onChanged) => Dropdown(into, choices, selected, onChanged, null);

    /// <param name="open">Opens the drawn list, for a window that has to know about it. Gets the box, what is chosen now and what to do with the player's pick.</param>
    internal static NativeControl<int> Dropdown(Transform into, IReadOnlyList<string> choices, int selected, Action<int> onChanged, Action<RectTransform, int, Action<int>>? open)
    {
        Ready();
        var rect = TakeDropdown(into);
        if (rect != null)
        {
            var field = rect.GetComponent<TMP_Dropdown>();
            var options = new Il2CppSystem.Collections.Generic.List<string>();
            foreach (var choice in choices) options.Add(choice);
            field.ClearOptions();
            field.AddOptions(options);
            field.SetValueWithoutNotify(selected);
            field.onValueChanged.AddListener((UnityAction<int>)(Action<int>)(i => Ui.Safely("a list", () => onChanged(i))));
            return new(rect, true, () => field.value, i => field.SetValueWithoutNotify(i));
        }

        var now = selected;
        TextMeshProUGUI caption = null!;
        RectTransform? list = null;
        open ??= (from, at, pick) => list = Ui.List(Overlay.Root, from, -540f, choices, at, pick, () => Ui.Remove(list));
        (rect, caption) = Ui.ListBox(into, "Dropdown", () => open(rect!, now, i => { Set(i); onChanged(i); }));
        Native.Size(rect, 200f, 44f);
        Set(selected);
        return new(rect, false, () => now, Set);

        void Set(int index)
        {
            now = index;
            caption.text = index >= 0 && index < choices.Count ? choices[index] : "";
        }
    }

    /// <summary>A box to type one line in. Your action runs when the player presses Enter or clicks elsewhere.</summary>
    /// <param name="hint">Shown in grey while the box is empty.</param>
    public static NativeControl<string> TextBox(Transform into, string value, Action<string> onDone, string hint = "")
    {
        Ready();
        var rect = Native.Take("TextBox", into, () => Native.Find<CreateAcademyPopup>()?._fullNameInput, model =>
        {
            Unhook(model.GetComponent<TMP_InputField>());
            Native.Size(model, 350f, 44f);
        });
        var native = rect != null;
        if (rect == null) Native.Size(rect = Ui.TextBox(into, "TextBox"), 350f, 44f);
        var input = rect.GetComponent<TMP_InputField>();
        var last = value;
        input.SetTextWithoutNotify(value);
        Hint(input, hint);
        input.onEndEdit.AddListener((UnityAction<string>)(Action<string>)(v => Ui.Safely("a text box", () =>
        {
            Hotkeys.EndEdit();
            if (v == last) return;
            last = v;
            onDone(v);
        })));
        return new(rect, native, () => input.text, v => input.SetTextWithoutNotify(last = v));
    }

    /// <summary>The game's search box, with its magnifier and cross. Your action runs for every letter, so keep it quick.</summary>
    public static NativeControl<string> SearchBox(Transform into, Action<string> onTyped, string hint = "")
    {
        Ready();
        var rect = TakeSearchBox(into);
        var native = rect != null;
        if (rect == null) Native.Size(rect = Ui.TextBox(into, "SearchBox"), 200f, 35f);
        var input = rect.GetComponentInChildren<TMP_InputField>(true);
        Hint(input, hint);
        input.onValueChanged.AddListener((UnityAction<string>)(Action<string>)(v => Ui.Safely("a search box", () => onTyped(v))));
        input.onEndEdit.AddListener((UnityAction<string>)(Action<string>)(_ => Hotkeys.EndEdit()));
        if (native) Native.Inside(rect, "Clear btn").GetComponent<Button>().onClick.AddListener((UnityAction)(() => input.text = ""));
        return new(rect, native, () => input.text, v => input.SetTextWithoutNotify(v));
    }

    /// <summary>The words along the top of a page that switch between its parts, with a line under the open one.</summary>
    public static NativeControl<int> Tabs(Transform into, IReadOnlyList<string> names, int selected, Action<int> onChanged) => Tabs(into, names, selected, onChanged, false);

    /// <param name="again">Also reports a click on the tab that is open, for a page that draws itself again then.</param>
    internal static NativeControl<int> Tabs(Transform into, IReadOnlyList<string> names, int selected, Action<int> onChanged, bool again)
    {
        Ready();
        const float gap = 30f, height = 40f;
        var holder = Ui.Empty(into, "Tabs");
        var (x, native, now) = (0f, true, selected);
        var lines = new List<GameObject>();
        for (var i = 0; i < names.Count; i++)
        {
            var (index, name) = (i, names[i]);
            var tab = TakeTab(holder);
            if (tab == null)
            {
                native = false;
                (tab, _) = Ui.Button(holder, name, name, Ui.Kind.Tab, () => { });
                var line = Ui.Layer(tab, "Here", null!, Look.Amber);
                (line.anchorMin, line.anchorMax, line.offsetMin, line.offsetMax) = (Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 4f));
            }
            var words = tab.GetComponentInChildren<TMP_Text>(true);
            (tab.name, words.text) = ($"Tab {name}", name);
            words.textWrappingMode = TextWrappingModes.NoWrap;
            var width = Mathf.Ceil(words.GetPreferredValues(name, 1000f, 0f).x) + (native ? 0f : 28f);
            Ui.Place(tab, x, 0f, width, height);
            x += width + gap;
            lines.Add(Native.Inside(tab, "Here").gameObject);
            tab.GetComponent<Button>().onClick.AddListener((UnityAction)(() => Ui.Safely(name, () =>
            {
                if (now == index && !again) return;
                Set(index);
                onChanged(index);
            })));
        }
        Native.Size(holder, Mathf.Max(0f, x - gap), height);
        Set(selected);
        return new(holder, native, () => now, Set);

        void Set(int index)
        {
            now = index;
            for (var i = 0; i < lines.Count; i++) lines[i].SetActive(i == index);
        }
    }

    /// <summary>The page numbers below a long table.</summary>
    /// <param name="page">Which one is open, counted from 1.</param>
    /// <param name="onChanged">Gets the page the player picked.</param>
    public static NativePages PageNumbers(Transform into, int pages, int page, Action<int> onChanged)
    {
        Ready();
        NativePages made = null!;
        void Picked(int to)
        {
            made.Picked(to);
            Ui.Safely("page numbers", () => onChanged(to));
        }

        var rect = TakePageNumbers(into);
        if (rect != null)
        {
            // The game counts its pages from 0.
            var numbers = rect.GetComponent<Pagination>();
            var set = true;
            numbers.SetItemsPerPage(1);
            numbers.OnChangePageWithArg = (Action<int>)(to => { if (!set) Picked(to + 1); });
            return made = new(rect, true, page, pages, (to, of) =>
            {
                set = true;
                try
                {
                    numbers.SetTotalItems(of, true);
                    numbers.SetPage(to - 1);
                }
                finally { set = false; }
            });
        }

        rect = Ui.Empty(into, "PageNumbers");
        Native.Size(rect, 460f, 50f);
        Ui.Place(Ui.Button(rect, "Back", "<", Ui.Kind.Field, () => Go(made.Page - 1)).Rect, 130f, 5f, 40f, 40f);
        var text = Ui.Text(rect, "", 18f, Look.Text, TextAlignmentOptions.Center);
        Ui.Place(text.rectTransform, 175f, 5f, 110f, 40f);
        Ui.Place(Ui.Button(rect, "Next", ">", Ui.Kind.Field, () => Go(made.Page + 1)).Rect, 290f, 5f, 40f, 40f);
        return made = new(rect, false, page, pages, (to, of) => text.text = T($"{to} of {of}"));

        void Go(int to)
        {
            if (to < 1 || to > made.Pages) return;
            made.Page = to;
            Picked(to);
        }
    }

    /// <summary>Plain words in the game's font. They wrap at the width you give them in <see cref="Place{T}"/>.</summary>
    public static NativeText Text(Transform into, string text, float size = 18f, Tone tone = Tone.Normal)
    {
        Ready();
        var words = Ui.Text(into, text, size, QualityLib.Panel.Color(tone), TextAlignmentOptions.TopLeft);
        words.textWrappingMode = TextWrappingModes.Normal;
        var room = words.GetPreferredValues(text, 1000f, 0f);
        return new NativeText(words.rectTransform, true, words).Place(0f, 0f, Mathf.Ceil(room.x) + 2f, Mathf.Ceil(room.y));
    }

    /// <summary>A heading with the game's orange arrows in front.</summary>
    public static NativeText Heading(Transform into, string text)
    {
        Ready();
        var rect = Native.Take("Heading", into, () => Native.Page<SquadWindow>()?.transform.Find("TeamInfo/Title_v2"), model =>
        {
            Native.Drop(model.Find("Separator"));
            Native.Size(model, 464f, 38f);
        });
        var native = rect != null;
        if (rect == null)
        {
            Native.Size(rect = Ui.Empty(into, "Heading"), 464f, 38f);
            Ui.Place(Ui.Text(rect, "<b>»</b>", 24f, Look.Amber).rectTransform, 0f, 4f, 20f, 30f);
            var words = Ui.Text(rect, "", 18f, Look.Text);
            words.fontStyle = FontStyles.Bold;
            Ui.Place(words.rectTransform, 22f, 4f, 440f, 30f);
        }
        var caption = rect.GetComponentsInChildren<TMP_Text>(true).Last();
        caption.text = text;
        return new(rect, native, caption);
    }

    /// <summary>A flat background for a custom row or a picture.</summary>
    public static NativePart Box(Transform into, Color color)
    {
        var rect = Ui.Box(into, "Background", color);
        rect.GetComponent<Image>().raycastTarget = false;
        return new(rect, false);
    }

    /// <summary>A background that is solid on one side and gone on the other, for example to lead from a picture to the words beside it.</summary>
    /// <param name="solidLeft">Which side is solid.</param>
    public static NativePart Fade(Transform into, Color color, bool solidLeft = true)
    {
        var rect = Ui.Empty(into, "Fade");
        Ui.Layer(rect, "Colour", Look.FadeRight, color).localScale = new Vector3(solidLeft ? 1f : -1f, 1f, 1f);
        return new(rect, false);
    }

    /// <summary>A small triangle, for example beside a number that went up or down.</summary>
    public static NativePart Arrow(Transform into, bool up, Tone tone = Tone.Normal)
    {
        var rect = Ui.Empty(into, up ? "Arrow up" : "Arrow down");
        Native.Size(rect, 10f, 8f);
        Ui.Layer(rect, "Colour", Look.Arrow, QualityLib.Panel.Color(tone)).localScale = new Vector3(1f, up ? 1f : -1f, 1f);
        return new(rect, false);
    }

    /// <summary>The dark box the game puts graphs and lists in, with a title strip if you give it a title.</summary>
    public static NativePart Panel(Transform into, string? title = null)
    {
        Ready();
        var rect = Native.Take("Panel", into, () => Native.Page<StatisticWindow>()?._teams?._diagramController, model =>
        {
            Native.Drop(model.Find("graph"));
            Native.Size(model, 540f, 250f);
        });
        var native = rect != null;
        if (rect == null)
        {
            Native.Size(rect = Ui.Framed(into, "Panel", Ui.Kind.Window), 540f, 250f);
            var strip = Ui.Layer(rect, "TitleContainer", null!, new Color(1f, 1f, 1f, 0.03f));
            (strip.anchorMin, strip.offsetMin) = (new Vector2(0f, 1f), new Vector2(0f, -40f));
            Ui.Fill(Ui.Text(strip, "", 16f, Look.Text).rectTransform, 15f, 0f);
        }
        var top = rect.Find("TitleContainer");
        if (title == null) Native.Drop(top);
        else top.GetComponentInChildren<TMP_Text>(true).text = title;
        return new(rect, native);
    }

    /// <summary>Around what is in a bubble.</summary>
    internal const float BubblePad = 14f;

    /// <summary>
    /// A small box in front of the page with a panel in it, for when a line of text isn't enough: photos, a table, a few numbers. It has
    /// the look of the game's boxes, and is as high as what you put in. Place it yourself, and show or hide it with
    /// <see cref="NativePart.Visible"/>. Clicks go through it.
    /// </summary>
    public static NativePart Bubble(Transform into, float width, Action<Panel> draw)
    {
        Ready();
        const float pad = BubblePad;
        // The box the game puts graphs and lists in. Its tooltip is made for one line of text: the glow in it gets blurry when it is larger.
        var rect = Ui.Empty(into, "Bubble");
        var box = Panel(rect);
        Ui.Fill(box.Rect, 0f);
        // The game's box alone is see-through, and so is a dark layer of 97%: white text under it still shows.
        if (box.IsNative) Ui.Layer(rect, "Dark", null!, Look.WindowLow with { a = 1f }).SetAsFirstSibling();
        var inside = Ui.Empty(rect, "Content");
        var panel = new Panel(inside, width - 2f * pad);
        draw(panel);
        Ui.Place(inside, pad, pad, width - 2f * pad, panel.ContentHeight);
        Native.Size(rect, width, panel.ContentHeight + 2f * pad);
        rect.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
        return new(rect, box.IsNative);
    }

    /// <summary>A table like the ones on Statistics and Scouting. Add its rows with <see cref="NativeTable.Row"/>.</summary>
    /// <param name="columns">Columns to the right are centred, as in the game.</param>
    /// <param name="sorting">Lets the player sort it with a click on a title. Keep it in a field.</param>
    public static NativeTable Table(Transform into, float width, Column[] columns, Sorting? sorting = null)
    {
        Ready();
        return new NativeTable(into, width, columns, sorting);
    }

    /// <summary>The same in a fixed order, with settings of its own.</summary>
    public static NativeTable Table(Transform into, float width, Column[] columns, TableOptions options)
    {
        Ready();
        return new NativeTable(into, width, columns, null, options);
    }

    /// <summary>Opens an empty window like the game's own, with a title and a cross. Put your parts in its <see cref="NativeWindow.Content"/>.</summary>
    public static NativeWindow Window(string title, float width = 600f, float height = 360f)
    {
        Ready();
        return new NativeWindow(title, width, height);
    }

    /// <summary>A place that scrolls, with the game's bar at the side. Put your parts in its <see cref="NativeScroll.Content"/>.</summary>
    /// <param name="contentHeight">How tall everything in it is together. You can change it later.</param>
    public static NativeScroll Scroll(Transform into, float width, float height, float contentHeight)
    {
        Ready();
        const float bar = 10f, gap = 10f;
        var rect = Native.Take("Scroll", into, () => Native.Page<StatisticWindow>()?._teams?._teamAchivementsBoard?.tourneyScrollRect, model =>
        {
            var view = model.GetComponent<ScrollRect>();
            var content = view.content;
            for (var i = content.childCount - 1; i >= 0; i--) Native.Drop(content.GetChild(i));
            foreach (var layout in content.GetComponents<LayoutGroup>()) UnityEngine.Object.DestroyImmediate(layout);
            foreach (var fitter in content.GetComponents<ContentSizeFitter>()) UnityEngine.Object.DestroyImmediate(fitter);
            view.onValueChanged = new ScrollRect.ScrollRectEvent();
            view.scrollSensitivity = Mathf.Max(40f, view.scrollSensitivity);
            view.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            // The original only catches the wheel where it has rows.
            view.viewport.gameObject.AddComponent<Image>().color = Color.clear;
            var side = view.verticalScrollbar.GetComponent<RectTransform>();
            (side.anchorMin, side.anchorMax, side.pivot) = (new Vector2(1f, 0f), Vector2.one, new Vector2(1f, 0.5f));
            (side.anchoredPosition, side.sizeDelta) = (Vector2.zero, new Vector2(bar, 0f));
            Ui.Fill(view.viewport, 0f);
        });
        var native = rect != null;
        RectTransform inside;
        if (rect != null)
        {
            Native.Size(rect, width, height);
            inside = rect.GetComponent<ScrollRect>().content;
            Ui.Place(inside, 0f, 0f, width - bar - gap, contentHeight);
        }
        else
        {
            Native.Size(rect = Ui.Empty(into, "Scroll"), width, height);
            inside = Ui.Scroll(rect, 0f, 0f, width, height);
            Ui.SetHeight(inside, contentHeight);
        }
        return new(rect, native, inside);
    }

    /// <summary>The five stars the game rates people with.</summary>
    /// <param name="stars">From 0 to 5. Parts of a star work too.</param>
    public static NativeControl<float> Stars(Transform into, float stars)
    {
        Ready();
        var rect = Native.Take("Stars", into, () => Card()?._ratingStars?.transform.parent, model =>
        {
            foreach (var extra in model.GetComponentsInChildren<TMP_Text>(true).ToList()) Native.Drop(extra);
            Native.Inside(model, "Stars").name = "Fill";
            foreach (var image in model.GetComponentsInChildren<Image>(true).Where(i => i.transform != model)) Ui.Fill(image.rectTransform, 0f);
            Native.Size(model, 62f, 16f);
        });
        if (rect != null)
        {
            var fill = Native.Inside(rect, "Fill").GetComponent<Image>();
            return With(rect, true, v => fill.fillAmount = v / 5f);
        }
        Native.Size(rect = Ui.Empty(into, "Stars"), 62f, 16f);
        var text = Ui.Text(rect, "", 14f, Look.Amber);
        Ui.Fill(text.rectTransform, 0f);
        return With(rect, false, v => text.text = T($"{v:0.#} / 5"));

        NativeControl<float> With(RectTransform part, bool native, Action<float> show)
        {
            var now = stars;
            show(now);
            return new(part, native, () => now, v => show(now = Mathf.Clamp(v, 0f, 5f)));
        }
    }

    /// <summary>The thin bar with a percentage in front, as for morale on Squad. It goes from red to green by itself.</summary>
    /// <param name="share">From 0 to 1.</param>
    public static NativeControl<float> Meter(Transform into, float share)
    {
        Ready();
        var rect = Native.Take("Meter", into, () => Native.Page<SquadWindow>()?._moraleBar?.transform.parent, model =>
        {
            Native.Size(model, 208f, 20f);
            var words = model.GetComponentInChildren<TMP_Text>(true).rectTransform;
            Ui.Place(words, 0f, 0f, 48f, 20f);
            // The picture is half empty: the bar the player sees runs from 25% to 73% of it.
            const float from = 0.2535f, to = 0.733f, start = 56f;
            const float before = from / (to - from), after = (1f - to) / (to - from);
            foreach (var image in model.GetComponentsInChildren<Image>(true))
            {
                var part = image.rectTransform;
                (part.anchorMin, part.anchorMax) = (new Vector2(-before, 0f), new Vector2(1f + after, 1f));
                (part.offsetMin, part.offsetMax) = (new Vector2(start * (1f + before), 0f), new Vector2(-start * after, 0f));
                image.preserveAspect = false;
            }
        });
        var native = rect != null;
        if (rect == null)
        {
            Native.Size(rect = Ui.Empty(into, "Meter"), 208f, 20f);
            Ui.Place(Ui.Text(rect, "", 14f, Look.Text).rectTransform, 0f, 0f, 48f, 20f);
            Ui.Place(Ui.Layer(rect, "Back", Look.Rounded(3), Look.Field), 52f, 7f, 156f, 6f);
            var full = Ui.Layer(rect, "bar", Look.FadeDown, Color.white);
            Ui.Place(full, 52f, 7f, 156f, 6f);
            var drawn = full.GetComponent<Image>();
            (drawn.type, drawn.fillMethod) = (Image.Type.Filled, Image.FillMethod.Horizontal);
        }
        var (bar, text) = (Native.Inside(rect, "bar").GetComponent<Image>(), rect.GetComponentInChildren<TMP_Text>(true));
        var now = share;
        Set(share);
        return new(rect, native, () => now, Set);

        void Set(float v)
        {
            now = Mathf.Clamp01(v);
            bar.fillAmount = now;
            bar.color = now < 0.5f ? Color.Lerp(new Color(1f, 0.15f, 0.1f), new Color(1f, 0.85f, 0f), now * 2f) : Color.Lerp(new Color(1f, 0.85f, 0f), new Color(0f, 1f, 0f), now * 2f - 1f);
            text.text = $"{Mathf.RoundToInt(now * 100f)}%";
        }
    }

    /// <summary>A short word in a coloured frame, such as Happy on a player's card.</summary>
    public static NativeText Badge(Transform into, string text, ButtonColor color = ButtonColor.Green)
    {
        Ready();
        var rect = Native.Take("Badge", into, () => Card()?._physicalStatusView, model =>
        {
            var view = model.GetComponent<PhysicalStatusView>();
            Native.Drop(view._redBg.transform, view._orangeBg.transform, view._yellowBg.transform);
            view._greenBg.SetActive(true);
            (view._greenBg.name, view._text.textWrappingMode) = ("Face", TextWrappingModes.NoWrap);
        });
        var native = rect != null;
        if (rect == null)
        {
            rect = Ui.Framed(into, "Badge", Ui.Kind.Field);
            Ui.Fill(Ui.Text(rect, "", 14f, color switch { ButtonColor.Red => Look.Bad, ButtonColor.Green => Look.Accent, ButtonColor.Yellow or ButtonColor.Orange => Look.Amber, _ => Look.Text }, TextAlignmentOptions.Center).rectTransform, 4f, 0f);
        }
        else Tint(rect.Find("Face").GetComponent<Image>(), color);
        var words = rect.GetComponentInChildren<TMP_Text>(true);
        words.text = text;
        return new NativeText(rect, native, words, native ? 4f : 0f).Place(0f, 0f, Mathf.Max(76f, Mathf.Ceil(words.GetPreferredValues(text, 1000f, 0f).x) + 20f), 27f);
    }

    /// <summary>The game's graph: a curve over bars, with the numbers at the side.</summary>
    /// <param name="points">From left to right.</param>
    /// <param name="width">Give it its size here, as the curve is drawn to fit. <see cref="Place{T}"/> only moves it.</param>
    public static NativePart Graph(Transform into, string title, IReadOnlyList<(string Label, double Value)> points, float width = 540f, float height = 250f)
    {
        Ready();
        var rect = Native.Take("Graph", into, () => Native.Page<StatisticWindow>()?._teams?._diagramController, model => Native.Size(model, 540f, 250f),
            nameof(DiagramController), nameof(DiagramWithGradLine), nameof(LineWithGrad));
        if (rect != null)
        {
            Native.Size(rect, width, height);
            var graph = rect.GetComponent<DiagramController>();
            graph.SetTitle(title);
            graph.Init(points.Select(p => (float)p.Value).ToArray(), points.Select(p => p.Label).ToArray(), false, DiagramWithGradLine.DataType.Numbers, new Il2CppSystem.Nullable<float>());
            return new(rect, true);
        }
        var box = Panel(into, title).Place(0f, 0f, width, height);
        var inside = Ui.Empty(box.Rect, "Graph");
        Ui.Place(inside, 15f, 50f, width - 30f, height - 60f);
        new Panel(inside, width - 30f).Graph(points, height: height - 100f);
        return box;
    }

    /// <summary>A person's photo, as on the game's pages.</summary>
    /// <param name="open">Opens the player's page on a click.</param>
    public static NativePart Photo(Transform into, DataPlayer player, bool open = false) => Picture(into, ImageLoaderType.PLAYER, player.Id, open ? () => GamePages.OpenPlayer(player) : null);

    /// <summary>A team's logo.</summary>
    /// <param name="open">Opens the team's page on a click.</param>
    public static NativePart Logo(Transform into, DataTeam team, bool open = false) => Picture(into, ImageLoaderType.TEAM, team.Id, open ? () => GamePages.OpenTeam(team) : null);

    /// <summary>A country's flag.</summary>
    /// <param name="country">As in <c>player.Country</c>.</param>
    public static NativePart Flag(Transform into, string country) => Picture(into, ImageLoaderType.FLAG, country, null);

    /// <summary>A sponsor's logo.</summary>
    public static NativePart SponsorLogo(Transform into, DataSponsor sponsor) => Picture(into, ImageLoaderType.SPONSOR, sponsor.Id, null);

    /// <summary>The picture of whoever sent an email, such as a news site's logo.</summary>
    public static NativePart Sender(Transform into, DataEmail email) => Picture(into, email.Author.ImageType, email.Author.ImageId, null);

    /// <summary>The picture of a cell in any size, such as a badge from <see cref="Cell.Honour"/> or <see cref="Cell.TournamentLogo"/>.</summary>
    public static NativePart Picture(Transform into, Cell cell)
    {
        var image = NewPicture(into);
        if (cell.HasPicture) QualityLib.Panel.Show(image, cell);
        else image.enabled = false;
        return new(image.rectTransform, true);
    }

    private static readonly Dictionary<(Assembly, string), Sprite?> Embedded = new();

    /// <summary>A picture from inside your mod's DLL. It is loaded once, when it is first needed. Without it, nothing is shown.</summary>
    /// <param name="from">Your mod, as in <c>typeof(Plugin).Assembly</c>.</param>
    /// <param name="name">Its <c>LogicalName</c> in your project file.</param>
    public static NativePart Picture(Transform into, Assembly from, string name) => Picture(into, new Cell("") { Sprite = Load(from, name) });

    internal static Sprite? Load(Assembly from, string name)
    {
        if (!Embedded.TryGetValue((from, name), out var sprite)) Embedded[(from, name)] = sprite = Pictures.Load(from, name);
        return sprite;
    }

    private static NativePart Picture(Transform into, ImageLoaderType kind, string id, Action? onClick)
    {
        var image = NewPicture(into);
        Show(image, kind, id, onClick);
        return new(image.rectTransform, true);
    }

    private static Image NewPicture(Transform into)
    {
        var rect = Ui.Empty(into, "Picture");
        Native.Size(rect, 60f, 60f);
        return rect.gameObject.AddComponent<Image>();
    }

    private static void Show(Image image, ImageLoaderType kind, string id, Action? onClick)
    {
        (image.preserveAspect, image.raycastTarget) = (true, onClick != null);
        image.gameObject.AddComponent<ImageLoader>().Init(id, kind, false);
        if (onClick == null) return;
        var button = image.GetComponent<Button>() ?? image.gameObject.AddComponent<Button>();
        button.onClick.AddListener((UnityAction)(() => Ui.Safely("a picture", onClick)));
    }

    /// <summary>A card like the ones on Squad: photo, flag, role, name, stars, and two badges of your own.</summary>
    /// <param name="onClick">Runs on a click on the photo. Leave it out to open the player's page.</param>
    public static NativePart PlayerCard(Transform into, DataPlayer player, Action? onClick = null, (string Text, ButtonColor Color)? left = null, (string Text, ButtonColor Color)? right = null)
    {
        Ready();
        onClick ??= () => GamePages.OpenPlayer(player);
        var rect = Native.Take("PlayerCard", into, Card, model =>
        {
            var card = model.GetComponent<PlayerSquadCard>();
            (card._nick.name, card._mainRoleBig.name, card._avatar.name, card._flag.name, card._ratingStars.name, card._ratingValue.name) = ("Card nick", "Card role", "Card photo", "Card flag", "Card stars", "Card rating");
            foreach (var (view, face, red, orange, yellow, words, name) in new[]
            {
                (card._physicalStatusView.transform, card._physicalStatusView._greenBg, card._physicalStatusView._redBg, card._physicalStatusView._orangeBg, card._physicalStatusView._yellowBg, card._physicalStatusView._text, "Card left"),
                (card._mentalStatusView.transform, card._mentalStatusView._greenBg, card._mentalStatusView._redBg, card._mentalStatusView._orangeBg, card._mentalStatusView._yellowBg, card._mentalStatusView._text, "Card right"),
            })
            {
                Native.Drop(red.transform, orange.transform, yellow.transform);
                face.SetActive(true);
                (view.name, face.name, words.textWrappingMode) = (name, "Face", TextWrappingModes.NoWrap);
            }
            Native.Drop(card._emptyPlaceholder.transform, card._secondaryRole, card._IGLMarker.transform, card._squadBtns.transform, card._addToAcademy.transform, card._kdaLabel.transform.parent);
            // A copied card has its own badges.
            Native.Drop(card._content.transform.Find("Quality card mark"), card.transform.Find("Cup duty"));
            card._content.SetActive(true);
            foreach (var button in model.GetComponentsInChildren<Button>(true).Where(b => b.transform != card._avatar.transform).ToList()) Native.Drop(button);
            card._avatar.GetComponent<Button>().onClick = new Button.ButtonClickedEvent();
            Native.Size(model, 274f, 416f);
        });
        var native = rect != null;
        if (rect == null)
        {
            Native.Size(rect = Ui.Framed(into, "PlayerCard", Ui.Kind.Window), 274f, 416f);
            Piece("Card role", 16f, 32f, 24f, 140f, 26f);
            Piece("Card rating", 14f, 32f, 334f, 100f, 24f);
            foreach (var (picture, x, y, size) in new[] { ("Card flag", 32f, 54f, 35f), ("Card photo", 32f, 46f, 210f) })
            {
                var place = Ui.Empty(rect, picture);
                Ui.Place(place, x, y, size, size);
                place.gameObject.AddComponent<Image>();
            }
            Piece("Card nick", 18f, 16f, 260f, 242f, 30f).alignment = TextAlignmentOptions.Center;
        }
        var nick = Words("Card nick");
        nick.text = player.Nick;
        // A name wider than the card ends in dots. The box has to be as high as the line then, or nothing is drawn.
        if (nick.GetPreferredValues(player.Nick ?? "", 10000f, 0f) is var needed && needed.x > 230f)
        {
            (nick.textWrappingMode, nick.overflowMode) = (TextWrappingModes.NoWrap, TextOverflowModes.Ellipsis);
            nick.rectTransform.sizeDelta += Vector2.up * Mathf.Max(0f, Mathf.Ceil(needed.y) + 1f - nick.rectTransform.rect.height);
        }
        Words("Card role").text = player.MainRole.ToString();
        Words("Card rating").text = player.Rating.ToString("0.0", Translations.Culture);
        if (native) Native.Inside(rect, "Card stars").GetComponent<Image>().fillAmount = player.Rating / 20f;
        Show(Native.Inside(rect, "Card photo").GetComponent<Image>(), ImageLoaderType.PLAYER, player.Id, onClick);
        Show(Native.Inside(rect, "Card flag").GetComponent<Image>(), ImageLoaderType.FLAG, player.Country, null);
        Mark("Card left", left, 32f);
        Mark("Card right", right, 142f);
        return new(rect, native);

        void Mark(string place, (string Text, ButtonColor Color)? badge, float x)
        {
            if (!native)
            {
                if (badge is { } drawn) Badge(rect!, drawn.Text, drawn.Color).Place(x, 298f, 100f, 27f);
                return;
            }
            var part = Native.Inside(rect!, place);
            part.gameObject.SetActive(badge != null);
            if (badge is not { } shown) return;
            part.GetComponentInChildren<TMP_Text>(true).text = shown.Text;
            Tint(part.Find("Face").GetComponent<Image>(), shown.Color);
        }
        TMP_Text Words(string part) => Native.Inside(rect!, part).GetComponent<TMP_Text>();
        TMP_Text Piece(string part, float size, float x, float y, float width, float height)
        {
            var text = Ui.Text(rect!, "", size, Look.Text);
            text.name = part;
            Ui.Place(text.rectTransform, x, y, width, height);
            return text;
        }
    }

    private const float ContractWide = 440f, ContractHigh = 225f, ContractRowHigh = 40f, ContractRowTop = 13f;

    /// <summary>
    /// A box like the game's Contract box on the Contract tab of a player's page, 440 by 225, with up to five rows like its rows. Without rows it
    /// is empty, with one line in the middle and a smaller grey one below it.
    /// </summary>
    /// <param name="empty">The line in an empty box.</param>
    /// <param name="hint">The grey line below it, or nothing.</param>
    public static NativePart ContractBox(Transform into, IReadOnlyList<ContractLine> rows, string empty = "", string hint = "")
    {
        Ready();
        var rect = Native.Take("ContractBox", into, () => Native.Find<UserContractWindow>() is { } window ? window._typeContract.transform.parent.parent.parent : null, PrepareContractBox);
        var native = rect != null;
        if (rect == null)
        {
            rect = Panel(into).Place(0f, 0f, ContractWide, ContractHigh).Rect;
            rect.name = "ContractBox";
        }
        var count = Math.Min(5, rows.Count);
        if (native)
        {
            var all = Enumerable.Range(0, 5).Select(i => Native.Inside(rect, $"Row {i}")).ToArray();
            // Taken before any of them is changed.
            var icons = all.Select(row => Native.Inside(row, "icon").GetComponent<Image>().sprite).ToArray();
            for (var i = 0; i < all.Length; i++)
            {
                all[i].gameObject.SetActive(i < count);
                if (i >= count) continue;
                var row = rows[i];
                Native.Inside(all[i], "icon").GetComponent<Image>().sprite = icons[row.Icon switch { ContractIcon.Document => 0, ContractIcon.Coins => 1, ContractIcon.Calendar => 2, _ => 4 }];
                var (label, value) = (Native.Inside(all[i], "Label").GetComponent<TMP_Text>(), Native.Inside(all[i], "Value").GetComponent<TMP_Text>());
                (label.text, value.text) = (row.Label, row.Value);
                Fit(label);
                Fit(value);
                if (row.Color is { } color) value.color = color;
            }
        }
        else
        {
            // Without the game's part there are no icons.
            for (var i = 0; i < count; i++)
            {
                var (row, at) = (rows[i], Ui.Empty(rect, $"Row {i}"));
                Ui.Place(at, 0f, ContractRowTop + i * ContractRowHigh, ContractWide, ContractRowHigh);
                Words(at, "Label", row.Label, 16f, Look.Soft, TextAlignmentOptions.MidlineLeft, 20f, 0f, 200f, ContractRowHigh);
                Words(at, "Value", row.Value, 16f, row.Color ?? Look.Text, TextAlignmentOptions.MidlineRight, 228f, 0f, 192f, ContractRowHigh);
            }
        }
        if (count == 0)
        {
            Words(rect, "Empty", empty, 18f, Look.Text, TextAlignmentOptions.Center, 20f, hint == "" ? 97f : 84f, ContractWide - 40f, 30f);
            if (hint != "") Words(rect, "Hint", hint, 15f, Look.Soft, TextAlignmentOptions.Center, 20f, 117f, ContractWide - 40f, 24f);
        }
        return new NativePart(rect, native).Place(0f, 0f, ContractWide, ContractHigh);

        static void Words(RectTransform into, string name, string words, float size, Color color, TextAlignmentOptions align, float x, float y, float width, float height)
        {
            var text = Ui.Text(into, words, size, color, align);
            text.name = name;
            Ui.Place(text.rectTransform, x, y, width, height);
            Fit(text);
        }

        // Other languages are longer.
        static void Fit(TMP_Text text)
        {
            (text.fontSizeMax, text.fontSizeMin, text.enableAutoSizing) = (text.fontSize, 10f, true);
            (text.textWrappingMode, text.overflowMode) = (TextWrappingModes.NoWrap, TextOverflowModes.Ellipsis);
        }
    }

    /// <summary>Makes the game's box narrower and names its parts. Its LocalizeStringEvents go with its other components, so our words stay.</summary>
    private static void PrepareContractBox(RectTransform model)
    {
        var rows = Enumerable.Range(0, model.childCount).Select(i => model.GetChild(i).Cast<RectTransform>()).Where(child => child.Find("Container") != null)
            .OrderByDescending(child => model.InverseTransformPoint(child.TransformPoint(child.rect.center)).y).ToList();
        if (rows.Count != 5) throw new InvalidOperationException($"the contract box has {rows.Count} rows");
        var narrower = ContractWide - model.rect.width;
        foreach (var layout in model.GetComponents<LayoutGroup>()) UnityEngine.Object.DestroyImmediate(layout);
        foreach (var fitter in model.GetComponents<ContentSizeFitter>()) UnityEngine.Object.DestroyImmediate(fitter);
        // A background with a width of its own gets as narrow as the box.
        for (var i = 0; i < model.childCount; i++)
            if (model.GetChild(i).Cast<RectTransform>() is var back && !rows.Any(r => r.name == back.name) && back.anchorMin.x == back.anchorMax.x && back.rect.width > ContractWide)
                back.sizeDelta += new Vector2(narrower, 0f);
        Native.Size(model, ContractWide, ContractHigh);
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var icon = row.Find("icon").Cast<RectTransform>();
            var label = row.Find("Type label").Cast<RectTransform>();
            var value = row.Find("Container").Cast<RectTransform>();
            // Measured before the row changes.
            float Left(RectTransform part) => row.InverseTransformPoint(part.TransformPoint(part.rect.min)).x - row.rect.xMin;
            var (iconAt, iconSize, labelAt) = (Left(icon), icon.rect.size, Left(label));
            foreach (var layout in row.GetComponents<LayoutGroup>()) UnityEngine.Object.DestroyImmediate(layout);
            Ui.Place(row, 0f, ContractRowTop + i * ContractRowHigh, ContractWide, ContractRowHigh);
            (icon.anchorMin, icon.anchorMax, icon.pivot) = (new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            (icon.anchoredPosition, icon.sizeDelta) = (new Vector2(iconAt, 0f), iconSize);
            (value.anchorMin, value.anchorMax, value.pivot) = (new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));
            (value.anchoredPosition, value.sizeDelta) = (new Vector2(-20f, 0f), new Vector2(172f, 36f));
            (label.anchorMin, label.anchorMax, label.offsetMin, label.offsetMax) = (Vector2.zero, Vector2.one, new Vector2(labelAt, 0f), new Vector2(-200f, 0f));
            (row.name, label.name) = ($"Row {i}", "Label");
            value.Find("Text").name = "Value";
        }
    }

    /// <summary>Asks a question in the game's own window, with Cancel and Yes.</summary>
    public static void Ask(string title, string question, Action onYes)
    {
        if (Native.Question is { } window)
        {
            PopupCreator._instance.ShowConfirmation(title, question, (Action)(() => Ui.Safely(title, onYes)));
            window.transform.SetAsLastSibling(); // In front of a window of your own.
        }
        else ModMenu.Open(ModMenu.Window("", title).Note(question).WindowAction(T("Yes"), () => { ModMenu.Close(); onYes(); }, () => true));
    }

    /// <summary>Tells the player something in the game's own window, with an OK button.</summary>
    public static void Tell(string title, string text)
    {
        if (Native.Message is { } window)
        {
            PopupCreator._instance.ShowInfoPopup(title, text);
            window.transform.SetAsLastSibling();
        }
        else ModMenu.Open(ModMenu.Window("", title).Note(text));
    }

    // Bare copies, which GameParts also has made ahead of time.
    internal static RectTransform? TakeDropdown(Transform into) => Native.Take("Dropdown", into, () => Native.Page<SettingsWindow>()?._simSpeedDropdown, model =>
    {
        model.GetComponent<TMP_Dropdown>().onValueChanged = new TMP_Dropdown.DropdownEvent();
        Native.Size(model, 200f, 44f);
    }, nameof(StyledDropdown));

    internal static RectTransform? TakeSearchBox(Transform into) => Native.Take("SearchBox", into, () => Native.Page<StatisticWindow>()?._teams?._searchInput, model =>
    {
        Native.Drop(model.Find("TeamCount"));
        Unhook(model.GetComponentInChildren<TMP_InputField>(true));
        foreach (var button in model.GetComponentsInChildren<Button>(true)) button.onClick = new Button.ButtonClickedEvent();
        Native.Size(model, 200f, 35f);
        // The game's own starts almost at the edge of the box.
        if (model.GetComponentInChildren<TMP_InputField>(true).transform.parent.TryCast<RectTransform>() is { } words && words != model) words.offsetMin += new Vector2(8f, 0f);
    });

    internal static RectTransform? TakeTab(Transform into) => Native.Take("Tab", into, () => Native.Page<ScoutingWindow>()?._playersButton, model =>
    {
        model.GetComponent<Button>().onClick = new Button.ButtonClickedEvent();
        model.Find("bg").name = "Here";
    });

    internal static RectTransform? TakePageNumbers(Transform into) => Native.Take("PageNumbers", into, () => Native.Page<StatisticWindow>()?._teams?._pagination, model => Native.Size(model, 460f, 50f),
        nameof(PaginationWithNumbers), nameof(PaginationButton));

    private static PlayerSquadCard? Card() => Native.Page<SquadWindow>()?._mainSquadViews?.GetComponentInChildren<PlayerSquadCard>(true);

    private static void Ready()
    {
        if (!Overlay.HasFont()) throw new InvalidOperationException("The game is still starting. Make your parts when a page opens.");
    }

    private static void Unhook(TMP_InputField input)
    {
        (input.onValueChanged, input.onEndEdit, input.onSubmit) = (new TMP_InputField.OnChangeEvent(), new TMP_InputField.SubmitEvent(), new TMP_InputField.SubmitEvent());
        (input.onSelect, input.onDeselect) = (new TMP_InputField.SelectionEvent(), new TMP_InputField.SelectionEvent());
        (input.inputValidator, input.characterLimit, input.lineType) = (null, 0, TMP_InputField.LineType.SingleLine);
        (input.contentType, input.characterValidation) = (TMP_InputField.ContentType.Standard, TMP_InputField.CharacterValidation.None);
        input.SetTextWithoutNotify("");
    }

    private static void Hint(TMP_InputField input, string hint)
    {
        if (input.placeholder?.TryCast<TMP_Text>() is { } words) (words.text, words.color) = (hint, words.color with { a = 0.5f });
        else if (hint != "")
        {
            var text = Ui.Text(input.textComponent.transform.parent, hint, input.pointSize, Look.Soft with { a = 0.6f });
            Ui.Fill(text.rectTransform, 0f);
            // Where the typed text will be.
            if (input.textComponent.rectTransform is var typed && typed.anchorMin == Vector2.zero && typed.anchorMax == Vector2.one) (text.rectTransform.offsetMin, text.rectTransform.offsetMax) = (typed.offsetMin, typed.offsetMax);
            input.placeholder = text;
        }
    }

    private static readonly Dictionary<ButtonColor, Sprite> Faces = new();

    /// <summary>The game has the same frame in every colour, so only the picture has to change.</summary>
    internal static void Tint(Image image, ButtonColor color)
    {
        if (!Faces.TryGetValue(color, out var face) || face == null)
        {
            var name = $"Btn01{color}_p";
            face = Resources.FindObjectsOfTypeAll<Sprite>().FirstOrDefault(s => s.name == name || color == ButtonColor.Grey && s.name == "Btn01Gray_p");
            if (face == null && color == ButtonColor.Grey) face = Look.GreyButton;
            if (face == null) return; // Keeps the colour it was copied with.
            Faces[color] = face;
        }
        image.sprite = face;
        if (color == ButtonColor.Grey && face == Look.GreyButton) (image.type, image.pixelsPerUnitMultiplier) = (Image.Type.Sliced, 1f);
    }
}
