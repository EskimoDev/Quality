using System;
using System.Collections.Generic;
using System.Linq;

namespace QualityLib;

public enum MailGroup { ToAnswer, Matches, MyTeam, ClubAndMoney, TransferNews, AwardsAndRankings }

/// <summary>One email as it was when the page was read. Only Email itself is live.</summary>
public sealed record MailItem(DataEmail Email, DateTime Day, MailGroup Group, bool Unread, bool Incoming)
{
    public bool WorldNews => Group is MailGroup.TransferNews or MailGroup.AwardsAndRankings;
}

/// <summary>A day or the remaining part of a month. Items includes the emails shown above the days.</summary>
public sealed class MailPeriod
{
    internal MailPeriod(DateTime start, IEnumerable<MailItem> items, HashSet<IntPtr> above)
    {
        Start = start;
        Items = items.ToArray();
        Rows = Items.Where(i => !above.Contains(i.Email.Pointer)).ToArray();
        Unread = Items.Count(i => i.Unread);
        Waiting = Items.Count(i => i.Group == MailGroup.ToAnswer);
        News = Items.Count(i => i.WorldNews);
    }

    public DateTime Start { get; }
    public IReadOnlyList<MailItem> Items { get; }
    public IReadOnlyList<MailItem> Rows { get; }
    public int Unread { get; }
    public int Waiting { get; }
    public int News { get; }
    public int Club => Items.Count - News - Waiting;
    public int Above => Items.Count - Rows.Count;
}

/// <summary>A snapshot for Mail. Take another on a change of mail, filter or day, on the main thread.</summary>
public sealed class MailPage
{
    /// <summary>AllUnread leaves the game's own count alone.</summary>
    public static MailBadge Badge
    {
        get => MailBadgePatch.Mode;
        set => MailBadgePatch.Apply(value);
    }

    /// <summary>Shows an overview in place of the game's list on the Mail page. If it fails, the game's own comes back.</summary>
    public static bool NewPage { get => MailWindow.IsOn; set => MailWindow.IsOn = value; }

    /// <summary>Whether the new page has a tab for each group. Otherwise it has All, Inbox and Outbox.</summary>
    public static bool GroupTabs { get => MailWindow.GroupTabs; set => MailWindow.GroupTabs = value; }

    /// <summary>Whether the new page shows the highlights above the days.</summary>
    public static bool Highlights { get => MailWindow.Highlights; set => MailWindow.Highlights = value; }

    public IReadOnlyList<MailItem> All { get; }
    public IReadOnlyList<MailItem> Waiting { get; }
    public IReadOnlyList<MailItem> GoodToKnow { get; }
    public IReadOnlyList<MailPeriod> Days { get; }
    public IReadOnlyList<MailPeriod> Months { get; }

    /// <summary>All and Waiting are never filtered. Days includes older days too. Months starts after recentDays nonempty days, counting today.</summary>
    public MailPage(MailGroup? group = null, bool? incoming = null, InboxWindow? search = null, int recentDays = 4, bool highlights = true)
    {
        var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
        var all = DataEmails.Emails.Snapshot();
        all.Reverse(); // The game's order within a day.
        All = all.Where(e => e != null).Select(e => new MailItem(e, new DateTime(e.Date.Ticks).Date, GroupOf(e), !e.IsRead, e.IsIncoming))
            .OrderByDescending(i => i.Day).ToArray();
        Waiting = All.Where(i => i.Group == MailGroup.ToAnswer).ToArray();
        var searching = search != null && !search._quickSearch.IsEmpty;
        GoodToKnow = highlights && group == null && incoming != false && !searching
            ? All.Where(i => i.Unread && i.Incoming && i.Group != MailGroup.ToAnswer && (today - i.Day).Days is >= 0 and <= 7)
                .GroupBy(i => KindOf(i.Email)).Where(g => g.Key is Kind.Contract or Kind.Opponent or Kind.Monthly or Kind.Finance)
                .OrderBy(g => g.Key).Select(g => g.First()).ToArray()
            : Array.Empty<MailItem>();
        var above = Waiting.Concat(GoodToKnow).Select(i => i.Email.Pointer).ToHashSet();
        var days = All.Where(i => (group == null || group == i.Group) && (incoming == null || incoming == i.Incoming)
                && (!searching || search!.MatchesSearch(i.Email)))
            .GroupBy(i => i.Day).Select(g => new MailPeriod(g.Key, g, above)).ToList();
        if (All.Count > 0 && !days.Any(d => d.Start == today)) days.Insert(0, new(today, Array.Empty<MailItem>(), above));
        Days = days;
        Months = days.Skip(Math.Max(4, recentDays)).SelectMany(d => d.Items)
            .GroupBy(i => new DateTime(i.Day.Year, i.Day.Month, 1)).Select(g => new MailPeriod(g.Key, g, above)).ToArray();
    }

    internal static bool NeedsAnswer(DataEmail email) => email.IsActive || EmailCards.NeedsAnswer(email);

    public static MailGroup GroupOf(DataEmail email) => NeedsAnswer(email) ? MailGroup.ToAnswer : KindOf(email) switch
    {
        Kind.Match or Kind.Opponent or Kind.Monthly => MailGroup.Matches,
        Kind.Money or Kind.Finance => MailGroup.ClubAndMoney,
        Kind.News => MailGroup.TransferNews,
        Kind.Award => MailGroup.AwardsAndRankings,
        _ => MailGroup.MyTeam,
    };

    // Saved values. The first four are also the order of the highlights.
    internal enum Kind { Contract = 1, Opponent = 2, Monthly = 3, Finance = 4, Match = 5, Team = 6, Money = 7, News = 8, Award = 9 }

