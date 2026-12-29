using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.PersonCharacter;

namespace Quality;

/// <summary>The small box under History &amp; Comparison. Looking here never teaches the manager anything.</summary>
internal static class PersonPage
{
    private const float Width = 913f, Top = 41f, Row = 46f, Pad = 4f, Side = 10f;

    internal static void Attach()
    {
        GameParts.Fill(Plugin.Id, GamePart.PlayerAttributes, () => Active && PersonSettings.Texts.Value, Draw);
        PersonRolePage.Attach();
        PersonTab.Attach();
        NewOnly.SettingChanged += Redraw;
        PersonSettings.Firm.SettingChanged += (_, _) => PersonTab.Redraw();
        PersonSettings.Texts.SettingChanged += Redraw;
        PersonSettings.Broken.SettingChanged += Redraw;
        PersonSettings.Pairs.SettingChanged += Redraw;
        PersonSettings.Academy.SettingChanged += Redraw;
        PersonSettings.Rivals.SettingChanged += Redraw;

        static void Redraw(object? sender, EventArgs e)
        {
            PersonTab.Redraw();
            PlayerTabs.Refresh();
            EmailCards.Refresh();
        }
    }

    private static void Draw(FilledPart part, Panel panel)
    {
        if (part.Player is not { } player || !Has(player.Id)) return;
        panel.Box(part.Height, area => Draw(area, player));
    }

    private static void Draw(RectTransform area, DataPlayer player)
    {
        var like = area.GetComponentInParent<AttributeOverview>()._physicalAttributesVC._lines[1]._nameAttribute;
        var size = like.fontSize * like.transform.lossyScale.x / area.lossyScale.x;
        NativeUi.Heading(area, T("Personality"));
        var right = PersonTab.Link(area, T("Open Personality"), () => PersonTab.Open(player), Width, 0f, 38f, Look);
        foreach (var (caption, click) in PersonTab.Actions(player)) right = PersonTab.Link(area, caption, click, right, 0f, 38f, Look);
        Rows(Lines(player));

        void Look(NativeText label)
        {
            var words = CardParts.Tmp(label);
            (words.font, words.fontSharedMaterial) = (like.font, like.fontSharedMaterial);
            (words.enableAutoSizing, words.fontSize) = (false, size);
        }

        NativeText Words(string text, bool end = false)
        {
            var label = NativeUi.Text(area, text, size, end ? Tone.Soft : Tone.Normal);
            Look(label);
            CardParts.Tmp(label).alignment = end ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft;
            return label;
        }

        void Rows(List<(string What, string When, Action? Open, DataPlayer? Best)> rows)
        {
            NativeUi.Panel(area).Place(0f, Top, Width, rows.Count * Row + 2f * Pad);
            for (var i = 0; i < rows.Count; i++)
            {
                var y = Top + Pad + i * Row;
                if (i % 2 == 0) CardParts.Fill(area, CardParts.Hex(0x0C1018, .45f), Pad, y, Width - 2f * Pad, Row);
                var (what, text, open, best) = rows[i];
                var (end, least) = (Width - Side, 290f);
                if (best != null && Cheats.Partners)
                {
                    end = PersonTab.Link(area, T("Remove"), () => PersonDuoWindow.Remove(player, best), end, y, Row, Look);
                    end = PersonTab.Link(area, T("Change"), () => PersonDuoWindow.Choose(player), end, y, Row, Look);
                    least = 0f; // The names need the room.
                }
                var when = text == "" ? null : Words(text, true);
                var width = when == null ? least : Mathf.Clamp(CardParts.WidthOf(when), least, 480f);
                var line = Words(what).Place(Side, y, end - width - 13f, Row);
                if (open != null) CardParts.AsLink(line, open);
                when?.Place(end - width, y, width, Row);
            }
        }
    }

