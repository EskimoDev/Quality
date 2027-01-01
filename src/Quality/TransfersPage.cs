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

/// <summary>The game's Transfers window stays open underneath, as on Squad.</summary>
internal sealed partial class TransfersPage
{
    private const float Wide = 1617f, Side = 1001f, Room = Wide - Side, TableTop = 416f, High = 980f;
    private const int PerPage = 20;
    private enum Column { Player, Move, Club, State, Date, Amount, Value, Role, Age, Wage, Until, From, To, Kind, Fee, Rating, Maps, Kills, Ends, Skill, Price, Market, Asked, Listed }
    private static readonly Color Even = Hex(0x1b1e29), Odd = Hex(0x212532);
    private readonly ConfigEntry<bool> _on;
    private readonly ConfigEntry<string> _columns;
    private FilledPart? _part;
    private bool _finished;
    private DataEmail? _watch;
    private int _squad, _page = 1;
    private string _search = "";
    private (Column By, bool Down)? _order;
    private string? _picked;

    internal TransfersPage(ConfigFile file)
    {
        _on = file.Bind("Transfers", "TransfersPage", true, "Replaces the game's Transfers page with offers, deals and budgets together.");
        _columns = file.Bind("Transfers", "TransfersColumns", "Move, Club, State, Amount, Value",
            "Up to five columns beside the player on My transfers: Move, Club, State, Date, Amount, Value, Role, Age, Wage, Until.");
        foreach (var tab in Enum.GetValues<SquadTab>())
        {
            var setting = file.Bind("Transfers", $"World{tab}Columns", UsualWorldColumns(tab), "Columns on World transfers.");
            setting.SettingChanged += (_, _) => { _order = null; _part?.Refresh(); };
            _worldColumns.Add(tab, setting);
            var list = file.Bind("Transfers", $"List{tab}Columns", UsualListColumns(tab), "Columns on Transfer list.");
            list.SettingChanged += (_, _) => { _order = null; _part?.Refresh(); };
            _listColumns.Add(tab, list);
        }
        GameParts.Fill(Plugin.Id, GamePart.Transfers, Wanted, Draw);
        _on.SettingChanged += (_, _) => GameParts.Refresh();
        _columns.SettingChanged += (_, _) => { _order = null; _part?.Refresh(); };
        GameEvents.CareerOpened += () =>
        {
            (_tab, _book, _first, _second, _view, _period, _clubs, _kind) = (0, null, null, null, SquadTab.Overview, 0, 0, 0);
            (_part, _finished, _squad, _page, _search, _order, _picked, _watch) = (null, false, 0, 1, "", null, null, null);
            (_listTeam, _pastOrder) = (0, null);
        };
    }

    internal void AddRow() => ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Squad"))
        .Toggle(T("New Transfers page"), _on, T("See open offers, finished deals and what you can spend together. Turn it off to get the game's own page back."))
        .Resets(_columns, _worldColumns[SquadTab.Overview], _worldColumns[SquadTab.Form], _worldColumns[SquadTab.Contracts],
            _listColumns[SquadTab.Overview], _listColumns[SquadTab.Form], _listColumns[SquadTab.Contracts]);

    private bool Wanted() => _on.Value && !GlobalValues.IsTutorial;

    private void Switch(int tab)
    {
        (_tab, _page, _order, _search, _picked, _first, _second) = (tab, 1, null, "", null, null, null);
        _part?.Refresh();
    }

