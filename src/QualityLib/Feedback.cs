using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>The window behind "Send feedback" in the options menu. It only opens pages in the player's browser; the game sends nothing.</summary>
internal static class Feedback
{
    // The only addresses that are ever opened. Nothing is added to them.
    internal const string Thread = "https://discord.com/channels/1188570945716244530/1585380533620310246",
        Discord = "https://discord.gg/esportsmanager",
        Nexus = "https://www.nexusmods.com/esportsmanager2026/mods/157?tab=posts";

    /// <summary>Replaced by the tests, so that they never open a browser.</summary>
    internal static Action<string> Browse = link => UnityEngine.Application.OpenURL(link);

    private const string Quality = "eskimodev.quality";
    private const float Width = 800f, Pad = 32f, ButtonWidth = 220f, ButtonHeight = 40f, CloseWidth = 160f, CloseHeight = 44f;
    private const float TextWidth = Width - 2f * Pad - ButtonWidth - 16f;

    /// <summary>Only Quality's own pages get the button: feedback about other mods doesn't belong to Quality.</summary>
    internal static bool IsFor(MenuPage page) => !page.IsWindow && (page.ModId == Plugin.Id
        // Quality's id or one that starts with it. The library's starts the same way, and so do its test tools.
        || page.ModId.StartsWith(Quality, StringComparison.Ordinal) && !page.ModId.StartsWith(Plugin.Id, StringComparison.Ordinal));

    /// <summary>Makes the window over whatever is in <paramref name="into"/>. The caller removes it.</summary>
    internal static RectTransform Window(RectTransform into, Action close)
    {
        var (window, isGame) = NativeWindow.Take(into);
        window.name = "FeedbackWindow";
        if (isGame)
        {
            // The game's own window doesn't darken another one behind it.
            var shade = Ui.Box(window, "Shade", Look.Shade);
            Ui.Fill(shade, 0f);
            shade.SetAsFirstSibling();
        }
        var box = Native.Inside(window, "Box");
        var title = T("Send feedback");
        Native.Inside(box, "Title").GetComponent<TMP_Text>().text = Look.IsGame ? title.ToUpper(Translations.Culture) : title;
        var cross = Native.Inside(box, "Close").GetComponent<Button>();
        cross.name = "X";
        cross.onClick.AddListener((UnityAction)(() => Ui.Safely("the feedback window", close)));
        var content = Ui.Empty(box, "Content");

        // Each part starts where it does in English, or lower if what is above it needs more lines.
        var intro = MenuWindow.Wrapped(content, T("What works well, and what doesn't?"), 18f, Pad, 67f, Width - 2f * Pad, Look.Text);
        var y = Mathf.Max(118f, 67f + intro + 27f);
        var bottom = Row(y, "Thread", T("Quality's thread on Discord"), T("In the mods section of the official Esports Manager 2026 Discord."), T("Open thread"), Thread);
        y = Mathf.Max(y + 64f, bottom + 12f);
        bottom = Row(y, "Discord", T("Not on that Discord yet?"), T("Join first, then open the thread."), T("Join the Discord"), Discord);
        y = Mathf.Max(y + 92f, bottom + 40f);
        bottom = Row(y, "Nexus", T("Nexus Mods"), T("No Discord? Leave a comment on Quality's page."), T("Open Nexus"), Nexus);
        y = Mathf.Max(y + 86f, bottom + 24f);

        const float noteWidth = Width - 2f * Pad - CloseWidth - 24f;
        var note = Ui.Text(content, T("Opens in your browser. Nothing is sent from the game."), 18f, Look.Amber);
        note.textWrappingMode = TextWrappingModes.Normal;
        var footer = Mathf.Max(CloseHeight, note.GetPreferredValues(note.text, noteWidth, 0f).y);
        Ui.Place(note.rectTransform, Pad, y, noteWidth, footer);
        var (done, doneText) = Ui.Button(content, "Close", T("Close"), Ui.Kind.Main, close);
        Ui.Shrink(doneText);
        Ui.Place(done, Width - Pad - CloseWidth, y + (footer - CloseHeight) / 2f, CloseWidth, CloseHeight);

        var height = y + footer + 20f;
        box.sizeDelta = new Vector2(Width, height);
        Ui.Place(content, 0f, 0f, Width, height);
        return window;

        float Row(float top, string name, string heading, string line, string caption, string link)
        {
            var below = top + 9f + MenuWindow.Wrapped(content, heading, 20f, Pad, top + 7f, TextWidth, Look.Text);
            var end = below + MenuWindow.Wrapped(content, line, 16f, Pad, below, TextWidth);
            var (button, words) = Ui.Button(content, name, caption, Ui.Kind.Side, () => Browse(link));
            Ui.Shrink(words);
            Ui.Place(button, Width - Pad - ButtonWidth, top, ButtonWidth, ButtonHeight);
            return end;
        }
    }
}
