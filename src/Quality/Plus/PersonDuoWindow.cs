using System;
using System.Collections.Generic;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;
using static Quality.IglWindow;
using Feeling = Quality.PersonCharacter.Feeling;

namespace Quality;

/// <summary>
/// The list of team-mates for the cheats "Choose partners" and "Choose rivals", and the questions before a friend or rival is removed or you talk to two
/// rivals. The rules are in PersonBonds and PersonRivals.
/// </summary>
internal static class PersonDuoWindow
{
    internal static void Choose(DataPlayer player)
    {
        var (mates, problem) = PersonCharacter.PartnerChoices(player);
        if (problem != "")
        {
            Messages.Show(problem);
            return;
        }
        var before = PersonCharacter.PartnerOf(player.Id) is { } id ? DataPlayers.Get(id) : null;
        var note = T("They are best friends from today.");
        if (before != null) note += "\n" + T($"{player.Nick} and {before.Nick} are no longer friends.");
        Pick(before == null ? T($"Name a partner for {player.Nick}") : T($"Change the partner of {player.Nick}"), note, mates, mate => PersonCharacter.ChoosePartner(player, mate));
    }

    internal static void ChooseRival(DataPlayer player)
    {
        var (mates, problem) = PersonCharacter.RivalChoices(player);
        if (problem != "") Messages.Show(problem);
        else Pick(T($"Name a rival for {player.Nick}"), T("They are rivals from today. It can cool off like any other rivalry."), mates, mate => PersonCharacter.ChooseRival(player, mate));
    }

    private static void Pick(string title, string note, List<PersonCharacter.PartnerChoice> mates, Func<DataPlayer, bool> choose)
    {
        const float wide = 800f, tall = 78f;
        const int most = 8; // More rows than that scroll. A club with an academy can have twenty.
        var height = Mathf.Min(mates.Count, most) * tall + 8f;
        var window = NativeUi.Window(title, wide + 60f, height + 222f);
        var box = window.Content;
        NativeUi.Panel(box).Place(0f, 0f, wide, height);
        var (rows, right) = (box, wide);
        if (mates.Count > most)
        {
            rows = NativeUi.Scroll(box, wide - 8f, height - 8f, mates.Count * tall).Place(4f, 4f).Content;
            right = wide - 28f; // Room for the bar.
        }
        for (var i = 0; i < mates.Count; i++)
        {
            var (mate, y) = (mates[i], i * tall + (mates.Count > most ? 0f : 4f));
            if (i % 2 == 0) Fill(rows, Hex(0x0C1018, .45f), 4f, y, right - 8f, tall);
            NativeUi.RoundFace(rows, mate.Player, 60f).Place(18f, y + 9f);
            Words(rows, $"<b>{mate.Player.Nick}</b>", 18f, 96f, y, 190f, tall, TextAlignmentOptions.MidlineLeft);
            Words(rows, mate.Player.IsIGL ? T("IGL") : mate.Player.MainRole == PlayerMainRole.AWPer ? T("AWPer") : T("Rifler"), 18f, 300f, y, 110f, tall, TextAlignmentOptions.MidlineLeft, Tone.Soft);
            if (mate.Taken != "")
            {
                Words(rows, T($"Has a partner: {mate.Taken}"), 18f, right - 370f, y, 352f, tall, TextAlignmentOptions.MidlineRight, Tone.Soft);
                continue;
            }
            Words(rows, T(mate.Series, "1 series together", $"{mate.Series} series together"), 18f, 420f, y, right - 612f, tall, TextAlignmentOptions.MidlineLeft, Tone.Soft);
            PlainButton(rows, T("Choose"), () =>
            {
                if (choose(mate.Player)) window.Close();
                else Messages.Show(PersonCharacter.OpenDeal);
            }, ButtonColor.Green).Place(right - 178f, y + 17f, 160f);
        }
        Words(box, note, 16f, 0f, height + 12f, wide, 52f, tone: Tone.Soft);
        PlainButton(box, T("Cancel"), window.Close, ButtonColor.Red).Place((wide - 180f) / 2f, height + 80f, 180f);
    }

    internal static void Remove(DataPlayer player, DataPlayer friend)
    {
        var (id, other) = (player.Id, friend.Id);
        if (PersonCharacter.IsBlocked(id, other))
        {
            Messages.Show(PersonCharacter.OpenDeal);
            return;
        }
        NativeUi.Ask(PersonCharacter.PartnerOf(id) == other ? T($"Remove {friend.Nick} as the partner of {player.Nick}?") : T($"Remove {friend.Nick} as a friend of {player.Nick}?"),
            T("They are no longer friends, and won't become friends again by themselves."), () => PersonCharacter.RemoveFriend(id, other));
    }

    internal static void RemoveRival(DataPlayer player, DataPlayer rival)
    {
        var (id, other) = (player.Id, rival.Id);
        if (PersonCharacter.HasDemand(id, other)) Messages.Show(PersonCharacter.OpenDeal);
        else NativeUi.Ask(T($"Remove {rival.Nick} as a rival of {player.Nick}?"), T("They won't become rivals again by themselves."), () => PersonCharacter.RemoveRival(id, other));
    }

    internal static void TalkToBoth(DataPlayer player, DataPlayer rival, Feeling level)
    {
        var (id, other) = (player.Id, rival.Id);
        NativeUi.Ask(T($"Talk to {player.Nick} and {rival.Nick}?"), PersonCharacter.TalkWords(level), () => PersonCharacter.TalkToBoth(id, other, level));
    }
}
