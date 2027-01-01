using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;
using static Quality.Deal;
using static Quality.SquadFacts;

namespace Quality;

internal sealed partial class TransfersPage
{
    private readonly Dictionary<SquadTab, ConfigEntry<string>> _worldColumns = new();
    private int _tab;
    private bool World => _tab == 1;
    private bool Listing => _tab == 2;
    private SquadTab _view;
    private int _period, _clubs, _kind;
    private WorldBook? _book;
    private TransferDeal? _first, _second;

    private static string UsualWorldColumns(SquadTab tab) => tab switch
    {
        SquadTab.Form => "Role, Age, Skill, Rating, Maps, Kills, Date, Fee",
        SquadTab.Contracts => "From, To, Date, Kind, Fee, Wage, Ends, Until",
        _ => "Age, From, To, Date, Kind, Rating, Fee, Value",
    };

    // Keep sorting and searching off the game's objects, even on Any time.
    private sealed record MoveInfo(string Id, string Name, string Role, int? Age, string? From, string? To,
        int Kind, string Search, bool Top, bool Future, int? Wage, float? Skill, DateTime? Ends, bool Comparable);

    private sealed class WorldBook
    {
        internal readonly DateTime Today = Home.Today.Date;
        internal readonly Dictionary<TransferDeal, MoveInfo> Info = new();
        internal readonly Dictionary<string, int?> Values = new();
        internal readonly List<TransferDeal> Due = new(), Done = new();
        internal readonly List<TransferDeal> Paid = new();
        internal readonly HashSet<string> Signed = new();
        internal readonly Dictionary<TransferDeal, SquadValue> SinceMove = new();
        internal readonly Queue<TransferDeal> Pending = new();
        internal TransferDeal? Biggest, Before;
        internal int Loans, Free;
        internal long Fees, Promised;
        internal bool Reading;
        private StatsAnswer _form;
        private readonly HashSet<string> _top = new();
        private readonly HashSet<(string, string)> _seen = new();
        private readonly List<TransferDeal> _rows = new();
        private readonly HashSet<string> _queued = new();
        private int _at, _filtered;
        private bool _complete;
        private (int Period, int Clubs, int Kind, string Search)? _filter;
        private string[] _words = Array.Empty<string>();
        private DateTime? _since;

        internal WorldBook()
        {
            foreach (var team in DataTeams.ERSTable())
            {
                _top.Add(team.Id);
                if (_top.Count == 50) break;
            }
            _form = ReadForm();
        }

        private readonly (int Moves, long Contracts) _state = StateNow();
        private static (int, long) StateNow() => (DataOffers.ContractTransfers.Count, MemberContract.StartedContractsVersion);

        /// <summary>Whether nothing has been agreed or signed since it was read.</summary>
        internal bool IsCurrent => Today == Home.Today.Date && _state == StateNow();

        internal void ReadFormAgain() => _form = ReadForm();

        private StatsAnswer ReadForm()
        {
            var stats = Statistics.In(new(Today.AddMonths(-3), Today));
            Reading = Statistics.IsReading;
            return stats;
        }

        internal bool FormReady()
        {
            if (!Reading || Statistics.IsReading) return false;
            _form = ReadForm();
            return !Reading;
        }

        internal SquadValue Figure(TransferDeal row, Column column)
        {
            var stats = _form.Players.GetValueOrDefault(row.Person.Id).Stats;
            if (stats.Maps == 0 && !Reading) return new("-", Grey, null);
            return SquadFacts.Form(stats, column switch
            {
                Column.Maps => SquadFigure.Maps, Column.Kills => SquadFigure.KillsPerDeath, _ => SquadFigure.Rating,
            }, Reading);
        }

        internal IComparable? Key(TransferDeal row, Column by)
        {
            var info = Info[row];
            return by switch
            {
                Column.Player => info.Name, Column.Age => info.Age, Column.From => info.From, Column.To => info.To,
                Column.Role => info.Role, Column.Kind => KindName(info.Kind), Column.Date => row.Day, Column.Fee => row.Fee,
                Column.Wage => info.Wage, Column.Skill => info.Skill, Column.Ends => info.Ends, Column.Until => row.Until,
                Column.Value => info.Comparable ? Ratio(row, Values.GetValueOrDefault(info.Id)) : null,
                _ => Figure(row, by).Order,
            };
        }

