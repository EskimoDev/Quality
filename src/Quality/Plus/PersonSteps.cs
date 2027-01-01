using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

internal static partial class PersonCharacter
{
    private abstract class PartSection : Section
    {
        protected override bool Fits(int today) => Day > 0 && !string.IsNullOrWhiteSpace(Club);
        internal abstract void Resume(Passed passed, int days);
    }

    private static PartSection? PartOf(Sections sections, string name) => name switch
    {
        DuoName => sections.Duos,
        RequestName => sections.Requests,
        MoveName => sections.Moves,
        AcademyName => sections.Academy,
        RivalName => sections.Rivals,
        _ => null
    };

    // Serialize only this part. If even that fails, leave the last readable copy alone.
    private static void KeepPart(Book book, string name, PartSection part)
    {
        try
        {
            if (part.Day > 0) book.Other[name] = JsonSerializer.SerializeToElement(part, part.GetType());
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not keep {name} in the characters' file. {e}"); }
    }

    private static void WithPart(Book book, string name, Action<Sections> run)
    {
        if (book.Sections is not { } sections || PartOf(sections, name) is not { } part) return;
        var before = sections.Running;
        sections.Running = part;
        try { run(sections); }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"{name} rests until the career is opened again. {e}");
            KeepPart(book, name, part);
            switch (name)
            {
                case DuoName: sections.Duos = null; break;
                case RequestName: sections.Requests = null; break;
                case MoveName: sections.Moves = null; break;
                case AcademyName: sections.Academy = null; break;
                case RivalName: sections.Rivals = null; break;
            }
        }
        finally { sections.Running = before; }
    }

    // A question about another part must also fail in the part that answers it.
    private static T AskPart<T>(string name, Func<T> read)
    {
        var result = default(T)!;
        if (Current is { } book) WithPart(book, name, _ => result = read());
        return result;
    }

    private static void ResumePart(Book book, string name) => WithPart(book, name, sections =>
    {
        var part = sections.Running!;
        var here = GlobalValues.TeamId;
        var passed = part.Club == here ? Since(book, part) : Passed.Gap;
        if (passed is not (Passed.Pause or Passed.Gap)) return;
        var days = part.Day == 0 ? 0 : Today - part.Day;
        if (part is StepSection steps)
        {
            if (passed == Passed.Gap)
            {
                // A gap ends bets and matters without cost, so at the same club what they took comes back first.
                if (part.Club == here) GiveBack(book, steps);
                steps.Steps.Clear();
            }
            else foreach (var loss in steps.Steps.Where(l => l.HeldUntil >= part.Day)) loss.HeldUntil += days;
        }
        part.Resume(passed, days);
        part.Club = here;
        // A missing part can use the existing facts on its first morning.
        if (part.Day != 0) part.Day = Today;
    });

    private static void GiveBack(Book book, StepSection steps)
    {
        // A book that is being opened isn't the current one yet, and GiveStep asks that one.
        var open = _open;
        _open = book;
        try { foreach (var loss in steps.Steps.Where(l => l.Way == Way.Letter).ToList()) GiveStep(loss); }
        finally { _open = open; }
    }

    private static void SettlePart(Book book, string name, Action<Sections> settle) => WithPart(book, name, sections =>
    {
        var part = sections.Running!;
        if (part.Day == Today) return;
        part.Day = Today;
        if (part is StepSection steps)
            steps.Steps.RemoveAll(l => l.Day < Today && (l.Returned || l.Lost == 0 || l.Way == Way.Never && l.HeldUntil < Today));
        settle(sections);
    });

    // Only the owning section keeps the loss. A letter or bet can refer to it by player and day.
    private sealed class StepLoss : Loss
    {
        public int Day { get; set; }
        public bool Done { get; set; }
    }

    private abstract class StepSection : PartSection
    {
        public List<StepLoss> Steps { get; set; } = new();
        public Dictionary<string, int>? History { get; set; }

        protected override bool Fits(int today) => base.Fits(today) && History?.Values.All(n => n >= 0) != false && Steps != null
            && Steps.All(l => l != null && !string.IsNullOrWhiteSpace(l.Id) && l.Day > 0 && l.Day <= today && l.Valid(today)
                && l.Steps == OneStep && l.Tried == OneStep && l.After >= MoraleFloor && l.Lost <= OneStep
                && (l.Lost == 0 ? l.HeldUntil == 0 : l.HeldUntil >= l.Day && l.HeldUntil <= today + HoldDays))
            && Steps.Select(l => (l.Id, l.Day)).Distinct().Count() == Steps.Count;
    }

    // The game can have saved the results of a later click or settlement on the same day.
    // Count only changes since our copy, as normal conversations use these reasons too.
    private static Dictionary<string, int> StepHistory()
    {
        var history = new Dictionary<string, int>();
        foreach (var player in GlobalValues.DataTeam.GetAllPlayersAndAcademy().Snapshot())
        {
            if (StepsToday(player, MentalChangeReason.NegativeDialog, false) is > 0 and var down) history["-" + player.Id] = down;
            if (StepsToday(player, MentalChangeReason.PromiseFulfilled) is > 0 and var up) history["+" + player.Id] = up;
        }
        return history;
    }

    private static void KeepStepHistory(Book book, Sections sections)
    {
        if (book.Paused || !StepParts(sections).Any()) return;
        Dictionary<string, int>? history = null;
        try
        {
            history = StepHistory();
            // A fall missing from our file still has to count if this morning is saved and opened again.
            if (sections.CheckedDay == Today)
                foreach (var key in sections.Shifted) history.Remove(key);
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"Could not count morale steps before saving. {e}"); }
        foreach (var part in StepParts(sections)) part.History = history;
    }

    private static void CheckSteps(Book book, Sections sections)
    {
        foreach (var loss in StepsOf(sections).Where(l => !l.Done))
            Plugin.Logger.LogWarning($"A morale step on {Date(loss.Day):yyyy-MM-dd} was only half settled. It is left as it is.");
        if (book.Saved != Today || book.Paused || !StepParts(sections).Any()) return;
        sections.CheckedDay = Today;
        try
        {
            foreach (var (key, count) in StepHistory())
                if (count > StepParts(sections).Max(p => p.History?.GetValueOrDefault(key) ?? 0))
                {
                    sections.Shifted.Add(key);
                    if (key[0] == '-') sections.Fell.Add(key[1..]);
                }
        }
        catch (Exception e)
        {
            sections.Fell.Clear();
            Plugin.Logger.LogError($"Could not check today's morale steps. No more today. {e}");
            sections.Shifted.Add("*");
        }
    }

    private static bool AlreadyShifted(Sections sections, DataPlayer player, bool up) => sections.CheckedDay == Today
        && (sections.Shifted.Contains("*") || sections.Shifted.Contains((up ? "+" : "-") + player.Id));

    /// <summary>The parts that can take a step of morale and don't rest after an error.</summary>
    private static IEnumerable<StepSection> StepParts(Sections sections) => new StepSection?[] { sections.Requests, sections.Duos, sections.Rivals, sections.Academy }.OfType<StepSection>();

    private static IEnumerable<StepLoss> StepsOf(Sections sections) => StepParts(sections).SelectMany(p => p.Steps);

    private static Loss? StepOn(string id, int day) => Current?.Sections?.Running is StepSection part
        ? part.Steps.Find(l => l.Id == id && l.Day == day && l.Done && l.Lost > 0) : null;

    private static Loss? LoseStep(string id)
    {
        if (Cheats.Loyal || Current?.Sections is not { Running: StepSection part } sections
            || DataPlayers.Get(id) is not { } player || !Ours(player)
            || StepsOf(sections).Any(l => l.Id == id && l.Day == Today) || LostAsIgl(sections, id)) return null;
        if (FoundStep(sections, player) is { } found)
        {
            part.Steps.Add(found);
            return found;
        }
        if (Mood(player) <= MoraleFloor || AlreadyShifted(sections, player, false)) return null;
        // Even if this part fails after the roll, the other part cannot try again today.
        if (sections.CheckedDay != Today)
        {
            sections.CheckedDay = Today;
            sections.Shifted.Clear();
            sections.Fell.Clear();
        }
        sections.Shifted.Add("-" + id);
        var before = Mood(player);
        var loss = new StepLoss { Day = Today, Id = id, Way = Way.Letter, Steps = OneStep, Tried = OneStep, Before = before, After = before };
        part.Steps.Add(loss); // Begun, even if the game spares them.
        player.ApplyMentalShift(-OneStep, MentalChangeReason.NegativeDialog);
        loss.After = Mood(player);
        if (loss.Lost > 0) loss.HeldUntil = Today + HoldDays;
        loss.Done = true;
        return loss.Lost > 0 ? loss : null;
    }

    /// <summary>A change of IGL on request has its one step this morning too, and only two won series bring that one back.</summary>
    private static bool LostAsIgl(Sections sections, string id) =>
        sections.Change?.List.Exists(c => c.Asked != "" && c.Day == Today - 1 && c.Losses.Exists(l => l.Id == id && l.Tried > 0)) == true;

    /// <summary>The same step from the game's save, if our file is from before it. It isn't taken again, but it can come back and holds like any other.</summary>
    private static StepLoss? FoundStep(Sections sections, DataPlayer player)
    {
        if (sections.CheckedDay != Today || !sections.Fell.Remove(player.Id)) return null;
        var after = (int)player.MentalStatus._history.Snapshot().Last(c => c.Reason == MentalChangeReason.NegativeDialog && !c.IsRising && c.Date.Date.Ticks == Date(Today).Ticks).Status;
        return after < MoraleFloor ? null : new()
        {
            Day = Today, Id = player.Id, Way = Way.Letter, Steps = OneStep, Tried = OneStep, Before = after + OneStep, After = after, HeldUntil = Today + HoldDays, Done = true
        };
    }

    private static bool Ours(DataPlayer player) => !player.Retired && Has(player.Id) && DataTeam.IsOwnedByUser(player.TeamId ?? "");

    private static void GiveStep(Loss loss)
    {
        if (Cheats.Loyal || Current?.Sections is not { } sections || loss is not StepLoss { Done: true, Returned: false, Way: not Way.Never } step
            || !StepsOf(sections).Contains(step) || loss.Lost <= 0) return;
        loss.Returned = true;
        if (DataPlayers.Get(loss.Id) is not { } player || !Ours(player) || Mood(player) >= loss.Before
            || AlreadyShifted(sections, player, true)) return;
        loss.ReturnedOn = Today;
        player.ApplyMentalShift(OneStep, MentalChangeReason.PromiseFulfilled);
        // A step lost after this one was measured from below it. Without this it would never come back.
        foreach (var later in StepsOf(sections).Where(l => l.Id == step.Id && l.Day > step.Day && !l.Returned && l.Before < step.Before))
            (later.Before, later.After) = (later.Before + OneStep, later.After + OneStep);
    }

    internal static bool BusyWithPlayer(string id) { lock (Gate) return Current != null && Busy(id); }

    private static bool Busy(string id)
    {
        var sections = Current?.Sections;
        return Find(id)?.Open is { State: not Stage.Waiting }
            || sections?.Talk?.Agreement is { } deal && (deal.Old == id || deal.New == id)
            || sections?.Change?.List.Exists(c => c.Done && c.Old == id && c.Letter == Reply.Open && Today <= c.Until) == true
            || BreakWith(id) is { Answer: "" } broke && CanPrice(broke)
            || AskPart(DuoName, () => DuoBusy(id))
            || AskPart(RequestName, () => RequestBusy(id))
            || AskPart(MoveName, () => MoveBusy(id))
            || AskPart(AcademyName, () => AcademyBusy(id))
            || AskPart(RivalName, () => RivalBusy(id));
    }

    private static bool MayAsk(Club club) => Current != null && !Cheats.Loyal && Today - club.LastNotice >= Week && !AskPart(DuoName, DuoLetterDue);
    private static void Asked(Club club) => club.LastNotice = Today;

    private static Matter? Notify(DataPlayer player)
    {
        if (Current is not { } book || !Ours(player) || Busy(player.Id)) return null;
        var club = Here(book);
        if (!MayAsk(club)) return null;
        var member = club.For(player.Id);
        if (member.Open != null && member.Later != null) return null;
        member.Later ??= member.Open;
        var notice = member.Open = NewMatter(Cause.Bench);
        Begin(player, notice);
        return notice;
    }

    private static (string Event, string Happened)? OwnNotice(Matter matter)
    {
        if (matter is not { Cause: Cause.Bench, Maps: 0 }) return null;
        if (AskPart(RequestName, () => RequestNotice(matter)) is { } request) return request;
        if (AskPart(DuoName, () => DuoNotice(matter)) is { } duo) return duo;
        if (AskPart(AcademyName, () => AcademyNotice(matter)) is { } academy) return academy;
        if (AskPart(RivalName, () => RivalNotice(matter)) is { } rival) return rival;
        var plain = T("Something to settle");
        return (plain, plain);
    }
}
