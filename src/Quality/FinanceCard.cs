using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;
using static Quality.ReportParts;

namespace Quality;

/// <summary>
/// The card in the finance report: what was left over at the top, then a row of steps that goes up with every kind of income and down with every
/// kind of expense to the result. A click on a step opens its operations below. Then the days, the budgets and the biggest operations.
/// </summary>
internal static class FinanceCard
{
    /// <summary>With the result. Fewer if a name is too long for its step, as in some languages.</summary>
    private const int MostSteps = 11, FewestSteps = 7;

    /// <summary>As in the game: a list of up to 10 is shown whole, and a longer one starts with 8.</summary>
    private const int Most = 10, Cut = 8;

    private const float Room = Wide - 2f * Margin, Above = 14f, Below = 14f;

    /// <param name="Operations">The largest first. Empty if the game no longer has all of them.</param>
    private sealed record Category(bool IsIncome, FinanceType Type, string Name, int Amount, double Share, IReadOnlyList<DataTransaction> Operations)
    {
        internal string Key => $"{(IsIncome ? "income" : "expenses")} {Type}";
    }

    /// <param name="Categories">Several for the small ones that share a step, and none if a side is empty.</param>
    private sealed record Step(bool IsIncome, string Name, IReadOnlyList<Category> Categories)
    {
        internal int Amount => Categories.Sum(c => c.Amount);
        internal string Key => Categories.Count == 1 ? Categories[0].Key : IsIncome ? "income" : "expenses";
        internal bool Has(string key) => Key == key || Categories.Any(c => c.Key == key);
    }

    /// <param name="Numbers">The game's own sums. Its lists are empty if the operations no longer add up to the report.</param>
    private sealed record Report(ReportEmail Email, EmailsDatabase Texts, FinanceReportDigest Numbers, IReadOnlyList<Category> Income, IReadOnlyList<Category> Expenses)
    {
        internal Category? OtherSideOf(Category category) => (category.IsIncome ? Expenses : Income).FirstOrDefault(c => c.Type == category.Type);
        internal bool CanOpen(Category category) => category.Operations.Count > 0 || OtherSideOf(category) != null;
        internal bool CanOpen(Step step) => step.Categories.Count > 1 || step.Categories.Any(c => CanOpen(c));
    }

    internal static void Draw(Panel panel, ReportEmail email, FinanceReportContent content)
    {
        if (content.FinanceReportData is not { } data || CreatorDataEmails.Emails is not { } texts) return;
        // The report only has the sums. The operations are in the club's books.
        var numbers = FinanceReportDigest.Build(data, EmailFinanceReportView.Snapshot().Cast<Il2CppSystem.Collections.Generic.IEnumerable<DataTransaction>>());
        var report = new Report(email, texts, numbers, CategoriesOf(numbers.Income, true, texts), CategoriesOf(numbers.Expenses, false, texts));
        email.Frame = Neutral.Edge;
        DrawCard(panel, (root, _) =>
        {
            DrawTop(root, report);
            var y = Hero;
            y += DrawSteps(root, report, y);
            if (numbers.HasChart) y += DrawDays(root, report, y);
            y += DrawBudgets(root, report, y);
            return y + DrawBiggest(root, report, y);
        });
    }

    private static List<Category> CategoriesOf(Il2CppSystem.Collections.Generic.List<FinanceReportDigest.CategoryLine> lines, bool isIncome, EmailsDatabase texts) =>
        lines.Snapshot().Select(l => new Category(isIncome, l.Type, texts.GetFinanceTypeName(l.Type) ?? $"{l.Type}", l.Amount, l.Share, l.Operations.Snapshot())).ToList();

    private static string Money(int amount) => EmailFinanceReportView.Money(Math.Abs(amount));
    private static string Signed(int amount) => (amount > 0 ? "+" : amount < 0 ? "−" : "") + Money(amount);
    private static string Signed(Category category) => Signed(category.IsIncome ? category.Amount : -category.Amount);
    private static string CountOf(Report r, int operations) => string.Format(r.Texts.FinanceReportOperationsCount, T($"{operations:N0}"));

    // The top

