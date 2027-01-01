using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>
/// The stickers on a club's page and the trophy room, which are filled over several frames. What they show at the end is compared with what the
/// game makes with the option off, in the same career. They need the clean career "y3", with a few years of tournaments.
/// </summary>
internal static class StagesTests
{
    private const string Mod = "eskimodev.quality", Option = "FasterTrophies", Career = "y3";
    private const string Waiting = "Still reading past years.";
    private const int Trophies = 0, Stickers = 2; // In the list above the cups on a club's page.

    internal static void Register()
    {
        BuiltIn("stages: the stickers are the game's own", Mod, () => During(SameStickers), opens: true);
        BuiltIn("stages: the first sticker card comes before the last", Mod, () => During(FirstCard), opens: true);
        BuiltIn("stages: leaving the stickers halfway", Mod, () => During(LeaveStickers), opens: true);
        BuiltIn("stages: another section halfway through the stickers", Mod, () => During(SwitchSection), opens: true);
        BuiltIn("stages: switching off halfway through the stickers", Mod, () => During(StickersOff), opens: true);
        BuiltIn("stages: the trophy room is the game's own", Mod, () => During(SameRoom), opens: true);
        BuiltIn("stages: the first trophy comes before the last", Mod, () => During(FirstTrophy), opens: true);
        BuiltIn("stages: leaving the trophy room halfway", Mod, () => During(LeaveRoom), opens: true);
        BuiltIn("stages: a search typed halfway", Mod, () => During(TypeHalfway), opens: true);
        BuiltIn("stages: the chosen trophy and the camera stay", Mod, () => During(KeepView), opens: true);
        BuiltIn("stages: renewing the trophy room", Mod, () => During(RenewRoom), opens: true);
        BuiltIn("stages: switching off halfway through the trophy room", Mod, () => During(RoomOff), opens: true);
    }

    // The career, and the club to look at

    private static IEnumerable<Wait> During(Func<DataTeam, IEnumerable<Wait>> run)
    {
        SkipIf(!Directory.Exists(Path.Combine(SeparateSaves.Folder, $"Baseline-{Career}")), $"there is no clean career called {Career}");
        foreach (var wait in Fresh(Career)) yield return wait;
        Situation.Clear();
        int Podiums(DataTeam team) => TeamStatsDatabase.Get(team.Id) is { } stats ? Enumerable.Range(1, 3).Sum(place => stats.GetTotalPlaces(place)) : 0;
        var club = DataTeams.ERSTable().Snapshot().OrderByDescending(Podiums).First();
        SkipIf(Podiums(club) < 3, "no club has three trophies");
        try
        {
            foreach (var wait in run(club)) yield return wait;
        }
        finally
        {
            Hold(false);
            Single(false);
            StickerArt.Release(MainWindows._instance);
        }
        foreach (var wait in MainMenu()) yield return wait; // The next test loads its own career.
    }

    private static void Hold(bool hold) => TrainingPageTests.Ask("Frames", "set_HoldForTests", hold);
    private static void Single(bool single) => TrainingPageTests.Ask("Frames", "set_SingleForTests", single);
    private static bool IsPending(string type) => (bool)TrainingPageTests.Ask(type, "get_Pending")!;
    private static Wait Finished(string type) => Wait.Until(() => !IsPending(type), $"{type} to finish", 60f);

    // Stickers

    private const string InStickers = "StagedStickers";

    /// <summary>Gives the club a payout for tournaments of several years. They stay in memory, as these tests never save.</summary>
    private static void AddPayouts(DataTeam club)
    {
        var history = TeamStatsDatabase.Get(club.Id)._tournamentHistory.Snapshot().Distinct()
            .Select(id => DataTournaments.Get(id)).Where(t => t != null && !string.IsNullOrEmpty(t.LogoKey)).ToList();
        // Some of each year, so that the cards have to open more than one.
        var chosen = history.GroupBy(t => new DateTime(t.DateEnd.Ticks).Year).SelectMany(year => year.Take(3)).ToList();
        Check(chosen.Count >= 3, "the club has played fewer than three tournaments with a logo");
        var payouts = new Il2CppSystem.Collections.Generic.List<StickerPayout>();
        for (var i = 0; i < chosen.Count; i++)
        {
            var stickers = new Il2CppSystem.Collections.Generic.List<StickerShare>();
            stickers.Add(StickerMoney.MakeShare("", "", 0, 60_000 + i));
            payouts.Add(new StickerPayout
            {
                TournamentId = chosen[i].Id, TournamentName = chosen[i].Name, TeamId = club.Id, PaidDate = new(chosen[i].DateEnd.Ticks + i), StageReached = ViewershipStage.Semi,
                TotalViewers = 1_000_000 + i, Amount = 60_000 + i, Remaining = 1_000, Stickers = stickers,
                Matches = new Il2CppSystem.Collections.Generic.List<StickerPayoutMatch>(), History = new Il2CppSystem.Collections.Generic.List<StickerMonth>(),
            });
        }
        club.StickerPayouts = payouts;
    }

