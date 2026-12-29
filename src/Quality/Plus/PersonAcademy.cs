using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

/// <summary>
/// After a poor run of one of the five, the best academy player with the same role asks for a chance. The answer is a trial, a start later on or
/// nothing. Quality never moves or picks anybody: only a real start of an official series counts. The letter is in PersonAcademyMail.
/// </summary>
internal static partial class PersonCharacter
{
    private const string AcademyName = "AcademyChances";

    /// <summary>Owed: the promise was broken, and the notice waits until the writer is free.</summary>
    private enum TryState { Asking, Trial, Later, Owed, Over }
    private enum TryEnd { None, Started, Kept, Refused, Free, Closed, Notice, NoNotice }

    private sealed class Tryout : Question
    {
        public string Id { get; set; } = "";
        /// <summary>The morning it was asked. The letter can be sent again later.</summary>
        public int Day { get; set; }
        public string Writer { get; set; } = "";
        public string Target { get; set; } = "";
        /// <summary>The target's average as it was asked, in hundredths, and from how many starts.</summary>
        public int Rating { get; set; }
        public int Count { get; set; }
        public TryState State { get; set; }
        /// <summary>What was promised, also once it is over.</summary>
        public TryState Promised { get; set; }
        public TryEnd End { get; set; }
        /// <summary>The last day of the present state.</summary>
        public int Until { get; set; }
        /// <summary>The first day whose series count for the promise, and its last day.</summary>
        public int From { get; set; }
        public int Due { get; set; }
        /// <summary>The series that counted, and the writer's starts.</summary>
        public List<string> Series { get; set; } = new();
        public int Starts { get; set; }
        /// <summary>The day of the writer's step, or 0. Written down before the step.</summary>
        public int Stepped { get; set; }
        public bool Returned { get; set; }
        public string Notice { get; set; } = "";
        public int NoticeDay { get; set; }

        internal override void Open() => OpenQuestion(this, () => SendTryout(this));

        internal bool IsPromise => State is TryState.Trial or TryState.Later;

        internal bool Valid(int today) => !string.IsNullOrWhiteSpace(Id) && !string.IsNullOrWhiteSpace(Writer) && !string.IsNullOrWhiteSpace(Target) && Writer != Target
            && Subject != null && Notice != null && Day > 0 && Day <= today && Sent >= 0 && Sent <= today && SentTicks >= 0 && Rating >= 0 && Count >= 0
            && Enum.IsDefined(State) && Enum.IsDefined(Promised) && Enum.IsDefined(End) && (!IsPromise || Promised == State) && Until >= Day && Until <= LastDay
            && From >= 0 && From <= LastDay && Due >= 0 && Due <= LastDay && Starts >= 0 && Stepped >= 0 && Stepped <= today && NoticeDay >= 0 && NoticeDay <= today
            && Series != null && UniqueIds(Series);
    }

    /// <summary>A finished series with the rating of each starter who played all of it, in hundredths. A missing one isn't a poor game.</summary>
    private sealed class FormRow : Unread
    {
        public string Id { get; set; } = "";
        public int Day { get; set; }
        public Dictionary<string, int> Ratings { get; set; } = new();

        internal bool Valid(int today) => !string.IsNullOrWhiteSpace(Id) && Day > 0 && Day <= today && Ratings != null && Ratings.All(r => !string.IsNullOrWhiteSpace(r.Key) && r.Value >= 0);
    }

    private sealed class AcademySection : StepSection
    {
        /// <summary>The one that is looked at right now. It doesn't make its own two players busy.</summary>
        internal Tryout? Checking;

        /// <summary>Only series after this day count for the form.</summary>
        public int Since { get; set; }
        public List<FormRow> Form { get; set; } = new();
        /// <summary>By the id of a series that has started: whether the writer with a promise could have played it.</summary>
        public Dictionary<string, bool> Could { get; set; } = new();
        /// <summary>The day of the last letter, by club and by writer.</summary>
        public Dictionary<string, int> ClubLetters { get; set; } = new();
        public Dictionary<string, int> WriterLetters { get; set; } = new();
        public List<Tryout> Tryouts { get; set; } = new();

