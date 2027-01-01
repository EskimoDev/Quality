using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;
using static Quality.TrainingPage;

namespace Quality;

/// <summary>
/// The page of the World Cup with its tabs, and the parts they share.
/// </summary>
internal static class CupPage
{
    internal enum CupTab { Calendar, Overview, Road, Squad, MatchDay, Qualifier, Groups, Knockout }

    /// <summary>The size of a tab, below the row with their names.</summary>
    internal const float PageWide = 1540f, PageHigh = 908f;

    private const string Name = "world-cup";
    private static ModPage? _page;

    // What the player has open. It stays when they come back to the page.
    private static CupTab _tab = CupTab.Overview;
    private static CupEvent? _event; // Null for the one that is on or being prepared.
    private static int? _year;
    private static (CupEvent Event, int Year)? _current; // The last one that was on or being prepared when the page was drawn.
    private static string? _country;

    // Reading every player takes a moment, so it is done once a day for each event and not for each drawing. International shows all of them.
    // The year is 0 for an event that is the same for every year, see HasReplies.
    private static Dictionary<(CupEvent Event, int Year), ((DateTime Day, string Keep, int Relationships, string Squad) For, List<CupTeam> Teams)> _counted = new();
    private static int _relationships;

    internal static void Attach()
    {
        _page = ModPages.Add(Plugin.Id, Name, _ => EventName(WorldCup.Book is { } book ? Shown(book) : CupEvent.WorldCup), Draw);
        _page.Canvas = new Vector2(1617f, 980f);
        _page.Under = International.Page;
        GameEvents.CareerOpened += CupOwnSquad.Forget;
        GameEvents.CareerOpened += () => (_tab, _event, _year, _current, _country, _counted) = (CupTab.Overview, null, null, null, null, new());
        GameEvents.Signed += _ => _counted = new();
    }

    /// <summary>After something in the book has changed.</summary>
    internal static void Refresh()
    {
        _page?.Refresh();
        International.Refresh();
    }

    internal static void RelationshipsChanged() => Interlocked.Increment(ref _relationships);

    private static void Show(CupTab tab)
    {
        _tab = tab;
        CupOwnSquad.Forget();
        Refresh();
    }

    /// <summary>Opens the overview of one edition.</summary>
    internal static void ShowYear(CupEvent ev, int year)
    {
        (_event, _year) = (ev, year);
        Show(CupTab.Overview);
    }

    /// <summary>Switches the open tab to another event.</summary>
    internal static void ShowEvent(CupEvent ev)
    {
        (_event, _year) = (ev, null);
        Refresh();
    }

    /// <summary>Opens the squad of one country.</summary>
    internal static void ShowSquad(string country)
    {
        _country = country;
        Show(CupTab.Squad);
    }

    private static bool IsOpen => GamePages.Current == $"{Plugin.Id}.{Name}";

    /// <summary>Opens the page from anywhere in the career, on this event and year.</summary>
    /// <param name="year">Null for the one that is on or comes next, or else the last one.</param>
    /// <param name="country">Whose squad to show on the Squad tab.</param>
    internal static void Open(CupEvent ev, int? year, CupTab tab, string? country)
    {
        if (_page == null || !GamePages.IsOpen || CalendarController.Instance is { IsDayInProgress: true }) return;
        if (WorldCup.Current is { } now) _current = (now.Event, now.Year); // Or drawing would go back to that one.
        (_event, _year, _tab) = (ev, year, tab);
        if (country != null) _country = country;
        CupOwnSquad.Forget();
        if (IsOpen) Refresh();
        else _page.Open();
    }

    internal static void OpenCup(CupEdition cup, CupTab tab = CupTab.Overview, string? country = null) => Open(cup.Event, cup.Year, tab, country);

    /// <summary>The event on the page. Asked for its title and again for what is below that, so both always agree.</summary>
    private static CupEvent Shown(CupBook book)
    {
        // What the player chose before this one began would hide it, even on a match day.
        if (WorldCup.Current is { } now && (now.Event, now.Year) != _current) (_current, _event, _year) = ((now.Event, now.Year), null, null);
        return _event is { } picked && EventsOf(book).Contains(picked) ? picked : WorldCup.Current?.Event ?? CupEvent.WorldCup;
    }

