using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;
using static Quality.TrainingPage;

namespace Quality;

/// <summary>The left and the right column of the page for an offer: the player, and what the deal changes. All of it is worked out when the page is drawn.</summary>
internal static class DealSides
{
    internal const float Pad = 18f;
    private const int FormDays = 90;

    // The player

    internal static void DrawPlayer(RectTransform into, Deal deal, float width)
    {
        const float row = 31f;
        var (player, room) = (deal.Player, width - 2f * Pad);
        DrawPhoto(into, player, width / 2f, 296f, 284f, 1f);
        Short(into, player.Nick, 28f, White, Pad, 304f, room, 38f, bold: true);
        Lines(into, About(player), 16f, Ink, Pad, 342f, room, 40f);
        var y = 386f;
        if (deal.Form.Retiring is { Length: > 0 } retiring)
        {
            Lines(into, retiring, 15f, Mid, Pad, y, room, 36f);
            y += 38f;
        }

        var (contract, own) = (player.Contract, deal.IsSelling);
        var ends = contract is { IsContract: true } ? T($"{LoanWatch.DateOf(contract.EndDate):d MMM yyyy}") : "-";
        var months = Math.Max(0, ContractHelper.GetContractMonthsRemaining(player));
        if (!own && deal.Other is { } club) AsLink(Fact(T("Club"), club.Name), () => GamePages.OpenTeam(club));
        if ((own ? Careers.JoinedMine(player) : Careers.JoinDateOf(player)) is { } since) Fact(own && deal.Mine is { } mine ? T($"At {mine.Name} since") : T("There since"), T($"{since:d MMM yyyy}"));
        Fact(T("Contract to"), ends);
        Fact(T("Time left"), T(months, "1 month", $"{months} months"));
        Fact(T("Wage"), own || deal.Value != null ? T($"${player.Salary:N0} a month") : T("not known to you"));
        if (own && player.MentalStatus is { } mood) Fact(T("Morale"), StopSkip.NameOf(mood.CurrentStatus));

        Title(into, T("EMTV rating"), Pad, y += 8f, room);
        y += 40f;
        var recent = Ratings.InLastDays(FormDays);
        Rated(T($"Last {FormDays} days"), recent == null ? null : recent.TryGetValue(player.Id, out var last) ? last : default);
        var seasons = Seasons.Of(player.Id).Where(s => s.All.Maps > 0).Take(2).ToList();
        foreach (var season in seasons) Rated($"{season.Year}", season.All);
        if (seasons.Count == 0) Rated($"{Seasons.ThisYear}", Seasons.IsReading ? null : default(PlayerStats));

        Title(into, T("Career"), Pad, y += 8f, room);
        y += 40f;
        var honours = Honours.Of(player.Id);
        var cupMvps = CupTitles.Of(player.Id).Count(c => c.Mvp);
        int CountOf(HonourKind kind) => honours.Count(h => h.Kind == kind) + (kind == HonourKind.Mvp ? cupMvps : 0);
        foreach (var kind in new[] { HonourKind.Major, HonourKind.Tier1, HonourKind.Tier2, HonourKind.Mvp }.Where(k => CountOf(k) > 0).Take(3))
            Fact(PlayerCareer.NameOf(kind), $"{CountOf(kind)}");
        Fact(T("Career earnings"), PlayerCareer.PrizeTotal(player, Seasons.PrizeMoneyOf(player.Id)));

        NativeText Fact(string label, string value)
        {
            OneLine(into, label, 15f, Muted, Pad, y, room * 0.52f, row, least: Least);
            var text = OneLine(into, value, 16f, White, Pad + room * 0.52f, y, room * 0.48f, row, TextAlignmentOptions.MidlineRight, least: Least);
            Fill(into, Line, Pad, y + row - 1f, room, 1f);
            y += row;
            return text;
        }

        // Null while it is still being read.
        void Rated(string label, PlayerStats? stats)
        {
            if (stats is { Maps: > 0 } played) OneLine(into, T(played.Maps, "1 map", $"{played.Maps} maps"), 15f, Muted, Pad + room * 0.45f, y, room * 0.3f, row, TextAlignmentOptions.MidlineRight, least: Least);
            Fact(label, stats is not { } known ? T("still reading") : known.Maps == 0 ? T("No maps yet") : T($"{known.Rating:0.00}"));
        }
    }

