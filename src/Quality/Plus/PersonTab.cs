using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.PersonCharacter;

namespace Quality;

/// <summary>The Personality tab on a player's page. It only reads: looking here never teaches the manager anything.</summary>
internal static class PersonTab
{
    private const float Gap = 24f, Head = 41f, Top = 174f, Row = 46f, Bond = 72f, Pad = 4f, Side = 16f;
    private static ModPage? _page;

    internal static void Attach()
    {
        _page = ModPages.Add(Plugin.Id, "player-personality",
            page => page.Player is { } player ? T($"{player.Nick} · Personality") : T("Personality"), Draw);
        PlayerTabs.Add(Plugin.Id, T("Personality"), Open, () => Active && PersonSettings.Texts.Value);
    }

    internal static void Open(DataPlayer player) => _page?.Open(player);

    /// <summary>After something the two views show has changed.</summary>
    internal static void Redraw()
    {
        GameParts.Refresh();
        _page?.Refresh();
        CupPage.RelationshipsChanged();
    }

    /// <summary>What can be done about this player, the same links on both views.</summary>
    internal static List<(string Caption, Action Click)> Actions(DataPlayer player)
    {
        var id = player.Id;
        var links = new List<(string, Action)>();
        var agree = PriceLetter(id);
        if (Hidden(id))
        {
            links.Add((T("Show"), () => { Hide(id, false); Redraw(); }));
            if (agree != null) links.Add((T("Agree a price"), agree));
            return links;
        }

        var matter = First(player);
        if (Neutral(id)) links.Add((T("Undo neutral"), () => { SetNeutral(id, false); Redraw(); }));
        else if (Cheats.SetsNeutral) links.Add((T("Set to neutral"), () => NativeUi.Ask(T($"Set {player.Nick} to neutral?"),
            T("From now on the ordinary rules apply to every new question.") + (matter?.Missed is { } date
                ? " " + T($"The answer of {date:d MMMM yyyy} stays until this matter is closed.") : ""), () =>
            {
                if (DataPlayers.Get(id)?.Pointer != player.Pointer || !Cheats.SetsNeutral) return;
                SetNeutral(id, true);
                Redraw();
            })));
        links.Add((T("Hide"), () => { Hide(id, true); Redraw(); }));
        if (agree != null) links.Add((T("Agree a price"), agree));
        if (Cheats.Partners && HasNoPartner(id)) links.Add((T("Name a partner"), () => PersonDuoWindow.Choose(player)));
        if (CanNameRival(player)) links.Add((T("Name a rival"), () => PersonDuoWindow.ChooseRival(player)));
        return links;
    }

    internal static string KindOf(Feeling level) => level switch
    {
        Feeling.Best => T("Best friend"),
        Feeling.Friend => T("Friend"),
        Feeling.Rival => T("Rival"),
        _ => T("Nemesis")
    };

    // A link in the game's blue. Returns where the next one to the left ends.
    internal static float Link(RectTransform box, string caption, Action click, float end, float y, float height, Action<NativeText>? look = null)
    {
        var label = Words(box, $"<u>{caption}</u>", end - 300f, y, 300f, height, right: true);
        look?.Invoke(label);
        CardParts.Tmp(label).color = CardParts.Hex(0x4CBBFF);
        var width = CardParts.WidthOf(label);
        label.Place(end - width, y, width, height).Clickable(click);
        return end - width - 24f;
    }

    private static NativeText Words(RectTransform box, string text, float x, float y, float width, float height, float size = 18f, Tone tone = Tone.Normal, bool right = false)
    {
        var label = NativeUi.Text(box, text, size, tone).Place(x, y, width, height);
        var words = CardParts.Tmp(label);
        words.alignment = right ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft;
        (words.fontSizeMax, words.fontSizeMin, words.enableAutoSizing) = (size, size * .75f, true);
        return label;
    }

    private static void Draw(ModPage page, Panel panel)
    {
        if (page.Player is not { } player || !Active || !PersonSettings.Texts.Value) return;
        if (!Has(player.Id)) { panel.Note(T("No findings yet.")); return; }
        panel.Box(area => Draw(area, player));
    }