        protected override bool Fits(int today) => base.Fits(today) && Since >= 0 && Since <= today && Could != null
            && Form is { Count: <= KeptSeries } && Form.All(f => f?.Valid(today) == true) && UniqueIds(Form.Select(f => f.Id)) && Form.Zip(Form.Skip(1)).All(f => f.First.Day <= f.Second.Day)
            && ClubLetters != null && WriterLetters != null && ClubLetters.Values.Concat(WriterLetters.Values).All(d => d > 0 && d <= today)
            && Tryouts != null && Tryouts.All(t => t?.Valid(today) == true) && UniqueIds(Tryouts.Select(t => t.Id)) && Tryouts.Count(t => t.State != TryState.Over) <= 1;

        internal override void Resume(Passed passed, int days)
        {
            if (passed == Passed.Pause)
            {
                if (days > 0) Rest(days);
                return;
            }
            // A new section is resumed again each morning until it is settled for the first time.
            if (Club != GlobalValues.TeamId || Day != 0 || !PersonSettings.Academy.Value) Rest(0);
            foreach (var row in Tryouts.Where(t => t.State != TryState.Over))
                (row.End, row.State) = (row.State == TryState.Asking ? TryEnd.Closed : TryEnd.Free, TryState.Over);
            if (Club != GlobalValues.TeamId) Tryouts.Clear();
        }

        /// <summary>Days that don't count. Nobody saw the series in between, so the form starts anew.</summary>
        internal void Rest(int days)
        {
            foreach (var row in Tryouts.Where(t => t.State != TryState.Over))
            {
                row.Until += days;
                if (row.IsPromise) row.Due += days;
            }
            (Since, Form, Could) = (Today, new(), new());
        }
    }

    /// <summary>Off, only this part rests. The cheat for loyal players rests it too.</summary>
    private static bool AcademyActive => PersonSettings.Academy.Value && !Cheats.Loyal;

    private static void SettleAcademy(Sections sections)
    {
        var part = sections.Academy!;
        if (!AcademyActive)
        {
            foreach (var loss in part.Steps.Where(l => l.HeldUntil >= Today - 1)) loss.HeldUntil++;
            part.Rest(1);
            return;
        }
        foreach (var gone in part.Could.Keys.Where(id => sections.Facts?.Started.Exists(s => s.Id == id) != true).ToList()) part.Could.Remove(gone);
        if (part.Tryouts.Find(t => t.State != TryState.Over) is { } live) JudgeTryout(sections, part, live);
        else StartTryout(part);
        part.Tryouts.RemoveAll(t => t.State == TryState.Over && !Recent(t.Day, Year) && !IsNoticeOpen(t));
        foreach (var writer in part.WriterLetters.Where(w => !Recent(w.Value, Year)).Select(w => w.Key).ToList()) part.WriterLetters.Remove(writer);

        static bool IsNoticeOpen(Tryout row) => row.Notice != "" && Find(row.Writer) is { } member && (member.Open?.Id == row.Notice || member.Later?.Id == row.Notice);
    }

    // The series

    /// <summary>Whether the writer could play a series is known as it starts. The next morning can heal or injure somebody.</summary>
    private static void NoteStart(AcademySection part, DataMatch match)
    {
        if (!AcademyActive || part.Tryouts.Find(t => t.IsPromise) is not { } row || DataPlayers.Get(row.Writer) is not { } writer) return;
        var well = writer.PhysicalStatus is not { CurrentStatus: not (PhysicalStatusType.Active or PhysicalStatusType.OnEvent) };
        var team = GlobalValues.DataTeam;
        part.Could.TryAdd(match.Id, well && (writer.TeamId == team.Id || team.GetAcademyTeam() is { } academy && !IsLanHolding(team, academy)));
    }

    /// <summary>A finished series, once, from the day's own count.</summary>
    private static void CountTryout(AcademySection part, Series series, DataMatch match)
    {
        if (!AcademyActive) return;
        // One that ends late can be older than the last one here.
        if (series.Day > part.Since && !part.Form.Exists(f => f.Id == series.Id))
            part.Form = part.Form.Append(new() { Id = series.Id, Day = series.Day, Ratings = RatingsIn(match, series.Five) }).OrderBy(f => f.Day).TakeLast(KeptSeries).ToList();

        var could = part.Could.Remove(series.Id, out var able) && able;
        if (part.Tryouts.Find(t => t.State == TryState.Asking || t.IsPromise) is not { } row || row.Series.Contains(series.Id)) return;
        var started = series.Five.Contains(row.Writer);
        if (row.State == TryState.Asking ? !started || series.Day < row.Day : series.Day < row.From || Outcome(row) != null || !started && !could) return;
        row.Series.Add(series.Id);
        if (started) row.Starts++;
    }

