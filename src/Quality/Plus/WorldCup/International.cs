using System;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;
using static Quality.CupPage;
using static Quality.TrainingPage;

namespace Quality;

/// <summary>The start page for national events, with everything that is about more than one of them. Each event has its own page, see <see cref="CupPage"/>.</summary>
internal static class International
{
    internal enum IntlTab { Overview, Events, Ranking, History }

    private const float Right = 780f, Width = 760f, Panels = 106f, High = 402f;
    private const string Name = "international";
    private static ModPage _page = null!;
    private static IntlTab _tab; // It stays when the player comes back with the arrows.

    /// <summary>The page itself, for the event pages to keep its button on the left lit.</summary>
    internal static ModPage Page => _page;

    internal static void Attach()
    {
        _page = ModPages.Add(Plugin.Id, Name, _ => T("International"), Draw,
            button: T("International"), icon: MenuIcon(), after: "tournaments", isShown: () => WorldCup.Book != null);
        _page.Canvas = new Vector2(1617f, 980f);
        GameEvents.CareerOpened += () => _tab = IntlTab.Overview;
    }

    private static string? MenuIcon() => "international.png";

    internal static void Refresh() => _page.Refresh();

    /// <summary>Where the links on Home, on Tournaments and in the letters lead.</summary>
    internal static void Open() => Open(IntlTab.Overview);

    internal static void Open(IntlTab tab)
    {
        if (CalendarController.Instance is { IsDayInProgress: true }) return;
        _tab = tab;
        if (GamePages.Current == $"{Plugin.Id}.{Name}") Refresh();
        else _page.Open();
    }

    private static void Draw(ModPage page, Panel panel)
    {
        if (WorldCup.Book is not { } book)
        {
            panel.Note(T("There is no CSWC in this career now. You can switch it on in the settings of Quality Plus."));
            return;
        }
        panel.Box(980f, box =>
        {
            var names = new[] { T("Overview"), T("Events"), T("Ranking"), T("History") }; // As in IntlTab.
            NativeUi.Tabs(box, names, (int)_tab, at =>
            {
                _tab = (IntlTab)at;
                Refresh();
            }).Place(38f, 8f);
            var into = Fill(box, Color.clear, 38f, 60f, PageWide, PageHigh).Rect;
            into.name = $"International {_tab}";
            var coach = WorldCup.Coach == "" ? T("You coach no country") : $"{Tag(Good)}{T($"You coach {NameOf(WorldCup.Coach)}")}</color>";
            switch (_tab)
            {
                case IntlTab.Events:
                    Head(into, T("National events"), coach);
                    CupPanels.Draw(into, book);
                    break;
                case IntlTab.Ranking:
                    Head(into, T("International ranking"), $"{T("Invitations as the ranking stands today")}     /     {coach}");
                    CupRanking.DrawTable(PanelAt(into, 0f, 76f, PageWide, 832f), book);
                    break;
                case IntlTab.History:
                    Head(into, T("International history"), coach);
                    CupRanking.DrawHistory(into, book);
                    break;
                default:
                    Head(into, WorldCup.Coach == "" ? T("National teams") : T("Your national team"), coach);
                    Overview(into, book);
                    break;
            }
        });
    }

    private static void Overview(Transform into, CupBook book)
    {
        var cup = WorldCup.Current is { Coach.Length: > 0 } now ? now : WorldCup.Coming is { Coach.Length: > 0 } coming ? coming : null;
        var offer = WorldCup.Coming is { Job: CupJob.Offered } open && WorldCup.Today < open.Lock ? open : null;
        var asked = offer?.Provisional.Find(t => t.Country == offer.Offer);
        if (cup != null)
        {
            Match(into, cup);
            // A country can ask for the January Cup while the player coaches at the CSWC before it.
            if (offer != null && asked != null) Job(into, offer, asked, Right);
            else Squad(into, cup, cup.Coach);
        }
        else if (offer != null && asked != null)
        {
            Job(into, offer, asked, 0f);
            Squad(into, offer, offer.Offer);
        }
        else NextEvent(into, book);
        Coming(into, book);
    }

    private static void Heading(Transform into, float x, float y, string title, string detail = "", Action? open = null)
    {
        var start = TrainingPage.Title(into, title, x, y, Width) + 16f;
        if (detail == "") return;
        var link = OneLine(into, detail, 17f, Soft, start, y, x + Width - start, 38f, TextAlignmentOptions.MidlineRight, least: Least);
        if (open != null) link.Clickable(open);
    }

