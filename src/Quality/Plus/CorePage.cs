using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;
using static Quality.ContractPage;
using static Quality.TrainingPage;

namespace Quality;

/// <summary>
/// The page for a roster buyout while Buying a core is on: who would come, the price, and what it changes for both clubs. The numbers and the
/// refusals are the game's and those of <see cref="CoreBuyouts"/>. It only changes something with Send and Withdraw, and both are the game's own.
/// </summary>
internal static class CorePage
{
    private const float Pad = DealSides.Pad, LeftWide = 806f, Beside = 822f, BesideWide = 795f, Room = LeftWide - 2f * Pad, SideRoom = BesideWide - 2f * Pad;
    private const float Row = 31f, Player = 66f;
    private const int MostSponsors = 6;

    private static ModPage _page = null!;
    private static DataTeam _seller = null!;
    private static string? _for; // Id of the club the choice below is for.
    private static readonly HashSet<string> _chosen = new();
    private static float _multiplier = 1f; // The page starts with the game's own.
    private static readonly List<Redrawn> _byPrice = new();
    private static (string? Offer, bool IsAnswered) _drawn;
    private static readonly Dictionary<string, PlusCharacter.CoreAnswer> _answers = new(); // Asked once for each drawing. Empty for a bid that is the game's alone.
    private static bool _asks; // Whether the players decide too. Not for a bid from before this was on.
    private static bool _askFailed;
    private static int _percent = 50, _months; // The payment plan. 0 months is all at once.
    private static PaymentPlans.Standing? _standing; // Asked once for each drawing. Null while payment plans are off, and then nothing about them is on the page.

    internal static void Attach(ConfigFile file)
    {
        _page = ModPages.Add(Plugin.Id, "core", page => page.Team is { } team ? T($"Offer to buy {team.Name}'s core") : T(CoreBuyouts.Name), Draw);
        (_page.Canvas, _page.Work) = (new Vector2(Beside + BesideWide, 980f), Follow);
        BuyoutPages.Use(_page, () => CoreBuyouts.IsOn);
        // Without the club: a long name wouldn't fit beside the title, which has it already.
        BuyoutPages.AddButton(T("Buy core"));
        file.SettingChanged += (_, changed) => { if (changed.ChangedSetting.Definition.Section == "Quality Plus") _page.Refresh(); };
        GameEvents.CareerOpened += () => _for = null;
    }

    private static (string? Offer, bool IsAnswered) Bid => RosterBuyout.Pending() is { } offer ? (offer.Id, offer.IsAnswered) : default;

    /// <summary>A bid can end or be answered without a new day, for example with the game's Withdraw.</summary>
    private static bool Follow()
    {
        if (Time.frameCount % 10 == 0 && Bid != _drawn) _page.Refresh();
        return true;
    }

    private static void Draw(ModPage page, Panel panel)
    {
        _byPrice.Clear();
        _answers.Clear();
        _drawn = Bid;
        if (!CoreBuyouts.IsOn || page.Team is not { } seller)
        {
            panel.Note(PlusContracts.Status is { Length: > 0 } status ? status : T("Buying a core is off. The button on the club's page opens the game's own window."));
            return;
        }
        _seller = seller;
        _standing = PaymentPlans.Stand();
        var offer = RosterBuyout.Pending() is { } open && open.SellerTeamId == seller.Id ? open : null;
        var five = RosterBuyout.GetStarters(seller).Snapshot();
        // Someone in the bid can have lost their place since then.
        var bid = offer?.PlayerIds.Snapshot().Select(id => DataPlayers.Get(id)).Where(p => p != null).ToList();
        if (bid != null) five.AddRange(bid.Where(p => five.All(other => other.Id != p.Id)).ToList());
        var record = offer == null ? null : CoreBuyouts.RecordOf(offer);
        _asks = offer == null || record != null;
        _askFailed = false;
        try
        {
            if (_asks) foreach (var player in five)
            {
                // More than three make no difference to anyone. The lengths are settled with the bid.
                var answer = CoreBuyouts.AnswerOf(seller, player, CoreNumbers.Together);
                _answers[player.Id] = record != null && record.Players.TryGetValue(player.Id, out var agreed) ? answer with { Months = agreed } : answer;
            }
        }
        catch (Exception e)
        {
            // Only a preview. Keep the ticks usable and ask everyone again on the next drawing.
            Plugin.Logger.LogError($"Could not ask the players on the buyout page: {e}");
            _answers.Clear();
            _askFailed = true;
        }
        if (offer != null)
        {
            _for = null; // Its players and price are fixed. Afterwards the choice starts anew.
            _chosen.Clear();
            _chosen.UnionWith(offer.PlayerIds.Snapshot());
        }
        else if (_for != seller.Id)
        {
            (_for, _multiplier, _percent, _months) = (seller.Id, RosterBuyout.PriceMultiplier, 50, 0);
            _chosen.Clear();
            _chosen.UnionWith(five.OrderBy(p => RefusalOf(p) != null).Take(RosterBuyout.MinPlayers).Select(p => p.Id));
        }
        var players = bid ?? five.Where(p => _chosen.Contains(p.Id)).ToList();
        panel.Box(980f, box =>
        {
            var left = ContractPage.Column(box, 0f, LeftWide);
            DrawFive(left, five, players.Count, offer == null);
            if (offer != null) DrawBid(left, offer, players);
            else DrawOffer(left, players);
            DrawSide(ContractPage.Column(box, Beside, BesideWide), players, offer);
        });
    }

