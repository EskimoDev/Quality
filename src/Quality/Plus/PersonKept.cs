using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

internal static partial class PersonCharacter
{
    // After Monday's judgement, including a warning on the last day.
    internal static void AfterPlaces()
    {
        GameEvents.Signed += Signed;
        DayAdvance.After(Plugin.Id, () => Change(CheckKept));
    }

    private static void CheckKept(Book book)
    {
        if (PlacesRest) return;
        var club = Here(book);
        foreach (var player in GlobalValues.DataTeam.GetAllPlayers().Snapshot())
        {
            if (!Own(player)) continue;
            var terms = PlusContracts.For(player);
            var place = terms?.Promise.Place ?? PlusPlace.None;
            var member = club.For(player.Id);
            if (PlusPlaces.ShareOf(place) == 0 || terms?.Warned != null || Judging(player.Id))
            {
                member.KeptSince = 0;
                continue;
            }
            if (member.Mark) continue;
            if (member.KeptSince == 0 || member.KeptPlace != place)
                (member.KeptSince, member.KeptPlace, member.EnoughMaps) = (Today, place, false);
            var maps = PlusPlaces.MapsOf(player);
            if (maps.Of >= PlusNumbers.FewestMaps && maps.Played >= PlusPlaces.MapsFor(place, maps.Of)) member.EnoughMaps = true;
            if (!member.EnoughMaps || Today - member.KeptSince < AgreementDays) continue;
            member.Mark = true;
            Reward(player, MentalChangeReason.PromiseFulfilled);
            GameParts.Refresh();
        }
    }

    internal static (string What, string When)? Kept(string id)
    {
        lock (Gate) return Find(id) is { Mark: true } member
            ? (member.KeptPlace == PlusPlace.Starter ? T("Starting place kept for 26 weeks") : T("Rotation kept for 26 weeks"),
                T("Helps you once if you miss a deadline")) : null;
    }
}