    private static float Draw(RectTransform area, DataPlayer player)
    {
        var id = player.Id;
        var width = (area.rect.width - Gap) / 2f;
        var (left, right) = (0f, 0f);
        var (hidden, neutral) = (Hidden(id), Neutral(id));
        DrawType();
        if (hidden) return left;
        DrawClub();
        DrawBonds();
        DrawOpen();
        DrawWishes();
        var history = WordLines(player).Where(r => r.What != "").Concat(IglLines(id)).Concat(MoveLines(id)).ToList();
        if (Kept(id) is { } kept) history.Add(kept);
        if (history.Count > 0) Table(T("History"), width + Gap, ref right, history.Select(r => (r.What, r.When, (Action?)null)).ToList());
        return Mathf.Max(left, right);

        RectTransform Section(string title, float x, ref float y, float height)
        {
            NativeUi.Heading(area, title).Place(x, y);
            var box = NativeUi.Panel(area).Place(x, y + Head, width, height).Rect;
            y += Head + height + Gap;
            return box;
        }

        void Stripe(RectTransform box, int row, float y, float height)
        {
            if (row % 2 == 0) CardParts.Fill(box, CardParts.Hex(0x0C1018, .45f), Pad, y, width - 2f * Pad, height);
        }

        void Table(string title, float x, ref float y, List<(string What, string When, Action? Open)> rows)
        {
            var box = Section(title, x, ref y, rows.Count * Row + 2f * Pad);
            for (var i = 0; i < rows.Count; i++)
            {
                var (what, when, open) = rows[i];
                var top = Pad + i * Row;
                Stripe(box, i, top, Row);
                var room = width - 2f * Side;
                var taken = 0f;
                if (when != "")
                {
                    var date = Words(box, when, Side, top, room, Row, 16f, Tone.Soft, true);
                    taken = Mathf.Min(CardParts.WidthOf(date), room * .65f);
                    date.Place(Side + room - taken, top, taken, Row);
                    taken += 13f;
                }
                var line = Words(box, what, Side, top, room - taken, Row);
                if (open != null) CardParts.AsLink(line, open);
            }
        }

        void DrawType()
        {
            var y = left;
            var box = Section(T("Personality"), 0f, ref left, Top);
            var end = width;
            foreach (var (caption, click) in Actions(player)) end = Link(area, caption, click, end, y, 38f);
            NativeUi.Photo(box, player).Place(8f, 6f, 162f, 162f);
            var wide = width - 184f - Side;
            Words(box, $"<b>{player.Nick}</b>", 184f, 12f, wide, 36f, 25f);
            if (hidden)
            {
                var lines = IglLines(id).Select(r => r.What).Prepend(T("Hidden")).ToList();
                for (var i = 0; i < lines.Count && i < 3; i++) Words(box, lines[i], 184f, 53f + i * 36f, wide, 32f);
            }
            else if (neutral) Words(box, T("From now on the ordinary rules apply to every new question."), 184f, 53f, wide, 64f);
            else if (TypeOf(player) is var (word, meaning, by))
            {
                Words(box, word, 184f, 53f, wide, 32f, 22f);
                Words(box, meaning, 184f, 89f, wide, 32f);
                Words(box, by, 184f, 125f, wide, 32f, 16f, Tone.Soft);
            }
            else
            {
                Words(box, T("Type not known yet"), 184f, 53f, wide, 32f, 22f);
                Words(box, T("The psychologist reports on the squad and academy."), 184f, 89f, wide, 32f);
                Words(box, T("No findings yet."), 184f, 125f, wide, 32f, 16f, Tone.Soft);
            }
        }

        void DrawClub()
        {
            var box = Section(T("At the club"), width + Gap, ref right, Top);
            var club = string.IsNullOrEmpty(player.TeamId) ? null : DataTeams.Get(player.TeamId);
            if (club == null) { Words(box, T("Free agent"), 24f, 12f, width - 48f, 36f, 25f); return; }
            NativeUi.Logo(box, club).Place(24f, 31f, 112f, 112f);
            var wide = width - 160f - Side;
            Words(box, $"<b>{club.Name}</b>", 160f, 12f, wide, 36f, 25f);
            // Only your own players' mood is known to you.
            if (!DataTeam.IsOwnedByUser(club.Id) || player.MentalStatus is not { } mood) return;
            Words(box, StopSkip.NameOf(mood.CurrentStatus), 160f, 53f, wide, 32f, 22f);
            if (mood._history is { Count: > 0 } changes) Words(box, ChangeText(changes[changes.Count - 1]), 160f, 89f, wide, 32f);
            Words(box, TransferText(player), 160f, 125f, wide, 32f, 17f, player.WantsTransfer ? Tone.Normal : Tone.Soft);
        }

        void DrawBonds()
        {
            var relations = Relations(id);
            if (relations.Count == 0) return;
            var box = Section(T("Friends and rivals"), 0f, ref left, relations.Count * Bond + 2f * Pad);
            for (var i = 0; i < relations.Count; i++)
            {
                var (level, other, why, since, going) = relations[i];
                var y = Pad + i * Bond;
                Stripe(box, i, y, Bond);
                NativeUi.Photo(box, other).Place(14f, y + 4f, Bond - 8f, Bond - 8f);
                var x = Bond + 22f;
                var kind = Words(box, KindOf(level), x, y + 2f, width - x, 34f, 20f);
                var nick = Words(box, $"<u>{other.Nick}</u>", x, y + 2f, width - x, 34f, 20f);
                CardParts.Tmp(nick).color = CardParts.Hex(0x4CBBFF);
                nick.Place(x + CardParts.WidthOf(kind) + 16f, y + 2f, CardParts.WidthOf(nick), 34f).Clickable(() => GamePages.OpenPlayer(other));
                Words(box, why, x, y + 36f, width * .6f - x, 34f);
                Words(box, since, width * .6f, y + 2f, width * .4f - Side, 34f, 16f, Tone.Soft, true);
                var end = width - Side;
                if (level > Feeling.None && Cheats.Partners)
                {
                    end = Link(box, T("Remove"), () => PersonDuoWindow.Remove(player, other), end, y + 36f, 34f);
                    if (level == Feeling.Best) end = Link(box, T("Change"), () => PersonDuoWindow.Choose(player), end, y + 36f, 34f);
                }
                if (level < Feeling.None)
                {
                    if (Cheats.Rivals) end = Link(box, T("Remove"), () => PersonDuoWindow.RemoveRival(player, other), end, y + 36f, 34f);
                    if (TalkState(id, other.Id) is { } next)
                    {
                        if (next == "") end = Link(box, T("Talk to both"), () => PersonDuoWindow.TalkToBoth(player, other, level), end, y + 36f, 34f);
                        else
                        {
                            var wait = Words(box, next, 0f, y + 36f, 300f, 34f, 16f, Tone.Soft, true);
                            var taken = CardParts.WidthOf(wait);
                            wait.Place(end - taken, y + 36f, taken, 34f);
                            end -= taken + 24f;
                        }
                    }
                }
                Words(box, going, width * .6f, y + 36f, Mathf.Max(0f, end - width * .6f), 34f, 16f, Tone.Normal, true);
            }
        }

        void DrawOpen()
        {
            var rows = new List<(string What, string When, Action? Open)>();
            var matter = First(player);
            if (matter != null)
            {
                rows.Add((matter.What, T($"{matter.Date:d MMMM yyyy}"), matter.Open));
                rows.Add((matter.Outcome, "", null));
                if (matter.Detail != "") rows.Add((matter.Detail, matter.Result, null));
            }
            var chance = AcademyLines(id, out var openChance);
            rows.AddRange(chance.Select((r, i) => (r.What, r.When, i == 0 ? openChance : null)));
            rows.AddRange(RequestLines(id).Select(r => (r.What, r.When, (Action?)null)));
            if (DataTeam.IsOwnedByUser(player.TeamId ?? ""))
            {
                foreach (var promise in DataTalks.Promises.Snapshot())
                {
                    if (promise.AuthorId != id) continue;
                    rows.Add((T("Promise in Talk"), promise.FinishDate.Ticks > 0 ? T($"By {LoanWatch.DateOf(promise.FinishDate):d MMMM yyyy}") : "", null));
                    rows.Add((PromiseExtention.GetDescription(promise), "", null));
                }
                // A matter is about the same warning, so it is shown once.
                if (PlusContracts.For(player) is { } terms && terms.Promise.Place != PlusPlace.None && PlusPlaces.IsOn)
                {
                    var maps = PlusPlaces.MapsOf(player);
                    rows.Add((PlusPlaces.NameOf(terms.Promise.Place), maps.Of == 0 ? "" : T($"{maps.Played} of {maps.Of}"), null));
                    if (matter == null && PlusPlaces.WarningEnds(terms) is { } end)
                        rows.Add((T($"Warned about the <b>promised place</b>. Decision on {end:d MMMM yyyy}."), "", null));
                }
            }
            if (rows.Count == 0) rows.Add((T("Nothing open."), "", null));
            Table(T("Requests and promises"), width + Gap, ref right, rows);
        }

        void DrawWishes()
        {
            var rows = new List<(string What, string When, Action? Open)>();
            if (neutral) rows.Add((T("From now on the ordinary rules apply to every new question."), "", null));
            else
                foreach (var trait in new[] { PersonTrait.Aim, PersonTrait.Roots, PersonTrait.Word, PersonTrait.Voice })
                {
                    var (what, when) = PersonPage.Entry(id, trait);
                    rows.Add((what, when, null));
                    if (IsOutdated(id, trait)) rows.Add(("", T("may have changed"), null));
                }
            Table(T("Contract wishes"), 0f, ref left, rows);
        }
    }

