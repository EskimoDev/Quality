using System;
using UnityEngine;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>Holds one card in the email that is open: a frame as wide as the email, that scrolls with it.</summary>
internal sealed class EmailCardHost
{
    private const float Line = 2f;

    private readonly string _name;
    private RectTransform? _host, _parent;
    private ScrollRect? _body;
    private float _room, _seen, _height;
    private bool _scrollsInside;
    private int _checkIn;

    internal EmailCardHost(string name) => _name = name;

    internal bool IsShown => _host != null && _parent != null;

    /// <summary>
    /// Draws the card. False if nothing was drawn. Call Canvas.ForceUpdateCanvases first, as an email that has just opened doesn't have its
    /// width yet, and <see cref="Remove"/> if this throws.
    /// </summary>
    /// <param name="at">Its place among the parts of the email.</param>
    /// <param name="margin">How much narrower than its parent it is.</param>
    /// <param name="slot">How high it is if the email doesn't scroll. The card then scrolls inside.</param>
    /// <param name="draw">Returns the colour of the frame.</param>
    internal bool Show(RectTransform parent, int at, float margin, float slot, Func<Panel, Color> draw)
    {
        // A long card can bring up a scroll bar that takes some of the width. Without it, the card would keep changing between the two.
        var space = _seen > 0f ? _seen : parent.rect.width;
        var width = space - margin;
        if (slot <= 0f || width < 300f || parent.GetComponent<LayoutGroup>() == null)
            throw new InvalidOperationException($"no room for it: {width} x {slot}");

        var scroll = parent.GetComponentInParent<ScrollRect>(true);
        _body = !_scrollsInside && scroll != null && scroll.enabled && scroll.vertical && scroll.content != null && parent.IsChildOf(scroll.content) ? scroll : null;
        var host = _host = Ui.Empty(parent, _name);
        var size = host.gameObject.AddComponent<LayoutElement>();
        size.ignoreLayout = true;
        var line = Ui.Layer(host, "Frame", null!, Color.clear).GetComponent<Image>();
        var inside = Ui.Layer(host, "Card", null!, new Color32(32, 40, 51, 255), Line);
        var room = width - 2f * Line;
        var inner = _body == null ? NativeUi.Scroll(inside, room, slot - 2f * Line, slot) : null;
        if (inner != null) room -= 20f;
        var box = Ui.Empty(inner?.Content ?? inside, "Details");
        Ui.Place(box, 0f, 0f, room, slot);
        var panel = new Panel(box, room);
        line.color = draw(panel);
        if (panel.ContentHeight <= 0f) return false;
        Ui.SetHeight(box, panel.ContentHeight);
        if (inner != null) inner.ContentHeight = panel.ContentHeight;
        _height = inner == null ? panel.ContentHeight + 2f * Line : slot;
        (size.preferredWidth, size.minHeight, size.preferredHeight) = (width, _height, _height);
        Ui.Place(host, 0f, 0f, width, _height);
        host.SetSiblingIndex(at);
        size.ignoreLayout = false;
        (_parent, _room, _checkIn) = (parent, space, 30);
        MarkLayout(host);
        return true;
    }

    /// <summary>Gives the card another place among the parts of the email.</summary>
    internal void MoveTo(int at)
    {
        if (_host != null) _host.SetSiblingIndex(at);
    }

    /// <summary>For every frame. True if the card has to be drawn again.</summary>
    internal bool HasChanged()
    {
        if (_host == null || _parent == null) return false;
        if (Mathf.Abs(_parent.rect.width - _room) > 1f)
        {
            _seen = _parent.rect.width;
            return true;
        }
        if (_checkIn == 0 || --_checkIn > 0 || _body == null) return false;
        if (_host.rect.height + 1f >= _height && _body.content.rect.height + 1f >= _height) return false;
        return _scrollsInside = true; // The email doesn't grow with the card.
    }

    internal void Remove()
    {
        if (_host != null)
        {
            Ui.Remove(_host);
            if (_host.parent != null) MarkLayout(_host);
        }
        (_host, _parent, _body) = (null, null, null);
    }

    /// <summary>Removes the card because another email comes next.</summary>
    internal void Forget()
    {
        Remove();
        _seen = 0f;
    }

    private static void MarkLayout(RectTransform host)
    {
        var mail = host.GetComponentInParent<EmailView>(true);
        LayoutRebuilder.MarkLayoutForRebuild(host.parent.GetComponent<RectTransform>());
        if (mail != null && mail._contentBlock != null) LayoutRebuilder.MarkLayoutForRebuild(mail._contentBlock.GetComponent<RectTransform>());
    }
}
