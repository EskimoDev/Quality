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

    private static void Postfix(SettingsWindow __instance) => _page = __instance;

    internal static bool IsOpen => _page != null && _page.gameObject.activeInHierarchy;
}

/// <summary>
/// The "Quality" button shown with the Settings page, in the main menu and in a career. It is on Quality's own layer, so it is still
/// there when another mod has replaced that page.
/// </summary>
internal static class SettingsButton
{
    private static RectTransform? _button;

    internal static void Refresh()
    {
        var show = SettingsPatch.IsOpen && ModMenu.Pages.Count > 0 && !ModMenu.IsOpen;
        if (_button != null) { if (_button.gameObject.activeSelf != show) _button.gameObject.SetActive(show); }
        if (!show) return;

        if (_button == null) _button = Ui.Button(Overlay.Root, "ModOptionsButton", "Quality", Ui.Green, Ui.GreenLine, () => ModMenu.Open()).Rect;
        _button.sizeDelta = new Vector2(200f, 48f);
        // In a career, below Continue. In the main menu, above the middle, where there is only background.
        _button.anchorMin = _button.anchorMax = _button.pivot = GamePages.IsOpen ? Vector2.one : new Vector2(0.5f, 1f);
        _button.anchoredPosition = GamePages.IsOpen ? new Vector2(-24f, -106f) : new Vector2(216f, -40f);
    }
}

internal sealed class MenuWindow
{
    private const string WindowName = "ModOptionsWindow";
    private const float Width = 1240f, Height = 820f, Pad = 32f, Top = 96f, Bottom = 84f, SideWidth = 260f;
    private const float ControlWidth = 320f, ControlHeight = 44f, Gap = 12f;
    private static MenuPage? _lastPage;

    internal static MenuWindow? Current { get; private set; }

    private readonly RectTransform _shade, _box;
    private readonly HashSet<BepInEx.Configuration.ConfigFile> _unsaved = new();
    private RectTransform? _body, _list, _content;
    private List<MenuRow> _shown = new();
    private readonly TextMeshProUGUI _status;
    private MenuPage _page = null!;

    internal MenuWindow(MenuPage? page)
    {
        Current?.Close();
        Current = this;
        var root = Overlay.Root;

        // Covers the screen, so clicks cannot reach the game underneath.
        _shade = Ui.Box(root, WindowName, Ui.Shade);
        Ui.Fill(_shade, 0f);
        _shade.SetAsLastSibling();
        _box = Ui.Framed(_shade, "Box", Ui.Panel, Ui.Line);
        _box.sizeDelta = new Vector2(Width, Height);

        Ui.Place(Ui.Button(_box, "Close", "Close", Ui.Green, Ui.GreenLine, Close).Rect, Width - Pad - 160f, Height - Bottom + 20f, 160f, 44f);
        _status = Ui.Text(_box, "", 18f, Ui.Amber);
        Ui.Place(_status.rectTransform, Pad, Height - Bottom + 20f, Width - Pad * 2 - 160f * 2 - Gap * 2, 44f);
        Show(page ?? _lastPage ?? ModMenu.Pages[0]);
    }

    internal void Close()
    {
        Current = null;
        Hotkeys.Listen(null);
        Leave();
        UnityEngine.Object.Destroy(_shade.gameObject);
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
        if (_page.Changed != null) Ui.Safely(_page.Title, _page.Changed);
        DayAdvance.Refresh();
        if (!_shown.SequenceEqual(_page.Rows.Where(r => r.IsVisible))) Show(_page, keepScroll: true);
        ShowStatus();
    }

    private void Leave()
    {
        Save();
        if (_page?.Closed != null) Ui.Safely(_page.Title, _page.Closed);
    }

    private void ShowStatus() => Ui.Safely("status", () => _status.text = _page.StatusText?.Invoke() ?? "");

    private void Save()
    {
        foreach (var file in _unsaved) file.Save();
        _unsaved.Clear();
    }