    // Their five

    private static void DrawFive(RectTransform into, List<DataPlayer> five, int count, bool canChoose)
    {
        const float side = 24f;
        // With someone who lost their place there are more than five, in the same room.
        var tall = Mathf.Min(Player, 5f * Player / Mathf.Max(1, five.Count));
        var (face, top) = (Mathf.Min(52f, tall - 6f), (tall - 46f) / 2f);
        Title(into, T("Their five"), Pad, 8f, Room, T($"{count} of {five.Count} chosen, at least {RosterBuyout.MinPlayers}"));
        var grid = new RowTable(into, Pad, 48f, Room, 34f, tall, five.Count, ("", 38f, true), ("", 62f, false), (T("Player"), 0f, false), (T("Rating"), 74f, true), (T("Market value"), 110f, true),
            (T("Contract to"), 110f, true), ("", 14f, false), (T("Their answer"), 206f, false));
        foreach (var player in five)
        {
            var row = grid.Table.EmptyRow(canChoose ? () => Choose(player) : null);
            row.name = $"Core {player.Id}";
            var why = RefusalOf(player);
            if (why != null) row = Fill(row, Color.clear, 0f, 0f, Room, tall).Tooltip(why).Rect;
            var tick = NativeUi.Tick(row, _chosen.Contains(player.Id), _ => Choose(player), side).Place(grid.X(0) + 7f, (tall - side) / 2f);
            if (!canChoose) tick.Enabled = false;
            NativeUi.Face(row, player, face).Place(grid.X(1) + 3f, (tall - face) / 2f);
            DealSides.Short(row, player.Nick, 17f, White, grid.X(2), top, grid.Width(2) - 6f, 24f, bold: true).Clickable(() => GamePages.OpenPlayer(player));
            OneLine(row, T($"{RoleOf(player)}, {player.Age}"), 14f, Muted, grid.X(2), top + 23f, grid.Width(2) - 6f, 22f, least: Least);
            var season = Seasons.Of(player.Id).FirstOrDefault(s => s.All.Maps > 0);
            Middle(3, season == null ? "-" : T($"{season.All.Rating:0.00}"));
            Middle(4, MarketValue.TextOf(player));
            Middle(5, T($"{LoanWatch.DateOf(player.Contract.EndDate):d MMM yyyy}"));

            var (color, words) = AnswerOf(player);
            var answer = Lines(row, words, 14f, color, grid.X(7), 2f, grid.Width(7) - 4f, tall - 4f);
            answer.Rect.name = "Answer";
            if (why != null) (Tmp(answer).textWrappingMode, Tmp(answer).overflowMode) = (TextWrappingModes.NoWrap, TextOverflowModes.Ellipsis);

            void Middle(int column, string text) => OneLine(row, text, 16f, White, grid.X(column), 0f, grid.Width(column), tall, TextAlignmentOptions.Midline, least: Least);
        }
    }

    /// <summary>What a player says, also about someone who isn't chosen yet.</summary>
    private static (Color Color, string Words) AnswerOf(DataPlayer player)
    {
        if (!_answers.TryGetValue(player.Id, out var answer)) return (Muted, T("Not asked"));
        if (answer.No != null) return (Ink, $"<b>{T("No")}</b>\n{answer.Summary}");
        return (Good, answer.Months > 0 ? T($"Yes, with a contract of {answer.Months} months") : T("Yes"));
    }

    private static string? RefusalOf(DataPlayer player) => _answers.TryGetValue(player.Id, out var answer) ? answer.No : null;