    /// <summary>Collect sender facts for letters with no distinctive content. Set when your mod loads.</summary>
    public static bool TrackKinds
    {
        get => MailFacts.Enabled;
        set => MailFacts.Enable(value);
    }

    /// <summary>Call on the main thread after sending a contract reminder.</summary>
    public static void ContractReminder(DataEmail email) => MailFacts.Remember(email, Kind.Contract);

    // Keep the wrapper too, so a removed email's address can't be reused while cached.
    private static readonly Dictionary<IntPtr, (DataEmail Email, Kind Kind)> Known = new();
    private static readonly Dictionary<(string, string), Func<string, MailGroup>> Cards = new();
    private static bool _warned;

    /// <summary>Recognise plain letters with a saved card, including ones from earlier versions of the mod.</summary>
    public static void RegisterCard(string modId, string name, Func<string, MailGroup> group)
    {
        Cards[(modId, name)] = group;
        Known.Clear();
    }

    internal static void Forget() => Known.Clear();
    internal static void Forget(DataEmail email) => Known.Remove(email.Pointer);

    private static Kind KindOf(DataEmail email)
    {
        if (Known.TryGetValue(email.Pointer, out var saved)) return saved.Kind;
        if (Known.Count >= 1000)
        {
            var live = DataEmails.Emails.Snapshot().Where(e => e != null).Select(e => e.Pointer).ToHashSet();
            foreach (var gone in Known.Keys.Where(p => !live.Contains(p)).ToList()) Known.Remove(gone);
        }
        var kind = Classify(email);
        Known[email.Pointer] = (email, kind);
        return kind;
    }

    private static Kind Classify(DataEmail email) => email.Content?.GetIl2CppType().Name switch
    {
        nameof(MapStatsReportContent) => Kind.Opponent,
        nameof(MonthlyReportContent) => Kind.Monthly,
        nameof(FinanceReportContent) => Kind.Finance,
        nameof(MapPoolContent) or nameof(TournamentRegistrationContent) or nameof(PlayoffTeamsContent) or nameof(TournamentFinalContent) => Kind.Match,
        nameof(TransferOfferContent) or nameof(ContractOfferContent) or nameof(RosterBuyoutContent) or nameof(TrainingReportContent) or nameof(ScoutRecomendationContent) => Kind.Team,
        nameof(BudgetTypeContent) or nameof(SponsorTypeContent) or nameof(StickerMoneyContent) or nameof(LawsuitEmailContent)
            or nameof(BankruptcyWarningContent) or nameof(InactivityWarningContent) => Kind.Money,
        nameof(TransferNewsContent) => Kind.News,
        nameof(PlayerOfYearAwardContent) or nameof(ReputationChangesContent) or nameof(ClubRatingRecalcContent) or nameof(AnnualERSRebalanceContent) => Kind.Award,
        _ => Letter(email), // AcknowledgementContent can accompany different kinds of letters.
    };

    private static Kind Letter(DataEmail email)
    {
        if (MailFacts.Enabled && GameEvents.IsCareerOpen)
        {
            var data = LibraryData.Now;
            if (data.MailKinds.TryGetValue(MailFacts.Key(email), out var kind)) return kind;
            if (data.EmailCards.TryGetValue(EmailCards.KeyOf(email), out var card) && Cards.TryGetValue((card.ModId, card.Name), out var group))
            {
                try
                {
                    return group(card.Data) switch
                    {
                        MailGroup.AwardsAndRankings => Kind.Award, MailGroup.TransferNews => Kind.News,
                        MailGroup.ClubAndMoney => Kind.Money, MailGroup.Matches => Kind.Match, _ => Kind.Team,
                    };
                }
                catch (Exception e)
                {
                    // The sender decides below. One bad card must not take the whole page away.
                    if (!_warned) Plugin.Logger.LogWarning($"{card.ModId}: could not choose a group for an email with the card \"{card.Name}\": {e.Message}");
                    _warned = true;
                }
            }
        }
        return email.Author.Type switch
        {
            EmailAuthorType.News => Kind.News,
            EmailAuthorType.Tournament => Kind.Match,
            EmailAuthorType.Sponsor or EmailAuthorType.Shop or EmailAuthorType.Lawsuit => Kind.Money,
            _ => Kind.Team,
        };
    }

    /// <summary>For a button that says it marks these emails read. Skips active and missing emails.</summary>
    public static int MarkRead(IEnumerable<DataEmail> emails)
    {
        var unread = Present(emails).Where(e => !e.IsRead).ToList();
        foreach (var email in unread.SkipLast(1)) email.IsRead = true;
        if (unread.Count > 0) DataEmails.MarkAsRead(unread[^1]);
        return unread.Count;
    }

    /// <summary>Asks before deleting. Pass only the rows covered by the button.</summary>
    public static void AskDelete(IEnumerable<DataEmail> emails)
    {
        var selected = Present(emails);
        if (selected.Count == 0) return;
        NativeUi.Ask(T("Delete emails"), T(selected.Count, "Delete 1 email?", $"Delete {selected.Count} emails?"), () => DeleteConfirmed(selected));
    }

    internal static int DeleteConfirmed(IEnumerable<DataEmail> emails)
    {
        var ids = emails.Select(e => e.Pointer).ToHashSet();
        return Emails.Delete(e => ids.Contains(e.Pointer));
    }

    private static List<DataEmail> Present(IEnumerable<DataEmail> emails)
    {
        var ids = emails.Select(e => e.Pointer).ToHashSet();
        return DataEmails.Emails.Snapshot().Where(e => e is { IsActive: false } && ids.Remove(e.Pointer)).ToList();
    }
}
