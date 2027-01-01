using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;
using Region = NationalityBarrier.ERegion;

namespace Quality;

/// <summary>Whom to look for on the Scouting page, as a sentence. A click on one of its bold words opens a small menu there.</summary>
internal sealed class ScoutingSentence
{
    /// <param name="Text">As it stands in the sentence.</param>
    /// <param name="Set">Puts it into the question of the moment of the click.</param>
    private sealed record Choice(string Text, Func<ScoutingQuestion, ScoutingQuestion> Set);

    private const float Room = 1060f, High = 36f, Size = 24f;
    private const char FirstSlot = '\uE000'; // Such letters are in no language. They keep the places of the words in a translated text.
    private const int Older = 28;
    private static readonly int[] Ages = { 18, 20, 23, 25, 28 };
    private static readonly int[] Prices = { 100_000, 250_000, 500_000, 1_000_000, 2_500_000, 5_000_000, 10_000_000 };
    private static readonly int[] Wages = { 5_000, 10_000, 20_000, 35_000, 50_000, 75_000, 100_000 };
    private static readonly PlayerRoles[] Roles = { PlayerRoles.Any, PlayerRoles.Rifler, PlayerRoles.AWPer, PlayerRoles.Leader, PlayerRoles.Support, PlayerRoles.Lurker, PlayerRoles.Sniper };

    private readonly bool _staff;
    private readonly Action _changed;
    private Transform? _box;
    private NativePart? _words, _menu;

    internal ScoutingQuestion Question { get; private set; }

    /// <param name="changed">Runs after a click has changed the question.</param>
    internal ScoutingSentence(bool staff, Action changed)
    {
        (_staff, _changed) = (staff, changed);
        Question = new() { Staff = staff };
    }

    internal void Clear() => Question = new() { Staff = _staff };
    internal void Search(string text) => Question = Question with { Text = text };

    /// <summary>Asks this from now on.</summary>
    internal void Change(ScoutingQuestion question)
    {
        Question = question;
        _changed();
    }

    internal void SwitchStarred() => Question = Question with { StarredOnly = !Question.StarredOnly };

    /// <summary>Another page has sent the player here. With a role, the search starts again with only that.</summary>
    internal void Arrive(ScoutingVisit visit)
    {
        if (visit.Roles != PlayerRoles.Any || visit.Job != StaffRole.None) Question = new() { Staff = _staff, Roles = visit.Roles, Job = visit.Job };
    }

    /// <param name="box">The whole page, as a menu lies above everything on it.</param>
    internal void Draw(Transform box, float y)
    {
        _box = box;
        Close();
        if (_words?.Exists == true) _words.Remove();
        _words = Fill(box, Color.clear, 0f, y, 0f, 0f);
        _words.Rect.name = "Sentence";
        var (role, age, place) = (Slot(0), Slot(1), Slot(2));
        var hasAge = (Question.AgeFrom ?? Question.AgeTo) != null;
        DrawLine(hasAge ? T($"Looking for {role} aged {age} from {place}") : T($"Looking for {role} of {age} from {place}"), y, 0f,
            (_staff ? NameOf(Question.Job) : NameOf(Question.Roles), RoleChoices), (AgeName(Question.AgeFrom, Question.AgeTo), AgeChoices), (PlaceName(Question), PlaceChoices));
        var (price, wage, situation) = (Slot(0), Slot(1), Slot(2));
        DrawLine(Question.Situation == ScoutingSituation.Any ? T($"for a price {price} a wage {wage} in {situation}") : T($"for a price {price} a wage {wage}, {situation}"), y, 42f,
            (MoneyName(Question.PriceFrom, Question.PriceTo), PriceChoices), (MoneyName(Question.WageFrom, Question.WageTo), WageChoices), (ScoutingFacts.NameOf(Question.Situation), SituationChoices));
    }

    private static string Slot(int at) => ((char)(FirstSlot + at)).ToString();