    private static void DrawTop(Transform root, Report r)
    {
        var (club, numbers, texts) = (GlobalValues.DataTeam, r.Numbers, r.Texts);
        var stage = DrawHero(root, Neutral, club);
        var title = Label(stage, texts.FinanceReportEyebrow, 20f, White, true);
        var tall = Shrink(title, LeftWidth, 50f);
        title.Place(Left, 14f, LeftWidth, tall);
        Write(stage, EmailFinanceReportView.PeriodText(numbers, texts), 17f, Soft, Left, 16f + tall, LeftWidth, 24f);
        // A dollar sign is higher than the numbers, and any larger it would touch the words above.
        DrawAnswer(stage, texts.FinanceReportNet, Signed(numbers.Net), 78f, InkOf(numbers.Net, 0), "");
        if (club != null) WriteClub(stage, club.Id, club.Nick, 44f, Left, 244f, LeftWidth, 54f, isTitle: true);

        const float words = 42f, bar = 14f, gap = 20f;
        var facts = new List<(string, string)>();
        if (numbers.TotalIncome > 0) facts.Add((Averages.Percent(numbers.Margin).Replace('-', '−'),texts.FinanceReportMargin));
        if (numbers.DetailMatchesTotals) facts.Add((T($"{numbers.OperationCount:N0}"), texts.FinanceReportOperations));
        var y = (Hero - Edge - 2f * (words + bar) - gap - (facts.Count > 0 ? gap + NumberBar : 0f)) / 2f;
        var most = Math.Max(numbers.TotalIncome, numbers.TotalExpenses);
        DrawSide(texts.FinanceReportIncome, numbers.TotalIncome, MvpCard.Green, MvpCard.Red);
        DrawSide(texts.FinanceReportExpenses, numbers.TotalExpenses, MvpCard.Red, MvpCard.Green);
        if (facts.Count > 0) DrawNumberBar(stage, facts, numbers.TotalIncome > 0 ? InkOf(numbers.Net, 0) : White, Right, y, RightWidth);

        // The paler end of the shorter bar is the result.
        void DrawSide(string label, int amount, Color ink, Color rest)
        {
            var value = Label(stage, Money(amount), 34f, White, true, -2f);
            var wide = WidthOf(value);
            Tmp(value).alignment = TextAlignmentOptions.MidlineRight;
            value.Place(Right + RightWidth - wide, y, wide, words);
            Write(stage, label, 18f, Hex(0xe2e6ed), Right, y, RightWidth - wide - 12f, words);
            y += words;
            Fill(stage, most > 0 ? Color.Lerp(Ground, rest, 0.35f) : Rule, Right, y, RightWidth, bar);
            if (most > 0) Fill(stage, ink, Right, y, RightWidth * (float)((double)amount / most), bar);
            y += bar + gap;
        }
    }

    // The steps

    /// <summary>The steps without the result. The smallest categories of a side share one if there are too many.</summary>
    private static List<Step> StepsOf(Transform root, Report r)
    {
        var (other, nothing) = (T("Other"), r.Texts.FinanceReportNoOperations);
        var names = r.Income.Concat(r.Expenses).Select(c => c.Name).Append(other).Append(r.Texts.FinanceReportNet);
        if (r.Income.Count == 0 || r.Expenses.Count == 0) names = names.Append(nothing);
        // No word may be wider than its step.
        var probe = Label(root, "", Least, White, true);
        var widest = names.SelectMany(n => n.Split(' ')).Select(word => { probe.Text = word; return WidthOf(probe); }).Max();
        probe.Remove();
        var most = Math.Clamp((int)(Room / (widest + 8f)), FewestSteps, MostSteps);

        var (income, expenses) = (r.Income.Count, r.Expenses.Count);
        while (Columns(income, r.Income.Count) + Columns(expenses, r.Expenses.Count) + 1 > most && (income > 1 || expenses > 1))
        {
            if (expenses <= 1 || income > 1 && r.Income[income - 1].Amount <= r.Expenses[expenses - 1].Amount) income--;
            else expenses--;
        }
        return Side(r.Income, income, true).Concat(Side(r.Expenses, expenses, false)).ToList();

        static int Columns(int own, int all) => Math.Max(1, own < all ? own + 1 : own);

        IEnumerable<Step> Side(IReadOnlyList<Category> all, int own, bool isIncome)
        {
            if (all.Count == 0) yield return new(isIncome, nothing, all);
            // One alone takes no more room under its own name.
            if (all.Count - own == 1) own++;
            foreach (var category in all.Take(own)) yield return new(isIncome, category.Name, new[] { category });
            if (own < all.Count) yield return new(isIncome, other, all.Skip(own).ToList());
        }
    }