    private static OrganizationWindow Page(DataTeam club) => TeamNavigationTests.Organization(club) ?? throw new TestFailed("the club's page is not open");

    /// <summary>What the section shows: every object under it with its name and text, from the top.</summary>
    private static List<string> Section(DataTeam club)
    {
        var section = Page(club)._stickersSection;
        Check(section != null && section.gameObject.activeInHierarchy, "the stickers aren't shown");
        var holder = section!._holder;
        string Describe(Transform part) => string.Join("; ", part.GetComponentsInChildren<Transform>(false)
            .Select(t => t.GetComponent<TMP_Text>() is { } text ? $"{t.name}={text.text}" : t.name));
        return Enumerable.Range(0, holder.childCount).Select(i => holder.GetChild(i)).Where(c => c.gameObject.activeSelf && c.gameObject != section._empty).Select(Describe).ToList();
    }

    private static void Choose(DataTeam club, int section) => Page(club)._achievementsSectionDropdown.value = section;

    /// <summary>The page with the game's own cards, made in one go. Leaves the option on and another section open.</summary>
    private static IEnumerable<Wait> OwnStickers(DataTeam club, List<string> own)
    {
        AddPayouts(club);
        Set(Mod, Option, false);
        foreach (var wait in TeamNavigationTests.OpenOrganization(club)) yield return wait;
        Choose(club, Stickers);
        Check(!IsPending(InStickers), "cards are held back with the option off");
        yield return Wait.Pause(0.5f);
        own.AddRange(Section(club));
        Check(own.Count >= 1 + club.StickerPayouts.Count, $"the game shows {own.Count} parts for {club.StickerPayouts.Count} payouts");
        Choose(club, Trophies);
        Set(Mod, Option, true);
        Page(club).SetupAchievementsSection(); // As if the page had just been opened, so nothing counts as built.
        yield return Wait.Pause(0.2f);
    }

    private static void SameParts(List<string> own, DataTeam club, string when)
    {
        var shown = Section(club);
        Same(own.Count, shown.Count, $"the parts of the section {when}");
        for (var i = 0; i < own.Count; i++) Same(own[i], shown[i], $"part {i + 1} of the section {when}");
    }

    private static IEnumerable<Wait> SameStickers(DataTeam club)
    {
        var own = new List<string>();
        foreach (var wait in OwnStickers(club, own)) yield return wait;
        Choose(club, Stickers);
        Check(IsPending(InStickers), "the cards were all made at once");
        yield return Finished(InStickers);
        yield return Wait.Pause(0.5f);
        SameParts(own, club, "made in stages");
        // Finished, so it counts as built. Leaving frees the pictures of all stickers when nobody else shows any, and then the game itself makes the section again.
        Check(!Page(club)._stickersSection.IsStale, "a finished section doesn't count as built");
        Choose(club, Trophies);
        yield return Wait.Pause(0.2f);
        Choose(club, Stickers);
        yield return Finished(InStickers);
        yield return Wait.Pause(0.5f);
        SameParts(own, club, "opened again");
    }

    /// <summary>Opens the section and stops after its first card.</summary>
    private static IEnumerable<Wait> Halfway(DataTeam club, List<string> own)
    {
        foreach (var wait in OwnStickers(club, own)) yield return wait;
        Hold(true);
        Single(true);
        Choose(club, Stickers);
        yield return Wait.Pause(0.2f);
        var before = Section(club);
        Same(own.Count - club.StickerPayouts.Count, before.Count, "the parts that are there before the first card");
        Same(own[0], before[0], "the sums above the cards while they are still missing");
        Hold(false);
        yield return Wait.Until(() => Section(club).Count > before.Count, "the first card", 20f);
        Hold(true);
        yield return Wait.Pause(0.2f);
        var shown = Section(club);
        Check(shown.Count < own.Count && IsPending(InStickers), $"all {own.Count} parts came at once");
        for (var i = 0; i < shown.Count; i++) Same(own[i], shown[i], $"part {i + 1} halfway");
    }

    private static IEnumerable<Wait> FirstCard(DataTeam club)
    {
        var own = new List<string>();
        foreach (var wait in Halfway(club, own)) yield return wait;
        Hold(false);
        yield return Finished(InStickers);
        yield return Wait.Pause(0.2f);
        SameParts(own, club, "after a pause halfway");
    }

