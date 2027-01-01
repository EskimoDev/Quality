using UnityEngine;

namespace QualityLib;

/// <summary>
/// Notices that the page on screen has got another size. The game scales its pages to the screen, so another resolution changes nothing here,
/// but another shape of screen does.
/// </summary>
internal sealed class PageSize
{
    internal static readonly Vector2 FullPage = new(1617f, 980f);

    internal static Vector3 Scale(Vector2 room, Vector2 size)
    {
        var scale = Mathf.Min(1f, room.x / size.x, room.y / size.y);
        return new Vector3(scale, scale, 1f);
    }

    // Compare the pages at rest, as either can be sliding in or parked far to the side.
    internal static Rect? Room(RectTransform window)
    {
        if (MainWindows._instance._home is not { } home || home.GetComponent<RectTransform>() is not { } model || window.parent == null || model.parent != window.parent
            || window.parent.TryCast<RectTransform>() is not { } parent) return null;
        var (page, own) = (AtRest(model, parent.rect), AtRest(window, parent.rect));
        return new Rect(page.xMin - own.xMin, own.yMax - page.yMax, page.width, page.height);

        static Rect AtRest(RectTransform rect, Rect room)
        {
            var size = Vector2.Scale(rect.anchorMax - rect.anchorMin, room.size) + rect.sizeDelta;
            var pivot = room.min + Vector2.Scale(room.size, rect.anchorMin + Vector2.Scale(rect.anchorMax - rect.anchorMin, rect.pivot)) + new Vector2(0f, rect.anchoredPosition.y);
            return new Rect(pivot - Vector2.Scale(rect.pivot, size), size);
        }
    }

    private (int Width, int Height) _drawn, _last;

    /// <summary>True from the first frame with another size until the page is due.</summary>
    internal bool IsChanging { get; private set; }

    /// <summary>Call it in every frame while the page is open.</summary>
    /// <param name="opened">The page is drawn now anyway.</param>
    /// <returns>True once after a change, when the size has stayed the same for a frame. The game has then moved its own parts too.</returns>
    internal bool HasChanged(RectTransform page, bool opened = false)
    {
        var now = Of(page);
        if (opened) _drawn = now;
        IsChanging = now != _drawn;
        var isDue = IsChanging && now == _last;
        _last = now;
        if (isDue) _drawn = now;
        return isDue;
    }

    /// <summary>In whole units, as scaling leaves tiny differences.</summary>
    internal static (int Width, int Height) Of(RectTransform page)
    {
        var size = page.rect.size;
        return (Mathf.RoundToInt(size.x), Mathf.RoundToInt(size.y));
    }
}