    // The player's next match

    private static void Match(Transform into, CupEdition cup)
    {
        Heading(into, 0f, 68f, T("Next match"));
        var panel = PanelAt(into, 0f, Panels, Width, High);
        CupLists.Logo(Fill(panel, Color.clear, 22f, 18f, 130f, 100f).Rect, cup.Event);
        var game = CupMatchDay.Next(cup);
        var date = game == null ? cup.Lock : cup.DateOf(game.Value.Day);
        var isToday = game != null && date == WorldCup.Today;
        // On the day itself its buttons are at the bottom.
        var low = isToday ? 270f : 338f;
        OneLine(panel, T($"Target: {CupMail.Goal(cup.Goal)}."), 18f, Soft, 22f, low, 520f, 44f, least: Least);
        OneLine(panel, T("Match day"), 18f, LinkBlue, 550f, low, 186f, 44f, TextAlignmentOptions.MidlineRight, least: Least)
            .Clickable(() => OpenCup(cup, CupTab.MatchDay)).Rect.name = "International plan";
        if (game is not { } match)
        {
            OneLine(panel, EventName(cup.Event), 28f, White, 174f, 28f, 566f, 48f, bold: true, least: Least);
            OneLine(panel, CupNext.Days(cup.Event, cup.Year, cup), 18f, Soft, 174f, 72f, 566f, 36f, least: Least);
            Lines(panel, CupMatchDay.Waiting(cup), 20f, White, 22f, 150f, 716f, 90f);
            return;
        }
        OneLine(panel, CupOverview.StageOf(cup, new CupSeries { Day = match.Day, One = match.Us.Country }), 28f, White, 174f, 28f, 566f, 48f, bold: true, least: Least);
        var length = cup.OneMap(match.Day) ? T("One map") : T("Best of three");
        OneLine(panel, T($"{date:d MMMM yyyy}     /     {length}"), 18f, Soft, 174f, 72f, 566f, 36f, least: Least);
        Side(match.Us, 60f, true);
        OneLine(panel, T("vs"), 20f, Soft, 352f, 150f, 56f, 64f, TextAlignmentOptions.Midline);
        Side(match.Them, 440f, false);
        if (isToday) CupMatchDay.MatchButtons(panel, cup, date, 68f, 328f, 24f);

        void Side(CupTeam team, float x, bool ours)
        {
            CountryAt(panel, team, x, 150f, 290f, 64f, ours, 28f);
            OneLine(panel, Before(cup, team), 18f, Soft, x, 212f, 290f, 36f, least: Least);
        }
    }

    /// <summary>How a country's last match at the event ended. Before its first one, its seed.</summary>
    private static string Before(CupEdition cup, CupTeam team)
    {
        if (cup.Results.LastOrDefault(m => m.Has(team.Country)) is not { } last) return T($"Seed {team.Seed}");
        var other = NameOf(last.One == team.Country ? last.Two : last.One);
        if (last.IsWalkover) return last.Winner == team.Country ? T($"No match against {other}, went through") : T($"No match against {other}");
        var score = CupOverview.ScoreOf(last, team.Country);
        return last.Winner == team.Country ? T($"Beat {other} {score}") : T($"Lost to {other} {score}");
    }

