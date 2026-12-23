using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>Remembers the game's Settings page. Mods that restyle the game keep it underneath their own.</summary>
[HarmonyPatch(typeof(SettingsWindow), nameof(SettingsWindow.OnEnable))]
internal static class SettingsPatch
{
    private static SettingsWindow? _page;

    private static void Postfix(SettingsWindow __instance)
    {
        var changed = _page != __instance;
        _page = __instance;
        Ui.Safely("the settings button", changed ? SettingsButton.Redraw : SettingsButton.Refresh);
    }

    /// <summary>"Exit to menu", which only the page in a career has.</summary>
    internal static RectTransform? ExitButton => _page == null || !_page.gameObject.activeInHierarchy ? null
        : _page.GetComponentInChildren<BackToMainMenuBtn>()?.transform.TryCast<RectTransform>();

    // A career page can stay active after the player has left it.
    internal static bool IsOpen => _page != null && _page.gameObject.activeInHierarchy &&
        (!GamePages.IsOpen || MainWindows._instance._currentWindow == _page);
}

/// <summary>
/// The "Quality" button on the Settings page, beside the game's own button at the bottom. If that button isn't there, for example because
/// another mod has replaced the page, it goes on Quality's own layer.
/// </summary>
[HarmonyPatch(typeof(DG.Tweening.Core.DOTweenComponent), "LateUpdate")]
internal static class SettingsButton
{
    private static RectTransform? _button;

    private static void Postfix()
    {
        TextFieldTab.Finish();
        // The click that closed Settings may have come after our Update.
        Ui.Safely("the settings button", Refresh);
    }

    internal static void Redraw()
    {
        Ui.Remove(_button);
        _button = null;
        Refresh();
    }

    internal static void Refresh()
    {
        var show = SettingsPatch.IsOpen && ModMenu.Pages.Count > 0 && !ModMenu.IsOpen;
        if (_button != null)
        {
            if (_button.gameObject.activeSelf != show) _button.gameObject.SetActive(show);
            return;
        }
        if (!show) return;

        if (GamePages.IsOpen && SettingsPatch.ExitButton is { } exit)
        {
            var row = exit.parent;
            try
            {
                if (!Look.IsGame) throw new NotSupportedException("the player chose another style");
                _button = Native.Button(exit.GetComponent<Button>(), row, "ModOptionsButton", "Quality", () => ModMenu.Open());
                // The game's blue and green buttons have the same shape.
                if (CalendarController.Instance?._continueText?.GetComponentInParent<Button>()?.image is { } green) _button.GetComponent<Image>().sprite = green.sprite;
            }
            catch (Exception e)
            {
                if (Look.IsGame) Plugin.Logger.LogWarning($"Could not copy the button on the Settings page: {e.Message}");
                _button = Ui.Button(row, "ModOptionsButton", "Quality", Ui.Kind.Main, () => ModMenu.Open()).Rect;
                _button.sizeDelta = new Vector2(194f, 52f);
                _button.anchorMin = _button.anchorMax = _button.pivot = new Vector2(0.5f, 0.5f);
            }
            _button.anchoredPosition = new Vector2(104f, 0f);
            exit.anchoredPosition = new Vector2(-104f, 0f);
            return;
        }

        _button = Ui.Button(Overlay.Root, "ModOptionsButton", "Quality", Ui.Kind.Main, () => ModMenu.Open()).Rect;
        // In a career, below Continue. In the main menu, beside Back.
        _button.sizeDelta = GamePages.IsOpen ? new Vector2(144f, 44f) : new Vector2(166f, 44f);
        _button.anchorMin = _button.anchorMax = _button.pivot = GamePages.IsOpen ? Vector2.one : Vector2.zero;
        _button.anchoredPosition = GamePages.IsOpen ? new Vector2(-24f, -106f) : new Vector2(206f, 28f);
    }
}