    /// <summary>One line, with the words where the translation puts them. If it is too long, all of it gets smaller.</summary>
    private void DrawLine(string text, float top, float y, params (string Text, Func<List<Choice>> Choices)[] words)
    {
        const float gap = 9f, arrow = 14f;
        var row = Fill(_words!.Rect, Color.clear, 0f, y, 0f, 0f).Rect;
        var (x, from, scale) = (0f, 0, 1f);
        for (var at = 0; at <= text.Length; at++)
        {
            var word = at < text.Length ? text[at] - FirstSlot : -1;
            var isWord = word >= 0 && word < words.Length;
            if (at < text.Length && !isWord) continue;
            var plain = text[from..at].Trim();
            from = at + 1;
            if (plain.Length > 0)
            {
                if (x > 0f && char.IsPunctuation(plain[0])) x -= gap;
                Add(plain, SquadFacts.Grey, false);
            }
            if (!isWord) continue;
            var (left, choices, now) = (x, words[word].Choices, words[word].Text);
            Add(now, White, true);
            NativeUi.Arrow(row, false).Place(x - gap + 8f, 14f, arrow, 10f);
            x += arrow + 8f;
            var button = Fill(row, Color.clear, left, 0f, x - gap - left, High);
            button.Rect.name = $"Word {word}";
            button.Clickable(() => Open(choices(), now, left * scale, top + y + High * scale));
        }
        if (x > Room) row.localScale = new Vector3(scale = Room / x, scale, 1f);

        void Add(string part, Color ink, bool bold)
        {
            var label = Label(row, part, Size, ink, bold);
            var width = WidthOf(label);
            label.Remove();
            OneLine(row, part, Size, ink, x, 0f, width, High, TextAlignmentOptions.Left, bold: bold); // On one line, whatever letters it has.
            x += width + gap;
        }
    }

    // The menu

    private void Open(List<Choice> choices, string now, float x, float y)
    {
        const float rowHigh = 34f, wide = 320f, pad = 14f;
        const int most = 15;
        Close();
        _menu = Fill(_box!, Color.clear, 0f, 0f, 1617f, 980f).Clickable(Close); // A click beside the menu closes it.
        _menu.Rect.name = "Sentence menu";
        var high = Math.Min(most, choices.Count) * rowHigh;
        var list = Fill(_menu.Rect, Hex(0x12151d), x, y, wide, high);
        Transform into = list.Rect;
        var words = wide - 2f * pad;
        if (choices.Count > most)
        {
            into = ScrollWithHandle(list.Rect, wide, high, choices.Count * rowHigh).Place(0f, 0f).Content;
            words -= 20f;
        }
        for (var i = 0; i < choices.Count; i++)
        {
            var choice = choices[i];
            var isNow = choice.Text == now;
            var row = Fill(into, isNow ? Hex(0x2b3040) : Hex(0x1b1e29), 0f, i * rowHigh, wide, rowHigh);
            row.Rect.name = $"Choice {i}";
            LightUp(row.Clickable(() =>
            {
                Question = choice.Set(Question);
                Close();
                _changed();
            }), Fill(row.Rect, Color.white, 0f, 0f, wide, rowHigh));
            OneLine(row.Rect, choice.Text, 16f, isNow ? White : SquadFacts.Light, pad, 0f, words, rowHigh, bold: isNow, least: Least);
        }
    }

    internal void Close()
    {
        if (_menu?.Exists == true) _menu.Remove();
        _menu = null;
    }

    // The words

    private List<Choice> RoleChoices() => _staff
        ? Enum.GetValues<StaffRole>().Where(job => job != StaffRole.CEO).Select(job => new Choice(NameOf(job), q => q with { Job = job })).ToList()
        : Roles.Select(role => new Choice(NameOf(role), q => q with { Roles = role })).ToList();

    private static List<Choice> AgeChoices() => Ages.Select(age => new Choice(AgeName(null, age), q => q with { AgeFrom = null, AgeTo = age }))
        .Prepend(new(AgeName(null, null), q => q with { AgeFrom = null, AgeTo = null })).Append(new(AgeName(Older, null), q => q with { AgeFrom = Older, AgeTo = null })).ToList();

    /// <summary>Anywhere, the game's regions, and then every country someone is from.</summary>
    private List<Choice> PlaceChoices()
    {
        var choices = new List<Choice> { new(T("anywhere"), q => q with { Region = null, Country = null }) };
        foreach (var region in Enum.GetValues<Region>())
            if (region != Region.Other) choices.Add(new(NameOf(region), q => q with { Region = region, Country = null }));
        choices.AddRange(ScoutingPeople.Everyone(_staff).Select(p => p.Country).Where(c => c.Length > 0).Distinct().Select(c => (Country: c, Name: Translations.Country(c)))
            .OrderBy(c => c.Name, StringComparer.CurrentCulture).Select(c => new Choice(c.Name, q => q with { Region = null, Country = c.Country })));
        return choices;
    }

