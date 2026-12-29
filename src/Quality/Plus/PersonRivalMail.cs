using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

/// <summary>
/// The board's letter about new rivals at your club, and the letter of a nemesis who asks for a decision. The game saves only a plain sentence, and the
/// card draws the rest, so Hide works at once. Quality never releases anybody: the button opens the game's own window.
/// </summary>
internal static partial class PersonCharacter
{
    private const string RivalCard = "person-rivals", RivalsKey = "rivals-", DemandKey = "demand-";

    /// <summary>A letter of the board. It asks nothing, but a skip stops for it once.</summary>
    private sealed class RivalNews : Question
    {
        internal override void Open() => OpenMail(LetterOf(this));
    }

    /// <summary>Owed: both stay, and the notice waits until the writer is free. Notice: it is out.</summary>
    private enum DemandState { Asking, Owed, Notice, Over }

    private sealed class Demand : Question
    {
        public string Id { get; set; } = "";
        public int Day { get; set; }
        public string Writer { get; set; } = "";
        public string Target { get; set; } = "";
        public DemandState State { get; set; }
        /// <summary>The last day to answer, and then to give notice.</summary>
        public int Until { get; set; }
        /// <summary>The day a talk to both ended it, or 0.</summary>
        public int Talked { get; set; }
        public string Notice { get; set; } = "";
        public int NoticeDay { get; set; }

        internal override void Open() => OpenQuestion(this, () => SendDemand(this));

        internal bool Waits => State is DemandState.Asking or DemandState.Owed;
        internal bool Is(Pair pair) => pair.Is(Writer) && pair.Is(Target);

        internal bool Valid(int today) => !string.IsNullOrWhiteSpace(Id) && !string.IsNullOrWhiteSpace(Writer) && !string.IsNullOrWhiteSpace(Target) && Writer != Target
            && Subject != null && Notice != null && Day > 0 && Day <= today && Sent >= 0 && Sent <= today && SentTicks >= 0 && Enum.IsDefined(State)
            && Until >= Day && Until <= LastDay && Talked >= 0 && Talked <= today && NoticeDay >= 0 && NoticeDay <= today;
    }

    private static void AttachRivals()
    {
        EmailCards.Register(Plugin.Id, RivalCard, DrawRivalMail);
        // A skip stops for a demand together with the other letters of players, see AttachMail.
        EmailCards.RegisterQuestion(Plugin.Id, RivalCard, card => { lock (Gate) return Questions().OfType<Demand>().Any(d => DemandKey + d.Id == card.Data && Matches(card.Email, d)); });
        DayAdvance.Before(Plugin.Id, day => Change(book => WithPart(book, RivalName, sections =>
        {
            if (sections.Rivals!.News is not { Stop: true } news) return;
            news.Stop = false;
            StopFor(day, news.Subject, news.SentTicks);
        })));
    }

    private static IEnumerable<Question> RivalQuestions() => (Current?.Sections?.Rivals?.Demands ?? new()).Where(d => d.Subject != "" && CanAnswer(d)).ToList();

    // The letter about new rivals

    private static string RivalLine(string one, string other, Feeling level) => level == Feeling.Nemesis ? T($"{Nick(one)} and {Nick(other)} are nemeses") : T($"{Nick(one)} and {Nick(other)} are rivals");

    /// <summary>Once for each level of a pair with you, and again after a year. All of a morning share one.</summary>
    private static void WriteRivals(RivalSection part)
    {
        var news = part.Feuds.Where(f => !Recent(f.Told, Year) && AreBothWith(f) && CanFeel(f.A) && CanFeel(f.B)).OrderBy(f => f.Level).ThenBy(f => f.Key, StringComparer.Ordinal).ToList();
        if (news.Count == 0) return;
        foreach (var feud in news) feud.Told = Today;
        var first = LostFinals(news[0].Key, part.Grudges[news[0].Key]);
        var subject = news.Count == 1 && AreShown(news[0].A, news[0].B) ? RivalLine(first, news[0].With(first), news[0].Level) : T("First team update");
        PostOrReuse(part.News = new(), null, RivalsKey + string.Join(';', news.Select(f => f.Key)), subject, T("There is news about the first team."), RivalCard);
        GameParts.Refresh();
    }

