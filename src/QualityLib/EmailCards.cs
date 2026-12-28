using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using HarmonyLib;
using UnityEngine;

namespace QualityLib;

/// <summary>What your drawing gets for a card in an email.</summary>
public sealed class EmailCard
{
    internal EmailCard(DataEmail email, string data) => (Email, Data) = (email, data);

    public DataEmail Email { get; }

    /// <summary>What you gave <see cref="EmailCards.Send"/> or <see cref="EmailCards.Attach"/>.</summary>
    public string Data { get; }

    /// <summary>
    /// Set it while you draw to show the card in place of the letter. Anything of the game's in the email, such as a list, then comes below the
    /// card. If your drawing fails or draws nothing, the letter is shown.
    /// </summary>
    public bool HidesLetter { get; set; }

    /// <summary>The colour of the line around the card. You can change it while you draw.</summary>
    public Color Frame { get; set; } = new Color32(79, 96, 114, 255);
}

/// <summary>
/// Emails with a card of your own below the letter. The game only saves the letter, so write one that says enough without the card: that is
/// what the player sees without your mod, or if your drawing fails.
/// </summary>
public static class EmailCards
{
    internal sealed record Kept(string ModId, string Name, string Data);

    private static readonly Dictionary<(string ModId, string Name), Action<Panel, EmailCard>> Drawings = new();
    private static readonly Dictionary<(string ModId, string Name), Func<DataEmail, bool>> Fitting = new();
    private static readonly HashSet<(string, string)> Failed = new();
    private static readonly EmailCardHost Host = new("QualityEmailCard");
    private static (EmailView View, DataEmail Email, Kept Card)? _open;
    private static readonly Dictionary<(string ModId, string Name), Func<EmailCard, bool>> Questions = new();
    private static bool _waiting, _hidden, _warned;
    private static int _unanswered;

    /// <summary>Says how a kind of card is drawn. Call it when your mod loads.</summary>
    /// <param name="name">Is saved with each email, so don't change it later.</param>
    /// <param name="draw">Runs each time such an email opens, and when its width changes. Draw nothing to show only the letter.</param>
    public static void Register(string modId, string name, Action<Panel, EmailCard> draw)
    {
        Plugin.Need(Mark("cards in emails"), typeof(EmailCardPatch));
        if (Drawings.Count == 0) DayAdvance.After(Plugin.Id, SortOut);
        Drawings[(modId, name)] = draw;
        Failed.Remove((modId, name));
    }

    /// <summary>
    /// Shows a card in every email that fits, such as one of the game's, between its letter and what the game has below it. Nothing is saved, and
    /// an email with a card of its own keeps that one.
    /// </summary>
    /// <param name="fits">Asked each time an email opens. It must only decide.</param>
    /// <param name="draw">As for <see cref="Register"/>. The data of the card is empty.</param>
    public static void RegisterFor(string modId, string name, Func<DataEmail, bool> fits, Action<Panel, EmailCard> draw)
    {
        Register(modId, name, draw);
        Fitting[(modId, name)] = fits;
    }

    /// <summary>
    /// Says which emails with this card still need an answer. They are shown like the game's own that do: under "To answer" on the new Mail
    /// page, in the number beside Mail, with the ribbon on the game's page and, until they are read, as a bubble left of the date. They never
    /// hold up the day. To stop a skip, use
    /// <see cref="DayAdvance.Before"/>. Call <see cref="Refresh"/> after an answer.
    /// </summary>
    /// <param name="name">The one you registered.</param>
    /// <param name="isOpen">Asked often, on the main thread. It must only decide.</param>
    public static void RegisterQuestion(string modId, string name, Func<EmailCard, bool> isOpen)
    {
        Plugin.Need(Mark("emails to answer"), typeof(QuestionRowPatch), typeof(EmailBubblePatch));
        if (Questions.Count == 0) DayAdvance.After(Plugin.Id, CountQuestions);
        Questions[(modId, name)] = isOpen;
    }

    internal static bool NeedsAnswer(DataEmail email) => Questions.Count > 0 && GameEvents.IsCareerOpen
        && LibraryData.Now.EmailCards.TryGetValue(KeyOf(email), out var card) && IsOpen(email, card);

