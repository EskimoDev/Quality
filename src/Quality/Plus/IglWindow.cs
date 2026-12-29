using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;
using static Quality.PersonCharacter;

namespace Quality;

/// <summary>The windows around an IGL change: the question, the talk before it and the list the morning after. The rules are in PersonIgl.</summary>
internal static class IglWindow
{
    private static NativeWindow? _open;
    private static Action? _again;

    internal static NativeWindow? Current => _open is { IsOpen: true, Exists: true } ? _open : null;

    /// <summary>Draws the open window again, after somebody was hidden.</summary>
    internal static void Refresh()
    {
        if (Current != null) _again!();
    }

    /// <summary>One at a time. The one before closes behind the new one.</summary>
    private static NativeWindow Open(string title, float width, float height, Action again)
    {
        var before = _open;
        (_open, _again) = (NativeUi.Window(title, width, height), again);
        before?.Close();
        return _open;
    }

    // The question

    /// <param name="ratings">What the change does to the ratings.</param>
    /// <param name="until">The last day of someone who would only cover.</param>
    internal static void Question(DataPlayer next, IglQuestion question, string ratings, DateTime? until, Action give)
    {
        var buttons = new List<(string, ButtonColor, float, bool, Action?)> { (T("Cancel"), ButtonColor.Red, 188f, true, null) };
        if (question.How == How.Without || question.How == How.Broken && question.Agreement?.New.Id != next.Id)
            buttons.Add((T("Speak to them first"), ButtonColor.Yellow, 260f, question.CanTalk, () => Talk(next)));
        var (caption, wide) = question.How switch { How.Without => (T("Change now"), 188f), How.Broken => (T("Break the agreement"), 260f), _ => (T("Yes"), 188f) };
        buttons.Add((caption, ButtonColor.Green, wide, question.CanPay, give));
        Ask(T($"Make {next.Nick} IGL?"), ratings + "\n" + string.Join("\n", Lines(next, question, until)), () => Appoint(next), buttons.ToArray());
    }

    /// <summary>Looks like the game's own question, with captions of our own. Every button closes it first.</summary>
    /// <param name="again">Asks it again, after somebody was hidden.</param>
    internal static void Ask(string caption, string text, Action again, params (string Caption, ButtonColor Color, float Width, bool Enabled, Action? Click)[] buttons)
    {
        const float inside = 800f, usual = 196f, gap = 40f;
        var room = Mathf.Max(usual, text.Count(c => c == '\n') * 24f + 24f);
        var window = Open("", inside + 60f, 440f + room - usual, again);
        var box = window.Content;
        var title = Words(box, caption, 20f, 0f, 8f, inside, 36f);
        var body = Words(box, text, 18f, 20f, 48f, inside - 40f, room);
        // The words of the game's own question.
        if (PopupCreator._instance is { } popups && popups != null && popups._popupYesNo is { } like && like != null)
        {
            (title.font, title.fontSharedMaterial) = (like._title.font, like._title.fontSharedMaterial);
            (body.font, body.fontSharedMaterial, body.color) = (like._description.font, like._description.fontSharedMaterial, like._description.color);
        }

        var x = (inside - buttons.Sum(b => b.Width) - (buttons.Length - 1) * gap) / 2f;
        foreach (var button in buttons)
        {
            PlainButton(box, button.Caption, () =>
            {
                window.Close();
                button.Click?.Invoke();
            }, button.Color).Place(x, 114f + room, button.Width).Enabled = button.Enabled;
            x += button.Width + gap;
        }
    }

