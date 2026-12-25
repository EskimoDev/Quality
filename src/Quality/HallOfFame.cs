using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;

namespace Quality;

/// <summary>
/// A page with the best players of the whole career, and every year's top 20. It is laid out like the game's Statistics page: a table on the
/// left, and the player who is chosen on the right. It only reads.
/// </summary>
internal sealed class HallOfFame
{
    internal const int FullSeason = 40;
    private const int Listed = 30, Podium = 3, PerPage = 17;
    private const float Wide = 1050f, High = 980f, Right = 1077f, RowHeight = 40f;

    private sealed record Legend(string Id, string Nick, double Points, IReadOnlyList<Honour> Honours, PlayerSeason? Best);

    private readonly ConfigEntry<bool> _on;
    private readonly ModPage _page;
    private readonly PlayerCareer _career;

    // What the player has open. It stays when they come back to the page.
    private int? _year;
    private string? _chosen;
    private int _tablePage = 1; // 0 for the one with the player who is chosen.

    internal HallOfFame(ConfigFile file, PlayerCareer career)
    {
        _career = career;
        _on = file.Bind("Ratings", "HallOfFame", true, "Adds a Hall of fame page with the best players of your career and every year's top 20.");
        _page = ModPages.Add(Plugin.Id, "hall-of-fame", _ => _year is { } year ? T($"Top 20 of {year}") : T("Hall of fame"), Draw, button: T("Hall of fame"), icon: "hall-of-fame.png", after: "tournaments", isShown: () => _on.Value);
        _page.Canvas = new Vector2(Right + HallPlayer.Wide, High);
        _page.Work = Work;
        _on.SettingChanged += (_, _) => { _countedFor = default; ModPages.Refresh(); TopPlayerEmails.Refresh(); };
        GameEvents.CareerOpened += () =>
        {
            Show(null);
            (_countedFor, _isCounting, _listed) = (default, false, new());
            _left.Clear();
            _legends.Clear();
            _comparedNext.Clear();
        };
        GameEvents.MatchFinished += _ => _countedFor = default;
    }

    internal void AddRow() => ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Ratings"))
        .Toggle(T("Hall of fame"), _on, T("A page below Tournaments with the best players of your career, and every year's top 20. Click a player to see what they won."));

    internal bool IsOn => _on.Value;

    /// <summary>Opens the page on one year's top 20.</summary>
    /// <param name="player">The id of who is chosen there, or null for the first.</param>
    internal void Open(int year, string? player = null)
    {
        Show(year);
        (_chosen, _tablePage) = (player, 0);
        _page.Open();
    }

    private void Show(int? year)
    {
        (_year, _chosen, _tablePage) = (year, null, 1);
        _page?.Refresh();
    }

    // Who is on the page

    private (long Day, int Years, int Places) _countedFor;
    private bool _isCounting;
    private Queue<string> _left = new();
    private readonly List<Legend> _legends = new();
    private List<Legend> _listed = new();
    private readonly Queue<PlayerSeason> _comparedNext = new();

    /// <summary>The best players as far as they have been counted. Until that is done again, the list from before stays.</summary>
    private List<HallEntry> Best()
    {
        var places = Honours.Top20Years.Sum(year => Honours.Top20(year).Count);
        var now = (GlobalValues.CurrentDate.Date.Ticks, Seasons.Years.Count, places);
        if (now != _countedFor)
        {
            (_countedFor, _left, _isCounting) = (now, new(Honours.Everyone()), true);
            _legends.Clear();
        }
        if (_isCounting) CountSome();
        return _listed.Select((l, i) => EntryOf(i + 1, l.Id, l.Honours) with { Points = l.Points, Season = l.Best }).ToList();
    }

    /// <summary>A long career has a thousand players who won something, so they are counted a few at a time. True once all are.</summary>
    private bool CountSome()
    {
        const int budget = 4;
        var (years, watch) = (Seasons.Years, Stopwatch.StartNew());
        while (_left.Count > 0)
        {
            if (watch.ElapsedMilliseconds >= budget) return false;
            if (LegendOf(_left.Dequeue(), years) is { } legend) _legends.Add(legend);
        }
        (_listed, _isCounting) = (_legends.OrderByDescending(l => l.Points).Take(Listed).ToList(), false);
        return true;
    }