    /// <summary>The emails of mods that need an answer, oldest first.</summary>
    internal static List<DataEmail> Unanswered()
    {
        if (Questions.Count == 0 || !GameEvents.IsCareerOpen || !LibraryData.Now.EmailCards.Values.Any(c => Questions.ContainsKey((c.ModId, c.Name)))) return new();
        return DataEmails.Emails.Snapshot().Where(e => e != null && NeedsAnswer(e)).ToList();
    }

    private static bool IsOpen(DataEmail email, Kept card)
    {
        if (!Questions.TryGetValue((card.ModId, card.Name), out var isOpen)) return false;
        try { return isOpen(new(email, card.Data)); }
        catch (Exception e)
        {
            if (!_warned) Plugin.Logger.LogError($"{card.ModId}: could not tell whether an email with the card \"{card.Name}\" needs an answer: {e}");
            _warned = true;
            return false;
        }
    }

    /// <summary>The time to answer can run out without any email changing.</summary>
    private static void CountQuestions()
    {
        var open = Unanswered().Count;
        if (open != _unanswered) DataEmails.OnChanged?.Invoke();
        _unanswered = open;
    }

    /// <summary>Like <see cref="Emails.Send"/>, with a card.</summary>
    /// <param name="name">The one you registered.</param>
    /// <param name="data">What the card needs, for example as JSON. It is kept with the career until the email is gone, so keep it small.</param>
    public static DataEmail Send(string modId, string name, string data, string subject, string body, EmailAuthor? from = null)
    {
        var email = Emails.Write(subject, body, from);
        var there = DataEmails.Emails.Snapshot().Where(e => e != null).Select(KeyOf).ToHashSet();
        while (there.Contains(KeyOf(email))) email.Date = new(email.Date.Ticks + 1);
        Attach(email, modId, name, data);
        DataEmails.Add(email);
        return email;
    }

    /// <summary>Puts a card in an email that is already in the inbox, such as one of the game's. The email itself stays as it is. Call it on the main thread.</summary>
    /// <param name="name">The one you registered.</param>
    /// <param name="data">As for <see cref="Send"/>.</param>
    public static void Attach(DataEmail email, string modId, string name, string data)
    {
        // Not a look at the inbox: the game may be working out a day on another thread and changing it.
        var cards = LibraryData.Now.EmailCards;
        while (cards.ContainsKey(KeyOf(email))) email.Date = new(email.Date.Ticks + 1);
        cards[KeyOf(email)] = new(modId, name, data);
        MailPage.Forget(email);
    }

    /// <summary>The game deletes emails in several ways, so the cards of those go once a day, when the game is done with it.</summary>
    private static void SortOut()
    {
        var cards = LibraryData.Now.EmailCards;
        if (cards.Count == 0) return;
        var there = DataEmails.Emails.Snapshot().Where(e => e != null).Select(KeyOf).ToHashSet();
        foreach (var gone in cards.Keys.Where(key => !there.Contains(key)).ToList()) cards.Remove(gone);
    }

    /// <summary>Draws the card of the open email again, after an option changed or the player answered.</summary>
    public static void Refresh() => Ui.Safely("the card in an email", () =>
    {
        // Everything of the game that counts or lists emails listens to this.
        if (Questions.Count > 0 && GameEvents.IsCareerOpen) DataEmails.OnChanged?.Invoke();
        Draw();
    });

    private static int _queued;

    /// <summary>
    /// The same, once, as soon as the game has finished what it is doing and no day is passing. For a change you notice while the game is still in the
    /// middle of it. Can be called from any thread.
    /// </summary>
    public static void QueueRefresh() => Interlocked.Exchange(ref _queued, 1);

    /// <summary>Emails have no id.The game saves both of these and never changes them.</summary>
    internal static string KeyOf(DataEmail email) => $"{email.Date.Ticks} {email.Subject}";

    internal static void Shown(EmailView view, DataEmail? email) => Ui.Safely("the card in an email", () =>
    {
        Forget();
        if (email == null || !GameEvents.IsCareerOpen) return;
        if (!LibraryData.Now.EmailCards.TryGetValue(KeyOf(email), out var card))
        {
            var kind = Fitting.FirstOrDefault(f => f.Value(email)).Key;
            if (kind.Name == null) return;
            card = new(kind.ModId, kind.Name, "");
        }
        _open = (view, email, card);
        Draw();
    });

