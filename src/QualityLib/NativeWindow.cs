using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>A window opened with <see cref="NativeUi.Window"/>. The cross and Escape close it.</summary>
public sealed class NativeWindow : NativePart
{
    private const float Side = 30f, Top = 56f;

    private static readonly List<NativeWindow> Open = new();

    internal NativeWindow(string title, float width, float height, bool gameOnly = false) : this(Take(gameOnly: gameOnly))
    {
        var box = Native.Inside(Rect, "Box");
        box.sizeDelta = new Vector2(width, height);
        Native.Inside(box, "Title").GetComponent<TMP_Text>().text = title;
        Native.Inside(box, "Close").GetComponent<Button>().onClick.AddListener((UnityAction)Close);
        Content = Ui.Empty(box, "Content");
        Ui.Place(Content, Side, Top, width - 2f * Side, height - Top - Side);
        Open.Add(this);
    }

    private NativeWindow((RectTransform Rect, bool IsNative) made) : base(made.Rect, made.IsNative) { }

    /// <summary>Where your parts go. Its size is in <c>sizeDelta</c>.</summary>
    public RectTransform Content { get; } = null!;

    /// <summary>Runs when the window closes, also when the player leaves the career while it is open.</summary>
    public event Action? Closed;

    public bool IsOpen => Open.Contains(this);

    public void Close()
    {
        if (!Open.Remove(this)) return;
        if (Exists) Remove();
        if (Closed != null) Ui.Safely("closing a window", Closed);
    }

    internal static bool IsAnyOpen => Open.Any(w => w.Exists);

    internal static void Tick() => Tick(Input.GetKeyDown);

    internal static void Tick(Func<KeyCode, bool> pressed)
    {
        if (Open.Count == 0) return;
        foreach (var gone in Open.Where(w => !w.Exists).ToList()) gone.Close();
        // Escape first closes what is in front: a list, or one of the game's questions.
        var list = StyledDropdown.IsListOpen;
        if (Open.Count > 0 && !_list && !list && !ModMenu.IsOpen && !Hotkeys.IsTyping() && !IsAsking && pressed(KeyCode.Escape)) Open[^1].Close();
        _list = list;
    }

    private static bool _list;

    private static bool IsAsking => Native.Question?.gameObject.activeInHierarchy == true || Native.Message?.gameObject.activeInHierarchy == true;

    /// <summary>An empty window over the whole screen, with a Box that has a Title and a Close button.</summary>
    internal static (RectTransform, bool) Take(Transform? into = null, bool gameOnly = false)
    {
        into ??= Native.Message?.transform.parent ?? Overlay.Root;
        static void Prepare(RectTransform model)
        {
            var popup = model.GetComponent<Popup>();
            Native.Drop(popup._textBody, popup._scrollView.transform, popup._actionsContainer.transform);
            popup._title.name = "Title";
            var cross = model.GetComponentsInChildren<Button>(true).Single();
            (cross.name, cross.onClick) = ("Close", new Button.ButtonClickedEvent());
            Ui.Fill(cross.GetComponentInChildren<TMP_Text>(true).rectTransform, 0f);
            popup._title.transform.parent.parent.parent.name = "Box";
            var group = model.GetComponent<CanvasGroup>();
            (group.alpha, group.interactable, group.blocksRaycasts) = (1f, true, true);
        }
        var rect = gameOnly
            ? Native.Copy(Native.Message ?? throw new InvalidOperationException("No game popup"), into, "Window", Prepare, nameof(PopupBgController))
            : Native.Take("Window", into, () => Native.Message, Prepare, nameof(PopupBgController));
        if (rect != null)
        {
            rect.SetAsLastSibling();
            return (rect, true);
        }

        rect = Ui.Box(into, "Window", Look.Shade);
        Ui.Fill(rect, 0f);
        var box = Ui.Framed(rect, "Box", Ui.Kind.Window);
        var title = Ui.Text(box, "", 20f, Look.Text, TextAlignmentOptions.Center);
        title.name = "Title";
        var top = title.rectTransform;
        (top.anchorMin, top.anchorMax, top.sizeDelta, top.anchoredPosition) = (new Vector2(0f, 1f), Vector2.one, new Vector2(0f, 48f), new Vector2(0f, -24f));
        var (close, _) = Ui.Button(box, "Close", "X", Ui.Kind.Plain, () => { });
        (close.anchorMin, close.anchorMax, close.sizeDelta, close.anchoredPosition) = (Vector2.one, Vector2.one, new Vector2(48f, 48f), new Vector2(-26f, -24f));
        return (rect, false);
    }
}