    private static void DrawRivalMail(Panel panel, EmailCard card)
    {
        lock (Gate)
        {
            if (!RivalsActive || Current?.Sections?.Rivals is not { } part) return; // It rests, so nobody knows.
            if (card.Data.StartsWith(DemandKey, StringComparison.Ordinal))
            {
                DrawDemand(panel, card, part.Demands.Find(d => DemandKey + d.Id == card.Data));
                return;
            }
            var pairs = card.Data[RivalsKey.Length..].Split(';').Where(p => BothOf(p) is var (a, b) && AreShown(a, b) && CanFeel(a) && CanFeel(b)).ToList();
            if (pairs.Count == 0) return; // The saved sentence is enough then.
            card.HidesLetter = true;
            foreach (var pair in pairs) DrawRival(panel, part, pair, DayNumber(card.Email.Date));
        }
    }

    /// <param name="sent">The day of the letter. A talk since then is its answer.</param>
    private static void DrawRival(Panel panel, RivalSection part, string pair, int sent)
    {
        var grudge = part.Grudges.GetValueOrDefault(pair);
        var one = grudge == null ? BothOf(pair).Item1 : LostFinals(pair, grudge);
        var feud = part.Of(one).FirstOrDefault(f => f.Key == pair);
        var other = BothOf(pair) is var (a, b) && a == one ? b : BothOf(pair).Item1;
        if (feud == null) panel.Note(T($"{Nick(one)} and {Nick(other)} are no longer rivals."));
        else
        {
            var level = feud.Level;
            panel.Note(RivalLine(one, other, level) + "\n" + WhyRivals(part, feud, one));
            panel.Note(T($"Each defeat with both in the five can cost both one step of morale, at most once in {WaitOf(level) / Week} weeks.") + " "
                + T("The next contract of each costs more while the other is with you."));
        }
        var talk = grudge?[GrudgeTalk] ?? 0;
        if (talk > 0 && talk >= sent) panel.Note(T($"You talked to both on {Date(talk):d MMMM yyyy}."));
        else if (feud != null) TalkRow(panel, one, other, feud.Level);
        Links(panel, Emails.Link(DataPlayers.Get(one)), Emails.Link(DataPlayers.Get(other)));
    }

    private static void TalkRow(Panel panel, string one, string other, Feeling level)
    {
        if (TalkState(one, other) is { } next) AnswerRow(panel, T("Talk to both"), next == "" ? TalkWords(level) : next, ButtonColor.Green, next == "", () => TalkToBoth(one, other, level));
    }

    // One of two nemeses asks for a decision

    /// <summary>Setting one of them to neutral after the letter changes nothing about it.</summary>
    private static bool AreNemesesHere(Demand row) => FeudWith(row.Writer, row.Target) == Feeling.Nemesis && IsWith(DataPlayers.Get(row.Writer)) && IsWith(DataPlayers.Get(row.Target));

    private static bool RivalBusy(string id) => RivalsActive && Current?.Sections?.Rivals?.Demands.Exists(d => d.State == DemandState.Asking && (d.Writer == id || d.Target == id)) == true;

    /// <summary>Whether a demand or the notice after it is open between these two, so the cheat can't take them apart.</summary>
    internal static bool HasDemand(string one, string other)
    {
        lock (Gate) return AskPart(RivalName, () => Current!.Sections!.Rivals!.Demands.Exists(d => d.State != DemandState.Over && (d.Writer == one && d.Target == other || d.Writer == other && d.Target == one)));
    }

    private static bool CanAnswer(Demand row) => !Cheats.Loyal && row.State == DemandState.Asking && Today <= row.Until && AreNemesesHere(row);

    private static bool IsShown(Demand row) => AreShown(row.Writer, row.Target) && ShowWords(row.Writer) && ShowWords(row.Target);

