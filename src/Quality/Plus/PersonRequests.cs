using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

/// <summary>
/// After a bad run one of the five asks for another IGL or a new starter. The answer is a talk with the IGL, a new starter, or a bet on the next five
/// series. Everything is judged by the series PersonIglFacts writes down. The letters are in PersonRequestMail.
/// </summary>
internal static partial class PersonCharacter
{
    private const string RequestName = "Requests";

    private enum Wish { Lead, Igl, Starter }
    /// <summary>Owed: it ended badly, and the notice waits until the speaker is free. Told: that notice is out.</summary>
    private enum Course { Asking, Handover, Starter, Backed, Owed, Told, Over }

    private sealed class Plea : Question
    {
        public string Id { get; set; } = "";
        public int Day { get; set; }
        public string Speaker { get; set; } = "";
        public Wish Wish { get; set; }
        /// <summary>The IGL of that day, and who is suggested instead. Both can be empty when a new starter is asked for.</summary>
        public string Igl { get; set; } = "";
        public string Next { get; set; } = "";
        /// <summary>The run the letter is about.</summary>
        public int Count { get; set; }
        public int Won { get; set; }
        public double Expected { get; set; }
        /// <summary>Who started at least half of it.</summary>
        public List<string> Regulars { get; set; } = new();
        public int Target { get; set; }
        public Course Course { get; set; }
        /// <summary>What was chosen, once it has ended badly.</summary>
        public Course Failed { get; set; }
        /// <summary>The first day whose series count, and the last day of all this, or of waiting for a free speaker.</summary>
        public int From { get; set; }
        public int Until { get; set; }
        public List<Series> Series { get; set; } = new();
        /// <summary>The bet when it was decided.</summary>
        public int Wins { get; set; }
        public int Played { get; set; }
        /// <summary>The day of the speaker's step, or 0. Written down before the step.</summary>
        public int Stepped { get; set; }
        public bool Returned { get; set; }
        public string Notice { get; set; } = "";
        public int NoticeDay { get; set; }

        internal override void Open() => OpenRequest(this);

        internal bool Waits => Course is Course.Asking or Course.Handover or Course.Starter or Course.Backed;

        internal bool Valid(int today) => !string.IsNullOrWhiteSpace(Id) && !string.IsNullOrWhiteSpace(Speaker) && Subject != null && Igl != null && Next != null && Notice != null
            && Day > 0 && Day <= today && Sent >= 0 && Sent <= today && SentTicks >= 0 && From > 0 && Until > 0 && From <= LastDay && Until <= LastDay
            && Enum.IsDefined(Wish) && Enum.IsDefined(Course) && Enum.IsDefined(Failed) && (Wish == Wish.Starter || Igl != "" && Next != "")
            && Won >= 0 && Count >= Won && double.IsFinite(Expected) && Target is >= LeastTarget and <= MostTarget && Wins >= 0 && Played >= Wins
            && Stepped >= 0 && Stepped <= today && NoticeDay >= 0 && NoticeDay <= today && Regulars != null && UniqueIds(Regulars)
            && Series != null && Series.All(s => s?.Valid(today) == true) && UniqueIds(Series.Select(s => s.Id));
    }

    private sealed class RequestSection : StepSection
    {
        public List<Plea> Pleas { get; set; } = new();
        public List<Exit> Exits { get; set; } = new();
        /// <summary>They follow the manager, not the club.</summary>
        public List<Ban> Refusals { get; set; } = new();
        public int LastRelease { get; set; }

        protected override bool Fits(int today) => base.Fits(today) && LastRelease >= 0 && LastRelease <= today
            && Pleas != null && Pleas.All(p => p?.Valid(today) == true) && UniqueIds(Pleas.Select(p => p.Id)) && Pleas.Count(p => p.Waits) <= 1
            && Exits != null && Exits.All(e => e?.Valid(today) == true) && UniqueIds(Exits.Select(e => e.Id)) && Exits.Count(e => e.Waits) <= 1
            && Refusals != null && Refusals.All(r => r?.Valid(today) == true) && UniqueIds(Refusals.Select(r => r.Person));

        internal override void Resume(Passed passed, int days)
        {
            if (Club != GlobalValues.TeamId)
            {
                Pleas.Clear();
                Exits.Clear();
                LastRelease = 0;
            }
            if (passed == Passed.Pause)
            {
                Move(days);
                foreach (var refusal in Refusals.Where(r => r.End >= Day)) refusal.End += days;
                return;
            }
            foreach (var plea in Pleas.Where(p => p.Waits || p.Course == Course.Owed)) plea.Course = Course.Over;
            foreach (var exit in Exits.Where(e => e.Waits)) exit.State = Going.Over;
        }