internal sealed class MenuWindow
{
    private const string WindowName = "ModOptionsWindow";
    private const float Width = 1240f, Height = 820f, Pad = 32f, Top = 84f, SideWidth = 250f;
    private const float ControlWidth = 300f, ControlHeight = 40f, Gap = 14f;
    private const float FooterInset = 20f, FooterButtonWidth = 160f, FooterButtonHeight = 44f;
    private const float FooterY = Height - FooterInset - FooterButtonHeight;
    private static MenuPage? _lastPage;

    internal static MenuWindow? Current { get; private set; }

    private readonly RectTransform _shade, _box;
    private readonly HashSet<BepInEx.Configuration.ConfigFile> _unsaved = new();
    private RectTransform? _body, _list, _content, _side;
    private List<MenuRow> _shown = new();
    private readonly TextMeshProUGUI _status;
    private readonly List<Panel> _panels = new();
    private Button? _footer;
    private MenuPage _page = null!;
    private bool _leaving;
    internal MenuPage Page => _page;

    internal MenuWindow(MenuPage? page)
    {
        Current = this;
        var root = Overlay.Root;

        // Covers the screen, so clicks cannot reach the game underneath.
        _shade = Ui.Box(root, WindowName, Look.Shade);
        Ui.Fill(_shade, 0f);
        _shade.SetAsLastSibling();
        _box = Ui.Framed(_shade, "Box", Ui.Kind.Window);
        _box.sizeDelta = new Vector2(Width, Height);

        var close = Ui.Button(_box, "Close", "Close", Ui.Kind.Main, Close).Rect;
        Ui.Place(close, Width - Pad - FooterButtonWidth, FooterY, FooterButtonWidth, FooterButtonHeight);
        _status = Ui.Text(_box, "", 18f, Look.Amber);
        _status.textWrappingMode = TextWrappingModes.Normal;
        _status.overflowMode = TextOverflowModes.Truncate;
        Show(page ?? _lastPage ?? ModMenu.Pages[0]);
    }

    internal void Close()
    {
        if (Current != this) return;
        Current = null;
        Hotkeys.Listen(null);
        Leave();
        Ui.Remove(_shade);
    }

    internal void Redraw()
    {
        Show(_page, keepScroll: true);
    }

    private void Reset()
    {
        foreach (var setting in _page.Settings) setting.BoxedValue = setting.DefaultValue;
        Changed();
        Show(_page);
    }

    private void Changed()
    {
        if (Current != this) return;
        if (_page.Changed != null) Ui.Safely(_page.Title, _page.Changed);
        DayAdvance.Refresh();
        if (!_shown.SequenceEqual(_page.Rows.Where(r => r.IsVisible)))
        {
            Show(_page, keepScroll: true);
            return;
        }
        foreach (var panel in _panels) panel.Refresh();
        ShowStatus();
    }

    private void Leave()
    {
        if (_leaving) return;
        Save();
        _leaving = true;
        try { if (_page?.Closed != null) Ui.Safely(_page.Title, _page.Closed); }
        finally { _leaving = false; }
    }

    private void ShowStatus()
    {
        Ui.Safely("status", () =>
        {
            var (text, tone) = _page.StatusText?.Invoke() ?? ("", null);
            _status.text = text;
            _status.color = tone is { } chosen ? Panel.Color(chosen) : Look.Amber;
            if (_footer != null && _page.FooterAction is { } action) _footer.interactable = action.Enabled();
        });

        var width = _status.rectTransform.sizeDelta.x;
        var textHeight = Mathf.Ceil(_status.GetPreferredValues(_status.text, width, 0f).y) + 4f;
        var height = Mathf.Clamp(textHeight, FooterButtonHeight, Height - Top - FooterInset * 2f - ControlHeight);
        var top = Height - FooterInset - height;
        Ui.Place(_status.rectTransform, Pad, top, width, height);
        if (_content != null) ResizeScroll(_content);
        if (_side != null) ResizeScroll(_side);

        void ResizeScroll(RectTransform content)
        {
            var tall = top - FooterInset - Top;
            var scroll = content.parent.GetComponent<ScrollRect>();
            Ui.SetHeight(scroll.viewport, tall);
            Ui.SetHeight(scroll.verticalScrollbar.GetComponent<RectTransform>(), tall);
            content.anchoredPosition = new Vector2(0f, Mathf.Clamp(content.anchoredPosition.y, 0f, Mathf.Max(0f, content.sizeDelta.y - tall)));
        }
    }

