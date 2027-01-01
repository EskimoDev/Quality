using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;
using static Quality.CupPage;
using static Quality.CupSquadTab;
using static Quality.TrainingPage;

namespace Quality;

/// <summary>
/// The squad of the country the player coaches, below the head of the Squad tab. Until the squads lock, each of the seven places can be given to
/// somebody else. Afterwards starters and substitutes can change places before each match.
/// </summary>
internal static class CupOwnSquad
{
    private const float Wide = 1100f, RightAt = 1118f, RightWide = PageWide - RightAt;
    private const float ClubAt = 276f, ClubEnd = 520f, AgeAt = 524f, AbilityAt = 602f, RoleAt = 700f, NoteAt = 798f, NoteWide = 146f, ButtonAt = 952f, ButtonWide = 131f;
    private const float LowerAt = 533f, LowerHigh = 362f;
    private const int MostShown = 60; // Drawing hundreds of candidates would take a while with every click.

    /// <summary>The place that was opened with a click, by its player, or by its number if nobody has it. It belongs to one squad, see <see cref="Key"/>.</summary>
    private static (string Of, string Id, int Place)? _open;

    /// <summary>The next drawing opens the usual place again.</summary>
    internal static void Forget() => _open = null;

    private static string Key(CupEdition cup) => $"{cup.Event} {cup.Year} {cup.Coach} {cup.Open}";

    internal static void Draw(Transform into, CupEdition cup, CupTeam team)
    {
        var panel = PanelAt(into, 0f, 64f, Wide, PanelHigh);
        CountryAt(panel, team, 18f, 2f, 250f, HeadHigh, true, 24f);
        Columns(panel, HeadHigh);
        SubstitutesAt(panel);
        if (cup.Open) Before(into, panel, cup, team);
        else During(into, panel, cup, team);
    }

    // Before the lock

