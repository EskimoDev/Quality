using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

/// <summary>What someone does whose agreement about the IGL role you broke.</summary>
internal enum AfterBreak { NeverAgain, TwelveMonths, Off }

/// <summary>No new contract with a manager who broke an agreement, at any club. The setting is read each time, so a change also counts for old ones.</summary>
internal static partial class PersonCharacter
{
    private static void AttachBreaks()
    {
        // The game's buyout makes the contracts itself and asks no player.
        RosterBuyouts.WhyNot += (_, players) => WhyNotCore(players);
        RosterBuyouts.Confirming += offer => WhyNotCore(offer.PlayerIds.Snapshot().Select(id => DataPlayers.Get(id)));
        PersonSettings.Broken.SettingChanged += (_, _) => ChangeSections(sections => KeepWishes(sections.Break));
    }

    /// <summary>Before this part rests, as nobody would look at the wishes to leave after that.</summary>
    private static void DropWishes(BreakSection? breaks)
    {
        foreach (var broke in breaks?.List ?? new())
            if (DataPlayers.Get(broke.Person) is { } player) ClearWish(broke, player);
    }

    private static string? WhyNotCore(IEnumerable<DataPlayer?> players) =>
        players.FirstOrDefault(p => p != null && Refuses(p.Id)) is { } player ? WontSign(player) : null;

    internal static string WontSign(DataPlayer player) => $"{player.Nick}: {NoContract}";
    private static string NoContract => T($"No new contract at {GlobalValues.DataTeam.Name}");

    private static int Anniversary(int day) => (int)(Date(day).AddMonths(BreakMonths).Ticks / TimeSpan.TicksPerDay);
    private static bool Permanent(Broke broke) => broke.Lasting && PersonSettings.Broken.Value == AfterBreak.NeverAgain;

    private static Broke? BreakWith(string id) => PersonSettings.Broken.Value == AfterBreak.Off ? null :
        Current?.Sections?.Break?.List.Find(b => b.Person == id && (Permanent(b) || Today <= b.End));

    internal static bool Refuses(string id)
    {
        lock (Gate) return !Cheats.AreOffersAccepted && !Cheats.Loyal && Has(id) && (BreakWith(id) != null || ReleaseWith(id) != null);
    }

    /// <summary>For the player's page: the day the agreement was broken, and the last day of the refusal, or null for a lasting one.</summary>
    internal static (DateTime Since, DateTime? Until)? BrokenWith(string id)
    {
        lock (Gate) return Refuses(id) && BreakWith(id) is { } broke ? (Date(broke.Day), Permanent(broke) ? null : Date(broke.End)) : null;
    }

    /// <param name="deal">The agreement that was broken.</param>
    private static void AddBreak(BreakSection? breaks, Accord deal, int day, bool lasting)
    {
        var id = deal.Old;
        if (breaks == null) return;
        var before = breaks.List.Find(b => b.Person == id);
        if (before != null && Permanent(before)) return; // Nothing goes beyond that.
        breaks.List.RemoveAll(b => b.Person == id);
        var broke = new Broke
        {
            Person = id, Day = day, Lasting = lasting || before is { Lasting: true }, End = Anniversary(day), Wish = before?.Wish ?? 0
        };
        if (day < deal.From) broke.From = deal.From;
        else broke.Agreed = deal.New;
        breaks.List.Add(broke);
        if (DataPlayers.Get(id) is { } player) EndTalks(player);
    }

    /// <summary>Someone who never signs again also asks to leave, until a price is agreed. The wish has an end in the game, so it is looked at each day.</summary>
    private static void KeepWishes(BreakSection? breaks)
    {
        foreach (var broke in breaks?.List.Where(b => b.Lasting) ?? Array.Empty<Broke>())
        {
            if (DataPlayers.Get(broke.Person) is not { } player) continue;
            if (!SameSpell(broke, player)) EndPrice(broke);
            if (Own(player) && Refuses(player.Id) && Permanent(broke) && !IsPriced(broke))
            {
                if (People.AskToLeave(player, PlusNumbers.WishDays, TransferRequestReason.MoraleCollapse)) broke.Wish = player.WantsTransferExpiry.Ticks;
            }
            else ClearWish(broke, player);
        }
    }

    // A move while this part rested can have brought them back to the same club.
    private static bool SameSpell(Broke broke, DataPlayer player) =>
        broke.PriceClub == GlobalValues.TeamId && !player.Retired && player.TeamId == GlobalValues.TeamId && broke.Joined == player.JoinDate.Ticks;

    /// <summary>Whether a bid at the agreed price sells them. The letter shows the price for just as long.</summary>
    private static bool IsPriced(Broke broke) =>
        broke.Price > 0 && Today <= broke.PriceUntil && DataPlayers.Get(broke.Person) is { } player && SameSpell(broke, player) && Has(player.Id) && Permanent(broke);

    private static void EndPrice(Broke? broke)
    {
        if (broke != null) (broke.Price, broke.PriceUntil, broke.PriceClub, broke.Joined, broke.Accepted) = (0, 0, "", null, "");
    }

    /// <summary>Whether a price can be agreed now: they never sign again and are still yours.</summary>
    private static bool CanPrice(Broke broke) => IsOwn(broke.Person) && Refuses(broke.Person) && Permanent(broke) && !IsPriced(broke);

    // The game, or an open matter, can have put its own wish there since.
    private static void ClearWish(Broke broke, DataPlayer player)
    {
        if (broke.Wish != 0 && player.WantsTransfer && player.WantsTransferExpiry.Ticks == broke.Wish && player.WantsTransferReason == TransferRequestReason.MoraleCollapse)
            (player.WantsTransfer, player.WantsTransferExpiry, player.WantsTransferReason) = (false, default, TransferRequestReason.None);
        broke.Wish = 0;
    }

    /// <summary>The way out after a lasting break: the first bid at today's price or more is accepted. It can be agreed again once it is over.</summary>
    internal static bool AgreePrice(DataPlayer player, int price)
    {
        var done = false;
        ChangeSections(_ =>
        {
            if (BreakWith(player.Id) is not { } broke || !CanPrice(broke) || price <= 0 || price != player.TransferCost || !Offers.CanWatchBids) return;
            (broke.Price, broke.PriceUntil, broke.PriceClub, broke.Joined, broke.Accepted) = (price, Today + AgreementDays, GlobalValues.TeamId, player.JoinDate.Ticks, "");
            broke.Answer = nameof(Choice.Price); // It doesn't ask again once the price is over.
            ClearWish(broke, player);
            GameParts.Refresh();
            done = true;
        });
        return done;
    }
}