    /// <summary>Four rows at most: the type, the closest friend, the worst rival and the most urgent open item.</summary>
    private static List<(string What, string When, Action? Open, DataPlayer? Best)> Lines(DataPlayer player)
    {
        var id = player.Id;
        var rows = new List<(string, string, Action?, DataPlayer?)>();
        if (Hidden(id))
        {
            rows.Add((T("Hidden"), "", null, null));
            rows.AddRange(IglLines(id).Select(r => (r.What, r.When, (Action?)null, (DataPlayer?)null)));
            return rows;
        }

        if (Neutral(id)) rows.Add((T("From now on the ordinary rules apply to every new question."), "", null, null));
        else rows.Add((T("Type"), TypeOf(player) is var (word, _, by)
            ? by.Contains(T("may have changed")) ? $"{word} · {T("may have changed")}" : word : T("Type not known yet"), null, null));

        var relations = Relations(id);
        var friends = relations.Where(r => r.Level > Feeling.None).OrderByDescending(r => r.Level).ToList();
        if (friends.Count > 0)
        {
            var (name, more) = (friends[0].Player.Nick, friends.Count - 1);
            rows.Add(friends[0].Level != Feeling.Best ? (T("Friends"), string.Join(", ", friends.Select(f => f.Player.Nick)), null, null)
                : (T("Best friend"), more == 0 ? name : T(more, $"{name} and 1 more friend", $"{name} and {more} more friends"), null, friends[0].Player));
        }
        var rivals = relations.Where(r => r.Level < Feeling.None).OrderBy(r => r.Level).ToList();
        if (rivals.Count > 0)
        {
            var (name, more) = (rivals[0].Player.Nick, rivals.Count - 1);
            rows.Add(rivals[0].Level != Feeling.Nemesis ? (T("Rivals"), string.Join(", ", rivals.Select(f => f.Player.Nick)), null, null)
                : (T("Nemesis"), more == 0 ? name : T(more, $"{name} and 1 more rival", $"{name} and {more} more rivals"), null, null));
        }

        var chance = AcademyLines(id, out var openChance);
        if (First(player) is { } matter) rows.Add((matter.What, T($"{matter.Date:d MMMM yyyy}"), matter.Open, null));
        else if (chance.Count > 0) rows.Add((chance[0].What, chance[0].When, openChance, null));
        else if (RequestLines(id).Concat(IglLines(id)).FirstOrDefault() is { What: not null } item) rows.Add((item.What, item.When, null, null));
        return rows;
    }

    internal static string Missed(string id) => (PersonSettings.Firm.Value ? Trait(id, PersonTrait.Word) : 0) switch
    {
        -1 => T("After a missed deadline: no new contract here"),
        1 => T("After a missed deadline: one month's wage"),
        _ => T("After a missed deadline: 8 more weeks")
    };

    internal static (string What, string When) Entry(string id, PersonTrait trait)
    {
        if (Known(id, trait) is not { } day) return trait switch
        {
            PersonTrait.Aim => (T("Terms: not known yet"), T("Known when contract talks open")),
            PersonTrait.Roots => (T("Contract length: not known yet"), T("Known when contract talks open")),
            PersonTrait.Word => (T("After a missed deadline: not known yet"), T("Known when a place is promised")),
            _ => (T("Roles: not known yet"), T("Known when asked about a role"))
        };

        var what = (trait, TraitOn(id, trait, (int)(day.Ticks / TimeSpan.TicksPerDay))) switch
        {
            (PersonTrait.Aim, -1) => T("Release clause"),
            (PersonTrait.Aim, 1) => T("A promised starting place"),
            (PersonTrait.Roots, -1) => T("Contract length: short term"),
            (PersonTrait.Roots, 1) => T("Contract length: long term"),
            (PersonTrait.Word, _) => Missed(id),
            (PersonTrait.Voice, -1) => T("IGL in matches: would cover for 90 days"),
            (PersonTrait.Voice, 1) => T("Would consider leading the academy team"),
            (PersonTrait.Roots, _) => T("Contract length: ordinary rules"),
            (PersonTrait.Aim, _) => T("Terms: ordinary rules"),
            _ => T("Roles: ordinary rules")
        };
        return (what, T($"Known since {day:d MMMM yyyy}"));
    }
}
