using QualityLib;

namespace Quality;

internal static class ClubMoveNotes
{
    internal static void Attach()
    {
        ClubMove.Before += (_, _) => PlusContracts.ChangeClub();
        ClubMove.After += (old, _) => PersonCharacter.ChangeClub(old.Id);
        ClubMove.After += Finances.ChangeClub;
        ClubMove.After += (_, _) => RosterSale.Sync();
        ClubMove.After += (_, _) =>
        {
            // Saved players belong to the manager. Keep the last look too, so a move makes no news about them.
            var notes = Notes.Kept.Value;
            notes.Told.Clear();
            notes.Loans.Clear();
            notes.LoansSeen = default;
            notes.LoanSeats.Clear();
            notes.FarewellsDue.Clear();
            notes.ShownMatch = "";
            notes.ShownChance = 0;
            notes.Training = new();
            notes.Squads = new();
            SquadMoves.Look();
            Deal.Forget();
            PlusCharacter.ClearMaps();
            EmailCards.Refresh();
        };
    }
}

internal static partial class PersonCharacter
{
    internal static void ChangeClub(string old) => Change(book =>
    {
        _leading = null;
        if (book.Clubs.Remove(old, out var club))
            foreach (var (id, member) in club.Members)
                if (DataPlayers.Get(id) is { } player) ClearWish(member, player);

        // The same checks as on opening a career. Each section knows which letters and requests
        // are for this club. Friendships and rivalries between players have a life of their own.
        Resume(book);
        Reconcile(book);
        Watch(book);
    });
}