    private static string? WhyNot(List<DataPlayer> players) => CoreBuyouts.WhyNot(_seller, players, players.Select(RefusalOf).OfType<string>().ToList());

    private static void Choose(DataPlayer player)
    {
        if (!_chosen.Remove(player.Id)) _chosen.Add(player.Id);
        _page.Refresh();
    }

    // The offer

    private const float Offer = 422f, Buttons = 916f;
    private const int SmallSteps = 20;

    /// <summary>How many times their value a step of the slider is: 0.05 more each up to the game's highest of 2, then 0.25. So half of the slider is for the small ones.</summary>
    private static float TimesAt(int step) => MathF.Round(1f + 0.05f * Math.Min(step, SmallSteps) + 0.25f * Math.Max(0, step - SmallSteps), 2);

    private static void DrawOffer(RectTransform into, List<DataPlayer> players)
    {
        const float names = 190f, slider = 260f, first = Offer + 40f;
        Title(into, T("Your offer"), Pad, Offer, Room);
        OneLine(into, T("Price"), 15f, Muted, Pad, first, names, Row, least: Least);
        var highest = CoreBuyouts.HighestBid(_seller, players);
        var last = 0; // The highest step that isn't above it.
        while (TimesAt(last) < CoreNumbers.HighestBid && TimesAt(last + 1) <= highest) last++;
        _multiplier = Math.Min(_multiplier, TimesAt(last)); // Others can be chosen now.
        var now = 0;
        while (now < last && TimesAt(now + 1) <= _multiplier) now++;
        var bar = NativeUi.Slider(into, now, 0f, last, value =>
        {
            var next = TimesAt(Mathf.RoundToInt(value));
            if (next == _multiplier) return;
            _multiplier = next;
            foreach (var part in _byPrice) part.Draw();
        }, whole: true).Place(Pad + names, first + 5f, slider, 20f);
        bar.Rect.name = "Core price";
        Fill(into, Line, Pad, first + Row - 1f, Room, 1f);
        var y = first + Row;
        var pay = y;
        if (_standing != null)
        {
            DrawPay(into, y);
            y += 2f * Row; // The choice, and what it comes to.
        }
        DrawCosts(into, players, ref y);

        // None of this depends on the price, so it isn't asked again while the slider moves.
        var block = Block(players);
        var together = _standing == null ? 0L : PaymentPlans.ValueOf(players);
        const float button = 260f;
        var send = SmallButton(into, T("Send"), Send, ButtonColor.Green, Pad + Room - button, Buttons, 38f, 17f, button);
        _byPrice.Add(new(into, area =>
        {
            var quote = RosterBuyouts.Quote(players, _multiplier);
            OneLine(area, T($"{Deal.Money(quote.Price)}, {_multiplier:0.00} times their value"), 16f, White, Pad + names + slider + 16f, first, Room - names - slider - 16f, Row, TextAlignmentOptions.MidlineRight, least: Least).Rect.name = "Price";
            var sums = PlanFor(quote.Price, together);
            if (_standing != null) DrawSums(area, sums, pay);
            if (players.Count >= RosterBuyout.MinPlayers) DrawChance(area, players, y + (_standing == null ? 6f : 2f), sums);
            var why = block ?? Against(quote, sums, players);
            send.Enabled = why == null;
            if (why != null) DrawNotice(area, why, true);
            else if (Warnings(quote, false) is { Length: > 0 } warnings) DrawNotice(area, warnings, false);
        }));
    }

    // How to pay

    private const float PayNames = 190f, LengthWide = 170f, PartWide = 120f;

    /// <summary>The two lists. What follows from them is drawn again with the price.</summary>
    private static void DrawPay(RectTransform into, float y)
    {
        var lengths = PlanRules.Lengths.Prepend(0).ToArray();
        var parts = Enumerable.Range(0, (PlanRules.MostPercent - PlanRules.LeastPercent) / PlanRules.PercentStep + 1).Select(i => PlanRules.LeastPercent + i * PlanRules.PercentStep).ToArray();
        OneLine(into, T("Pay"), 15f, Muted, Pad, y, PayNames, Row, least: Least);
        NativeControl<int>? part = null;
        SmallList(into, lengths.Select(n => n == 0 ? T("At once") : T($"Over {n} months")).ToArray(), Math.Max(0, Array.IndexOf(lengths, _months)), at =>
        {
            _months = lengths[at];
            if (part != null) part.Enabled = _months > 0;
            Again();
        }, Pad + PayNames, y + 1f, LengthWide, Row - 3f).Rect.name = "Pay over";
        part = SmallList(into, parts.Select(n => T($"{n}% now")).ToArray(), Math.Max(0, Array.IndexOf(parts, _percent)), at =>
        {
            _percent = parts[at];
            Again();
        }, Pad + PayNames + LengthWide + 8f, y + 1f, PartWide, Row - 3f);
        part.Rect.name = "Pay now";
        part.Enabled = _months > 0;
        Fill(into, Line, Pad, y + Row - 1f, Room, 1f);

        static void Again()
        {
            foreach (var drawn in _byPrice) drawn.Draw();
        }
    }

