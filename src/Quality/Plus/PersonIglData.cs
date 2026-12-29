using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

/// <summary>
/// What is saved about IGL changes. Four sections of the characters' file, each checked alone: a damaged or newer one rests unchanged and the others
/// go on. An older Quality keeps them unread.
/// </summary>
internal static partial class PersonCharacter
{
    private const string TalkName = "IglTalk", BreakName = "IglBreak", ChangeName = "IglSwitch", FactName = "IglFacts";
    private const int SectionVersion = 1;

    internal enum How { Without, Agreed, Broken, Lapsed, HandedBack, Return }
    internal enum Part { Old, New, Watcher }
    internal enum Reply { None, Open, Paid, RoleBack, Over }
    /// <summary>What brings one lost step back.</summary>
    private enum Way { Never, Wins, Letter }

    /// <summary>Keeps what a later version has added.</summary>
    private abstract class Unread
    {
        [JsonExtensionData] public Dictionary<string, JsonElement>? Other { get; set; }
    }

    /// <summary>Something a letter asks about.</summary>
    private abstract class Asking : Unread
    {
        /// <summary>"Not now" or an agreed price, or empty while it asks. The other answers to a change are in <see cref="Swap.Letter"/>.</summary>
        public string Answer { get; set; } = "";
        /// <summary>Whether a day has ended or a skip has stopped since the letter came. After that the letter opens by itself when it stops a skip.</summary>
        public bool Told { get; set; }
    }

    private abstract class Section : Unread
    {
        public int Version { get; set; } = SectionVersion;
        /// <summary>The club it is about. A break follows the manager instead.</summary>
        public string Club { get; set; } = "";
        /// <summary>The day it was last counted, or 0 for one that has to start.</summary>
        public int Day { get; set; }

        internal bool Valid(int today) => Club != null && Day >= 0 && Day <= today && Fits(today);
        protected abstract bool Fits(int today);
    }

    private sealed class Accord : Unread
    {
        public string Id { get; set; } = "";
        public string Old { get; set; } = "";
        public string New { get; set; } = "";
        public int OldVoice { get; set; }
        public int NewVoice { get; set; }
        /// <summary>The IGL of that day only covered.</summary>
        public bool Covered { get; set; }
        public int Made { get; set; }
        public int From { get; set; }
        public int Until { get; set; }
        public int Fee { get; set; }
        /// <summary>The request after bad results that made it free, or empty.</summary>
        public string Asked { get; set; } = "";
        /// <summary>The reminder on the first day, once it is sent, and whether a skip still has to stop for it.</summary>
        public string Subject { get; set; } = "";
        public long SentTicks { get; set; }
        public bool Stop { get; set; }

        internal bool Valid(int today) => !string.IsNullOrWhiteSpace(Id) && !string.IsNullOrWhiteSpace(Old) && !string.IsNullOrWhiteSpace(New) && Old != New && Subject != null && Asked != null
            && IsVoice(OldVoice) && IsVoice(NewVoice) && Made > 0 && Made <= today && From > Made && Until >= From && Until <= LastDay && Fee >= 0;
    }

    /// <summary>What counts from the evening of a day. It is written down as the day ends, as the next one can heal or injure somebody before the change is judged.</summary>
    private sealed class Evening : Unread
    {
        public int Day { get; set; }
        public string Igl { get; set; } = "";
        /// <summary>Whether you gave them the role, whether that is a change to judge, and whether the settled IGL could play and no buyout benched them.</summary>
        public bool Chosen { get; set; }
        public bool Switch { get; set; }
        public bool Fit { get; set; }
        /// <summary>The agreement that held, or empty.</summary>
        public string Deal { get; set; } = "";
        public List<string> Five { get; set; } = new();

        internal bool Valid(int today) => Day > 0 && Day <= today && Igl != null && Deal != null && Five != null && UniqueIds(Five);
    }

    private sealed class TalkSection : Section
    {
        /// <summary>The settled IGL, since when, and whether they only cover.</summary>
        public string Igl { get; set; } = "";
        public int Since { get; set; }
        public bool Cover { get; set; }
        /// <summary>The settled IGL from before you took them out of the five, while the game's choice leads, or empty.</summary>
        public string Benched { get; set; } = "";
        public bool BenchedCover { get; set; }
        public Accord? Agreement { get; set; }
        /// <summary>Agreements replaced by one with somebody else. They end with the day.</summary>
        public List<Accord> Dropped { get; set; } = new();
        public Evening? Evening { get; set; }

