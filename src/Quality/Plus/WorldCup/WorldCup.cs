using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

internal static class WorldCup
{
    internal static ConfigEntry<bool> Enabled = null!, Skip = null!, Masters = null!;
    private const string FileId = QualityPlus.Id + ".worldcup";
    // CareerData writes each file independently. Put the recovery copy first, close to the game's own write.
    private static readonly CareerData<CupFile> Recovery = new(FileId + ".recovery") { SaveChanges = false };
    private static readonly CareerData<CupFile> Data = new(FileId) { SaveChanges = false };
    private static bool _conflict;
    private static int _careers; // Counts each one that is opened, so that a message goes with its career.
    // TestTools can stage the Cup on its own date without changing the game's clock.
    internal static DateTime Today { [MethodImpl(MethodImplOptions.NoInlining)] get => LoanWatch.DateOf(GlobalValues.CurrentDate); }
    private static bool Active => Enabled.Value && QualityPlus.Available && QualityPlus.IsOnHere;
    internal static CupBook? Book => GameEvents.IsCareerOpen && Active && Data.SaveChanges ? Data.Value.Book : null;
    /// <summary>The event that is on or coming, unless it is a Nations Masters while that is switched off.</summary>
    internal static CupEdition? Current => Book?.Current is { } cup && (!cup.IsMasters || Masters.Value) ? cup : null;

