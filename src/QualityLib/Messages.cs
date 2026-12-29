using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>
/// Short messages in the bottom right corner, in the main menu and in a career. They close when the player moves on: to another day, page or
/// window, or into a match. A click closes one early.
/// </summary>
public static class Messages
{
    private sealed record Message(string Text, float Seconds, string? Button, Action? OnClick, bool Stay, long Asked, Func<bool>? Applies = null);

    /// <summary>What the player is looking at. Null while a day is passing or something is loading.</summary>
    private readonly record struct Place(GameState State, string Page, bool Covered, long Day);

    private sealed class Toast
    {
        internal RectTransform Box = null!;
        internal float Shown, Until;
        internal bool Stay;
        internal Func<bool>? Applies;
        internal Place? Place;
        internal long Day;
    }

    private const float Widest = 460f, Pad = 12f, Edge = 20f, Gap = 6f, LineHeight = 24f;
    private const float Settle = 0.75f; // The game may still open a page of its own right after a skip.
    private const int Most = 4;

    private static readonly ConcurrentQueue<Message> Waiting = new();
    private static readonly List<Toast> Shown = new();

    /// <summary>Shows a message for a while. More than four at once wait their turn. Can be called from any thread.</summary>
    /// <param name="button">Text for a button that runs <paramref name="onClick"/> and closes the message.</param>
    public static void Show(string text, float seconds = 6f, string? button = null, Action? onClick = null) => Show(text, seconds, button, onClick, false);

    /// <inheritdoc cref="Show(string, float, string?, Action?)"/>
    /// <param name="stay">Keeps the message on screen for its full time, also when the player moves on.</param>
    public static void Show(string text, float seconds, string? button, Action? onClick, bool stay)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        Waiting.Enqueue(new(text, seconds, onClick == null ? null : button, onClick, stay, Environment.TickCount64));
    }

    /// <inheritdoc cref="Show(string, float, string?, Action?)"/>
    /// <param name="applies">Keeps the message when the player moves on, but only while this is true. Asked every frame, on the game's main thread.</param>
    public static void Show(string text, float seconds, string? button, Action? onClick, Func<bool> applies)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        Waiting.Enqueue(new(text, seconds, onClick == null ? null : button, onClick, true, Environment.TickCount64, applies));
    }

    /// <summary>One that can't tell stays for its time, as it may be a warning.</summary>
    private static bool StillApplies(Func<bool>? applies)
    {
        try { return applies == null || applies(); }
        catch (Exception) { return true; }
    }

    internal static int Count => Shown.Count;

    internal static void Tick()
    {
        if (Shown.Count == 0 && Waiting.IsEmpty) return;
        var changed = false;
        var movedOn = false;
        var here = Here();
        for (var i = Shown.Count - 1; i >= 0; i--)
        {
            var toast = Shown[i];
            var left = toast.Box != null && !toast.Stay && Left(toast, here);
            movedOn |= left;
            if (toast.Box != null && !left && Time.unscaledTime < toast.Until && StillApplies(toast.Applies)) continue;
            Ui.Remove(toast.Box);
            Shown.RemoveAt(i);
            changed = true;
        }
        if (movedOn) DropOld();
        while (Shown.Count < Most && !Waiting.IsEmpty && Overlay.HasFont() && Waiting.TryDequeue(out var next))
        {
            if (!StillApplies(next.Applies)) continue;
            Shown.Add(new() { Box = Draw(next), Shown = Time.unscaledTime, Until = Time.unscaledTime + next.Seconds, Stay = next.Stay, Applies = next.Applies, Day = DayAdvance.Day });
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

    /// <summary>A message shown while a day passes belongs to wherever the player ends up. If a skip goes on to another day, it goes.</summary>
    private static bool Left(Toast toast, Place? here)
    {
        if (toast.Place is not { } place)
        {
            toast.Place = here;
            return here == null && CalendarController.Instance is { IsDayInProgress: true } && DayAdvance.Today > toast.Day;
        }
        if (here == place) return false;
        if (here == null || here.Value.Day != place.Day || Time.unscaledTime - toast.Shown > Settle) return true;
        toast.Place = here;
        return false;
    }

    private static Place? Here()
    {
        if (SceneController.Instance is not { } scenes || CalendarController.Instance is { IsDayInProgress: true }) return null;
        return GamePages.IsOpen ? new(scenes.CurrentState, MainWindows._instance._currentWindowName ?? "", GamePages.IsCovered(), GlobalValues.CurrentDate.Ticks / TimeSpan.TicksPerDay) : new(scenes.CurrentState, "", false, 0);
    }

    /// <summary>Messages that never got their turn are about something the player has left. Ones from just now are not.</summary>
    private static void DropOld()
    {
        for (var left = Waiting.Count; left > 0 && Waiting.TryDequeue(out var message); left--)
            if (message.Stay || Environment.TickCount64 - message.Asked < Settle * 1000) Waiting.Enqueue(message);
    }

    private static RectTransform Draw(Message message)
    {
        var box = Ui.Box(Overlay.Root, "Message", Look.Window with { a = 0.94f });
        if (Look.Box(6) is { } round) (box.GetComponent<Image>().sprite, box.GetComponent<Image>().type) = (round, Image.Type.Sliced);
        box.anchorMin = box.anchorMax = box.pivot = new Vector2(1f, 0f);
        box.gameObject.AddComponent<Button>().onClick.AddListener((UnityEngine.Events.UnityAction)Close);
        Ui.Place(Ui.Layer(box, "Bar", Look.Box(1), Look.Accent), 0f, 0f, 2f, 1f);

        var text = Ui.Text(box, message.Text, 16f, Look.Text, TextAlignmentOptions.TopLeft);
        RectTransform? button = null;
        var link = 0f;
        if (message.Button != null)
        {
            // Words in green instead of a big button. The whole height of the message can be clicked.
            TextMeshProUGUI caption;
            (button, caption) = Ui.Button(box, "Action", message.Button, Ui.Kind.Plain, () => { Close(); message.OnClick!(); });
            (caption.fontSize, caption.color, caption.fontStyle) = (16f, Look.Accent, FontStyles.Bold);
            Ui.Fill(caption.rectTransform, 0f);
            link = caption.GetPreferredValues(message.Button).x + Pad * 2;
        }

        var room = Widest - Pad * 2 - link;
        var line = text.GetPreferredValues(message.Text, 10000f, 0f);
        var width = Mathf.Min(line.x + 1f, room);
        text.textWrappingMode = TextWrappingModes.Normal;
        var height = Mathf.Max(text.GetPreferredValues(message.Text, width, 0f).y, LineHeight - 4f);
        Ui.Place(text.rectTransform, Pad, Pad - 2f, width, height);
        box.sizeDelta = new Vector2(width + Pad * 2 + link, height + (Pad - 2f) * 2);
        if (button != null) Ui.Place(button, box.sizeDelta.x - link, 0f, link, box.sizeDelta.y);
        Ui.Place(box.Find("Bar").GetComponent<RectTransform>(), 0f, 0f, 2f, box.sizeDelta.y);
        return box;

        void Close()
        {
            var toast = Shown.Find(t => t.Box == box);
            if (toast != null) toast.Until = 0f;
        }
    }
}