    private void Draw(FilledPart part, Panel panel) => panel.Box(part.Height, box =>
    {
        _part = part;
        NativeUi.Tabs(box, new[] { T("My transfers"), T("World transfers"), T("Transfer list") }, _tab, tab =>
        {
            if (tab != _tab) Switch(tab);
        }).Place(0f, 0f);
        var count = OneLine(box, "", 15f, Grey, 600f, 0f, 141f, 35f, TextAlignmentOptions.MidlineRight, least: Least);
        var changed = false;
        NativeUi.SearchBox(box, typed =>
        {
            if (_search == typed) return;
            (_search, _page, changed) = (typed, 1, true);
        }, T("Search")).Place(754f, 0f, 197f, 35f).Value = _search;

        if (Listing)
        {
            DrawList(part, box, count);
            return;
        }
        if (World)
        {
            DrawWorld(part, box, count);
            return;
        }
        var facts = new TransferFacts();
        MoneyFacts(box, facts);
        var offers = facts.Open.Where(InSquad).OrderByDescending(r => r.Reply != null).ThenBy(r => r.Day ?? DateTime.MaxValue).ToList();
        var history = facts.History.Where(InSquad).OrderByDescending(r => r.Day).ToList();
        var next = facts.Next.Where(InSquad).OrderBy(r => r.Day ?? DateTime.MaxValue).ToList();
        var lead = offers.FirstOrDefault() ?? next.FirstOrDefault(r => r.Agreed) ?? next.FirstOrDefault();
        var values = new Dictionary<string, int?>();
        var pending = new Queue<TransferDeal>();
        if (Columns().Contains(Column.Value))
            foreach (var row in offers.Concat(history).Where(Comparable).DistinctBy(r => r.Person.Id)) pending.Enqueue(row);
        var visible = new Queue<(TransferDeal Row, NativeText Label)>();
        int? Value(TransferDeal row)
        {
            if (row.Player is not { } player) return null;
            if (!values.TryGetValue(player.Id, out var value)) values[player.Id] = value = Visible(row) ? MarketValue.Of(player) : null;
            return value;
        }
        var waiting = offers.Count(r => r.Reply != null);
        var title = waiting > 0 ? T(waiting, "1 offer needs your answer", $"{waiting} offers need your answer")
            : offers.Count == 0 ? T("No open offers") : T("Waiting for an answer");
        OneLine(box, title, 28f, White, 0f, 47f, Side, 40f, bold: true, least: Least);
        var line = waiting > 0 ? T("Answer the mail before the next day.") : lead?.State ?? "";
        if (lead?.Reply != null && lead.Day != null) line = T($"{line} {lead.State}");
        OneLine(box, line, 16f, SquadFacts.Light, 0f, 88f, Side, 28f, least: Least);
        if (lead != null) Banner(box, lead, Value(lead), Pick);

        NativeUi.Tabs(box, new[] { T("Open offers"), T("Finished deals") }, _finished ? 1 : 0, tab =>
        {
            (_finished, _page, _order, _picked, changed) = (tab == 1, 1, null, null, true);
        }).Place(0f, 368f);
        TeamChoice(box);

        NativePart? contents = null;
        Show();
        part.Work = () =>
        {
            if (_watch?.IsActive == false)
            {
                _watch = null; // Only now, as the page can be drawn again before the answer.
                part.Refresh();
                return false;
            }
            if (pending.Count > 0 || visible.Count > 0)
            {
                // Read the visible amounts first. The other pages can wait until the next frames.
                for (var i = 0; i < 3; i++)
                {
                    if (visible.TryDequeue(out var cell)) cell.Label.Text = Difference(cell.Row, Value(cell.Row));
                    else if (pending.TryDequeue(out var row)) Value(row);
                    else break;
                }
                if (pending.Count == 0 && visible.Count == 0) changed = true;
            }
            if (changed) Show();
            return true;
        };

        void Pick(TransferDeal row)
        {
            if (row.Reply != null)
            {
                _watch = row.Reply.Email;
                row.Open();
            }
            else (_picked, changed) = (_picked == row.Id ? null : row.Id, true);
        }

        void Show()
        {
            changed = false;
            contents?.Remove();
            contents = Fill(box, Color.clear, 0f, 365f, Wide, High - 365f);
            var into = contents.Rect;
            var picked = offers.Concat(history).Concat(next).FirstOrDefault(r => r.Id == _picked);
            if (picked != null) Details(into, picked, Value(picked), () => Pick(picked));
            else Upcoming(into, next, facts, Pick);
            visible.Clear();
            Table(into, count, offers, history, values, visible, pending.Count == 0, Pick, () => changed = true);
        }
    });

    private bool InSquad(TransferDeal row) => _squad == 0 || row.Academy == (_squad == 2);

    private void TeamChoice(Transform box)
    {
        var teams = new List<string> { T("Main team and academy"), T("Main team"), T("Academy") };
        if (Listing) teams.Add(T("Staff"));
        TrainingPage.SmallList(box, teams.ToArray(), Listing ? _listTeam : _squad, to =>
        {
            if (Listing) _listTeam = to;
            else _squad = to;
            (_page, _picked) = (1, null);
            _part?.Refresh();
        }, 554f, 373f, 226f, 30f);
        OneLine(box, T("Choose columns"), 15f, SquadFacts.Light, 790f, 373f, 161f, 30f, TextAlignmentOptions.MidlineRight, least: Least).Clickable(ChooseColumns);
    }

