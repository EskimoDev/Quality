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

    /// <summary>
    /// What somebody says, in the game's bubble with their face beside it. Give the room it may take here, <see cref="Place{T}"/> only moves it.
    /// The bubble is as wide and high as the text needs, at least 120 by 54, stays beside the face and is in the middle of the height, and so is
    /// the face. A text too long for the room gets smaller letters, down to 14, and only after that ends in dots.
    /// </summary>
    /// <param name="person">Null shows only the bubble.</param>
    /// <param name="ours">With the face on the right, as for what you say yourself.</param>
    /// <param name="width">The most for the bubble and the face together.</param>
    /// <param name="height">The most for the bubble. The part itself always has this height.</param>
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
            var said = Native.Inside(rect, "Words").GetComponent<TMP_Text>();
            said.text = text;
            var (theirs, own) = (Native.Inside(rect, "Their photo"), Native.Inside(rect, "Our photo"));
            var (theirPlace, ourPlace) = (Named(rect, "Theirs") ?? theirs, Named(rect, "Ours") ?? own);
            theirPlace.gameObject.SetActive(!ours && person != null);
            ourPlace.gameObject.SetActive(ours && person != null);
            Native.Size(rect, width, height);
            LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
            Arrange(rect, person == null ? null : ours ? ourPlace : theirPlace, said, ours, width, height);
            if (person != null)
            {
                var photo = (ours ? own : theirs).GetComponent<ImageLoader>();
                photo.Init(person.Id, person.TryCast<DataStaff>() != null ? ImageLoaderType.STAFF : ImageLoaderType.PLAYER, false);
                photo.DetectFaceAndMove();
            }
            return new(rect, true);
        }

        rect = Ui.Empty(into, "TalkRow");
        Native.Size(rect, width, height);
        var face = person == null ? null : RoundFace(rect, person, FaceSide).Rect;
        if (face != null) face.name = "Face";
        var bubble = Ui.Layer(rect, "Bubble", Look.Rounded(16), Look.C(0x20252F));
        var words = Ui.Text(bubble, text, 20f, Look.C(0xCCCCCC));
        words.name = "Words";
        Measure(face, bubble, words, ours, width, height);
        return new(rect, false);
    }

    private const float FaceSide = 54f;
    private static bool _noBubble;

    /// <summary>
    /// Takes the face, the bubble and the words of the game's row out of its layout and places them, as the row has its date under the words.
    /// There the bubble and both faces hang on the words, and stand out over the size of the row. Without a bubble the row stays as the game lays it out.
    /// </summary>
    private static void Arrange(RectTransform row, RectTransform? place, TMP_Text words, bool ours, float width, float height)
    {
        RectTransform? bubble = null;
        for (var i = 0; bubble == null && i < words.transform.childCount; i++)
            if (words.transform.GetChild(i) is var part && part.GetComponent<Image>() != null && part.GetComponent<Mask>() == null && part.GetComponent<ImageLoader>() == null)
                bubble = part.GetComponent<RectTransform>();
        if (bubble == null)
        {
            if (!_noBubble) Plugin.Logger.LogWarning("The game's talk row has no picture behind its words, so its bubbles keep the game's layout.");
            _noBubble = true;
            return;
        }
        // What is inside the face's place stays as it is.
        foreach (var layout in row.GetComponentsInChildren<LayoutGroup>(true))
            if (place == null || !layout.transform.IsChildOf(place)) layout.enabled = false;
        foreach (var fitter in row.GetComponentsInChildren<ContentSizeFitter>(true))
            if (place == null || !fitter.transform.IsChildOf(place)) fitter.enabled = false;
        bubble.SetParent(row, false);
        bubble.name = "Bubble";
        if (place != null)
        {
            // Around its own middle, as the game moves the photo inside from there.
            place.SetParent(row, false);
            place.name = "Face";
            var side = place.rect.width is >= 20f and <= 100f ? place.rect.width : FaceSide;
            place.sizeDelta = new Vector2(side, side);
        }
        words.transform.SetParent(bubble, false);
        Measure(place, bubble, words, ours, width, height, 14f);
    }

    /// <summary>Sizes the bubble to its words and puts it beside the face, both in the middle of the height.</summary>
    /// <param name="glow">What the bubble's picture has around the bubble itself. It isn't part of any measure here.</param>
    private static void Measure(RectTransform? face, RectTransform bubble, TMP_Text words, bool ours, float width, float height, float glow = 0f)
    {
        const float gap = 8f, side = 14f, top = 12f, narrowest = 120f, lowest = 54f, smallest = 14f;
        var (across, down) = face == null ? (FaceSide, FaceSide) : (face.sizeDelta.x, face.sizeDelta.y);
        var most = width - across - gap;
        var size = words.enableAutoSizing ? words.fontSizeMax : words.fontSize;
        words.enableAutoSizing = false;
        (words.textWrappingMode, words.overflowMode, words.margin) = (TextWrappingModes.Normal, TextOverflowModes.Ellipsis, Vector4.zero);
        words.alignment = TextAlignmentOptions.Center; // In the middle both ways.
        float wide, high;
        while (true)
        {
            words.fontSize = size;
            wide = Mathf.Clamp(Mathf.Ceil(words.GetPreferredValues(words.text, 10000f, 0f).x) + 1f + 2f * side, Mathf.Min(narrowest, most), most);
            high = Mathf.Ceil(words.GetPreferredValues(words.text, wide - 2f * side, 0f).y) + 2f * top;
            if (high <= height || size <= smallest) break;
            size = Mathf.Max(smallest, size - 1f);
        }
        high = Mathf.Clamp(high, Mathf.Min(lowest, height), height);
        Ui.Place(bubble, (ours ? width - across - gap - wide : across + gap) - glow, (height - high) / 2f - glow, wide + 2f * glow, high + 2f * glow);
        if (face != null)
        {
            face.anchorMin = face.anchorMax = new Vector2(0f, 1f);
            face.anchoredPosition = new Vector2((ours ? width - across : 0f) + across * face.pivot.x, -height / 2f + down * (face.pivot.y - .5f));
        }
        // The words are in the middle, so a low bubble can give them a smaller margin.
        Ui.Fill(words.rectTransform, side + glow, Mathf.Min(top, high / 6f) + glow);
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
