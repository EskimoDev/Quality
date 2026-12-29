using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

/// <summary>
/// The letters about a request and an early release, with their answers, and the lines on the player's page. The game saves only a plain sentence. What
/// somebody wants is on the card, so Hide works at once.
/// </summary>
internal static partial class PersonCharacter
{
    private const string RequestCard = "person-request", AskKey = "ask-", ThanksKey = "thanks-", ExitKey = "exit-";

    private static void AttachRequests()
    {
        AttachRelease();
        EmailCards.Register(Plugin.Id, RequestCard, DrawRequestMail);
        // A skip stops for them together with the other letters of players, see AttachMail.
        EmailCards.RegisterQuestion(Plugin.Id, RequestCard, card =>
        {
            lock (Gate) return !card.Data.StartsWith(ThanksKey, StringComparison.Ordinal) && Questions().Any(q => q is Plea or Exit && Matches(card.Email, q));
        });
    }

    private static IEnumerable<Question> RequestQuestions()
    {
        if (Cheats.Loyal || Current?.Sections is not { Requests: { } part } sections) return Array.Empty<Question>();
        return part.Pleas.Where(p => p.Subject != "" && CanAnswer(sections, p)).Concat<Question>(
            part.Exits.Where(e => e.State == Going.Asking && e.Subject != "" && Today <= e.Until && IsOwn(e.Person))).ToList();
    }

    // Sending

    /// <param name="from">The player who writes, or null for the board.</param>
    private static void PostRequest(Question letter, DataPlayer? from, string data, string subject, string body, string card = RequestCard)
    {
        letter.Subject = subject;
        (letter.Sent, letter.SentTicks) = (Today, 0); // The game counts the new one before Send returns.
        letter.SentTicks = EmailCards.Send(Plugin.Id, card, data, subject, body, from == null ? null : EmailAuthorFactory.Create(from)).Date.Ticks;
        letter.Stop = true;
    }

    /// <summary>Our file can be one save behind the game's on the same day, and then the letter of this morning is used again.</summary>
    private static void PostOrReuse(Question letter, DataPlayer? from, string data, string subject, string body, string card)
    {
        if (DataEmails.Emails.Snapshot().LastOrDefault(e => e != null && e.Subject == subject && DayNumber(e.Date) == Today) is { } mail)
        {
            EmailCards.Attach(mail, Plugin.Id, card, data);
            (letter.Subject, letter.Sent, letter.SentTicks, letter.Stop) = (subject, Today, mail.Date.Ticks, true);
        }
        else PostRequest(letter, from, data, subject, body, card);
    }

    private static string NameOf(string id) => DataPlayers.Get(id)?.Nick ?? "";

    /// <summary>Whether the letter may say who wants what.</summary>
    private static bool IsShown(Plea plea) => Visible(plea.Speaker) && (plea.Wish == Wish.Starter || Visible(plea.Igl) && Visible(plea.Next));

    /// <summary>The first series that ends the time to answer, as far as it is in the calendar.</summary>
    private static DateTime? NextSeries(Plea plea)
    {
        var team = GlobalValues.TeamId;
        var days = MatchStorage.GetByDateRange(new(Date(plea.From).Ticks), new(Date(plea.From + AheadDays).AddTicks(-1).Ticks), null).Snapshot()
            .Where(m => (m.Team1Id == team || m.Team2Id == team) && !m.IsMatchOver && m.Type != TypeMatch.TRAINING).Select(m => LoanWatch.DateOf(m.Date)).ToList();
        return days.Count == 0 ? null : days.Min();
    }

    private static void SendRequest(Plea plea)
    {
        if (DataPlayers.Get(plea.Speaker) is not { } speaker) return;
        var next = NextSeries(plea);
        PostRequest(plea, speaker, AskKey + plea.Id, IsShown(plea) ? T($"{speaker.Nick}: we have to talk about results")
            : next is { } day ? T($"Results: answer by {day:d MMMM yyyy}") : T("Results: answer before the next series"), PlainOf(next));
    }