        internal int? Value(TransferDeal row)
        {
            var id = row.Person.Id;
            if (!Values.TryGetValue(id, out var value))
                Values[id] = value = row.Player is { } player && Visible(row) ? MarketValue.Of(player) : null;
            return value;
        }

        // TransfersWindow.BuildWorldTransferRows takes the first move for each (UserId, TeamInput).
        private void Add(ContractOffer offer)
        {
            if (offer == null || offer.User == null) return;
            var id = offer.UserId;
            if (offer._isActiveNegolations) Signed.Add(id);
            if (MemberContract.DealMovesNobody(offer)) return;
            if (offer._isActiveNegolations && offer.Departure == DepartureReason.None &&
                DataTeam.IsOwnedByUser(offer.TeamInput ?? "") && !DataTeam.IsOwnedByUser(offer.TeamOutput ?? ""))
                Promised += Math.Max(0, offer.TransferPrice);
            // The manager can buy the same player twice. Keep both before the world list drops repeats.
            if (!offer._isActiveNegolations && offer.Departure == DepartureReason.None && offer.TransferPrice > 0 &&
                offer.TypeContract != TypeContract.LOAN && DataTeam.IsOwnedByUser(offer.TeamInput ?? "") != DataTeam.IsOwnedByUser(offer.TeamOutput ?? ""))
            {
                var paid = new TransferDeal(offer, true, false, null, null);
                if (paid.Day <= Today) Paid.Add(paid);
            }
            if (!_seen.Add((id, offer.TeamInput ?? ""))) return;

            var row = new TransferDeal(offer, true, false, null, null);
            var name = row.Name;
            var role = row.Role;
            var from = row.From?.Name;
            var to = row.To?.Name;
            var kind = row.Loan ? 2 : string.IsNullOrEmpty(offer.TeamOutput) ? 3 : 1;
            var top = _top.Contains(offer.TeamOutput ?? "") || _top.Contains(offer.TeamInput ?? "") || _top.Contains(row.To?.Id ?? "");
            var visible = Visible(row);
            var end = row.Person.Contract is { IsContract: true } contract ? LoanWatch.DateOf(contract.EndDate) : (DateTime?)null;
            var until = row.Until is { } day ? T($"{day:d MMM yyyy}") : "";
            var search = $"{name} {row.Person.Country} {role} {Age(row)} {from} {to} {KindName(kind)} {row.Date} {until} {row.Amount} {row.Fee}";
            Info.Add(row, new(id, name, role, row.Person.BirthDate.Year > 1 ? row.Person.Age : null, from, to, kind, search,
                top, row.Day > Today || !row.Finished, visible && end != null ? row.Person.Contract.Salary : null,
                visible ? row.Player?.Rating : null, end, Comparable(row)));
            _rows.Add(row);
        }

        internal bool ReadOffers()
        {
            if (_complete) return true;
            var offers = DataOffers.ContractTransfers;
            var stop = Math.Min(_at + 32, offers.Count);
            while (_at < stop) Add(offers[_at++]);
            _complete = _at >= offers.Count;
            return _complete;
        }