        /// <summary>Days that don't count.</summary>
        internal void Move(int days)
        {
            foreach (var plea in Pleas.Where(p => p.Waits || p.Course == Course.Owed)) (plea.From, plea.Until) = (plea.From + days, plea.Until + days);
            foreach (var exit in Exits.Where(e => e.Waits)) exit.Until += days;
        }
    }

    // The order of the letters of one morning: a notice after a lost bet, a request, a release.
    private static void SettleRequests(Sections sections)
    {
        var part = sections.Requests!;
        if (Cheats.Loyal)
        {
            part.Move(1);
            return;
        }
        foreach (var plea in part.Pleas.Where(p => p.Course != Course.Over).ToList())
        {
            if (plea.Waits) JudgeRequest(sections, part, plea);
            else CountOn(sections, part, plea);
            if (plea.Course == Course.Owed) TellSpeaker(plea);
            else if (plea.Course == Course.Told) CheckTold(plea);
        }
        StartRequest(sections, part);
        SettleRelease(part);
        part.Pleas.RemoveAll(p => p.Course == Course.Over && !Recent(p.Day, Year));
    }

    /// <summary>Before the day's dates are judged, as what was asked for can have happened on the last day of a notice.</summary>
    private static void SettleTold(Sections sections)
    {
        if (Cheats.Loyal) return;
        foreach (var plea in sections.Requests!.Pleas.Where(p => p.Course == Course.Told).ToList())
        {
            CountOn(sections, sections.Requests, plea);
            CheckTold(plea);
        }
    }

    // When one starts

    private static void StartRequest(Sections sections, RequestSection part)
    {
        var club = Here(Current!);
        if (sections.Facts is not { } facts || facts.Series.Count < KeptSeries || part.Pleas.Exists(p => p.Waits || p.Course == Course.Owed)
            || Recent(club.LastRequest, HalfYear) || !MayAsk(club)) return;
        // A notice about a losing run from before the update ends by its own rules first.
        if (club.Members.Values.Any(m => IsStreak(m.Open) || IsStreak(m.Later))) return;
        if (sections.Talk?.Agreement != null || sections.Change?.List.Exists(c => c.Done && c.Letter == Reply.Open && Today <= c.Until && IsOwn(c.Old)) == true) return;

        var run = facts.Series.TakeLast(KeptSeries).ToList();
        var won = run.Count(s => s.Won);
        var expected = Math.Round(run.Sum(s => (double)s.Chance), 3); // Sums of floats can come out a hair below a whole number.
        if (run.Count - won < Losses || expected - won < ShortOfWins) return;

        var five = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot();
        var regulars = run.SelectMany(s => s.Five).GroupBy(id => id).Where(g => g.Count() >= RegularStarts).Select(g => g.Key).ToList();
        var igl = Igl(GlobalValues.DataTeam);
        var speaker = five.Where(p => p.Id != igl?.Id && CanPlay(p) && !ContractEngine.IsOnLoan(p) && regulars.Contains(p.Id) && !Neutral(p.Id) && !Refuses(p.Id)
                && (Voice(p) > 0 || Trait(p.Id, PersonTrait.Aim) < 0) && !Busy(p.Id))
            .OrderByDescending(p => p.Rating).ThenBy(p => p.Id, StringComparer.Ordinal).FirstOrDefault();
        if (speaker == null) return;

        var next = igl != null && IsOwn(igl.Id) && !Covers(club, igl) && facts.LedBy == igl.Id && facts.Led >= LedSeries && !Refuses(igl.Id)
            ? five.Where(p => p.Id != igl.Id && Own(p) && Voice(p) >= 0 && !Refuses(p.Id) && Cover(p).Again == null && !AskPart(AcademyName, () => AcademyBusy(p.Id)))
                .OrderByDescending(p => DataTeam.CaptainScore(p)).ThenBy(p => p.Id, StringComparer.Ordinal).FirstOrDefault() : null;
        var wish = next == null ? Wish.Starter : Voice(speaker) > 0 ? Wish.Lead : Wish.Igl;
        var plea = new Plea
        {
            Id = $"{Today}-{speaker.Id}", Day = Today, Speaker = speaker.Id, Wish = wish, Igl = igl?.Id ?? "",
            Next = wish switch { Wish.Lead => speaker.Id, Wish.Igl => next!.Id, _ => "" },
            Count = run.Count, Won = won, Expected = expected, Regulars = regulars,
            Target = Math.Clamp((int)Math.Floor(BetSeries * expected / run.Count + .5), LeastTarget, MostTarget),
            From = Today + 1, Until = Today + AgreementDays
        };
        part.Pleas.Add(plea);
        club.LastRequest = Today;
        Asked(club);
        SendRequest(plea);
        GameParts.Refresh();

        static bool IsStreak(Matter? matter) => matter is { Cause: Cause.Request, Reason: TransferRequestReason.BadStreak };
    }

