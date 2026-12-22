using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>Builds plain interface pieces in the game's colours. Positions are from the parent's top-left corner.</summary>
internal static class Ui
{
    /// <summary>What a box is for. Its looks come from the player's style.</summary>
    internal enum Kind { Window, Field, Main, Tab, Plain }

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
            Kind.Field => (Look.Field, Look.FieldLine, 8),
            _ => (Color.clear, Color.clear, 8),
        };
        var outer = Empty(parent, name);
        Shape(outer, Look.Box(radius), line);
        if (kind is Kind.Tab or Kind.Plain) return outer;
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

    internal static (RectTransform Rect, TextMeshProUGUI Caption) Button(Transform parent, string name, string caption, Kind kind, Action onClick,
        TextAlignmentOptions align = TextAlignmentOptions.Center)
    {
        var green = kind == Kind.Main && Look.IsGame;
        var rect = green ? Box(parent, name, Color.clear) : Framed(parent, name, kind);
        var button = rect.gameObject.AddComponent<Button>();
        button.onClick.AddListener((UnityAction)(() => Safely(name, onClick)));
        var text = Text(rect, green ? caption.ToUpperInvariant() : caption, 20f, Look.Text, align);
        if (kind == Kind.Main) text.fontStyle = FontStyles.Bold;
        if (green)
        {
            button.enabled = false; // Start in the normal state once the face and its colours are ready.
            GreenButton(button, text);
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
    internal static RectTransform Scroll(Transform parent, float x, float y, float width, float height)
    {
        const float barWidth = 6f;
        var view = Box(parent, "Scroll", Color.clear); // Clear but still catches the wheel and drags.
        Place(view, x, y, width, height);
        view.gameObject.AddComponent<RectMask2D>();

        var content = Empty(view, "Content");
        Place(content, 0f, 0f, width - barWidth - 8f, height);

        var track = Box(parent, "Scrollbar", Color.clear);
        Place(track, x + width - barWidth, y, barWidth, height);
        var handle = Empty(track, "Handle");
        Shape(handle, Look.Rounded(3), Look.Soft with { a = 0.55f });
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