    /// <summary>The full name, age and role.</summary>
    internal static string About(DataPlayer player)
    {
        var (name, role) = (FullName(player), PlayerCareer.RoleOf(player));
        return role == "" ? T($"{name}, {player.Age}") : T($"{name}, {player.Age}, {role}");
    }

    /// <summary>One line that ends in dots if it has to. The full text is then in the tooltip.</summary>
    internal static NativeText Short(Transform into, string text, float size, Color color, float x, float y, float width, float height, bool bold = false, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft)
    {
        var part = OneLine(into, text, size, color, x, y, width, height, align, bold, least: Mathf.Max(Least, size * 0.7f));
        return WidthOf(part) > width ? part.Tooltip(text) : part;
    }

    // What changes

    /// <summary>What the table compares and doesn't change while the player types.</summary>
    /// <param name="Role">The others in the same role, where the player is or would be.</param>
    /// <param name="Budget">The transfer budget once the agreed deals have gone through. The wages count them too.</param>
    internal sealed record Ahead(Deal Deal, List<DataPlayer> Role, long Budget, long Wages, SkipDeals.AgreedDeals Agreed, DataTournament? Next);

    /// <summary>Those in the same role, without the one the offer is about.</summary>
    private static List<DataPlayer> InRole(IEnumerable<DataPlayer> players, Deal deal) => players.Where(p => p.MainRole == deal.Player.MainRole && p.Id != deal.Player.Id).ToList();

    internal static Ahead LookAhead(Deal deal)
    {
        var (starters, bench, academy) = Squad();
        if (deal.Mine is not { } mine) return new(deal, InRole(starters.Concat(bench), deal), 0, 0, new(false, 0, 0, new(), new()), null);
        var today = Home.Today.Date;
        var next = Invitations.Scheduled
            .Where(t => t.State != TournamentState.Finished && LoanWatch.DateOf(t.DateStart) >= today && t.Participants.ContainsKey(mine.Id)).MinBy(t => t.DateStart.Ticks);
        var agreed = SkipDeals.Agreed(mine, deal.Player);
        var staying = (IsAcademy(deal) ? academy : starters.Concat(bench)).Where(p => !agreed.Going.Contains(p.Id));
        // A renewal is an agreed deal too, for someone who is here already.
        var players = staying.Concat(agreed.Coming.Select(u => u.TryCast<DataPlayer>()).Where(p => p != null).Select(p => p!)).DistinctBy(p => p.Id);
        return new(deal, InRole(players, deal), (DataFinances.LedgerOfUserSquad(mine)?.TransferBudget ?? 0) - agreed.Fees, SkipDeals.Wages(mine) + agreed.Wages, agreed, next);
    }

    private static bool IsAcademy(Deal deal) => deal.Mine is { } mine && mine.Id != GlobalValues.TeamId;

    private const float Head = 32f, Row = 46f, First = 178f;

    /// <summary>One future in a row: what it comes to, and soft words below. The letters always have the same size, and what is too long is in the tooltip.</summary>
    private static NativeText DrawFuture(Transform into, string main, string below, float x, float y, float width)
    {
        var first = Line(main, 16f, White, below == "" ? y : y + 4f, below == "" ? Row : 20f, true);
        if (below != "") Line(below, 14f, Muted, y + 23f, 19f, false);
        return first;

        NativeText Line(string text, float size, Color color, float top, float height, bool bold)
        {
            var part = OneLine(into, text, size, color, x, top, width, height, bold: bold, least: size);
            if (WidthOf(part) > width) part.Tooltip(text);
            return part;
        }
    }

    // World ranking before a player goes

    /// <summary>
    /// Whether your core breaks when this player goes, with your points and place before and after. All from the game's own warning, so that the numbers
    /// are the same as there. Reading them changes nothing.
    /// </summary>
    internal static (bool Breaks, CoreBreakWarning.Facts Facts) Ranking(DataPlayer player)
    {
        var club = GlobalValues.DataTeam;
        var breaks = player.TeamId == club.Id && StandingsCore.SingleDealBreaksCore(club, player.Id);
        return (breaks, CoreBreakWarning.Collect(player, club));
    }

