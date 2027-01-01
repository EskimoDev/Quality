using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

internal static class WorldCup
{
    internal static ConfigEntry<bool> Enabled = null!, Skip = null!, Masters = null!, Cups = null!;
    private const string FileId = QualityPlus.Id + ".worldcup";
    // CareerData writes each file independently. Put the recovery copy first, close to the game's own write.
    private static readonly CareerData<CupFile> Recovery = new(FileId + ".recovery") { SaveChanges = false };
    private static readonly CareerData<CupFile> Data = new(FileId) { SaveChanges = false };
    private static bool _conflict;
    private static DateTime? _offSince;
    private static int _careers; // Counts each one that is opened, so that a message goes with its career.
    private static DateTime _openedOn; // The date of the career as it was opened. Whatever the files have from after it was never played here.
    // TestTools can stage the Cup on its own date without changing the game's clock.
    internal static DateTime Today { [MethodImpl(MethodImplOptions.NoInlining)] get => LoanWatch.DateOf(GlobalValues.CurrentDate); }
    private static bool Active => Enabled.Value && QualityPlus.Available && QualityPlus.IsOnHere;
    internal static CupBook? Book => GameEvents.IsCareerOpen && Active && Data.SaveChanges ? Data.Value.Book : null;
    /// <summary>The event that is on or coming, unless its own switch is off.</summary>
    internal static CupEdition? Current => Book?.Current is { } cup && IsOn(cup.Event) ? cup : null;
    /// <summary>The event whose squads can still change, with its job offer. That is the January Cup while the World Cup before it is played.</summary>
    internal static CupEdition? Coming => Current is { Open: true } cup ? cup : Book?.Ahead is { Open: true } ahead && IsOn(ahead.Event) ? ahead : null;

    /// <summary>The country the player coaches now, or "". A January Cup job counts once there is none at the World Cup before it.</summary>
    internal static string Coach => Current is { Coach.Length: > 0 } cup ? cup.Coach : Coming?.Coach ?? "";

    /// <summary>Whether an event's own switch is on. The World Cup's is the one for all of them.</summary>
    internal static bool IsOn(CupEvent ev) => ev switch { CupEvent.WorldCup => true, CupEvent.Masters => Masters.Value, _ => Cups.Value };

    internal static void Load(ConfigFile file)
    {
        Masters = file.Bind("Quality Plus", "QPMasters", false, "Play a Nations Masters every year. Needs the CSWC switched on.");
        Masters.SettingChanged += (_, _) => Refresh();
        Cups = file.Bind("Quality Plus", "QPCups", false, "Play a January Cup and a May Cup every year. Needs the CSWC switched on.");
        Cups.SettingChanged += (_, _) => Refresh();
        Enabled = file.Bind("Quality Plus", "QPWorldCup", false, "Play the CSWC, a championship for national teams, every other January.");
        Skip = file.Bind("Quality Plus", "SkipWorldCup", false, "A skip passes the match days of your national team and calculates those matches. Continue always stops for them.");
        Enabled.SettingChanged += (_, _) => Refresh();
        CupMail.Attach();
        CupDuty.Attach();
        CupLeave.Attach();
        CupLive.Attach();
        CupPopup.Attach();
        CupRows.Attach();
        CupTournaments.Attach();
        CupHome.Attach();
        // QualityPlus.Refresh follows once the answer for this career has been read.
        GameEvents.CareerOpened += () => Data.SaveChanges = Recovery.SaveChanges = _conflict = false;
        GameEvents.CareerOpened += () => (_failedOn, _offSince, _careers, _openedOn) = (null, null, _careers + 1, Today);
        DayAdvance.After(Plugin.Id, () => Advance(null));
        DayAdvance.Before(Plugin.Id, Advance);
    }

