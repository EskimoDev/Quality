using UnityEngine;

namespace QualityLib;

/// <summary>
/// Notices that the page on screen has got another size. The game scales its pages to the screen, so another resolution changes nothing here,
/// but another shape of screen does.
/// </summary>
internal sealed class PageSize
{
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