    private static void MoneyFacts(Transform into, TransferFacts facts)
    {
        Pair(into, Side + 20f, 0f, 295f, T("Transfer budget"), Money(facts.Budget));
        Pair(into, Side + 20f, 36f, 295f, T("Already promised"), Money(facts.Promised));
        Pair(into, Side + 20f, 72f, 295f, T("Wage budget"), Money(facts.WageBudget));
        Pair(into, Side + 336f, 0f, 280f, T("Spent in 12 months"), Money(facts.Spent));
        Pair(into, Side + 336f, 36f, 280f, T("Earned in 12 months"), Money(facts.Earned));
        Pair(into, Side + 336f, 72f, 280f, T("Wages a month"), Money(facts.Wages));
    }

    internal static void Pair(Transform into, float x, float y, float width, string label, string value, Color? ink = null)
    {
        var split = width * 0.6f;
        // Not Midline, as that moves a text up if it has letters with a tail.
        OneLine(into, label, 15f, SquadFacts.Light, x, y, split, 34f, TextAlignmentOptions.Left, least: Least);
        OneLine(into, value, 15f, ink ?? White, x + split + 4f, y, width - split - 4f, 34f, TextAlignmentOptions.Right, bold: true, least: Least);
    }

    private NativePart BannerFace(Transform box, TransferDeal row)
    {
        var band = Fill(box, Even, 0f, 135f, Wide, 219f);
        band.Rect.name = "Transfer banner";
        var into = band.Rect;
        if (row.Player is { } player)
            SquadCards.DrawBust(into, player, 0f, 0f, Wide, 219f, 274f, 480f, 14f, isBanner: true, flagWide: 650f,
                club: row.From ?? row.To, isShown: () => _part?.IsOpen == true);
        else NativeUi.Face(into, row.Person, 219f).Place(160f, 0f);
        return band;
    }

    private void Banner(Transform box, TransferDeal row, int? value, Action<TransferDeal> pick)
    {
        var into = BannerFace(box, row).Rect;
        const float x = 603f, room = 399f;
        if (row.Other is { } club) NativeUi.Logo(into, club, true).PlaceInMiddle(x, 21f, 31f, 31f);
        var name = row.Player is { } p ? SquadCards.FullName(p) : row.Name;
        OneLine(into, name, 18f, White, x + 40f, 14f, room - 40f, 40f, least: Least).Clickable(row.Profile);
        var main = row.Fee is > 0 ? row.Amount : row.Day != null ? row.Date : row.State;
        OneLine(into, main, 40f, White, x, 57f, room, 60f, bold: true, least: 22f);
        var detail = Comparable(row) && value is > 0 ? AgainstValue(row, value.Value) : row.State;
        if (row.Hold() is { Length: > 0 } hold) detail = hold;
        OneLine(into, detail, 16f, SquadFacts.Light, x, 121f, room, 32f, least: Least);
        OneLine(into, row.Reply != null ? T("Open the offer") : T("Details"), 17f, White, x, 164f, room, 34f, bold: true).Clickable(() => pick(row));
        var y = 17f;
        Fact(row.Reply != null ? T("Your turn") : row.Agreed ? row.Move : row.Offer == null ? row.State : T("Their turn"),
            row.Reply != null ? T("Before the next day") : row.Hold() != "" ? T("Locked") : row.Date, Orange);
        Fact(row.Renewal ? T("Club") : row.Selling ? T("To") : T("From"), row.ClubName);
        if (row.Player is { } who)
        {
            var today = Home.Today.Date;
            var stats = Statistics.In(new(today.AddMonths(-3), today)).Players.GetValueOrDefault(who.Id).Stats;
            Fact(T("Rating, last 3 months"), Statistics.IsReading ? "..." : stats.Maps > 0 ? Averages.Two(stats.Rating) : "-");
            if (Deal.PaidFor(who) is { } paid) Fact(T($"Bought in {paid.Day:MMM yyyy}"), Money(paid.Fee));
        }
        if (row.Person.Contract is { IsContract: true } contract)
        {
            Fact(T("Contract until"), T($"{LoanWatch.DateOf(contract.EndDate):MMM yyyy}"));
            Fact(T("Wage a month"), WageText(row));
        }

        void Fact(string label, string text, Color? ink = null)
        {
            Pair(into, 1026f, y, Wide - 1050f, label, text, ink);
            y += 31f;
        }
    }