    internal static void Refresh()
    {
        CupPage.Refresh();
        if (!GameEvents.IsCareerOpen) return;
        if (Active) Advance(null);
        else if (Data.SaveChanges)
        {
            if (!Data.Value.Book.Paused)
            {
                Data.Value.Book.Paused = true;
                Edited();
            }
            CupDuty.Refresh();
            CupPopup.RefreshButton();
        }
        if (Data.SaveChanges) CupLists.QueueRefresh();
        ModPages.Refresh();
        EmailCards.QueueRefresh();
    }

    internal static bool Answer(bool accept) => Changed(Coming?.Answer(accept, Today) == true);
    internal static bool Choose(string country) => Changed(Cheats.Enabled && Coming?.Choose(country, Today) == true);

    // What the Squad page does. Before the squads lock it is about the event whose squads are open, and afterwards about the one that is on.

    private static CupTeam? OwnTeam(CupEdition cup) => CupPage.Countries(cup.Keep, cup.Event).Find(t => t.Country == cup.Coach);

    /// <summary>Puts a candidate in a place: 0 to 4 are the starters, 5 and 6 the substitutes, in the order of <see cref="CupSquads.Places"/>.</summary>
    /// <returns>False if the player can't be in the squad, or it is too late.</returns>
    internal static bool Put(string id, int place) => Changed(Coming is { } cup && cup.Put(id, place, Today, OwnTeam(cup)));

    /// <summary>Leaves a substitute's place empty, 5 or 6.</summary>
    internal static bool Clear(int place) => Changed(Coming is { } cup && cup.Clear(place, Today, OwnTeam(cup)));

    /// <summary>Names the in-game leader before the squads lock. If they are no starter by then, the usual one leads. Afterwards it is set on Match day.</summary>
    internal static bool Lead(string id)
    {
        if (Coming is not { Coach.Length: > 0 } cup || Today >= cup.Lock || OwnTeam(cup)?.Five.Any(p => p.Id == id) != true) return false;
        cup.Leader = id;
        return Changed(true);
    }

    /// <summary>Back to the squad the event picks.</summary>
    internal static bool Automatic() => Changed(Coming?.Automatic(Today) == true);

    /// <summary>A starter and a substitute change places, before the lock or between two matches.</summary>
    internal static bool Swap(string starter, string substitute)
    {
        if (CalendarController.Instance is { IsDayInProgress: true }) return false;
        // By the players: a January Cup squad can be open while the World Cup is on, and the coach can have both jobs.
        if (Current is { Open: false } now && now.Field.Find(t => t.Country == now.Coach)?.Squad.Any(p => p.Id == starter) == true)
            return Changed(!CupLive.IsPlaying && now.Swap(starter, substitute, Today));
        if (Coming is { Coach.Length: > 0 } cup)
        {
            if (OwnTeam(cup) is not { } team || CupSquads.Places(team) is not { Count: > 5 } ids) return false;
            var (from, to) = (ids.IndexOf(starter), ids.IndexOf(substitute));
            return from is >= 0 and < 5 && to >= 5 && Changed(cup.Put(substitute, from, Today, team));
        }
        return false;
    }

    /// <summary>Tells the coach once who had to leave the squad they chose, and who has the place now.</summary>
    private static void Mend(CupEdition cup)
    {
        foreach (var (gone, now) in CupSquads.Mend(cup))
            Tell(now == "" ? T($"{CupPage.NickOf(gone)} can't be in your squad for {CupPage.NameOf(cup.Coach)} any more. Nobody else fits, so the place stays empty.")
                : T($"{CupPage.NickOf(gone)} can't be in your squad for {CupPage.NameOf(cup.Coach)} any more. {CupPage.NickOf(now)} has the place now."));
    }

    // Between advances both writers already share the book. A same-day edit must outrank the previous save.
    internal static void Edited() => Data.Value.Book.Revision++;

    private static bool Changed(bool changed)
    {
        if (!changed) return false;
        Edited();
        CupPage.Refresh();
        EmailCards.Refresh();
        return true;
    }