    private static string PlainOf(DateTime? until) => until is { } day ? T($"There is something to settle by {day:d MMMM yyyy}.") : T("There is something to settle before your next series.");

    /// <summary>From the IGL, once the bet is won.</summary>
    private static void SendThanks(Plea plea)
    {
        if ((plea.Wish == Wish.Starter ? Igl(GlobalValues.DataTeam) : DataPlayers.Get(plea.Igl)) is not { } igl) return;
        var subject = !IsShown(plea) || !Visible(igl.Id) ? T("Results: settled")
            : plea.Wish == Wish.Starter ? T($"{igl.Nick}: thanks for backing us") : T($"{igl.Nick}: thanks for backing me");
        EmailCards.Send(Plugin.Id, RequestCard, ThanksKey + plea.Id, subject, T($"{plea.Wins} wins from {plea.Played} series. That settles it."), EmailAuthorFactory.Create(igl));
    }

    private static void SendRelease(Exit exit)
    {
        if (DataPlayers.Get(exit.Person) is not { } player) return;
        var until = Date(exit.Until);
        PostRequest(exit, player, ExitKey + exit.Id, Visible(player.Id) ? T($"{player.Nick}: I'd like to go early") : T($"Contract: answer by {until:d MMMM yyyy}"), PlainOf(until));
    }

    private static void OpenRequest(Plea plea) => OpenQuestion(plea, () => SendRequest(plea));
    private static void OpenRelease(Exit exit) => OpenQuestion(exit, () => SendRelease(exit));

    /// <summary>The answers are on the card, so a letter that was deleted is sent again.</summary>
    private static void OpenQuestion(Question question, Action send)
    {
        if (CalendarController.Instance is { IsDayInProgress: true }) return;
        if (LetterOf(question) == null)
        {
            lock (Gate)
            {
                var stop = question.Stop;
                send();
                question.Stop = stop; // The player is reading it right now.
            }
            EmailCards.Refresh();
        }
        OpenMail(LetterOf(question));
    }

    // The cards

    private static void DrawRequestMail(Panel panel, EmailCard card)
    {
        lock (Gate)
        {
            if (Current?.Sections is not { Requests: { } part } sections) return; // It rests, so nobody knows.
            Plea? PleaOf(string key) => card.Data.StartsWith(key, StringComparison.Ordinal) ? part.Pleas.Find(p => p.Id == card.Data[key.Length..]) : null;
            if (card.Data.StartsWith(ThanksKey, StringComparison.Ordinal))
            {
                if (PleaOf(ThanksKey) is { Returned: true } won && Visible(won.Speaker)) panel.Note(T($"{NameOf(won.Speaker)} gets one step of morale back."));
            }
            else if (PleaOf(AskKey) is { } plea) DrawRequest(panel, card, sections, plea);
            else if (part.Exits.Find(e => ExitKey + e.Id == card.Data) is { } exit && DataPlayers.Get(exit.Person) is { } player) DrawRelease(panel, card, exit, player);
            else panel.Note(T("There is nothing left to answer here."));
        }
    }

    private static string WishOf(Plea plea) => plea.Wish switch
    {
        Wish.Lead => T("I'd like to lead the team."),
        Wish.Starter => T("I think we need somebody new in the five."),
        _ when plea.Next == plea.Speaker => T($"I think I should be IGL instead of {NameOf(plea.Igl)}."),
        _ => T($"I think {NameOf(plea.Next)} should be IGL instead of {NameOf(plea.Igl)}.")
    };