    private void Save()
    {
        foreach (var file in _unsaved) if (file.SaveOnConfigSet) file.Save();
        _unsaved.Clear();
    }

    private void Show(MenuPage page, bool keepScroll = false)
    {
        if (page.Rows.Count == 0 && page.SubPages.Count > 0) page = page.SubPages[0];
        var scrolled = keepScroll && _content != null ? _content.anchoredPosition.y : 0f;
        if (page != _page) Leave();
        if (Current != this) return;
        Save();
        CloseList();
        Hotkeys.Listen(null);
        _page = page;
        if (!page.IsWindow) _lastPage = page;
        Ui.Remove(_body);
        _body = Ui.Empty(_box, "Body");
        // TextMeshPro needs to be awake to measure wrapped rows.
        var group = _body.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        Ui.Place(_body, 0f, 0f, Width, Height);
        _panels.Clear();
        _footer = null;
        var used = FooterButtonWidth + Gap; // The space on the right that the buttons take, with Close as the last one.
        if (page.FooterAction is { } action)
        {
            var (button, caption) = Ui.Button(_body, action.Caption, action.Caption, Ui.Kind.Main, () => { if (action.Enabled()) action.Run(); Changed(); });
            var wide = Mathf.Clamp(Mathf.Ceil(caption.GetPreferredValues(caption.text).x) + 36f, FooterButtonWidth, FooterButtonWidth * 2f);
            Ui.Place(button, Width - Pad - used - wide, FooterY, wide, FooterButtonHeight);
            used += wide + Gap;
            _footer = button.GetComponent<Button>();
        }

        const float height = FooterY - FooterInset - Top;
        var hasReset = page.Settings.Count > 0;
        if (hasReset)
        {
            Ui.Place(Ui.Button(_body, "Reset", "Reset page", Ui.Kind.Field, Reset).Rect, Width - Pad - used - FooterButtonWidth, FooterY, FooterButtonWidth, FooterButtonHeight);
            used += FooterButtonWidth + Gap;
        }
        Ui.Place(_status.rectTransform, Pad, FooterY, Width - Pad * 2f - used, FooterButtonHeight);
        float y = 0f, x = Pad;
        var message = page.IsWindow ? null : GameCheck.Message;
        if (Look.IsGame)
        {
            // A lit strip with the title in the middle, as on the game's own windows.
            var strip = Ui.Layer(_body, "Strip", Look.FadeOut, new Color(1f, 1f, 1f, 0.035f));
            Ui.Place(strip, 1f, 1f, Width - 2f, 48f);
            Ui.Place(Ui.Text(_body, (page.IsWindow ? page.Title : (page.Parent ?? page).Title).ToUpperInvariant(), 22f, Look.Text, TextAlignmentOptions.Center).rectTransform, Pad, 1f, Width - Pad * 2, 48f);
            if (message != null) Ui.Place(Ui.Text(_body, message.Value.Text, 16f, message.Value.IsProblem ? Look.Amber : Look.Soft, TextAlignmentOptions.Center).rectTransform, Pad, 48f, Width - Pad * 2, 30f);
            var (x26, _) = Ui.Button(_body, "X", "X", Ui.Kind.Plain, Close);
            Ui.Place(x26, Width - 56f, 1f, 48f, 48f);
        }
        else
        {
            if (page.IsWindow) Ui.Place(Ui.Text(_body, page.Title, 26f, Look.Text).rectTransform, Pad, 18f, Width - Pad * 2, 48f);
            else Ui.Place(Ui.Logo(_body), Pad, 26f, 109f, 32f);
            if (message != null) Ui.Place(Ui.Text(_body, message.Value.Text, 17f, message.Value.IsProblem ? Look.Amber : Look.Soft).rectTransform, Pad + 134f, 18f, Width - Pad * 2 - 134f, 48f);
        }
        _side = null;
        if (!page.IsWindow)
        {
            var side = _side = Ui.Scroll(_body, Pad, Top, SideWidth, height);
            foreach (var mod in ModMenu.Pages)
            {
                AddTab(side, mod, 0f, 48f);
                if (mod == page || mod == page.Parent)
                    foreach (var sub in mod.SubPages) AddTab(side, sub, 24f, 40f);
            }
            Ui.SetHeight(side, y);
            x += SideWidth + 36f;
        }

        var content = Ui.Scroll(_body, x, Top, Width - Pad - x, height);
        y = 0f;
        _content = content;
        _shown = page.Rows.Where(r => r.IsVisible).ToList();
        foreach (var row in _shown)
        {
            try { y += Add(content, row, y); }
            catch (Exception e) { Plugin.Logger.LogError($"{page.ModId}: could not show {row}. {e}"); }
        }
        Ui.SetHeight(content, y);
        content.anchoredPosition = new Vector2(0f, scrolled);
        ShowStatus();
        group.alpha = 1f;

        void AddTab(RectTransform side, MenuPage other, float indent, float tall)
        {
            var here = other == page;
            var (tab, name) = Ui.Button(side, $"Page {other.Title}", other.Title, Ui.Kind.Tab, () => Show(other), TextAlignmentOptions.MidlineLeft);
            name.color = here || other == page.Parent ? Look.Text : Look.Soft;
            if (here) Highlight(tab, tall);
            else Hover(tab);
            Ui.Place(tab, indent, y, side.sizeDelta.x - indent, tall);
            y += tall + 4f;
        }
    }