    private static IEnumerable<string> Lines(DataPlayer next, IglQuestion question, DateTime? until)
    {
        var old = question.Costs.FirstOrDefault(c => c.Part == Part.Old);
        var rest = question.Costs.Where(c => c.Part != Part.Old).ToList();
        var name = old != null && PersonCharacter.Visible(old.Player.Id) ? old.Player.Nick : null; // No costs by name of somebody hidden.
        var deal = question.Agreement;
        switch (question.How)
        {
            case How.Return:
                yield return T($"{next.Nick} gets the role back. Nobody loses morale.");
                yield break;

            case How.Agreed:
                yield return !deal!.Asked || deal.Covered || deal.OldVoice < 0 ? T($"Agreed with {deal.Old.Nick}. Nobody loses morale.")
                    : PersonCharacter.Visible(deal.Old.Id) ? T($"Agreed with {deal.Old.Nick}, as the team asked for it. {deal.Old.Nick} goes down one step.") : T("The team asked for it.");
                if (deal.Fee > 0) yield return T($"${deal.Fee:N0} is paid when the day ends.");
                if (!question.CanPay) yield return T($"You need ${deal.Fee:N0}.");
                break;

            case How.Broken:
                yield return new DateTime(GlobalValues.CurrentDate.Ticks).Date < deal!.From ? T($"{deal.Old.Nick} has your word until {deal.From:d MMMM yyyy}. If you break it:")
                    : T($"You agreed on {deal.New.Nick} until {deal.Until:d MMMM yyyy}. If you break it:");
                if (name != null) yield return Broken(name, old!.Steps, question.Refusal);
                yield return old?.Steps > 1 && rest.Any(c => c.Part == Part.Watcher && (!c.Known || c.Steps > 1))
                    ? T("The rest of the five: up to two steps each.") : T("The rest of the five: up to one step each.");
                break;

            default:
                // Whoever stands by the IGL would give away what the IGL thinks.
                bool IsSure(IglCost c) => c.Known && (c.Part != Part.Watcher || c.Voice <= 0 || old is not { Known: false });
                var costly = rest.Any(c => !IsSure(c) || c.Steps > 0);
                if (costly || old is { Known: false } || old is { Steps: > 0 })
                    yield return T("Nobody has agreed to this yet. If you change now, morale falls after today:");
                var line = name == null ? "" : old is { Known: false } ? T($"{name}: up to two steps.")
                    : old!.Steps switch { 0 => T($"{name} doesn't mind."), 1 => T($"{name}: one step."), _ => T($"{name}: two steps.") };
                if (costly) line += " " + T("The rest of the five: up to one step each.");
                if (line != "") yield return line.Trim();
                var calm = rest.Where(c => c.Steps == 0 && IsSure(c) && PersonCharacter.Visible(c.Player.Id)).Select(c => c.Player.Nick);
                var names = string.Join(", ", calm);
                if (names != "") yield return T($"Doesn't mind: {names}.");
                break;
        }
        if (until is { } end) yield return T($"{next.Nick} would lead until {end:d MMMM yyyy}.");
    }

    private static string Broken(string name, int steps, AfterBreak refusal) => (steps, refusal) switch
    {
        (3, AfterBreak.NeverAgain) => T($"{name} goes down three steps, won't sign with you again and asks to leave."),
        (3, AfterBreak.TwelveMonths) => T($"{name} goes down three steps and won't sign with you for 12 months."),
        (3, _) => T($"{name} goes down three steps."),
        (2, AfterBreak.Off) => T($"{name} goes down two steps."),
        (2, _) => T($"{name} goes down two steps and won't sign with you for 12 months."),
        _ => T($"{name} goes down one step.")
    };

    // The talk