    private static void Upcoming(Transform into, List<TransferDeal> next, TransferFacts facts, Action<TransferDeal> pick)
    {
        TrainingPage.Title(into, T("Who comes and goes"), Side, 0f, Room);
        var y = TableTop - 365f;
        const float high = 42f;
        foreach (var (row, at) in next.Take(8).Select((r, i) => (r, i)))
        {
            var strip = Fill(into, at % 2 == 0 ? Even : Odd, Side, y, Room, high);
            strip.Rect.name = $"Next {row.Person.Id}";
            strip.Clickable(() => pick(row));
            NativeUi.Face(strip.Rect, row.Person, high, 200f).Place(10f, 0f);
            Flag(strip.Rect, row, 62f, 12f);
            OneLine(strip.Rect, row.Name, 15f, White, 104f, 0f, 116f, high, bold: true, least: Least);
            var what = !row.Agreed ? row.State : row.Selling ? T($"{row.Move} to {row.ClubName}") : T($"{row.Move} from {row.ClubName}");
            var hold = row.Hold();
            if (hold != "") strip.Tooltip(hold);
            OneLine(strip.Rect, what, 15f, SquadFacts.Light, 230f, 0f, 258f, high, least: Least);
            OneLine(strip.Rect, hold == "" ? row.Date : T("Locked"), 15f, !row.Agreed && row.Day <= Home.Today.AddDays(90) ? Orange : White, 493f, 0f, 111f, high,
                TextAlignmentOptions.MidlineRight, bold: true, least: Least);
            y += high;
        }
        if (next.Count == 0) OneLine(into, T("No moves due"), 15f, Grey, Side + 12f, y, Room, 36f);
        var arrival = next.FirstOrDefault(r => r.Agreed && !r.Selling && r.Offer?.IsPendingContractNegotiation == false);
        if (arrival?.Offer is not { } offer) return;
        FactRow(into, y + 14f, 0, T($"Transfer budget after {arrival.Name}"), Money(facts.Budget - offer.TransferPrice));
        FactRow(into, y + 14f, 1, T($"Monthly wages with {arrival.Name}"), Money(facts.Wages + offer.Salary));
    }

    private static void FactRow(Transform into, float start, int at, string label, string value)
    {
        var row = Fill(into, at % 2 == 0 ? Even : Odd, Side, start + at * 42f, Room, 42f);
        Pair(row.Rect, 16f, 4f, Room - 32f, label, value);
    }

    private static void Details(Transform into, TransferDeal row, int? value, Action close)
    {
        TrainingPage.Title(into, row.Name, Side, 0f, Room - 130f);
        OneLine(into, T("Back"), 16f, SquadFacts.Light, Wide - 120f, 0f, 108f, 36f, TextAlignmentOptions.MidlineRight).Clickable(close);
        var at = 0;
        void Fact(string label, string text) => FactRow(into, TableTop - 365f, at++, label, text);
        Fact(T("From"), row.From?.Name ?? T("No club"));
        if (row.Offer != null || row.To != null) Fact(T("To"), row.To?.Name ?? T("No club"));
        Fact(row.Move, row.State);
        if (row.Hold() is { Length: > 0 } why) Fact(T("Locked"), why);
        if (row.Fee != null) Fact(T("Amount"), row.Amount);
        Fact(T("Market value today"), value is { } known ? Money(known) : "?");
        Fact(T("Role"), row.Role);
        Fact(T("Age"), Age(row));
        Fact(T("Wage a month"), WageText(row));
        if (row.Person.Contract is { IsContract: true } contract) Fact(T("Contract until"), T($"{LoanWatch.DateOf(contract.EndDate):d MMM yyyy}"));
        if (row.Player is { } player && Visible(row))
            NativeUi.Stars(into, player.Rating / 4f).Place(Side + 260f, 5f, 110f, 25f);
        Actions(into, row);
    }

