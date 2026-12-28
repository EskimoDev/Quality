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
        Ui.Safely("screen buttons", ScreenButtons.Tick);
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
    private readonly float _tall; // A window with little in it can be lower.
    private float FooterY => _tall - FooterInset - FooterButtonHeight;
    private static MenuPage? _lastPage;

    internal static MenuWindow? Current { get; private set; }

    private readonly RectTransform _shade, _box;
    private readonly TMP_Text? _title;
    private readonly HashSet<BepInEx.Configuration.ConfigFile> _unsaved = new();
    private RectTransform? _body, _list, _content, _side;
    private List<MenuRow> _shown = new();
    private readonly TextMeshProUGUI _status;
    private readonly List<Panel> _panels = new();
    private Button? _footer;
    private MenuPage _page = null!;
    private bool _leaving;
    internal MenuPage Page => _page;
    /// <summary>The window of "Send feedback", while it is open over this one.</summary>
    internal RectTransform? FeedbackWindow { get; private set; }
    internal RectTransform Hint => _status.rectTransform;

    internal MenuWindow(MenuPage? page)
    {
        Current = this;
        _tall = page is { IsWindow: true, WindowHeight: > 0f } ? Mathf.Clamp(page.WindowHeight, 300f, Height) : Height;
        var root = Overlay.Root;

        // Covers the screen, so clicks cannot reach the game underneath.
        if (Look.IsGame)
        {
            (_shade, _) = NativeWindow.Take(root);
            _box = Native.Inside(_shade, "Box");
            _title = Native.Inside(_box, "Title").GetComponent<TMP_Text>();
            var cross = Native.Inside(_box, "Close").GetComponent<Button>();
            cross.name = "X";
            cross.onClick.AddListener((UnityAction)Close);
        }
        else
        {
            _shade = Ui.Box(root, WindowName, Look.Shade);
            Ui.Fill(_shade, 0f);
            _box = Ui.Framed(_shade, "Box", Ui.Kind.Window);
        }
        _shade.name = WindowName;
        _shade.SetAsLastSibling();
        _box.sizeDelta = new Vector2(Width, _tall);

        var (close, closeText) = page?.Last is { } last
            ? Ui.Button(_box, "Close", page.Say(last.Caption), Ui.Kind.Main, last.Run)
            : Ui.Button(_box, "Close", T("Close"), Ui.Kind.Main, Close);
        Ui.Shrink(closeText);
        Ui.Place(close, Width - Pad - FooterButtonWidth, FooterY, FooterButtonWidth, FooterButtonHeight);
        // The plain look has no cross, so it always needs the button.
        if (page is { HasClose: false } && Look.IsGame) close.gameObject.SetActive(false);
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
        var page = _page;
        if (page.AskReset != null) page.AskReset(Apply);
        else Apply();

        void Apply()
        {
            foreach (var setting in page.Settings) setting.BoxedValue = setting.DefaultValue;
            if (page.Reset != null) Ui.Safely(page.Title, page.Reset);
            if (Current != this || _page != page) return;
            Changed();
            Show(page);
        }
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
            _status.text = Say(text);
            _status.color = tone is { } chosen ? Panel.Color(chosen) : Look.Amber;
            if (_footer != null && _page.FooterAction is { } action) _footer.interactable = action.Enabled();
        });

        var width = _status.rectTransform.sizeDelta.x;
        var textHeight = Mathf.Ceil(_status.GetPreferredValues(_status.text, width, 0f).y) + 4f;
        var height = Mathf.Clamp(textHeight, FooterButtonHeight, _tall - Top - FooterInset * 2f - ControlHeight);
        var top = _tall - FooterInset - height;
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
        // A file that can't be written must not keep the window open.
        foreach (var file in _unsaved) if (file.SaveOnConfigSet) Ui.Safely("saving the settings", file.Save);
        _unsaved.Clear();
    }

    private void Show(MenuPage page, bool keepScroll = false)
    {
        if (page.Rows.Count == 0 && page.SubPages.Count > 0) page = page.SubPages[0];
        var scrolled = keepScroll && _content != null ? _content.anchoredPosition.y : 0f;
        if (page != _page)
        {
            Leave();
            if (Current == this && page.Opened != null) Ui.Safely(page.Title, page.Opened);
        }
        if (Current != this) return;
        Save();
        CloseList();
        CloseFeedback();
        Hotkeys.Listen(null);
        _page = page;
        if (!page.IsWindow) _lastPage = page;
        Ui.Remove(_body);
        _body = Ui.Empty(_box, "Body");
        // TextMeshPro needs to be awake to measure wrapped rows.
        var group = _body.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        Ui.Place(_body, 0f, 0f, Width, _tall);
        _panels.Clear();
        _footer = null;
        var used = FooterButtonWidth + Gap; // The space on the right that the buttons take, with Close as the last one.
        if (page.FooterAction is { } action)
        {
            var (button, caption) = Ui.Button(_body, action.Caption, Say(action.Caption), Ui.Kind.Main, () => { if (action.Enabled()) action.Run(); Changed(); });
            var wide = Mathf.Clamp(Mathf.Ceil(caption.GetPreferredValues(caption.text).x) + 36f, FooterButtonWidth, FooterButtonWidth * 2f);
            Ui.Place(button, Width - Pad - used - wide, FooterY, wide, FooterButtonHeight);
            used += wide + Gap;
            _footer = button.GetComponent<Button>();
        }

        var height = (page.HasClose || !Look.IsGame ? FooterY : _tall) - FooterInset - Top;
        var hasReset = page.Settings.Count > 0;
        if (hasReset)
        {
            var (reset, resetText) = Ui.Button(_body, "Reset", T("Reset page"), Ui.Kind.Side, Reset);
            Ui.Shrink(resetText);
            Ui.Place(reset, Width - Pad - used - FooterButtonWidth, FooterY, FooterButtonWidth, FooterButtonHeight);
            used += FooterButtonWidth + Gap;
        }
        if (Feedback.IsFor(page))
        {
            var (send, sendText) = Ui.Button(_body, "Feedback", T("Send feedback"), Ui.Kind.Side, OpenFeedback);
            var wide = Mathf.Clamp(Mathf.Ceil(sendText.GetPreferredValues(sendText.text).x) + 36f, 220f, 260f);
            Ui.Shrink(sendText);
            Ui.Place(send, Width - Pad - used - wide, FooterY, wide, FooterButtonHeight);
            used += wide + Gap;
        }
        Ui.Place(_status.rectTransform, Pad, FooterY, Width - Pad * 2f - used, FooterButtonHeight);
        float y = 0f, x = Pad;
        var message = page.IsWindow ? null : GameCheck.Message;
        if (Look.IsGame)
        {
            _title!.text = Say(page.IsWindow ? page.Title : (page.Parent ?? page).Title).ToUpper(Translations.Culture);
            if (message != null) Ui.Place(Ui.Text(_body, message.Value.Text, 16f, message.Value.IsProblem ? Look.Amber : Look.Soft, TextAlignmentOptions.Center).rectTransform, Pad, 48f, Width - Pad * 2, 30f);
        }
        else
        {
            if (page.IsWindow) Ui.Place(Ui.Text(_body, Say(page.Title), 26f, Look.Text).rectTransform, Pad, 18f, Width - Pad * 2, 48f);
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
        // In a question, measure the wrapped text and footer before making room for a leading picture.
        var logo = page.IsChoice ? _shown.FirstOrDefault() as PictureRow : null;
        foreach (var row in _shown)
        {
            if (ReferenceEquals(row, logo)) continue;
            try { y += Add(content, row, y); }
            catch (Exception e) { Plugin.Logger.LogError($"{page.ModId}: could not show {row}. {e}"); }
        }
        Ui.SetHeight(content, y);
        content.anchoredPosition = new Vector2(0f, scrolled);
        ShowStatus();
        const float logoGap = 4f;
        if (logo != null && y + logo.Height + logoGap <= content.parent.GetComponent<ScrollRect>().viewport.sizeDelta.y)
            Ui.Safely(logo.Name, () =>
            {
                var rows = content.childCount;
                var tall = Add(content, logo, 0f);
                if (tall <= 0f) return;
                for (var i = 0; i < rows; i++)
                    content.GetChild(i).GetComponent<RectTransform>().anchoredPosition -= new Vector2(0f, tall + logoGap);
                Ui.SetHeight(content, y + tall + logoGap);
            });
        group.alpha = 1f;

        void AddTab(RectTransform side, MenuPage other, float indent, float tall)
        {
            var here = other == page;
            var (tab, name) = Ui.Button(side, $"Page {other.Title}", other.Say(other.Title), Ui.Kind.Tab, () => Show(other), TextAlignmentOptions.MidlineLeft);
            Ui.Shrink(name);
            name.color = here || other == page.Parent ? Look.Text : Look.Soft;
            if (here) Highlight(tab, tall);
            else Ui.Hover(tab);
            Ui.Place(tab, indent, y, side.sizeDelta.x - indent, tall);
            y += tall + 4f;
        }
    }

    /// <summary>A text of the page's own mod in the player's language. It was made when the mod loaded, before the game had one.</summary>
    private string Say(string text) => _page.Say(text);

    /// <summary>Adds one row and returns the height it used.</summary>
    private float Add(RectTransform content, MenuRow row, float y)
    {
        var width = content.sizeDelta.x;
        switch (row)
        {
            case PictureRow picture:
                var part = NativeUi.Picture(content, picture.From, picture.Name);
                var sprite = part.Rect.GetComponent<Image>().sprite;
                if (sprite == null) { part.Remove(); return 0f; }
                var size = sprite.rect.size;
                var scale = Mathf.Min(width / size.x, picture.Height / size.y);
                part.Place(0f, y, size.x * scale, size.y * scale);
                return size.y * scale;
            case HeaderRow header:
                var above = y > 0f ? 18f : 0f;
                if (Look.IsGame)
                {
                    NativeUi.Heading(content, Say(header.Text)).Place(0f, y + above, width, 40f);
                    Ui.Rule(content, 0f, y + above + 40f, width);
                    return above + 54f;
                }
                Ui.Place(Ui.Text(content, Say(header.Text), 18f, Look.Heading).rectTransform, 0f, y + above, width, 32f);
                Ui.Rule(content, 0f, y + above + 34f, width);
                return above + 48f;
            case NoteRow note:
                return Wrapped(content, note.IsPlain ? note.Text() : Say(note.Text()), 18f, 0f, y, width, plain: note.IsPlain) + Gap;
            case PanelRow section:
                var panel = section.Show(content, y, Changed);
                _panels.Add(panel);
                return panel.Height + Gap;
        }

        var control = (ControlRow)row;
        var labelWidth = width - ControlWidth - 24f;
        var used = Wrapped(content, Say(control.Label), 20f, 0f, y + 7f, labelWidth, Look.Text) + 8f;
        if (control.Help != "") used += Wrapped(content, Say(control.Help), 16f, 0f, y + used, labelWidth);
        var slot = Ui.Empty(content, control.Label);
        // The text starts 7 below the top of the row.
        Ui.Place(slot, width - ControlWidth, _page.IsChoice ? y + 7f + (used - 7f - ControlHeight) / 2f : y, ControlWidth, ControlHeight);
        switch (control)
        {
            case ChoiceRow choice: AddChoice(slot, choice); break;
            case LineRow line: Ui.Fill(Ui.Text(slot, Say(line.Value), 20f, line.Good ? Look.Accent : Look.Bad, TextAlignmentOptions.MidlineRight).rectTransform, 0f); break;
            case ToggleRow toggle: AddToggle(slot, toggle); break;
            case SliderRow slider: AddSlider(slot, slider); break;
            case TextRow text: AddText(slot, text); break;
            case KeyRow key: AddKey(slot, key); break;
            case ButtonRow button:
                var (rect, caption) = Ui.Button(slot, button.Label, Say(button.Caption), Ui.Kind.Side, () => { button.OnClick(); Changed(); });
                Ui.Shrink(caption);
                Ui.Fill(rect, 0f);
                break;
        }
        return Mathf.Max(used, ControlHeight) + Gap;
    }

    private void OpenFeedback()
    {
        if (FeedbackWindow != null) return;
        CloseList();
        FeedbackWindow = Feedback.Window(_shade, () => CloseFeedback());
    }

    internal bool CloseFeedback()
    {
        if (FeedbackWindow == null) return false;
        Ui.Remove(FeedbackWindow);
        FeedbackWindow = null;
        return true;
    }

    internal static float Wrapped(RectTransform content, string value, float size, float x, float y, float width, Color? color = null, bool plain = false)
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
        NativeControl<int> list = null!;
        var choices = row.Choices.Select(Say).ToList();
        void Refresh()
        {
            var now = row.Get();
            list.Value = now;
            var quiet = row.Quiet < 0 || now == row.Quiet;
            list.Rect.GetComponentInChildren<TMP_Text>().color = quiet ? Look.Text : Look.Accent; // Anything changed from its default stands out.
        }
        list = NativeUi.Dropdown(slot, choices, row.Get(), index => { row.Set(index); Refresh(); Changed(); }, (from, now, pick) =>
        {
            CloseList();
            // Inside the window, so the list never covers Close.
            _list = Ui.List(_shade, from, -_tall / 2f, choices, now, pick, () => CloseList());
        }).Place(0f, 0f, ControlWidth, ControlHeight);
        list.Rect.name = row.Label;
        Refresh();
    }

    internal bool CloseList()
    {
        if (StyledDropdown.IsListOpen && StyledDropdown._owner is { } owner && owner.transform.IsChildOf(_shade)) // Not one on the page behind.
        {
            StyledDropdown.CloseList();
            return true;
        }
        if (_list == null) return false;
        Ui.Remove(_list);
        _list = null;
        return true;
    }

    private void AddToggle(RectTransform slot, ToggleRow row)
    {
        if (Look.IsGame)
        {
            NativeControl<bool> box = null!;
            void Name() => Native.Inside(box.Rect, "Caption").GetComponent<TMP_Text>().text = row.Get() ? T("On") : T("Off");
            box = NativeUi.Toggle(slot, "", row.Get(), on =>
            {
                row.Set(on);
                box.Value = row.Get();
                Name();
                Changed();
            }).Place(0f, 0f, 120f, ControlHeight);
            box.Rect.name = row.Label;
            Name();
            return;
        }

        var rect = Ui.Framed(slot, row.Label, Ui.Kind.Plain);
        Ui.Place(rect, ControlWidth - 52f, 6f, 52f, 28f);
        var track = Ui.Layer(rect, "Track", Look.Rounded(14), Look.Field);
        var knob = Ui.Layer(rect, "Knob", Look.Rounded(11), Color.white);
        rect.gameObject.AddComponent<Button>().onClick.AddListener((UnityAction)(() => Ui.Safely(row.Label, () =>
        {
            row.Set(!row.Get());
            Refresh();
            Changed();
        })));
        Refresh();

        void Refresh()
        {
            track.GetComponent<Image>().color = row.Get() ? Look.Main : Look.FieldLine;
            Ui.Place(knob, row.Get() ? 27f : 3f, 3f, 22f, 22f);
        }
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

    private void AddKey(RectTransform slot, KeyRow row)
    {
        var now = row.Get();
        var (rect, _) = Ui.Button(slot, row.Label, now == KeyCode.None ? T("None") : now.ToString(), Ui.Kind.Field, () =>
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
            button.GetComponentInChildren<TextMeshProUGUI>().text = T("Press a key");
            button.GetComponentInChildren<TextMeshProUGUI>().color = Look.Accent;
        });
        Ui.Place(rect, ControlWidth - 180f, 0f, 180f, ControlHeight);
    }

    private void AddSlider(RectTransform slot, SliderRow row)
    {
        const float valueWidth = 96f;
        var value = Ui.Text(slot, Say(row.Show(row.Get())), 18f, Look.Text, TextAlignmentOptions.MidlineRight);
        Ui.Place(value.rectTransform, ControlWidth - valueWidth, 0f, valueWidth, ControlHeight);

        NativeUi.Slider(slot, row.Get(), row.Min, row.Max, v =>
        {
            // A drag changes the value many times, so the file is written once, when the page closes.
            var files = _page.Files.Where(file => file.SaveOnConfigSet).ToArray();
            foreach (var file in files) { file.SaveOnConfigSet = false; _unsaved.Add(file); }
            try { row.Set(v); }
            finally { foreach (var file in files) file.SaveOnConfigSet = true; }
            value.text = Say(row.Show(row.Get()));
            Changed();
        }, row.Whole).Place(0f, 10f, ControlWidth - valueWidth - 12f, 20f);
    }

    private void AddText(RectTransform slot, TextRow row)
    {
        NativeUi.TextBox(slot, row.Get(), v =>
        {
            row.Set(v);
            Changed();
        }).Place(0f, 0f, ControlWidth, ControlHeight).Rect.name = row.Label;
    }
}
