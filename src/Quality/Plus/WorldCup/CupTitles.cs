using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;

namespace Quality;

/// <summary>A national event that a player's country won with them in its squad. A substitute has the title too.</summary>
internal sealed record CupWin(CupEvent Event, int Year, string Country, bool Mvp)
{
    /// <summary>Such as "World Cup 2028".</summary>
    internal string Name => Event switch
    {
        CupEvent.WorldCup => T($"CSWC {Year}"),
        CupEvent.Masters => T($"Nations Masters {Year}"),
        _ => T($"{CupPage.ShortName(Event)} {Year}")
    };

    /// <summary>For a table with a column for the year.</summary>
    internal string WithCountry => Event switch
    {
        CupEvent.WorldCup => T($"CSWC, with {Translations.Country(Country)}"),
        CupEvent.Masters => T($"Nations Masters, with {Translations.Country(Country)}"),
        _ => T($"{CupPage.ShortName(Event)}, with {Translations.Country(Country)}")
    };

    internal Cell Logo => CupLists.LogoOf(Event);
}

/// <summary>The international titles of players, from the finished events of the career. It only reads.</summary>
internal static class CupTitles
{
    /// <summary>The World Cups first, the newest first within each. The MVP of an event is always one of its winners.</summary>
    /// <param name="until">Leaves out what was won after this day.</param>
    internal static List<CupWin> Of(string playerId, DateTime? until = null) => WorldCup.Past
        .Where(cup => (until == null || cup.Last <= until.Value.Date) && cup.Field.Find(t => t.Country == cup.Champion) is { } champion && champion.Squad.Any(p => p.Id == playerId))
        .Select(cup => new CupWin(cup.Event, cup.Year, cup.Champion, cup.Mvp == playerId))
        .OrderBy(win => win.Event).ThenByDescending(win => win.Year).ToList();

    /// <summary>Such as "2 Nations Masters".</summary>
    internal static string CountOf(CupEvent ev, int count) => ev switch
    {
        CupEvent.Masters => T(count, "1 Nations Masters", $"{count} Nations Masters"),
        CupEvent.JanuaryCup => T(count, "1 January Cup", $"{count} January Cups"),
        CupEvent.MayCup => T(count, "1 May Cup", $"{count} May Cups"),
        _ => T(count, "1 CSWC", $"{count} CSWCs")
    };
}