    private static List<Choice> PriceChoices() => Prices.Select(sum => (int?)sum).Prepend(null).Select(sum => new Choice(MoneyName(null, sum), q => q with { PriceFrom = null, PriceTo = sum })).ToList();
    private static List<Choice> WageChoices() => Wages.Select(sum => (int?)sum).Prepend(null).Select(sum => new Choice(MoneyName(null, sum), q => q with { WageFrom = null, WageTo = sum })).ToList();

    // The game doesn't know of staff who want to leave or can be loaned.
    private List<Choice> SituationChoices() => Enum.GetValues<ScoutingSituation>().Where(s => !_staff || s is not (ScoutingSituation.WantsToLeave or ScoutingSituation.CanBeLoaned))
        .Select(s => new Choice(ScoutingFacts.NameOf(s), q => q with { Situation = s })).ToList();

    private static string AgeName(int? from, int? to) => RangeName(from, to, age => $"{age}", T("any age"));
    private static string MoneyName(int? from, int? to) => RangeName(from, to, sum => ScoutingFacts.Short(sum), T("without limit"));

    private static string RangeName(int? from, int? to, Func<int, string> write, string none)
    {
        var (least, most) = (from is { } low ? write(low) : null, to is { } high ? write(high) : null);
        return least != null && most != null ? T($"{least} to {most}") : most != null ? T($"up to {most}") : least != null ? T($"{least} or more") : none;
    }

    private static string PlaceName(ScoutingQuestion q) => q.Country is { } country ? Translations.Country(country) : q.Region is { } region ? NameOf(region) : T("anywhere");

    /// <summary>The name of a saved search: everything it asks for, one after the other.</summary>
    internal static string Describe(ScoutingQuestion q)
    {
        var parts = new List<string> { q.Staff ? NameOf(q.Job) : NameOf(q.Roles) };
        if ((q.AgeFrom ?? q.AgeTo) != null) parts.Add(T($"aged {AgeName(q.AgeFrom, q.AgeTo)}"));
        if (q.Country != null || q.Region != null) parts.Add(PlaceName(q));
        if ((q.PriceFrom ?? q.PriceTo) != null) parts.Add(T($"price {MoneyName(q.PriceFrom, q.PriceTo)}"));
        if ((q.WageFrom ?? q.WageTo) != null) parts.Add(T($"wage {MoneyName(q.WageFrom, q.WageTo)}"));
        if (q.Situation != ScoutingSituation.Any) parts.Add(ScoutingFacts.NameOf(q.Situation));
        if (q.StarredOnly) parts.Add(T("only the watchlist"));
        if (!string.IsNullOrWhiteSpace(q.Text)) parts.Add($"\"{q.Text.Trim()}\"");
        if (ScoutingConditions.Count(q) is > 0 and var more) parts.Add(T(more, "1 more condition", $"{more} more conditions"));
        return string.Join(", ", parts);
    }

    private static string NameOf(PlayerRoles role) => role switch
    {
        PlayerRoles.Rifler => T("a rifler"), PlayerRoles.AWPer => T("an AWPer"), PlayerRoles.Leader => T("a leader"), PlayerRoles.Support => T("a support player"),
        PlayerRoles.Lurker => T("a lurker"), PlayerRoles.Sniper => T("a second AWPer"), _ => T("a player"),
    };

    private static string NameOf(StaffRole job) => job switch
    {
        StaffRole.None => T("a staff member"), StaffRole.Coach => T("a coach"), StaffRole.Physiotherapist => T("a physiotherapist"), StaffRole.Scout => T("a scout"),
        StaffRole.Psychologist => T("a psychologist"), StaffRole.Analyst => T("an analyst"), StaffRole.PrManager => T("a PR manager"), StaffRole.CFO => T("a CFO"),
        StaffRole.Lawyer => T("a lawyer"), StaffRole.EventManager => T("an event manager"), _ => Contracts.Ending.JobName(job),
    };

    private static string NameOf(Region region) => region switch
    {
        Region.CN => T("China"), Region.CIS => T("the CIS"), Region.UA => T("Ukraine"), Region.EU => T("Europe"), Region.NA => T("North America"), Region.BR => T("Brazil"),
        Region.SA => T("South America"), Region.OCE => T("Oceania"), Region.ASIA => T("Asia"), _ => T("the Middle East and North Africa"),
    };
}
