using System;
using UnityEngine;

namespace QualityLib;

/// <summary>Adds temporary lines to the game's Key events section on Home.</summary>
public static class KeyEvents
{
    /// <summary>Shows a line today and for the rest of its given lifetime. Call on the main thread while a career is open.</summary>
    public static void Add(string text, Tone tone = Tone.Normal, int days = 1)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException("Pass the text to show.", nameof(text));
        if (days < 1) throw new ArgumentOutOfRangeException(nameof(days), "Show the line for at least one in-game day.");

        Ui.Safely("adding a line to Home's Key events", () =>
        {
            if (!GameEvents.IsCareerOpen || SceneController.Instance?.CurrentState != GameState.Managing) return;
            var engine = KeyEventsEngine.Instance;
            if (engine == null) return;
            var messageTone = tone switch
            {
                Tone.Good => MessageTone.Positive,
                Tone.Bad => MessageTone.Critical,
                _ => MessageTone.Neutral,
            };
            // Home reads the text and icon key from the entry. It does not use the stored tone to colour the row.
            var line = messageTone == MessageTone.Neutral ? text : $"<color=#{ColorUtility.ToHtmlStringRGB(Panel.Color(tone))}>{text}</color>";
            engine.AddEvent($"qualitylib.{Guid.NewGuid():N}", line, messageTone, days);

            if (GamePages.Current == "home" && MainWindows._instance._currentWindow?.TryCast<HomeWindow_rd2>() is { } home)
                home.SetupOrg();
        });
    }
}