    internal static void Talk(DataPlayer next)
    {
        if (TalkIgl(next) is not { } terms)
        {
            // Something has changed behind the question.
            Current?.Close();
            Appoint(next);
            return;
        }
        var (old, from) = (terms.Old, terms.From);
        var window = Open(T("Talk | IGL"), 1280f, 640f, () => Talk(next));
        var box = window.Content;
        NativeUi.Panel(box).Place(0f, 0f, 780f, 504f);
        Person(old, T("IGL"), 28f);
        Person(next, next.MainRole == PlayerMainRole.AWPer ? T("AWPer") : T("Rifler"), 396f);
        Fill(box, CardParts.Line, 24f, 128f, 732f, 2f);

        NativeUi.Say(box, DataStaffs.GetMyStaffByRole(StaffRole.CEO), T($"I'd like {next.Nick} to be IGL from now on."), ours: true).Place(242f, 166f);
        var (sees, hears) = (PersonCharacter.Visible(next.Id), PersonCharacter.Visible(old.Id));
        if (sees)
            NativeUi.Say(box, next, terms.NewVoice switch { > 0 => T("I'd like that."), 0 => T("I'd do it."), _ => T("I'd do it for 90 days.") }).Place(42f, 266f);
        if (hears)
            NativeUi.Say(box, old, terms.Covered || terms.OldVoice < 0 ? T("That's fine. From tomorrow.")
                : terms.OldVoice > 0 ? terms.Asked ? T("I'd like to keep the role. But the team asked, so give me a week.")
                    : T("I'd like to keep the role. If it changes, then in two weeks and for one month's wage.")
                : T("All right. Give me a week to hand it over."), height: 126f).Place(42f, 343f);
        if (!sees || !hears)
            Words(box, terms.Fee > 0 ? T($"Terms: from {from:d MMMM yyyy}, ${terms.Fee:N0}.") : T($"Terms: from {from:d MMMM yyyy}."), 20f, 42f, hears ? 266f : 366f, 696f, 80f);

        // The team only suggests somebody.
        if (terms.Asked && IglChoices() is { Count: > 1 } others)
        {
            Words(box, T("Who takes over"), 18f, 812f, 128f, 408f, 34f, TextAlignmentOptions.MidlineLeft);
            NativeUi.Dropdown(box, others.Select(p => p.Nick).ToList(), others.FindIndex(p => p.Id == next.Id), at => Talk(others[at])).Place(812f, 168f, 408f, 44f);
        }
        NativeUi.Answer(box, T("Leave it as it is"), T("Nothing changes."), window.Close, ButtonColor.Red).Place(812f, 244f);
        NativeUi.Answer(box, T("Agree"), terms.Fee > 0 ? T($"From {from:d MMMM yyyy}. ${terms.Fee:N0} on the day of the change.") : T($"From {from:d MMMM yyyy}. Nothing to pay."), () =>
        {
            window.Close();
            if (AgreeIgl(next, terms)) GameParts.Refresh();
            else Talk(next); // With what they say now.
        }).Place(812f, 384f);
        Words(box, T($"You make the change on the Squad page, by {terms.Until:d MMMM yyyy}. Before {from:d MMMM yyyy} you'd be breaking your word."), 16f, 0f, 512f, 1220f, 42f, tone: Tone.Soft);

        void Person(DataPlayer player, string role, float x)
        {
            NativeUi.RoundFace(box, player, 92f).Place(x, 18f);
            Words(box, player.Nick, 28f, x + 112f, 20f, 240f, 42f, TextAlignmentOptions.MidlineLeft);
            Words(box, role, 17f, x + 112f, 65f, 78f, 30f, TextAlignmentOptions.MidlineLeft);
            var mood = player.MentalStatus.CurrentStatus;
            NativeUi.Badge(box, StopSkip.NameOf(mood), mood < MentalStatusType.Nervous ? ButtonColor.Red : mood < MentalStatusType.Calm ? ButtonColor.Yellow : ButtonColor.Green).Place(x + 192f, 67f);
        }
    }

    // The list