        internal bool Read(int period, int clubs, int kind, string search)
        {
            if (_filter != (period, clubs, kind, search))
            {
                _filter = (period, clubs, kind, search);
                _words = search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                _since = period switch { 0 => Today.AddDays(-29), 1 => Today.AddMonths(-3).AddDays(1), 2 => Today.AddYears(-1).AddDays(1), _ => null };
                Due.Clear();
                Done.Clear();
                Pending.Clear();
                _queued.Clear();
                Biggest = Before = null;
                Loans = Free = _filtered = 0;
                Fees = 0;
            }
            ReadOffers();
            var through = Math.Min(_filtered + 256, _rows.Count);
            while (_filtered < through)
            {
                var row = _rows[_filtered++];
                var info = Info[row];
                if (clubs == 0 && !info.Top || kind != 0 && info.Kind != kind ||
                    !_words.All(w => info.Search.Contains(w, StringComparison.CurrentCultureIgnoreCase))) continue;
                if (_since.HasValue && !(row.Day >= _since))
                {
                    if (row.Day != null && (Before == null || row.Day > Before.Day)) Before = row;
                    continue;
                }
                (info.Future ? Due : Done).Add(row);
                if (info.Kind == 2) Loans++;
                if (info.Kind == 3) Free++;
                Fees += Math.Max(0, row.Fee ?? 0);
                if (Biggest == null || row.Fee > Biggest.Fee || row.Fee == Biggest.Fee && row.Day > Biggest.Day) Biggest = row;
                if (info.Comparable && !Values.ContainsKey(info.Id) && _queued.Add(info.Id)) Pending.Enqueue(row);
            }
            return _complete && _filtered == _rows.Count;
        }
    }

    private static string KindName(int kind) => kind switch { 2 => T("Loan"), 3 => T("Free"), _ => T("Transfer") };

    private WorldBook Book()
    {
        if (_book is { } known && known.IsCurrent) known.ReadFormAgain(); // A match can have been played since.
        else
        {
            _book = new();
            (_first, _second, _page) = (null, null, 1);
        }
        return _book!;
    }

    private void Views(Transform box)
    {
        NativeUi.Tabs(box, new[] { T("Overview"), T("Form"), T("Contracts") }, (int)_view, to =>
        {
            (_view, _order, _page) = ((SquadTab)to, null, 1);
            _part?.Refresh();
        }).Place(0f, 368f);
    }

    private void DrawWorld(FilledPart part, Transform box, NativeText count)
    {
        var book = Book();
        Views(box);
        TrainingPage.SmallList(box, new[] { T("Last 30 days"), T("Last 3 months"), T("Last 12 months"), T("Any time") },
            _period, to => Filter(to, _clubs, _kind), 350f, 373f, 162f, 30f);
        TrainingPage.SmallList(box, new[] { T("Top 50 clubs"), T("All clubs") },
            _clubs, to => Filter(_period, to, _kind), 518f, 373f, 148f, 30f);
        TrainingPage.SmallList(box, new[] { T("All kinds"), T("Transfer"), T("Loan"), T("Free") },
            _kind, to => Filter(_period, _clubs, to), 672f, 373f, 128f, 30f);
        OneLine(box, T("Choose columns"), 15f, SquadFacts.Light, 807f, 373f, 144f, 30f,
            TextAlignmentOptions.MidlineRight, least: Least).Clickable(ChooseColumns);

        var visible = new Queue<(TransferDeal Row, NativeText Label)>();
        var loading = OneLine(box, T("Reading transfers..."), 22f, Grey, 0f, 47f, Side, 40f);
        var search = _search;
        var moneyShown = false;
        var reading = true;
        var changed = false;
        NativePart? summary = null;
        NativePart? contents = null;
        var valueColumn = Columns().Contains(Column.Value);
        part.Work = () =>
        {
            if (book.Today != Home.Today.Date)
            {
                part.Refresh();
                return false;
            }
            if (search != _search)
            {
                search = _search;
                _first = _second = null;
                reading = true;
                visible.Clear();
                summary?.Remove();
                contents?.Remove();
                summary = contents = null;
                loading.Text = T("Reading transfers...");
            }
            if (reading)
            {
                if (!book.Read(_period, _clubs, _kind, search)) return true;
                reading = false;
                loading.Text = "";
                if (!moneyShown) MoneyFacts(box, new TransferFacts(book.Promised));
                moneyShown = true;
                changed = true;
            }
            if (book.FormReady())
            {
                summary?.Remove();
                summary = null;
                changed = true;
            }
            var busy = book.Pending.Count > 0;
            if (valueColumn)
            {
                for (var i = 0; i < 3; i++)
                {
                    if (visible.TryDequeue(out var cell)) cell.Label.Text = Difference(cell.Row, book.Value(cell.Row));
                    else if (book.Pending.TryDequeue(out var row)) book.Value(row);
                    else break;
                }
                if (busy && book.Pending.Count == 0) changed = true;
            }
            if (changed) Show();
            return true;
        };

        void Filter(int period, int clubs, int kind)
        {
            (_period, _clubs, _kind, _page, _first, _second) = (period, clubs, kind, 1, null, null);
            part.Refresh();
        }

        void Pick(TransferDeal row)
        {
            if (_first == row) (_first, _second) = (_second, null);
            else if (_second == row) _second = null;
            else if (_first == null) _first = row;
            else _second = row;
            changed = true;
        }

        void Show()
        {
            changed = false;
            visible.Clear();
            contents?.Remove();
            if (summary == null)
            {
                var total = book.Due.Count + book.Done.Count;
                count.Text = $"{total:N0} / {book.Info.Count:N0}";
                summary = Fill(box, Color.clear, 0f, 43f, Wide, 311f);
                WorldSummary(summary.Rect, book, total, Pick);
            }
            contents = Fill(box, Color.clear, 0f, 365f, Wide, High - 365f);
            var into = contents.Rect;
            if (_first != null) WorldPanel(into, book, _first, _second, Pick, () => changed = true);
            else
            {
                TrainingPage.Title(into, T("Transfers"), Side, 0f, Room);
                OneLine(into, T("Pick a transfer, then another to compare."), 17f, SquadFacts.Light, Side, 53f, Room, 35f, least: Least);
            }
            var groups = new List<(string Name, List<TransferDeal> Rows)>();
            if (book.Due.Count > 0) groups.Add((T("Still to come"), book.Due));
            groups.Add((T("Done"), book.Done));
            DrawTable(into, groups, book.Values, visible, book.Pending.Count == 0, Pick, () => changed = true,
                search.Length > 0 ? T("No results") : T("No transfers in this period"));
        }
    }