        protected override bool Fits(int today) => Igl != null && Since >= 0 && Since <= today && Benched != null && Agreement?.Valid(today) != false && Evening?.Valid(today) != false
            && Dropped != null && Dropped.All(d => d?.Valid(today) == true);
    }

    private sealed class Broke : Asking
    {
        public string Person { get; set; } = "";
        public int Day { get; set; }
        public bool Lasting { get; set; }
        /// <summary>The last day of the 12 months. Also there for a lasting one, as the setting can make it one of 12 months.</summary>
        public int End { get; set; }
        /// <summary>When the wish to leave started here ends, or 0.</summary>
        public long Wish { get; set; }
        /// <summary>An agreed price and the club it was agreed at. It ends when they leave.</summary>
        public int Price { get; set; }
        public int PriceUntil { get; set; }
        public string PriceClub { get; set; } = "";
        public long? Joined { get; set; }
        public string Accepted { get; set; } = "";
        /// <summary>What was agreed: the first day, if you didn't wait for it, or who should have followed.</summary>
        public int From { get; set; }
        public string Agreed { get; set; } = "";
        /// <summary>The letter about it, once it is sent.</summary>
        public string Subject { get; set; } = "";
        public long SentTicks { get; set; }

        internal bool Valid(int counted) => From >= 0 && From <= LastDay && Agreed != null && Subject != null && Answer != null && Day > 0 && Day <= counted && Wish >= 0
            && End >= Anniversary(Day) && End <= Anniversary(counted) && End < LastDay
            && Price >= 0 && PriceClub != null && Accepted != null && (Price == 0 ? PriceUntil == 0 :
                PriceUntil >= Day + AgreementDays && PriceUntil <= counted + AgreementDays && PriceUntil < LastDay);
    }

    private sealed class BreakSection : Section
    {
        public List<Broke> List { get; set; } = new();
        protected override bool Fits(int today) => List != null && List.All(b => b?.Valid(Day) == true) && UniqueIds(List.Select(b => b.Person));
    }

    private class Loss : Unread
    {
        public string Id { get; set; } = "";
        public Part Part { get; set; }
        /// <summary>The Voice it was judged by. A later change can't rewrite it.</summary>
        public int Voice { get; set; }
        /// <summary>What it costs, and what is left of that above the floor.</summary>
        public int Steps { get; set; }
        public int Tried { get; set; }
        public int Before { get; set; }
        public int After { get; set; }
        public Way Way { get; set; }
        public bool Returned { get; set; }
        /// <summary>The day the step was given back, or 0 if there was nothing to give.</summary>
        public int ReturnedOn { get; set; }
        /// <summary>The last day the game's own recovery may not lift them above After, or 0 if nothing was lost.</summary>
        public int HeldUntil { get; set; }

        internal int Lost => Before - After;
        internal bool Valid(int today) => Enum.IsDefined(Part) && Enum.IsDefined(Way) && IsVoice(Voice) && Steps is >= 0 and <= ThreeSteps
            && Tried >= 0 && Tried <= Steps && After >= 0 && After <= Before && Enum.IsDefined((MentalStatusType)Before) && ReturnedOn >= 0 && ReturnedOn <= today
            && HeldUntil >= 0 && (HeldUntil == 0 || Lost > 0);
    }

    private sealed class Swap : Asking
    {
        public string Id { get; set; } = "";
        public int Day { get; set; }
        public string Old { get; set; } = "";
        public string New { get; set; } = "";
        public How How { get; set; }
        public bool Covered { get; set; }
        /// <summary>As in the agreement.</summary>
        public string Asked { get; set; } = "";
        public int Fee { get; set; }
        public bool Booked { get; set; }
        /// <summary>The last day for the way back.</summary>
        public int Until { get; set; }
        public int Wins { get; set; }
        public Reply Letter { get; set; }
        /// <summary>The letter, once it is sent.</summary>
        public string Subject { get; set; } = "";
        public long SentTicks { get; set; }
        /// <summary>The first day the new IGL had agreed to, if you didn't wait for it.</summary>
        public int AgreedFrom { get; set; }
        /// <summary>Whether the list was open, and whether a skip still has to stop for it.</summary>
        public bool Shown { get; set; }
        public bool Stop { get; set; }
        /// <summary>False from before the first step of morale until after the last. Found so in a file, nothing more is done for it.</summary>
        public bool Done { get; set; }
        public List<Loss> Losses { get; set; } = new();

