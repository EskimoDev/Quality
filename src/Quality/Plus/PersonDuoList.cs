using System;
using QualityLib;

namespace Quality;

/// <summary>The pairs that are friends from the start, by the game's own ids. The birth date has to fit too, so nobody else gets a partner by accident.</summary>
internal static class PersonDuoList
{
    private readonly record struct Known(string Id, DateTime Born);

    private static readonly (Known One, Known Other)[] Pairs =
    {
        (new("NioK", new(1997, 2, 16)), new("m9NEzY", new(2005, 5, 1))),
        (new("dnok", new(2007, 1, 25)), new("maegrixx", new(2003, 6, 3))),
        (new("zyvox", new(2000, 11, 9)), new("arxen", new(1993, 2, 22)))
    };

    /// <summary>The other one's id, or null if this isn't one of them or one of the two isn't in this career.</summary>
    internal static string? PartnerOf(string id)
    {
        foreach (var (one, other) in Pairs)
            if (one.Id == id || other.Id == id) return Plays(one) && Plays(other) ? one.Id == id ? other.Id : one.Id : null;
        return null;
    }

    private static bool Plays(Known known) => DataPlayers.Get(known.Id) is { Retired: false } player && LoanWatch.DateOf(player.BirthDate) == known.Born;
}
