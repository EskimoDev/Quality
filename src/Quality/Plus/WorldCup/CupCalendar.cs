using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using UnityEngine;
using static Quality.CardParts;
using static Quality.CupPage;
using static Quality.TrainingPage;

namespace Quality;

/// <summary>The year on one page: when national teams play, and the last days to sign the club up for a tournament.</summary>
internal static class CupCalendar
{
    private const int Most = 7; // Rows in a month.

    private sealed record Entry(DateTime Day, string Days, string Name, bool National);

    internal static void Draw(Transform into, CupBook book)
    {
        const float row = 31f, width = 370f, height = 264f;
        var today = WorldCup.Today;
        var year = today.Year;
        var legend = T("National teams in green     /     Club sign-up days in white");
        Head(into, T($"Season {year}"), year % 2 == 0 && year >= 2028 ? legend : legend + "     /     " + T($"Next CSWC in {CupBook.Next(today)}"));
        var national = National(book, year);
        var clubs = SignUps(year);
        for (var month = 1; month <= 12; month++)
        {
            var first = new DateTime(year, month, 1);
            var panel = PanelAt(into, (month - 1) % 4 * 390f, 76f + (month - 1) / 4 * (height + 14f), width, height, T($"{first:MMMM}"));
            panel.name = "Cup month";
            var ours = national.Where(n => n.Day.Month == month).ToList();
            var theirs = clubs.Where(c => c.Day.Month == month).ToList();
            var room = Most - ours.Count;
            var shown = theirs.Count > room ? theirs.Take(room - 1).ToList() : theirs;
            var rows = ours.Concat(shown).OrderBy(r => r.Day).ThenByDescending(r => r.National).ToList();
            for (var i = 0; i < rows.Count; i++)
            {
                var entry = rows[i];
                var line = RowAt(panel, i, 42f + i * row, width, row);
                line.name = entry.National ? "Cup national day" : "Cup sign-up";
                OneLine(line, entry.Days, 17f, entry.National ? Good : Soft, 16f, 0f, 92f, row, bold: entry.National, least: Least);
                OneLine(line, entry.Name, 17f, entry.National ? Good : White, 114f, 0f, width - 130f, row, bold: entry.National, least: Least);
            }
            if (shown.Count < theirs.Count) OneLine(panel, T($"{theirs.Count - shown.Count} more"), 16f, Soft, 114f, 42f + rows.Count * row, width - 130f, row);
            if (rows.Count == 0) OneLine(panel, T("No sign-ups"), 17f, Soft, 16f, 42f, width - 32f, row);
        }
    }

    /// <summary>Every national event of a year that is played, was played or can still be.</summary>
    private static List<Entry> National(CupBook book, int year)
    {
        var all = new List<Entry>();
        List<(DateTime From, DateTime To)>? taken = null;
        var read = false;
        foreach (var ev in EventsOf(book))
        {
            var cup = book.Find(ev, year);
            if (cup != null ? cup.End is CupEnd.Playing or CupEnd.Finished && (cup.End == CupEnd.Finished || WorldCup.IsOn(ev)) : IsStillToCome(ev, year))
            {
                if (cup != null) Add(ev, cup.FirstMatch, cup.Last);
                else if (ev == CupEvent.WorldCup) Add(ev, WorldDays(year, null).First, WorldDays(year, null).Last);
                else
                {
                    // Nothing is made yet, so the dates are the ones that are free as of today.
                    if (!read) (taken, read) = (CupBook.Taken(year), true);
                    if (taken == null) continue;
                    if (ev == CupEvent.Masters)
                    {
                        if (CupBook.FreeDays(year, taken) is { } start) Add(ev, start, start.AddDays(2));
                    }
                    else if (CupBook.SmallDays(CupBook.SmallFirst(ev, year), taken, WorldCup.Today) is { } days)
                        Add(ev, days.First, days.OneDay ? days.First : days.First.AddDays(1));
                }
            }
        }
        return all;

        void Add(CupEvent ev, DateTime first, DateTime last) => all.Add(new(first, first == last ? $"{first.Day}"
            : first.Month == last.Month ? $"{first.Day}–{last.Day}" : T($"{first:d MMM}–{last:d MMM}"), ShortName(ev), true));
    }

    private static bool IsStillToCome(CupEvent ev, int year) => WorldCup.IsOn(ev) && CupBook.Following(ev, WorldCup.Today) == year;

    /// <summary>The club tournaments the player is in or could be invited to, and the Majors, in the order they matter.</summary>
    private static List<Entry> SignUps(int year)
    {
        if (GlobalValues.DataTeam is not { } club) return new();
        // Listed by their last day, so look a little further than the year.
        return DataTournaments.GetByDateRange(new(new DateTime(year, 1, 1).Ticks), new(new DateTime(year + 1, 2, 1).Ticks - 1), null).Snapshot()
            .Where(t => t is { HasSchedule: true }).Select(t => (Tournament: t, Day: LoanWatch.DateOf(t.DateRegistration))).Where(t => t.Day.Year == year)
            .Select(t => (t.Day, Name: t.Tournament.Name ?? "", Rank: t.Tournament.IsParticipant ? 0 : Invitations.WouldInvite(t.Tournament, club) ? 1
                : t.Tournament.Tier == TournamentType.Major ? 2 : 3))
            .Where(t => t.Rank < 3).OrderBy(t => t.Rank).ThenBy(t => t.Day).Select(t => new Entry(t.Day, $"{t.Day.Day}", t.Name, false)).ToList();
    }
}