    /// <summary>Goes on after the page was drawn: first with counting, and then with the averages the right part needs, so that a click shows it at once.</summary>
    private bool Work()
    {
        if (_year != null) return false;
        if (_isCounting)
        {
            if (CountSome()) _page.Refresh();
            return true;
        }
        if (Seasons.IsReading || _comparedNext.Count == 0) return false;
        var season = _comparedNext.Dequeue();
        Averages.ForYear(season.Year).Bars(season.All);
        return true;
    }

    private static HallEntry EntryOf(int place, string id, IReadOnlyList<Honour> honours)
    {
        var player = DataPlayers.Get(id);
        return new(place, id, player, honours) { Team = string.IsNullOrEmpty(player?.TeamId) ? null : DataTeams.Get(player!.TeamId) };
    }

    private static List<HallEntry> Top20(int year)
    {
        var averages = Averages.ForYear(year);
        var hadOneBefore = Honours.Top20Years.Contains(year - 1);
        return Honours.Top20(year).Select(p =>
        {
            var honours = Honours.Of(p.PlayerId);
            var season = averages.Of(p.PlayerId);
            var earlier = honours.Where(h => h.Kind == HonourKind.Top20 && h.Year < year).ToList();
            var last = earlier.FirstOrDefault(h => h.Year == year - 1);
            return EntryOf(p.Place, p.PlayerId, honours) with
            {
                Year = year, Season = season, Team = season?.Teams.LastOrDefault() is { } team ? DataTeams.Get(team) : null,
                Before = hadOneBefore ? (last?.Place, earlier.Count == 0 ? T("new") : T("back")) : null,
            };
        }).ToList();
    }

    private static Legend? LegendOf(string id, IReadOnlyList<int> years)
    {
        var honours = Honours.Of(id);
        var points = honours.Sum(h => PointsFor(h));
        if (points == 0 || DataPlayers.Get(id) is not { } player) return null;
        var seasons = FullSeasons(years.Select(year => Seasons.Of(id, year)).OfType<PlayerSeason>());
        return new(id, player.Nick, points + seasons.Sum(s => Math.Max(0, s.All.Rating - 1) * 200), honours, seasons.FirstOrDefault());
    }

    /// <summary>Those with enough maps to be compared, the best first.</summary>
    internal static List<PlayerSeason> FullSeasons(IEnumerable<PlayerSeason> seasons) => seasons.Where(s => s.All.Maps >= FullSeason).OrderByDescending(s => s.All.Rating).ToList();

    internal static int PointsFor(Honour honour) => (honour.Kind, honour.Tier) switch
    {
        (HonourKind.Top20, _) => honour.Place switch { 1 => 100, 2 => 80, 3 => 65, <= 5 => 50, <= 10 => 35, _ => 20 },
        (HonourKind.Mvp, TournamentType.Major) => 40,
        (HonourKind.Mvp, TournamentType.T1) => 25,
        (HonourKind.Mvp, TournamentType.T2) => 8,
        (HonourKind.Major, _) => 30,
        (HonourKind.Tier1, _) => 12,
        (HonourKind.Tier2, _) => 3,
        _ => 0,
    };

    internal static List<(string Name, List<Placing> Events)> Finishes(IReadOnlyList<Placing> results) =>
        new[] { (T("1st"), 1, 1), (T("2nd"), 2, 2), (T("3rd-4th"), 3, 4) }
            .Select(g => (g.Item1, results.Where(r => r.Place >= g.Item2 && r.Place <= g.Item3).ToList())).ToList();

    // The page. A click on a player changes only the marks and the right part.

    private List<HallEntry> _entries = new(), _rows = new(); // All of them, and those in the table now.
    private readonly List<(string Id, NativePart Mark)> _marks = new();
    private RectTransform _box = null!;
    private NativeTable? _table;
    private NativePart? _right;