    private static void Draw(ModPage page, Panel panel)
    {
        if (WorldCup.Book is not { } book)
        {
            panel.Note(T("There is no CSWC in this career now. You can switch it on in the settings of Quality Plus."));
            return;
        }
        var ev = Shown(book);
        panel.Box(980f, box =>
        {
            var shown = Edition(book, ev);
            var wide = IsWide(ev, shown.Cup);
            // The overview of a World Cup with a qualifier is the stage it is at. Any other event has all its stages on the overview.
            var tab = wide && _tab == CupTab.Overview ? CupStages.Of(shown.Cup) : !wide && _tab is CupTab.Qualifier or CupTab.Groups or CupTab.Knockout ? CupTab.Overview : _tab;
            var tabs = wide ? new (CupTab Tab, string Name)[]
            {
                (CupTab.Qualifier, T("Qualifier")), (CupTab.Groups, T("Groups")), (CupTab.Knockout, T("Knockout")),
                (CupTab.Squad, T("Squad")), (CupTab.MatchDay, T("Match day"))
            } : new (CupTab Tab, string Name)[]
            {
                (CupTab.Calendar, T("Calendar")), (CupTab.Overview, T("Overview")), (CupTab.Road, T("Road to the Cup")),
                (CupTab.Squad, T("Squad")), (CupTab.MatchDay, T("Match day"))
            };
            NativeUi.Tabs(box, tabs.Select(t => t.Name).ToArray(), Array.FindIndex(tabs, t => t.Tab == tab), at => Show(tabs[at].Tab)).Place(38f, 8f);
            if (wide)
            {
                // Two pages about more than this one World Cup, beside its tabs.
                Link(CupTab.Road, T("Road to the Cup"), 1010f, 180f);
                Link(CupTab.Calendar, T("Calendar"), 1210f, 128f);
            }
            var events = EventsOf(book);
            if (events.Count > 1 && tab != CupTab.Calendar)
                SmallList(box, events.Select(ShortName).ToList(), events.IndexOf(ev), at => ShowEvent(events[at]), 38f + PageWide - 220f, 10f, 220f, 36f).Rect.name = "Cup event";
            var into = Fill(box, Color.clear, 38f, 60f, PageWide, PageHigh).Rect;
            into.name = $"Cup {tab}";

            void Link(CupTab to, string name, float x, float width) =>
                OneLine(box, name, 18f, tab == to ? White : LinkBlue, x, 8f, width, 40f, TextAlignmentOptions.MidlineRight, bold: tab == to, least: Least)
                    .Clickable(() => Show(to)).Rect.name = $"Tab {name}";

            switch (tab)
            {
                case CupTab.Qualifier: CupStages.Qualifier(into, book, shown.Year, shown.Cup, shown.Years); break;
                case CupTab.Groups: CupStages.Groups(into, shown.Year, shown.Cup, shown.Years); break;
                case CupTab.Knockout: CupStages.Knockout(into, shown.Year, shown.Cup, shown.Years); break;
                case CupTab.Calendar: CupCalendar.Draw(into, book); break;
                case CupTab.Road: CupRoad.Draw(into, book, ev); break;
                // The squads as of today, unless the player looks at a year that is over.
                case CupTab.Squad: CupSquadTab.Draw(into, ev, _country, _year != null && shown.Cup is { End: not CupEnd.Playing, Field.Count: > 0 } past ? past : null); break;
                case CupTab.MatchDay: CupMatchDay.Draw(into, Now(ev)); break;
                default: CupOverview.Draw(into, book, ev, shown.Year, shown.Cup, shown.Years); break;
            }
        });
    }

    /// <summary>The edition the player looks at: the year they picked, or else the one that is on, comes next or was last. Null if it isn't made yet.</summary>
    private static (int Year, CupEdition? Cup, List<int> Years) Edition(CupBook book, CupEvent ev)
    {
        var now = Now(ev);
        var next = YearOf(ev);
        var past = book.History.Where(h => h.Event == ev).ToList();
        var years = past.Select(h => h.Year).Concat(WorldCup.IsOn(ev) ? new[] { next } : Array.Empty<int>()).Distinct().OrderByDescending(y => y).ToList();
        var year = _year is { } picked && years.Contains(picked) ? picked : now?.Year ?? (past.Count > 0 ? past[^1].Year : next);
        return (year, now?.Year == year ? now : past.Find(h => h.Year == year), years);
    }

    /// <summary>Whether an edition has a qualifier and 32 countries. Until its squads lock that goes by how many countries can field five today.</summary>
    internal static bool IsWide(CupEvent ev, CupEdition? cup) => ev == CupEvent.WorldCup
        && (cup is { Field.Count: > 0 } or { End: not CupEnd.Playing } ? cup.IsWide : CupBook.IsWide(Countries(cup?.Keep ?? "", ev).Count(HasFive)));