        internal bool Valid(int today) => Day > 0 && Day <= today && !string.IsNullOrWhiteSpace(Old) && !string.IsNullOrWhiteSpace(New) && Old != New && Enum.IsDefined(How)
            && Enum.IsDefined(Letter) && Subject != null && Answer != null && Asked != null && AgreedFrom >= 0 && AgreedFrom <= LastDay && Fee >= 0 && Until >= Day && Until <= today + 1 + ReturnDays && Wins >= 0 && Losses != null
            && Losses.All(l => l?.Valid(today) == true && l.HeldUntil <= Until - ReturnDays + HeldFor(l)) && UniqueIds(Losses.Select(l => l.Id));

        /// <summary>Days of the hold, counted like the way back.</summary>
        internal int HeldFor(Loss loss) => How == How.Broken && loss.Part == Part.Old && loss.Steps == ThreeSteps ? LongHoldDays : HoldDays;
    }

    private sealed class ChangeSection : Section
    {
        internal bool CheckingSave, Warned;
        /// <summary>Falls already in the game when it saved the new day before we settled yesterday.</summary>
        public Dictionary<string, int>? Falls { get; set; }
        /// <summary>The day they were counted. An older Quality keeps them unchanged, so another day's count says nothing.</summary>
        public int FallsDay { get; set; }
        public List<Swap> List { get; set; } = new();
        protected override bool Fits(int today) => Falls?.Values.All(n => n >= 0) != false
            && List != null && List.All(c => c?.Valid(today) == true) && UniqueIds(List.Select(c => c.Id));
    }

    /// <summary>An official series of the main team. It is written down as it starts, and counts once it has a result.</summary>
    private sealed class Series : Unread
    {
        public string Id { get; set; } = "";
        public int Day { get; set; }
        /// <summary>How likely a win was before the first map, from 0 to 1, or -1 if nobody saw it.</summary>
        public float Chance { get; set; } = -1;
        public bool Won { get; set; }
        public List<string> Five { get; set; } = new();
        public string Leader { get; set; } = "";
        /// <summary>The leader is no switch: the IGL couldn't play, or the game filled the role.</summary>
        public bool Free { get; set; }
        /// <summary>The agreement that held as it started, or empty.</summary>
        public string Deal { get; set; } = "";

        internal bool Valid(int today) => Day > 0 && Day <= today && float.IsFinite(Chance) && Five != null && UniqueIds(Five) && Leader != null && Deal != null;
    }

    private sealed class Month : Unread
    {
        /// <summary>The rating without the IGL role for each of the five, the highest, and how far the next one is behind.</summary>
        public Dictionary<string, float> Ratings { get; set; } = new();
        public string Best { get; set; } = "";
        public float Gap { get; set; }
    }

    private sealed class Trophy : Unread
    {
        public string Player { get; set; } = "";
        public string Event { get; set; } = "";
        public int Day { get; set; }
    }

    /// <summary>Written down quietly for later. Nothing uses it yet, except that a series says who led it.</summary>
    private sealed class FactSection : Section
    {
        public List<Series> Started { get; set; } = new();
        public List<Series> Series { get; set; } = new();
        /// <summary>The present IGL and the series in a row they have led.</summary>
        public string LedBy { get; set; } = "";
        public int Led { get; set; }
        /// <summary>The day of each player's first series as a starter.</summary>
        public Dictionary<string, int> Starts { get; set; } = new();
        /// <summary>Series together at all clubs, by both ids, and the first day that isn't counted yet. Only 0.21 counted here. PersonBonds starts from it once.</summary>
        public Dictionary<string, int> Pairs { get; set; } = new();
        public int PairsTo { get; set; }
        /// <summary>By year times 12 plus month.</summary>
        public Dictionary<int, Month> Monthly { get; set; } = new();
        public List<Trophy> Titles { get; set; } = new();

