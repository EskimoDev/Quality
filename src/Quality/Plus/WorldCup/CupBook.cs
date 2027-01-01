using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using QualityLib;

namespace Quality;

internal sealed class CupBook
{
    /// <summary>1, or 2 as soon as the book has anything that older versions of Quality don't know, see <see cref="IsNew"/>.</summary>
    public int Format = 1, World;
    public long Revision;
    /// <summary>What every country began with, by the strength of its five on the day they were given. Once in a career.</summary>
    public Dictionary<string, int> StartingPoints = new();
    public DateTime Started;
    public DateTime AsOf;
    public bool Paused;
    public List<CupEdition> History = new();
    public List<CupLetter> Pending = new();
    public CupEdition? Current;
    /// <summary>A January Cup that is being prepared while the World Cup is played. It takes its place once that is over.</summary>
    public CupEdition? Ahead;
    /// <summary>Every match day waits for Continue, so that the player can watch a match of other countries first.</summary>
    internal bool Hold;
    /// <summary>The last round to play now, or null for all that are due. Two rounds can be on one day, and the player may want to coach the second.</summary>
    internal int? Until;
    /// <summary>Whether the Nations Masters, and the January and May Cups, are switched on. The World Cup needs no word here, because without it nothing runs.</summary>
    internal bool Masters, Cups;

    /// <summary>Whether an older version of Quality would read this book wrongly.</summary>
    internal bool IsNew => Started != default || Ahead != null
        || History.Append<CupEdition?>(Current).Any(c => c is { IsSmall: true } or { Format: not CupFormat.First });

    internal static int Next(DateTime today)
    {
        var year = Math.Max(today.Year, 2028);
        if (year % 2 != 0) year++;
        return today >= new DateTime(year, 1, 2) ? year + 2 : year;
    }

    /// <summary>The day the offers and provisional squads of a year's event are made.</summary>
    private static DateTime Opens(CupEvent ev, int year) => ev switch
    {
        CupEvent.Masters => new(year, 11, 1), CupEvent.JanuaryCup => new(year, 1, 2), CupEvent.MayCup => new(year, 5, 1), _ => new(year - 1, 12, 1)
    };

    internal static bool IsWorldCupYear(int year) => year >= 2028 && year % 2 == 0;

    /// <summary>The first of the two days of a January Cup or a May Cup. In a World Cup year, January's comes after the World Cup.</summary>
    internal static DateTime SmallFirst(CupEvent ev, int year) => ev == CupEvent.JanuaryCup ? new(year, 1, IsWorldCupYear(year) ? 11 : 9) : new(year, 5, 30);

    /// <summary>The year of the next one while none is under way. All but the World Cup are made on a fixed day, so after that this year's is over or missed.</summary>
    /// <remarks>A January Cup after a World Cup is only made once the qualifier is over, on the third.</remarks>
    internal static int Following(CupEvent ev, DateTime today) => ev == CupEvent.WorldCup ? Next(today)
        : today >= (ev == CupEvent.JanuaryCup && IsWorldCupYear(today.Year) ? new(today.Year, 1, 4) : Opens(ev, today.Year)) ? today.Year + 1 : today.Year;

    /// <summary>The last event that says something about you as a national manager. Only a World Cup you didn't coach in makes a country forget.</summary>
    internal CupEdition? LastJob => History.LastOrDefault(h => h.End == CupEnd.Finished && (h.Event == CupEvent.WorldCup || h.Coach != ""));

    private bool Had(CupEvent ev, int year) => History.Exists(h => h.Event == ev && h.Year == year);

    /// <summary>The edition of a year, wherever it is, or null.</summary>
    internal CupEdition? Find(CupEvent ev, int year) => new[] { Current, Ahead }.FirstOrDefault(c => c?.Event == ev && c.Year == year)
        ?? History.Find(h => h.Event == ev && h.Year == year);

    private bool Rests(CupEdition cup) => cup.IsMasters ? !Masters : cup.IsSmall && !Cups;

