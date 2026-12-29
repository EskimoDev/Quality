using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

/// <summary>
/// What the morning brings after an IGL change or on the first day of an agreement: the list, the letters and the lines on a player's page. The game
/// saves only a plain sentence. What somebody thinks is on the letter's card, so Hide works at once.
/// </summary>
internal static partial class PersonCharacter
{
    private const string IglCard = "person-igl", BreakKey = "break-";

    private static void AttachIglMail()
    {
        EmailCards.Register(Plugin.Id, IglCard, DrawIglLetter);
        // A skip stops for them together with the other letters of players, see AttachMail.
        EmailCards.RegisterQuestion(Plugin.Id, IglCard, card =>
            IglQuestions().Any(q => q.Data == card.Data && q.Subject == card.Email.Subject && q.Ticks == card.Email.Date.Ticks));
        DayAdvance.Before(Plugin.Id, day => ChangeSections(sections =>
        {
            var reminder = sections.Talk?.Agreement is { Stop: true } deal ? deal : null;
            if (reminder != null) reminder.Stop = false;
            var lists = sections.Change?.List.Where(c => c.Stop).ToList() ?? new();
            foreach (var change in lists) change.Stop = false;
            if (!Skips.IsSkipping || reminder == null && lists.Count == 0) return;
            day.Stop();
            if (lists.Count > 0) WaitForPage();
            if (reminder != null) Messages.Show(T("Skip stopped") + "\n" + reminder.Subject, 20f, T("Open email"), () => OpenMail(FindMail(reminder.Subject, reminder.SentTicks)));
        }));
    }

    private static IEnumerable<Swap> LettersDue(List<Swap> news) => news.Where(c => c is { Letter: Reply.Open, Subject: "" });

    private static IEnumerable<Broke> BreaksDue(Sections sections) => (sections.Break?.List ?? new())
        .Where(b => b.Subject == "" && b.Day == Today - 1 && Refusal(b) != "" && IsOwn(b.Person));

    private static Accord? ReminderDue(Sections sections) =>
        sections.Talk?.Agreement is { Subject: "" } deal && deal.From == Today ? deal : null;

    /// <summary>Runs once the day is settled, and again after loading. Everything has a mark, so it comes once.</summary>
    private static void Announce(Sections sections)
    {
        if (Cheats.Loyal) return;
        var news = JustSettled(sections.Change);
        foreach (var change in LettersDue(news)) SendLetter(change);
        var lists = news.Where(c => !c.Shown && IsSeen(c)).ToList();
        foreach (var change in lists) change.Stop = true;
        if (lists.Count > 0) WaitForPage();

        foreach (var broke in BreaksDue(sections).ToList()) SendBreak(broke, DataPlayers.Get(broke.Person));

        if (ReminderDue(sections) is { } deal && DataPlayers.Get(deal.Old) is { } old && DataPlayers.Get(deal.New) is { } next)
        {
            deal.Subject = Visible(old.Id) ? T($"{old.Nick}: ready to hand over") : T("IGL change");
            deal.SentTicks = Emails.Send(deal.Subject, T($"{next.Nick} can take over from today. The agreement holds until {Date(deal.Until):d MMMM yyyy}."),
                EmailAuthorFactory.Create(old)).Date.Ticks;
            deal.Stop = true;
        }
    }

    // The list

    private static bool IsSeen(Swap change) => change.Losses.Any(l => Visible(l.Id) && DataPlayers.Get(l.Id) != null)
        || SpeakerOf(change) is { } speaker && Visible(speaker.Id);

    /// <summary>The page the player is on now, or Home, whichever is free first. The day may not be over yet.</summary>
    private static void WaitForPage()
    {
        foreach (var page in new[] { GamePages.Current ?? "home", "home" }.Distinct()) GamePages.WhenFree(page, ShowIglNews);
    }

    /// <summary>One list after the other, each once and only on its morning.</summary>
    internal static void ShowIglNews()
    {
        IglNews? news = null;
        ChangeSections(sections =>
        {
            if (JustSettled(sections.Change).Find(c => !c.Shown && IsSeen(c)) is not { } change) return;
            (change.Shown, change.Stop) = (true, false);
            news = NewsOf(change);
        });
        if (news != null) IglWindow.List(news);
    }