    /// <summary>Every step starts where the one before it ended, and the last one is the result. Returns the height.</summary>
    private static float DrawSteps(Transform root, Report r, float y)
    {
        const float amounts = 28f, chart = 190f, near = 8f, shares = 24f, pad = 3f;
        var ground = Fill(root, Ground, 0f, y, Wide, 0f);
        var top = y + Above + DrawTitles(root, r, y + Above, out var place) + 10f + amounts;
        var steps = StepsOf(root, r);
        var column = Room / (steps.Count + 1);
        place(Margin + column * steps.Count(s => s.IsIncome));

        var levels = new List<(double Before, double After)>();
        var now = 0d;
        foreach (var step in steps)
        {
            var next = now + (step.IsIncome ? step.Amount : -(double)step.Amount);
            levels.Add((now, next));
            now = next;
        }
        levels.Add((0, r.Numbers.Net));
        var (high, low) = (Math.Max(0, levels.Max(l => l.After)), Math.Min(0, levels.Min(l => l.After)));
        var unit = high > low ? chart / (high - low) : 0;
        var zero = top + (float)(high * unit);
        var bottom = zero - (float)(low * unit);

        // Behind each column. They get their height at the end.
        var behind = new List<(NativePart Part, float X)>();
        var open = OpenPartOf(r.Email);
        var names = 0f;
        for (var i = 0; i < levels.Count; i++)
        {
            var (step, x) = (i < steps.Count ? steps[i] : null, Margin + column * i);
            var ink = step == null ? InkOf(r.Numbers.Net, 0) : step.IsIncome ? MvpCard.Green : MvpCard.Red;
            Action? click = step != null && r.CanOpen(step) ? () => OpenPart(r.Email, open == step.Key ? "" : step.Key) : null;
            if (step != null && step.Has(open)) behind.Add((Fill(root, Neutral.Wash, x, top, column, 0f), x));
            if (click != null)
            {
                var light = Fill(root, Color.white, x, top, column, 0f);
                LightUp(light.Clickable(click), light);
                behind.Add((light, x));
            }

            var (before, after) = levels[i];
            if (step == null || step.Categories.Count > 0)
            {
                DrawStep(root, x + pad, column - 2f * pad, zero, before * unit, after * unit, ink);
                var over = zero - (float)(Math.Max(0, Math.Max(before, after)) * unit) - amounts;
                var text = step == null ? Signed(r.Numbers.Net) : Signed(step.IsIncome ? step.Amount : -step.Amount);
                Write(root, text, step == null ? 21f : 17f, ink, x + 2f, over, column - 4f, amounts - 2f, TextAlignmentOptions.Midline, bold: true);
            }

            var name = Label(root, step?.Name ?? r.Texts.FinanceReportNet, 14f, click != null ? LinkBlue : step == null ? White : Pale, true);
            var tall = Shrink(name, column - 6f, 56f);
            Tmp(name).alignment = TextAlignmentOptions.Midline;
            name.Place(x + 3f, bottom + near, column - 6f, tall);
            if (click != null) AsLink(name, click);
            names = Mathf.Max(names, tall);
        }
        Fill(root, Neutral.Edge, Margin, zero - 1f, column * levels.Count, 2f);

        var end = bottom + near + names + 2f;
        for (var i = 0; i < steps.Count; i++)
        {
            if (steps[i].Categories.Count == 0) continue;
            // The share of its side, and then how many operations it was. The tooltip says so.
            var (share, count) = (Averages.Percent(steps[i].Categories.Sum(c => c.Share)), steps[i].Categories.Sum(c => c.Operations.Count));
            var words = Write(root, count > 0 ? $"{share} · {T($"{count:N0}")}" : share, 16f, White, Margin + column * i + 2f, end, column - 4f, shares, TextAlignmentOptions.Midline, bold: true);
            if (count > 0) words.Tooltip(CountOf(r, count));
        }
        end += shares + 8f;
        foreach (var (part, x) in behind) part.Place(x, top - amounts, column, end - top + amounts);

        if (steps.Find(s => s.Categories.Count > 1 && s.Key == open) is { } group) end += DrawGroup(root, r, group, end);
        else if (r.Income.Concat(r.Expenses).FirstOrDefault(c => c.Key == open) is { } category) end += DrawCategory(root, r, category, end);
        else if (steps.Any(s => r.CanOpen(s))) end += Write(root, r.Texts.FinanceReportDetailHint, 15f, Soft, Margin, end, Room, 24f).Rect.sizeDelta.y + Below;
        else end += Below - 8f;
        ground.Place(0f, y, Wide, end - y);
        return end - y;
    }