        protected override bool Fits(int today) => Started != null && Started.All(s => s?.Valid(today) == true) && Series != null && Series.All(s => s?.Valid(today) == true)
            && UniqueIds(Started.Concat(Series).Select(s => s.Id))
            && LedBy != null && Led >= 0 && Starts != null && Pairs != null && Pairs.Values.All(n => n > 0) && PairsTo >= 0 && PairsTo <= today
            && Monthly != null && Monthly.Values.All(m => m?.Ratings != null) && Titles != null && Titles.All(t => t != null);
    }

    /// <summary>The sections in use. One that is null rests, and the file keeps it as it is.</summary>
    private sealed class Sections
    {
        internal TalkSection? Talk;
        internal BreakSection? Break;
        internal ChangeSection? Change;
        internal FactSection? Facts;
        internal WordSection? Words;
        internal DuoSection? Duos;
        internal RequestSection? Requests;
        internal MoveSection? Moves;
        internal AcademySection? Academy;
        internal RivalSection? Rivals;
        internal PartSection? Running;
        internal int CheckedDay;
        internal readonly HashSet<string> Shifted = new();
        /// <summary>Whose fall of today the game had already saved when the career was opened, until a part takes it for its own.</summary>
        internal readonly HashSet<string> Fell = new();
    }

    private static readonly int LastDay = (int)(DateTime.MaxValue.Ticks / TimeSpan.TicksPerDay);
    private static bool IsVoice(int voice) => voice is >= -1 and <= 1;

    private static bool UniqueIds(IEnumerable<string> ids)
    {
        var seen = new HashSet<string>();
        return ids.All(id => !string.IsNullOrWhiteSpace(id) && seen.Add(id));
    }

    private static Sections ReadSections(Book book)
    {
        var sections = new Sections
        {
            Talk = ReadSection<TalkSection>(book, TalkName), Break = ReadSection<BreakSection>(book, BreakName),
            Change = ReadSection<ChangeSection>(book, ChangeName), Facts = ReadSection<FactSection>(book, FactName),
            Words = ReadSection<WordSection>(book, WordName),
            Duos = ReadSection<DuoSection>(book, DuoName),
            Requests = ReadSection<RequestSection>(book, RequestName),
            Moves = ReadSection<MoveSection>(book, MoveName),
            Academy = ReadSection<AcademySection>(book, AcademyName),
            Rivals = ReadSection<RivalSection>(book, RivalName)
        };
        foreach (var change in sections.Change?.List.Where(c => !c.Done) ?? Array.Empty<Swap>())
            Plugin.Logger.LogWarning($"An IGL change on {Date(change.Day):yyyy-MM-dd} was only half settled when the game stopped. It is left as it is.");
        CheckSteps(book, sections);
        CheckReleases(sections);
        return sections;
    }