    /// <summary>What the club makes of the plan beside the lists, and the payments below them.</summary>
    private static void DrawSums(RectTransform into, PaymentPlans.Sums? sums, float y)
    {
        const float left = PayNames + LengthWide + PartWide + 8f + 16f;
        if (sums != null)
            OneLine(into, T($"Worth {Deal.Money(sums.Worth)} to them"), 16f, White, Pad + left, y, Room - left, Row, TextAlignmentOptions.MidlineRight, least: Least)
                .Tooltip(T("Money that comes later counts less.")).Rect.name = "Worth";
        y += Row;
        var words = sums != null ? PaymentPlans.Words(sums.First, sums.Months, sums.Monthly) : _months > 0 ? "-" : T("All of it when they come");
        Fact(into, T("Payments"), words, Pad, ref y, Room).Rect.name = "Payments";
    }

    /// <summary>The chosen plan at this price, or null for cash and for a price too small to be split.</summary>
    private static PaymentPlans.Sums? PlanFor(int price, long value) =>
        _months > 0 && _standing is { } standing ? PaymentPlans.Measure(standing, price, value, new(_percent, _months)) : null;

    /// <summary>Why the money for this bid isn't there, or why there can't be this plan.</summary>
    private static string? Against(RosterBuyoutQuote.Estimate quote, PaymentPlans.Sums? sums, List<DataPlayer> players) =>
        _months == 0 || _standing is not { } standing ? OverBudget(quote) : sums == null ? PaymentPlans.TooSmall : PaymentPlans.WhyNot(standing, sums, players, quote);

    /// <summary>What comes on top of the price.</summary>
    private static void DrawCosts(RectTransform into, List<DataPlayer> players, ref float y)
    {
        if (_asks) Fact(into, T("Moving bonuses"), Deal.Money(CoreBuyouts.Bonuses(players)), Pad, ref y, Room).Rect.name = "Bonuses";
        Fact(into, T("Their wages a month"), Deal.Money(players.Sum(p => (long)p.Salary)), Pad, ref y, Room);
        if (_asks && PlusPlaces.IsOn) Fact(into, T("Promised place"), T($"{PlusPlaces.NameOf(PlusPlace.Starter)}, for each of them"), Pad, ref y, Room);
    }

    /// <summary>Why this bid can't be sent, or null. Once everyone has answered, the game's reasons come first.</summary>
    private static string? Block(List<DataPlayer> players)
    {
        if (_askFailed) return CoreBuyouts.NotAsked;
        if (RosterBuyout.HasPending()) return CreatorDataEmails.Emails.RosterBuyoutWindowPending;
        if (players.Count < RosterBuyout.MinPlayers) return T($"Choose at least {RosterBuyout.MinPlayers} players.");
        return InWords(RosterBuyouts.GameSays(_seller, players) ?? PaymentPlans.CoreStop(players) ?? WhyNot(players) ?? (RosterBuyout.CanBid(_seller) ? null : ""));
    }

    /// <summary>The game has no words for some of its reasons.</summary>
    private static string? InWords(string? why) => why == "" ? T("The game doesn't allow this buyout now.") : why;

    /// <summary>Why the transfer budget isn't enough for a bid, or null.</summary>
    private static string? OverBudget(RosterBuyoutQuote.Estimate quote) => quote.BudgetShort
        ? T($"The price is ${quote.Price:N0}, and the transfer budget has only ${Math.Max(0, DataFinances.TransferBudget):N0}.") : null;

    /// <summary>The game lets you send a bid you can't pay yet, and says so. This page doesn't, so only a bid that is out can be short.</summary>
    private static string Warnings(RosterBuyoutQuote.Estimate quote, bool isShort)
    {
        var (texts, found) = (CreatorDataEmails.Emails, new List<string>());
        if (isShort) found.Add(texts.RosterBuyoutWindowWarnBudget);
        if (quote.WageTooHigh.Count > 0) found.Add(string.Format(texts.RosterBuyoutWindowWarnWage, Nicks(quote.WageTooHigh.Snapshot())));
        return string.Join(" ", found);
    }