    internal static string PlaceText(int place) => place is > 0 and < int.MaxValue ? T($"#{place}") : "-";

    /// <summary>The place after a player has gone, or the points if there is no place to name.</summary>
    internal static string PlaceAfter(CoreBreakWarning.Facts facts) =>
        facts.PlaceAfter is > 0 and < int.MaxValue ? PlaceText(facts.PlaceAfter) : T($"{facts.ErsAfter:N0} points");

    /// <summary>The table with both futures beside each other. The first row of the first future depends on the fee, see <see cref="DrawBudget"/>.</summary>
    /// <returns>How high it is.</returns>
    internal static float DrawChanges(RectTransform into, Ahead now, float width)
    {
        var (deal, nick) = (now.Deal, now.Deal.Player.Nick);
        var half = (width - First - 20f) / 2f;
        var (goes, stays) = deal.IsSelling ? (T($"If {nick} goes"), T($"If {nick} stays")) : (T($"If {nick} comes"), deal.Offer == null ? T("If you don't bid") : T("If you decline"));
        var table = NativeUi.Table(into, width, new Column[] { new("", First), new(goes, half) { FitText = true }, new(stays, half) { FitText = true } }, new TableOptions { TitleHeight = Head, RowHeight = Row });
        var move = deal.MoveDay;
        var sameWages = now.Agreed.Wages == 0 ? T("as today") : "";

        Add(T("Transfer budget"), "", "", Deal.Money(now.Budget), now.Agreed.Fees == 0 ? T("as today") : "");

        // Who pays during a loan isn't known here, so the row is only there for a transfer.
        if (deal.IsLoan)
        {
            var end = deal.LoanEnd is { } last ? T($"until {last:d MMMM yyyy}") : "";
            if (deal.IsSelling) Add(T("Loan"), T("On loan"), end, T("Stays"), T("the contract is the same"));
            else Add(T("Loan"), T("Here on loan"), end, "-", "");
        }
        else if (deal.IsSelling) Add(T("Monthly wages"), Deal.Money(now.Wages - deal.Player.Salary), T($"${deal.Player.Salary:N0} less"), Deal.Money(now.Wages), sameWages);
        else Add(T("Monthly wages"), T($"${now.Wages:N0} + wage"), T("agreed later"), Deal.Money(now.Wages), sameWages);

        var (others, everyone) = (now.Role, now.Role.Prepend(deal.Player).ToList()); // First, so that this name isn't the one cut off.
        var (after, asNow) = deal.IsSelling ? (others, everyone) : (everyone, others);
        Add(SquadTitle(deal.Player, IsAcademy(deal)), $"{after.Count}", Names(after), $"{asNow.Count}", Names(asNow));

        if (now.Next is { } next)
        {
            var start = LoanWatch.DateOf(next.DateStart);
            var isThere = deal.IsSelling ? move > start : move <= start;
            var (yes, no) = (T($"With {nick}"), T($"Without {nick}"));
            Add(next.Name, isThere ? yes : no, deal.IsSelling ? T($"leaves around {move:d MMMM}") : T($"arrives around {move:d MMMM}"), deal.IsSelling ? yes : no, T($"starts on {start:d MMMM}"));
        }

        if (deal.IsSelling) Add(T("What comes next"), T("Contract talks"), T($"from {deal.Date:d MMMM}"), T("Talks stopped"), T("with this club, for a while"));
        else if (deal.Offer == null) Add(T("What comes next"), T("Their answer"), T("by email, in the next days"), T("Nothing changes"), "");
        else Add(T("What comes next"), T("Contract talks"), T("once the club agrees"), T("Talks end"), T("this offer is closed"));
        if (deal.IsSelling && PlusContracts.IsActive) AddRanking();
        return table.Height;

        void AddRanking()
        {
            var (breaks, facts) = Ranking(deal.Player);
            var (place, ers) = (PlaceText(facts.PlaceBefore), facts.ErsBefore);
            var row = table.EmptyRow();
            row.name = "World ranking";
            Lines(row, T("World ranking"), 15f, Ink, 10f, 0f, First - 14f, Row);
            var goes = DrawFuture(row, breaks ? facts.PlaceAfter is > 0 and < int.MaxValue ? T($"{PlaceText(facts.PlaceAfter)}, {facts.ErsAfter:N0} points") : PlaceAfter(facts) : place,
                breaks ? T("your core breaks") : T("no change"), 10f + First, 0f, half - 8f);
            if (breaks) NativeUi.Arrow(row, false, Tone.Bad).Place(10f + First + Mathf.Min(WidthOf(goes), half - 22f) + 4f, 10f);
            DrawFuture(row, T($"{place}, {ers:N0} points"), T("as today"), 10f + First + half, 0f, half - 8f);
        }

        void Add(string label, string first, string below, string second, string below2)
        {
            var row = table.EmptyRow();
            Lines(row, label, 15f, Ink, 10f, 0f, First - 14f, Row);
            if (first != "") DrawFuture(row, first, below, 10f + First, 0f, half - 8f);
            DrawFuture(row, second, below2, 10f + First + half, 0f, half - 8f);
        }
    }

