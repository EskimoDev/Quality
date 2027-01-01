using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using static Quality.CupPage;

namespace Quality;

/// <summary>The next edition of an event whose squads are still open, and who would be in it as of today. The one that is played now isn't it.</summary>
/// <param name="On">The day its squads lock, whose ranking counts.</param>
/// <param name="Teams">By seed. Of a CSWC with a qualifier also those who have to play it.</param>
/// <param name="Free">The places of a Masters that wait for the winner of a January Cup or a May Cup. The teams leave them free.</param>
internal sealed record CupNext(CupEvent Event, int Year, CupEdition? Cup, DateTime On, List<CupTeam> Teams, int Free)
{
    private static readonly CupEvent[] Small = { CupEvent.JanuaryCup, CupEvent.MayCup };

    internal static CupNext Of(CupBook book, CupEvent ev)
    {
        var now = Now(ev);
        var cup = now is { Open: true } ? now : null;
        var year = cup?.Year ?? CupBook.Following(ev, WorldCup.Today);
        var on = cup?.Lock ?? DayOf(ev, year);
        var teams = book.Seeds(Everyone(ev, year), ev, on);
        var free = ev == CupEvent.Masters ? Small.Count(small => IsToCome(book, small, year)) : 0;
        if (free > 0)
        {
            var sure = teams.Where(t => WonCup(book, t.Country, year) != null).ToList();
            var others = teams.Except(sure).Take(CupEdition.SizeOf(ev) - free - sure.Count).ToList();
            teams = teams.Where(t => sure.Contains(t) || others.Contains(t)).ToList();
        }
        return new(ev, year, cup, on, teams, free);
    }

    /// <summary>The countries for an edition. The same choice between rivals as on the event's own pages, so that the players aren't read again.</summary>
    private static List<CupTeam> Everyone(CupEvent ev, int year) => Countries(Now(ev) is { } now && (now.Year == year || !HasReplies(ev)) ? now.Keep : "", ev, year);

    /// <summary>Whether it is a CSWC of 32 countries with a qualifier.</summary>
    internal bool IsWide => Event == CupEvent.WorldCup && Teams.Count > CupEdition.SizeOf(Event);

    /// <summary>Those who have a place without a qualifier.</summary>
    internal List<CupTeam> Placed => IsWide ? Teams.Take(CupEdition.Invitees).ToList() : Teams;

    /// <summary>What the edition means for a country, and whether it has a chance to play in it as of today.</summary>
    internal (string Words, bool IsIn) For(CupBook book, string country)
    {
        var place = Teams.FindIndex(t => t.Country == country) + 1;
        if (place > 0)
        {
            if (IsWide && place > CupEdition.Invitees) return (T($"Qualifier as of today, place {place}"), true);
            if (Event == CupEvent.Masters && WonCup(book, country, Year) is { } won) return (T($"In as winner of the {EventName(won)}"), true);
            return (Event is CupEvent.WorldCup or CupEvent.Masters ? T($"In as of today, place {place}") : T("In as of today"), true);
        }
        if (Event is not (CupEvent.JanuaryCup or CupEvent.MayCup)) return (T("Not in as of today"), false);
        var all = Everyone(Event, Year);
        if (book.Ranking(all, On, false).Take(CupEdition.Invitees).Any(r => r.Team.Country == country)) return (T("Only for countries outside the first 16"), false);
        if (!book.Barred(all, Event, On).Contains(country)) return (T("Not in as of today"), false);
        return (Event == CupEvent.MayCup ? T("Not for countries in the CSWC or January Cup before it") : T("Not for countries in the CSWC before it"), false);
    }

    // The rules in words. They ask the same as CupBook.Seeds and CupBook.Barred.