    /// <summary>Adds one row and returns the height it used.</summary>
    private float Add(RectTransform content, MenuRow row, float y)
    {
        var width = content.sizeDelta.x;
        switch (row)
        {
            case HeaderRow header:
                var above = y > 0f ? 18f : 0f;
                if (Look.IsGame)
                {
                    Ui.Rule(content, 0f, y + above, width);
                    Ui.Place(Ui.Text(content, "<b>»</b>", 26f, Look.Amber).rectTransform, 0f, y + above - 2f, 24f, 40f);
                    Ui.Place(Ui.Text(content, $"<b>{header.Text}</b>", 20f, Look.Heading).rectTransform, 26f, y + above, width - 26f, 40f);
                    Ui.Rule(content, 0f, y + above + 40f, width);
                    return above + 54f;
                }
                Ui.Place(Ui.Text(content, header.Text, 18f, Look.Heading).rectTransform, 0f, y + above, width, 32f);
                Ui.Rule(content, 0f, y + above + 34f, width);
                return above + 48f;
            case NoteRow note:
                return Wrapped(content, note.Text(), 18f, 0f, y, width, plain: note.IsPlain) + Gap;
            case PanelRow section:
                var panel = section.Show(content, y, Changed);
                _panels.Add(panel);
                return panel.Height + Gap;
        }

        var control = (ControlRow)row;
        var labelWidth = width - ControlWidth - 24f;
        var used = Wrapped(content, control.Label, 20f, 0f, y + 7f, labelWidth, Look.Text) + 8f;
        if (control.Help != "") used += Wrapped(content, control.Help, 16f, 0f, y + used, labelWidth);
        var slot = Ui.Empty(content, control.Label);
        Ui.Place(slot, width - ControlWidth, y, ControlWidth, ControlHeight);
        switch (control)
        {
            case ChoiceRow choice: AddChoice(slot, choice); break;
            case LineRow line: Ui.Fill(Ui.Text(slot, line.Value, 20f, line.Good ? Look.Accent : Look.Bad, TextAlignmentOptions.MidlineRight).rectTransform, 0f); break;
            case ToggleRow toggle: AddToggle(slot, toggle); break;
            case SliderRow slider: AddSlider(slot, slider); break;
            case TextRow text: AddText(slot, text); break;
            case KeyRow key: AddKey(slot, key); break;
            case ButtonRow button: Ui.Fill(Ui.Button(slot, button.Label, button.Caption, Ui.Kind.Field, () => { button.OnClick(); Changed(); }).Rect, 0f); break;
        }
        return Mathf.Max(used, ControlHeight) + Gap;
    }