    private static IEnumerable<Wait> LeaveStickers(DataTeam club)
    {
        var own = new List<string>();
        StickerArt.Retain(MainWindows._instance); // Somebody else shows stickers, so the pictures stay and the game sees no reason to make the section again.
        foreach (var wait in Halfway(club, own)) yield return wait;
        MainWindows._instance.SwitchWindows("home");
        yield return Wait.Until(() => !IsPending(InStickers), "the cards to be given up with the page", 5f);
        Hold(false);
        MainWindows._instance.GoBack();
        yield return Wait.Until(() => TeamNavigationTests.Organization(club) != null, "the club's page after going back", 10f);
        Choose(club, Stickers); // The game may open the page with the same section or with the cups.
        yield return Finished(InStickers);
        yield return Wait.Pause(0.5f);
        SameParts(own, club, "after leaving halfway");
    }

    private static IEnumerable<Wait> SwitchSection(DataTeam club)
    {
        var own = new List<string>();
        StickerArt.Retain(MainWindows._instance); // Somebody else shows stickers, so the pictures stay and the game sees no reason to make the section again.
        foreach (var wait in Halfway(club, own)) yield return wait;
        Choose(club, Trophies);
        yield return Wait.Until(() => !IsPending(InStickers), "the cards to be given up with the section", 5f);
        Hold(false);
        yield return Wait.Pause(0.5f);
        Choose(club, Stickers); // The page still says it has built this section. Only its number says otherwise.
        Check(IsPending(InStickers), "a section left halfway counts as built");
        yield return Finished(InStickers);
        yield return Wait.Pause(0.5f);
        SameParts(own, club, "after another section");
    }

    private static IEnumerable<Wait> StickersOff(DataTeam club)
    {
        var own = new List<string>();
        foreach (var wait in Halfway(club, own)) yield return wait;
        Set(Mod, Option, false);
        yield return Wait.Until(() => !IsPending(InStickers), "the game's own cards, even while held", 20f);
        yield return Wait.Pause(0.5f);
        SameParts(own, club, "after switching off");
    }

    // The trophy room

    private const string InRoom = "StagedTrophies";

    private static TrophyRoomWindow? Current => MainWindows._instance._currentWindow?.TryCast<TrophyRoomWindow>();
    private static TrophyRoomWindow Room => Current is { } room && room.gameObject.activeInHierarchy ? room : throw new TestFailed("the trophy room is not open");

    private static string Describe(TrophyRoomEntry e) => string.Join("|", e.TournamentId, e.TournamentName, e.LogoKey, e.Place, e.Tier, e.CupId, e.DateEnd.Ticks, e.IsLan,
        e.City, e.Country, e.Money, e.MvpId, e.OpponentTeamId, e.Featured, e.Rank);

    private static List<string> Shelves(TrophyRoomShelves shelves) => shelves.Featured.Snapshot().Select(Describe).Append("-").Concat(shelves.Minor.Snapshot().Select(Describe)).ToList();

    /// <summary>All shelves, those the filter lets through, their order in the 3D room, and what can be filtered by.</summary>
    private static List<string> Contents()
    {
        var room = Room;
        return Shelves(room._all).Append("filtered").Concat(Shelves(room._shelves)).Append("order").Concat(room._order.Snapshot().Select(Describe))
            .Append("stage").Concat(room._stage._entries.Snapshot().Select(Describe))
            .Append($"tiers {string.Join(",", room._tiers.Snapshot())} years {string.Join(",", room._years.Snapshot())} places {string.Join(",", room._places.Snapshot())}")
            .Append($"{room._shown}|{room._count.text}|{room._hint.text}|{room._empty.gameObject.activeSelf}|{room._empty.text}").ToList();
    }

    private static void SameRooms(List<string> own, string when)
    {
        var shown = Contents();
        Same(own.Count, shown.Count, $"the lines about the room {when}");
        for (var i = 0; i < own.Count; i++) Same(own[i], shown[i], $"line {i + 1} about the room {when}");
    }

    private static IEnumerable<Wait> Open(DataTeam club)
    {
        foreach (var wait in TeamNavigationTests.OpenOrganization(club)) yield return wait;
        Page(club).OpenTrophyRoom();
        yield return Wait.Until(() => Current is { } room && room.gameObject.activeInHierarchy, "the trophy room", 20f);
        Same(club.Id, Room._team?.Id, "the club of the trophy room");
    }