    /// <summary>Who gets into an edition, whether it is over, on or still to come.</summary>
    /// <param name="cup">Null for one that isn't made yet.</param>
    internal static string Rule(CupBook book, CupEvent ev, int year, CupEdition? cup, bool wide)
    {
        if (ev == CupEvent.WorldCup)
            return wide ? T("Places 1 to 16, and 16 from the qualifier of places 17 to 48")
                : cup is { Open: false, Format: CupFormat.First } ? T("The 16 strongest fives") : T("The best 16 of the ranking");
        if (ev == CupEvent.Masters)
        {
            var on = cup?.Lock ?? DayOf(ev, year);
            bool Counts(CupEvent small) => IsToCome(book, small, year) || book.History.Exists(h => h.Event == small && h.Year == year && h.End == CupEnd.Finished && h.Lock < on);
            return (Counts(CupEvent.JanuaryCup), Counts(CupEvent.MayCup)) switch
            {
                (true, true) => T("January and May Cup winners, and the best of the ranking"),
                (true, false) => T("The January Cup winner, and the best of the ranking"),
                (false, true) => T("The May Cup winner, and the best of the ranking"),
                _ => T("The best eight of the ranking")
            };
        }
        var world = CupBook.IsWorldCupYear(year) && KeepsOut(book, CupEvent.WorldCup, year);
        var january = ev == CupEvent.MayCup && KeepsOut(book, CupEvent.JanuaryCup, year);
        return world && january ? T($"Four from outside the first 16, none from the {year} CSWC or January Cup")
            : world ? T($"Four from outside the first 16, none from the {year} CSWC")
            : january ? T($"Four from outside the first 16, none from the {year} January Cup")
            : T("The best four outside the first 16");
    }

    /// <summary>Whether the countries of an event can't enter a small cup later that year. One that was off, missed or cancelled keeps nobody out.</summary>
    private static bool KeepsOut(CupBook book, CupEvent before, int year) => book.Find(before, year) is { } cup
        ? cup.Open || cup.End is CupEnd.Playing or CupEnd.Finished || cup.Results.Count > 0
        : book.AsOf < DayOf(before, year) && WorldCup.IsOn(before);

    /// <summary>Whether a January Cup or a May Cup can still get a winner.</summary>
    private static bool IsToCome(CupBook book, CupEvent small, int year) => WorldCup.IsOn(small)
        && (book.Find(small, year) is { } cup ? cup.End == CupEnd.Playing : book.AsOf < DayOf(small, year));

    /// <summary>The small cup a country won in a year, or null.</summary>
    private static CupEvent? WonCup(CupBook book, string country, int year) =>
        book.History.Find(h => h.IsSmall && h.Year == year && h.End == CupEnd.Finished && h.Champion == country)?.Event;

    /// <summary>The days of an edition as a sentence has them. A Masters has none before 1 November.</summary>
    internal static string Days(CupEvent ev, int year, CupEdition? cup)
    {
        if (ev == CupEvent.Masters) return cup == null ? T($"End of {year}") : Between(cup.First, cup.Last);
        if (ev == CupEvent.WorldCup) return Between(WorldDays(year, cup).First, WorldDays(year, cup).Last);
        var first = cup?.First ?? CupBook.SmallFirst(ev, year);
        return cup is { OneDay: true } ? T($"{first:d MMMM yyyy}") : T($"{first.Day} and {first.AddDays(1):d MMMM yyyy}");
    }

    internal static string Between(DateTime first, DateTime last) => first == last ? T($"{first:d MMMM yyyy}")
        : first.Month == last.Month ? T($"{first.Day} to {last:d MMMM yyyy}") : T($"{first:d MMMM} to {last:d MMMM yyyy}");
}

/// <summary>One line of what comes next on International: a round of the event that is on, or a whole event.</summary>
/// <param name="Words">What it means for the player's country. Without one, who gets in.</param>
/// <param name="Faded">It isn't for the player's country.</param>
internal sealed record CupStep(DateTime At, string Date, CupEvent Event, int Year, string Stage, string Words, bool Faded)
{
    internal static List<CupStep> All(CupBook book) => EventsOf(book).Where(WorldCup.IsOn)
        .SelectMany(ev => Now(ev) is { Open: false, End: CupEnd.Playing } cup ? Rounds(cup) : new() { Whole(book, CupNext.Of(book, ev)) })
        .OrderBy(s => s.At).ToList();

    private static CupStep Whole(CupBook book, CupNext next)
    {
        var (ev, coach) = (next.Event, next.Cup is { Coach.Length: > 0 } own ? own.Coach : WorldCup.Coach);
        var (words, isIn) = coach != "" ? next.For(book, coach) : (CupNext.Rule(book, ev, next.Year, next.Cup, next.IsWide), true);
        var stage = ev == CupEvent.Masters ? T("Quarter-finals to final") : ev != CupEvent.WorldCup ? T("Semi-finals and final")
            : next.IsWide ? T("Qualifier to final") : T("Groups to final");
        return new(next.Cup?.FirstMatch ?? next.On, CupNext.Days(ev, next.Year, next.Cup), ev, next.Year, stage, words, !isIn);
    }

