using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;
using static Quality.CupPage;
using static Quality.TrainingPage;

namespace Quality;

/// <summary>The start page for national events. The event tabs have their own entry in the game's page history.</summary>
internal static class International
{
    private const float Left = 38f, Right = 818f, Width = 760f;
    private const string Name = "international";
    private static ModPage _page = null!;

    internal static void Attach()
    {
        _page = ModPages.Add(Plugin.Id, Name, _ => T("International"), Draw,
            button: T("International"), icon: MenuIcon(), after: "tournaments", isShown: () => WorldCup.Book != null);
        _page.Canvas = new Vector2(1617f, 980f);
    }

    private static string? MenuIcon() => "international.png";

    internal static void Refresh() => _page.Refresh();

    internal static void Open()
    {
        if (GamePages.Current != $"{Plugin.Id}.{Name}" && CalendarController.Instance is not { IsDayInProgress: true }) _page.Open();
    }

    private static void Draw(ModPage page, Panel panel)
    {
        if (WorldCup.Book is not { } book)
        {
            panel.Note(T("There is no World Cup in this career now. You can switch it on in the settings of Quality Plus."));
            return;
        }

        panel.Box(980f, box =>
        {
            var cup = WorldCup.Current;
            var events = new List<CupListed> { EventOf(CupEvent.WorldCup) };
            if (WorldCup.Masters.Value) events.Add(EventOf(CupEvent.Masters));
            var next = events.OrderBy(e => e.First).First();
            var ranked = CupRanking.Ranked(book, cup?.Lock ?? WorldCup.Today);
            if (cup is { Coach.Length: > 0 })
            {
                Match(box, cup, country => ranked.FindIndex(r => r.Team.Country == country) + 1);
                Squad(box, cup);
            }
            else
            {
                Field(box, book, next);
                Job(box, cup, next);
            }
            // Keep the most recent champions in view while the other event is being prepared.
            var last = book.History.FindLast(h => h.End == CupEnd.Finished);
            if (last != null && last.Event != next.Event && events.Count == 2)
                events[events.FindIndex(e => e.Event == last.Event)] = CupLists.Listed(last);
            Events(box, events);
            Ranking(box, book, ranked, cup?.Event ?? CupEvent.WorldCup);

            CupListed EventOf(CupEvent ev) => Now(ev) is { } current ? CupLists.Listed(current) : CupLists.Coming(ev);
        });
    }

    private static void Heading(Transform box, float x, float y, string title, string detail = "", Action? open = null)
    {
        var start = TrainingPage.Title(box, title, x, y, Width) + 16f;
        if (detail == "") return;
        var link = OneLine(box, detail, 17f, Soft, start, y, x + Width - start, 38f, TextAlignmentOptions.MidlineRight, least: Least);
        if (open != null) link.Clickable(open);
    }

    private static void Title(Transform panel, string name, string detail)
    {
        OneLine(panel, name, 34f, White, 20f, 6f, 720f, 58f, bold: true);
        OneLine(panel, detail, 18f, Soft, 20f, 60f, 720f, 40f, least: Least);
    }

    private static void Match(Transform box, CupEdition cup, Func<string, int> rank)
    {
        var panel = PanelAt(box, Left, 46f, Width, 402f);
        var game = CupMatchDay.Next(cup);
        var date = game == null ? cup.Lock : cup.DateOf(game.Value.Day);
        Heading(box, Left, 6f, T("Next match"), game == null ? "" : date == WorldCup.Today ? T("Today") : T($"{date:d MMMM}"));
        Title(panel, EventName(cup.Event), game is { } g ? CupMatchDay.Fixture(cup, g.Day, g.Us) : CupMatchDay.Waiting(cup));
        OneLine(panel, T($"Target: {CupMail.Goal(cup.Goal)}."), 18f, Soft, 22f, 258f, 520f, 44f, least: Least);
        OneLine(panel, T("Match day"), 17f, LinkBlue, 550f, 258f, 186f, 44f, TextAlignmentOptions.MidlineRight)
            .Clickable(() => OpenCup(cup, CupTab.MatchDay)).Rect.name = "International plan";
        if (game is not { } match) return;
        Side(match.Us, 44f, true);
        OneLine(panel, T("vs"), 21f, Soft, 350f, 128f, 60f, 80f, TextAlignmentOptions.Midline);
        Side(match.Them, 470f, false);
        CupMatchDay.MatchButtons(panel, cup, date, 68f, 328f, 24f);

        void Side(CupTeam team, float x, bool ours)
        {
            CountryAt(panel, team, x, 128f, 274f, 80f, ours, 36f);
            var place = rank(team.Country);
            if (place > 0) OneLine(panel, T($"World ranking {place}"), 17f, Soft, x, 206f, 274f, 32f);
        }
    }