    private static void Actions(Transform into, TransferDeal row, Action? saved = null, bool listing = false)
    {
        var x = listing ? 0f : Side;
        void Button(string label, Action click)
        {
            NativeUi.Button(into, label, click, ButtonColor.Grey).Place(x, 535f, 192f, 43f);
            x += 205f;
        }
        if (listing && row.Listed)
        {
            if (row.Player?.Retired != true && MarketBook.MayStartListing(row.Person) == MarketVerdict.Allowed)
                Button(T("Change price"), () => PopupCreator.Instance.ShowSellListing(row.Person, null));
            // The game's confirmation and its callback only need the selected user.
            var native = into.gameObject.AddComponent<TransferListMemberRow>();
            native._user = row.Person;
            Button(T("Remove"), native.RemoveUserFromTransferList);
        }
        if (saved == null && !listing) Button(T("Profile"), row.Profile);
        foreach (var item in UserContextMenuBuilder.BuildItems(row.Person))
        {
            if (!item.Enabled || x + 192f > Wide) continue;
            var key = item.Label;
            if (listing && key != "Contract" && (key != "Sell" || row.Listed)) continue;
            if (saved != null && key != "Menu_Transfer") continue;
            var caption = key switch
            {
                "Contract" => T("Contract talks"), "Sell" => T("Transfer list"),
                "Menu_Transfer" when row.Player != null => T("Make an offer"), _ => null,
            };
            if (caption == null) continue;
            Button(caption, () =>
            {
                foreach (var current in UserContextMenuBuilder.BuildItems(row.Person))
                {
                    if (current.Label != key || !current.Enabled) continue;
                    if (key == "Menu_Transfer" && row.Player is { } target) OfferPages.Open(target);
                    else current.OnClick?.Invoke();
                    return;
                }
            });
        }
        if (saved == null) return;
        Button(T("Profile"), row.Profile);
        Button(DataSavedUsers.IsSaved(row.Person) ? T("Unsave") : T("Save"), () =>
        {
            DataSavedUsers.Toggle(row.Person);
            saved();
        });
    }

    /// <summary>Whether the club knows the wage and the skill. Someone lent out belongs to the other club for the game, but is still known here.</summary>
    private static bool Visible(TransferDeal row) => DataTeam.IsOwnedByUser(row.Person.TeamId ?? "") ||
        ContractEngine.IsOnLoan(row.Person) && DataTeam.IsOwnedByUser(LoanEngine.ResolveLoanParentId(row.Person.Contract) ?? "") ||
        !ScoutingVisibility.IsHiddenFromScout(row.Person, GlobalValues.TeamId, ScoutingRow.GetScoutAbilityLevel(), GlobalValues.DataTeam.GetAcademyTeam()?.Id);
    private static int? Wage(TransferDeal row) => row.Person.Contract is { IsContract: true } paid && Visible(row) ? paid.Salary : null;
    private static float? ListSkill(TransferDeal row) => Visible(row) ? row.Person.Rating : null;
    private static string WageText(TransferDeal row) => Wage(row) is { } pay ? Money(pay) : "?";
    private static string Age(TransferDeal row) => row.Person.BirthDate.Year > 1 ? $"{row.Person.Age}" : "-";
    private static bool Comparable(TransferDeal row) => !row.Loan && row.Fee > 0 && row.Player != null;
    private static double? Ratio(TransferDeal row, int? value) => !row.Loan && row.Fee is > 0 && value is > 0 ? (double)row.Fee.Value / value.Value - 1d : null;
    /// <summary>How far the sum is from what the player is worth today.</summary>
    private static string AgainstValue(TransferDeal row, int value) => (int)Math.Round((Ratio(row, value) ?? 0d) * 100d) switch
    {
        < 0 and var below => T($"{-below}% below the market value of {Money(value)}"),
        > 0 and var above => T($"{above}% above the market value of {Money(value)}"),
        _ => T($"The market value of {Money(value)}"),
    };

    private static string Difference(TransferDeal row, int? value) => Ratio(row, value) is { } ratio ? T($"{ratio:+0%;-0%;0%}") : "?";

    private static void Flag(Transform into, TransferDeal row, float x, float y)
    {
        if (!string.IsNullOrEmpty(row.Person.Country)) NativeUi.Flag(into, row.Person.Country).PlaceInMiddle(x, y, 28f, 18f);
    }

    private static string Title(Column column) => column switch
    {
        Column.Player => T("Player"), Column.Move => T("Move"), Column.Club => T("Club"), Column.State => T("What now"),
        Column.Date => T("Date"), Column.Amount => T("Amount"), Column.Value => T("Vs value"), Column.Role => T("Role"),
        Column.Age => T("Age"), Column.Wage => T("Wage a month"), Column.From => T("From"), Column.To => T("To"),
        Column.Kind => T("Kind"), Column.Fee => T("Fee"), Column.Rating => T("Rating"), Column.Maps => T("Maps"),
        Column.Kills => T("K/D"), Column.Ends => T("Contract until"), Column.Skill => T("Skill"), Column.Price => T("Price"),
        Column.Market => T("Value"), Column.Asked => T("Last asked"), Column.Listed => T("On the list since"), _ => T("Loan ends"),
    };