    private static void DrawRequest(Panel panel, EmailCard card, Sections sections, Plea plea)
    {
        card.HidesLetter = true;
        var shown = IsShown(plea);
        var next = plea.Course == Course.Asking ? NextSeries(plea) : null;
        if (shown)
            panel.Note(T($"We lost {plea.Count - plea.Won} of our last {plea.Count}. The odds said about {plea.Expected:0.0} wins, and we have {plea.Won}.") + "\n\n" + WishOf(plea));
        else panel.Note(plea.Course == Course.Asking ? PlainOf(next) : T("This is about the results."));
        if (plea.Course != Course.Asking)
        {
            panel.Note(StateOf(sections, plea) ?? T("There is nothing left to answer here."));
            return;
        }

        var (can, igl, id) = (CanAnswer(sections, plea), NameOf(plea.Igl), plea.Id);
        if (plea.Wish == Wish.Starter)
            AnswerRow(panel, T("A new starter"), T($"Somebody who started fewer than {RegularStarts} of the last {KeptSeries} series starts {RegularStarts} of the next {StarterSeries}. You choose who makes room."),
                ButtonColor.Yellow, can, () => AnswerRequest(id, back: false));
        else
        {
            var after = !shown ? "" : " " + (Trait(plea.Igl, PersonTrait.Voice) < 0 && TraitShown(plea.Igl, PersonTrait.Voice) ? T($"{igl} doesn't mind.")
                : T($"{igl} goes down one step on the day of the change."));
            AnswerRow(panel, T("Speak to the IGL"), T("No wage to pay, a week at most.") + after, ButtonColor.Yellow, can, () => SpeakToIgl(id));
        }
        AnswerRow(panel, plea.Wish == Wish.Starter ? T("Back the five") : shown ? T($"Back {igl}") : T("Back the IGL"),
            shown ? T($"Win {plea.Target} of the next five series. {NameOf(plea.Speaker)} goes down one step until then.") : T($"Win {plea.Target} of the next five series."),
            ButtonColor.Green, can, () => AnswerRequest(id, back: true));
        panel.Note(next is { } day
            ? T($"Your next series starts on {day:d MMMM yyyy}.") + " " + (plea.Wish == Wish.Starter ? T("Without an answer by then, you back the five.")
                : shown ? T($"Without an answer by then, you back {igl}.") : T("Without an answer by then, you back the IGL."))
            : plea.Wish == Wish.Starter ? T("Without an answer before your next series, you back the five.")
                : shown ? T($"Without an answer before your next series, you back {igl}.") : T("Without an answer before your next series, you back the IGL."));
    }

    private static void SpeakToIgl(string id)
    {
        DataPlayer? next;
        lock (Gate)
            next = Current?.Sections is { Requests: { } part } sections && part.Pleas.Find(p => p.Id == id) is { } plea && CanAnswer(sections, plea) ? DataPlayers.Get(plea.Next) : null;
        if (next != null) IglWindow.Talk(next);
        else EmailCards.Refresh();
    }

    /// <summary>Where the answer stands, or null before one and after the end.</summary>
    private static string? StateOf(Sections sections, Plea plea)
    {
        var left = BetSeries - plea.Series.Count;
        var (named, igl) = (Visible(plea.Igl), NameOf(plea.Igl));
        return plea.Course switch
        {
            Course.Backed when plea.Wish == Wish.Starter => T($"You backed the five: {plea.Wins} of {plea.Target} wins, {left} series left."),
            Course.Backed => named ? T($"You backed {igl}: {plea.Wins} of {plea.Target} wins, {left} series left.") : T($"You backed the IGL: {plea.Wins} of {plea.Target} wins, {left} series left."),
            Course.Starter => T($"{NewStarts(plea)} of {RegularStarts} starts, {StarterSeries - plea.Series.Count} series left."),
            Course.Handover when sections.Talk?.Agreement is { } deal => named ? T($"Agreed with {igl} for {Date(deal.From):d MMMM yyyy}.") : T($"Agreed for {Date(deal.From):d MMMM yyyy}."),
            Course.Owed or Course.Told => ResultOf(plea),
            _ => null
        };
    }

