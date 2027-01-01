using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>Builds plain interface pieces in the game's colours. Positions are from the parent's top-left corner.</summary>
internal static class Ui
{
    /// <summary>What a box is for. Its looks come from the player's style.</summary>
    /// <remarks>Main is the button that matters, Side any other one.</remarks>
    internal enum Kind { Window, Field, Main, Side, Tab, Plain }

    internal static TMP_FontAsset Font = null!;

    private static Texture2D? _logo;

    /// <summary>The Quality wordmark, 136 by 40. Falls back to plain text if the picture can't be read.</summary>
    internal static RectTransform Logo(Transform parent)
    {
        try
        {
            if (_logo == null)
            {
                using var file = typeof(Ui).Assembly.GetManifestResourceStream("wordmark.png")!;
                var bytes = new byte[file.Length];
                for (var read = 0; read < bytes.Length;) read += file.Read(bytes, read, bytes.Length - read);
                var picture = new Texture2D(2, 2, TextureFormat.RGBA32, true) { hideFlags = HideFlags.HideAndDontSave }; // Kept between scenes.
                ImageConversion.LoadImage(picture, bytes);
                _logo = picture;
            }
            var rect = Empty(parent, "Logo");
            var image = rect.gameObject.AddComponent<RawImage>();
            image.texture = _logo;
            image.raycastTarget = false;
            return rect;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"Could not show the logo: {e.Message}");
            return Text(parent, "Quality", 30f, Color.white).rectTransform;
        }
    }

    internal static RectTransform Empty(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.layer = parent.gameObject.layer;
        var rect = go.AddComponent<RectTransform>();
        rect.SetParent(parent, false);
        return rect;
    }

    internal static RectTransform Box(Transform parent, string name, Color color)
    {
        var rect = Empty(parent, name);
        rect.gameObject.AddComponent<Image>().color = color;
        return rect;
    }

    internal static void Remove(RectTransform? rect)
    {
        if (rect == null) return;
        rect.gameObject.SetActive(false); // Destroy waits until the end of the frame.
        UnityEngine.Object.Destroy(rect.gameObject);
    }

    private static Image Shape(RectTransform rect, Sprite sprite, Color color)
    {
        var image = rect.GetComponent<Image>() ?? rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.type = sprite != null && sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
        image.pixelsPerUnitMultiplier = 1f;
        image.color = color;
        return image;
    }

    // Share the artwork without bringing over any of the game's components or click handlers.
    internal static void CopyImage(Image source, Image target)
    {
        target.sprite = source.sprite;
        target.color = source.color;
        target.material = source.material;
        target.type = source.type;
        target.fillCenter = source.fillCenter;
        target.preserveAspect = source.preserveAspect;
        target.pixelsPerUnitMultiplier = source.pixelsPerUnitMultiplier;
    }

    /// <summary>A picture laid over a box that clicks go through.</summary>
    internal static RectTransform Layer(Transform parent, string name, Sprite sprite, Color color, float margin = 0f)
    {
        var rect = Empty(parent, name);
        Shape(rect, sprite, color).raycastTarget = false;
        Fill(rect, margin);
        return rect;
    }

    /// <summary>A box with a thin border: the outer image is the line, the inner one the fill.</summary>
    internal static RectTransform Framed(Transform parent, string name, Kind kind)
    {
        var (fill, line, radius) = kind switch
        {
            Kind.Window => (Look.Window, Look.WindowLine, 14),
            Kind.Main => (Look.Main, Look.Main, 8),
            Kind.Field or Kind.Side => (Look.Field, Look.FieldLine, 8),
            _ => (Color.clear, Color.clear, 8),
        };
        var outer = Empty(parent, name);
        Shape(outer, Look.Box(radius), line);
        if (kind is Kind.Tab or Kind.Plain) return outer;
        if (Look.IsGame && kind == Kind.Field)
        {
            outer.GetComponent<Image>().color = Look.Input; // One see-through box, as the game's.
            return outer;
        }
        Layer(outer, "Fill", Look.Box(radius - 1), fill, 1f);
        if (Look.IsGame && kind == Kind.Window)
        {
            // The game's windows get darker towards the bottom.
            outer.Find("Fill").GetComponent<Image>().color = Look.WindowLow;
            Layer(outer, "Light", Look.FadeDown, Look.Window, 1f);
        }
        return outer;
    }

    /// <summary>A thin line across, that fades out in the game's style.</summary>
    internal static void Rule(Transform parent, float x, float y, float width)
    {
        var line = Empty(parent, "Rule");
        Shape(line, Look.IsGame ? Look.FadeRight : null!, Look.Rule).raycastTarget = false;
        Place(line, x, y, width, 1f);
    }

    internal static TextMeshProUGUI Text(Transform parent, string value, float size, Color color, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft)
    {
        var text = Empty(parent, "Text").gameObject.AddComponent<TextMeshProUGUI>();
        text.font = Font;
        text.fontSize = size;
        text.color = color;
        text.alignment = align;
        text.raycastTarget = false;
        text.text = value;
        return text;
    }

    /// <summary>Other languages often need more room than the English that the space was measured for. Letters up to a third smaller are still easy to read.</summary>
    internal static void Shrink(TMP_Text text)
    {
        if (Translations.IsEnglish) return;
        (text.fontSizeMax, text.fontSizeMin) = (text.fontSize, text.fontSize * 0.68f);
        text.enableAutoSizing = true;
    }

    internal static (RectTransform Rect, TextMeshProUGUI Caption) Button(Transform parent, string name, string caption, Kind kind, Action onClick,
        TextAlignmentOptions align = TextAlignmentOptions.Center)
    {
        var green = kind is Kind.Main or Kind.Side && Look.IsGame;
        var rect = green ? Box(parent, name, Color.clear) : Framed(parent, name, kind);
        var button = rect.gameObject.AddComponent<Button>();
        button.onClick.AddListener((UnityAction)(() => Safely(name, onClick)));
        var text = Text(rect, green ? caption.ToUpperInvariant() : caption, 20f, Look.Text, align);
        if (kind == Kind.Main) text.fontStyle = FontStyles.Bold;
        if (green)
        {
            button.enabled = false; // Start in the normal state once the face and its colours are ready.
            GreenButton(button, text);
            if (kind == Kind.Side)
            {
                NativeUi.Tint(button.targetGraphic.Cast<Image>(), ButtonColor.Cyan);
                text.fontSize = 16f; // As in the game's windows, so that several fit beside each other.
            }
            text.textWrappingMode = TextWrappingModes.NoWrap;
            button.enabled = true;
        }
        text.overflowMode = TextOverflowModes.Ellipsis;
        Fill(text.rectTransform, 14f, 0f);
        return (rect, text);
    }

    private static void GreenButton(Button button, TextMeshProUGUI text)
    {
        var face = Empty(button.transform, "Face");
        face.SetAsFirstSibling();
        var image = face.gameObject.AddComponent<Image>();
        image.raycastTarget = false;
        button.targetGraphic = image;
        var colors = button.colors;
        try
        {
            var calendar = CalendarController.Instance;
            var label = calendar != null ? calendar._continueText : null;
            var source = label != null ? label.GetComponentInParent<Button>() : null;
            if (source != null)
            {
                colors.fadeDuration = source.colors.fadeDuration;
                text.font = label!.font;
                text.fontSharedMaterial = label.fontSharedMaterial;
                text.fontWeight = label.fontWeight;
                text.fontStyle = label.fontStyle;
                var art = source.image;
                var hover = source.transition switch
                {
                    Selectable.Transition.ColorTint => source.colors.normalColor != source.colors.highlightedColor,
                    Selectable.Transition.SpriteSwap => source.spriteState.highlightedSprite != null,
                    _ => false,
                };
                if (hover && art != null && art.sprite != null)
                {
                    CopyImage(art, image);
                    // Continue's visible rim is 44 high. Leave any glow outside the click area.
                    Fill(face, -Mathf.Clamp((art.rectTransform.rect.height - 44f) / 2f, 0f, 16f));
                    button.colors = source.colors;
                    button.spriteState = source.spriteState;
                    button.transition = source.transition;
                    return;
                }
            }
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"Could not use the Continue button's style: {e.Message}"); }

        Shape(face, Look.GreenButton, Color.white);
        Fill(face, -Look.Light);
        colors.normalColor = colors.selectedColor = new Color(0.75f, 0.75f, 0.75f, 1f);
        colors.highlightedColor = Color.white;
        colors.pressedColor = new Color(0.65f, 0.65f, 0.65f, 1f);
        button.colors = colors;
    }

    /// <summary>A vertical scroll area. Add children to the returned content, then set its height with SetHeight.</summary>
    internal static RectTransform Scroll(Transform parent, float x, float y, float width, float height, bool overRows = false)
    {
        var barWidth = Look.IsGame ? 10f : 6f;
        var view = Box(parent, "Scroll", Color.clear); // Clear but still catches the wheel and drags.
        Place(view, x, y, width, height);
        view.gameObject.AddComponent<RectMask2D>();

        var content = Empty(view, "Content");
        Place(content, 0f, 0f, width - barWidth - 8f, height);

        var track = Box(parent, "Scrollbar", Look.IsGame && !overRows ? Look.Input : Color.clear);
        Place(track, x + width - barWidth, y, barWidth, height);
        var handle = Empty(track, "Handle");
        Shape(handle, Look.Box(3), Look.IsGame ? Color.white with { a = 0.5f } : Look.Soft with { a = 0.55f });
        Fill(handle, 0f);
        var bar = track.gameObject.AddComponent<Scrollbar>();
        bar.handleRect = handle;
        bar.targetGraphic = handle.GetComponent<Image>();
        bar.direction = Scrollbar.Direction.BottomToTop;

        var scroll = view.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = view;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 40f;
        scroll.verticalScrollbar = bar;
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        return content;
    }

    /// <summary>A slider without a value yet.</summary>
    internal static RectTransform Slider(Transform parent)
    {
        const float knob = 20f;
        var root = Box(parent, "Slider", Color.clear);
        var track = Layer(root, "Track", Look.Rounded(3), Look.IsGame ? Look.Field : Look.FieldLine);
        Middle(track, 6f);
        var fillArea = Empty(root, "FillArea");
        Middle(fillArea, 6f);
        var fill = Layer(fillArea, "Fill", Look.Rounded(3), Look.Accent);
        var handleArea = Empty(root, "HandleArea");
        Middle(handleArea, knob);
        handleArea.sizeDelta = new Vector2(-knob, knob);
        var handle = Layer(handleArea, "Handle", Look.Rounded(10), Color.white);
        handle.GetComponent<Image>().raycastTarget = true;
        handle.sizeDelta = new Vector2(knob, 0f);

        var slider = root.gameObject.AddComponent<Slider>();
        slider.fillRect = fill;
        slider.handleRect = handle;
        slider.targetGraphic = handle.GetComponent<Image>();
        return root;

        static void Middle(RectTransform rect, float height)
        {
            rect.anchorMin = new Vector2(0f, 0.5f);
            rect.anchorMax = new Vector2(1f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(0f, height);
        }
    }

    /// <summary>An empty text box for one line.</summary>
    internal static RectTransform TextBox(Transform parent, string name)
    {
        var frame = Framed(parent, name, Kind.Field);
        frame.gameObject.SetActive(false); // The input box needs its parts before it wakes up.
        var area = Empty(frame, "TextArea");
        Fill(area, 14f, 4f);
        area.gameObject.AddComponent<RectMask2D>();
        var text = Text(area, "", 20f, Color.white);
        text.textWrappingMode = TextWrappingModes.NoWrap;
        Fill(text.rectTransform, 0f);

        var input = frame.gameObject.AddComponent<TMP_InputField>();
        input.textViewport = area;
        input.textComponent = text;
        input.fontAsset = Font;
        input.pointSize = 20f;
        input.lineType = TMP_InputField.LineType.SingleLine;
        input.targetGraphic = frame.GetComponent<Image>();
        frame.gameObject.SetActive(true);
        return frame;
    }

    /// <summary>A list to pick from, next to the box it belongs to. A click anywhere else on the layer closes it.</summary>
    /// <param name="layer">Covers everything the list may lie over. Its middle is at zero.</param>
    /// <param name="lowest">How far below the middle the list may reach. If it doesn't fit, it opens upwards.</param>
    internal static RectTransform List(RectTransform layer, RectTransform from, float lowest, IReadOnlyList<string> choices, int selected, Action<int> pick, Action close)
    {
        const float item = 42f, most = 8f;
        var corner = from.rect;
        var width = corner.width;
        var catcher = Box(layer, "ListCatcher", Color.clear);
        catcher.gameObject.SetActive(false);
        Fill(catcher, 0f);
        catcher.gameObject.AddComponent<Button>().onClick.AddListener((UnityAction)close);

        var height = Mathf.Min(choices.Count, most) * item + 4f;
        var frame = Framed(catcher, "List", Kind.Window);
        Vector2 below = layer.InverseTransformPoint(from.TransformPoint(new Vector3(corner.xMin, corner.yMin, 0f)));
        Vector2 above = layer.InverseTransformPoint(from.TransformPoint(new Vector3(corner.xMin, corner.yMax, 0f)));
        var fits = below.y - height - 4f > lowest;
        frame.anchorMin = frame.anchorMax = new Vector2(0.5f, 0.5f);
        frame.pivot = new Vector2(0f, fits ? 1f : 0f);
        frame.anchoredPosition = fits ? below + new Vector2(0f, -4f) : above + new Vector2(0f, 4f);
        frame.sizeDelta = new Vector2(width, height);

        var viewWidth = width - 4f;
        var overRows = Look.IsGame && choices.Count > most;
        var content = Scroll(frame, 2f, 2f, viewWidth, height - 4f, overRows);
        var room = choices.Count <= most ? viewWidth : content.sizeDelta.x;
        var rowWidth = overRows ? viewWidth : room;
        content.sizeDelta = new Vector2(room, choices.Count * item);
        for (var i = 0; i < choices.Count; i++)
        {
            var index = i;
            var (rect, name) = Button(content, choices[i], choices[i], Kind.Plain, () => { close(); pick(index); }, TextAlignmentOptions.MidlineLeft);
            if (i == selected) name.color = Look.Accent;
            Hover(rect);
            Place(rect, 0f, i * item, rowWidth, item);
            name.rectTransform.offsetMax -= new Vector2(rowWidth - room, 0f);
        }
        catcher.gameObject.SetActive(true);
        return catcher;
    }

    /// <summary>The box that opens a list, with a small arrow at its right end.</summary>
    internal static (RectTransform Rect, TextMeshProUGUI Caption) ListBox(Transform parent, string name, Action onClick)
    {
        var (rect, caption) = Button(parent, name, "", Kind.Field, onClick, Look.IsGame ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft);
        var arrow = Text(rect, ">", 20f, Color.white, TextAlignmentOptions.Center).rectTransform;
        arrow.anchorMin = arrow.anchorMax = new Vector2(1f, 0.5f);
        arrow.pivot = new Vector2(0.5f, 0.5f);
        arrow.anchoredPosition = new Vector2(-26f, 0f);
        arrow.sizeDelta = new Vector2(24f, 24f);
        arrow.localRotation = Quaternion.Euler(0f, 0f, -90f);
        return (rect, caption);
    }

    /// <summary>A soft light under the mouse.</summary>
    internal static void Hover(RectTransform rect, float strength = 0.07f)
    {
        var light = Layer(rect, "Hover", Look.IsGame ? Look.FadeRight : Look.Rounded(8), Color.white);
        light.SetAsFirstSibling();
        var button = rect.GetComponent<Button>();
        button.targetGraphic = light.GetComponent<Image>();
        var colors = button.colors;
        colors.normalColor = colors.selectedColor = new Color(1f, 1f, 1f, 0f);
        colors.highlightedColor = new Color(1f, 1f, 1f, strength);
        colors.pressedColor = new Color(1f, 1f, 1f, 2f * strength);
        // Start transparent. Otherwise the first transition fades out a solid white rectangle.
        button.targetGraphic.canvasRenderer.SetColor(colors.normalColor);
        button.colors = colors;
    }

    internal static void SetHeight(RectTransform content, float height) => content.sizeDelta = new Vector2(content.sizeDelta.x, height);

    internal static void Fill(RectTransform rect, float margin) => Fill(rect, margin, margin);

    internal static void Fill(RectTransform rect, float side, float top)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(side, top);
        rect.offsetMax = new Vector2(-side, -top);
    }

    internal static void Place(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
    }

    /// <summary>Runs a mod's code from a click without letting its errors reach the game.</summary>
    internal static void Safely(string what, Action run)
    {
        try { run(); }
        catch (Exception e) { Plugin.Logger.LogError($"Something went wrong with {what}: {e}"); }
    }
}