    /// <summary>The room the game makes in one go. Leaves the option on and the room closed.</summary>
    private static IEnumerable<Wait> OwnRoom(DataTeam club, List<string> own, string typed = "")
    {
        Set(Mod, Option, false);
        foreach (var wait in Open(club)) yield return wait;
        Check(!IsPending(InRoom), "the room is searched in stages with the option off");
        var years = Room._all.Featured.Snapshot().Concat(Room._all.Minor.Snapshot()).Select(e => new DateTime(e.DateEnd.Ticks).Year).Distinct().Count();
        SkipIf(years < 2, "the club has trophies of one year only");
        foreach (var wait in Type(typed)) yield return wait;
        own.AddRange(Contents());
        MainWindows._instance.SwitchWindows("home");
        yield return PageReady("home", 0.5f);
        Set(Mod, Option, true);
    }

    private static IEnumerable<Wait> Type(string words)
    {
        if (words.Length > 0) Room._search.text = words;
        yield return Wait.Pause(1f); // The game waits a moment after the last letter.
    }

    private static int Count => Room._all.Featured.Count + Room._all.Minor.Count;

    /// <summary>Opens the room and stops after its first trophies.</summary>
    private static IEnumerable<Wait> RoomHalfway(DataTeam club)
    {
        Hold(true);
        foreach (var wait in Open(club)) yield return wait;
        Check(IsPending(InRoom), "nothing is left to read");
        Same(0, Count, "trophies before anything was read");
        Same(club.Id, Room._team?.Id, "the club of the empty room");
        Check(Room._empty.gameObject.activeInHierarchy, "the waiting line is hidden");
        Same(Waiting, Room._empty.text, "the line in the empty room");
        Hold(false);
        yield return Wait.Until(() => Count > 0, "the first trophy", 30f);
        Hold(true);
        yield return Wait.Pause(0.2f);
        Check(IsPending(InRoom), "all trophies came at once");
        Same(Waiting, Room._hint.text, "the line below the first trophies");
    }

    private static IEnumerable<Wait> SameRoom(DataTeam club)
    {
        var own = new List<string>();
        foreach (var wait in OwnRoom(club, own)) yield return wait;
        var fills = (int)TrainingPageTests.Ask(InRoom, "get_Fills")!;
        foreach (var wait in Open(club)) yield return wait;
        yield return Finished(InRoom);
        yield return Wait.Pause(0.5f);
        SameRooms(own, "filled in stages");
        Same(2, (int)TrainingPageTests.Ask(InRoom, "get_Fills")! - fills, "how often the room was filled");
    }

    private static IEnumerable<Wait> FirstTrophy(DataTeam club)
    {
        var own = new List<string>();
        foreach (var wait in OwnRoom(club, own)) yield return wait;
        foreach (var wait in RoomHalfway(club)) yield return wait;
        List<TrophyRoomEntry> All() => Room._all.Featured.Snapshot().Concat(Room._all.Minor.Snapshot()).ToList();
        var first = All().Select(e => e.TournamentId).ToHashSet();
        Hold(false);
        yield return Finished(InRoom);
        yield return Wait.Pause(0.5f);
        Check(Count > first.Count, "nothing came after the first trophies");
        Check(first.Contains(All().OrderByDescending(e => e.DateEnd.Ticks).First().TournamentId), "the newest trophy wasn't among the first");
        SameRooms(own, "after a pause halfway");
    }

    private static IEnumerable<Wait> LeaveRoom(DataTeam club)
    {
        var own = new List<string>();
        foreach (var wait in OwnRoom(club, own)) yield return wait;
        foreach (var wait in RoomHalfway(club)) yield return wait;
        MainWindows._instance.SwitchWindows("home");
        yield return Wait.Until(() => !IsPending(InRoom), "the search to be given up with the room", 5f);
        Hold(false);
        yield return Wait.Pause(0.5f);
        MainWindows._instance.GoBack();
        yield return Wait.Until(() => Current is { } room && room.gameObject.activeInHierarchy, "the trophy room after going back", 10f);
        yield return Finished(InRoom);
        yield return Wait.Pause(0.5f);
        SameRooms(own, "after leaving halfway");
    }