    private void Draw(ModPage page, Panel panel) => panel.Box(High, box =>
    {
        (_box, _table, _right) = (box, null, null);
        _marks.Clear();
        _comparedNext.Clear();
        var years = Honours.Top20Years;
        if (_year is { } open && !years.Contains(open)) _year = null;
        _entries = _year is { } year ? Top20(year) : Best();
        DrawTabs(years);
        if (_entries.Count == 0)
        {
            Write(box, _isCounting ? T("Still counting what everyone has won.")
                : T("Nobody has won anything yet. Players appear here once they win an MVP award or a tournament from tier 2 up, or reach a yearly top 20."), 16f, HallPlayer.Words, 10f, 60f, Wide - 20f, 24f);
            return;
        }

        if (_entries.All(e => e.Id != _chosen)) _chosen = _entries[0].Id;
        foreach (var entry in _entries.Where(e => e.Place <= Podium)) DrawCard(entry);
        DrawTable(_entries.Where(e => e.Place > Podium).ToList());
        Mark();
        DrawRight();
        if (_year == null)
            foreach (var season in _entries.Select(e => e.Season).OfType<PlayerSeason>().GroupBy(s => s.Year)) _comparedNext.Enqueue(season.First());
    });

    private void DrawTabs(IReadOnlyList<int> years)
    {
        const int most = 5;
        const float y = 2f, height = 40f, gap = 30f;
        var best = NativeUi.Tabs(_box, new[] { T("Best players") }, _year == null ? 0 : -1, _ => Show(null)).Place(0f, y);
        if (_entries.Count > 0) OneLine(_box, T(_entries.Count, "1 player", $"{_entries.Count} players"), 17f, HallPlayer.Muted, Wide - 150f, y, 150f, height, TextAlignmentOptions.MidlineRight);
        if (years.Count == 0) return;

        var x = best.Rect.sizeDelta.x + gap;
        Fill(_box, new Color(1f, 1f, 1f, 0.44f), x, y + 11f, 1f, 18f);
        x += gap;
        var name = OneLine(_box, T("Top 20"), 18f, HallPlayer.Muted, x, y, 150f, height);
        x += Mathf.Min(150f, WidthOf(name)) + gap;
        var (newest, older) = (years.Take(most).ToList(), years.Skip(most).ToList());
        var tabs = NativeUi.Tabs(_box, newest.Select(n => $"{n}").ToList(), _year is { } open ? newest.IndexOf(open) : -1, at => Show(newest[at])).Place(x, y);
        if (older.Count == 0) return;
        x += tabs.Rect.sizeDelta.x + gap;
        NativeUi.Dropdown(_box, older.Select(o => $"{o}").Prepend(T("Older")).ToList(), _year is { } old ? older.IndexOf(old) + 1 : 0, at => { if (at > 0) Show(older[at - 1]); }).Place(x, y, 130f, 36f);
    }

    private void DrawCard(HallEntry entry)
    {
        const float width = 343f, height = 153f, gap = 10f, x = 180f, room = width - x - 8f;
        var theme = ThemeOf(entry.Place)!;
        var dark = Hex(0x0e1117, 0.92f);
        var card = DrawPortrait(_box, theme, entry.Player, (entry.Place - 1) * (width + gap), 48f, width, height, 0.46f, 83f, 147f);
        card.Rect.name = "HallCard";
        NativeUi.Fade(card.Rect, dark, solidLeft: false).Place(125f, 0f, 60f, height);
        Fill(card.Rect, dark, 185f, 0f, width - 185f, height);
        OneLine(card.Rect, $"#{entry.Place}", 32f, theme.Ink, x, 9f, room, 44f, bold: true);
        OneLine(card.Rect, entry.Nick, 22f, White, x, 48f, room, 32f, bold: true);
        HallPlayer.DrawTeam(card.Rect, entry, 15f, x, 76f, room);
        var (value, label) = entry.Year == null ? (T($"{entry.Points:0}"), T("points")) : (entry.Season is { All.Rounds: > 0 } season ? Averages.Two(season.All.Rating) : "", T("rating"));
        if (value != "")
        {
            var number = OneLine(card.Rect, value, 22f, White, x, 102f, 80f, 34f, bold: true);
            var after = Mathf.Min(80f, WidthOf(number)) + 8f;
            OneLine(card.Rect, label, 15f, HallPlayer.Words, x + after, 103f, room - after, 34f);
        }
        _marks.Add((entry.Id, Fill(card.Rect, Hex(0xffe11a), 0f, 0f, 5f, height)));
        card.Clickable(() => Choose(entry.Id));
    }