    private static void Before(Transform into, Transform panel, CupEdition cup, CupTeam team)
    {
        var ids = CupSquads.Places(team);
        var ownChoice = cup.Squad.Count > 0;
        var open = OpenPlace();
        for (var i = 0; i < CupSquads.Size; i++)
        {
            var place = i;
            RectTransform line;
            if (i < ids.Count)
            {
                var player = Of(ids[i]);
                line = PlayerLine(panel, player, i, PlaceY(i), Wide, RowHigh, Good);
                line.name = i < 5 ? "Cup player" : "Cup substitute";
                if (ownChoice && !player.IsAutomatic) Note(line, T("Picked by hand"), Orange);
                else Note(line, FriendIn(player.Id, ids), Soft);
            }
            else
            {
                line = RowAt(panel, i, PlaceY(i), Wide, RowHigh);
                line.name = "Cup empty";
                OneLine(line, T("Empty"), 20f, Soft, 70f, 0f, 200f, RowHigh, least: Least);
            }
            if (i == open) End(line, T("Choose below"), Orange);
            else SmallButton(line, T("Change"), () => Open(cup, place < ids.Count ? ids[place] : "", place), ButtonColor.Cyan, ButtonAt, 8f, 32f, 16f, ButtonWide).Rect.name = "Cup change";
        }

        var box = PanelAt(into, RightAt, 64f, RightWide, 201f, T("Your squad"));
        var hand = ownChoice ? team.Squad.Count(p => !p.IsAutomatic) : 0;
        OneLine(box, T($"{ids.Count} of {CupSquads.Size} chosen"), 24f, White, 18f, 48f, 206f, 42f, bold: true, least: Least);
        if (hand > 0) OneLine(box, T(hand, "1 picked by hand", $"{hand} picked by hand"), 18f, Orange, 228f, 48f, 176f, 42f, TextAlignmentOptions.MidlineRight, least: Least).Rect.name = "Cup by hand";
        var days = (cup.Lock - WorldCup.Today).Days;
        OneLine(box, T(days, $"Can be changed until {cup.Lock:d MMMM}, 1 day left", $"Can be changed until {cup.Lock:d MMMM}, {days} days left"), 18f, Soft, 18f, 90f, 386f, 36f, least: Least);
        var back = SmallButton(box, T("Back to automatic squad"), () =>
        {
            Forget();
            if (!WorldCup.Automatic()) TooLate();
        }, ButtonColor.Blue, 18f, 138f, 44f, 17f, 386f);
        back.Rect.name = "Cup automatic";
        back.Enabled = ownChoice || cup.Keep != "";

        var five = ids.Take(5).Select(Of).ToList();
        var leader = five.Find(p => p.Id == cup.Leader) ?? five.Find(p => DataPlayers.Get(p.Id) is { IsIGL: true }) ?? five[0]; // As the lock settles it.
        LeaderAt(into, five, leader.Id, id => { if (!WorldCup.Lead(id)) TooLate(); });

        Candidates();

        CupPlayer Of(string id) => team.Players.Find(p => p.Id == id)!;

        int OpenPlace()
        {
            if (_open is not { } saved || saved.Of != Key(cup)) return CupSquads.Size - 1;
            if (saved.Id != "") return ids.IndexOf(saved.Id) is >= 0 and var at ? at : CupSquads.Size - 1;
            return saved.Place >= ids.Count && saved.Place < CupSquads.Size ? saved.Place : CupSquads.Size - 1;
        }

        void Candidates()
        {
            var now = open < ids.Count ? ids[open] : "";
            var end = Title(into, now == "" ? T("Candidates for the empty place") : T($"Candidates in place of {NickOf(now)}"), 0f, 492f, PageWide) + 24f;
            OneLine(into, T("At most three from one club, no two rivals. Friends play better together."), 18f, Soft, end, 490f, PageWide - end, 38f, TextAlignmentOptions.MidlineRight, least: Least);
            var lower = PanelAt(into, 0f, LowerAt, PageWide, LowerHigh);
            const float head = 43f, row = 52f;
            ColumnAt(lower, T("Player"), 20f, 240f, head);
            Columns(lower, head);
            if (open >= 5 && now != "")
                OneLine(lower, T("Leave this place empty"), 18f, LinkBlue, NoteAt, 2f, 1518f - NoteAt, head, TextAlignmentOptions.MidlineRight, least: Least).Clickable(() =>
                {
                    _open = (Key(cup), "", CupSquads.Size - 1); // The other substitute moves up.
                    if (!WorldCup.Clear(open)) TooLate();
                }).Rect.name = "Cup leave empty";

            // A substitute can become a starter, and is then first in the list. Those who have retired aren't worth a line.
            var all = team.Players.Where(p => p.Cut != CupCut.Retired && (open < 5 ? ids.IndexOf(p.Id) is < 0 or >= 5 : !ids.Contains(p.Id)))
                .OrderByDescending(p => ids.Contains(p.Id)).ThenByDescending(p => p.Rating).ToList();
            var shown = all.Take(MostShown).ToList();
            var more = all.Count - shown.Count;
            if (all.Count == 0) Lines(lower, T("No other players available."), 19f, Soft, 20f, head, 800f, row);
            var others = ids.Where(id => id != now).ToList();
            var list = CupRoad.ListIn(lower, PageWide, head, LowerHigh - head - 6f, (shown.Count + (more > 0 ? 1 : 0)) * row);
            for (var i = 0; i < shown.Count; i++)
            {
                var player = shown[i];
                var why = CupSquads.Obstacle(team, player.Id, open, CupRelationships.AreRivals);
                var line = PlayerLine(list, player, i, i * row, PageWide - 20f, row, why == null ? White : Soft, why != null);
                line.name = "Cup candidate";
                if (why is { } obstacle)
                {
                    OneLine(line, WhyNot(player, obstacle.Cut, obstacle.Rival), 18f, Orange, NoteAt, 0f, 440f, row, least: Least).Rect.name = "Cup why";
                    OneLine(line, T("Can't be chosen"), 18f, Soft, 1250f, 0f, 268f, row, TextAlignmentOptions.MidlineRight, least: Least);
                    continue;
                }
                OneLine(line, ids.Contains(player.Id) ? T("Substitute") : ownChoice && player.IsAutomatic ? T("In the automatic squad") : FriendIn(player.Id, others), 18f, Soft, NoteAt, 0f, 440f, row, least: Least);
                SmallButton(line, T("Choose"), () => Choose(player.Id), ButtonColor.Green, 1386f, 9f, 34f, 16f, 132f).Rect.name = "Cup choose";
            }
            if (more > 0) OneLine(list, T(more, "1 more player, rated lower", $"{more} more players, rated lower"), 18f, Soft, 20f, shown.Count * row, 800f, row, least: Least);
        }

        void Choose(string id)
        {
            var before = _open;
            _open = (Key(cup), id, open); // It stays open with whoever has it now.
            if (WorldCup.Put(id, open)) return;
            _open = before;
            TooLate();
        }
    }