    /// <summary>What each side is, above its first step if there is room. Returns the height.</summary>
    /// <param name="place">Puts them where they belong, once it is known where the expenses start.</param>
    private static float DrawTitles(Transform root, Report r, float y, out Action<float> place)
    {
        const float gap = 24f, half = (Room - gap) / 2f;
        var (income, expenses) = (Label(root, r.Texts.FinanceReportIncomeStructure, 20f, MvpCard.Green, true), Label(root, r.Texts.FinanceReportExpenseStructure, 20f, MvpCard.Red, true));
        var tall = Mathf.Max(Shrink(income, half, 50f), Shrink(expenses, half, 50f));
        var (first, second) = (Mathf.Min(half, WidthOf(income)), Mathf.Min(half, WidthOf(expenses)));
        place = from =>
        {
            income.Place(Margin, y, first, tall);
            expenses.Place(Mathf.Min(Mathf.Max(from + 3f, Margin + first + gap), Wide - Margin - second), y, second, tall);
        };
        return tall;
    }

    /// <summary>Grey up to where it starts, then what the step adds or takes, with a line where it ends.</summary>
    /// <param name="before">How far above the line, or below it if negative.</param>
    private static void DrawStep(Transform root, float x, float width, float zero, double before, double after, Color ink)
    {
        var (upper, lower) = (zero - (float)Math.Max(before, after), zero - (float)Math.Min(before, after));
        if (lower < zero) Part(lower, zero, "career-step.jpg", Color.white);
        else if (upper > zero) Part(zero, upper, "career-step.jpg", Color.white);
        Part(upper, lower, "career-step-tier2.jpg", ink);
        Fill(root, ink, x, after >= before ? upper : Mathf.Max(upper, lower - Edge), width, Edge);

        void Part(float from, float to, string art, Color tint)
        {
            if (to - from >= 1f) DrawArt(Fill(root, Color.clear, x, from, width, to - from).Rect, art, width, to - from).color = tint;
        }
    }

    // What a step opens

    private static readonly Color OpenRule = Color.Lerp(MvpCard.ThemeOf(TournamentType.T4).Wash, White, 0.15f);

    private static float DrawCategory(Transform root, Report r, Category category, float y)
    {
        var back = Fill(root, Neutral.Wash, 0f, y, Wide, 0f);
        // With money on both sides, this is the only place that says what is left of it.
        int? net = r.OtherSideOf(category) is { } other ? category.IsIncome ? category.Amount - other.Amount : other.Amount - category.Amount : null;
        var end = y + DrawHead(root, r, category.Name, category.Operations.Count, net, y);
        var shown = RowsOf(r.Email, category.Key, category.Operations.Count, Most, Cut);
        end = DrawPairs(root, shown, end, OpenRule, (i, x, top, width) => DrawOperation(root, category.Operations[i], x, top, width));
        if (shown < category.Operations.Count)
        {
            DrawShowAll(root, r.Email, category.Key, string.Format(r.Texts.FinanceReportShowAll, $"{category.Operations.Count}"), Margin, end, Room);
            end += ShowAll;
        }
        end += Below;
        back.Place(0f, y, Wide, end - y);
        return end - y;
    }