    // The table

    private static readonly Color PlaceInk = Hex(0xbf942c);
    private static Cell Dash => new("-", Tone.Soft);

    private static Column Number(string title, float width) => new(title, width, Right: true) { FitText = true };
    private static Cell Count(int count) => count == 0 ? Dash : $"{count}";
    private static Cell Small(string text, int year) => $"{text} <size=85%>{HallPlayer.MutedTag}{year}</color></size>";

    private void DrawTable(List<HallEntry> all)
    {
        _rows = new();
        var pages = Math.Max(1, (all.Count + PerPage - 1) / PerPage);
        if (_tablePage == 0) _tablePage = Math.Max(0, all.FindIndex(e => e.Id == _chosen)) / PerPage + 1;
        _tablePage = Math.Clamp(_tablePage, 1, pages);
        DrawFoot(pages > 1);
        if (all.Count == 0) return;

        Action<RectTransform, HallEntry>? extras = null;
        Func<HallEntry, Cell[]> cells;
        int name;
        if (_year is not { } year)
        {
            name = 2;
            _table = Make(3, Number("#", 70f), new("", 60f, Right: true), new(T("Player")) { FitText = true }, Number(T("Points"), 100f), Number(T("Best season"), 126f),
                Number(T("Best place"), 112f), Number(T("MVP"), 80f), Number(T("Majors"), 104f), Number(T("Tier 1"), 96f));
            cells = e => new Cell[]
            {
                Place(e), Cell.Player(e.Id), Who(e), T($"{e.Points:0}"), e.Season is { } best ? Small(Averages.Two(best.All.Rating), best.Year) : Dash,
                e.Honours.Where(h => h.Kind == HonourKind.Top20).Select(h => h.Place).DefaultIfEmpty().Min() is > 0 and var top ? $"#{top}" : Dash,
                Count(e.Count(HonourKind.Mvp)), Count(e.Count(HonourKind.Major)), Count(e.Count(HonourKind.Tier1)),
            };
            _table.Title(3)!.Tooltip(AboutPoints);
            _table.Title(5)!.Tooltip(T("Best place in a yearly Top 20"));
            TrophyBeside(_table.Title(7)!, HonourKind.Major);
            TrophyBeside(_table.Title(8)!, HonourKind.Tier1);
        }
        else
        {
            var change = all[0].Before != null;
            var columns = new List<Column> { Number("#", 70f), new("", 60f, Right: true), new(T("Player")) { FitText = true }, Number(T("Rating"), 110f), Number(T("K/D"), 100f), Number(T("Maps"), 100f), Number(T("MVP"), 90f), Number(T("Titles"), 110f) };
            if (change) columns.Insert(1, Number(T($"vs {year - 1}"), 66f));
            name = change ? 3 : 2;
            _table = Make(0, columns.ToArray());
            cells = e =>
            {
                var stats = e.Season is { All.Rounds: > 0 } season ? season.All : default;
                var ratio = Averages.Share(stats.Kills, stats.Deaths);
                var row = new List<Cell>
                {
                    Place(e), Cell.Player(e.Id), Who(e), stats.Rounds > 0 ? Averages.Two(stats.Rating) : "", ratio is { } kd ? new Cell(Averages.Two(kd), kd >= 1 ? Tone.Good : Tone.Bad) : "",
                    stats.Maps > 0 ? $"{stats.Maps}" : "", Count(e.Count(HonourKind.Mvp)), Count(e.Count(HonourKind.Major) + e.Count(HonourKind.Tier1) + e.Count(HonourKind.Tier2)),
                };
                if (change) row.Insert(1, Change(e));
                return row.ToArray();
            };
            var (titles, changes) = (_table.Title(columns.Count - 1)!.Rect, _table.Title(1)?.Rect); // The second is only used if there is that column.
            extras = (row, e) =>
            {
                if (change && e.Before?.Place is { } before && before != e.Place)
                    NativeUi.Arrow(row, before > e.Place, before > e.Place ? Tone.Good : Tone.Bad).Place(changes!.anchoredPosition.x + 9f, (RowHeight - 8f) / 2f);
                if (e.Count(HonourKind.Major) > 0) DrawTrophy(row, new Honour(HonourKind.Major, 0, 1, "", ""), titles.anchoredPosition.x + titles.sizeDelta.x / 2f + 13f, 10f, 16f, 20f);
            };
        }
        // Over the photos too, as in the game.
        var player = _table.Title(name)!;
        player.Place(player.Rect.anchoredPosition.x - 54f, 0f, 200f);
        if (pages > 1) NativeUi.PageNumbers(_box, pages, _tablePage, to => { _tablePage = to; FillRows(); Mark(); }).Place((Wide - 460f) / 2f, 930f);
        FillRows();

        void FillRows()
        {
            _table!.Clear();
            _rows = all.Skip((_tablePage - 1) * PerPage).Take(PerPage).ToList();
            foreach (var entry in _rows)
            {
                _table.Row(cells(entry), onClick: () => Choose(entry.Id));
                extras?.Invoke(_table.Rows[^1], entry);
            }
        }

        NativeTable Make(int sorted, params Column[] columns) =>
            NativeUi.Table(_box, Wide, columns, new TableOptions { RowHeight = RowHeight, SortedBy = sorted, FramedRows = PerPage }).Place(0f, 210f);

        static Cell Place(HallEntry e) => new Cell($"{e.Place}") { Ink = PlaceInk };
        static Cell Who(HallEntry e) => new Cell(e.Nick) { Below = $"{e.Name} {e.TeamName}".Trim() };
        static Cell Change(HallEntry e)
        {
            if (e.Before is not { } before) return "";
            if (before.Place is not { } old) return before.Word;
            return old == e.Place ? "=" : new Cell($"{Math.Abs(old - e.Place)}", old > e.Place ? Tone.Good : Tone.Bad);
        }
    }