    private static string WhyNot(CupPlayer player, CupCut cut, string rival) => cut switch
    {
        CupCut.Rival => T($"Rival of {NickOf(rival)}"),
        CupCut.Club => DataTeams.Get(player.Club) is { } club ? T($"Three from {club.Name} already") : T("Would be the fourth from one club"),
        CupCut.Declined => T("Doesn't want to play this time"),
        _ => Health(player.Id)
    };

    // After the lock

    private static void During(Transform into, Transform panel, CupEdition cup, CupTeam team)
    {
        var today = WorldCup.Today;
        var ids = CupSquads.Places(team);
        var players = ids.Select(id => team.Players.Find(p => p.Id == id)!).ToList();
        var next = CupMatchDay.Next(cup);
        var isIn = next != null || CupMatchDay.StillIn(cup);
        var hasBench = ids.Count > 5;
        var maySwap = isIn && hasBench && cup.MaySwap(today);
        var replaced = isIn ? CupSquads.Replaced(cup, team) : new();
        var open = maySwap ? OpenPlace() : -1;
        var plays = next is { } match && cup.DateOf(match.Day) == today ? T("Plays today") : T("Plays next");
        for (var i = 0; i < players.Count; i++)
        {
            var player = players[i];
            var line = PlayerLine(panel, player, i, PlaceY(i), Wide, RowHigh, Good);
            line.name = i < 5 ? "Cup player" : "Cup substitute";
            var unfit = IsUnfit(player);
            if (unfit) Note(line, Health(player.Id), Orange);
            if (i < 5)
            {
                if (!unfit) Note(line, FriendIn(player.Id, ids), Soft);
                if (i == open) End(line, T("Choose below"), Orange);
                else if (maySwap) SmallButton(line, T("Change"), () => Open(cup, player.Id, -1), ButtonColor.Cyan, ButtonAt, 8f, 32f, 16f, ButtonWide).Rect.name = "Cup change";
                continue;
            }
            CupPlayer? instead = replaced.Find(r => r.In == player).Out;
            if (unfit)
            {
                if (open >= 0) End(line, T("Can't be chosen"), Soft);
            }
            else if (instead != null && (open < 0 || players[open] == instead))
            {
                Note(line, T("Best substitute"), Soft);
                End(line, plays, Good);
            }
            else
            {
                Note(line, instead != null ? T($"Plays for {NickOf(instead.Id)}") : FriendIn(player.Id, ids), Soft);
                if (open >= 0) SmallButton(line, T("Choose"), () => Swap(players[open].Id, player.Id), ButtonColor.Green, ButtonAt, 8f, 32f, 16f, ButtonWide).Rect.name = "Cup choose";
            }
        }

        NextMatch();
        var five = CupSquads.Playing(cup, team);
        LeaderAt(into, five, CupSeries.LeaderOf(cup, team), next is not { } game ? null : id =>
        {
            if (CalendarController.Instance is { IsDayInProgress: true } || CupLive.IsPlaying || WorldCup.Current != cup || CupMatchDay.Next(cup)?.Day != game.Day)
            {
                TooLate();
                return;
            }
            cup.Leader = id;
            WorldCup.Edited();
            CupPage.Refresh();
        });
        Ratings(into, cup, team.Country, players);

        int OpenPlace()
        {
            if (_open is { } saved && saved.Of == Key(cup) && ids.IndexOf(saved.Id) is >= 0 and < 5 and var at) return at;
            return players.FindIndex(0, 5, IsUnfit);
        }

        void Swap(string starter, string substitute)
        {
            Forget();
            if (!WorldCup.Swap(starter, substitute)) TooLate();
        }

        void NextMatch()
        {
            var stage = next is { } known ? CupOverview.StageOf(cup, new CupSeries { Day = known.Day, One = team.Country }) : T("Next match");
            var box = PanelAt(into, RightAt, 64f, RightWide, 201f, stage);
            box.name = "Cup next match";
            if (next is { } game)
            {
                CountryAt(box, team, 18f, 46f, 178f, 38f, true, 20f);
                OneLine(box, T("vs"), 17f, Soft, 196f, 46f, 34f, 38f, TextAlignmentOptions.Midline, least: Least);
                CountryAt(box, game.Them, 232f, 46f, 174f, 38f, size: 20f);
                OneLine(box, T($"{cup.DateOf(game.Day):d MMMM yyyy}"), 17f, Soft, 18f, 84f, 220f, 32f, least: Least);
                OneLine(box, cup.OneMap(game.Day) ? T("One map") : T("Best of three"), 17f, Soft, 240f, 84f, 164f, 32f, TextAlignmentOptions.MidlineRight, least: Least);
            }
            else Lines(box, CupMatchDay.Waiting(cup), 17f, White, 18f, 46f, 386f, 68f);
            if (isIn && CupMatchDay.WhoPlays(cup, team) is { Length: > 0 } note) Lines(box, note, 17f, Orange, 18f, 116f, 386f, 40f).Rect.name = "Cup who plays";
            var words = !isIn ? "" : !hasBench ? T("Your squad has no substitutes.") : maySwap ? T("You can swap players until the match starts.") : T("You can swap players again tomorrow.");
            if (words != "") Lines(box, words, 17f, Soft, 18f, 156f, 386f, 38f);
        }
    }