    private static float Wrapped(RectTransform content, string value, float size, float x, float y, float width, Color? color = null, bool plain = false)
    {
        var text = Ui.Text(content, value, size, color ?? Look.Soft, TextAlignmentOptions.TopLeft);
        if (plain) text.richText = text.parseCtrlCharacters = false;
        text.textWrappingMode = TextWrappingModes.Normal;
        var height = text.GetPreferredValues(value, width, 0f).y;
        Ui.Place(text.rectTransform, x, y, width, height);
        return height;
    }

    private void AddChoice(RectTransform slot, ChoiceRow row)
    {
        RectTransform rect = null!;
        TextMeshProUGUI caption = null!;
        void Refresh()
        {
            var now = row.Get();
            caption.text = now >= 0 && now < row.Choices.Count ? row.Choices[now] : "";
            var quiet = row.Quiet < 0 || now == row.Quiet;
            caption.color = quiet ? Look.Text : Look.Accent; // Anything changed from its default stands out.
        }
        (rect, caption) = Ui.Button(slot, row.Label, "", Ui.Kind.Field, () => OpenList(rect, row, Refresh), Look.IsGame ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft);
        Ui.Fill(rect, 0f);
        var arrow = Ui.Text(rect, ">", 20f, Color.white, TextAlignmentOptions.Center).rectTransform;
        Ui.Place(arrow, ControlWidth - 38f, 10f, 24f, 24f);
        arrow.pivot = new Vector2(0.5f, 0.5f);
        arrow.anchoredPosition = new Vector2(ControlWidth - 26f, -ControlHeight / 2f);
        arrow.localRotation = Quaternion.Euler(0f, 0f, -90f);
        Refresh();
    }

    private void OpenList(RectTransform from, ChoiceRow row, Action refresh)
    {
        const float item = 42f, most = 8f;
        CloseList();
        _list = Ui.Box(_shade, "ListCatcher", Color.clear); // A click anywhere else closes the list.
        _list.gameObject.SetActive(false);
        Ui.Fill(_list, 0f);
        _list.gameObject.AddComponent<Button>().onClick.AddListener((UnityAction)(() => CloseList()));

        var height = Mathf.Min(row.Choices.Count, most) * item + 4f;
        var frame = Ui.Framed(_list, "List", Ui.Kind.Window);
        var corner = from.rect;
        Vector2 below = _shade.InverseTransformPoint(from.TransformPoint(new Vector3(corner.xMin, corner.yMin, 0f)));
        Vector2 above = _shade.InverseTransformPoint(from.TransformPoint(new Vector3(corner.xMin, corner.yMax, 0f)));
        var fits = below.y - height - 4f > -Height / 2f; // Inside the window, so the list never covers Close.
        frame.anchorMin = frame.anchorMax = new Vector2(0.5f, 0.5f);
        frame.pivot = new Vector2(0f, fits ? 1f : 0f);
        frame.anchoredPosition = fits ? below + new Vector2(0f, -4f) : above + new Vector2(0f, 4f);
        frame.sizeDelta = new Vector2(ControlWidth, height);

        var content = Ui.Scroll(frame, 2f, 2f, ControlWidth - 4f, height - 4f);
        var full = row.Choices.Count <= most ? ControlWidth - 4f : content.sizeDelta.x;
        content.sizeDelta = new Vector2(full, row.Choices.Count * item);
        for (var i = 0; i < row.Choices.Count; i++)
        {
            var index = i;
            var here = i == row.Get();
            var (rect, name) = Ui.Button(content, row.Choices[i], row.Choices[i], Ui.Kind.Plain, () =>
            {
                CloseList();
                row.Set(index);
                refresh();
                Changed();
            }, TextAlignmentOptions.MidlineLeft);
            if (here) name.color = Look.Accent;
            Hover(rect);
            Ui.Place(rect, 0f, i * item, full, item);
        }
        _list.gameObject.SetActive(true);
    }