    // How it goes on

    private static void JudgeRequest(Sections sections, RequestSection part, Plea plea)
    {
        var talk = sections.Talk;
        if (DataPlayers.Get(plea.Speaker) is not { } speaker || !Own(speaker) || IsLongIll(speaker))
        {
            EndRequest(plea);
            return;
        }
        if (plea.Wish != Wish.Starter)
        {
            var change = sections.Change?.List.FindLast(c => c.Done && c.Day >= plea.Day
                && (c.Asked == plea.Id || c.Old == plea.Igl && c.How is How.Without or How.Agreed or How.Broken));
            if (change?.How == How.Lapsed)
            {
                FailRequest(part, plea);
                return;
            }
            if (change != null || !IsOwn(plea.Igl) || HasNewIgl(plea) || plea.Course == Course.Handover && talk?.Agreement?.Asked != plea.Id)
            {
                EndRequest(plea);
                return;
            }
            if (plea.Course == Course.Handover) return;
        }
        if (Today > plea.Until)
        {
            EndRequest(plea);
            return;
        }
        CountOn(sections, part, plea);
        // Backed without an answer. A bet that is won at once costs nothing.
        if (plea is { Course: Course.Backed, Stepped: 0 }) TakeStep(plea);
    }

    /// <summary>Another IGL who doesn't only cover.</summary>
    private static bool HasNewIgl(Plea plea) => Igl(GlobalValues.DataTeam) is { } now && now.Id != plea.Igl && !Covers(Here(Current!), now);

    private static bool IsLongIll(DataPlayer player) => player.PhysicalStatus is { CurrentStatus: PhysicalStatusType.Injured or PhysicalStatusType.Sick } status
        && status.Current?.Duration > LongIllness;

    /// <summary>Adds the series since the last day. The first one without an answer backs the IGL or the five.</summary>
    private static void CountOn(Sections sections, RequestSection part, Plea plea)
    {
        foreach (var series in sections.Facts?.Series.Where(s => s.Day >= plea.From && !plea.Series.Exists(k => k.Id == s.Id)).ToList() ?? new())
        {
            if (plea.Course == Course.Asking) plea.Course = Course.Backed;
            plea.Series.Add(series);
            if (plea.Course == Course.Backed) DecideBet(part, plea);
            else if (plea.Course == Course.Starter)
            {
                var starts = NewStarts(plea);
                if (starts >= RegularStarts) EndRequest(plea);
                else if (starts + StarterSeries - plea.Series.Count < RegularStarts) FailRequest(part, plea);
            }
            if (plea.Course == Course.Over) return;
        }
    }

    /// <summary>The most starts of anybody who wasn't a regular in the bad run.</summary>
    private static int NewStarts(Plea plea) =>
        plea.Series.SelectMany(s => s.Five).Where(id => !plea.Regulars.Contains(id)).GroupBy(id => id).Select(g => g.Count()).DefaultIfEmpty().Max();

    private static void DecideBet(RequestSection part, Plea plea)
    {
        (plea.Wins, plea.Played) = (plea.Series.Count(s => s.Won), plea.Series.Count);
        if (plea.Wins >= plea.Target)
        {
            EndRequest(plea);
            SendThanks(plea);
        }
        else if (plea.Wins + BetSeries - plea.Played < plea.Target) FailRequest(part, plea);
    }

    private static void TakeStep(Plea plea)
    {
        plea.Stepped = Today; // Begun.
        LoseStep(plea.Speaker);
    }

    private static Loss? StepOf(Plea plea) => plea.Stepped > 0 ? StepOn(plea.Speaker, plea.Stepped) : null;

    /// <summary>Without cost. A step that was lost comes back.</summary>
    private static void EndRequest(Plea plea)
    {
        plea.Course = Course.Over;
        if (StepOf(plea) is { } loss)
        {
            GiveStep(loss);
            plea.Returned = loss.ReturnedOn == Today;
        }
        GameParts.Refresh();
    }