    /// <param name="country">The one the player coaches, or that asks them to.</param>
    private static void Squad(Transform into, CupEdition cup, string country)
    {
        var ours = cup.Coach == country;
        Heading(into, Right, 68f, ours ? T("Your squad") : T("Provisional squad"), T("Open squad"), () => OpenCup(cup, CupTab.Squad, country));
        var panel = PanelAt(into, Right, Panels, Width, High);
        var team = (cup.Open ? Countries(cup.Keep, cup.Event) : cup.Field).Find(t => t.Country == country)
            ?? cup.Provisional.Find(t => t.Country == country);
        if (team == null) return;
        var plays = cup.Open ? team.Five.ToList() : CupSquads.Playing(cup, team);
        var bench = string.Join(", ", team.Substitutes.Where(p => !plays.Contains(p)).Select(p => NickOf(p.Id)));
        var note = CupMatchDay.WhoPlays(cup, team);
        CountryAt(panel, team, 20f, 0f, bench + note == "" ? 720f : 340f, 64f, ours, 26f);
        if (bench != "") OneLine(panel, T($"Substitutes: {bench}"), 17f, Soft, 370f, note == "" ? 0f : 2f, 370f, note == "" ? 64f : 28f, TextAlignmentOptions.MidlineRight, least: Least).Rect.name = "International substitutes";
        if (note != "") OneLine(panel, note, 16f, Orange, 370f, bench == "" ? 0f : 32f, 370f, bench == "" ? 64f : 28f, TextAlignmentOptions.MidlineRight, least: Least).Rect.name = "Cup who plays";
        var i = 0;
        foreach (var player in plays)
        {
            var line = RowAt(panel, i, 66f + i * 65f, Width, 65f);
            line.name = "International starter";
            PlayerAt(line, player, 65f, 366f, 742f);
            i++;
        }
    }

    // Without a country

    private static void Job(Transform into, CupEdition cup, CupTeam team, float x)
    {
        Heading(into, x, 68f, T("Job offer"));
        var panel = PanelAt(into, x, Panels, Width, High);
        var name = NameOf(cup.Offer);
        NativeUi.Flag(panel, FlagOf(team)).Place(22f, 14f, 120f, 120f);
        OneLine(panel, CupMail.Sender(cup), 28f, White, 166f, 18f, 574f, 58f, bold: true, least: Least);
        OneLine(panel, CupMail.Subject(cup, name), 17f, LinkBlue, 166f, 74f, 574f, 38f, bold: true, least: Least);
        Lines(panel, CupMail.Invitation(cup, team, name), 17f, White, 22f, 144f, 716f, 162f);
        CupMatchDay.ReplyButtons(panel, cup, 24f, 328f, 190f, 26f);
    }

    /// <summary>The event that is on or comes next, and its countries.</summary>
    private static void NextEvent(Transform into, CupBook book)
    {
        var next = CupPanels.Next(book);
        Heading(into, 0f, 68f, next.IsOn(WorldCup.Today) ? T("National event") : T("Next national event"),
            WorldCup.Coming is { Job: CupJob.Declined } ? T("Offer declined.") : T("Offers arrive by mail before an event"));
        CupPanels.Panel(into, book, next, 0f, Panels, Width, 398f);
        var isLocked = next.Cup is { Open: false };
        Heading(into, Right, 68f, T("Who takes part"), isLocked ? "" : T("As of today"));
        var panel = PanelAt(into, Right, Panels, Width, High);
        var coming = isLocked ? null : CupNext.Of(book, next.Event);
        CupPanels.Names(panel, coming?.Placed ?? next.Cup!.Entrants().OrderBy(t => t.Seed).ToList(), coming?.Free ?? 0, 8f, Width, High - 18f,
            team => CupPage.Open(next.Event, next.Year, CupTab.Squad, team.Country));
    }

    private static void Coming(Transform into, CupBook book)
    {
        const float row = 50f;
        Heading(into, 0f, 530f, T("What comes next"));
        var panel = PanelAt(into, 0f, 568f, PageWide, 318f);
        ColumnAt(panel, T("Date"), 18f, 300f, 48f);
        ColumnAt(panel, T("Event"), 332f, 250f, 48f);
        ColumnAt(panel, T("Stage"), 592f, 250f, 48f);
        ColumnAt(panel, WorldCup.Coach == "" ? T("Who gets in") : T("For you"), 852f, 640f, 48f);
        var steps = CupStep.All(book);
        var list = CupRoad.ListIn(panel, PageWide, 52f, 5f * row + 4f, steps.Count * row);
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            var line = RowAt(list, i, i * row, PageWide - 20f, row, () => CupPage.Open(step.Event, step.Year, CupTab.Overview, null));
            line.name = "International next";
            OneLine(line, step.Date, 18f, Soft, 18f, 0f, 304f, row, least: Least);
            OneLine(line, EventName(step.Event), 18f, White, 332f, 0f, 250f, row, bold: true, least: Least);
            OneLine(line, step.Stage, 18f, White, 592f, 0f, 250f, row, least: Least);
            OneLine(line, step.Words, 18f, step.Faded ? Soft : White, 852f, 0f, 650f, row, least: Least);
        }
    }
}