    private static string ResultOf(Plea plea) => plea.Failed switch
    {
        Course.Handover => T("The change of IGL we agreed on didn't happen."),
        Course.Starter => T($"Nobody new started {RegularStarts} of the {StarterSeries} series."),
        _ when plea.Wish == Wish.Starter => T($"You backed the five, and we won {plea.Wins} of {plea.Played}."),
        _ when Visible(plea.Igl) => T($"You backed {NameOf(plea.Igl)}, and we won {plea.Wins} of {plea.Played}."),
        _ => T($"You backed the IGL, and we won {plea.Wins} of {plea.Played}.")
    };

    private static void DrawRelease(Panel panel, EmailCard card, Exit exit, DataPlayer player)
    {
        card.HidesLetter = true;
        var (id, until, ends) = (exit.Id, Date(exit.Until), new DateTime(exit.Ends).Date);
        panel.Note(Visible(player.Id) ? T($"My contract ends on {ends:d MMMM yyyy}, and the results haven't turned. I'd like to go now.")
            : exit.State == Going.Asking ? PlainOf(until) : T("This is about the contract."));
        if (exit.State != Going.Asking || Today > exit.Until || !Own(player) || player.Contract.EndDate.Ticks != exit.Ends)
        {
            panel.Note(exit.State switch
            {
                Going.Released => T($"{player.Nick} left on {Date(exit.Left):d MMMM yyyy} for ${exit.Sum:N0}."),
                Going.Stays => T("The contract stands."),
                _ => T("There is nothing left to answer here.")
            });
            return;
        }
        var (full, half) = PriceOf(player);
        var reason = WhyNotRelease(player, half ?? full);
        AnswerRow(panel, T($"Release {player.Nick}"), reason ?? (half is { } price
                ? T($"${price:N0} instead of ${full:N0}. You can't sign {player.Nick} again until {Date(RefusalEnd(Today)):d MMMM yyyy}.")
                : T($"${full:N0}. The game's own release window opens.")),
            ButtonColor.Yellow, !Cheats.Loyal && reason == null, () => AskRelease(id));
        AnswerRow(panel, T("The contract stands"), T($"{player.Nick} stays until {ends:d MMMM yyyy} and goes down one step."), ButtonColor.Red, !Cheats.Loyal, () => StandBy(id));
        panel.Note(T($"Answer by {until:d MMMM yyyy}. No answer: the contract stands."));
    }

    // The notice after it, and the player's page

    private static (string Event, string Happened)? RequestNotice(Matter matter)
    {
        if (Current?.Sections?.Requests?.Pleas.Find(p => p.Notice == matter.Id) is not { } plea) return null;
        var result = ResultOf(plea);
        return (result, matter.State is Stage.Notice or Stage.Remedy
            ? result + "\n\n" + (plea.Wish == Wish.Starter ? T($"Also settled by a new starter with {RegularStarts} starts.") : T("Also settled by another IGL for good.")) : result);
    }

    /// <summary>An open request, or a release at half the price. Not asked about somebody hidden.</summary>
    internal static List<(string What, string When)> RequestLines(string id)
    {
        var lines = new List<(string, string)>();
        lock (Gate)
        {
            if (AskPart(RequestName, () => Current!.Sections!.Requests!.Pleas.Find(p => p.Speaker == id && p.Waits)) is { } plea)
            {
                lines.Add((plea.Wish switch { Wish.Lead => T("Asked to lead"), Wish.Igl => T("Asked for another IGL"), _ => T("Asked for a new starter") }, T($"{Date(plea.Day):d MMMM yyyy}")));
                if (StateOf(Current!.Sections!, plea) is { } state) lines.Add((state, ""));
            }
            if (Refuses(id) && ReleaseWith(id) is { } refusal)
                lines.Add((T($"Released early on {Date(refusal.Day):d MMMM yyyy}."), T($"Won't sign with you until {Date(refusal.End):d MMMM yyyy}.")));
        }
        return lines;
    }
}