    internal static void Forget()
    {
        Host.Forget();
        (_open, _waiting, _hidden) = (null, false, false); // The game turns the letter's parts on and off again for the next email.
    }

    private static void ShowLetter(EmailView view, DataEmail email, bool show)
    {
        if (_hidden != show) return;
        _hidden = !show;
        foreach (var (part, text) in new[] { (view._greeting, email.Greetings), (view._bodyBeforeContent, email.BodyBeforeContent), (view._bodyAfterContent, email.BodyAfterContent), (view._closing, email.Closing) })
            if (part != null) part.gameObject.SetActive(show && !string.IsNullOrEmpty(text)); // As the game does it.
    }

    /// <summary>Runs every frame.</summary>
    internal static void Tick()
    {
        // The day thread can add emails, so nobody may count them before it is done.
        if (Volatile.Read(ref _queued) != 0 && CalendarController.Instance is not { IsDayInProgress: true } && Interlocked.Exchange(ref _queued, 0) != 0) Refresh();
        if (_open != null && (_waiting || Host.HasChanged())) Draw();
    }

    /// <summary>Whether a card is on the screen in place of this email's letter.</summary>
    internal static bool ReplacesLetterOf(DataEmail email) => _hidden && Host.IsShown && _open?.Email.Pointer == email.Pointer;

    private static void Draw()
    {
        DrawCard();
        // A report's card below this one depends on it. While the email is still hidden, both are drawn later.
        if (_open is var (_, email, _) && !_waiting) ReportEmails.CardChanged(email);
    }

    private static void DrawCard()
    {
        if (_open is not var (view, email, card)) return;
        if (view == null) { Forget(); return; }
        _waiting = !view.gameObject.activeInHierarchy; // It has no width yet.
        if (_waiting) return;
        Host.Remove();
        ShowLetter(view, email, true);
        var kind = (card.ModId, card.Name);
        if (!Drawings.TryGetValue(kind, out var draw)) return;
        var hides = false;
        try
        {
            Canvas.ForceUpdateCanvases();
            Ui.Font ??= view._subject.font;
            var block = view._contentBlock.transform; // Turned off in an email without anything of the game's below the letter.
            var parent = block.parent.GetComponent<RectTransform>();
            var margin = parent.GetComponent<UnityEngine.UI.LayoutGroup>()?.padding.horizontal ?? 0;
            var shown = Host.Show(parent, block.GetSiblingIndex() + (Fitting.ContainsKey(kind) ? 0 : 1), margin, 560f, panel =>
            {
                var drawn = new EmailCard(email, card.Data);
                draw(panel, drawn);
                hides = drawn.HidesLetter;
                return drawn.Frame;
            });
            if (!shown) Host.Remove();
            else if (hides)
            {
                Host.MoveTo(block.GetSiblingIndex());
                ShowLetter(view, email, false);
            }
        }
        catch (Exception e)
        {
            Host.Remove();
            ShowLetter(view, email, true);
            if (Failed.Add(kind)) Plugin.Logger.LogError($"{card.ModId}: could not draw the card \"{card.Name}\" in an email, so only the letter is shown: {e}");
        }
    }
}

/// <summary>The same view shows every email, and nothing when none is chosen.</summary>
[HarmonyPatch(typeof(EmailView), nameof(EmailView.Init))]
internal static class EmailCardPatch
{
    private static void Postfix(EmailView __instance, DataEmail? email) => EmailCards.Shown(__instance, email);
}

/// <summary>The game gives every email that waits for an answer the same ribbon in its list.</summary>
[HarmonyPatch(typeof(EmailRow), nameof(EmailRow.Init))]
internal static class QuestionRowPatch
{
    internal const int ToAnswer = 1;

    private static void Postfix(EmailRow __instance, DataEmail? email)
    {
        try
        {
            if (email == null || !EmailCards.NeedsAnswer(email)) return;
            var icons = __instance._icons;
            for (var i = 0; i < icons.Length; i++) if (icons[i] != null) icons[i].SetActive(i == ToAnswer);
        }
        catch (Exception e) { MailFacts.Warn(e); }
    }
}