    private static string Nicks(IEnumerable<DataPlayer> players) => string.Join(", ", players.Select(p => p.Nick));

    /// <summary>The chance for a yes with all it is made of, and the scout's summary. Above the game's highest price one line of ours comes on top.</summary>
    /// <param name="plan">Counts like a bid in cash of its worth.</param>
    private static void DrawChance(RectTransform into, List<DataPlayer> players, float y, PaymentPlans.Sums? plan)
    {
        const float card = 70f, face = 54f;
        var times = plan?.Times ?? _multiplier;
        var (texts, chance) = (CreatorDataEmails.Emails, CoreBuyouts.GameChance(_seller, players, times));
        var percent = CoreBuyouts.ChanceAt(chance.Percent, times);
        var word = percent < 30 ? texts.RosterBuyoutWindowWillLow : percent < 60 ? texts.RosterBuyoutWindowWillMid : texts.RosterBuyoutWindowWillHigh;
        // With a long name there may be too little room beside it. The whole text is then in the tooltip.
        var beside = Title(into, T($"Will {_seller.Name} sell?"), Pad, y, Room) + 16f;
        DealSides.Short(into, plan == null ? $"{percent}%, {word}" : T($"{percent}% with this plan, {CoreBuyouts.ChanceFor(_seller, players, _multiplier)}% in cash"),
            15f, Muted, beside, y, Pad + Room - beside, 36f, align: TextAlignmentOptions.MidlineRight);
        y += 38f;

        // The game rounds the sum after each step, so that the points add up.
        var (points, sum, shown) = (new List<(string Name, int Points)>(), 0f, 0);
        foreach (var (name, part) in new[]
        {
            (texts.RosterBuyoutWindowFactorBase, RosterBuyoutWillingness.Base), (texts.RosterBuyoutWindowFactorImportance, chance.Importance), (texts.RosterBuyoutWindowFactorPrestige, chance.Prestige),
            (texts.RosterBuyoutWindowFactorContract, chance.Contract), (texts.RosterBuyoutWindowFactorFinance, chance.Finance), (texts.RosterBuyoutWindowFactorIgl, chance.Igl),
            (texts.RosterBuyoutWindowFactorPremium, chance.Premium), (texts.RosterBuyoutWindowFactorCore, chance.Core),
        })
        {
            sum += part;
            var now = Mathf.RoundToInt(sum * 100f);
            points.Add((name, now - shown));
            shown = now;
        }
        points.Add((texts.RosterBuyoutWindowFactorLimit, chance.Percent - shown));
        points.Add((T($"Price above {RosterBuyoutWillingness.MaxMultiplier:0} times their value"), percent - chance.Percent));
        points.RemoveAll(p => p.Points == 0);
        const float half = (Room - 24f) / 2f;
        // The two rows about payments leave less room above the card. Without them it is always 26.
        var row = Mathf.Min(26f, (Buttons - 56f - card - 4f - y) / Mathf.Max(1, (points.Count + 1) / 2));
        for (var i = 0; i < points.Count; i++)
        {
            var (x, at) = (Pad + i % 2 * (half + 24f), y + i / 2 * row);
            OneLine(into, points[i].Name, 15f, Muted, x, at, half - 60f, row, least: Least);
            OneLine(into, T($"{points[i].Points:+0;-0}"), 15f, White, x + half - 60f, at, 60f, row, TextAlignmentOptions.MidlineRight, least: Least).Rect.name = "Points";
        }
        y = Buttons - 56f - card;

        Fill(into, Dim, Pad, y, Room, card);
        var left = Pad + 10f;
        if (DataStaffs.GetMyStaffByRole(StaffRole.Scout) is { } scout)
        {
            NativeUi.Face(into, scout, face).Place(left, y + (card - face) / 2f);
            left += face + 12f;
        }
        var no = players.Count(p => RefusalOf(p) != null);
        var said = _askFailed ? T("Not asked") : no == 0 ? T("The players would all come.") : T(no, "1 of the players says no.", $"{no} of the players say no.");
        Lines(into, $"<b>{said}</b>\n" + T($"{_seller.Name} answer in {RosterBuyout.ReplyMinDays} to {RosterBuyout.ReplyMaxDaysExclusive - 1} days, and the players are asked again before the deal is done."),
            15f, White, left, y + 4f, Pad + Room - left - 10f, card - 8f).Rect.name = "Scout";
    }