    internal void Open(int world, DateTime today)
    {
        if (World != world)
        {
            History.Clear();
            Pending.Clear();
            StartingPoints.Clear();
            Started = default;
            Current = Ahead = null;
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
        if (Started > today)
        {
            StartingPoints.Clear();
            Started = default;
        }
        History.RemoveAll(c => c.Last > today);
        Pending.Clear();
        Current = Ahead = null;
        AsOf = default;
        Paused = false;
    }

    /// <summary>A country's points in the ranking on a day: every result up to then, in full for two years and then less each day for four more.</summary>
    /// <remarks>It is what a draw goes by, so an event that locks on that day doesn't count yet.</remarks>
    internal int Points(string country, DateTime on) => Total(country, on, h => h.Lock < on);

    /// <summary>A country's points in the ranking of today, with an event that ended today. One of a single day locks and ends on the same date.</summary>
    internal int PointsNow(string country, DateTime today) => Total(country, today, h => h.Last <= today);

    private int Total(string country, DateTime on, Func<CupEdition, bool> counts) => (int)Math.Round(History.Where(h => h.End == CupEnd.Finished && counts(h))
        .Sum(h => (h.Field.Find(t => t.Country == country)?.Points ?? 0) * Worth(h.Lock, on))
        + (on >= Started ? StartingPoints.GetValueOrDefault(country) * Worth(Started, on) : 0));

    /// <summary>Gives each country that can field five its starting points: 60 for the strongest, falling to 1 for the 48th and all after it.</summary>
    internal void GiveStartingPoints(List<CupTeam> countries, DateTime today)
    {
        if (Started != default) return;
        var able = ByStrength(countries);
        if (able.Count == 0) return;
        for (var i = 0; i < able.Count; i++) StartingPoints[able[i].Country] = i >= 47 ? 1 : (int)Math.Round(60 - 59 * i / 47.0);
        Started = today;
    }

    /// <summary>The countries that can field five, the strongest first.</summary>
    private static List<CupTeam> ByStrength(List<CupTeam> countries) => countries.Where(t => t.Five.Count() == 5).OrderByDescending(t => t.Strength)
        .ThenByDescending(t => t.AutomaticBest ?? t.Five.Max(p => p.Rating)).ThenBy(t => t.Country, StringComparer.Ordinal).ToList();

    /// <summary>The same by ranking points. Equal points go by strength.</summary>
    internal List<(CupTeam Team, int Points)> Ranking(List<CupTeam> countries, DateTime on, bool now) =>
        ByStrength(countries).Select(t => (Team: t, Points: now ? PointsNow(t.Country, on) : Points(t.Country, on))).OrderByDescending(t => t.Points).ToList();

    private List<CupTeam> ByPoints(List<CupTeam> countries, DateTime on) => Ranking(countries, on, false).Select(t => t.Team).ToList();

    internal static double Worth(DateTime played, DateTime on)
    {
        var (full, gone) = (played.AddYears(2), played.AddYears(6));
        return on <= full ? 1 : on >= gone ? 0 : (gone - on).TotalDays / (gone - full).TotalDays;
    }

    /// <param name="on">The day the ranking counts, which is the one the squads lock.</param>
    internal List<CupTeam> Seeds(List<CupTeam> countries, CupEvent ev, DateTime on)
    {
        var able = ByPoints(countries, on);
        List<CupTeam> field;
        if (ev == CupEvent.WorldCup) field = able.Take(IsWide(able.Count) ? CupEdition.Ranked : CupEdition.SizeOf(ev)).ToList();
        else if (ev == CupEvent.Masters)
        {
            // The winners of the year's two small cups have a place, whatever their points.
            var winners = able.Where(t => History.Exists(h => h.IsSmall && h.Year == on.Year && h.End == CupEnd.Finished && h.Lock < on && h.Champion == t.Country)).ToList();
            var size = CupEdition.SizeOf(ev);
            var others = able.Except(winners).Take(size - winners.Count).ToList();
            field = able.Where(t => winners.Contains(t) || others.Contains(t)).ToList();
        }
        else
        {
            var barred = Barred(countries, ev, on);
            field = able.Where(t => !barred.Contains(t.Country)).Take(CupEdition.SizeOf(ev)).ToList();
        }
        for (var i = 0; i < field.Count; i++) field[i].Seed = i + 1;
        return field;
    }

    /// <summary>Whether so many countries that can field five are enough for a World Cup of 32 with a qualifier.</summary>
    internal static bool IsWide(int able) => able >= CupEdition.Places;

    /// <summary>Who can't enter a small cup: the first 16 of the ranking, in a World Cup year the countries in that event itself, and in May those of the
    /// January Cup.</summary>
    internal HashSet<string> Barred(List<CupTeam> countries, CupEvent ev, DateTime on)
    {
        if (ev is not (CupEvent.JanuaryCup or CupEvent.MayCup)) return new();
        var barred = ByPoints(countries, on).Take(CupEdition.Invitees).Select(t => t.Country).ToHashSet();
        if (IsWorldCupYear(on.Year)) Add(CupEvent.WorldCup);
        if (ev == CupEvent.MayCup) Add(CupEvent.JanuaryCup);
        return barred;

        void Add(CupEvent before)
        {
            if (Find(before, on.Year) is { } cup)
            {
                if (cup.Open) barred.UnionWith(cup.Provisional.OrderBy(t => t.Seed).Take(CupEdition.Places).Select(t => t.Country));
                else if (cup.End is CupEnd.Playing or CupEnd.Finished || cup.Results.Count > 0) barred.UnionWith(cup.Entrants().Select(t => t.Country));
                return;
            }
            // It is still to come, so these are the ones who would play in it as of today. One that was off or missed keeps nobody out.
            var first = before == CupEvent.WorldCup ? new DateTime(on.Year, 1, 2) : SmallFirst(before, on.Year);
            if (AsOf >= first || before == CupEvent.JanuaryCup && !Cups) return;
            // Copies, because the seeds of the event before aren't those of this one.
            var copies = countries.Select(t => new CupTeam { Country = t.Country, Players = t.Players, Automatic = t.Automatic, AutomaticBest = t.AutomaticBest }).ToList();
            barred.UnionWith(Seeds(copies, before, first).Take(CupEdition.Places).Select(t => t.Country));
        }
    }

    /// <summary>The days that the club tournaments of a year need, each from its registration to its end. Null if they have no dates yet.</summary>
    internal static List<(DateTime From, DateTime To)>? Taken(int year)
    {
        // Indexed by end date. Include later finishes whose registration may already be open.
        var first = new DateTime(year, 1, 1);
        var after = first.AddYears(1);
        var events = DataTournaments.GetByDateRange(new(first.Ticks), new(after.AddYears(1).Ticks - 1), null)
            .Snapshot().Where(t => t is { HasSchedule: true })
            .Select(t => (From: new[] { LoanWatch.DateOf(t.DateRegistration), LoanWatch.DateOf(t.DateQualification),
                LoanWatch.DateOf(t.DateStart) }.Min(), To: LoanWatch.DateOf(t.DateEnd)))
            .Where(t => Overlap(first, after, t.From, t.To)).ToList();
        return events.Count == 0 ? null : events;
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

    /// <summary>The first match day of a January Cup or a May Cup, and whether it is the only one. Null if neither of its days is free.</summary>
    internal static (DateTime First, bool OneDay)? SmallDays(DateTime first, List<(DateTime From, DateTime To)> taken, DateTime today)
    {
        var days = new[] { first, first.AddDays(1) }.Where(d => d >= today && IsFree(d, d, taken)).ToList();
        return days.Count == 0 ? null : (days[0], days.Count == 1);
    }

    /// <summary>The January Cup or May Cup whose preparation has begun, if there is time left for it. It is already cancelled if it has no free day.</summary>
    private CupEdition? Small(CupEvent ev, DateTime today, Func<int, List<(DateTime From, DateTime To)>?> schedule)
    {
        var first = SmallFirst(ev, today.Year);
        if (!Cups || today < Opens(ev, today.Year) || today > first || Had(ev, today.Year)) return null;
        var taken = schedule(today.Year);
        if (taken == null && today < first) return null; // The club tournaments can still get their dates.
        var days = taken == null ? null : SmallDays(first, taken, today);
        // Without a free day it is over today, so that a backup from before today can still have one.
        var cup = new CupEdition { Event = ev, Year = today.Year, First = days?.First ?? today, OneDay = days?.OneDay ?? true };
        if (days == null) cup.Cancel(taken == null ? CupEnd.NoSchedule : CupEnd.Clash);
        else if (today >= cup.Lock) return null; // Switched on too late.
        else Prepare(cup, today, taken);
        return cup;
    }

    /// <summary>Gives an event whose squads are still open its field and its format as of today. An offer, a job and every choice stay. If the format changes,
    /// as for an event that an older version of Quality prepared, the target follows the new seed.</summary>
    private void Fill(CupEdition cup, List<(DateTime From, DateTime To)>? taken)
    {
        var before = cup.Format;
        cup.Provisional = Seeds(CupSquads.For(cup), cup.Event, cup.Lock);
        cup.Format = cup.Event == CupEvent.WorldCup && IsWide(cup.Provisional.Count) ? CupFormat.Wide : CupFormat.Squads;
        // With one day less both rounds of the qualifier are on 2 January. Without dates yet, or with even less time, the lock decides.
        if (cup.Event == CupEvent.WorldCup) cup.OneDay = cup.IsWide && taken != null && IsShort(cup.Year, taken);
        var country = cup.Coach != "" ? cup.Coach : cup.Offer;
        // A country missing at upgrade can return at lock with its old group-win target.
        if ((cup.Format != before || cup.IsWide && cup.Goal == CupGoal.GroupWin) && cup.Provisional.Find(t => t.Country == country) is { } team)
            cup.Goal = cup.Target(team.Seed);
    }

    private static bool IsShort(int year, List<(DateTime From, DateTime To)> taken) =>
        !IsFree(new(year, 1, 2), new(year, 1, 10), taken) && IsFree(new(year, 1, 2), new(year, 1, 9), taken);

    private void Prepare(CupEdition cup, DateTime today, List<(DateTime From, DateTime To)>? taken)
    {
        Fill(cup, taken);
        var club = GlobalValues.DataTeam;
        // Also on the day before the squads lock. The letter comes at once and can be answered until that day is over.
        if (club != null && today < cup.Lock) cup.Invite(CupSquads.Country(club.Country), TeamPage.PlaceOf(club), LastJob);
    }

    /// <summary>The event whose job offers and provisional squads begin today, if one does. A Masters is always over by 10 December. Only the January Cup
    /// can begin while another is on, see <see cref="Ahead"/>.</summary>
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
        if (cup == null) return Small(CupEvent.JanuaryCup, today, schedule) ?? Small(CupEvent.MayCup, today, schedule);
        Prepare(cup, today, schedule(cup.Year));
        return cup;
    }

    /// <summary>Whether the squads of an event that is still open can't be chosen any more, because it was off on the day they lock.</summary>
    /// <param name="seen">The last day the book was in use.</param>
    private static bool IsTooLate(CupEdition cup, DateTime today, DateTime seen, bool paused) =>
        today >= cup.Lock && (paused || today > cup.Lock || seen < cup.Lock.AddDays(-1));

    /// <summary>The event with a job that was taken and squads that can still be chosen, or null. It changes nothing, also in a book that isn't open.</summary>
    /// <param name="isOn">Whether an event is switched on.</param>
    internal CupEdition? WaitingJob(DateTime today, Func<CupEvent, bool> isOn) => new[] { Current, Ahead }.FirstOrDefault(c =>
        c is { Field: not null, Open: true, Job: CupJob.Accepted or CupJob.Chosen, Coach.Length: > 0 } && isOn(c.Event) && !IsTooLate(c, today, AsOf, Paused));

    // The current day can wait for Continue. Earlier days must be complete even after a missed mod save.
    internal void Advance(DateTime today, bool leaving, Func<int, List<(DateTime From, DateTime To)>?> schedule, Action<CupEdition, int>? report)
    {
        var (seen, paused) = (AsOf, Paused); // When it last ran, also for an event that only begins once another has ended today.
        if (Started == default) GiveStartingPoints(CupSquads.Countries("", CupEvent.WorldCup, today.Year), today);
        // One that an older version prepared goes on in the new format. One with its squads locked stays as it is to its end.
        foreach (var prepared in new[] { Current, Ahead })
            if (prepared is { Open: true, Format: CupFormat.First }) Fill(prepared, schedule(prepared.Year));
        AdvanceOne();
        while (Current == null && Ahead != null)
        {
            (Current, Ahead) = (Ahead, null);
            AdvanceOne();
        }
        // With a qualifier, the January Cup waits until it is known who is in the World Cup. Or a country could get an offer for both.
        if (Ahead != null || Current is not { Event: CupEvent.WorldCup, Open: false } world || world.IsWide && !world.IsGrouped) return;
        Ahead = Small(CupEvent.JanuaryCup, today, schedule);
        if (Ahead is not { End: not CupEnd.Playing } cancelled) return;
        Ahead = null;
        History.Add(cancelled);
        report?.Invoke(cancelled, 0);

        void AdvanceOne()
        {
            if (Current is { } resting && Rests(resting))
            {
                // Switched off, it rests. Once its days are over it makes room for the next event.
                (AsOf, Paused) = (today, true);
                if (today <= resting.Last) return;
                resting.Cancel(CupEnd.Lapsed);
            }
            // Nobody chose the squads at the start of the day they lock, so it is too late for this one. The Cup can have been off without a note of it
            // here: switched off in the main menu, or Quality was removed. The dates show that.
            if (Current is { Open: true } pending && IsTooLate(pending, today, seen, paused)) pending.Cancel(CupEnd.Lapsed);
            // A small cup that was switched off until its days were over is cancelled, as the question at its switch says. The other events are caught up.
            var over = paused && Current is { IsSmall: true, Open: false, End: CupEnd.Playing } missed && today > missed.Last;
            if (over) Current!.Cancel(CupEnd.Lapsed);
            (AsOf, Paused) = (today, false);
            Current ??= Upcoming(today, schedule);
            Play(today, leaving, schedule, over ? null : report); // Whoever switched it off knows.
        }
    }

    /// <summary>Locks the squads of the current event and plays what is due.</summary>
    private void Play(DateTime today, bool leaving, Func<int, List<(DateTime From, DateTime To)>?> schedule, Action<CupEdition, int>? report)
    {
        if (Current is not { } cup || cup.End == CupEnd.Playing && today < cup.Lock) return;

        if (cup.Open)
        {
            var taken = schedule(cup.Year);
            if (taken == null) cup.Cancel(CupEnd.NoSchedule);
            else if (cup.IsSmall)
            {
                // A club event may have been moved since it was prepared.
                // A January Cup prepared beside an older World Cup still has 9 and 10 January, even after its squad upgrade.
                var first = cup.Event == CupEvent.JanuaryCup && cup.First.Day is 9 or 10
                    ? new DateTime(cup.Year, 1, 9) : SmallFirst(cup.Event, cup.Year);
                if (SmallDays(first, taken, today) is not { } days) cup.Cancel(CupEnd.Clash);
                else
                {
                    (cup.First, cup.OneDay) = days;
                    if (today < cup.Lock) return;
                }
            }
            else
            {
                Fill(cup, taken); // Countries and club events may have changed since it was prepared.
                if (!IsFree(cup.FirstMatch, cup.Last, taken)) cup.Cancel(CupEnd.Clash);
            }
            if (cup.Open)
            {
                if (cup.IsSmall) Fill(cup, taken);
                cup.Draw(cup.Provisional.ToList(), World);
            }
        }
        try
        {
            // An injury since yesterday changes who plays, and so the training that counts.
            foreach (var team in cup.Field) if (cup.End == CupEnd.Playing) cup.Train(team);
            foreach (var day in cup.Days)
            {
                if (cup.End != CupEnd.Playing) break;
                var date = cup.DateOf(day);
                if (day > Until || date > today) break;
                // Before the question whether to wait: with both rounds on one day, a watched final comes after semi-finals that are already over.
                if (cup.IsDone(day)) continue;
                if (date == today && !leaving && !cup.PlayedLive(day) && (cup.OurDay(day) || Hold && !cup.IsRest(day))) break;
                if (cup.IsRest(day))
                {
                    if (!cup.RestReported) report?.Invoke(cup, day);
                    cup.RestReported = true;
                    continue;
                }
                var seed = unchecked(cup.Seed(World) * 101 + day * (cup.IsWide ? 100 : 10)); // Up to 16 matches on a day.
                // Publish the day's results together. A failed calculation leaves the whole day to retry.
                var results = cup.Games(day).Select(g =>
                {
                    var dice = seed++; // Also for a match that was watched, so that the others don't depend on it.
                    return cup.Live is { } live && live.Day == day && live.One == g.One.Country && live.Two == g.Two.Country
                        ? live : CupSeries.Play(cup, day, g.One, g.Two, dice);
                }).ToList();
                cup.Results.AddRange(results);
                cup.Live = null;
                cup.DrawAfterQualifier(World);
                report?.Invoke(cup, day);
            }
            if (cup.End == CupEnd.Playing && cup.IsComplete) cup.Finish();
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
        if (!Rests(cup)) report?.Invoke(cup, 0); // Whoever switched it off knows.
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
        if (json.RootElement.TryGetProperty("Format", out var format) && format.GetRawText() is not ("1" or "2")) return new() { IsNewer = true };
        return new() { Book = json.RootElement.Deserialize<CupBook>(options)! };
    }

    public override void Write(Utf8JsonWriter writer, CupFile value, JsonSerializerOptions options)
    {
        value.Book.Format = value.Book.IsNew ? 2 : 1;
        using var json = JsonSerializer.SerializeToDocument(value.Book, options);
        writer.WriteStartObject();
        foreach (var part in json.RootElement.EnumerateObject())
        {
            if (part.Name != nameof(CupBook.History))
            {
                part.WriteTo(writer);
                continue;
            }
            writer.WriteStartArray(part.Name);
            var i = 0;
            foreach (var cup in part.Value.EnumerateArray())
            {
                if (value.Book.History[i++] is { IsSmall: true }) cup.WriteTo(writer);
                else WriteShort(writer, cup);
            }
            writer.WriteEndArray();
        }
        writer.WriteEndObject();
    }

    // What no page shows of a past World Cup or Masters. Reading a file without them gives what an archived one has anyway.
    private static readonly HashSet<string> Unused = new()
    {
        nameof(CupFigures.OpeningKills), nameof(CupFigures.OpeningDeaths), nameof(CupFigures.MultiKills), nameof(CupFigures.Clutches), nameof(CupFigures.SniperKills),
        nameof(CupSeries.Chance), nameof(CupTeam.Automatic), nameof(CupPlayer.Rival)
    };

    /// <summary>Leaves out what is unused, and every empty list and null, which are what a new object starts with.</summary>
    private static void WriteShort(Utf8JsonWriter writer, JsonElement from)
    {
        if (from.ValueKind == JsonValueKind.Object)
        {
            writer.WriteStartObject();
            foreach (var part in from.EnumerateObject())
            {
                if (Unused.Contains(part.Name) || part.Value.ValueKind == JsonValueKind.Null || part.Value.ValueKind == JsonValueKind.Array && part.Value.GetArrayLength() == 0) continue;
                writer.WritePropertyName(part.Name);
                WriteShort(writer, part.Value);
            }
            writer.WriteEndObject();
        }
        else if (from.ValueKind == JsonValueKind.Array)
        {
            writer.WriteStartArray();
            foreach (var item in from.EnumerateArray()) WriteShort(writer, item);
            writer.WriteEndArray();
        }
        else from.WriteTo(writer);
    }
}