    private static bool IsUnfit(CupPlayer player) => DataPlayers.Get(player.Id) is { } known && CupLeave.IsUnfit(known);

    /// <summary>What each of the seven did in every match so far. Up to nine matches fit, with the opponent's name below the flag if there are many.</summary>
    private static void Ratings(Transform into, CupEdition cup, string country, List<CupPlayer> players)
    {
        var end = Title(into, T("Matches and rating so far"), 0f, 492f, PageWide) + 24f;
        OneLine(into, T("Total rating is the average of the matches played."), 18f, Soft, end, 490f, PageWide - end, 38f, TextAlignmentOptions.MidlineRight, least: Least);
        var panel = PanelAt(into, 0f, LowerAt, PageWide, LowerHigh);
        var matches = cup.Results.Where(m => m.Has(country)).OrderBy(m => m.Day).ToList();
        if (matches.Count == 0)
        {
            Lines(panel, T("No matches yet. The ratings are here after the first one."), 19f, Soft, 20f, 0f, 1000f, 60f).Rect.name = "Cup no ratings";
            return;
        }
        const float head = 55f, row = 43f, from = 260f, countAt = 1196f, totalAt = 1330f;
        var width = Mathf.Min(212f, (countAt - from) / matches.Count);
        var stacked = width < 150f;
        ColumnAt(panel, T("Player"), 20f, 230f, head);
        ColumnAt(panel, T("Matches"), countAt, 124f, head, true);
        ColumnAt(panel, T("Total rating"), totalAt, 188f, head, true);
        for (var i = 0; i < matches.Count; i++)
        {
            var other = matches[i].One == country ? matches[i].Two : matches[i].One;
            if (cup.Field.Find(t => t.Country == other) is not { } team) continue;
            var cell = Fill(panel, Color.clear, from + i * width, 0f, width, head).Rect;
            cell.name = "Cup opponent";
            if (stacked)
            {
                NativeUi.Flag(cell, FlagOf(team)).Place((width - 30f) / 2f, 2f, 30f, 30f);
                OneLine(cell, NameOf(other), 15f, Soft, 3f, 30f, width - 6f, 22f, TextAlignmentOptions.Midline, least: Least);
            }
            else CountryAt(cell, team, 18f, 2f, width - 24f, head, size: 17f, faded: true);
        }
        for (var i = 0; i < players.Count; i++)
        {
            var id = players[i].Id;
            var line = RowAt(panel, i, head + i * row, PageWide, row);
            line.name = "Cup rating";
            OneLine(line, NickOf(id), 19f, White, 20f, 0f, 230f, row, bold: true, least: Least);
            var (count, ratings) = (0, new List<double>());
            for (var j = 0; j < matches.Count; j++)
            {
                var figures = matches[j].Maps.SelectMany(m => m.Players).Where(p => p.Id == id && p.Country == country && p.Rounds > 0).ToList();
                if (figures.Count > 0 || !matches[j].IsWalkover && matches[j].PlayedFor(country).Contains(id)) count++;
                var words = "-";
                if (figures.Count > 0)
                {
                    ratings.Add(CupFigures.Total(figures).Rating);
                    words = Averages.Two(ratings[^1]);
                }
                OneLine(line, words, 19f, words == "-" ? Soft : White, from + j * width, 0f, width, row, TextAlignmentOptions.Midline);
            }
            OneLine(line, $"{count}", 19f, White, countAt, 0f, 124f, row, TextAlignmentOptions.Midline);
            OneLine(line, ratings.Count == 0 ? "-" : Averages.Two(ratings.Average()), 20f, ratings.Count == 0 ? Soft : Good, totalAt, 0f, 188f, row, TextAlignmentOptions.Midline, bold: true);
        }
    }