    private static void StartDemand(RivalSection part)
    {
        var (club, team) = (Here(Current!), GlobalValues.TeamId);
        if (part.Demands.Exists(d => d.Waits) || Recent(part.ClubDemands.GetValueOrDefault(team), HalfYear) || !MayAsk(club)) return;
        var pair = part.Feuds.Where(f => f.Level == Feeling.Nemesis && f.Told > 0 && Today - f.Told >= DemandAfter && AreBothWith(f) && CanFeel(f.A) && CanFeel(f.B)
            && !Busy(f.A) && !Busy(f.B)).OrderBy(f => f.Since).ThenBy(f => f.Key, StringComparer.Ordinal).FirstOrDefault();
        var writer = pair == null ? null : new[] { DataPlayers.Get(pair.A), DataPlayers.Get(pair.B) }.Where(p => !p.WillRetire && !Refuses(p.Id))
            .OrderByDescending(p => p.Rating).ThenBy(p => p.Id, StringComparer.Ordinal).FirstOrDefault();
        if (writer == null) return;
        var target = pair!.With(writer.Id);
        var row = new Demand { Id = $"{team}-{Today}-{writer.Id}-{target}", Day = Today, Writer = writer.Id, Target = target, Until = Today + ReplyDays };
        part.Demands.Add(row);
        part.ClubDemands[team] = Today;
        Asked(club);
        SendDemand(row);
        GameParts.Refresh();
    }

    /// <summary>The writer sends it. If one of the two is hidden by then, the board does and nobody is named.</summary>
    private static void SendDemand(Demand row)
    {
        var (shown, until) = (IsShown(row), Date(row.Until));
        PostOrReuse(row, shown ? DataPlayers.Get(row.Writer) : null, DemandKey + row.Id, shown ? T($"{Nick(row.Writer)}: it's {Nick(row.Target)} or me") : T($"First team: a decision by {until:d MMMM yyyy}"),
            PlainOf(until), RivalCard);
    }

    /// <summary>It ends without cost once one of them has left or they are no longer nemeses.</summary>
    private static void JudgeDemands(RivalSection part)
    {
        foreach (var row in part.Demands.Where(d => d.Waits).ToList())
        {
            if (Cheats.Loyal)
            {
                row.Until++;
                continue;
            }
            if (!AreNemesesHere(row))
            {
                EndDemand(row);
                continue;
            }
            if (row.State == DemandState.Asking && Today > row.Until) KeepBoth(row);
            if (row.State != DemandState.Owed) continue;
            if (Today > row.Until) EndDemand(row);
            else if (Notify(DataPlayers.Get(row.Writer)) is { } notice)
            {
                (row.State, row.Notice, row.NoticeDay) = (DemandState.Notice, notice.Id, Today);
                GameParts.Refresh(); // Its words are known from here on.
            }
        }
        part.Demands.RemoveAll(d => d.State == DemandState.Over && !Recent(d.Day, Year));
    }

    private static void EndDemand(Demand row)
    {
        row.State = DemandState.Over;
        GameParts.Refresh();
    }

    private static void KeepBoth(Demand row) => (row.State, row.Until) = (DemandState.Owed, Today + NoticeWait);

    /// <summary>Before the day's dates are judged, as one of them can have left on the last day of the notice.</summary>
    private static void SettleDemanded(Sections sections)
    {
        if (Cheats.Loyal) return;
        foreach (var row in sections.Rivals!.Demands.Where(d => d.State == DemandState.Notice))
        {
            if (ToSettle(row.Writer, row.Notice, out var gone) is { } notice && !AreNemesesHere(row))
            {
                Receipt(notice, IsWith(DataPlayers.Get(row.Target)) ? T("Settled: they are no longer nemeses.") : T("Settled: the other player has left."));
                Close(DataPlayers.Get(row.Writer), notice);
                gone = true;
            }
            if (gone) row.State = DemandState.Over;
        }
    }

