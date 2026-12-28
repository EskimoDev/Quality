using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace QualityLib;

// The parts of the game's Talk page. Nothing here reaches a real chat.
public static partial class NativeUi
{
    /// <summary>The face of a player or member of staff in a circle. A right-click opens the game's menu on this person.</summary>
    public static NativePart RoundFace(Transform into, DataUser person, float side)
    {
        Ready();
        var frame = Ui.Layer(into, "Photo", Look.Rounded((int)side / 2), Look.C(0x10151C));
        Native.Size(frame, side, side);
        frame.gameObject.AddComponent<Mask>();
        Face(frame, person, side);
        return new(frame, true);
    }

    /// <summary>What somebody says, in the game's bubble with their face beside it. Give the size here, <see cref="Place{T}"/> only moves it.</summary>
    /// <param name="person">Null shows only the bubble.</param>
    /// <param name="ours">With the face on the right, as for what you say yourself.</param>
    /// <param name="width">Of the bubble and the face together.</param>
    public static NativePart Say(Transform into, DataUser? person, string text, bool ours = false, float width = 496f, float height = 80f)
    {
        Ready();
        var rect = Native.Take("TalkRow", into, () => Chat()?._chatRowPrefab, model =>
        {
            var line = model.GetComponent<TalkChatRow>();
            line._date.gameObject.SetActive(false);
            (line._body.name, line._body.textWrappingMode) = ("Words", TextWrappingModes.Normal);
            // The photo comes last, as it can be the same object as its place.
            (line._imageLoaderGO.name, line._ourImageLoaderGO.name) = ("Theirs", "Ours");
            (line._imageLoader.name, line._ourImageLoader.name) = ("Their photo", "Our photo");
            Wake(model);
        }, nameof(ImageLoader));
        if (rect != null)
        {
            Native.Inside(rect, "Words").GetComponent<TMP_Text>().text = text;
            var (theirs, own) = (Native.Inside(rect, "Their photo"), Native.Inside(rect, "Our photo"));
            (Named(rect, "Theirs") ?? theirs).gameObject.SetActive(!ours && person != null);
            (Named(rect, "Ours") ?? own).gameObject.SetActive(ours && person != null);
            Native.Size(rect, width, height);
            LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
            if (person != null)
            {
                var photo = (ours ? own : theirs).GetComponent<ImageLoader>();
                photo.Init(person.Id, person.TryCast<DataStaff>() != null ? ImageLoaderType.STAFF : ImageLoaderType.PLAYER, false);
                photo.DetectFaceAndMove();
            }
            return new(rect, true);
        }

        const float side = 54f, gap = 6f, pad = 22f;
        rect = Ui.Empty(into, "TalkRow");
        Native.Size(rect, width, height);
        if (person != null) RoundFace(rect, person, side).Place(ours ? width - side : 0f, height - side - 2f);
        var bubble = Ui.Layer(rect, "Bubble", Look.Rounded(16), Look.C(0x20252F));
        Ui.Place(bubble, ours ? 0f : side + gap, 0f, width - side - gap, height);
        var words = Ui.Text(bubble, text, 20f, Look.C(0xCCCCCC));
        words.name = "Words";
        words.textWrappingMode = TextWrappingModes.Normal;
        (words.fontSizeMax, words.fontSizeMin, words.enableAutoSizing) = (20f, 14f, true);
        Ui.Fill(words.rectTransform, pad, 4f);
        return new(rect, false);
    }

    /// <summary>The game's large button for an answer in a talk, with a second line for what it leads to. 408 by 120, and <see cref="Place{T}"/> only moves it.</summary>
    /// <param name="color">Red, Yellow, Green or Blue. Any other shows as green.</param>
    public static NativePart Answer(Transform into, string text, string detail, Action onClick, ButtonColor color = ButtonColor.Green)
    {
        Ready();
        const float width = 408f, height = 120f, edge = 8f;
        var holder = Ui.Empty(into, text);
        Native.Size(holder, width, height);
        var answers = Chat()?._answerButtons;
        var rect = answers == null ? null : Native.Take("TalkAnswer", holder, () => answers._answers.Snapshot().FirstOrDefault(a => a != null), model =>
        {
            var answer = model.GetComponent<TalkAnswer>();
            if (answer._bg.transform != model) answer._bg.name = "Face";
            (answer._text.name, answer._consequence.name) = ("Words", "Detail");
            answer._consequence.gameObject.SetActive(true);
            answer._consequence.textWrappingMode = TextWrappingModes.Normal;
            (answer._consequence.fontSizeMax, answer._consequence.fontSizeMin, answer._consequence.enableAutoSizing) = (14f, 12f, true);
            if (model.GetComponentInChildren<Button>(true) == null) throw new InvalidOperationException("it has no button");
            Wake(model);
        });
        if (rect != null)
        {
            Ui.Place(rect, 0f, 0f, width, height);
            (Named(rect, "Face") ?? rect).GetComponent<Image>().sprite = color switch
            {
                ButtonColor.Red => answers!._redSpritePrefab, ButtonColor.Yellow => answers!._yellowSpritePrefab,
                ButtonColor.Blue => answers!._blueSpritePrefab, _ => answers!._greenSpritePrefab,
            };
            Native.Inside(rect, "Words").GetComponent<TMP_Text>().text = text;
            Native.Inside(rect, "Detail").GetComponent<TMP_Text>().text = detail;
            rect.GetComponentInChildren<Button>(true).onClick.AddListener((UnityAction)(() => Ui.Safely(text, onClick)));
            return new(holder, true);
        }

        var button = Button(holder, "", onClick, color).Place(edge, edge, width - 2f * edge, height - 2f * edge);
        foreach (var (words, size, top) in new[] { ($"<b>{text}</b>", 18f, 14f), (detail, 14f, 48f) })
        {
            var line = Ui.Text(button.Rect, words, size, Look.Text, TextAlignmentOptions.Center);
            (line.textWrappingMode, line.raycastTarget) = (TextWrappingModes.Normal, false);
            (line.fontSizeMax, line.fontSizeMin, line.enableAutoSizing) = (size, 12f, true);
            Ui.Place(line.rectTransform, 16f, top, width - 2f * edge - 32f, 40f);
        }
        return new(holder, false);
    }

    private static TalkContent? Chat() =>
        MainWindows._instance is { } windows && windows != null && windows._talk != null ? windows._talk.TryCast<TalkWindow>()?._content : null;

    /// <summary>The game fades these in, and its buttons would answer the open chat.</summary>
    private static void Wake(RectTransform model)
    {
        if (model.GetComponent<CanvasGroup>() is { } group && group != null) group.alpha = 1f;
        foreach (var button in model.GetComponentsInChildren<Button>(true)) button.onClick = new Button.ButtonClickedEvent();
    }

    private static RectTransform? Named(RectTransform rect, string name) => rect.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(r => r.name == name);
}