    private static IEnumerable<Wait> TypeHalfway(DataTeam club)
    {
        var plain = new List<string>();
        foreach (var wait in OwnRoom(club, plain)) yield return wait;
        // A word from the oldest trophy, which isn't in the room yet when it is typed.
        foreach (var wait in Open(club)) yield return wait;
        yield return Finished(InRoom);
        var oldest = Room._all.Featured.Snapshot().Concat(Room._all.Minor.Snapshot()).OrderBy(e => e.DateEnd.Ticks).First().TournamentName;
        MainWindows._instance.SwitchWindows("home");
        yield return PageReady("home", 0.5f);

        var own = new List<string>();
        foreach (var wait in OwnRoom(club, own, oldest)) yield return wait;
        foreach (var wait in RoomHalfway(club)) yield return wait;
        foreach (var wait in Type(oldest)) yield return wait;
        Check(IsPending(InRoom), "typing ended the search for trophies");
        if (Room._order.Count == 0) Same(Waiting, Room._empty.text, "the line when nothing matches so far");
        Hold(false);
        yield return Finished(InRoom);
        yield return Wait.Pause(0.5f);
        Same(oldest, Room._search.text, "the words in the search");
        Check(Room._order.Snapshot().Any(e => e.TournamentName == oldest), "the filter doesn't show the trophy that came later");
        // The first of them can be another one, as the player's own stays.
        Same(string.Join("\n", own.Take(own.Count - 1)), string.Join("\n", Contents().Take(own.Count - 1)), "the filtered room");
    }

    private static IEnumerable<Wait> KeepView(DataTeam club)
    {
        foreach (var wait in OwnRoom(club, new())) yield return wait;
        foreach (var wait in RoomHalfway(club)) yield return wait;
        var chosen = Room._order.Count - 1;
        var id = Room._order[chosen].TournamentId;
        Room.Show(chosen, true); // Close up, as after a click.
        Room.ZoomBy(-1f);
        yield return Wait.Pause(0.5f);
        float Beside() => Room._stage._targetX - Mathf.Clamp(Room._stage._slots[Room._shown].transform.localPosition.x, Room._stage._minX, Room._stage._maxX);
        var (distance, beside) = (Room._stage._targetDistance, Beside());
        Hold(false);
        yield return Finished(InRoom);
        Same(id, Room._order[Room._shown].TournamentId, "the chosen trophy");
        Same(Room._shown, Room._stage._selected, "the trophy with the light on it");
        Check(Mathf.Abs(Room._stage._targetDistance - distance) < 0.01f, $"the camera went from {distance} to {Room._stage._targetDistance}");
        Check(Mathf.Abs(Beside() - beside) < 0.01f, $"the camera moved by {Beside() - beside} along the trophy");
        var focus = Room._stage._focus[Room._shown];
        Check(Mathf.Abs(Room._stage._targetLookY - (focus.Bottom + focus.Top) / 2f) < 0.01f, "the camera doesn't look at the middle of the trophy any more");
    }

    private static IEnumerable<Wait> RenewRoom(DataTeam club)
    {
        var own = new List<string>();
        foreach (var wait in OwnRoom(club, own)) yield return wait;
        foreach (var wait in RoomHalfway(club)) yield return wait;
        MainWindows._instance.RenewCurrentWindow();
        Check(IsPending(InRoom) && Count > 0, "renewing halfway emptied the room or ended the search");
        Same(Waiting, Room._hint.text, "the line after renewing halfway");
        Hold(false);
        yield return Finished(InRoom);
        yield return Wait.Pause(0.5f);
        SameRooms(own, "renewed halfway");

        // A full room is read again without a word, and stays as it is if nothing has changed.
        var fills = (int)TrainingPageTests.Ask(InRoom, "get_Fills")!;
        Hold(true);
        MainWindows._instance.RenewCurrentWindow();
        Check(IsPending(InRoom), "renewing a full room reads nothing");
        SameRooms(own, "while a full one is read again");
        Hold(false);
        yield return Finished(InRoom);
        SameRooms(own, "after a full one was read again");
        Same(fills, (int)TrainingPageTests.Ask(InRoom, "get_Fills")!, "how often the unchanged room was filled");

        // One too few, as after a new trophy.
        var row = Room._all.Featured.Count > 0 ? Room._all.Featured : Room._all.Minor;
        row.RemoveAt(row.Count - 1);
        MainWindows._instance.RenewCurrentWindow();
        yield return Finished(InRoom);
        yield return Wait.Pause(0.5f);
        Same(fills + 1, (int)TrainingPageTests.Ask(InRoom, "get_Fills")!, "how often the changed room was filled");
        SameRooms(own, "with the missing trophy back");
    }

    private static IEnumerable<Wait> RoomOff(DataTeam club)
    {
        var own = new List<string>();
        foreach (var wait in OwnRoom(club, own)) yield return wait;
        foreach (var wait in RoomHalfway(club)) yield return wait;
        Set(Mod, Option, false);
        yield return Wait.Until(() => !IsPending(InRoom), "the game's own search, even while held", 20f);
        yield return Wait.Pause(0.5f);
        SameRooms(own, "after switching off");
    }
}