    /// <summary>Quality's own rating, whatever the display shows, over all maps of the series. Whoever misses a map or a record is left out.</summary>
    private static Dictionary<string, int> RatingsIn(DataMatch match, List<string> five)
    {
        var ratings = new Dictionary<string, int>();
        try
        {
            var maps = match.MapStats.Snapshot();
            foreach (var id in five)
            {
                var sum = new PlayerStats();
                var complete = maps.Count > 0;
                foreach (var map in maps)
                {
                    if (map?._playerStats is { } all && all.TryGetValue(id, out var record) && record != null && map.GetPlayerTeam(id) == GlobalValues.TeamId
                        && PlayerStats.Of(record) is { Rounds: > 0 } played) sum += played;
                    else complete = false;
                }
                if (complete && double.IsFinite(sum.Rating)) ratings[id] = (int)Math.Floor(sum.Rating * 100 + .5);
            }
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not read the ratings of a series. It counts for nobody whose rating is missing. {e}"); }
        return ratings;
    }

    // When one starts

    private sealed record PoorRun(string Target, int Rating, int Starts);

    /// <summary>Who of today's five is clearly last over the last ten series, or null. There is never a second choice.</summary>
    private static PoorRun? FindRun(AcademySection part)
    {
        var five = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().Select(p => p.Id).Distinct().ToList();
        if (part.Form.Count < KeptSeries || five.Count != 5) return null;
        var form = new List<PoorRun>();
        foreach (var id in five)
        {
            var rated = part.Form.Where(f => f.Ratings.ContainsKey(id)).Select(f => f.Ratings[id]).ToList();
            if (rated.Count < FormStarts) return null;
            form.Add(new(id, (2 * rated.Sum() + rated.Count) / (2 * rated.Count), rated.Count)); // Half a hundredth goes up.
        }
        form = form.OrderBy(f => f.Rating).ToList();
        var last = form[0];
        return last.Rating < PoorRating && form[1].Rating - last.Rating >= PoorGap && IsPoor(part.Form[^1]) && part.Form.Count(IsPoor) >= PoorSeries ? last : null;

        bool IsPoor(FormRow row) => row.Ratings.TryGetValue(last.Target, out var rating) && rating < PoorRating;
    }

    private static void StartTryout(AcademySection part)
    {
        var (club, team) = (Here(Current!), GlobalValues.DataTeam);
        var before = part.ClubLetters.GetValueOrDefault(team.Id);
        if (Recent(before, HalfYear) || !MayAsk(club) || FindRun(part) is not { } run
            || part.Form[0].Day <= before || Today - part.Form[0].Day > FormDays || Today - part.Form[^1].Day > Week) return;
        if (team.GetAcademyTeam() is not { IsAcademy: true } academy || DataPlayers.Get(run.Target) is not { } target || !CanPlay(target) || !MayBeNamed(target, team.Id)) return;
        // Only the best one writes. If that one has written already, nobody does.
        var writer = academy.GetAllPlayers().Snapshot().Where(p => p != null && PlaysLike(p, target) && float.IsFinite(p.Rating)
                && p.PhysicalStatus is not { CurrentStatus: not PhysicalStatusType.Active } && MayBeNamed(p, academy.Id))
            .OrderByDescending(p => p.Rating).ThenBy(p => p.Id, StringComparer.Ordinal).FirstOrDefault();
        if (writer == null || Recent(part.WriterLetters.GetValueOrDefault(writer.Id), Year) || WhyNotPromote(writer) != null) return;

        var row = new Tryout
        {
            Id = $"{team.Id}-{Today}-{writer.Id}-{target.Id}", Day = Today, Writer = writer.Id, Target = target.Id, Rating = run.Rating, Count = run.Starts, Until = Today + ReplyDays
        };
        part.Tryouts.Add(row);
        part.ClubLetters[team.Id] = part.WriterLetters[writer.Id] = Today;
        Asked(club);
        SendTryout(row);
        GameParts.Refresh();
    }

    private static bool PlaysLike(DataPlayer writer, DataPlayer target) => !writer.IsIGL && !target.IsIGL && writer.MainRole == target.MainRole
        && RatingEngine.ResolveRole(target) is not (RatingEngine.EffectiveRole.None or RatingEngine.EffectiveRole.IGL) and var role && RatingEngine.ResolveRole(writer) == role;

    /// <summary>Whether a letter between two players may name this one: under contract with that team of yours, and nothing else is open about them.</summary>
    /// <param name="asked">The letter is out already. Setting somebody to neutral after that changes nothing about it.</param>
    private static bool MayBeNamed(DataPlayer player, string team, bool asked = false)
    {
        var id = player.Id;
        var club = Here(Current!);
        return !player.Retired && !player.WillRetire && player.TeamId == team && player.Contract is { IsContract: true, TypeContract: TypeContract.FULLTIME }
            && Has(id) && (asked || !Neutral(id)) && !Refuses(id) && !Busy(id) && !Tied(id) && Named(id) == null && Find(id) is not ({ Open: not null } or { Later: not null })
            && club.Lead?.Id != id && !(player.IsIGL && Covers(club, player)) && !AskPart(RequestName, () => IsInRequest(id))
            && !DataTalks.Promises.Snapshot().Any(p => p.AuthorId == id && p.FinishDate.Ticks >= Date(Today).Ticks);
    }

    private static bool IsInRequest(string id) => Current!.Sections!.Requests is { } part
        && (part.Pleas.Exists(p => p.Waits && (p.Speaker == id || p.Igl == id || p.Next == id) || p.Course == Course.Owed && p.Speaker == id)
            || part.Exits.Exists(e => e.Waits && e.Person == id));

    /// <summary>Why the writer can't come up to the main team now, or null. The game asks the same before it moves somebody.</summary>
    private static string? WhyNotPromote(DataPlayer writer)
    {
        var team = GlobalValues.DataTeam;
        if (writer.TeamId == team.Id) return null;
        if (!HasSeat(team)) return T("There is no room in the first team.");
        return team.GetAcademyTeam() is { } academy && IsLanHolding(team, academy) ? T("A LAN event is holding up the move.") : null;
    }

    // How it goes on

    /// <summary>Whether what the letter says still holds.</summary>
    private static bool Stands(AcademySection part, Tryout row)
    {
        if (DataPlayers.Get(row.Writer) is not { } writer || DataPlayers.Get(row.Target) is not { } target || !Starts(target)) return false;
        var team = GlobalValues.DataTeam;
        if (writer.TeamId != team.Id && writer.TeamId != team.GetAcademyTeam()?.Id) return false;
        part.Checking = row;
        try
        {
            // After a pause the run stays as it was until ten new series say more.
            return PlaysLike(writer, target) && !IsLongIll(writer) && !IsLongIll(target) && MayBeNamed(writer, writer.TeamId, asked: true) && MayBeNamed(target, team.Id, asked: true)
                && (part.Form.Count < KeptSeries || FindRun(part)?.Target == row.Target);
        }
        finally { part.Checking = null; }
    }

    private static bool HasStarted(Sections sections, Tryout row) => row.Starts > 0 || sections.Facts?.Started.Exists(s => s.Day >= row.Day && s.Five.Contains(row.Writer)) == true;

    /// <summary>True once the promise is kept, false once it can't be any more, null while it is open.</summary>
    private static bool? Outcome(Tryout row)
    {
        if (row.Starts >= (row.State == TryState.Later ? 1 : TrialStarts)) return true;
        return row.State == TryState.Trial && row.Starts + TrialSeries - row.Series.Count < TrialStarts ? false : null;
    }

    /// <summary>In the main team or the academy, and not out for long.</summary>
    private static bool IsStillHere(string id) => DataPlayers.Get(id) is { } player && IsWith(player) && !IsLongIll(player);

    private static void JudgeTryout(Sections sections, AcademySection part, Tryout row)
    {
        if (row.State == TryState.Asking)
        {
            if (HasStarted(sections, row)) EndTryout(row, TryEnd.Started);
            else if (!Stands(part, row)) EndTryout(row, TryEnd.Closed);
            else if (Today > row.Until)
            {
                if (WhyNotPromote(DataPlayers.Get(row.Writer)) != null) EndTryout(row, TryEnd.Closed); // You couldn't have promised anything.
                else Refuse(row);
            }
        }
        else if (row.IsPromise)
        {
            var kept = Outcome(row);
            if (kept == true) EndTryout(row, TryEnd.Kept);
            else if (!IsStillHere(row.Writer)) EndTryout(row, TryEnd.Free);
            else if (kept == false || row.State == TryState.Later && Today > row.Until && row.Series.Count > 0)
            {
                (row.State, row.Until) = (TryState.Owed, Today + NoticeWait);
                if (StepOf(row) is { } loss) loss.Way = Way.Never;
                GameParts.Refresh();
            }
            else if (Today > row.Until) EndTryout(row, TryEnd.Free); // Too few series to judge it.
        }
        if (row.State != TryState.Owed) return;
        if (!IsStillHere(row.Writer)) EndTryout(row, TryEnd.Free);
        else if (Today > row.Until) EndTryout(row, TryEnd.NoNotice);
        else if (Notify(DataPlayers.Get(row.Writer)) is { } notice)
        {
            // From here on it is an ordinary notice.
            (row.Notice, row.NoticeDay) = (notice.Id, Today);
            EndTryout(row, TryEnd.Notice);
        }
    }

    private static Loss? StepOf(Tryout row) => row.Stepped > 0 ? StepOn(row.Writer, row.Stepped) : null;

    /// <summary>A step that can still come back does.</summary>
    private static void EndTryout(Tryout row, TryEnd end)
    {
        (row.State, row.End) = (TryState.Over, end);
        if (StepOf(row) is { Returned: false, Way: not Way.Never } loss)
        {
            GiveStep(loss);
            row.Returned = loss.ReturnedOn == Today;
        }
        GameParts.Refresh();
    }

    private static void Refuse(Tryout row)
    {
        (row.State, row.End, row.Stepped) = (TryState.Over, TryEnd.Refused, Today); // Begun.
        if (LoseStep(row.Writer) is { } loss) loss.Way = Way.Never;
        GameParts.Refresh();
    }

    // The answers

    private static bool CanAnswer(Tryout row) => AcademyActive && row.State == TryState.Asking && Today <= row.Until && DataPlayers.Get(row.Writer) is { } writer && Ours(writer);

    /// <param name="answer">Trial or Later. Over promises nothing.</param>
    private static void AnswerTryout(string id, TryState answer)
    {
        if (CalendarController.Instance is { IsDayInProgress: true }) return;
        Change(book => WithPart(book, AcademyName, sections =>
        {
            var part = sections.Academy!;
            if (part.Tryouts.Find(t => t.Id == id) is not { } row || !CanAnswer(row)) return;
            // The squad can have changed since this morning.
            if (HasStarted(sections, row)) EndTryout(row, TryEnd.Started);
            else if (!Stands(part, row)) EndTryout(row, TryEnd.Closed);
            else if (answer == TryState.Over) Refuse(row);
            else if (answer is TryState.Trial or TryState.Later && WhyNotPromote(DataPlayers.Get(row.Writer)) == null)
            {
                var due = Today + (answer == TryState.Trial ? AgreementDays : StartDays);
                (row.State, row.Promised, row.From, row.Due, row.Until) = (answer, answer, Today + 1, due, due);
                if (answer == TryState.Trial) return;
                row.Stepped = Today; // Begun.
                LoseStep(row.Writer);
            }
        }));
        EmailCards.Refresh();
        GameParts.Refresh();
    }

    // What the other parts ask

    /// <summary>Both players while it asks, and only the writer during a promise.</summary>
    private static bool AcademyBusy(string id) => AcademyActive && Current?.Sections?.Academy is { } part
        && part.Tryouts.Exists(t => t != part.Checking && (t.Writer == id && (t.State == TryState.Asking || t.IsPromise) || t.Target == id && t.State == TryState.Asking));
}