    private static void Squad(Transform box, CupEdition cup)
    {
        Heading(box, Right, 6f, T("Your squad"), T("Open squad"), () => OpenCup(cup, CupTab.Squad, cup.Coach));
        var panel = PanelAt(box, Right, 46f, Width, 402f);
        var team = (cup.Open ? Countries(cup.Keep, cup.Event) : cup.Field).Find(t => t.Country == cup.Coach)
            ?? cup.Provisional.Find(t => t.Country == cup.Coach);
        if (team == null) return;
        CountryAt(panel, team, 20f, 0f, 720f, 64f, true, 26f);
        var i = 0;
        foreach (var player in team.Five)
        {
            var line = RowAt(panel, i, 66f + i * 65f, Width, 65f);
            line.name = "International starter";
            PlayerAt(line, player, 65f, 366f, 742f);
            i++;
        }
    }

    private static void Field(Transform box, CupBook book, CupListed next)
    {
        var (ev, cup) = (next.Event, next.Cup);
        var masters = ev == CupEvent.Masters;
        Heading(box, Left, 6f, next.IsOn(WorldCup.Today) ? T("National event") : T("Next national event"),
            next.HasDates ? CupLists.When(next, WorldCup.Today) : T("The dates are set on 1 November."));
        var panel = PanelAt(box, Left, 46f, Width, 402f);
        Title(panel, next.Name, CupOverview.Dates(ev, next.Year, cup));
        OneLine(panel, T("Who takes part"), 19f, White, 20f, 116f, 260f, 44f, bold: true)
            .Clickable(() => CupPage.Open(ev, next.Year, CupTab.Road, null));
        OneLine(panel, masters ? T("8 countries, by world ranking") : T("The 16 strongest fives"), 17f, Soft, 286f, 116f, 454f, 44f, TextAlignmentOptions.MidlineRight);
        var field = cup is { Open: false } ? cup.Field.OrderBy(t => t.Seed).ToList()
            : book.Seeds(Countries("", ev), ev, RankedOn(ev));
        var width = masters ? 374f : 187f;
        for (var i = 0; i < field.Count; i++)
        {
            var team = field[i];
            var cell = Fill(panel, Color.clear, 6f + i / 4 * width, 178f + i % 4 * 43f, width, 43f);
            var line = RowAt(cell.Rect, i % 4, 0f, width, 43f, () => CupPage.Open(ev, next.Year, CupTab.Squad, team.Country));
            line.name = "International entrant";
            CountryAt(line, team, 10f, 0f, width - 16f, 43f, size: 18f);
        }
        if (field.Count == 0) OneLine(panel, T("No country can field five players."), 19f, Soft, 20f, 178f, 720f, 43f);
        if (cup is not { Open: false }) OneLine(panel, T("As of today"), 16f, Soft, 20f, 352f, 720f, 36f, TextAlignmentOptions.MidlineRight);
    }

    private static void Job(Transform box, CupEdition? cup, CupListed next)
    {
        Heading(box, Right, 6f, T("You coach no country"), T("Offers arrive by mail before an event"));
        var panel = PanelAt(box, Right, 46f, Width, 402f);
        if (cup is { Open: true, Job: CupJob.Offered } && WorldCup.Today < cup.Lock
            && cup.Provisional.Find(t => t.Country == cup.Offer) is { } team)
        {
            var name = NameOf(cup.Offer);
            NativeUi.Flag(panel, FlagOf(team)).Place(22f, 14f, 120f, 120f);
            OneLine(panel, T($"{name} Esports Federation"), 29f, White, 166f, 18f, 574f, 58f, bold: true, least: Least);
            OneLine(panel, CupMail.Subject(cup, name), 17f, LinkBlue, 166f, 74f, 574f, 38f, bold: true, least: Least);
            Lines(panel, CupMail.Invitation(cup, team, name), 17f, White, 22f, 144f, 716f, 162f);
            CupMatchDay.ReplyButtons(panel, cup, 24f, 328f, 190f, 26f);
            return;
        }
        Title(panel, T("National teams"), cup?.Job == CupJob.Declined ? T("Offer declined.") : T("You have no national match coming up."));
        Lines(panel, WorldCup.Masters.Value
            ? T("Federations can invite you in November for the Nations Masters and in December before a World Cup. You keep your club job.")
            : T("A federation can invite you in December before a World Cup. You keep your club job."), 20f, White, 22f, 110f, 716f, 140f);
        NativeUi.Button(panel, next.Name, () => CupPage.Open(next.Event, next.Year, CupTab.Overview, null), ButtonColor.Cyan).Place(22f, 328f, 360f);
    }