    /// <summary>The years of an event, at the end of the line with the name of the tab.</summary>
    internal static void YearList(Transform into, CupEvent ev, int year, List<int> years)
    {
        if (years.Count > 1)
            SmallList(into, years.Select(y => $"{y}").ToList(), years.IndexOf(year), at => ShowYear(ev, years[at]), PageWide - 130f, 14f, 130f, 36f).Rect.name = "Cup year";
    }

    /// <summary>The first and the last match day of a World Cup. One that isn't made yet has the days it is planned for.</summary>
    internal static (DateTime First, DateTime Last) WorldDays(int year, CupEdition? cup) =>
        cup != null ? (cup.FirstMatch, cup.Last) : (new(year, 1, 2), new(year, 1, 10));

    // What the tabs ask

    internal static string EventName(CupEvent ev) => ev == CupEvent.WorldCup ? T("CSWC") : ShortName(ev);

    internal static string ShortName(CupEvent ev) => ev switch
    {
        CupEvent.Masters => T("Nations Masters"), CupEvent.JanuaryCup => T("January Cup"), CupEvent.MayCup => T("May Cup"), _ => T("CSWC")
    };

    /// <summary>The days of a January Cup or a May Cup.</summary>
    internal static string DatesOf(CupEdition cup) => cup.OneDay ? T($"{cup.First:d MMMM yyyy}") : DatesOf(cup.First);
    internal static string DatesOf(DateTime first) => DatesOf((first, first.AddDays(1)));
    internal static string DatesOf((DateTime First, DateTime Last) days) => T($"{days.First.Day}–{days.Last:d MMMM yyyy}");

    /// <summary>Whether this career has to do with the Masters at all. Past ones stay to look at after it is switched off.</summary>
    internal static bool HasMasters(CupBook book) => WorldCup.Masters.Value || book.History.Exists(h => h.IsMasters);
    internal static bool HasSmall(CupBook book) => WorldCup.Cups.Value || book.History.Exists(h => h.IsSmall);

    /// <summary>The events this career has to do with, in the order of their numbers.</summary>
    internal static List<CupEvent> EventsOf(CupBook book) =>
        Enum.GetValues<CupEvent>().Where(ev => WorldCup.IsOn(ev) || book.History.Exists(h => h.Event == ev)).ToList();

    /// <summary>The edition of an event that is on or being prepared, or null.</summary>
    internal static CupEdition? Now(CupEvent ev) => WorldCup.Current is { } cup && cup.Event == ev ? cup : WorldCup.Coming is { } next && next.Event == ev ? next : null;

    /// <summary>The year of the one that is on or comes next.</summary>
    internal static int YearOf(CupEvent ev) => Now(ev)?.Year ?? CupBook.Following(ev, WorldCup.Today);

    /// <summary>The day the ranking counts for the one that is on or comes next. The date of a Masters is only known from November on.</summary>
    internal static DateTime RankedOn(CupEvent ev) => Now(ev)?.Lock ?? DayOf(ev, YearOf(ev));

    /// <summary>The day the squads of an edition lock as long as it isn't made yet. Only a guess for a Masters.</summary>
    internal static DateTime DayOf(CupEvent ev, int year) => ev switch
    {
        CupEvent.WorldCup => new DateTime(year, 1, 2), CupEvent.Masters => new DateTime(year, 11, 20), _ => CupBook.SmallFirst(ev, year)
    };

    /// <summary>Whether players can decline an event, which they decide for each year.</summary>
    internal static bool HasReplies(CupEvent ev) => ev is CupEvent.Masters or CupEvent.MayCup;

    /// <summary>Every country with its best five as of today.</summary>
    /// <param name="keep">Who stays in a standoff.</param>
    /// <param name="edition">The year of the event. Null for the one that is on or comes next.</param>
    internal static List<CupTeam> Countries(string keep, CupEvent ev, int? edition = null)
    {
        var year = edition ?? YearOf(ev);
        var own = Now(ev) is { Open: true, Squad.Count: > 0 } cup && cup.Keep == keep && cup.Year == year ? cup : null; // With the squad the coach has chosen.
        var now = (WorldCup.Today, keep, Volatile.Read(ref _relationships), own == null ? "" : string.Join(",", own.Squad));
        var at = (ev, HasReplies(ev) ? year : 0);
        if (_counted.TryGetValue(at, out var last) && last.For == now) return last.Teams;
        foreach (var old in _counted.Where(c => c.Value.For.Day != WorldCup.Today).Select(c => c.Key).ToList()) _counted.Remove(old);
        var teams = own == null ? CupSquads.Countries(keep, ev, year) : CupSquads.For(own);
        _counted[at] = (now, teams);
        return teams;
    }