    /// <summary>What is left of the event that is on, without the match that the page shows above.</summary>
    private static List<CupStep> Rounds(CupEdition cup)
    {
        var steps = new List<CupStep>();
        var game = CupMatchDay.Next(cup);
        var us = cup.Coach == "" ? null : cup.Field.Find(t => t.Country == cup.Coach);
        var isIn = us != null && (game != null || CupMatchDay.StillIn(cup));
        var hasGroups = false;
        foreach (var day in cup.Days)
        {
            if (cup.IsRest(day) || cup.IsDone(day) || game?.Day == day) continue;
            var date = cup.DateOf(day);
            if (CupEdition.IsGroupDay(day) && !(isIn && cup.IsGrouped))
            {
                if (!hasGroups) Add(day, CupNext.Between(date, cup.DateOf(4)));
                hasGroups = true;
            }
            // Whoever has a place already has nothing to do in the qualifier.
            else if (!isIn || !CupEdition.IsQualifier(day) || cup.Status(us!) != CupEdition.CupStatus.In) Add(day, T($"{date:d MMMM yyyy}"));
        }
        return steps;

        void Add(int day, string date) => steps.Add(new(cup.DateOf(day), date, cup.Event, cup.Year, isIn ? OurStage(day) : RoundName(day),
            isIn ? ForUs(cup, us!, game, day) : us != null ? T("You are out") : Who(cup, day), us != null && !isIn));

        string OurStage(int day) => CupEdition.IsGroupDay(day) && !cup.IsGrouped ? T("Group stage") : CupOverview.StageOf(cup, new CupSeries { Day = day, One = us!.Country });
    }

    private static string RoundName(int day) => day switch
    {
        -2 => T("Qualifier, first round"), -1 => T("Qualifier, second round"), 5 => T("Round of 16"),
        6 => T("Quarter-finals"), 7 => T("Semi-finals"), 8 => T("Final"), _ => T("Group stage")
    };

    private static string ForUs(CupEdition cup, CupTeam us, (int Day, CupTeam Us, CupTeam Them)? game, int day)
    {
        if (CupEdition.IsQualifier(day)) return us.Seed <= CupEdition.Places ? T("If you lose in the first round") : T("If you win in the first round");
        if (CupEdition.IsGroupDay(day))
        {
            if (!cup.IsGrouped) return cup.Status(us) == CupEdition.CupStatus.In ? T("You have a place. The groups are drawn after the qualifier.") : T("If you get through the qualifier");
            var (one, two) = cup.Games(day).First(g => g.One.Country == us.Country || g.Two.Country == us.Country);
            return T($"Against {NameOf(one.Country == us.Country ? two.Country : one.Country)}");
        }
        if (cup.HasGroups && day == (cup.IsWide ? 5 : 6)) return T("If you finish in the top two of your group");
        if (game is { } now && now.Day == day - 1)
        {
            // Two neighbours in the bracket meet in the next round.
            var games = cup.Games(now.Day).ToList();
            var other = games.FindIndex(g => g.One.Country == us.Country || g.Two.Country == us.Country) ^ 1;
            if (other < games.Count) return T($"{NameOf(games[other].One.Country)} or {NameOf(games[other].Two.Country)}, if you beat {NameOf(now.Them.Country)}");
        }
        return day switch { 6 => T("If you win in the round of 16"), 7 => T("If you win the quarter-final"), _ => T("If you win the semi-final") };
    }

    private static string Who(CupEdition cup, int day)
    {
        // The last pairs are known a round before.
        if (day >= 7 && cup.Games(day).ToList() is { Count: > 0 } games) return string.Join(", ", games.Select(g => T($"{NameOf(g.One.Country)} v {NameOf(g.Two.Country)}")));
        return day switch
        {
            -2 => T("Places 17 to 48"),
            -1 => T("Losers of places 17 to 32, and winners of places 33 to 48"),
            5 => T("The top two of each group"),
            6 => cup.IsMasters ? T("All eight countries") : cup.IsWide ? T("Winners of the round of 16") : T("The top two of each group"),
            7 => T("Winners of the quarter-finals"), 8 => T("Winners of the semi-finals"),
            _ => cup.IsWide ? T("The first 16, and 16 from the qualifier") : T("All 16 countries")
        };
    }
}