    // The letters

    private static long Post(DataPlayer from, string data, string subject, string body) =>
        EmailCards.Send(Plugin.Id, IglCard, data, subject, body, EmailAuthorFactory.Create(from)).Date.Ticks;

    private static void SendLetter(Swap change)
    {
        if (DataPlayers.Get(change.Old) is not { } player) return;
        var until = Date(change.Until);
        change.Subject = Visible(player.Id) ? T($"{player.Nick}: let's settle this by {until:d MMMM yyyy}") : T($"IGL change: settle by {until:d MMMM yyyy}");
        change.SentTicks = Post(player, change.Id, change.Subject, T($"There is something to settle by {until:d MMMM yyyy}."));
    }

    // What follows depends on the setting and on Hide, so only the card says it.
    private static void SendBreak(Broke broke, DataPlayer player)
    {
        broke.Subject = Visible(player.Id) ? T($"{player.Nick}: we had an agreement") : T("IGL change");
        broke.SentTicks = Post(player, BreakKey + player.Id, broke.Subject, T("This is about the change of IGL."));
    }

    /// <summary>What opens the letter in which a price can be agreed, or null if none can be. It is sent if it never was, or if it was deleted.</summary>
    internal static Action? PriceLetter(string id)
    {
        lock (Gate) return BreakWith(id) is { } broke && CanPrice(broke) ? Open : null;

        void Open()
        {
            if (CalendarController.Instance is { IsDayInProgress: true }) return;
            DataEmail? letter = null;
            ChangeSections(_ =>
            {
                if (BreakWith(id) is not { } broke || !CanPrice(broke) || DataPlayers.Get(id) is not { } player) return;
                if (broke.Subject == "" || FindMail(broke.Subject, broke.SentTicks) == null) SendBreak(broke, player);
                letter = FindMail(broke.Subject, broke.SentTicks);
            });
            EmailCards.Refresh(); // One sent just now was counted before its time was known.
            OpenMail(letter);
        }
    }

    private static DataEmail? FindMail(string subject, long ticks) =>
        DataEmails.Emails.Snapshot().LastOrDefault(e => e != null && e.Date.Ticks == ticks && e.Subject == subject);

    private static void OpenMail(DataEmail? letter)
    {
        if (CalendarController.Instance is { IsDayInProgress: true }) return; // The day may be adding emails right now.
        if (letter != null) AgreedPage.OpenEmail(letter);
        else GamePages.Open("inbox");
    }

    /// <summary>The answers are on the card, so a letter that was deleted is sent again.</summary>
    private static void OpenIglLetter(Swap change)
    {
        if (CalendarController.Instance is { IsDayInProgress: true }) return;
        if (FindMail(change.Subject, change.SentTicks) == null)
        {
            lock (Gate) if (change.Letter == Reply.Open) SendLetter(change);
            EmailCards.Refresh();
        }
        OpenMail(FindMail(change.Subject, change.SentTicks));
    }

    /// <param name="Data">The data of its card.</param>
    private sealed record IglAsk(string Data, string Subject, long Ticks);

    /// <summary>The letters that still wait for an answer. "Not now" and a price agreed once are answers too.</summary>
    private static List<IglAsk> IglQuestions()
    {
        lock (Gate)
        {
            if (Cheats.Loyal || Current?.Sections is not { } sections) return new();
            return OpenSwaps(sections).Where(c => c.Answer == "" && !IsBack(c)).Select(c => new IglAsk(c.Id, c.Subject, c.SentTicks))
                .Concat((sections.Break?.List ?? new()).Where(b => b.Subject != "" && b.Answer == "" && CanPrice(b))
                    .Select(b => new IglAsk(BreakKey + b.Person, b.Subject, b.SentTicks))).ToList();
        }
    }

    private static Asking? AskedIn(Sections? sections, string data) => data.StartsWith(BreakKey, StringComparison.Ordinal)
        ? sections?.Break?.List.Find(b => BreakKey + b.Person == data) : sections?.Change?.List.Find(c => c.Id == data);