    internal static bool HasFive(CupTeam team) => team.Five.Count() == 5;

    internal static string NameOf(string country) => Translations.Country(country);
    internal static string NickOf(string id) => id != "" && DataPlayers.Get(id) is { } player ? player.Nick : T("Unknown player");

    // Parts that several tabs have

    /// <summary>The large name of the tab, and grey words at the other end.</summary>
    /// <param name="end">Where the grey words end.</param>
    internal static void Head(Transform into, string name, string detail, float end = PageWide)
    {
        OneLine(into, name, 34f, White, 0f, 0f, 700f, 64f, bold: true);
        OneLine(into, detail, 20f, Soft, 720f, 0f, end - 720f, 64f, TextAlignmentOptions.MidlineRight, least: Least);
    }

    internal static RectTransform PanelAt(Transform into, float x, float y, float width, float height, string? title = null) =>
        NativeUi.Panel(into, title).Place(x, y, width, height).Rect;

    /// <summary>A row of a list. Every other one is a little lighter, and it lights up if a click opens something.</summary>
    internal static RectTransform RowAt(Transform into, int index, float y, float width, float height, Action? open = null)
    {
        var row = Fill(into, Color.clear, 0f, y, width, height);
        Catching(row);
        if (index % 2 == 0) Fill(row.Rect, Strip, 5f, 0f, width - 10f, height);
        if (open == null) return row.Rect;
        var light = Fill(row.Rect, Color.white, 5f, 0f, width - 10f, height);
        LightUp(row.Clickable(open), light);
        return row.Rect;
    }

    /// <summary>What the game's picture of a flag goes by. That is its own spelling, which its players have.</summary>
    internal static string FlagOf(CupTeam team)
    {
        var known = team.Players.Count > 0 ? DataPlayers.Get(team.Players[0].Id)?.Country : null;
        return string.IsNullOrEmpty(known) ? team.Country : known;
    }

    /// <summary>A flag in the middle of a line of text. The letters sit a little below the middle of their box, so the flag does too.</summary>
    /// <returns>How wide it is.</returns>
    internal static float FlagAt(Transform into, CupTeam team, float x, float y, float height, float size)
    {
        var side = Mathf.Min(height - 6f, size * 1.8f);
        NativeUi.Flag(into, FlagOf(team)).Place(x, y + (height - side) / 2f + size * 0.28f, side, side);
        return side;
    }

    /// <summary>A country's flag and name. Yours is bold and green.</summary>
    internal static void CountryAt(Transform into, CupTeam team, float x, float y, float width, float height, bool ours = false, float size = 19f, bool faded = false)
    {
        var side = FlagAt(into, team, x, y, height, size) + 10f;
        OneLine(into, NameOf(team.Country), size, ours ? Good : faded ? Soft : White, x + side, y, width - side, height, bold: ours, least: Least);
    }

    /// <summary>The photo, the nick and the club, up to a line.</summary>
    /// <param name="faded">For someone who can't be chosen.</param>
    internal static void PlayerAt(Transform into, CupPlayer player, float height, float club, float end, bool faded = false)
    {
        var side = height - 8f;
        if (DataPlayers.Get(player.Id) is { } known) NativeUi.Face(into, known, side).Place(16f, 4f);
        OneLine(into, NickOf(player.Id), 20f, faded ? Soft : White, 30f + side, 0f, club - side - 42f, height, bold: true, least: Least);
        var team = player.Club == "" ? null : DataTeams.Get(player.Club);
        if (team != null) NativeUi.Logo(into, team).Place(club, (height - 34f) / 2f, 34f, 34f);
        OneLine(into, team?.Name ?? T("Free agent"), 19f, Soft, club + 46f, 0f, end - club - 46f, height, least: Least);
    }

    /// <summary>The title of a column.</summary>
    internal static void ColumnAt(Transform into, string text, float x, float width, float height, bool centred = false) =>
        OneLine(into, text, 17f, Soft, x, 2f, width, height, centred ? TextAlignmentOptions.Midline : TextAlignmentOptions.MidlineLeft, least: Least);

    /// <summary>Lets the whole part take a click. Without this only its words would, where there are any.</summary>
    internal static void Catching(NativePart part) => part.Rect.GetComponent<UnityEngine.UI.Graphic>().raycastTarget = true;
}