    // Parts of both

    private static void Open(CupEdition cup, string id, int place)
    {
        _open = (Key(cup), id, place);
        CupPage.Refresh();
    }

    private static void TooLate()
    {
        Messages.Show(T("This can't be changed any more."));
        CupPage.Refresh();
    }

    private static void Columns(Transform panel, float height)
    {
        ColumnAt(panel, T("Club"), ClubAt + 46f, 190f, height);
        ColumnAt(panel, T("Age"), AgeAt, 72f, height, true);
        ColumnAt(panel, T("Ability"), AbilityAt, 88f, height, true);
        ColumnAt(panel, T("Role"), RoleAt, 90f, height);
    }

    private static RectTransform PlayerLine(Transform into, CupPlayer player, int index, float y, float width, float height, Color ability, bool faded = false)
    {
        var known = DataPlayers.Get(player.Id);
        var line = RowAt(into, index, y, width, height, known == null ? null : () => GamePages.OpenPlayer(known));
        PlayerAt(line, player, height, ClubAt, ClubEnd, faded);
        OneLine(line, T($"{player.Rating:0.0}"), 20f, ability, AbilityAt, 0f, 88f, height, TextAlignmentOptions.Midline).Rect.name = "Cup ability";
        if (known == null) return line;
        OneLine(line, $"{known.Age}", 19f, faded ? Soft : White, AgeAt, 0f, 72f, height, TextAlignmentOptions.Midline);
        OneLine(line, RoleOf(known), 18f, faded ? Soft : White, RoleAt, 0f, 90f, height, least: Least);
        return line;
    }

    private static void Note(Transform line, string text, Color color)
    {
        if (text != "") OneLine(line, text, 18f, color, NoteAt, 0f, NoteWide, RowHigh, least: Least).Rect.name = "Cup note";
    }

    /// <summary>Words in the place of the button.</summary>
    private static void End(Transform line, string text, Color color) =>
        OneLine(line, text, 18f, color, ButtonAt, 0f, ButtonWide, RowHigh, TextAlignmentOptions.Midline, least: Least).Rect.name = "Cup words";

    private static string FriendIn(string id, List<string> ids) => CupRelationships.PartnerOf(id) is { } friend && ids.Contains(friend) ? T($"Friend of {NickOf(friend)}") : "";

    private static string Health(string id) => (DataPlayers.Get(id) is { } player ? Training.AbsenceOf(player) : null) switch
    {
        { Reason: AbsenceReason.Injured, Until: { } until } => T($"Injured until {until:d MMMM}"),
        { Reason: AbsenceReason.Sick, Until: { } until } => T($"Ill until {until:d MMMM}"),
        { Reason: AbsenceReason.Injured } => T("Injured"),
        { Reason: AbsenceReason.Sick } => T("Ill"),
        _ => T("Injured or ill")
    };

    /// <param name="choose">Null if there is no match to lead in.</param>
    private static void LeaderAt(Transform into, List<CupPlayer> five, string leader, Action<string>? choose)
    {
        var box = PanelAt(into, RightAt, 279f, RightWide, 206f, T("In-game leader"));
        var at = Math.Max(0, five.FindIndex(p => p.Id == leader));
        if (DataPlayers.Get(five[at].Id) is { } player) NativeUi.Portrait(box, player).Place(12f, 50f, 152f, 152f);
        var list = SmallList(box, five.Select(p => NickOf(p.Id)).ToList(), at, i => choose?.Invoke(five[i].Id), 176f, 78f, 226f, 40f);
        list.Rect.name = "Cup leader";
        if (choose == null) list.Enabled = false;
        NativeUi.Badge(box, T("IGL"), ButtonColor.Cyan).Place(176f, 136f);
    }
}