    /// <summary>Like the lines under Organization on Home.</summary>
    private static void DrawNotice(RectTransform into, string text, bool isUrgent)
    {
        const float height = 46f, y = Buttons - 52f;
        var rgb = isUrgent ? 0xFF3B30 : 0xFFC21A;
        NativeUi.Fade(into, Hex(rgb, 0.3f)).Place(Pad, y, Room, height);
        Fill(into, Hex(rgb), Pad, y, 2f, height);
        Write(into, "!", 22f, Hex(rgb), Pad + 14f, y, 14f, height, bold: true);
        var words = Lines(into, text, 15f, White, Pad + 38f, y, Room - 46f, height);
        words.Rect.name = "Notice";
        words.Tooltip(text);
    }

    private static void Send()
    {
        _page.Refresh(); // Also if it is refused, as the reason is new then.
        if (_askFailed || !CoreBuyouts.IsOn || _for != _seller.Id) return;
        var players = RosterBuyout.GetStarters(_seller).Snapshot().Where(p => _chosen.Contains(p.Id)).ToList();
        if (_months > 0 && _standing != null)
        {
            CoreBuyouts.Send(_seller, players, _multiplier, new(_percent, _months)); // It checks the plan and the budget again.
            return;
        }
        if (OverBudget(RosterBuyouts.Quote(players, _multiplier)) != null) return; // The budget can have shrunk since the page was drawn.
        CoreBuyouts.Send(_seller, players, _multiplier);
    }

    // A bid that is out

    private static void DrawBid(RectTransform into, RosterBuyoutOffer offer, List<DataPlayer> players)
    {
        Title(into, T("Your bid"), Pad, Offer, Room);
        var y = Offer + 40f;
        Fact(into, T("Price"), Deal.Money(offer.Price), Pad, ref y, Room);
        var plan = PaymentPlans.OfBid(offer);
        if (plan != null) Fact(into, T("Payments"), PaymentPlans.Words(plan.First, plan.Months, plan.Monthly), Pad, ref y, Room).Rect.name = "Payments";
        DrawCosts(into, players, ref y);
        Fact(into, T("State"), RosterBuyout.HasLiveLetter(offer) ? T("They said yes. Their letter waits in your mail.") : offer.IsAnswered ? T("Answered") : T("Waiting for their answer"), Pad, ref y, Room).Rect.name = "State";
        if (!RosterBuyout.HasLiveLetter(offer)) Lines(into, T($"They answer {RosterBuyout.ReplyMinDays} to {RosterBuyout.ReplyMaxDaysExclusive - 1} days after the bid."), 15f, Muted, Pad, y + 4f, Room, 30f);
        if (!_asks) Lines(into, T("This bid went out without asking the players, so it is the game's own. Nobody gets a bonus or a promise."), 15f, Muted, Pad, y + 36f, Room, 40f).Rect.name = "Game's own";
        var why = string.Join(" ", new[] { InWords(RosterBuyouts.GameSays(offer)), _askFailed ? T("Not asked") : _asks ? WhyNot(players) : null, PaymentPlans.Objection(offer) }.Where(reason => reason != null));
        if (why != "") DrawNotice(into, why, true);
        // Only the wages are read from it, so the slider's price for the next bid makes no difference.
        else if (Warnings(RosterBuyouts.Quote(players, RosterBuyoutWillingness.MinMultiplier), plan == null && DataFinances.TransferBudget < offer.Price) is { Length: > 0 } warnings) DrawNotice(into, warnings, false);
        const float button = 260f;
        SmallButton(into, CreatorDataEmails.Emails.RosterBuyoutWithdrawBtn, BuyoutPages.AskToWithdraw, ButtonColor.Red, Pad + Room - button, Buttons, 38f, 17f, button).Rect.name = "Withdraw";
    }

    // Both clubs