    private static void AnswerBothStay(string id)
    {
        if (CalendarController.Instance is { IsDayInProgress: true }) return;
        Change(book => WithPart(book, RivalName, sections =>
        {
            if (sections.Rivals!.Demands.Find(d => d.Id == id) is { } row && CanAnswer(row)) KeepBoth(row);
        }));
        EmailCards.Refresh();
        GameParts.Refresh();
    }

    /// <summary>The game's own window at the game's own price. Nothing happens before the player confirms there, and nothing is booked here.</summary>
    private static void ReviewRelease(string id)
    {
        if (CalendarController.Instance is { IsDayInProgress: true }) return;
        DataPlayer? player;
        lock (Gate)
            player = AskPart(RivalName, () => Current!.Sections!.Rivals!.Demands.Find(d => d.Id == id) is { } row && CanAnswer(row) ? DataPlayers.Get(row.Target) : null);
        if (player != null && WhyNotRelease(player, player.Contract.ReturnPenaltyAmountSum()) == null) PopupCreator.Instance.ShowFirePopup(player);
        else EmailCards.Refresh();
    }

    private static void DrawDemand(Panel panel, EmailCard card, Demand? row)
    {
        if (row == null)
        {
            panel.Note(T("There is nothing left to answer here."));
            return;
        }
        card.HidesLetter = true;
        var (shown, open, until) = (IsShown(row), CanAnswer(row), Date(row.Until));
        // In the writer's own words. If one of the two was hidden as it was sent, the board wrote, so it is told about them.
        var own = shown && card.Email.Author.AuthorId == row.Writer;
        if (shown)
        {
            var said = own ? T($"I can't play with {Nick(row.Target)} any more. We lose, we blame each other, and it isn't getting better. It's {Nick(row.Target)} or me.")
                : T($"{Nick(row.Writer)} and {Nick(row.Target)} are nemeses. {Nick(row.Writer)} asks you to settle it, or to let one of the two go.");
            panel.Note(said + (open ? " " + T($"Please answer by {until:d MMMM yyyy}.") : ""));
            Links(panel, Emails.Link(DataPlayers.Get(row.Writer)), Emails.Link(DataPlayers.Get(row.Target)));
        }
        else if (open) panel.Note(PlainOf(until));
        if (!open)
        {
            panel.Note(row.Talked > 0 && shown ? T($"You talked to both on {Date(row.Talked):d MMMM yyyy}.") : row.State == DemandState.Owed && shown ? T("A notice is due.")
                : row.NoticeDay > 0 && shown ? T($"Notice given on {Date(row.NoticeDay):d MMMM yyyy}.") : T("The question is closed."));
            return;
        }

        var (id, target) = (row.Id, DataPlayers.Get(row.Target));
        var price = target.Contract.ReturnPenaltyAmountSum();
        var blocked = WhyNotRelease(target, price);
        TalkRow(panel, row.Writer, row.Target, Feeling.Nemesis);
        AnswerRow(panel, T("Review release"), blocked ?? T($"{(shown ? target.Nick : T("The other player"))} would leave for ${price:N0}, the full price. Nothing happens until you confirm."),
            ButtonColor.Yellow, blocked == null, () => ReviewRelease(id));
        AnswerRow(panel, T("Both stay"), own ? T("Then I'd like to leave. You get four weeks to settle it. No answer means the same.")
                : T($"{(shown ? Nick(row.Writer) : T("The player"))} gives notice, with four weeks to settle it. No answer means the same."),
            ButtonColor.Red, true, () => AnswerBothStay(id));
    }

    private static (string Event, string Happened)? RivalNotice(Matter matter)
    {
        if (Current?.Sections?.Rivals?.Demands.Find(d => d.Notice == matter.Id) is not { } row || !IsShown(row)) return null;
        var text = T($"{Nick(row.Writer)} and {Nick(row.Target)} are nemeses, and both stayed.");
        return (text, matter.State is Stage.Notice or Stage.Remedy ? text + "\n\n" + T("Also settled once one of them has left, or they are no longer nemeses.") : text);
    }
}