    private void WorldSummary(Transform into, WorldBook book, int total, Action<TransferDeal> pick)
    {
        var title = total == 0 ? (_search.Length > 0 ? T("No results") : T("No transfers in this period"))
            : _clubs == 0 ? T(total, "1 transfer involving a top 50 club", $"{total:N0} transfers involving top 50 clubs")
            : T(total, "1 transfer", $"{total:N0} transfers");
        OneLine(into, title, 28f, White, 0f, 4f, Side, 40f, bold: true, least: Least);
        if (total > 0)
        {
            var loans = T(book.Loans, "1 loan", $"{book.Loans} loans");
            var free = T(book.Free, "1 free agent", $"{book.Free} free agents");
            var line = T($"{Money(book.Fees)} in fees, {loans}, {free}. {book.Due.Count} still to come.");
            OneLine(into, line, 16f, SquadFacts.Light, 0f, 45f, Side, 28f, least: Least);
        }
        if ((book.Biggest ?? book.Before) is not { } row) return;
        var band = Fill(into, Even, 0f, 92f, Wide, 219f).Rect;
        band.name = "World transfer banner";
        if (row.Player is { } player)
            SquadCards.DrawBust(band, player, 0f, 0f, Wide, 219f, 274f, 480f, 14f, isBanner: true, flagWide: 650f,
                club: row.From ?? row.To, isShown: () => _part?.IsOpen == true && band != null);
        else
        {
            NativeUi.Face(band, row.Person, 219f).Place(140f, 0f);
            OneLine(band, row.Name, 24f, White, 369f, 75f, 210f, 50f, bold: true, least: Least);
        }
        const float x = 603f, room = 399f;
        Club(row.From, x);
        OneLine(band, T("→"), 20f, Green, x + 182f, 16f, 30f, 36f);
        Club(row.To, x + 215f);
        var fee = row.Fee > 0 ? row.Amount : KindName(book.Info[row].Kind);
        OneLine(band, fee, 40f, White, x, 57f, room, 60f, bold: true, least: 22f);
        var value = book.Value(row);
        var detail = Comparable(row) && value is > 0 ? AgainstValue(row, value.Value) : row.Name;
        if (row.Hold() is { Length: > 0 } reason) detail = reason;
        OneLine(band, detail, 16f, SquadFacts.Light, x, 121f, room, 32f, least: Least);
        OneLine(band, T("Profile"), 17f, White, x, 164f, 160f, 34f, bold: true).Clickable(row.Profile);
        OneLine(band, T("Details"), 17f, White, x + 185f, 164f, 170f, 34f, bold: true).Clickable(() => pick(row));
        var y = 17f;
        Fact(book.Biggest == null ? T("Last deal before this period") : book.Fees == 0 ? T("Latest deal") : T("Biggest deal"), row.Date);
        Fact(T("Role and age"), T($"{row.Role}, {Age(row)}"));
        var rating = book.Figure(row, Column.Rating);
        Fact(T("Rating, last 3 months"), rating.Text, rating.Ink);
        if (Previous(row) is { Fee: > 0 } earlier) Fact(T($"Fee in {earlier.Day:MMM yyyy}"), Money(earlier.Fee));
        if (book.Info[row].Ends is { } end) Fact(T("Contract until"), T($"{end:MMM yyyy}"));
        if (row.Until is { } until) Fact(T("Loan ends"), T($"{until:d MMM yyyy}"));

        void Fact(string label, string text, Color? ink = null)
        {
            Pair(band, 1026f, y, Wide - 1050f, label, text, ink);
            y += 31f;
        }

        void Club(DataTeam? team, float at)
        {
            if (team != null) NativeUi.Logo(band, team, true).PlaceInMiddle(at, 20f, 31f, 31f);
            var name = OneLine(band, team?.Name ?? T("No club"), 17f, White, at + 38f, 14f, 137f, 40f, bold: true, least: Least);
            if (team != null) name.Clickable(() => GamePages.OpenTeam(team));
        }
    }