    /// <summary>Whether today has matches without a result.</summary>
    internal static bool Unplayed(CupEdition cup, DateTime today) =>
        cup.End == CupEnd.Playing && cup.Field.Count > 0 && today >= cup.Lock && today <= cup.Last && !cup.IsRest(cup.DayOf(today))
        && !cup.IsDone(cup.DayOf(today));

    internal static bool Waiting(CupEdition cup, DateTime today) => Unplayed(cup, today) && !cup.PlayedLive(cup.DayOf(today)) && cup.OurDay(cup.DayOf(today));

    private static CupBook? Recover(CupBook book, CupBook other, int world, DateTime today)
    {
        book = Newer(book, other, world, today);
        book.Open(world, today);
        return CupMail.MissingResults(book) ? null : book;
    }

    private static CupBook Newer(CupBook book, CupBook other, int world, DateTime today) =>
        other.World == world && other.AsOf <= today && (book.World != world || book.AsOf > today || other.Revision > book.Revision) ? other : book;

    /// <summary>
    /// The finished events of this career, also with everything switched off. Unlike <see cref="Book"/> it never opens, advances or writes anything.
    /// </summary>
    internal static IEnumerable<CupEdition> Past
    {
        get
        {
            if (!GameEvents.IsCareerOpen) return Array.Empty<CupEdition>();
            // With SaveChanges the Cup is open, and what is in memory is the newest. Without it nothing is played, so the files say nothing about later days.
            var (book, until) = Data.SaveChanges ? (Data.Value.Book, Today) : (OnDisk(), _openedOn);
            return book?.History.Where(h => h.End == CupEnd.Finished && h.Last <= until) ?? Array.Empty<CupEdition>();
        }
    }

    /// <summary>
    /// The event whose national job is lost if Quality Plus is still off here when its squads are chosen, or null. For the question about this career,
    /// so it reads the book as <see cref="Past"/> does.
    /// </summary>
    internal static CupEdition? JobAtRisk
    {
        get
        {
            if (!GameEvents.IsCareerOpen || !Enabled.Value) return null;
            var (book, until) = Data.SaveChanges ? (Data.Value.Book, Today) : (OnDisk(), _openedOn);
            // Open refuses a book without the results its letters tell of, so nothing could be coached with it anyway.
            return book == null || book.AsOf > until || CupMail.MissingResults(book) ? null : book.WaitingJob(Today, IsOn);
        }
    }

    private static (int Career, CupFile? Main, CupFile? Recovery)? _onDisk;

    /// <summary>The saved book, chosen as <see cref="Open"/> chooses it. The files are read once for each career that is opened.</summary>
    private static CupBook? OnDisk()
    {
        if (_onDisk?.Career != _careers) _onDisk = (_careers, ReadOnly(FileId), ReadOnly(FileId + ".recovery"));
        var (_, main, recovery) = _onDisk.Value;
        if (main?.IsNewer == true || recovery?.IsNewer == true) return null;
        var world = GlobalValues.WorldSeed;
        var book = main?.Book ?? new CupBook();
        if (recovery?.Book is { } other) book = Newer(book, other, world, _openedOn);
        return book.World == world ? book : null;
    }

    private static string FileOf(string id) => Path.Combine(BackupStorage.GetSlotPath(SlotController.CurrentSlot), "Mods", id + ".json");