    /// <summary>The small categories that share a step. Each opens its own operations in the same place.</summary>
    private static float DrawGroup(Transform root, Report r, Step step, float y)
    {
        const float row = 38f, percent = 54f;
        var back = Fill(root, Neutral.Wash, 0f, y, Wide, 0f);
        var end = y + DrawHead(root, r, step.Name, step.Categories.Sum(c => c.Operations.Count), null, y);
        end = DrawPairs(root, step.Categories.Count, end, OpenRule, (i, x, top, width) =>
        {
            var category = step.Categories[i];
            var room = width - DrawAmount(root, Signed(category), 16f, step.IsIncome ? MvpCard.Green : MvpCard.Red, x + width, top, row) - percent - 20f;
            Write(root, Averages.Percent(category.Share), 15f, White, x + room + 10f, top, percent, row, TextAlignmentOptions.MidlineRight, bold: true);
            if (!r.CanOpen(category)) Write(root, category.Name, 16f, Pale, x, top, room, row, bold: true);
            else
            {
                var after = WriteName(root, category.Name, null, () => OpenPart(r.Email, category.Key), 16f, x, top, room * 0.6f, row) + 12f;
                if (category.Operations.Count > 0) Write(root, CountOf(r, category.Operations.Count), 14f, Soft, after, top, x + room - after, row);
            }
            return row;
        }) + Below;
        back.Place(0f, y, Wide, end - y);
        return end - y;
    }

    /// <summary>The name of what is open, with the game's word to close it. Returns the height.</summary>
    private static float DrawHead(Transform root, Report r, string name, int operations, int? net, float y)
    {
        const float top = 8f, row = 30f;
        var hide = Label(root, r.Texts.FinanceReportHide, 16f, LinkBlue, true);
        var right = Wide - Margin - WidthOf(hide);
        Tmp(hide).alignment = TextAlignmentOptions.Midline;
        hide.Place(right, y + top, WidthOf(hide), row);
        AsLink(hide, () => OpenPart(r.Email, ""));
        right -= 28f;
        if (net is { } left) right -= DrawAmount(root, $"{r.Texts.FinanceReportNet} {Signed(left)}", 16f, InkOf(left, 0), right, y + top, row) + 28f;
        var title = Write(root, name, 20f, White, Margin, y + top, (right - Margin) * 0.6f, row, bold: true);
        var after = Margin + WidthOf(title) + 16f;
        if (operations > 0) Write(root, CountOf(r, operations), 15f, Soft, after, y + top, right - after, row);
        return top + row + 6f;
    }

    // Rows

    /// <summary>Rows beside each other in two halves, to read down the first one. Returns where the longer half ends.</summary>
    /// <param name="draw">Gets which row, its left side, top and width, and returns its height.</param>
    private static float DrawPairs(Transform root, int count, float y, Color line, Func<int, float, float, float, float> draw)
    {
        const float between = 30f, width = (Room - between) / 2f;
        var half = (count + 1) / 2;
        var (at, end) = (y, y);
        for (var i = 0; i < count; i++)
        {
            if (i == half) at = y;
            var x = i < half ? Margin : Margin + width + between;
            if (i != 0 && i != half) Fill(root, line, x, at, width, Thin);
            at += draw(i, x, at, width);
            end = Mathf.Max(end, at);
        }
        return end;
    }

    /// <summary>Returns its width.</summary>
    /// <param name="right">Where it ends.</param>
    private static float DrawAmount(Transform root, string text, float size, Color ink, float right, float y, float height)
    {
        var amount = Label(root, text, size, ink, true);
        var wide = WidthOf(amount);
        Tmp(amount).alignment = TextAlignmentOptions.MidlineRight;
        amount.Place(right - wide, y, wide, height);
        return wide;
    }

    private static string DayOf(DataTransaction operation) => T($"{new DateTime(operation.Date.Ticks):d MMM yyyy}");

    private static float DrawOperation(Transform root, DataTransaction operation, float x, float y, float width)
    {
        const float date = 94f;
        var words = Label(root, operation.Description ?? "", 15f, Pale);
        var amount = Signed(operation.Amount);
        var measured = Label(root, amount, 16f, White, true);
        var room = width - date - WidthOf(measured) - 14f;
        measured.Remove();
        var tall = Shrink(words, room, 38f);
        var height = Mathf.Max(38f, tall + 6f);
        words.Place(x + date, y + (height - tall) / 2f, room, tall);
        OpenLinks(words); // The names of players and clubs can be links, as on the Finances page.
        Write(root, DayOf(operation), 14f, Soft, x, y, date - 8f, height);
        DrawAmount(root, amount, 16f, InkOf(operation.Amount, 0), x + width, y, height);
        return height;
    }