    /// <summary>Whether its bubble is enough when a skip stops. Asked as a day ends, and true only once.</summary>
    private static bool IsNewNow(IglAsk question)
    {
        if (AskedIn(Current?.Sections, question.Data) is not { Told: false } asking) return false;
        asking.Told = true;
        return FindMail(question.Subject, question.Ticks) is { IsRead: false };
    }

    /// <summary>The role went back today. The evening settles the letter.</summary>
    private static bool IsBack(Swap change) => DataPlayers.Get(change.Old) is { IsIGL: true } player && IsReturn(player);

    private static void OpenIglQuestion(IglAsk question)
    {
        if (question.Data.StartsWith(BreakKey, StringComparison.Ordinal)) PriceLetter(question.Data[BreakKey.Length..])?.Invoke();
        else
        {
            Swap? change;
            lock (Gate) change = Current?.Sections?.Change?.List.Find(c => c.Id == question.Data);
            if (change != null) OpenIglLetter(change);
        }
    }

    /// <summary>"Not now". The other answers stay.</summary>
    private static void LeaveIgl(string data)
    {
        ChangeSections(sections =>
        {
            if (AskedIn(sections, data) is { } asking) asking.Answer = nameof(Choice.Leave);
        });
        EmailCards.Refresh();
    }

    /// <summary>Those that can still be answered.</summary>
    private static IEnumerable<(string Subject, long Ticks)> OpenIglLetters()
    {
        if (Current?.Sections is not { } sections) return Array.Empty<(string, long)>();
        return OpenSwaps(sections).Select(c => (c.Subject, c.SentTicks))
            .Concat((sections.Break?.List ?? new()).Where(b => b.Subject != "" && Permanent(b) && IsOwn(b.Person)).Select(b => (b.Subject, b.SentTicks)));
    }

    private static List<Swap> OpenSwaps(Sections? sections) =>
        (sections?.Change?.List ?? new()).Where(c => c.Done && c.Letter == Reply.Open && c.Subject != "" && Today <= c.Until && IsOwn(c.Old)).ToList();

    private static void DrawIglLetter(Panel panel, EmailCard card)
    {
        lock (Gate)
        {
            if (Current?.Sections is not { } sections) return;
            var sent = card.Email.Date.Ticks;
            if (card.Data.StartsWith(BreakKey, StringComparison.Ordinal))
            {
                if (sections.Break?.List.Find(b => BreakKey + b.Person == card.Data && b.SentTicks == sent) is { } broke) DrawBroken(panel, card, broke);
            }
            else if (sections.Change is not { } changes) return; // It rests, so nobody knows.
            else if (changes.List.Find(c => c.Id == card.Data && c.SentTicks == sent) is { } change) DrawChange(panel, card, change);
            else panel.Note(T("There is nothing left to answer here."));
        }
    }

    private static void DrawChange(Panel panel, EmailCard card, Swap change)
    {
        if (!change.Done || DataPlayers.Get(change.Old) is not { } player) return;
        card.HidesLetter = true;
        var free = IsReturn(player);
        var until = Date(change.Until);
        if (Visible(player.Id)) panel.Note(T($"I was IGL, and it changed without an agreement. We can settle this until {until:d MMMM yyyy}."));
        if (change.Letter == Reply.Paid) panel.Note(T($"Agreed: ${change.Fee:N0} paid."));
        else if (change.Letter == Reply.RoleBack || change.Letter == Reply.Open && player.IsIGL && free) panel.Note(T($"Agreed: {player.Nick} is IGL again."));
        else if (change.Letter != Reply.Open || Today > change.Until || !Own(player)) panel.Note((change.Answer != "" ? NotNow + " " : "") + T("The deadline has passed."));
        else
        {
            if (change.Answer != "") panel.Note(NotNow);
            var wage = player.Salary;
            var back = Comeback(change);
            AnswerRow(panel, T("Not now"), T($"You can still answer until {until:d MMMM yyyy}."), ButtonColor.Red, change.Answer == "", () => LeaveIgl(change.Id));
            AnswerRow(panel, T("One month's wage"), T($"${wage:N0} now.") + " " + back, ButtonColor.Yellow, !Cheats.Loyal && DataFinances.Club.OperationalBudget >= wage,
                () => Answer(pay: true));
            // If it breaks a newer agreement, no step comes back, and the click opens the question that says so.
            AnswerRow(panel, T("The role back"), T("I'm IGL again from today.") + (free ? " " + back : ""), ButtonColor.Green, !Cheats.Loyal && Starts(player) && !player.IsIGL,
                () => Answer(pay: false));

            void Answer(bool pay)
            {
                if (!pay || player.Salary == wage) AnswerIgl(change.Id, pay);
                EmailCards.Refresh();
            }
        }
    }

