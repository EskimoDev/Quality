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
    private readonly Dictionary<SquadTab, ConfigEntry<string>> _listColumns = new();
    private int _listTeam;
    private (Column By, bool Down)? _pastOrder;

    private static string UsualListColumns(SquadTab tab) => tab switch
    {
        SquadTab.Form => "Role, Age, Skill, Maps, Kills, Rating, Price, Asked",
        SquadTab.Contracts => "Age, Ends, Wage, Until, Price, Value, Listed, Asked",
        _ => "Role, Rating, Ends, Wage, Price, Market, Asked",
    };

    private List<TransferDeal> ListRows(DateTime today)
    {
        var rows = new List<TransferDeal>();
        var seen = new HashSet<string>();
        var main = GlobalValues.DataTeam;
        var academy = main.GetAcademyTeam();
        foreach (var person in TransferMemberList.CollectOwnListings(DataOffers.Pricelist))
            Add(person, person.TeamId, listed: true);
        foreach (var person in ComingUp.LentOut())
            Add(person, LoanEngine.ResolveLoanParentId(person.Contract), lent: true);
        foreach (var team in new[] { main, academy })
        {
            if (team == null) continue;
            foreach (var person in team.GetAllMembers())
                if (!ContractEngine.IsOnLoan(person)) Add(person, team.Id);
        }
        return rows.OrderBy(r => r.Name).ToList();

        void Add(DataUser person, string teamId, bool listed = false, bool lent = false)
        {
            var reserve = academy?.Id == teamId;
            if ((_listTeam == 3) != (person.TryCast<DataStaff>() != null) || _listTeam == 1 && reserve || _listTeam == 2 && !reserve) return;
            if (!seen.Add(person.Id)) return;
            DateTime? end = person.Contract is { IsContract: true } contract && contract.EndDate.Year > 1 ? LoanWatch.DateOf(contract.EndDate) : null;
            if (!listed && !lent && (end == null || end < today || end.Value.Year != today.Year)) return;
            rows.Add(new(person, reserve, end, listed, lent));
        }
    }

    private void DrawList(FilledPart part, Transform box, NativeText count)
    {
        var book = Book();
        var rows = ListRows(book.Today);
        var listed = rows.Where(r => r.Listed).OrderByDescending(r => r.Asked).ToList();
        var heading = listed.Count == 0 ? T("Nobody is on your list")
            : _listTeam == 3 ? T(listed.Count, "1 staff member on your list", $"{listed.Count} staff members on your list")
            : T(listed.Count, "1 player on your list", $"{listed.Count} players on your list");
        var interest = listed.Count(r => r.Asked != null);
        var note = interest == 0 ? "" : T(interest, "Clubs have asked about 1 of them.", $"Clubs have asked about {interest} of them.");
        OneLine(box, heading, 28f, White, 0f, 47f, Side, 40f, bold: true, least: Least);
        var summary = OneLine(box, note, 16f, SquadFacts.Light, 0f, 88f, Side, 28f, least: Least);

        Views(box);
        TeamChoice(box);

        var pending = new Queue<TransferDeal>();
        var visible = new Queue<(TransferDeal Row, NativeText Label)>();
        var columns = Columns();
        if (columns.Contains(Column.Market) || columns.Contains(Column.Value))
            foreach (var row in rows.Where(r => r.Player != null && !book.Values.ContainsKey(r.Person.Id))) pending.Enqueue(row);

        var search = _search;
        var changed = false;
        var pastChanged = false;
        var priceCount = DataOffers.Pricelist.Count;
        var checkAt = 0f;
        NativePart? contents = null, banner = null, panel = null;
        TransferDeal? lead = null;
        List<TransferDeal>? past = null;
        var ratings = book.SinceMove;
        Show();
        TrainingPage.Title(box, T("What past deals became"), Side, 365f, Room);
        var loading = OneLine(box, T("Reading transfers..."), 16f, Grey, Side, TableTop, Room, 36f);
        part.Work = () =>
        {
            if (Time.unscaledTime >= checkAt)
            {
                checkAt = Time.unscaledTime + 0.4f;
                if (book.Today != Home.Today.Date || priceCount != DataOffers.Pricelist.Count ||
                    lead is { Listed: true } && (!DataOffers.IsInPriceList(lead.Person) || lead.Fee != TransferListMemberRow.GetDisplayPrice(lead.Person)
                        || lead.Loan != DataOffers.IsPricelistLoanListing(lead.Person.Id)))
                {
                    part.Refresh();
                    return false;
                }
            }
            if (search != _search) (search, _picked, changed) = (_search, null, true);
            if (book.FormReady()) changed = true;
            if (past == null && book.ReadOffers())
            {
                rows.RemoveAll(r => !r.Listed && !r.Lent && book.Signed.Contains(r.Person.Id));
                var ends = rows.Where(r => !r.Lent && r.Day >= book.Today && r.Day <= book.Today.AddYears(1) && !book.Signed.Contains(r.Person.Id)).MinBy(r => r.Day);
                if (ends?.Day is { } day) summary.Text = T($"{note} {ends.Name}'s contract ends on {day:d MMMM yyyy}.").Trim();
                changed = true;
                MoneyFacts(box, new TransferFacts(book.Promised));
                var paid = book.Paid.OrderByDescending(r => r.Day).ToList();
                past = paid.Where(r => !r.Selling).Take(6).Concat(paid.Where(r => r.Selling).Take(3)).ToList();
                foreach (var row in past.Where(r => r.Player != null && !book.Values.ContainsKey(r.Person.Id))) pending.Enqueue(row);
                pastChanged = true;
                loading.Remove();
            }
            if (pending.Count > 0)
            {
                for (var i = 0; i < 3 && pending.TryDequeue(out var row); i++) book.Value(row);
                if (pending.Count == 0) changed = pastChanged = true;
            }
            if (past != null && ratings.Count < past.Count && !Statistics.IsReading)
            {
                var row = past[ratings.Count];
                var stats = Statistics.EventsOf(row.Person.Id, new(row.Day!.Value, book.Today))
                    .Aggregate(default(PlayerStats), (sum, e) => sum + e.Line.Stats);
                if (!Statistics.IsReading)
                {
                    ratings[row] = stats.Maps > 0 ? SquadFacts.Form(stats, SquadFigure.Rating, false) : new("-", Grey, null);
                    if (ratings.Count == past.Count) pastChanged = true;
                }
            }
            if (changed) Show();
            if (pastChanged && past != null)
            {
                pastChanged = false;
                panel?.Remove();
                panel = Fill(box, Color.clear, Side, TableTop, Room, High - TableTop);
                PastDeals(panel.Rect, past, ratings, pending.Count == 0, () => pastChanged = true);
            }
            return true;
        };

        void Show()
        {
            changed = false;
            contents?.Remove();
            banner?.Remove();
            contents = Fill(box, Color.clear, 0f, 365f, SquadTable.Wide, High - 365f);
            var words = search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var matches = rows.Where(r => (past != null || r.Listed || r.Lent) && (words.Length == 0 || Matches(r, words))).ToList();
            count.Text = $"{matches.Count:N0} / {rows.Count:N0}";
            lead = matches.FirstOrDefault(r => r.Id == _picked) ?? listed.FirstOrDefault(matches.Contains) ?? matches.MinBy(r => r.Day);
            if (past != null || _picked == null && lead?.Listed == true) _picked = lead?.Id;
            if (lead != null)
            {
                banner = ListBanner(box, lead, book);
                Actions(contents.Rect, lead, listing: true);
            }
            var groups = new List<(string Name, List<TransferDeal> Rows)>
            {
                (T("On the list"), matches.Where(r => r.Listed).ToList()),
                (T("Contracts that end this year"), matches.Where(r => !r.Listed && !r.Lent).ToList()),
                (T("Out on loan"), matches.Where(r => r.Lent).ToList()),
            };
            visible.Clear();
            DrawTable(contents.Rect, groups, book.Values, visible, pending.Count == 0, row =>
            {
                (_picked, changed) = (row.Id, true);
            }, () => changed = true, past == null ? T("Reading transfers...") : words.Length == 0 ? T("Nobody is on your list") : T("No results"));
        }
    }

    private static string Price(TransferDeal row) => row.Listed && row.Loan ? T("Loan") : row.Amount;

    private static bool Matches(TransferDeal row, string[] words)
    {
        var text = $"{row.Name} {row.Person.Country} {row.Role} {Age(row)} {WageText(row)} {Wage(row)} {Price(row)} {row.Fee} {row.Date}";
        return words.All(word => text.Contains(word, StringComparison.CurrentCultureIgnoreCase));
    }

    private NativePart ListBanner(Transform box, TransferDeal row, WorldBook book)
    {
        var banner = BannerFace(box, row);
        var into = banner.Rect;
        var name = row.Player is { } player ? SquadCards.FullName(player) : row.Name;
        var value = book.Value(row);
        const float x = 603f, room = 399f;
        var caption = row.Listed && !row.Loan ? T($"Your price for {name}") : name;
        OneLine(into, caption, 18f, White, x, 19f, room, 40f, least: Least).Clickable(row.Profile);
        OneLine(into, row.Listed ? Price(row) : row.Date, 40f, White, x, 57f, room, 60f, bold: true, least: 22f);
        var detail = !row.Listed ? row.Lent ? T("Back from loan") : T("Contract ends")
            : Comparable(row) && value is > 0 ? AgainstValue(row, value.Value)
            : row.Loan ? T("Up for loan") : T("On the list");
        OneLine(into, detail, 16f, SquadFacts.Light, x, 121f, room, 32f, least: Least);
        var y = 20f;
        if (row.Listed)
        {
            var since = row.ListedOn is { } date ? T($"{date:d MMM yyyy}, {Days((book.Today - date).Days)}") : "-";
            Fact(T("On the list since"), since);
            Fact(T("A club last asked"), row.Asked is { } asked ? T($"{asked:d MMM yyyy}") : T("Nobody yet"));
        }
        else if (row.Lent && row.From != null) Fact(T("Club"), row.From.Name);
        if (row.Player != null) Fact(T("Rating, last 3 months"), book.Figure(row, Column.Rating).Text);
        Fact(row.Lent ? T("Loan ends") : T("Contract until"), row.Day is { } end ? T($"{end:MMM yyyy}") : "-");
        Fact(T("Wage a month"), WageText(row));
        return banner;

        void Fact(string label, string text)
        {
            Pair(into, 1026f, y, Wide - 1050f, label, text);
            y += 35f;
        }
    }

    private bool ListCell(Transform into, TransferDeal row, Column column, TableTitle title, float high)
    {
        var book = _book!;
        var ink = White;
        string text;
        switch (column)
        {
            case Column.Price:
                text = Price(row);
                break;
            case Column.Market:
                text = MarketText(book, row);
                break;
            case Column.Listed:
                text = row.ListedOn is { } date ? T($"{date:d MMM yy}") : "-";
                break;
            case Column.Asked:
                text = row.Lent && row.Until is { } back ? T($"Back {back:d MMM}") : !row.Listed ? "-"
                    : row.Asked is { } asked ? T($"{asked:d MMM yy}") : T("Nobody yet");
                if (row.Listed && row.Asked == null) ink = Grey;
                break;
            default: return false;
        }
        var label = OneLine(into, text, 15f, ink, title.X, 0f, title.Width, high,
            title.IsRight ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft, least: Least);
        if (column == Column.Asked && row.Listed && row.Asked == null)
            label.Tooltip(T("No club has asked yet. You can change the price or remove the listing."));
        if (column == Column.Price && row.Listed && row.Loan) label.Tooltip(row.Amount);
        return true;
    }

    private static string MarketText(WorldBook book, TransferDeal row) => row.Player == null ? "-"
        : !book.Values.TryGetValue(row.Person.Id, out var value) ? "..." : value is { } amount ? Money(amount) : "?";

    private void PastDeals(Transform into, List<TransferDeal> past, Dictionary<TransferDeal, SquadValue> ratings, bool ready, Action changed)
    {
        var book = _book!;
        var titles = new[]
        {
            Heading(Column.Player, T("Player"), 94f, 137f), Heading(Column.Fee, T("Fee"), 241f, 105f),
            Heading(Column.Market, T("Value now"), 356f, 113f), Heading(Column.Rating, T("Rating since"), 479f, Room - 491f),
        };
        var y = 0f;
        if (past.Count == 0)
        {
            OneLine(into, T("No deals with a fee yet"), 16f, Grey, 12f, y, Room - 24f, 36f);
            y += 40f;
        }
        else
        {
            Group(T("Bought"), false);
            Group(T("Sold"), true);
        }
        OneLine(into, T("All past deals"), 16f, White, 12f, y, Room - 24f, 40f, bold: true).Clickable(() =>
        {
            (_finished, _squad) = (true, 0);
            Switch(0);
        });

        TableTitle Heading(Column column, string title, float x, float width)
        {
            var down = _pastOrder?.By == column ? _pastOrder?.Down : null;
            var waiting = column == Column.Market && !ready || column == Column.Rating && ratings.Count < past.Count;
            return new(title, x, width, column != Column.Player, waiting ? null : () =>
            {
                _pastOrder = (column, down.HasValue ? !down.Value : column != Column.Player);
                changed();
            }, waiting ? null : down);
        }

        void Group(string name, bool sold)
        {
            var rows = past.Where(r => r.Selling == sold);
            if (!rows.Any()) return;
            TableHead.Draw(into, y, Room, name, y == 0f ? titles : Array.Empty<TableTitle>());
            if (y == 0f && !ready) ValueHint(into, titles[2]);
            y += TableHead.High;
            if (_pastOrder is { } order && (order.By != Column.Market || ready) && (order.By != Column.Rating || ratings.Count == past.Count))
                rows = Ordered(rows, row => order.By switch
                {
                    Column.Player => row.Name, Column.Fee => row.Fee, Column.Market => book.Values.GetValueOrDefault(row.Person.Id),
                    _ => ratings.GetValueOrDefault(row).Order,
                }, order.Down);
            var stripe = 0;
            foreach (var row in rows)
            {
                var line = Fill(into, stripe++ % 2 == 0 ? Even : Odd, 0f, y, Room, 38f);
                line.Clickable(row.Profile);
                var rating = ratings.TryGetValue(row, out var result) ? result : new SquadValue("...", Grey, null);
                OneLine(line.Rect, row.Name, 15f, White, 12f, 0f, 219f, 38f, bold: true, least: Least);
                Cell(1, row.Amount, White);
                Cell(2, MarketText(book, row), White);
                Cell(3, rating.Text, rating.Ink);
                y += 38f;

                void Cell(int i, string text, Color ink) =>
                    OneLine(line.Rect, text, 15f, ink, titles[i].X, 0f, titles[i].Width, 38f, TextAlignmentOptions.MidlineRight, least: Least);
            }
        }
    }
}
