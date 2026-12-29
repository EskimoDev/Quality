using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

/// <summary>
/// The letter of an academy player with its three answers, and the lines on that player's page. The game saves only a plain sentence, and the card
/// draws the rest, so Hide works at once.
/// </summary>
internal static partial class PersonCharacter
{
    private const string AcademyCard = "person-academy";

    private static void AttachAcademy()
    {
        EmailCards.Register(Plugin.Id, AcademyCard, DrawTryout);
        // A skip stops for them together with the other letters of players, see AttachMail.
        EmailCards.RegisterQuestion(Plugin.Id, AcademyCard, card => { lock (Gate) return Questions().OfType<Tryout>().Any(t => t.Id == card.Data && Matches(card.Email, t)); });
    }

    private static IEnumerable<Question> AcademyQuestions() => (Current?.Sections?.Academy?.Tryouts ?? new()).Where(t => t.Subject != "" && CanAnswer(t)).ToList();

    /// <summary>Whether both may be named. Nothing is said about somebody neutral either.</summary>
    private static bool IsShown(Tryout row) => AreShown(row.Writer, row.Target) && ShowWords(row.Writer) && ShowWords(row.Target);

    /// <summary>The writer sends it. If one of the two is hidden by then, the board does and nobody is named.</summary>
    private static void SendTryout(Tryout row)
    {
        var (shown, until) = (IsShown(row), Date(row.Until));
        PostOrReuse(row, shown ? DataPlayers.Get(row.Writer) : null, row.Id, shown ? T($"{Nick(row.Writer)}: can I have a chance?") : T($"Academy decision by {until:d MMMM yyyy}"),
            PlainOf(until), AcademyCard);
    }

    private static void DrawTryout(Panel panel, EmailCard card)
    {
        lock (Gate)
        {
            if (!AcademyActive || Current?.Sections?.Academy is not { } part) return; // It rests, so nobody knows.
            if (part.Tryouts.Find(t => t.Id == card.Data) is not { } row)
            {
                panel.Note(T("There is nothing left to answer here."));
                return;
            }
            card.HidesLetter = true;
            var (shown, open, until) = (IsShown(row), CanAnswer(row), Date(row.Until));
            var by = row.Until == row.Day + ReplyDays ? T($"Please answer by {until:d MMMM yyyy}.") : T($"Answer by {until:d MMMM yyyy} after the break.");
            if (shown)
            {
                panel.Note(T($"I've watched the last ten series. {Nick(row.Target)} has been rated last in the five, at {row.Rating / 100d:0.00}.") + "\n\n"
                    + T("I play the same role and I think I'm ready. Can I have a chance?") + (open ? " " + by : ""));
                Links(panel, Emails.Link(DataPlayers.Get(row.Writer)), Emails.Link(DataPlayers.Get(row.Target)));
            }
            else if (open) panel.Note(row.Until == row.Day + ReplyDays ? PlainOf(until) : by);
            if (!open)
            {
                panel.Note(StateOf(row, shown));
                return;
            }

            var (id, blocked) = (row.Id, WhyNotPromote(DataPlayers.Get(row.Writer)));
            AnswerRow(panel, T("A trial"), blocked ?? T($"I start {TrialStarts} of the next {TrialSeries} series. If that promise is broken, I may give notice."),
                ButtonColor.Green, blocked == null, () => AnswerTryout(id, TryState.Trial));
            AnswerRow(panel, T("Later"), blocked ?? T($"One start within {StartDays / Week} weeks. I may lose a step of morale until then, and give notice without it."),
                ButtonColor.Yellow, blocked == null, () => AnswerTryout(id, TryState.Later));
            AnswerRow(panel, T("Not yet"), T("I may lose a step of morale. You promise nothing."), ButtonColor.Red, true, () => AnswerTryout(id, TryState.Over));
            if (shown) panel.Note(T($"Quality rating over {row.Count} starts. Pick the team yourself on Squad."));
        }
    }

    /// <summary>Where the promise stands, or how it ended. Somebody hidden or neutral keeps the promise without a name, but not the reason it ended.</summary>
    private static string StateOf(Tryout row, bool shown)
    {
        if (row.IsPromise) return string.Join("\n", ProgressOf(row).Select(l => l.When == "" ? l.What : $"{l.What}\n{l.When}"));
        if (!shown) return T("The question is closed.");
        if (row.State == TryState.Owed) return T("A notice is due.");
        return row.End switch
        {
            TryEnd.Started => T("The player got a chance in the first team."),
            TryEnd.Kept => T("The promise was kept."),
            TryEnd.Refused => T("No start was promised."),
            TryEnd.Free => T("The promise ended without a penalty."),
            TryEnd.Notice => T($"Notice given on {Date(row.NoticeDay):d MMMM yyyy}."),
            TryEnd.NoNotice => T("The time to give notice has passed."),
            _ => T("The question is closed.")
        } + (row.Returned ? " " + T("One step of morale came back.") : "");
    }

    private static List<(string What, string When)> ProgressOf(Tryout row)
    {
        var due = Date(row.Due);
        var lines = new List<(string, string)>
        {
            row.State == TryState.Later ? (T($"One start by {due:d MMMM yyyy}"), "")
                : (T($"{row.Starts} of {TrialStarts} starts, {TrialSeries - row.Series.Count} series left"), T($"Trial starts required by {due:d MMMM yyyy}"))
        };
        if (Today < row.From) lines.Add((T($"Starts count from {Date(row.From):d MMMM yyyy}."), ""));
        return lines;
    }

    // The notice after it, and the player's page

    private static (string Event, string Happened)? AcademyNotice(Matter matter)
    {
        if (Current?.Sections?.Academy?.Tryouts.Find(t => t.Notice == matter.Id) is not { } row || !IsShown(row)) return null;
        return row.Promised == TryState.Trial ? (T("A promised trial"), T($"I didn't get {TrialStarts} starts in the first {TrialSeries} series."))
            : (T("A promised start"), T($"I didn't start by {Date(row.Due):d MMMM yyyy}."));
    }

    /// <summary>For the writer's page: the open question, or how the promise goes. Nothing about somebody hidden or neutral.</summary>
    /// <param name="open">Opens the letter from the first row, or null if there is nothing to answer.</param>
    internal static List<(string What, string When)> AcademyLines(string id, out Action? open)
    {
        lock (Gate)
        {
            open = null;
            if (!AcademyActive || AskPart(AcademyName, () => Current!.Sections!.Academy!.Tryouts.Find(t => t.Writer == id && t.State != TryState.Over && IsShown(t))) is not { } row) return new();
            if (row.IsPromise) return ProgressOf(row);
            if (!CanAnswer(row)) return new();
            open = row.Open;
            return new() { (T("A chance in the first team"), T($"Answer by {Date(row.Until):d MMMM yyyy}")) };
        }
    }
}