    /// <summary>A small trophy to the left of a title, which stays centred over its numbers.</summary>
    private static void TrophyBeside(NativePart title, HonourKind kind)
    {
        const float width = 16f, height = 20f;
        var words = title.Rect.GetComponent<TMP_Text>();
        var size = title.Rect.sizeDelta;
        var x = size.x / 2f - words.GetPreferredValues(words.text.ToUpperInvariant(), 10000f, 0f).x / 2f - width - 4f;
        if (x >= 0f) DrawTrophy(title.Rect, new Honour(kind, 0, 1, "", ""), x, (size.y - height) / 2f, width, height);
    }

    private static string AboutPoints =>
        T($"The points are Quality's own. They count places in the yearly top 20, MVP awards, titles from tier 2 up, and how far a season's EMTV rating is above 1.00. A season needs at least {FullSeason} maps for that.");

    /// <summary>The line below the table. The mouse shows the whole explanation.</summary>
    /// <param name="hasPages">Leaves room for the page numbers.</param>
    private void DrawFoot(bool hasPages)
    {
        var (text, more) = _isCounting && _year == null ? (T("Still counting what everyone has won."), "")
            : Seasons.IsReading ? (T("Still reading past years."), _year is { } year ? T($"Still reading past years, the newest first. Until {year} is ready, teams, bars and fourth places can be missing.")
                : T("Still reading past years, the newest first. Season ratings from the years before that don't count yet, so the order can still change."))
            : _year == null ? (T("The points are Quality's own."), AboutPoints) : (T("Titles and results are from Majors, tier 1 and tier 2."), "");
        var line = OneLine(_box, text, 14f, HallPlayer.Muted, 10f, 943f, hasPages ? 280f : Wide - 20f, 24f);
        if (more != "") line.Tooltip(more);
    }

    // Who is chosen

    private void Choose(string id)
    {
        if (id == _chosen) return;
        _chosen = id;
        Mark();
        DrawRight();
    }

    private void Mark()
    {
        foreach (var (id, mark) in _marks) mark.Visible = id == _chosen;
        if (_table != null) _table.Marked = _rows.FindIndex(e => e.Id == _chosen) is >= 0 and var at ? at : null;
    }

    private void DrawRight()
    {
        _right?.Remove();
        _right = Fill(_box, Color.clear, Right, 0f, HallPlayer.Wide, High);
        _right.Rect.name = "HallPlayer";
        HallPlayer.Draw(_right.Rect, _entries.First(e => e.Id == _chosen), _career);
    }
}