    private static T? ReadSection<T>(Book book, string name) where T : Section, new()
    {
        if (!book.Other.TryGetValue(name, out var json)) return new();
        try
        {
            if (json.Deserialize<T>() is { Version: SectionVersion } section && section.Valid(Today)
                && (section is not PartSection || json.TryGetProperty(nameof(Section.Version), out _))) return section;
            Plugin.Logger.LogWarning($"{name} in the characters' file is damaged or newer. That part rests, and the file keeps it.");
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"{name} in the characters' file can't be read. That part rests, and the file keeps it. {e.Message}"); }
        return null;
    }

    /// <summary>Puts the sections back among the parts of the file that Book keeps unread.</summary>
    private static void KeepSections(Book book)
    {
        if (book.Sections is not { } sections) return;
        if (sections.Change is { } changes)
        {
            changes.Falls = null;
            if (!book.Paused && sections.Talk?.Day == Today - 1)
            {
                try { (changes.Falls, changes.FallsDay) = (FallsToday(), Today); }
                catch (Exception e) { Plugin.Logger.LogWarning($"Could not count falls before an IGL change. {e}"); }
            }
        }
        Keep(TalkName, sections.Talk);
        Keep(BreakName, sections.Break);
        Keep(ChangeName, sections.Change);
        Keep(FactName, sections.Facts);
        // Switching on during a day can leave a new section waiting for its first Resume.
        if (sections.Words is { Day: > 0 } words) Keep(WordName, words);
        KeepStepHistory(book, sections);
        if (sections.Duos is { } duos) KeepPart(book, DuoName, duos);
        if (sections.Requests is { } requests) KeepPart(book, RequestName, requests);
        if (sections.Moves is { } moves) KeepPart(book, MoveName, moves);
        if (sections.Academy is { } academy) KeepPart(book, AcademyName, academy);
        if (sections.Rivals is { } rivals) KeepPart(book, RivalName, rivals);

        void Keep<T>(string name, T? section) where T : Section
        {
            if (section != null) book.Other[name] = JsonSerializer.SerializeToElement(section);
        }
    }

    /// <summary>An error here must not stop the characters. What was done until then is kept, so nothing happens twice after loading.</summary>
    private static void WithSections(Book book, Action<Sections> run)
    {
        if (book.Sections is not { } sections) return;
        try { run(sections); }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"The rules for IGL changes rest until the career is opened again. {e}");
            try { KeepSections(book); }
            finally { (sections.Talk, sections.Break, sections.Change, sections.Facts) = (null, null, null, null); }
        }
    }

    private static void ChangeSections(Action<Sections> run) => Change(book => WithSections(book, run));

    private enum Passed { Nothing, Day, Pause, Gap }

    /// <summary>What lies between a section's last day and today: nothing, one day to settle, a pause of this part, or days nobody counted.</summary>
    private static Passed Since(Book book, Section section)
    {
        if (section.Day == 0) return Passed.Gap;
        // An older Quality counts days in the rest of the file and leaves these sections behind.
        if (book.Paused) return book.Unseen || book.CountedTo > section.Day ? Passed.Gap : Passed.Pause;
        return (Today - section.Day) switch { 0 => Passed.Nothing, 1 when book.CountedTo <= section.Day => Passed.Day, _ => Passed.Gap };
    }

    /// <summary>
    /// Before the pause is over for the rest of the file. After a pause agreements, letters and breaks go on with the days they had left. After a
    /// gap agreements and letters end without cost. Either way the IGL of today is the settled one.
    /// </summary>
    private static void Resume(Book book)
    {
        ResumePart(book, DuoName);
        ResumePart(book, RequestName);
        ResumePart(book, MoveName);
        ResumePart(book, AcademyName);
        ResumePart(book, RivalName);
        WithSections(book, sections => ResumeIgl(book, sections));
    }

    private static void ResumeIgl(Book book, Sections sections)
    {
        var here = GlobalValues.TeamId;
        if (sections.Words is { } words && (words.Club != here || Since(book, words) is Passed.Pause or Passed.Gap))
            (words.Club, words.Day) = (here, Today);
        if (sections.Break is { } broken)
        {
            if (Since(book, broken) == Passed.Pause)
                foreach (var b in broken.List) (b.End, b.PriceUntil) = (b.End + Today - broken.Day, b.PriceUntil > 0 ? b.PriceUntil + Today - broken.Day : 0);
            broken.Day = Today;
        }
        if (sections.Change is { } changes)
        {
            if (changes.Club != here) (changes.Club, changes.List, changes.Day) = (here, new(), Today);
            var passed = Since(book, changes);
            if (passed == Passed.Pause) MoveDates(changes, changes.Day, Today - changes.Day);
            if (passed == Passed.Gap)
                foreach (var change in changes.List.Where(c => c.Letter == Reply.Open)) change.Letter = Reply.Over;
            if (passed is Passed.Pause or Passed.Gap) changes.Day = Today;
        }
        if (sections.Talk is { } talk)
        {
            var passed = talk.Club == here ? Since(book, talk) : Passed.Gap;
            if (passed == Passed.Pause && talk.Agreement is { } deal) (deal.From, deal.Until) = (deal.From + Today - talk.Day, deal.Until + Today - talk.Day);
            if (passed == Passed.Gap) talk.Agreement = null;
            if (passed is Passed.Pause or Passed.Gap) (talk.Club, talk.Day, talk.Benched, talk.Dropped, talk.Evening) = (here, 0, "", new(), null);
        }
        if (sections.Facts is { } facts)
        {
            if (facts.Club != here)
            {
                sections.Facts = new() { Club = here, Day = Today, Pairs = facts.Pairs, PairsTo = facts.PairsTo, Other = facts.Other };
                return;
            }
            if (Since(book, facts) is not (Passed.Pause or Passed.Gap)) return;
            (facts.Started, facts.Series, facts.LedBy, facts.Led, facts.Day) = (new(), new(), "", 0, Today);
        }
    }
}
