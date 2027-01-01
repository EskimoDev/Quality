using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Quality.CardParts;

namespace Quality;

internal static class JobsPage
{
    private const float Width = 1620f, Buttons = 890f;
    private static readonly Color Orange = Hex(0xf7a02d), Green = Hex(0x2ce563);
    private static ModPage _page = null!;
    private static bool _record;
    private static string _pick = "";
    private static DateTime _from;
    private static int _first;

    internal static void Attach()
    {
        _page = ModPages.Add(Plugin.Id, "jobs", _ => T("Jobs"), Draw, button: T("Jobs"), icon: "jobs.png",
            after: "finances", isShown: () => Jobs.Book != null);
        _page.Canvas = new Vector2(Width, 980f);
    }

    internal static void Refresh() => _page.Refresh();
    internal static void Reset() => Select(false, "");
    internal static void Open() => OpenTab(false, "");

    internal static void OpenTab(bool record, string club)
    {
        if (Jobs.Book == null) return;
        Select(record, club);
        if (GamePages.Current != $"{Plugin.Id}.jobs") _page.Open();
    }

    private static void Select(bool record, string club, DateTime from = default)
    {
        (_record, _pick, _from, _first) = (record, club, from, 0);
        Refresh();
    }

    private sealed record Card(DataTeam Team, int Place, int Chance = 0, JobOffer? Offer = null, JobSpell? Spell = null);

    private static IEnumerable<Card> Cards(JobBook book, JobSpell current)
    {
        if (_record)
        {
            yield return new(GlobalValues.DataTeam, current.End, Spell: current);
            foreach (var spell in book.Record.AsEnumerable().Reverse())
                if (DataTeams.Get(spell.Club) is { } old) yield return new(old, spell.End, Spell: spell);
            yield break;
        }
        if (book.Next != "") yield break;
        var choosing = book.Dismissal != "";
        var ids = choosing ? book.Choices : book.Offers.Select(o => o.Club).Concat(book.Open).Distinct();
        foreach (var id in ids)
        {
            if (DataTeams.Get(id) is not { IsDisbanded: false } team || book.Applications.ContainsKey(id)) continue;
            var offer = book.Offers.FirstOrDefault(o => o.Club == id && o.Deadline >= Jobs.Today);
            var place = offer?.Place ?? Jobs.Place(team);
            var chance = choosing || offer != null ? 100 : Jobs.Chance(book.Reputation - Jobs.Standing(place));
            if (chance > 0) yield return new(team, place, chance, offer);
        }
    }

    private static void Draw(ModPage page, Panel panel)
    {
        if (Jobs.Book is not { } book) return;
        panel.Box(980f, box =>
        {
            var current = Jobs.Spell(book, GlobalValues.DataTeam);
            NativeUi.Tabs(box, new[] { T("Open jobs"), T("Your record") }, _record ? 1 : 0, i => Select(i == 1, "")).Place(0f, 8f);
            var last = book.Titles.Count(t => t.Day.Year == Jobs.Today.Year - 1);
            var name = GlobalValues.DataTeam.Nick;
            var summary = T($"{name} with you") + $"   <b><color=#ffffff>{Places(current)}</color></b>       " +
                T("Your reputation") + $"   <b><color=#ffffff>{Jobs.Known(book.Reputation)}</color></b>       " +
                T("Titles last year") + $"   <b><color=#ffffff>{last}</color></b>";
            OneLine(box, summary, 17f, Soft, 420f, 8f, 1200f, 40f, TextAlignmentOptions.MidlineRight);
            var cards = Cards(book, current).OrderByDescending(c => c.Chance).ToList();
            var next = T($"Next round of jobs on {Jobs.NextRound(Jobs.Today):d MMMM}");
            if (cards.Count == 0)
            {
                var message = book.Next != "" && DataTeams.Get(book.Next) is { } club
                    ? T($"You join {club.Name} on the first quiet day from {book.Due:d MMMM}.")
                    : T("No open jobs") + "     " + next;
                TrainingPage.Title(box, message, 0f, 80f, Width);
                Pending(box, book, 0f, 130f);
                return;
            }
            var main = cards.FirstOrDefault(c => c.Team.Id == _pick && (_from == default || c.Spell?.From == _from)) ?? cards[0];
            cards.Remove(main);
            var stage = JobsMail.Poster(Fill(box, Color.clear, 0f, 66f, Width, 384f).Rect, main.Team, 1f, true);
            stage.name = "Jobs " + main.Team.Id;
            if (main.Spell is { } spell) Record(box, stage, book, main, spell);
            else Vacancy(box, stage, book, main);
            if (!_record && book.Dismissal == "") OneLine(box, next, 17f, Soft, 1000f, 465f, 620f, 36f, TextAlignmentOptions.MidlineRight);
            if (cards.Count == 0) return;
            TrainingPage.Title(box, _record ? T("Other clubs you led") : T("More open jobs"), 0f, 465f, 620f);
            _first = Math.Min(_first, (cards.Count - 1) / 6 * 6);
            if (cards.Count > 6)
                NativeUi.PageNumbers(box, (cards.Count + 5) / 6, _first / 6 + 1, n => { _first = (n - 1) * 6; Refresh(); }).Place(620f, 458f);
            for (var i = 0; i < 6 && i + _first < cards.Count; i++) Small(box, cards[i + _first], i * 272.8f);
        });
    }

