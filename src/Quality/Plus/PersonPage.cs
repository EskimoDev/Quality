using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.PersonCharacter;

namespace Quality;

/// <summary>The space under History &amp; Comparison. Looking here never teaches the manager anything.</summary>
internal static class PersonPage
{
    private const float Width = 913f, Top = 41f, Row = 46f, Pad = 4f, Side = 10f;

    internal static void Attach()
    {
        GameParts.Fill(Plugin.Id, GamePart.PlayerAttributes, () => Active && PersonSettings.Texts.Value, Draw);
        PersonRolePage.Attach();
        NewOnly.SettingChanged += (_, _) => GameParts.Refresh();
        PersonSettings.Firm.SettingChanged += (_, _) => GameParts.Refresh();
        PersonSettings.Texts.SettingChanged += Redraw;
        PersonSettings.Broken.SettingChanged += Redraw;

        static void Redraw(object? sender, EventArgs e)
        {
            GameParts.Refresh();
            EmailCards.Refresh();
        }
    }

    private static void Draw(FilledPart part, Panel panel)
    {
        if (part.Player is not { } player || !Has(player.Id)) return;
        panel.Box(part.Height, area => Draw(area, part, player));
    }

    private static void Draw(RectTransform area, FilledPart part, DataPlayer player)
    {
        var id = player.Id;
        var like = area.GetComponentInParent<AttributeOverview>()._physicalAttributesVC._lines[1]._nameAttribute;
        var size = like.fontSize * like.transform.lossyScale.x / area.lossyScale.x;
        var right = Width;
        var matter = First(player);
        NativeUi.Heading(area, T("In this career"));
        var agree = PriceLetter(id);

        if (Hidden(id))
        {
            Link(T("Show"), () => { Hide(id, false); part.Refresh(); });
            if (agree != null) Link(T("Agree a price"), agree);
            Rows(IglLines(id).Prepend((T("Hidden"), "")).ToArray());
            return;
        }

        if (Neutral(id)) Link(T("Undo neutral"), () => { SetNeutral(id, false); part.Refresh(); });
        else Link(T("Set to neutral"), () => NativeUi.Ask(T($"Set {player.Nick} to neutral?"),
            T("From now on the ordinary rules apply to every new question.") + (matter?.Missed is { } date
                ? " " + T($"The answer of {date:d MMMM yyyy} stays until this matter is closed.") : ""), () =>
            {
                if (part.Player?.Pointer != player.Pointer) return;
                SetNeutral(id, true);
                part.Refresh();
            }));
        Link(T("Hide"), () => { Hide(id, true); part.Refresh(); });
        if (agree != null) Link(T("Agree a price"), agree);

        var rows = new List<(string What, string When)>();
        if (matter is { } open)
        {
            rows.Add((open.What, T($"{open.Date:d MMMM yyyy}")));
            rows.Add((open.Outcome, Entry(id, PersonTrait.Word).When));
            if (open.Detail != "") rows.Add((open.Detail, open.Result));
        }
        rows.AddRange(IglLines(id));
        if (Kept(id) is { } kept) rows.Add(kept);
        if (Neutral(id)) rows.Add((T("From now on the ordinary rules apply to every new question."), ""));
        else
        {
            if (matter == null) rows.Add(Entry(id, PersonTrait.Aim));
            rows.Add(Entry(id, PersonTrait.Roots));
            if (matter == null) rows.Add(Entry(id, PersonTrait.Word));
            else rows.Add(Entry(id, PersonTrait.Aim));
            rows.Add(Entry(id, PersonTrait.Voice));
        }
        if (rows.Count > 4) Link(T("All entries"), () =>
            NativeUi.Tell(T("In this career"), string.Join("\n", rows.Select(r => $"{r.What}  {r.When}"))));
        Rows(rows.Take(4).ToArray());

        NativeText Words(string text, bool end = false)
        {
            var label = NativeUi.Text(area, text, size, end ? Tone.Soft : Tone.Normal);
            var words = CardParts.Tmp(label);
            (words.font, words.fontSharedMaterial) = (like.font, like.fontSharedMaterial);
            words.alignment = end ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft;
            return label;
        }

        void Link(string caption, Action click)
        {
            var label = Words($"<u>{caption}</u>", true);
            CardParts.Tmp(label).color = CardParts.Hex(0x4CBBFF);
            var width = CardParts.WidthOf(label);
            label.Place(right - width, 0f, width, 38f).Clickable(click);
            right -= width + 24f;
        }

        void Rows(params (string What, string When)[] entries)
        {
            NativeUi.Panel(area).Place(0f, Top, Width, entries.Length * Row + 2f * Pad);
            for (var i = 0; i < entries.Length; i++)
            {
                var y = Top + Pad + i * Row;
                if (i % 2 == 0) CardParts.Fill(area, CardParts.Hex(0x0C1018, .45f), Pad, y, Width - 2f * Pad, Row);
                var line = Words(entries[i].What).Place(Side, y, 600f, Row);
                if (i == 0 && matter is { } first && !Hidden(id)) CardParts.AsLink(line, first.Open);
                if (entries[i].When != "") Words(entries[i].When, true).Place(Width - Side - 290f, y, 290f, Row);
            }
        }
    }

    internal static string Missed(string id) => (PersonSettings.Firm.Value ? Trait(id, PersonTrait.Word) : 0) switch
    {
        -1 => T("After a missed deadline: no new contract here"),
        1 => T("After a missed deadline: one month's wage"),
        _ => T("After a missed deadline: 8 more weeks")
    };

    private static (string What, string When) Entry(string id, PersonTrait trait)
    {
        if (Known(id, trait) is not { } day) return trait switch
        {
            PersonTrait.Aim => (T("Terms: not known yet"), T("Known when contract talks open")),
            PersonTrait.Roots => (T("Contract length: not known yet"), T("Known when contract talks open")),
            PersonTrait.Word => (T("After a missed deadline: not known yet"), T("Known when a place is promised")),
            _ => (T("Roles: not known yet"), T("Known when asked about a role"))
        };

        var what = (trait, Trait(id, trait)) switch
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