    /// <summary>Who gets a step back. Somebody who stood by the IGL has lost one too, and the IGL may have lost none.</summary>
    private static string Comeback(Swap change)
    {
        var waiting = change.Losses.Where(l => l.Way == Way.Letter && !l.Returned && l.Lost > 0).ToList();
        var names = waiting.Where(l => Visible(l.Id)).Select(l => DataPlayers.Get(l.Id)?.Nick).Where(n => n != null).ToList();
        return names.Count == 0 || waiting.All(l => l.Id == change.Old) ? T("One step of morale comes back.") : T($"One step comes back for: {string.Join(", ", names)}.");
    }

    /// <summary>What stays after a broken agreement, by the setting. Empty if nothing does.</summary>
    private static string Refusal(Broke broke) => PersonSettings.Broken.Value switch
    {
        AfterBreak.Off => "",
        AfterBreak.NeverAgain when broke.Lasting => T("I won't sign with you again, and I'd like to leave."),
        _ => T($"I won't talk about a new contract until {Date(broke.End):d MMMM yyyy}.")
    };

    private static void DrawBroken(Panel panel, EmailCard card, Broke broke)
    {
        if (DataPlayers.Get(broke.Person) is not { } player) return;
        var words = Refusal(broke);
        if (Visible(player.Id))
            words = $"{(broke.From > 0 ? T($"We had agreed on {Date(broke.From):d MMMM yyyy}. You didn't wait.") : T($"We had agreed on {DataPlayers.Get(broke.Agreed)?.Nick}. You chose somebody else."))} {words}".Trim();
        if (words == "") return; // The saved sentence is enough then.
        card.HidesLetter = true;
        panel.Note(words);
        if (!Permanent(broke) || !Own(player)) return;
        if (IsPriced(broke))
        {
            panel.Note(T($"Agreed: a price of ${broke.Price:N0} until {Date(broke.PriceUntil):d MMMM yyyy}."));
            return;
        }
        if (broke.Answer == nameof(Choice.Leave)) panel.Note(NotNow);
        var price = player.TransferCost;
        AnswerRow(panel, T("Not now"), T("Nothing changes."), ButtonColor.Red, broke.Answer == "" && Refuses(player.Id), () => LeaveIgl(card.Data));
        AnswerRow(panel, T("Agree a price"), T($"The first bid of ${price:N0} or more is accepted, for {AgreementDays / Week} weeks."), ButtonColor.Green,
            price > 0 && Offers.CanWatchBids && Refuses(player.Id), () =>
            {
                AgreePrice(player, price);
                EmailCards.Refresh();
            });
    }

    // The player's page

    /// <summary>A broken agreement, or one that ended unused. Of somebody hidden only the refusal is left.</summary>
    internal static List<(string What, string When)> IglLines(string id)
    {
        var lines = new List<(string, string)>();
        lock (Gate)
        {
            if (BrokenWith(id) is var (since, until))
            {
                var refusal = until is { } end ? T($"Won't sign with you until {end:d MMMM yyyy}.") : T("Won't sign with you again.");
                lines.Add(Hidden(id) ? (refusal, "") : (T($"You broke an agreement on {since:d MMMM yyyy}."), refusal));
            }
            if (!Hidden(id) && Current?.Sections is { Talk: { Agreement: null }, Change: { } changes }
                && changes.List.LastOrDefault(c => c.How == How.Lapsed && Today <= c.Until && (c.Old == id || c.New == id)) is { } lapsed
                && DataPlayers.Get(lapsed.Old) is { IsIGL: true } igl)
                lines.Add((T($"Agreement ended on {Date(lapsed.Day):d MMMM yyyy}. {igl.Nick} stays IGL."), ""));
        }
        return lines;
    }
}