    private static void DrawSide(RectTransform into, List<DataPlayer> players, RosterBuyoutOffer? offer)
    {
        var (mine, seller) = (GlobalValues.DataTeam, _seller);
        const float row = 54f;
        Title(into, T("World ranking"), Pad, 8f, SideRoom);
        var grid = new RowTable(into, Pad, 48f, SideRoom, 32f, row, 2, ("", 56f, false), (T("Club"), 0f, false), (T("Today"), 200f, false), ("", 28f, true), (T("After the deal"), 230f, false));
        // As in the game's window: the buyer takes over the seller's points, and with them about the seller's place.
        var place = TeamPage.PlaceOf(seller);
        if (TeamPage.PlaceOf(mine) is > 0 and var ours && ours < place) place--; // Everyone between the two moves up.
        Club(mine, seller.ERS, place > 0 ? T($"about #{place}, {seller.ERS:N0} points") : T($"{seller.ERS:N0} points"));
        Club(seller, DataTeam.MinERS, T($"about {DataTeam.MinERS:N0} points"));

        var y = 48f + 32f + 2f * row + 10f;
        Title(into, T("What happens to the results"), Pad, y, SideRoom);
        y += 38f;
        Fact(into, T($"Results of {seller.Name}"), T($"All go to {mine.Name}"), Pad, ref y, SideRoom);
        Fact(into, T($"Results of {mine.Name}"), T("Gone for good"), Pad, ref y, SideRoom);
        Lines(into, CreatorDataEmails.Emails.RosterBuyoutWindowRule, 14f, Muted, Pad, y + 2f, SideRoom, 40f);
        y += 50f;

        Title(into, T($"What changes at {mine.Name}"), Pad, y, SideRoom);
        y += 38f;
        var top = y;
        var plan = offer == null ? null : PaymentPlans.OfBid(offer);
        var value = offer != null || _standing == null ? 0L : PaymentPlans.ValueOf(players);
        if (offer != null) DrawChanges(into, players, offer.Price, plan == null ? null : (plan.First, plan.Monthly), top);
        else _byPrice.Add(new(into, area =>
        {
            var price = RosterBuyouts.Quote(players, _multiplier).Price;
            DrawChanges(area, players, price, PlanFor(price, value) is { } sums ? (sums.First, sums.Monthly) : null, top);
        }));
        y += (_standing == null && plan == null ? 8f : 9f) * Row + 10f;
        if (players.Count >= RosterBuyout.MinPlayers) DrawSponsors(into, players.Count, offer, y);

        void Club(DataTeam team, int after, string then)
        {
            var line = grid.Table.EmptyRow();
            NativeUi.Logo(line, team).Place(grid.X(0) + 4f, 6f, 42f, 42f);
            DealSides.Short(line, team.Name, 16f, White, grid.X(1), 0f, grid.Width(1) - 6f, row, bold: true);
            var now = TeamPage.PlaceOf(team);
            OneLine(line, now > 0 ? T($"#{now}, {team.ERS:N0} points") : T($"{team.ERS:N0} points"), 16f, White, grid.X(2), 0f, grid.Width(2), row, least: Least);
            if (after != team.ERS) NativeUi.Arrow(line, after > team.ERS, after > team.ERS ? Tone.Good : Tone.Bad).Place(grid.X(3) + 5f, (row - 8f) / 2f);
            OneLine(line, then, 16f, White, grid.X(4), 0f, grid.Width(4), row, least: Least);
        }
    }