    /// <summary>The transfer budget after the deal, for the fee as it is typed now. It goes over the empty first cell of the table.</summary>
    internal static void DrawBudget(RectTransform into, Ahead now, float width)
    {
        var (deal, fee) = (now.Deal, now.Deal.Fee);
        var first = PaymentPlans.FirstOf(deal); // Null without a payment plan.
        var budget = fee is { } sum ? Deal.Money(now.Budget + (deal.IsSelling ? sum : -(long)(first ?? sum))) : "-";
        var about = first is { } part ? T($"after {Deal.Money(part)} now") : fee is not { } typed ? T("no fee yet") : deal.IsSelling ? T($"${typed:N0} more") : typed == deal.Price ? T($"at the ${typed:N0} they ask") : T($"at the ${typed:N0} you typed");
        DrawFuture(into, budget, about, 10f + First, Head, (width - First - 20f) / 2f - 8f);
    }

    private static string Names(IEnumerable<DataPlayer> players) => string.Join(", ", players.Select(p => p.Nick));

    private static string SquadTitle(DataPlayer player, bool isAcademy) => player.MainRole switch
    {
        PlayerMainRole.AWPer => isAcademy ? T("AWPers in the academy") : T("AWPers in the squad"),
        PlayerMainRole.Rifler => isAcademy ? T("Riflers in the academy") : T("Riflers in the squad"),
        _ => T("Players without a role"),
    };

    // Who else could play

    /// <returns>Where it ends.</returns>
    internal static float DrawOthers(RectTransform into, Deal deal, float y, float width)
    {
        const int most = 4;
        const float title = 34f, row = 42f;
        var (player, isAwper) = (deal.Player, deal.Player.MainRole == PlayerMainRole.AWPer);
        var (starters, bench, academy) = Squad();
        // Whoever has an agreed deal away can't be the replacement.
        var going = new[] { GlobalValues.DataTeam, GlobalValues.DataTeam.GetAcademyTeam() }.Where(t => t != null).SelectMany(t => SkipDeals.Agreed(t, player).Going).ToHashSet();
        foreach (var part in new[] { starters, bench, academy }) part.RemoveAll(p => going.Contains(p.Id));
        var rows = InRole(bench, deal).Select(p => (Player: p, Place: T("Bench"))).Concat(InRole(academy, deal).Select(p => (Player: p, Place: T("Academy")))).ToList();
        if (!deal.IsSelling)
        {
            rows.InsertRange(0, InRole(starters, deal).Select(p => (p, T("Main team"))));
            rows.Insert(0, (player, deal.Other?.Name ?? ""));
        }
        var heading = deal.IsSelling ? isAwper ? T("Your other AWPers outside the main team") : T("Your other riflers outside the main team")
            : isAwper ? T("Next to your AWPers") : T("Next to your riflers");
        Title(into, heading, 0f, y, width, rows.Count > most ? T($"{most} of {rows.Count}") : "");
        y += 40f;
        if (rows.Count == (deal.IsSelling ? 0 : 1))
        {
            Lines(into, deal.IsSelling ? isAwper ? T("You have no other AWPer on the bench or in the academy.") : T("You have no other rifler on the bench or in the academy.")
                : isAwper ? T("You have no AWPer now.") : T("You have no rifler now."), 16f, Ink, 0f, y, width, 40f);
            y += 40f;
            if (deal.IsSelling) return y;
        }

        var seasons = rows.Take(most).ToDictionary(r => r.Player.Id, r => Seasons.Of(r.Player.Id).FirstOrDefault(s => s.All.Maps > 0));
        var year = seasons.Values.Max(s => s?.Year) ?? Seasons.ThisYear;
        var recent = Ratings.InLastDays(FormDays);
        var table = NativeUi.Table(into, width, new Column[]
        {
            new(T("Player")) { FitText = true }, new(T("Age"), 52f, Right: true) { FitText = true }, new(T($"Rating {year}"), 104f, Right: true) { FitText = true }, new(T($"Last {FormDays} days"), 104f, Right: true) { FitText = true },
            new(T("Value"), 92f, Right: true) { FitText = true }, new(T("Contract to"), 104f, Right: true) { FitText = true },
        }, new TableOptions { TitleHeight = title, RowHeight = row }).Place(0f, y);
        foreach (var (one, place) in rows.Take(most))
        {
            table.Row(new Cell[]
            {
                new Cell(one.Nick) { Below = place }, $"{one.Age}", Rated(Seasons.Of(one.Id, year)?.All ?? default),
                recent == null ? new("-", Tone.Soft) : Rated(recent.TryGetValue(one.Id, out var last) ? last : default), MarketValue.TextOf(one),
                one.Contract is { IsContract: true } contract ? T($"{LoanWatch.DateOf(contract.EndDate):d MMM yyyy}") : "-",
            }, marked: !deal.IsSelling && one.Id == player.Id, onClick: () => GamePages.OpenPlayer(one));
        }
        return y + table.Height;

        static Cell Rated(PlayerStats stats) => stats.Maps == 0 ? new(T("No maps yet"), Tone.Soft) : new Cell(T($"{stats.Rating:0.00}")) { Below = T(stats.Maps, "1 map", $"{stats.Maps} maps") };
    }