    private static NativePart DrawSection(Transform root, float y)
    {
        var ground = Fill(root, Ground, 0f, y, Wide, 0f);
        Fill(root, Neutral.Edge, 0f, y, Wide, Edge);
        return ground;
    }

    // The days, months or years

    /// <summary>Income goes up from the line and expenses go down, both in the same scale. Returns the height.</summary>
    private static float DrawDays(Transform root, Report r, float y)
    {
        const float head = 34f, amounts = 22f, chart = 150f, labels = 22f, enough = 64f, close = 4f;
        var (buckets, kind) = (r.Numbers.Buckets.Snapshot(), r.Numbers.Granularity);
        var (income, expenses) = (buckets.Max(b => b.Income), buckets.Max(b => b.Expenses));
        if (income <= 0 && expenses <= 0) return 0f;
        var height = Above + head + amounts + chart + amounts + labels + Below;
        DrawSection(root, y).Place(0f, y, Wide, height);

        var title = Write(root, r.Texts.FinanceReportDynamics, 20f, White, Margin, y + Above, 460f, 25f, bold: true);
        var after = Margin + WidthOf(title) + 18f;
        var green = Write(root, r.Texts.FinanceReportIncome, 15f, MvpCard.Green, after, y + Above, 220f, 25f, bold: true);
        after += WidthOf(green) + 14f;
        Write(root, r.Texts.FinanceReportExpenses, 15f, MvpCard.Red, after, y + Above, 220f, 25f, bold: true);

        var column = Room / buckets.Count;
        var thick = Mathf.Min(column * 0.6f, 110f);
        var unit = chart / ((double)income + expenses);
        var top = y + Above + head + amounts;
        var line = top + (float)(income * unit);
        // Without room for all numbers, the highest bar of each side has one. That is the scale.
        var (highest, lowest) = (buckets.FindIndex(b => b.Income == income), buckets.FindIndex(b => b.Expenses == expenses));
        var every = EmailFinanceReportView.LabelStep(buckets.Count);
        for (var i = 0; i < buckets.Count; i++)
        {
            var (bucket, centre) = (buckets[i], Margin + column * (i + 0.5f));
            var (up, down) = ((float)(bucket.Income * unit), (float)(bucket.Expenses * unit));
            if (up > 0f) Fill(root, MvpCard.Green, centre - thick / 2f, line - up, thick, up);
            if (down > 0f) Fill(root, MvpCard.Red, centre - thick / 2f, line, thick, down);
            if (bucket.Income > 0 && (column >= enough || i == highest)) Centred(Money(bucket.Income), 15f, MvpCard.Green, centre, line - up - amounts, amounts - close, true);
            if (bucket.Expenses > 0 && (column >= enough || i == lowest)) Centred(Money(bucket.Expenses), 15f, MvpCard.Red, centre, line + down + close, amounts - close, true);
            if (i % every == 0) Centred(EmailFinanceReportView.BucketLabel(bucket.Start, kind), 14f, Soft, centre, top + chart + amounts, labels, false);
        }
        Fill(root, Neutral.Edge, Margin, line - 1f, column * buckets.Count, 2f);
        return height;

        void Centred(string text, float size, Color ink, float centre, float at, float tall, bool bold)
        {
            var words = Label(root, text, size, ink, bold);
            var wide = WidthOf(words);
            Tmp(words).alignment = TextAlignmentOptions.Midline;
            words.Place(Mathf.Clamp(centre - wide / 2f, Margin, Wide - Margin - wide), at, wide, tall);
        }
    }

    // The budgets

