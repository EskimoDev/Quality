using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>Short messages in the bottom right corner, in the main menu and in a career. A click closes one early.</summary>
public static class Messages
{
    private sealed record Message(string Text, float Seconds, string? Button, Action? OnClick);

    private const float Width = 440f, Pad = 16f, Edge = 24f, Gap = 10f, ButtonHeight = 38f;
    private const int Most = 4;

    private static readonly ConcurrentQueue<Message> Waiting = new();
    private static readonly List<(RectTransform Box, float Until)> Shown = new();

    /// <summary>Shows a message for a while. More than four at once wait their turn. Can be called from any thread.</summary>
    /// <param name="button">Text for a button that runs <paramref name="onClick"/> and closes the message.</param>
    public static void Show(string text, float seconds = 6f, string? button = null, Action? onClick = null)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        Waiting.Enqueue(new(text, seconds, onClick == null ? null : button, onClick));
    }

    internal static int Count => Shown.Count;

    internal static void Tick()
    {
        if (Shown.Count == 0 && Waiting.IsEmpty) return;
        var before = Shown.Count;
        for (var i = Shown.Count - 1; i >= 0; i--)
        {
            if (Shown[i].Box != null && Time.unscaledTime < Shown[i].Until) continue;
            if (Shown[i].Box != null) UnityEngine.Object.Destroy(Shown[i].Box.gameObject);
            Shown.RemoveAt(i);
        }
        var changed = Shown.Count != before;
        while (Shown.Count < Most && Waiting.TryDequeue(out var next))
        {
            Shown.Add((Draw(next), Time.unscaledTime + next.Seconds));
            changed = true;
        }
        if (!changed) return;

        // The newest is at the bottom.
        var y = Edge;
        for (var i = Shown.Count - 1; i >= 0; i--)
        {
            Shown[i].Box.anchoredPosition = new Vector2(-Edge, y);
            y += Shown[i].Box.sizeDelta.y + Gap;
        }
    }

    private static RectTransform Draw(Message message)
    {
        var box = Ui.Framed(Overlay.Root, "Message", Ui.Kind.Window);
        box.anchorMin = box.anchorMax = box.pivot = new Vector2(1f, 0f);
        box.gameObject.AddComponent<Button>().onClick.AddListener((UnityEngine.Events.UnityAction)Close);

        var text = Ui.Text(box, message.Text, 18f, Look.Text, TextAlignmentOptions.TopLeft);
        var bar = Ui.Layer(box, "Bar", Look.Box(2), Look.Accent);
        text.textWrappingMode = TextWrappingModes.Normal;
        var height = text.GetPreferredValues(message.Text, Width - Pad * 2, 0f).y;
        Ui.Place(text.rectTransform, Pad, Pad, Width - Pad * 2, height);
        var full = height + Pad * 2;
        if (message.Button != null)
        {
            var (button, caption) = Ui.Button(box, "Action", message.Button, Ui.Kind.Main, () => { Close(); message.OnClick!(); });
            Ui.Place(button, Pad, height + Pad * 1.75f, Mathf.Clamp(caption.GetPreferredValues(message.Button).x + 40f, 140f, Width - Pad * 2), ButtonHeight);
            full += ButtonHeight + Pad * 0.75f;
        }
        box.sizeDelta = new Vector2(Width, full);
        Ui.Place(bar, Look.IsGame ? 0f : 6f, Look.IsGame ? 0f : 10f, 4f, Look.IsGame ? full : full - 20f);
        return box;

        void Close()
        {
            var i = Shown.FindIndex(m => m.Box == box);
            if (i >= 0) Shown[i] = (box, 0f);
        }
    }
}