    // Only a recorded purchase by the selling club tells us when it paid the earlier fee.
    private static (DateTime Day, int Fee)? Previous(TransferDeal row)
    {
        if (row.From == null || row.Day == null || row.Person.Contract?.History is not { } history) return null;
        (DateTime Day, int Fee)? last = null;
        foreach (var offer in history)
        {
            if (offer == null || offer.TeamInput != row.From.Id || offer.TypeContract != TypeContract.FULLTIME ||
                offer.Departure != DepartureReason.None || MemberContract.DealMovesNobody(offer) || offer.TransferDate.Year <= 1) continue;
            var day = LoanWatch.DateOf(offer.TransferDate);
            if (day < row.Day && (last == null || day > last.Value.Day)) last = (day, offer.TransferPrice);
        }
        return last;
    }

    private static void WorldPanel(Transform into, WorldBook book, TransferDeal first, TransferDeal? second,
        Action<TransferDeal> pick, Action changed)
    {
        TrainingPage.Title(into, second == null ? T("Picked transfer") : T("Compare transfers"), Side, 0f, Room - 100f);
        OneLine(into, T("Back"), 16f, SquadFacts.Light, Wide - 100f, 0f, 90f, 36f, TextAlignmentOptions.MidlineRight)
            .Clickable(() => pick(second ?? first));
        var rows = second == null ? new[] { first } : new[] { first, second };
        var width = Room / rows.Length;
        var firstValue = second == null ? 269f : 202f;
        var space = (Room - firstValue) / rows.Length;
        var body = Fill(into, Even, Side, TableTop - 365f, Room, 116f).Rect;
        for (var i = 0; i < rows.Length; i++)
        {
            var row = rows[i];
            var at = i * width;
            NativeUi.Face(body, row.Person, 102f).Place(at + 4f, 7f).Clickable(row.Profile);
            OneLine(body, row.Name, 23f, White, at + 112f, 8f, width - 128f, 34f, bold: true, least: Least).Clickable(row.Profile);
            OneLine(body, T($"{row.Role}, {Age(row)}"), 15f, SquadFacts.Light, at + 112f, 42f, width - 128f, 26f, least: Least);
            var from = row.From?.Name ?? T("No club");
            var to = row.To?.Name ?? T("No club");
            OneLine(body, T($"{from} → {to}"), 15f, SquadFacts.Light,
                at + 112f, 69f, width - 128f, 29f, least: Least);
        }
        var atRow = 0;
        Fact(T("Skill"), r => book.Info[r].Skill == null ? "?" : "");
        Fact(T("Rating, last 3 months"), r => book.Figure(r, Column.Rating).Text);
        Fact(T("Date"), r => r.Date);
        Fact(T("Fee"), r => r.Amount);
        Fact(T("Market value today"), r => book.Value(r) is { } known ? Money(known) : "?");
        var earlier = rows.ToDictionary(r => r, Previous);
        Fact(T("Previous fee"), r => earlier[r] is { Fee: > 0 } paid ? Money(paid.Fee) : "-");
        if (earlier.Values.Any(p => p.HasValue))
            Fact(T("Joined previous club"), r => earlier[r] is { } joined ? T($"{joined.Day:d MMM yyyy}") : "-");
        Fact(T("Contract until"), r => book.Info[r].Ends is { } end ? T($"{end:MMM yyyy}") : "-");
        Fact(T("Wage a month"), WageText);
        if (rows.Any(r => r.Loan)) Fact(T("Loan ends"), r => r.Until is { } end ? T($"{end:d MMM yyyy}") : "-");
        if (rows.Any(r => r.Hold() != "")) Fact(T("Locked"), r => r.Hold());
        if (second == null) Actions(into, first, changed);

        void Fact(string label, Func<TransferDeal, string> read)
        {
            const float high = 33f;
            var line = Fill(into, atRow % 2 == 0 ? Odd : Even, Side, 167f + atRow * high, Room, high).Rect;
            OneLine(line, label, 15f, Grey, 16f, 0f, firstValue - 22f, high, least: Least);
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var x = firstValue + space * i;
                if (atRow == 0 && book.Info[row].Skill is { } skill)
                    NativeUi.Stars(line, skill / 4f).Place(x + space - 126f, 5f, 110f, 25f);
                else
                {
                    var text = read(row);
                    var ink = atRow == 1 ? book.Figure(row, Column.Rating).Ink : White;
                    var cell = OneLine(line, text, 15f, ink, x, 0f, space - 16f, high, TextAlignmentOptions.MidlineRight, least: Least);
                    if (text.Length > 26) cell.Tooltip(text);
                }
            }
            atRow++;
        }
    }

    private bool ExtraCell(Transform into, TransferDeal row, Column column, TableTitle title, float x, float high, string hold)
    {
        var book = _book!;
        var ink = White;
        string text;
        switch (column)
        {
            case Column.Kind:
                text = KindName(book.Info[row].Kind);
                ink = Grey;
                break;
            case Column.Date:
                text = hold != "" ? T("Locked") : row.Day is { } day ? day.Year == book.Today.Year ? T($"{day:d MMM}") : T($"{day:d MMM yy}") : "-";
                break;
            case Column.Ends:
                text = (Listing ? row.Day : book.Info[row].Ends) is { } end ? T($"{end:MMM yyyy}") : "-";
                if (Listing && !row.Lent && row.Day <= book.Today.AddMonths(3)) ink = Orange;
                break;
            case Column.Skill:
                var known = World ? book.Info[row].Skill : ListSkill(row);
                text = known is { } skill ? T($"{skill:0.0}") : "?";
                break;
            case Column.Rating or Column.Maps or Column.Kills:
                var figure = book.Figure(row, column);
                (text, ink) = (figure.Text, figure.Ink);
                break;
            default: return false;
        }
        OneLine(into, text, 15f, ink, x, 0f, title.Width, high, title.IsRight ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft, least: Least);
        return true;
    }
}