    private static string Places(JobSpell s) => T($"#{s.Start} to #{s.End}");
    private static string Dates(JobSpell s) => s.To == default ? T($"Since {s.From:d MMM yyyy}") : T($"{s.From:d MMM yyyy} to {s.To:d MMM yyyy}");
    private static string Reason(JobSpell s) => s.To == default ? T("Current club") : s.Reason switch
    {
        "resigned" => T("Resigned"),
        "results" => T("Sacked for results"),
        "bankruptcy" => T("Club bankrupt"),
        "inactivity" => T("A year without a match"),
        _ => T("Took another job")
    };

    private static string Trend(Card card)
    {
        var before = Rankings.History(card.Team).LastOrDefault(m => m.Month.Year < Jobs.Today.Year).Place;
        if (before == 0) return "";
        var gain = before - card.Place;
        return gain > 0 ? T($"Up {gain} this year") : gain < 0 ? T($"Down {-gain} this year") : T("No change this year");
    }

    internal static (Color Top, Color Foot) Ground(Color ink)
    {
        Color.RGBToHSV(ink, out var hue, out var saturation, out var value);
        if (saturation < 0.12f) return (Hex(0x565e6e), Hex(0x1a1e27));
        var top = Color.HSVToRGB(hue, Mathf.Clamp(saturation, 0.78f, 0.9f), Mathf.Clamp(value * 0.56f, 0.43f, 0.56f));
        return (top, Color.Lerp(Hex(0x030509), top, 0.29f));
    }

    private static void Small(Transform box, Card card, float x)
    {
        var team = card.Team;
        var tile = Fill(box, Dark, x, 510f, 256f, 356f);
        var into = tile.Rect;
        into.gameObject.AddComponent<RectMask2D>();
        var light = SquadCards.Soft("Job tile", 32, 64, (x, y) => 1f - (y + 0.12f * (1f - x)) / 0.70f);
        var wash = Icon(into, light, 0f, 0f, 256f, 356f);
        wash.preserveAspect = false;
        var ink = JobsMail.Crest(into, team, 53f, 28f, 150f, -40f, -50f, 336f);
        (wash.color, into.GetComponent<Image>().color) = Ground(ink);
        OneLine(into, team.Name, 20f, White, 18f, 202f, 220f, 28f, bold: true, least: 13f);
        var spell = card.Spell;
        OneLine(into, spell == null ? T($"#{card.Place} in the world") : Dates(spell), 16f, White, 18f, 234f, 220f, 22f);
        OneLine(into, spell == null ? Trend(card) : Places(spell), 16f, Soft, 18f, 258f, 220f, 22f);
        var caption = spell != null ? Reason(spell) : card.Chance == 100 ? T("They want you") : Jobs.Chances(card.Chance);
        OneLine(into, caption, 18f, card.Chance >= 65 ? Green : Soft, 18f, 302f, 220f, 28f, bold: true);
        tile.Clickable(() => Select(_record, team.Id, spell?.From ?? default)).Rect.name = "Pick job " + team.Id;
    }