    private void Show(MenuPage page, bool keepScroll = false)
    {
        if (page.Rows.Count == 0 && page.SubPages.Count > 0) page = page.SubPages[0];
        var scrolled = keepScroll && _content != null ? _content.anchoredPosition.y : 0f;
        if (page != _page) Leave();
        Save();
        CloseList();
        Hotkeys.Listen(null);
        _page = page;
        if (!page.IsWindow) _lastPage = page;
        if (_body != null) UnityEngine.Object.Destroy(_body.gameObject);
        _body = Ui.Empty(_box, "Body");
        Ui.Place(_body, 0f, 0f, Width, Height);

        const float height = Height - Top - Bottom;
        if (page.Settings.Count > 0)
            Ui.Place(Ui.Button(_body, "Reset", "Reset page", Ui.Field, Ui.Line, Reset).Rect, Width - Pad - 160f * 2 - Gap, Height - Bottom + 20f, 160f, 44f);
        float y = 0f, x = Pad;
        if (page.IsWindow) Ui.Place(Ui.Text(_body, page.Title, 30f, Color.white).rectTransform, Pad, 20f, Width - Pad * 2, 48f);
        else
        {
            Ui.Place(Ui.Logo(_body), Pad, 26f, 136f, 40f);
            var message = GameCheck.Message;
            Ui.Place(Ui.Text(_body, message?.Text ?? "Options for Quality and the mods that use it", 18f, message?.IsProblem == true ? Ui.Amber : Ui.Grey).rectTransform, Pad + 160f, 20f, Width - Pad * 2 - 160f, 48f);
            var side = Ui.Scroll(_body, Pad, Top, SideWidth, height);
            foreach (var mod in ModMenu.Pages)
            {
                AddTab(side, mod, 0f, 48f);
                if (mod == page || mod == page.Parent)
                    foreach (var sub in mod.SubPages) AddTab(side, sub, 24f, 40f);
            }
            Ui.SetHeight(side, y);
            x += SideWidth + 24f;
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
        ShowStatus();
        content.anchoredPosition = new Vector2(0f, Mathf.Clamp(scrolled, 0f, Mathf.Max(0f, y - height)));

        void AddTab(RectTransform side, MenuPage other, float indent, float tall)
        {
            var here = other == page;
            var (tab, _) = Ui.Button(side, $"Page {other.Title}", other.Title, here ? Ui.Green : Ui.Field, here ? Ui.GreenLine : Ui.Field, () => Show(other), TextAlignmentOptions.MidlineLeft);
            Ui.Place(tab, indent, y, side.sizeDelta.x - indent, tall);
            y += tall + 8f;
        }
    }

    /// <summary>Adds one row and returns the height it used.</summary>
    private float Add(RectTransform content, MenuRow row, float y)
    {
        var width = content.sizeDelta.x;
        switch (row)
        {
            case HeaderRow header:
                var above = y > 0f ? 16f : 0f;
                Ui.Place(Ui.Text(content, header.Text, 22f, Ui.Amber).rectTransform, 0f, y + above, width, 40f);
                return above + 48f;
            case NoteRow note:
                return Wrapped(content, note.Text(), 18f, 0f, y, width) + Gap;
        }

        var control = (ControlRow)row;
        var labelWidth = width - ControlWidth - 24f;
        var used = Wrapped(content, control.Label, 21f, 0f, y + 8f, labelWidth, Color.white) + 8f;
        if (control.Help != "") used += Wrapped(content, control.Help, 16f, 0f, y + used, labelWidth);
        var slot = Ui.Empty(content, control.Label);
        Ui.Place(slot, width - ControlWidth, y, ControlWidth, ControlHeight);
        switch (control)
        {
            case ChoiceRow choice: AddChoice(slot, choice); break;
            case ToggleRow toggle: AddToggle(slot, toggle); break;
            case SliderRow slider: AddSlider(slot, slider); break;
            case TextRow text: AddText(slot, text); break;
            case KeyRow key: AddKey(slot, key); break;
            case ButtonRow button: Ui.Fill(Ui.Button(slot, button.Label, button.Caption, Ui.Field, Ui.Line, () => { button.OnClick(); Changed(); }).Rect, 0f); break;
        }
        return Mathf.Max(used, ControlHeight) + Gap;
    }

    private static float Wrapped(RectTransform content, string value, float size, float x, float y, float width, Color? color = null)
    {
        var text = Ui.Text(content, value, size, color ?? Ui.Grey, TextAlignmentOptions.TopLeft);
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
            Ui.Paint(rect, quiet ? Ui.Field : Ui.Green, quiet ? Ui.Line : Ui.GreenLine);
        }
        (rect, caption) = Ui.Button(slot, row.Label, "", Ui.Field, Ui.Line, () => OpenList(rect, row, Refresh), TextAlignmentOptions.MidlineLeft);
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
        Ui.Fill(_list, 0f);
        _list.gameObject.AddComponent<Button>().onClick.AddListener((UnityAction)CloseList);

        var height = Mathf.Min(row.Choices.Count, most) * item + 4f;
        var frame = Ui.Framed(_list, "List", Ui.Panel, Ui.Line);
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
            var (rect, _) = Ui.Button(content, row.Choices[i], row.Choices[i], here ? Ui.Green : Ui.Panel, here ? Ui.Green : Ui.Panel, () =>
            {
                CloseList();
                row.Set(index);
                refresh();
                Changed();
            }, TextAlignmentOptions.MidlineLeft);
            Ui.Place(rect, 0f, i * item, full, item);
        }
    }

    private void CloseList()
    {
        if (_list != null) UnityEngine.Object.Destroy(_list.gameObject);
        _list = null;
    }

    private void AddToggle(RectTransform slot, ToggleRow row)
    {
        RectTransform rect = null!;
        TextMeshProUGUI caption = null!;
        void Refresh()
        {
            var on = row.Get();
            caption.text = on ? "On" : "Off";
            Ui.Paint(rect, on ? Ui.Green : Ui.Field, on ? Ui.GreenLine : Ui.Line);
        }
        (rect, caption) = Ui.Button(slot, row.Label, "", Ui.Field, Ui.Line, () =>
        {
            row.Set(!row.Get());
            Refresh();
            Changed();
        });
        Ui.Place(rect, ControlWidth - 120f, 0f, 120f, ControlHeight);
        Refresh();
    }

    private void AddKey(RectTransform slot, KeyRow row)
    {
        var now = row.Get();
        var (rect, _) = Ui.Button(slot, row.Label, now == KeyCode.None ? "None" : now.ToString(), Ui.Field, Ui.Line, () =>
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
            Ui.Paint(button.GetComponent<RectTransform>(), Ui.Green, Ui.GreenLine);
        });
        Ui.Place(rect, ControlWidth - 180f, 0f, 180f, ControlHeight);
    }

    private void AddSlider(RectTransform slot, SliderRow row)
    {
        const float valueWidth = 84f, knob = 22f;
        var value = Ui.Text(slot, row.Show(row.Get()), 20f, Color.white, TextAlignmentOptions.MidlineRight);
        Ui.Place(value.rectTransform, ControlWidth - valueWidth, 0f, valueWidth, ControlHeight);

        var root = Ui.Box(slot, "Slider", Color.clear);
        Ui.Place(root, 0f, 0f, ControlWidth - valueWidth - 12f, ControlHeight);
        var track = Ui.Box(root, "Track", Ui.Line);
        Middle(track, 0f, 6f);
        var fillArea = Ui.Empty(root, "FillArea");
        Middle(fillArea, 0f, 6f);
        var fill = Ui.Box(fillArea, "Fill", Ui.GreenLine);
        Ui.Fill(fill, 0f);
        var handleArea = Ui.Empty(root, "HandleArea");
        Ui.Fill(handleArea, knob / 2f, (ControlHeight - knob) / 2f);
        var handle = Ui.Box(handleArea, "Handle", Color.white);
        handle.sizeDelta = new Vector2(knob, 0f);

        var slider = root.gameObject.AddComponent<Slider>();
        slider.fillRect = fill;
        slider.handleRect = handle;
        slider.targetGraphic = handle.GetComponent<Image>();
        slider.minValue = row.Min;
        slider.maxValue = row.Max;
        slider.wholeNumbers = row.Whole;
        slider.value = row.Get();

        var files = _page.Files;
        slider.onValueChanged.AddListener((UnityAction<float>)(Action<float>)(v => Ui.Safely(row.Label, () =>
        {
            // A drag changes the value many times, so the file is written once, when the page closes.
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
        var frame = Ui.Framed(slot, row.Label, Ui.Field, Ui.Line);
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
            if (v == row.Get()) return;
            row.Set(v);
            Changed();
        })));
        frame.gameObject.SetActive(true);
    }
}