    internal bool CloseList()
    {
        if (_list == null) return false;
        Ui.Remove(_list);
        _list = null;
        return true;
    }

    private void AddToggle(RectTransform slot, ToggleRow row)
    {
        Action draw = null!;
        var rect = Ui.Framed(slot, row.Label, Ui.Kind.Plain);
        rect.gameObject.AddComponent<Button>().onClick.AddListener((UnityAction)(() => Ui.Safely(row.Label, () =>
        {
            row.Set(!row.Get());
            Refresh();
            Changed();
        })));
        if (Look.IsGame)
        {
            // The game's own tick box: a dark square with a green cross.
            Ui.Place(rect, ControlWidth - 100f, 0f, 100f, ControlHeight);
            var box = Ui.Layer(rect, "Box", null!, Look.Field);
            Ui.Place(box, 72f, 6f, 28f, 28f);
            var cross = Ui.Text(box, "<b>X</b>", 21f, Look.Accent, TextAlignmentOptions.Center);
            Ui.Fill(cross.rectTransform, 0f);
            var word = Ui.Text(rect, "", 18f, Look.Soft, TextAlignmentOptions.MidlineRight);
            Ui.Place(word.rectTransform, 0f, 0f, 60f, ControlHeight);
            draw = () => { cross.gameObject.SetActive(row.Get()); word.text = row.Get() ? "On" : "Off"; word.color = row.Get() ? Look.Text : Look.Soft; };
        }
        else
        {
            Ui.Place(rect, ControlWidth - 52f, 6f, 52f, 28f);
            var track = Ui.Layer(rect, "Track", Look.Rounded(14), Look.Field);
            var knob = Ui.Layer(rect, "Knob", Look.Rounded(11), Color.white);
            draw = () => { track.GetComponent<Image>().color = row.Get() ? Look.Main : Look.FieldLine; Ui.Place(knob, row.Get() ? 27f : 3f, 3f, 22f, 22f); };
        }
        void Refresh() => draw();
        Refresh();
    }

    /// <summary>Marks the page that is open.</summary>
    private static void Highlight(RectTransform tab, float tall)
    {
        if (Look.IsGame)
        {
            Ui.Layer(tab, "Here", Look.FadeRight, new Color(0.72f, 0.60f, 0.05f, 0.85f)).SetAsFirstSibling();
            return;
        }
        Ui.Layer(tab, "Here", Look.Rounded(8), Look.Field).SetAsFirstSibling();
        var bar = Ui.Layer(tab, "Bar", Look.Rounded(2), Look.Accent);
        Ui.Place(bar, 0f, 10f, 4f, tall - 20f);
    }

    /// <summary>A soft light under the mouse.</summary>
    private static void Hover(RectTransform rect)
    {
        var light = Ui.Layer(rect, "Hover", Look.IsGame ? Look.FadeRight : Look.Rounded(8), Color.white);
        light.SetAsFirstSibling();
        var button = rect.GetComponent<Button>();
        button.targetGraphic = light.GetComponent<Image>();
        var colors = button.colors;
        colors.normalColor = colors.selectedColor = new Color(1f, 1f, 1f, 0f);
        colors.highlightedColor = new Color(1f, 1f, 1f, 0.07f);
        colors.pressedColor = new Color(1f, 1f, 1f, 0.14f);
        // Start transparent. Otherwise the first transition fades out a solid white rectangle.
        button.targetGraphic.canvasRenderer.SetColor(colors.normalColor);
        button.colors = colors;
    }

    private void AddKey(RectTransform slot, KeyRow row)
    {
        var now = row.Get();
        var (rect, _) = Ui.Button(slot, row.Label, now == KeyCode.None ? "None" : now.ToString(), Ui.Kind.Field, () =>
        {
            Show(_page, keepScroll: true); // Puts any other key that was waiting back to normal.
            var button = _content!.Find(row.Label)?.Find(row.Label);
            Hotkeys.Listen(key =>
            {
                if (key != KeyCode.Escape) row.Set(key is KeyCode.Backspace or KeyCode.Delete ? KeyCode.None : key);
                Show(_page, keepScroll: true);
                Changed();
            });
            if (button == null) return;
            button.GetComponentInChildren<TextMeshProUGUI>().text = "Press a key";
            button.GetComponentInChildren<TextMeshProUGUI>().color = Look.Accent;
        });
        Ui.Place(rect, ControlWidth - 180f, 0f, 180f, ControlHeight);
    }

