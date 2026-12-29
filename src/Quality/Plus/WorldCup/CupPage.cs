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
    internal enum CupTab { Overview, Road, Squad, MatchDay, Ranking }

    /// <summary>The size of a tab, below the row with their names.</summary>
    internal const float PageWide = 1540f, PageHigh = 908f;

    private const string Name = "world-cup";
    private static ModPage? _page;

    // What the player has open. It stays when they come back to the page.
    private static CupTab _tab;
    private static CupEvent? _event; // Null for the one that is on or being prepared.
    private static int? _year;
    private static (CupEvent Event, int Year)? _current; // The last one that was on or being prepared when the page was drawn.
    private static string? _country;

    // Reading every player takes a moment, so it is done once a day for each event and not for each drawing. International can show both.
    private static Dictionary<CupEvent, ((DateTime Day, string Keep, int Year, int Relationships) For, List<CupTeam> Teams)> _counted = new();
    private static int _relationships;

    internal static void Attach()
    {
        _page = ModPages.Add(Plugin.Id, Name, _ => EventName(WorldCup.Book is { } book ? Shown(book) : CupEvent.WorldCup), Draw);
        _page.Canvas = new Vector2(1617f, 980f);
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
        Refresh();
    }

    /// <summary>Opens the overview of one World Cup or Masters.</summary>
    internal static void ShowYear(CupEvent ev, int year)
    {
        (_event, _year) = (ev, year);
        Show(CupTab.Overview);
    }

    /// <summary>Switches the open tab to the other event.</summary>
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
        if (IsOpen) Refresh();
        else _page.Open();
    }

    internal static void OpenCup(CupEdition cup, CupTab tab = CupTab.Overview, string? country = null) => Open(cup.Event, cup.Year, tab, country);

    /// <summary>The event on the page. Asked for its title and again for what is below that, so both always agree.</summary>
    private static CupEvent Shown(CupBook book)
    {
        // What the player chose before this one began would hide it, even on a match day.
        if (WorldCup.Current is { } now && (now.Event, now.Year) != _current) (_current, _event, _year) = ((now.Event, now.Year), null, null);
        return HasMasters(book) ? _event ?? WorldCup.Current?.Event ?? CupEvent.WorldCup : CupEvent.WorldCup;
    }

    private static void Draw(ModPage page, Panel panel)
    {
        if (WorldCup.Book is not { } book)
        {
            panel.Note(T("There is no World Cup in this career now. You can switch it on in the settings of Quality Plus."));
            return;
        }
        var ev = Shown(book);
        panel.Box(980f, box =>
        {
            NativeUi.Tabs(box, new[] { T("Overview"), T("Road to the Cup"), T("Squad"), T("Match day"), T("Ranking and history") }, (int)_tab, tab => Show((CupTab)tab)).Place(38f, 8f);
            if (HasMasters(book) && _tab != CupTab.Ranking)
                SmallList(box, new[] { T("World Cup"), T("Nations Masters") }, (int)ev, at => ShowEvent((CupEvent)at), 38f + PageWide - 220f, 10f, 220f, 36f).Rect.name = "Cup event";
            var into = Fill(box, Color.clear, 38f, 60f, PageWide, PageHigh).Rect;
            into.name = $"Cup {_tab}";
            switch (_tab)
            {
                case CupTab.Road: CupRoad.Draw(into, book, ev); break;
                case CupTab.Squad: CupSquadTab.Draw(into, ev, _country); break;
                case CupTab.MatchDay: CupMatchDay.Draw(into, Now(ev)); break;
                case CupTab.Ranking: CupRanking.Draw(into, book); break;
                default: CupOverview.Draw(into, book, ev, _year); break;
            }
        });
    }

    // What the tabs ask

    internal static string EventName(CupEvent ev) => ev == CupEvent.Masters ? T("Nations Masters") : T("Counter-Strike World Cup");

    /// <summary>Whether this career has to do with the Masters at all. Past ones stay to look at after it is switched off.</summary>
    internal static bool HasMasters(CupBook book) => WorldCup.Masters.Value || book.History.Exists(h => h.IsMasters);

    /// <summary>The World Cup or Masters that is on or being prepared, or null.</summary>
    internal static CupEdition? Now(CupEvent ev) => WorldCup.Current is { } cup && cup.Event == ev ? cup : null;

    /// <summary>The year of the one that is on or comes next.</summary>
    internal static int YearOf(CupEvent ev) => Now(ev)?.Year ?? CupBook.Following(ev, WorldCup.Today);

    /// <summary>The day the ranking counts for the one that is on or comes next. The date of a Masters is only known from November on.</summary>
    internal static DateTime RankedOn(CupEvent ev) => Now(ev)?.Lock ?? (ev == CupEvent.WorldCup ? new DateTime(YearOf(ev), 1, 2) : new DateTime(YearOf(ev), 11, 20));

    /// <summary>Every country with its best five as of today.</summary>
    /// <param name="keep">Who stays in a standoff.</param>
    internal static List<CupTeam> Countries(string keep, CupEvent ev)
    {
        var year = YearOf(ev);
        var now = (WorldCup.Today, keep, year, Volatile.Read(ref _relationships));
        if (!_counted.TryGetValue(ev, out var last) || last.For != now) _counted[ev] = last = (now, CupSquads.Countries(keep, ev, year));
        return last.Teams;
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
    internal static void CountryAt(Transform into, CupTeam team, float x, float y, float width, float height, bool ours = false, float size = 19f)
    {
        var side = FlagAt(into, team, x, y, height, size) + 10f;
        OneLine(into, NameOf(team.Country), size, ours ? Good : White, x + side, y, width - side, height, bold: ours, least: Least);
    }

    /// <summary>The photo, the nick and the club, up to a line.</summary>
    internal static void PlayerAt(Transform into, CupPlayer player, float height, float club, float end)
    {
        var side = height - 8f;
        if (DataPlayers.Get(player.Id) is { } known) NativeUi.Face(into, known, side).Place(16f, 4f);
        OneLine(into, NickOf(player.Id), 20f, White, 30f + side, 0f, club - side - 42f, height, bold: true, least: Least);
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