    private static void FailRequest(RequestSection part, Plea plea)
    {
        (plea.Failed, plea.Course, plea.Until) = (plea.Course, Course.Owed, Today + NoticeWait);
        if (StepOf(plea) is { } loss) loss.Way = Way.Never;
        ChooseRelease(part, plea);
        GameParts.Refresh();
    }

    private static void TellSpeaker(Plea plea)
    {
        if (DataPlayers.Get(plea.Speaker) is not { } speaker || !Own(speaker) || Today > plea.Until) plea.Course = Course.Over;
        else if (Notify(speaker) is { } notice)
        {
            (plea.Course, plea.Notice, plea.NoticeDay) = (Course.Told, notice.Id, Today);
            GameParts.Refresh(); // Its words are known from here on.
        }
    }

    /// <summary>The notice also ends once they have what they asked for.</summary>
    private static void CheckTold(Plea plea)
    {
        var notice = ToSettle(plea.Speaker, plea.Notice, out var gone);
        if (gone) plea.Course = Course.Over;
        if (notice == null || (plea.Wish == Wish.Starter ? NewStarts(plea) < RegularStarts : !HasNewIgl(plea))) return;
        Receipt(notice, plea.Wish == Wish.Starter ? T("Settled by a new starter.") : T("Settled by another IGL."));
        Close(DataPlayers.Get(plea.Speaker), notice);
        plea.Course = Course.Over;
    }

    /// <summary>A notice of <see cref="Notify"/> while it can still be settled, or null.</summary>
    /// <param name="gone">It is over. Another matter can also hold it up.</param>
    private static Matter? ToSettle(string id, string notice, out bool gone)
    {
        var member = Find(id);
        gone = member?.Open?.Id != notice && member?.Later?.Id != notice;
        return member is { Away: false, Open: { State: Stage.Notice or Stage.Remedy } open } && open.Id == notice && DataPlayers.Get(id) != null ? open : null;
    }

    // The answers

    /// <summary>Whether the letter can still be answered. A series that has started since its day counts as an answer.</summary>
    private static bool CanAnswer(Sections sections, Plea plea) => !Cheats.Loyal && plea.Course == Course.Asking && IsOwn(plea.Speaker)
        && sections.Facts?.Started.Exists(s => s.Day >= plea.From && s.Chance >= 0) != true;

    private static void AnswerRequest(string id, bool back)
    {
        if (CalendarController.Instance is { IsDayInProgress: true }) return;
        Change(book => WithPart(book, RequestName, sections =>
        {
            if (sections.Requests!.Pleas.Find(p => p.Id == id) is not { } plea || !CanAnswer(sections, plea) || !back && plea.Wish != Wish.Starter) return;
            plea.Course = back ? Course.Backed : Course.Starter;
            plea.From = Math.Max(plea.From, Today);
            if (back) TakeStep(plea);
        }));
        EmailCards.Refresh();
        GameParts.Refresh();
    }

    /// <summary>The open request that makes an agreement with this IGL free, or empty.</summary>
    private static string RequestAbout(string igl) => AskPart(RequestName, () => Current!.Sections is { Requests: { } part } sections
        ? part.Pleas.Find(p => p.Wish != Wish.Starter && p.Igl == igl && (p.Course == Course.Handover || CanAnswer(sections, p)))?.Id : null) ?? "";

    private static void HandOver(string id)
    {
        WithPart(Current!, RequestName, sections =>
        {
            if (sections.Requests!.Pleas.Find(p => p.Id == id) is { Course: Course.Asking } plea) plea.Course = Course.Handover;
        });
        EmailCards.QueueRefresh();
    }

    /// <summary>Who asked for an agreed change that never came and still has a notice coming or out, or null.</summary>
    private static DataPlayer? SpeakerOf(Swap change) => change is { How: How.Lapsed, Asked: not "" }
        && AskPart(RequestName, () => Current!.Sections!.Requests!.Pleas.Find(p => p.Id == change.Asked && p.Course is Course.Owed or Course.Told)?.Speaker) is { } id ? DataPlayers.Get(id) : null;

    private static bool RequestBusy(string id) => Current?.Sections?.Requests is { } part
        && (part.Pleas.Exists(p => p.Waits && p.Speaker == id) || part.Exits.Exists(e => e.State == Going.Asking && e.Person == id));
}