    private ConfigEntry<string> ColumnSetting => Listing ? _listColumns[_view] : World ? _worldColumns[_view] : _columns;
    private int ColumnLimit => _tab == 0 ? 5 : 8;

    private List<Column> Columns()
    {
        var setting = ColumnSetting;
        var choices = Choices();
        var list = setting.Value.Split(',', StringSplitOptions.TrimEntries).Select(s => Enum.TryParse<Column>(s, out var c) ? c : Column.Player)
            .Where(choices.Contains).Distinct().Take(ColumnLimit).ToList();
        return list.Count > 0 ? list : ((string)setting.DefaultValue).Split(", ").Select(s => Enum.Parse<Column>(s)).ToList();
    }

    private Column[] Choices() => Listing
        ? new[] { Column.Role, Column.Age, Column.Skill, Column.Rating, Column.Maps, Column.Kills, Column.Ends, Column.Wage,
            Column.Price, Column.Market, Column.Value, Column.Listed, Column.Asked, Column.Until }
        : World
        ? Enum.GetValues<Column>().TakeWhile(c => c != Column.Price).Except(new[] { Column.Player, Column.Move, Column.Club, Column.State, Column.Amount }).ToArray()
        : Enum.GetValues<Column>().Skip(1).TakeWhile(c => c != Column.From).ToArray();

    private void ChooseColumns()
    {
        var setting = ColumnSetting;
        var window = ModMenu.Window(Plugin.Id, T("Choose columns")).Note(ColumnLimit == 8 ? T("Choose up to eight columns beside the player.") : T("Choose up to five columns beside the player."));
        foreach (var column in Choices())
            window.Toggle(Title(column), () => Columns().Contains(column), on =>
            {
                var list = Columns();
                if (on && list.Count < ColumnLimit) list.Add(column);
                else if (!on && list.Count > 1) list.Remove(column);
                setting.Value = string.Join(", ", list);
            });
        ModMenu.Open(window.WindowAction(T("Usual columns"), () =>
        {
            setting.Value = (string)setting.DefaultValue;
            ModMenu.Refresh();
        }, () => true));
    }

    private void Table(Transform into, NativeText count, List<TransferDeal> offers, List<TransferDeal> history,
        Dictionary<string, int?> values, Queue<(TransferDeal Row, NativeText Label)> visible,
        bool ready, Action<TransferDeal> pick, Action changed)
    {
        var words = _search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool Matches(TransferDeal row)
        {
            if (words.Length == 0) return true;
            var text = $"{row.Name} {row.Person.Country} {row.Role} {Age(row)} {row.From?.Name} {row.To?.Name} {row.Move} {row.State} {row.Date} {row.Amount} {row.Fee}";
            return words.All(w => text.Contains(w, StringComparison.CurrentCultureIgnoreCase));
        }

        var groups = new List<(string Name, List<TransferDeal> Rows)>();
        if (_finished) groups.Add((T("Finished deals"), history.Where(Matches).ToList()));
        else
        {
            var open = offers.Where(Matches).ToList();
            if (open.Any(r => r.Reply != null)) groups.Add((T("Your turn"), open.Where(r => r.Reply != null).ToList()));
            if (open.Any(r => r.Reply == null)) groups.Add((T("Their turn"), open.Where(r => r.Reply == null).ToList()));
            groups.Add((T("Latest finished deals"), history.Where(r => r.Finished && Matches(r)).Take(5).ToList()));
        }
        var total = groups.Sum(g => g.Rows.Count);
        count.Text = T(total, "1 record", $"{total} records");
        DrawTable(into, groups, values, visible, ready, pick, changed, words.Length == 0 ? T("No finished deals") : T("No results"));
    }