    // Not through CareerData, which copies a damaged file aside and tells the player. That is for when the Cup is on.
    private static CupFile? ReadOnly(string id)
    {
        try
        {
            var path = FileOf(id);
            if (!File.Exists(path)) return null;
            var file = JsonSerializer.Deserialize<CupFile>(File.ReadAllBytes(path), new JsonSerializerOptions { IncludeFields = true });
            file?.Book.History.RemoveAll(h => h?.Field == null || h.Event != CupEvent.WorldCup && h.First.Year <= 1);
            return file;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"Past national events could not be read from {id}.json: {e.Message}");
            return null;
        }
    }

    // Only compare files when opening. Thereafter both writers see the very same changes, including removed pending letters.
    private static CupBook? Open(DateTime today)
    {
        if (_conflict || Data.Value.IsNewer || Recovery.Value.IsNewer) return null;
        var book = Data.Value.Book;
        var world = GlobalValues.WorldSeed;
        if (!Data.SaveChanges)
        {
            // As of the day the career was opened, because it can be switched on much later.
            if (Recover(book, Recovery.Value.Book, world, _openedOn) is not { } recovered)
            {
                _conflict = true;
                var career = _careers;
                Messages.Show(T("CSWC results are missing from this save. The Cup is paused. Restore a career backup with matching results and mail."), 30f, null, null,
                    () => career == _careers && Active);
                return null;
            }
            book = Data.Value.Book = recovered;
            Data.SaveChanges = Recovery.SaveChanges = true;
        }
        else book.Open(world, today);
        PrepareSave(book);
        return book;
    }

    internal static void PostLive() => Advance(null);

    internal static bool Saved(CupBook book)
    {
        using var file = JsonDocument.Parse(File.ReadAllBytes(FileOf(FileId)));
        return file.RootElement.GetProperty("World").GetInt32() == book.World && file.RootElement.GetProperty("Revision").GetInt64() == book.Revision;
    }

    internal static void PrepareSave(CupBook book)
    {
        Recovery.Value.Book = book;
        book.Revision++;
    }

    /// <summary>Plays today's matches and shows the one that was watched, or else the player's own.</summary>
    internal static void Calculate(CupEdition cup, DateTime date)
    {
        if (CalendarController.Instance is { IsDayInProgress: true } || Book is not { } book || Current != cup || Today != date || !Unplayed(cup, date)) return;
        var live = cup.Live;
        var day = cup.DayOf(date);
        var failed = _failedOn; // The first error of a round has a message of its own.
        // With two rounds on one day, the second waits, because the player may want to coach it.
        if (cup.OneDay) book.Until = day;
        try { Run(new DayAdvancing(), asks: false); }
        finally { book.Until = null; }
        if (cup.OneDay && day == cup.FirstDay && cup.IsDone(day)) Advance(null); // A second round without the player's country doesn't wait, unless they can watch it.
        var game = cup.Results.Find(m => m == live) ?? cup.Results.Find(m => m.Day == day && m.Has(cup.Coach));
        if (game != null) CupMatch.Open(cup, game);
        else if (_failedOn == failed && !cup.Results.Exists(m => m.Day == day)) Messages.Show(T("The match could not be played. Try again."));
    }

    /// <param name="leaving">The day that is about to end, or null when one has begun or something has changed.</param>
    private static void Advance(DayAdvancing? leaving) => Run(leaving, asks: true);

    private static (CupEdition? Cup, DateTime Date, int Round)? _failedOn;

    internal static bool ShouldAsk(CupEdition cup, DateTime today) => Waiting(cup, today) && _failedOn != (cup, today, cup.DayOf(today));

    /// <param name="asks">Whether a match of the player's country holds up the day. Not after they chose to calculate it.</param>
    private static void Run(DayAdvancing? leaving, bool asks)
    {
        try
        {
            if (!GameEvents.IsCareerOpen || GlobalValues.IsTutorial) return;
            if (!Active)
            {
                // Switched off before loading, the book is still closed. Count only days that actually ended.
                if (!Data.SaveChanges && leaving == null) _offSince ??= Today.AddDays(-1);
                return;
            }
            var today = Today;
            var closed = Book == null;
            if (Open(today) is not { } book) return;
            if (book.Current is { IsSmall: true } small && _offSince <= small.Last && today > small.Last) book.Paused = true;
            _offSince = null;
            if (closed) ModPages.Refresh(); // The first day after the tutorial has no other refresh, and International was hidden until now.
            var offered = Coming is { Job: CupJob.Offered } offer ? offer : null;
            book.Hold = leaving == null && !Skips.IsSkipping && CupLive.Ready;
            (book.Masters, book.Cups) = (Masters.Value, Cups.Value);
            if (Coming is { } own && today <= own.Lock) Mend(own); // Also on the morning the squads lock.
            // Draw and catch up first. Only Calculate releases our match today. A skip can still
            // stop here, so its match is caught up once the date really changes.
            book.Advance(today, !asks, CupBook.Taken, (edition, day) =>
            {
                if (!edition.IsRest(day)) CupLists.QueueRefresh();
                CupMail.Queue(book, edition, day);
            });
            CupMail.Deliver(book);
            if (offered != null && offered != Coming) EmailCards.QueueRefresh();
            CupDuty.Refresh();
            CupPopup.RefreshButton();
            CupPage.Refresh();
            if (leaving != null && asks && !(Skips.IsSkipping && Skip.Value) && Current is { } cup && ShouldAsk(cup, today))
            {
                leaving.Stop();
                CupPopup.Ask(cup, today);
            }
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Could not advance the World Cup. {e}");
            if (leaving != null) StopOnce(leaving); // Also after Calculate, or Continue would ask about the same match for ever.
        }
    }

    /// <summary>An error may not pass the player's match without a word. It holds up the day once, and Continue again goes on without the match, so that a
    /// lasting error can't end the career.</summary>
    private static void StopOnce(DayAdvancing leaving)
    {
        var today = DateTime.MinValue;
        CupEdition? edition = null;
        var round = 0;
        try
        {
            today = Today;
            edition = Current;
            if (edition == null) return;
            round = edition.DayOf(today);
            var drawDue = edition.Open && edition.FirstMatch == edition.Lock && edition.Coach != "" && today == edition.Lock;
            if (!drawDue && !Waiting(edition, today)) return;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not tell whether there is a national match today. {e}"); }
        if (_failedOn == (edition, today, round)) return;
        _failedOn = (edition, today, round);
        leaving.Stop();
        CupPopup.RefreshButton();
        Messages.Show(T("Something went wrong with today's national match. Press Continue again to go on without it, or restore a backup."), 30f, T("Match day"),
            () => { if (Current is { } cup) CupPopup.OpenMatchDay(cup); },
            () => _failedOn == (edition, today, round) && (edition == null || Current == edition && Today == today && edition.DayOf(today) == round && (edition.Open || Waiting(edition, today))));
    }

    internal static void Report(CupEdition cup)
    {
        var friends = cup.Results.Where(m => m.Day == 8 && m.Friends.All(id => PersonCharacter.Has(id) && PersonCharacter.Visible(id))).SelectMany(m => m.Friends)
            .Select(id => DataPlayers.Get(id)?.Nick).Where(name => !string.IsNullOrEmpty(name)).ToList();
        var boost = friends.Count == 0 ? "" : "\n" + T($"Playing together helped {string.Join(", ", friends)}.");
        if (cup.End == CupEnd.Finished) Tell(CupMail.Won(cup, Translations.Country(cup.Champion)) + boost);
        else if (cup.End == CupEnd.TooFew) Tell(CupOverview.ReasonOf(cup)!);
        else if (cup.IsSmall) Tell(T($"The {cup.Year} {CupPage.EventName(cup.Event)} will not go ahead. The next one is in {cup.Year + 1}."));
        else if (cup.IsMasters) Tell(T($"The {cup.Year} Nations Masters will not go ahead. The next one is in {CupBook.Following(cup.Event, Today)}."));
        else Tell(T($"The {cup.Year} CSWC will not go ahead. The next one is in {CupBook.Next(Today)}."));
    }

    /// <summary>How a Cup ended. It stays while a skip goes on, and is in the skip's report, because it is said only once.</summary>
    private static void Tell(string text)
    {
        var career = _careers;
        Messages.Show(text, 15f, null, null, () => career == _careers);
        if (Skips.IsSkipping) Skips.Note(Plugin.Id, text);
    }
}
