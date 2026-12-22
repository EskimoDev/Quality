using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>Builds plain interface pieces in the game's colours. Positions are from the parent's top-left corner.</summary>
internal static class Ui
{
    internal static readonly Color Shade = new(0f, 0f, 0f, 0.75f);
    internal static readonly Color Panel = new(0.07f, 0.08f, 0.11f, 1f);
    internal static readonly Color Field = new(0.13f, 0.14f, 0.19f, 1f);
    internal static readonly Color Line = new(0.35f, 0.38f, 0.47f, 1f);
    internal static readonly Color Green = new(0.04f, 0.33f, 0.16f, 1f);
    internal static readonly Color GreenLine = new(0.07f, 0.75f, 0.36f, 1f);
    internal static readonly Color Grey = new(0.62f, 0.66f, 0.74f, 1f);
    internal static readonly Color Amber = new(1f, 0.73f, 0.12f, 1f);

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

    /// <summary>A box with a thin border: the outer image is the line, the inner one the fill.</summary>
    internal static RectTransform Framed(Transform parent, string name, Color fill, Color line)
    {
        var outer = Box(parent, name, line);
        var inner = Box(outer, "Fill", fill);
        inner.GetComponent<Image>().raycastTarget = false;
        Fill(inner, 2f);
        return outer;
    }

    internal static void Paint(RectTransform framed, Color fill, Color line)
    {
        framed.GetComponent<Image>().color = line;
        framed.Find("Fill").GetComponent<Image>().color = fill;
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

    internal static (RectTransform Rect, TextMeshProUGUI Caption) Button(Transform parent, string name, string caption, Color fill, Color line, Action onClick,
        TextAlignmentOptions align = TextAlignmentOptions.Center)
    {
        var rect = Framed(parent, name, fill, line);
        rect.gameObject.AddComponent<Button>().onClick.AddListener((UnityAction)(() => Safely(name, onClick)));
        var text = Text(rect, caption, 20f, Color.white, align);
        text.overflowMode = TextOverflowModes.Ellipsis;
        Fill(text.rectTransform, 14f, 0f);
        return (rect, text);
    }

    /// <summary>A vertical scroll area. Add children to the returned content, then set its height with SetHeight.</summary>
    internal static RectTransform Scroll(Transform parent, float x, float y, float width, float height)
    {
        const float barWidth = 10f;
        var view = Box(parent, "Scroll", Color.clear); // Clear but still catches the wheel and drags.
        Place(view, x, y, width, height);
        view.gameObject.AddComponent<RectMask2D>();

        var content = Empty(view, "Content");
        Place(content, 0f, 0f, width - barWidth - 8f, height);

        var track = Box(parent, "Scrollbar", Field);
        Place(track, x + width - barWidth, y, barWidth, height);
        var handle = Box(track, "Handle", Line);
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