    internal static void List(IglNews news)
    {
        const float tall = 78f, wide = 1040f;
        var rows = news.Rows.Where(r => PersonCharacter.Visible(r.Player.Id)).OrderBy(r => r.Part switch { Part.Old => 0, Part.Watcher => 1, _ => 2 }).ThenByDescending(r => r.Lost).ToList();
        if (rows.Count == 0)
        {
            Current?.Close();
            return;
        }
        var height = rows.Count * tall + 8f;
        var window = Open(news.How == How.Lapsed ? T("The IGL agreement: who minded") : T("The IGL change: who minded"), wide + 60f, height + 162f, () => List(news));
        // Two things can end on one evening.
        window.Closed += () =>
        {
            if (_open == window) ShowIglNews();
        };
        var box = window.Content;
        NativeUi.Panel(box).Place(0f, 0f, wide, height);
        for (var i = 0; i < rows.Count; i++)
        {
            var (row, y) = (rows[i], 4f + i * tall);
            if (i % 2 == 0) Fill(box, Hex(0x0C1018, .45f), 4f, y, wide - 8f, tall);
            NativeUi.RoundFace(box, row.Player, 60f).Place(18f, y + 9f);
            Words(box, $"<b>{row.Player.Nick}</b>", 18f, 96f, y, 132f, tall, TextAlignmentOptions.MidlineLeft);
            Words(box, Reason(news, row), 18f, 244f, y, 494f, tall, TextAlignmentOptions.MidlineLeft);
            Words(box, news.How == How.Lapsed && row.Part == Part.Watcher ? T("A notice follows") : Result(row), 18f, 750f, y, 270f, tall, TextAlignmentOptions.MidlineRight, row.Lost > 0 ? Tone.Bad : Tone.Soft);
        }
        PlainButton(box, T("Close"), window.Close, ButtonColor.Green).Place((wide - 180f) / 2f, height + 24f, 180f);
    }

    private static string Reason(IglNews news, IglRow row)
    {
        if (news.How == How.Lapsed) return row.Part == Part.Watcher ? T("Asked for it, and it didn't happen.") : T("Was told they would lead.");
        if (news.How == How.Agreed) return T("The team asked for it."); // Only then an agreed change costs something.
        if (row.Part == Part.Old)
            return news.How == How.Broken ? T("You broke your word.") : news.Covered || row.Voice < 0 ? T("Fine with it.")
                : row.Voice > 0 ? T("Would have kept the role.") : T("Would have liked a week.");
        if (row.Part == Part.New)
            return row.Voice > 0 ? T("Likes the role.") : news.AgreedFrom is { } day ? T($"Had agreed on {day:d MMMM yyyy}.") : T("Would have liked to be asked.");
        if (row.Voice == 0) return T("Would have liked to hear it first. Two won series settle it.");
        if (row.Voice < 0) return T("Doesn't mind. The IGL is your decision.");
        // With the role back the same day there is nothing left to stand by, but the IGL did mind.
        var old = DataPlayers.Get(news.Old)?.Nick;
        return row.Steps > 0 || news.How == How.HandedBack || !PersonCharacter.Visible(news.Old) ? T($"Stands by {old}.") : T($"{old} is fine with it, so it's fine.");
    }

    private static string Result(IglRow row) => row switch
    {
        { Steps: 0 } => T("No change"),
        { Tried: 0 } => T("Already low: nothing lost"),
        { Lost: <= 0 } => T("Stayed calm: nothing lost"),
        { Lost: 1 } => T("Down one step"),
        { Lost: 2 } => T("Down two steps"),
        _ => T("Down three steps")
    };

    // Parts

    /// <summary>Words that get a little smaller before they are cut off.</summary>
    internal static TMP_Text Words(Transform box, string text, float size, float x, float y, float width, float height, TextAlignmentOptions align = TextAlignmentOptions.Center,
        Tone tone = Tone.Normal)
    {
        var words = Tmp(NativeUi.Text(box, text, size, tone).Place(x, y, width, height));
        words.alignment = align;
        (words.fontSizeMax, words.fontSizeMin, words.enableAutoSizing) = (size, size * .7f, true);
        return words;
    }

    /// <summary>A button with its words as they are, not in capitals.</summary>
    internal static NativeButton PlainButton(Transform box, string caption, Action click, ButtonColor color)
    {
        var button = NativeUi.Button(box, caption, click, color);
        var words = button.Rect.GetComponentInChildren<TMP_Text>(true);
        words.fontStyle &= ~FontStyles.UpperCase;
        (words.fontSizeMax, words.fontSizeMin, words.enableAutoSizing) = (words.fontSize, 12f, true);
        return button;
    }
}
