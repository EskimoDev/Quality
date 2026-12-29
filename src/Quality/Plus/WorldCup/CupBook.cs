using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using QualityLib;

namespace Quality;

internal sealed class CupBook
{
    public int Format = 1, World;
    public long Revision;
    public DateTime AsOf;
    public bool Paused;
    public List<CupEdition> History = new();
    public List<CupLetter> Pending = new();
    public CupEdition? Current;
    /// <summary>Every match day waits for Continue, so that the player can watch a match of other countries first.</summary>
    internal bool Hold;
    /// <summary>Whether the Nations Masters is switched on. The World Cup needs no word here, because without it nothing runs.</summary>
    internal bool Masters;

    internal static int Next(DateTime today)
    {
        var year = Math.Max(today.Year, 2028);
        if (year % 2 != 0) year++;
        return today >= new DateTime(year, 1, 2) ? year + 2 : year;
    }

    /// <summary>The year of the next one while none is under way. A Masters is made on 1 November, so after that this year's is over or missed.</summary>
    internal static int Following(CupEvent ev, DateTime today) => ev == CupEvent.WorldCup ? Next(today) : today.Month >= 11 ? today.Year + 1 : today.Year;

    /// <summary>The last event that says something about you as a national manager. A Masters you didn't coach in doesn't make a country forget.</summary>
    internal CupEdition? LastJob => History.LastOrDefault(h => h.End == CupEnd.Finished && (!h.IsMasters || h.Coach != ""));

    private bool Had(CupEvent ev, int year) => History.Exists(h => h.Event == ev && h.Year == year);

    internal void Open(int world, DateTime today)
    {
        if (World != world)
        {
            History.Clear();
            Pending.Clear();
            Current = null;
            AsOf = default;
            Paused = false;
            World = world;
        }
        if (AsOf <= today)
        {
            // Squads that an older version locked have no levels yet. Give them all theirs now, not each when it is first needed.
            if (Current != null) foreach (var team in Current.Field) team.LockTraining();
            return;
        }
        // A backup from before the file existed may have left a newer copy beside it.
        History.RemoveAll(c => c.Last > today);
        Pending.Clear();
        Current = null;
        AsOf = default;
        Paused = false;
    }

    /// <summary>A country's points in the ranking on a day: every result up to then, in full for two years and then less each day for four more.</summary>
    internal int Points(string country, DateTime on) => (int)Math.Round(History.Where(h => h.End == CupEnd.Finished && h.Lock < on)
        .Sum(h => (h.Field.Find(t => t.Country == country)?.Points ?? 0) * Worth(h.Lock, on)));

    internal static double Worth(DateTime played, DateTime on)
    {
        var (full, gone) = (played.AddYears(2), played.AddYears(6));
        return on <= full ? 1 : on >= gone ? 0 : (gone - on).TotalDays / (gone - full).TotalDays;
    }

    /// <param name="on">The day the ranking counts, which is the one the squads lock.</param>
    internal List<CupTeam> Seeds(List<CupTeam> countries, CupEvent ev, DateTime on)
    {
        var able = countries.Where(t => t.Five.Count() == 5).OrderByDescending(t => t.Strength)
            .ThenByDescending(t => t.Five.Max(p => p.Rating)).ThenBy(t => t.Country, StringComparer.Ordinal).ToList();
        // For the World Cup strength decides entry, and points only the pot of each of those sixteen. The Masters is for the best of the ranking.
        var field = (ev == CupEvent.WorldCup ? able.Take(16) : able).OrderByDescending(t => Points(t.Country, on)).Take(CupEdition.SizeOf(ev)).ToList();
        for (var i = 0; i < field.Count; i++) field[i].Seed = i + 1;
        return field;
    }

    /// <summary>The days that the club tournaments of a year need, each from its registration to its end. Null if they have no dates yet.</summary>
    internal static List<(DateTime From, DateTime To)>? Taken(int year)
    {
        // Indexed by end date. Include later finishes whose registration may already be open.
        var events = DataTournaments.GetByDateRange(new(new DateTime(year, 1, 1).Ticks), new(new DateTime(year + 1, 1, 1).Ticks - 1), null)
            .Snapshot().Where(t => t is { HasSchedule: true }).ToList();
        return events.Count == 0 ? null : events.Select(t => (new[] { LoanWatch.DateOf(t.DateRegistration), LoanWatch.DateOf(t.DateQualification),
            LoanWatch.DateOf(t.DateStart) }.Min(), LoanWatch.DateOf(t.DateEnd))).ToList();
    }

    internal static bool Overlap(DateTime first, DateTime after, DateTime from, DateTime to) => to >= first && from < after;

    private static bool IsFree(DateTime first, DateTime last, List<(DateTime From, DateTime To)> taken) =>
        !taken.Exists(t => Overlap(first, last.AddDays(1), t.From, t.To));

    /// <summary>The first three free days that start from 21 November to 8 December, or null.</summary>
    internal static DateTime? FreeDays(int year, List<(DateTime From, DateTime To)> taken)
    {
        for (var day = new DateTime(year, 11, 21); day <= new DateTime(year, 12, 8); day = day.AddDays(1))
            if (IsFree(day, day.AddDays(2), taken)) return day;
        return null;
    }