    private void DrawTable(Transform into, List<(string Name, List<TransferDeal> Rows)> groups, Dictionary<string, int?> values,
        Queue<(TransferDeal Row, NativeText Label)> visible, bool ready, Action<TransferDeal> pick, Action changed, string empty)
    {
        const float top = TableTop - 365f, width = SquadTable.Wide, rowHigh = 33f;
        var total = groups.Sum(g => g.Rows.Count);
        var pages = Math.Max(1, (total + PerPage - 1) / PerPage);
        _page = Math.Clamp(_page, 1, pages);
        if (pages > 1) NativeUi.PageNumbers(into, pages, _page, to => { _page = to; changed(); }).Place(246f, Listing ? 486f : 549f);
        var skip = (_page - 1) * PerPage;
        var left = PerPage;
        var shown = new List<(string Name, List<TransferDeal> Rows)>();
        foreach (var (name, rows) in groups)
        {
            if (skip >= rows.Count) { skip -= rows.Count; continue; }
            if (left == 0) break;
            var ordered = _order is { } order && (order.By is not (Column.Value or Column.Market) || ready) ? Sort(rows, order)
                : World ? rows.OrderByDescending(r => r.Day).AsEnumerable() : rows;
            var part = ordered.Skip(skip).Take(left).ToList();
            shown.Add((name, part));
            left -= part.Count;
            skip = 0;
        }
        if (shown.Count == 0) shown.Add((groups[0].Name, new()));
        var height = Listing ? pages > 1 ? 430f : 470f : pages > 1 ? 486f : 520f;
        var need = (PerPage - left) * rowHigh + TableHead.High * shown.Count;
        var wide = need > height ? width - 20f : width;
        var columns = Columns();
        if (_tab == 0 && _finished && !columns.Contains(Column.Date))
        {
            var state = columns.IndexOf(Column.State);
            if (state >= 0) columns[state] = Column.Date;
        }
        columns.Insert(0, Column.Player);
        var titles = new List<TableTitle>();
        var x = 156f;
        var scale = (wide - x - 12f) / columns.Sum(Weight);
        foreach (var column in columns)
        {
            var size = Weight(column) * scale;
            var by = _order?.By == column ? _order?.Down : null;
            var waiting = column is Column.Value or Column.Market && !ready;
            var caption = Listing && _listTeam == 3 && column == Column.Player ? T("Staff") : Title(column);
            // The next title can be at the right end of its column, so this one may go a little further than its own.
            titles.Add(new(caption, x, column == Column.Player ? Math.Max(60f, size - 8f) : size - 8f, column is Column.Amount or Column.Value or Column.Wage or Column.Age
                    or Column.Fee or Column.Rating or Column.Maps or Column.Kills or Column.Skill or Column.Price or Column.Market or Column.Asked or Column.Listed,
                waiting ? null : () =>
                {
                    _order = (column, by.HasValue ? !by.Value : column is Column.Date or Column.Amount or Column.Value or Column.Age or Column.Wage or Column.Until
                        or Column.Fee or Column.Rating or Column.Maps or Column.Kills or Column.Skill or Column.Ends
                        or Column.Price or Column.Market or Column.Asked or Column.Listed);
                    _page = 1;
                    changed();
                }, waiting ? null : by) { Name = $"Title {column}" });
            x += size;
        }
        var table = Fill(into, Color.clear, 0f, top, width, height).Rect;
        TableHead.Draw(table, 0f, wide, shown[0].Name, titles);
        if (!ready)
            foreach (var busy in titles.Where(t => t.Name is "Title Value" or "Title Market"))
                ValueHint(table, busy);
        Transform body = table;
        var y = TableHead.High;
        if (need > height)
        {
            body = NativeUi.Scroll(table, width, height - y, need - y).Place(0f, y).Content;
            y = 0f;
        }
        if (total == 0) OneLine(body, empty, 15f, Grey, 12f, y, wide - 24f, rowHigh);
        var stripe = 0;
        foreach (var (name, rows) in shown)
        {
            if (stripe > 0)
            {
                TableHead.Draw(body, y, wide, name, Array.Empty<TableTitle>());
                y += TableHead.High;
            }
            foreach (var row in rows)
            {
                var selected = World ? row == _first || row == _second : row.Id == _picked;
                var line = Fill(body, selected ? Hex(0x6a6021) : stripe % 2 == 0 ? Even : Odd, 0f, y, wide, rowHigh);
                line.Rect.name = $"Deal {row.Id}";
                line.Clickable(() => pick(row));
                NativeUi.Face(line.Rect, row.Person, rowHigh, titles[0].X + titles[0].Width - 10f).Place(10f, 0f).Clickable(row.Profile);
                Flag(line.Rect, row, 54f, 7f);
                var hold = row.Hold();
                if (hold != "") line.Tooltip(hold);
                for (var i = 0; i < titles.Count; i++)
                {
                    var title = titles[i];
                    var column = columns[i];
                    var start = column == Column.Player ? 96f : title.X;
                    var team = column switch { Column.Club => row.Other, Column.From => row.From, Column.To => row.To, _ => null };
                    if (column == Column.To && columns[i - 1] == Column.From)
                    {
                        OneLine(line.Rect, T("→"), 17f, Green, start - 6f, 0f, 21f, rowHigh);
                        start += 16f;
                    }
                    if (team is { } club)
                    {
                        NativeUi.Logo(line.Rect, club, true).PlaceInMiddle(start, 3f, 27f, 27f);
                        start += 33f;
                    }
                    if (_tab != 0 && ExtraCell(line.Rect, row, column, title, start, rowHigh, hold)) continue;
                    if (Listing && ListCell(line.Rect, row, column, title, rowHigh)) continue;
                    var text = column switch
                    {
                        Column.Player => row.Name, Column.Club or Column.From or Column.To => team?.Name ?? T("No club"), Column.Move => row.Move, Column.Role => row.Role,
                        Column.State => hold != "" ? T("Locked") : row.State, Column.Date => hold != "" ? T("Locked") : row.Date,
                        Column.Amount or Column.Fee => row.Amount, Column.Age => Age(row), Column.Wage => WageText(row),
                        Column.Value => !Comparable(row) ? "-" : values.TryGetValue(row.Person.Id, out var known) ? Difference(row, known) : "...",
                        _ => row.Until is { } end ? T($"{end:d MMM yyyy}") : "-",
                    };
                    var ink = column == Column.State && row.Reply != null ? Orange : column == Column.Move ? Grey : White;
                    var label = OneLine(line.Rect, text, 15f, ink, start, 0f, title.X + title.Width - start, rowHigh,
                        title.IsRight ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft, bold: column == Column.Player, least: Least);
                    if (column == Column.Value && text == "...") visible.Enqueue((row, label));
                    if (team != null) label.Clickable(() => GamePages.OpenTeam(team));
                }
                stripe++;
                y += rowHigh;
            }
        }

        float Weight(Column column) => column switch
        {
            Column.Player when _tab != 0 => 48f, Column.From or Column.To => 162f, Column.Kind => 82f,
            Column.Date when World => 85f, Column.Fee => 118f, Column.Rating or Column.Value when _tab != 0 => 86f,
            Column.Role when Listing => 150f, Column.Asked => 125f,
            Column.Club => 185f, Column.State => 210f, Column.Date or Column.Until => 145f, Column.Amount or Column.Wage => 125f,
            Column.Age => 60f, _ => 102f,
        };

        IEnumerable<TransferDeal> Sort(List<TransferDeal> rows, (Column By, bool Down) order)
        {
            IComparable? Key(TransferDeal row) => World ? _book!.Key(row, order.By) : order.By switch
            {
                Column.Player => row.Name, Column.Club => row.Other?.Name, Column.Role => row.Role, Column.Move => row.Move,
                Column.Date => row.Day, Column.Until => row.Until, Column.State => row.State, Column.Amount => row.Fee,
                Column.Age => row.Person.BirthDate.Year > 1 ? row.Person.Age : null, Column.Wage => Wage(row),
                Column.Ends => row.Day, Column.Price => row.Loan ? null : row.Fee, Column.Listed => row.ListedOn,
                Column.Asked => row.Lent ? row.Until : row.Asked, Column.Market => values.GetValueOrDefault(row.Person.Id),
                Column.Skill => ListSkill(row),
                Column.Rating or Column.Maps or Column.Kills => _book!.Figure(row, order.By).Order,
                _ => Ratio(row, values.GetValueOrDefault(row.Person.Id)),
            };
            return Ordered(rows, Key, order.Down);
        }
    }

    private static IEnumerable<TransferDeal> Ordered(IEnumerable<TransferDeal> rows, Func<TransferDeal, IComparable?> key, bool down)
    {
        var known = rows.Select(r => (Row: r, Key: key(r))).OrderBy(item => item.Key == null);
        return (down ? known.ThenByDescending(item => item.Key) : known.ThenBy(item => item.Key)).Select(item => item.Row);
    }

    private static void ValueHint(Transform table, TableTitle title) =>
        Fill(table, Color.clear, title.X, 0f, title.Width, TableHead.High).Tooltip(T("Reading today's market values. You can sort when they are ready."));
}