    private static string ChangeText(MentalChanges change)
    {
        var day = LoanWatch.DateOf(change.Date);
        return change.Reason switch
        {
            MentalChangeReason.MatchWin when change.IsRising => T($"Morale rose after a win on {day:d MMMM yyyy}."),
            MentalChangeReason.MatchLoss when !change.IsRising => T($"Morale fell after a loss on {day:d MMMM yyyy}."),
            _ => change.IsRising ? T($"Morale rose on {day:d MMMM yyyy}.") : T($"Morale fell on {day:d MMMM yyyy}.")
        };
    }

    private static string TransferText(DataPlayer player)
    {
        if (!player.WantsTransfer) return T("No transfer request.");
        var until = LoanWatch.DateOf(player.WantsTransferExpiry);
        return player.WantsTransferReason switch
        {
            TransferRequestReason.BadStreak => T($"Wants a transfer after a run of defeats. Until {until:d MMMM yyyy}."),
            TransferRequestReason.PrestigeDecline => T($"Wants a transfer after a drop in prestige. Until {until:d MMMM yyyy}."),
            TransferRequestReason.MoraleCollapse => T($"Wants a transfer after a collapse of morale. Until {until:d MMMM yyyy}."),
            _ => T($"Wants a transfer. Until {until:d MMMM yyyy}.")
        };
    }
}