    internal static void Load(ConfigFile file)
    {
        Masters = file.Bind("Quality Plus", "QPMasters", false, "Play a Nations Masters every year. Needs the World Cup switched on.");
        Masters.SettingChanged += (_, _) => Refresh();
        Enabled = file.Bind("Quality Plus", "QPWorldCup", false, "Play a Counter-Strike World Cup every other January.");
        Skip = file.Bind("Quality Plus", "SkipWorldCup", false, "A skip passes the match days of your national team and calculates those matches. Continue always stops for them.");
        Enabled.SettingChanged += (_, _) => Refresh();
        CupMail.Attach();
        CupDuty.Attach();
        CupLive.Attach();
        CupPopup.Attach();
        CupRows.Attach();
        CupTournaments.Attach();
        CupHome.Attach();
        // QualityPlus.Refresh follows once the answer for this career has been read.
        GameEvents.CareerOpened += () => Data.SaveChanges = Recovery.SaveChanges = _conflict = false;
        GameEvents.CareerOpened += () => (_failedOn, _careers) = (null, _careers + 1);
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
            Data.Value.Book.Paused = true;
            CupDuty.Refresh();
            CupPopup.RefreshButton();
        }
        if (Data.SaveChanges) CupLists.QueueRefresh();
        ModPages.Refresh();
        EmailCards.QueueRefresh();
    }

    internal static bool Answer(bool accept) => Changed(Current?.Answer(accept, Today) == true);
    internal static bool Choose(string country) => Changed(Cheats.Enabled && Current?.Choose(country, Today) == true);
    internal static bool Keep(string id)
    {
        if (Current is not { Open: true, Coach.Length: > 0 } cup || Today >= cup.Lock) return false;
        var team = CupPage.Countries(cup.Keep, cup.Event).Find(t => t.Country == cup.Coach);
        return cup.Standoff(id, Today, team);
    }

    private static bool Changed(bool changed)
    {
        if (!changed) return false;
        CupPage.Refresh();
        EmailCards.Refresh();
        return true;
    }

    /// <summary>Whether today has matches without a result.</summary>
    internal static bool Unplayed(CupEdition cup, DateTime today) =>
        cup.End == CupEnd.Playing && cup.Field.Count > 0 && today >= cup.Lock && today <= cup.Last && cup.DayOf(today) != 5
        && !cup.Results.Exists(m => m.Day == cup.DayOf(today));

    internal static bool Waiting(CupEdition cup, DateTime today) => Unplayed(cup, today) && !cup.PlayedLive(cup.DayOf(today)) && cup.OurDay(cup.DayOf(today));

    private static CupBook? Recover(CupBook book, CupBook other, int world, DateTime today)
    {
        if (other.World == world && other.AsOf <= today &&
            (book.World != world || book.AsOf > today || other.Revision > book.Revision))
            book = other;
        book.Open(world, today);
        return CupMail.MissingResults(book) ? null : book;
    }

    // Only compare files when opening. Thereafter both writers see the very same changes, including removed pending letters.
    private static CupBook? Open(DateTime today)
    {
        if (_conflict || Data.Value.IsNewer || Recovery.Value.IsNewer) return null;
        var book = Data.Value.Book;
        var world = GlobalValues.WorldSeed;
        if (!Data.SaveChanges)
        {
            if (Recover(book, Recovery.Value.Book, world, today) is not { } recovered)
            {
                _conflict = true;
                var career = _careers;
                Messages.Show(T("World Cup results are missing from this save. The Cup is paused. Restore a career backup with matching results and mail."), 30f, null, null,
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
        var path = Path.Combine(BackupStorage.GetSlotPath(SlotController.CurrentSlot), "Mods", FileId + ".json");
        using var file = JsonDocument.Parse(File.ReadAllBytes(path));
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
        if (CalendarController.Instance is { IsDayInProgress: true } || Book?.Current != cup || Today != date || !Unplayed(cup, date)) return;
        var live = cup.Live;
        var day = cup.DayOf(date);
        Run(new DayAdvancing(), asks: false);
        var game = cup.Results.Find(m => m == live) ?? cup.Results.Find(m => m.Day == day && m.Has(cup.Coach));
        if (game != null) CupMatch.Open(cup, game);
        else if (!cup.Results.Exists(m => m.Day == day)) Messages.Show(T("The match could not be played. Try again."));
    }

    /// <param name="leaving">The day that is about to end, or null when one has begun or something has changed.</param>
    private static void Advance(DayAdvancing? leaving) => Run(leaving, asks: true);

    private static (CupEdition? Cup, DateTime Date)? _failedOn;

    internal static bool ShouldAsk(CupEdition cup, DateTime today) => _failedOn != (cup, today) && Waiting(cup, today);

    /// <param name="asks">Whether a match of the player's country holds up the day. Not after they chose to calculate it.</param>
    private static void Run(DayAdvancing? leaving, bool asks)
    {
        try
        {
            if (!Active || !GameEvents.IsCareerOpen || GlobalValues.IsTutorial) return;
            var today = Today;
            var closed = Book == null;
            if (Open(today) is not { } book) return;
            if (closed) ModPages.Refresh(); // The first day after the tutorial has no other refresh, and International was hidden until now.
            var offered = book.Current?.Job == CupJob.Offered;
            book.Hold = leaving == null && !Skips.IsSkipping && CupLive.Ready;
            book.Masters = Masters.Value;
            // Draw and catch up first. Only Calculate releases our match today. A skip can still
            // stop here, so its match is caught up once the date really changes.
            book.Advance(today, !asks, CupBook.Taken, (edition, day) =>
            {
                if (day != 5) CupLists.QueueRefresh();
                CupMail.Queue(book, edition, day);
            });
            CupMail.Deliver(book);
            if (offered && book.Current?.Job != CupJob.Offered) EmailCards.QueueRefresh();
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
            if (leaving != null && asks) StopOnce(leaving);
        }
    }

    /// <summary>An error may not pass the player's match without a word. It holds up the day once, and Continue again goes on without the match, so that a
    /// lasting error can't end the career.</summary>
    private static void StopOnce(DayAdvancing leaving)
    {
        var today = DateTime.MinValue;
        CupEdition? edition = null;
        try
        {
            today = Today;
            edition = Current;
            if (edition == null) return;
            var drawDue = edition.Open && !edition.IsMasters && edition.Coach != "" && today == edition.Lock;
            if (!drawDue && !Waiting(edition, today)) return;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not tell whether there is a national match today. {e}"); }
        if (_failedOn == (edition, today)) return;
        _failedOn = (edition, today);
        leaving.Stop();
        CupPopup.RefreshButton();
        Messages.Show(T("Something went wrong with today's national match. Press Continue again to go on without it, or restore a backup."), 30f, T("Match day"),
            () => { if (Current is { } cup) CupPopup.OpenMatchDay(cup); },
            () => _failedOn == (edition, today) && (edition == null || Current == edition && Today == today && (edition.Open || Waiting(edition, today))));
    }

    internal static void Report(CupEdition cup)
    {
        var friends = cup.Results.Where(m => m.Day == 8 && m.Friends.All(id => PersonCharacter.Has(id) && PersonCharacter.Visible(id))).SelectMany(m => m.Friends)
            .Select(id => DataPlayers.Get(id)?.Nick).Where(name => !string.IsNullOrEmpty(name)).ToList();
        var boost = friends.Count == 0 ? "" : "\n" + T($"Playing together helped {string.Join(", ", friends)}.");
        if (cup.End == CupEnd.Finished) Tell(CupMail.Won(cup, Translations.Country(cup.Champion)) + boost);
        else if (cup.End == CupEnd.TooFew) Tell(CupOverview.ReasonOf(cup)!);
        else if (cup.IsMasters) Tell(T($"The {cup.Year} Nations Masters will not go ahead. The next one is in {CupBook.Following(cup.Event, Today)}."));
        else Tell(T($"The {cup.Year} World Cup will not go ahead. The next one is in {CupBook.Next(Today)}."));
    }

    /// <summary>How a Cup ended. It stays while a skip goes on, and is in the skip's report, because it is said only once.</summary>
    private static void Tell(string text)
    {
        var career = _careers;
        Messages.Show(text, 15f, null, null, () => career == _careers);
        if (Skips.IsSkipping) Skips.Note(Plugin.Id, text);
    }
}