    // The other club

    internal static void DrawClub(RectTransform into, Deal deal, float y, float width)
    {
        const float row = 31f, label = 210f;
        if (deal.Other is not { } club) return;
        Title(into, club.Name, 0f, y, width);
        y += 40f;
        var (place, before, mine) = (TeamPage.PlaceOf(club), club.PrevRank, GlobalValues.DataTeam);
        Fact(T("World ranking"), place == 0 ? "-" : before > 0 && before != place ? T($"#{place}, was #{before}") : $"#{place}");
        Fact(T("Ranking points"), T($"{club.ERS:N0}, {mine.Name} {mine.ERS:N0}"));
        if (!deal.IsSelling)
            foreach (var line in PersonCharacter.DuoBid(deal.Player, deal.IsLoan))
            {
                OneLine(into, line, 15f, White, 0f, y, width, row, least: Least);
                Fill(into, Line, 0f, y + row - 1f, width, 1f);
                y += row;
            }
        if (!deal.IsSelling && !deal.IsLoan && PersonJoin.Draw(into, deal.Player, y, width, deal.Mine?.IsAcademy == true)) return;
        var players = club.GetMainSquadPlayers().Snapshot().Where(p => p != null && p.MainRole == deal.Player.MainRole).ToList();
        Fact(deal.Player.MainRole == PlayerMainRole.AWPer ? T("AWPers in their main team") : T("Riflers in their main team"), players.Count == 0 ? "-" : Names(players));
        var moves = Deal.LastMoves(club, sold: !deal.IsSelling);
        for (var i = 0; i < moves.Count; i++)
        {
            var (who, fee) = (moves[i].Player, moves[i].Fee);
            var role = PlayerCareer.RoleOf(who);
            var about = role == "" ? T($"{who.Nick}, {who.Age}") : T($"{who.Nick}, {role}, {who.Age}");
            Fact(i > 0 ? T("Before that") : deal.IsSelling ? T("Latest signing") : T("Latest sale"), fee > 0 ? $"{about}, {Deal.Money(fee)}" : T($"{about}, no fee"));
        }

        void Fact(string name, string value)
        {
            OneLine(into, name, 15f, Muted, 0f, y, label, row, least: Least);
            Short(into, value, 16f, White, label, y, width - label, row);
            Fill(into, Line, 0f, y + row - 1f, width, 1f);
            y += row;
        }
    }
}