    private static void Events(Transform box, List<CupListed> events)
    {
        Heading(box, Left, 456f, T("National events"));
        var panel = PanelAt(box, Left, 498f, Width, 466f);
        var y = 0f;
        foreach (var one in events)
        {
            var masters = one.Event == CupEvent.Masters;
            var over = one.IsOver(WorldCup.Today);
            var on = one.IsOn(WorldCup.Today);
            var status = over ? T("Finished") : on ? T("Running") : T("Upcoming");
            var dates = one.HasDates ? T($"{one.First:dd.MM.yyyy} - {one.Last:dd.MM.yyyy}") : T($"Nov/Dec {one.Year}");
            CupLists.Logo(Fill(panel, Color.clear, 20f, y + 24f, 130f, 100f).Rect, one.Event);
            OneLine(panel, dates, 16f, Soft, 174f, y + 20f, 408f, 34f);
            OneLine(panel, one.Name, 26f, White, 174f, y + 46f, 408f, 48f, bold: true, least: Least);
            OneLine(panel, masters ? T("8 countries   /   Every year") : T("16 countries   /   Every two years"),
                16f, Soft, 174f, y + 92f, 408f, 34f);
            Fill(panel, Line, 592f, y + 22f, 152f, 2f);
            Tmp(OneLine(panel, status, 17f, over ? Orange : on ? Good : Soft, 592f, y + 24f, 152f, 38f, TextAlignmentOptions.Midline)).fontStyle |= FontStyles.UpperCase;
            Fill(panel, Line, 592f, y + 62f, 152f, 2f);
            NativeUi.Button(panel, T("Details"), () => CupPage.Open(one.Event, one.Year, CupTab.Overview, null), ButtonColor.Cyan)
                .Place(596f, y + 80f, 144f).Rect.name = $"International {one.Event}";
            y += 144f;
        }
    }

    private static void Ranking(Transform box, CupBook book, List<(CupTeam Team, int Points)> ranked, CupEvent ev)
    {
        Heading(box, Right, 456f, T("World ranking"), T("Open full ranking"), () => CupPage.Open(ev, null, CupTab.Ranking, null));
        var panel = PanelAt(box, Right, 498f, Width, 340f);
        ColumnAt(panel, T("Pos."), 18f, 64f, 32f);
        ColumnAt(panel, T("Country"), 104f, 286f, 32f);
        ColumnAt(panel, T("Points"), 390f, 104f, 32f, true);
        ColumnAt(panel, T("Last World Cup"), 500f, 240f, 32f);
        var past = book.History.Where(h => !h.IsMasters && h.End == CupEnd.Finished).ToList();
        var last = past.LastOrDefault();
        var ours = ranked.FindIndex(r => r.Team.Country == WorldCup.Current?.Coach);
        for (var i = 0; i < Math.Min(7, ranked.Count); i++)
        {
            var index = i == 6 && ours > i ? ours : i;
            var (team, points) = ranked[index];
            var line = RowAt(panel, i, 35f + i * 43f, Width, 43f, () => CupPage.Open(ev, null, CupTab.Squad, team.Country));
            line.name = "International rank";
            OneLine(line, $"{index + 1}", 19f, Soft, 18f, 0f, 64f, 43f);
            CountryAt(line, team, 104f, 0f, 280f, 43f, index == ours);
            OneLine(line, $"{points}", 19f, White, 390f, 0f, 104f, 43f, TextAlignmentOptions.Midline);
            CupRanking.PlaceAt(line, last, team.Country, 500f, 240f);
        }

        Heading(box, Right, 838f, T("Past World Cup winners"));
        if (last == null)
        {
            OneLine(box, T("There hasn't been a World Cup yet."), 18f, Soft, Right + 18f, 876f, 720f, 82f);
            return;
        }
        var winners = Fill(box, Color.clear, Right, 874f, Width, 90f).Rect;
        var result = RowAt(winners, 0, 0f, Width, 90f, () => OpenCup(last));
        result.name = "International winner";
        OneLine(result, $"{last.Year}", 21f, Soft, 20f, 0f, 84f, 90f);
        CupRanking.Winner(result, last);
        OneLine(result, T("Best result"), 16f, Soft, 490f, 8f, 250f, 30f, TextAlignmentOptions.MidlineRight);
        OneLine(result, CupRanking.Best(past.Where(h => h.Coach != "")), 18f, White, 490f, 40f, 250f, 34f, TextAlignmentOptions.MidlineRight, least: Least);
    }
}