    /// <summary>The event whose job offers and provisional squads begin today, if one does. There is only one at a time, and a Masters is always over
    /// by 10 December.</summary>
    private CupEdition? Upcoming(DateTime today, Func<int, List<(DateTime From, DateTime To)>?> schedule)
    {
        CupEdition? cup = null;
        if (Masters && today >= new DateTime(today.Year, 11, 1) && today <= new DateTime(today.Year, 12, 7) && !Had(CupEvent.Masters, today.Year))
        {
            var taken = schedule(today.Year);
            var first = taken == null ? null : FreeDays(today.Year, taken);
            // Without free days it is over today, so that a backup from before today can still have one.
            cup = new() { Event = CupEvent.Masters, Year = today.Year, First = first ?? today.AddDays(-2) };
            if (first == null)
            {
                cup.Cancel(taken == null ? CupEnd.NoSchedule : CupEnd.Clash);
                return cup;
            }
            if (today >= cup.Lock) cup = null; // Switched on too late.
        }
        var year = Next(today);
        if (cup == null && today >= new DateTime(year - 1, 12, 1) && !Had(CupEvent.WorldCup, year)) cup = new() { Year = year };
        if (cup == null) return null;
        cup.Provisional = Seeds(CupSquads.Countries("", cup.Event, cup.Year), cup.Event, cup.Lock);
        var club = GlobalValues.DataTeam;
        if (club != null && today < cup.Lock.AddDays(-1)) cup.Invite(CupSquads.Country(club.Country), TeamPage.PlaceOf(club), LastJob);
        return cup;
    }

    // The current day can wait for Continue. Earlier days must be complete even after a missed mod save.
    internal void Advance(DateTime today, bool leaving, Func<int, List<(DateTime From, DateTime To)>?> schedule, Action<CupEdition, int>? report)
    {
        if (Current is { IsMasters: true } resting && !Masters)
        {
            // Switched off, it rests. Once its days are over it makes room for the next event.
            (AsOf, Paused) = (today, true);
            if (today <= resting.Last) return;
            resting.Cancel(CupEnd.Lapsed);
        }
        // Nobody chose the squads at the start of the day they lock, so it is too late for this one. The Cup can have been off without a note of it
        // here: switched off in the main menu, or Quality was removed. The dates show that.
        if (Current is { Open: true } pending && today >= pending.Lock && (Paused || today > pending.Lock || AsOf < pending.Lock.AddDays(-1)))
            pending.Cancel(CupEnd.Lapsed);
        Paused = false;
        Current ??= Upcoming(today, schedule);
        AsOf = today;
        if (Current is not { } cup || cup.End == CupEnd.Playing && today < cup.Lock) return;

        if (cup.Open)
        {
            var taken = schedule(cup.Year);
            if (taken == null) cup.Cancel(CupEnd.NoSchedule);
            else if (!IsFree(cup.DateOf(cup.IsMasters ? 6 : 2), cup.Last, taken)) cup.Cancel(CupEnd.Clash);
            else cup.Draw(Seeds(CupSquads.Countries(cup.Keep, cup.Event, cup.Year), cup.Event, cup.Lock), World);
        }
        try
        {
            for (var day = cup.FirstDay; day <= 8 && cup.End == CupEnd.Playing; day++)
            {
                var date = cup.DateOf(day);
                if (date > today || date == today && !leaving && !cup.PlayedLive(day) && (cup.OurDay(day) || Hold && day != 5)) break;
                if (day == 5)
                {
                    if (!cup.RestReported) report?.Invoke(cup, day);
                    cup.RestReported = true;
                    continue;
                }
                if (cup.Results.Exists(m => m.Day == day)) continue;
                var seed = unchecked(cup.Seed(World) * 101 + day * 10);
                // Publish the day's results together. A failed calculation leaves the whole day to retry.
                var results = cup.Games(day).Select(g =>
                {
                    var dice = seed++; // Also for a match that was watched, so that the others don't depend on it.
                    return cup.Live is { } live && live.Day == day && live.One == g.One.Country && live.Two == g.Two.Country
                        ? live : CupSeries.Play(cup, day, g.One, g.Two, dice);
                }).ToList();
                cup.Results.AddRange(results);
                cup.Live = null;
                report?.Invoke(cup, day);
            }
            if (cup.End == CupEnd.Playing && cup.Results.Count == (cup.IsMasters ? 7 : 31)) cup.Finish();
        }
        catch (Exception e) when (today > cup.Last)
        {
            // Every day of the Cup has passed and it still fails, so it always would. Without an end there would never be another Cup.
            Plugin.Logger.LogError($"The {cup.Year} {cup.Event} can't be finished and is cancelled. {e}");
            cup.Cancel(CupEnd.Lapsed);
        }
        if (cup.End == CupEnd.Playing) return;
        cup.Archive();
        History.Add(cup);
        Current = null;
        if (!cup.IsMasters || Masters) report?.Invoke(cup, 0); // Whoever switched it off knows.
    }
}

/// <summary>The book as it is in the career's file. The format is read before anything else, so that a newer file can have any shape.</summary>
[JsonConverter(typeof(CupFileConverter))]
internal sealed class CupFile
{
    internal CupBook Book = new();
    /// <summary>From a later version of Quality. Leave the file alone.</summary>
    internal bool IsNewer;
}

internal sealed class CupFileConverter : JsonConverter<CupFile>
{
    public override CupFile Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        using var json = JsonDocument.ParseValue(ref reader);
        if (json.RootElement.TryGetProperty("Format", out var format) && format.GetRawText() != "1") return new() { IsNewer = true };
        return new() { Book = json.RootElement.Deserialize<CupBook>(options)! };
    }

    public override void Write(Utf8JsonWriter writer, CupFile value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, value.Book, options);
}