    private void AddSlider(RectTransform slot, SliderRow row)
    {
        const float valueWidth = 96f, knob = 20f;
        var value = Ui.Text(slot, row.Show(row.Get()), 18f, Look.Text, TextAlignmentOptions.MidlineRight);
        Ui.Place(value.rectTransform, ControlWidth - valueWidth, 0f, valueWidth, ControlHeight);

        var root = Ui.Box(slot, "Slider", Color.clear);
        Ui.Place(root, 0f, 0f, ControlWidth - valueWidth - 12f, ControlHeight);
        var track = Ui.Layer(root, "Track", Look.Rounded(3), Look.IsGame ? Look.Field : Look.FieldLine);
        Middle(track, 0f, 6f);
        var fillArea = Ui.Empty(root, "FillArea");
        Middle(fillArea, 0f, 6f);
        var fill = Ui.Layer(fillArea, "Fill", Look.Rounded(3), Look.Accent);
        var handleArea = Ui.Empty(root, "HandleArea");
        Ui.Fill(handleArea, knob / 2f, (ControlHeight - knob) / 2f);
        var handle = Ui.Layer(handleArea, "Handle", Look.Rounded(10), Color.white);
        handle.GetComponent<Image>().raycastTarget = true;
        handle.sizeDelta = new Vector2(knob, 0f);

        var slider = root.gameObject.AddComponent<Slider>();
        slider.fillRect = fill;
        slider.handleRect = handle;
        slider.targetGraphic = handle.GetComponent<Image>();
        slider.minValue = row.Min;
        slider.maxValue = row.Max;
        slider.wholeNumbers = row.Whole;
        slider.value = row.Get();

        slider.onValueChanged.AddListener((UnityAction<float>)(Action<float>)(v => Ui.Safely(row.Label, () =>
        {
            // A drag changes the value many times, so the file is written once, when the page closes.
            var files = _page.Files.Where(file => file.SaveOnConfigSet).ToArray();
            foreach (var file in files) { file.SaveOnConfigSet = false; _unsaved.Add(file); }
            try { row.Set(v); }
            finally { foreach (var file in files) file.SaveOnConfigSet = true; }
            value.text = row.Show(row.Get());
            Changed();
        })));

        static void Middle(RectTransform rect, float side, float height)
        {
            rect.anchorMin = new Vector2(0f, 0.5f);
            rect.anchorMax = new Vector2(1f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(-2f * side, height);
        }
    }

    private void AddText(RectTransform slot, TextRow row)
    {
        var frame = Ui.Framed(slot, row.Label, Ui.Kind.Field);
        Ui.Fill(frame, 0f);
        frame.gameObject.SetActive(false); // The input box needs its parts before it wakes up.
        var area = Ui.Empty(frame, "TextArea");
        Ui.Fill(area, 14f, 4f);
        area.gameObject.AddComponent<RectMask2D>();
        var text = Ui.Text(area, "", 20f, Color.white);
        text.textWrappingMode = TextWrappingModes.NoWrap;
        Ui.Fill(text.rectTransform, 0f);

        var input = frame.gameObject.AddComponent<TMP_InputField>();
        input.textViewport = area;
        input.textComponent = text;
        input.fontAsset = Ui.Font;
        input.pointSize = 20f;
        input.lineType = TMP_InputField.LineType.SingleLine;
        input.targetGraphic = frame.GetComponent<Image>();
        input.text = row.Get();
        input.onEndEdit.AddListener((UnityAction<string>)(Action<string>)(v => Ui.Safely(row.Label, () =>
        {
            Hotkeys.EndEdit();
            if (v == row.Get()) return;
            row.Set(v);
            Changed();
        })));
        frame.gameObject.SetActive(true);
    }
}