    /// <param name="price">Of the bid that is out, or on the slider.</param>
    /// <param name="plan">What is due with the sale and each month, or null for cash.</param>
    private static void DrawChanges(RectTransform into, List<DataPlayer> players, int price, (int First, int Monthly)? plan, float y)
    {
        const float first = 270f, half = (SideRoom - first) / 2f;
        var (mine, quote) = (GlobalValues.DataTeam, RosterBuyouts.Quote(players, _multiplier));
        var (budget, operating, wages, squad) = (DataFinances.TransferBudget, DataFinances.Club.OperationalBudget - PlusContracts.Promised(""), SkipDeals.Wages(mine), mine.FullSquad.Count); // Without the signing bonuses already offered.
        Both("", T("Today"), T("With them"), Muted);
        Both(T("Transfer budget"), Deal.Money(budget), Deal.Money((long)budget - (plan?.First ?? price)), White);
        Both(T("Operating budget"), Deal.Money(operating), Deal.Money(operating - (_asks ? CoreBuyouts.Bonuses(players) : 0L) - quote.Severance), White);
        Both(T("Monthly wages"), Deal.Money(wages), Deal.Money(wages + quote.WageDelta), White);
        if (_standing != null || plan != null)
        {
            var monthly = _standing?.Monthly ?? PaymentPlans.MonthlyNow();
            Both(T("Payment plans a month"), Deal.Money(monthly), Deal.Money(monthly + (plan?.Monthly ?? 0)), White);
        }
        Both(T("Squad"), T($"{squad} of {AiMarketRules.MaxFullSquadSize}"), T($"{squad + players.Count - quote.Released.Count} of {AiMarketRules.MaxFullSquadSize}"), White);
        if (_asks && PlusPlaces.IsOn)
        {
            var starters = PlusContracts.Starters("");
            Both(T("Promised starts"), T($"{starters} of {PlusNumbers.MostStarters}"), T($"{starters + players.Count} of {PlusNumbers.MostStarters}"), White);
        }
        Fact(into, T("Released"), quote.Released.Count == 0 ? T("Nobody") : T($"{Nicks(quote.Released.Snapshot())}, severance {Deal.Money(quote.Severance)}"), Pad, ref y, SideRoom);
        Fact(into, T("Out of the line-up"), quote.Displaced.Count == 0 ? T("Nobody") : Nicks(quote.Displaced.Snapshot()), Pad, ref y, SideRoom);

        void Both(string label, string now, string then, Color color)
        {
            OneLine(into, label, 15f, Muted, Pad, y, first, Row, least: Least);
            OneLine(into, now, 16f, color, Pad + first, y, half - 8f, Row, TextAlignmentOptions.MidlineRight, least: Least);
            var after = OneLine(into, then, 16f, color, Pad + first + half, y, half, Row, TextAlignmentOptions.MidlineRight, least: Least);
            if (label != "") after.Rect.name = $"After {label}";
            Fill(into, Line, Pad, y + Row - 1f, SideRoom, 1f);
            y += Row;
        }
    }

    /// <summary>In the game's words. The ones that follow a bid are settled when it is sent, but the game drops those that can't come any more.</summary>
    private static void DrawSponsors(RectTransform into, int count, RosterBuyoutOffer? offer, float y)
    {
        const float row = 27f, chance = 70f, name = 230f;
        var texts = CreatorDataEmails.Emails;
        Title(into, T("Sponsors that may follow"), Pad, y, SideRoom);
        y += 38f;
        var all = RosterBuyouts.Sponsors(_seller, count);
        var following = offer?.FollowingSponsorIds is { } settled
            ? RosterBuyoutSponsors.StillFollowing(settled.Cast<Il2CppSystem.Collections.Generic.IReadOnlyList<string>>(), _seller, GlobalValues.DataTeam).Snapshot() : null;
        if (all.Count == 0) Lines(into, texts.RosterBuyoutWindowSponsorsNone, 15f, Ink, Pad, y, SideRoom, row);
        foreach (var entry in all.Take(MostSponsors))
        {
            var verdict = following == null ? entry.Verdict : following.Contains(entry.Sponsor.Id) ? RosterBuyoutSponsorVerdict.Follows
                : entry.Verdict == RosterBuyoutSponsorVerdict.Follows ? RosterBuyoutSponsorVerdict.Stays : entry.Verdict;
            OneLine(into, entry.Sponsor.Name, 15f, White, Pad, y, name - 8f, row, least: Least);
            OneLine(into, $"{entry.ChancePercent}%", 15f, Muted, Pad + name, y, chance, row, least: Least);
            DealSides.Short(into, verdict switch
            {
                RosterBuyoutSponsorVerdict.Follows => texts.RosterBuyoutWindowSponsorFollows, RosterBuyoutSponsorVerdict.Stays => texts.RosterBuyoutWindowSponsorStays,
                RosterBuyoutSponsorVerdict.NoFreeSlot => texts.RosterBuyoutWindowSponsorNoSlot, RosterBuyoutSponsorVerdict.AlreadyYours => texts.RosterBuyoutWindowSponsorYours,
                RosterBuyoutSponsorVerdict.SameType => RosterBuyoutWindow.SameTypeReason(entry, GlobalValues.DataTeam, texts), _ => texts.RosterBuyoutWindowSponsorDeclined,
            }, 15f, verdict == RosterBuyoutSponsorVerdict.Follows ? Good : Ink, Pad + name + chance, y, SideRoom - name - chance, row, align: TextAlignmentOptions.MidlineRight).Rect.name = $"Sponsor {entry.Sponsor.Id}";
            Fill(into, Line, Pad, y + row - 1f, SideRoom, 1f);
            y += row;
        }
        if (all.Count > MostSponsors) OneLine(into, T(all.Count - MostSponsors, "and 1 more sponsor", $"and {all.Count - MostSponsors} more sponsors"), 14f, Muted, Pad, y, SideRoom, row, least: Least);
    }
}