    private static float DrawBudgets(Transform root, Report r, float y)
    {
        const float head = 32f, labels = 150f, from = Margin + labels;
        var budgets = r.Numbers.Wallets.Snapshot();
        if (budgets.Count == 0) return 0f;
        var ground = DrawSection(root, y);
        Write(root, r.Texts.FinanceReportWallets, 20f, White, Margin, y + Above, Room, 25f, bold: true);
        var column = (Wide - Margin - from) / budgets.Count;
        var end = from + column * budgets.Count;

        var names = budgets.Select(b =>
        {
            var name = Label(root, r.Texts.GetBudgetTypeName(b.Budget) ?? "", 15f, White, true);
            Tmp(name).alignment = TextAlignmentOptions.Midline;
            return (Words: name, Tall: Shrink(name, column - 8f, 38f));
        }).ToList();
        var (top, tall) = (y + Above + head, names.Max(n => n.Tall));
        for (var i = 0; i < names.Count; i++) names[i].Words.Place(from + column * i + 4f, top + (tall - names[i].Tall) / 2f, column - 8f, names[i].Tall);
        top += tall + 6f;
        Fill(root, Neutral.Edge, Margin, top, end - Margin, 2f);

        var rows = new Rows(root, labels, end, top + 2f);
        Add(r.Texts.FinanceReportIncome, b => (Money(b.Income), b.Income > 0 ? White : Steel), false);
        Add(r.Texts.FinanceReportExpenses, b => (Money(b.Expenses), b.Expenses > 0 ? White : Steel), false);
        Add(r.Texts.FinanceReportNet, b => (Signed(b.Net), InkOf(b.Net, 0)), true);
        ground.Place(0f, y, Wide, rows.Y + Below - y);
        return rows.Y + Below - y;

        void Add(string label, Func<FinanceReportDigest.WalletLine, (string Text, Color Ink)> cell, bool isResult) => rows.Add(label, (row, height) =>
        {
            for (var i = 0; i < budgets.Count; i++)
            {
                var (text, ink) = cell(budgets[i]);
                Write(root, text, isResult ? 18f : 16f, ink, from + column * i + 3f, row, column - 6f, height, TextAlignmentOptions.Midline, bold: isResult);
            }
        }, isResult ? White : null);
    }

    // The biggest operations

    private static float DrawBiggest(Transform root, Report r, float y)
    {
        const float between = 30f, title = 32f;
        var sides = new[]
        {
            (Name: r.Texts.FinanceReportBiggestIncome, Ink: MvpCard.Green, Operations: r.Numbers.BiggestIncome.Snapshot()),
            (Name: r.Texts.FinanceReportBiggestExpense, Ink: MvpCard.Red, Operations: r.Numbers.BiggestExpenses.Snapshot()),
        }.Where(s => s.Operations.Count > 0).ToList();
        if (sides.Count == 0) return 0f;
        var ground = DrawSection(root, y);
        var width = (Room - between) / 2f;
        var end = y;
        for (var i = 0; i < sides.Count; i++)
        {
            var (x, at) = (Margin + (width + between) * i, y + Above);
            Write(root, sides[i].Name, 20f, sides[i].Ink, x, at, width, 25f, bold: true);
            at += title;
            for (var j = 0; j < sides[i].Operations.Count; j++)
            {
                if (j > 0) Fill(root, Rule, x, at, width, Thin);
                at += DrawBig(root, r, sides[i].Operations[j], x, at, width);
            }
            end = Mathf.Max(end, at);
        }
        end += Below - 4f;
        ground.Place(0f, y, Wide, end - y);
        return end - y;
    }

    private static float DrawBig(Transform root, Report r, DataTransaction operation, float x, float y, float width)
    {
        const float pad = 7f, below = 19f;
        var words = Label(root, operation.Description ?? "", 16f, White, true);
        var amount = Label(root, Signed(operation.Amount), 22f, InkOf(operation.Amount, 0), true);
        var wide = WidthOf(amount);
        var room = width - wide - 16f;
        var tall = Shrink(words, room, 42f);
        words.Place(x, y + pad, room, tall);
        OpenLinks(words);
        Write(root, $"{r.Texts.GetFinanceTypeName(operation.TypeTransaction)} · {DayOf(operation)}", 14f, Soft, x, y + pad + tall, room, below);
        var height = pad + tall + below + pad;
        Tmp(amount).alignment = TextAlignmentOptions.MidlineRight;
        amount.Place(x + width - wide, y, wide, height);
        return height;
    }
}