    private static void Heading(Transform stage, Card card, string title, string detail, string note)
    {
        OneLine(stage, title.ToUpperInvariant(), 18f, Orange, 270f, 38f, 600f, 30f, bold: true, spacing: 24f);
        OneLine(stage, card.Team.Name.ToUpperInvariant(), 60f, White, 268f, 70f, 610f, 68f, bold: true, least: 26f);
        OneLine(stage, detail, 19f, White, 271f, 142f, 600f, 30f);
        OneLine(stage, note, 18f, Orange, 271f, 192f, 600f, 30f);
    }

    private static void Fact(Transform stage, float x, string label, string value, float width = 210f)
    {
        OneLine(stage, label, 16f, Soft, x, 274f, width, 24f);
        OneLine(stage, value, 25f, White, x, 296f, width, 36f, bold: true);
    }

    private static void Record(Transform box, Transform stage, JobBook book, Card card, JobSpell spell)
    {
        var change = spell.Start - spell.End;
        var places = change > 0 ? T($"Places gained {change}") : change < 0 ? T($"Places lost {-change}") : T("No change");
        Heading(stage, card, Reason(spell), Dates(spell), Places(spell) + "     " + places);
        Fact(stage, 46f, T("Titles"), spell.Titles.ToString());
        Fact(stage, 300f, T("Goals reached"), T($"{spell.Met} of {spell.Judged}"));
        Fact(stage, 520f, spell.To == default ? T("Goal this year") : T("Last goal"), Jobs.Goal(spell.Goal));
        if (spell.To != default || book.Next != "" || book.Dismissal != "") return;
        NativeUi.Button(box, T("Resign"), () => NativeUi.Ask(T($"Resign from {card.Team.Name}?"),
            T("You must choose another club now. You leave on the next quiet day."), Jobs.Resign), ButtonColor.Red)
            .Place(0f, Buttons, 200f, 46f).Rect.name = "Resign";
    }

    private static void Vacancy(Transform box, Transform stage, JobBook book, Card card)
    {
        var team = card.Team;
        var offer = card.Offer;
        var choosing = book.Dismissal != "";
        var title = choosing ? T("Choose your next club") : offer != null ? T("They want you") : Jobs.Chances(card.Chance);
        var note = choosing ? T("Choose a club to continue.") : offer != null ? T($"Answer by {offer.Deadline:d MMMM}") : T("Expect a reply in 3 to 7 days.");
        var known = Finances.FansOf(team) is var (fans, _) ? "   " + T($"{fans:N0} fans") : "";
        Heading(stage, card, title, T($"#{card.Place} in the world") + "   " + Trend(card) + known, note);
        Fact(stage, 46f, T("Goal this year"), Jobs.Goal(offer?.Goal ?? Jobs.Target(card.Place)));
        Fact(stage, 300f, T("For new players"), Deal.Money(offer?.Budget ?? ClubBudget.For(team).Transfer));
        Fact(stage, 520f, T("Earliest first day"), choosing ? T("Next quiet day") : offer != null ? T($"{Jobs.Today.AddDays(7):d MMMM}") : T("7 days after accepting"), 340f);
        var key = book.Question;
        var action = choosing ? T("CHOOSE CLUB") : offer != null ? T("OPEN THE OFFER") : T("APPLY");
        var button = NativeUi.Button(box, action, () =>
        {
            if (choosing) Jobs.Choose(key, team.Id);
            else if (offer != null) JobsMail.Open(team, offer);
            else Jobs.Apply(team);
        }, ButtonColor.Blue).Place(0f, Buttons, 200f, 46f);
        button.Rect.name = choosing ? "Choose job" : offer != null ? "Open job offer" : "Apply for job";
        button.Rect.GetComponent<Button>().interactable = choosing || offer != null || book.Applications.Count < 3;
        NativeUi.Button(box, T("VIEW CLUB"), () => GamePages.OpenTeam(team), ButtonColor.Blue)
            .Place(214f, Buttons, 160f, 46f).Rect.name = "View job club";
        if (!choosing) Pending(box, book, 398f, Buttons);
    }

    private static void Pending(Transform box, JobBook book, float x, float y)
    {
        if (book.Next != "") return;
        var list = string.Join(", ", book.Applications.Keys.Select(id => DataTeams.Get(id)?.Name));
        var tip = list != "" ? T($"Waiting for replies from {list} ({book.Applications.Count}/3)") : T("Pick another club to see it above and apply.");
        if (list != "" || x > 0f) OneLine(box, tip, 17f, Soft, x, y, Width - x, 46f);
    }
}
