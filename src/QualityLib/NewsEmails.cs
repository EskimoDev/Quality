using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace QualityLib;

/// <summary>What one of the game's emails about transfers and rosters is about.</summary>
public enum NewsKind
{
    /// <summary>A club has benched a player after a signing and put them up for sale.</summary>
    Benched,
    /// <summary>A player won't sign a new contract.</summary>
    NotRenewed,
    /// <summary>A club is watching one of the user's young players.</summary>
    Rumour,
    /// <summary>The day's or week's transfers.</summary>
    Transfers,
    /// <summary>A player of another club will retire.</summary>
    Retirement,
    /// <summary>One of the user's players has been sold or loaned out. A letter from the club's staff.</summary>
    Sale,
    /// <summary>The user has signed a player. Also a letter.</summary>
    Signing,
    /// <summary>Many clubs put players up for sale at the end of the season. Names nobody.</summary>
    SeasonEnd,
}

/// <summary>An email the game has just sent, with what it is about. The game keeps none of this with the email.</summary>
public sealed class NewsEmail
{
    internal NewsEmail(NewsKind kind, DataEmail email) => (Kind, Email) = (kind, email);

    public NewsKind Kind { get; }
    public DataEmail Email { get; }
    public DataPlayer? Player { get; internal init; }
    /// <summary>The player's club. For a sale the one that sells.</summary>
    public DataTeam? Team { get; internal init; }
    /// <summary>The club that is watching or buying the player.</summary>
    public DataTeam? Other { get; internal init; }
    /// <summary>The new player someone was benched for.</summary>
    public DataPlayer? Newcomer { get; internal init; }
    /// <summary>The deals the email is about.</summary>
    public IReadOnlyList<ContractOffer> Offers { get; internal init; } = Array.Empty<ContractOffer>();
    public bool IsLoan { get; internal init; }
}

/// <summary>Tells Quality about the game's emails with news about players, for its articles.</summary>
public static class NewsEmails
{
    /// <summary>What a function of the game is about to send an email about.</summary>
    internal sealed record Sending(NewsKind Kind, DataPlayer? Player = null, DataTeam? Team = null, DataTeam? Other = null, DataPlayer? Newcomer = null, ContractOffer? Offer = null, bool IsLoan = false);

    // The game works out a day on a thread of its own, and the player can send a deal on another.
    [ThreadStatic] private static Sending? _sending;

    /// <summary>
    /// Gets each such email while the game sends it, often away from the main thread. So only read from the game there, and return what is left
    /// to do. That runs on the main thread in the next frame. Return null to leave the email alone.
    /// </summary>
    public static Func<NewsEmail, Action?>? Read
    {
        get => _read;
        set
        {
            if (value != null) Attach();
            _read = value;
        }
    }
    private static Func<NewsEmail, Action?>? _read;

    /// <summary>
    /// Asked before news about a benching, a contract that isn't renewed or a retirement at another club gets to the inbox, often away from the main
    /// thread. So only read from the game. True keeps the email out. Never asked about an email with buttons, one that holds up the day, one that
    /// isn't from a news site, or one about the user's own club or academy.
    /// </summary>
    public static Func<NewsEmail, bool>? Hold
    {
        get => _hold;
        set
        {
            if (value != null) Attach();
            _hold = value;
        }
    }
    private static Func<NewsEmail, bool>? _hold;

    private static void Attach() => Plugin.Need(Mark("news as articles"), typeof(EmailAddedPatch), typeof(BenchedNewsPatch), typeof(NotRenewedNewsPatch), typeof(RumourNewsPatch), typeof(TransfersNewsPatch),
        typeof(RetirementNewsPatch), typeof(NewsworthyPatch), typeof(SaleNewsPatch), typeof(SigningNewsPatch), typeof(SeasonEndNewsPatch));

    /// <summary>Returns what was being sent before, for <see cref="End"/>.</summary>
    internal static Sending? Begin(Sending now)
    {
        var before = _sending;
        _sending = now;
        return before;
    }

    internal static void End(Sending? before) => _sending = before;

    /// <summary>The game goes through many players, and asks this right before it writes about one.</summary>
    internal static void Announces(DataPlayer? player, DataTeam? team, bool isNews)
    {
        if (_sending is { Kind: NewsKind.Retirement }) _sending = isNews ? new(NewsKind.Retirement, player, team) : new(NewsKind.Retirement);
    }

    /// <summary>Whether this email stays out of the inbox. If anything goes wrong, it arrives.</summary>
    internal static bool Holds(DataEmail? email)
    {
        if (_sending is not { Kind: NewsKind.Benched or NewsKind.NotRenewed or NewsKind.Retirement, Team: { } team } now || _hold is not { } hold || email == null || !GameEvents.IsCareerOpen) return false;
        var isHeld = false;
        Ui.Safely("news about other clubs", () =>
        {
            // The same functions can send other emails too.
            if (email.IsActive || email.Content != null || email.Author.Type != EmailAuthorType.News || DataTeam.IsOwnedByUser(team)) return;
            isHeld = hold(new NewsEmail(now.Kind, email) { Player = now.Player, Team = team, Newcomer = now.Newcomer });
            if (isHeld) _sending = now.Kind == NewsKind.Retirement ? new(NewsKind.Retirement) : null; // As in Added, which doesn't get this one.
        });
        return isHeld;
    }

    internal static void Added(DataEmail? email)
    {
        if (_sending is not { } now || _read is not { } read || email == null || !GameEvents.IsCareerOpen) return;
        Ui.Safely("an email with news", () =>
        {
            // The same functions can send other emails too.
            if ((email.Author.Type == EmailAuthorType.News) == (now.Kind is NewsKind.Sale or NewsKind.Signing)) return;
            if (now.Kind == NewsKind.Rumour)
            {
                if (Named(email) is not { } found) return;
                now = found;
            }
            else if (now.Kind == NewsKind.Retirement)
            {
                _sending = new(NewsKind.Retirement);
                if (now.Player == null) return;
            }
            else _sending = null;
            // The game names the main team even for someone from the academy.
            if (now.Kind == NewsKind.Sale && now.Player is { } sold && DataTeam.IsOwnedByUser(sold.TeamId)) now = now with { Team = SignedPatch.Team(sold.TeamId) };

            var offers = now.Offer != null ? new List<ContractOffer> { now.Offer } : now.Kind == NewsKind.Transfers ? email.Content?.TryCast<TransferNewsContent>()?.OffersData.Snapshot() : null;
            var news = new NewsEmail(now.Kind, email) { Player = now.Player, Team = now.Team, Other = now.Other, Newcomer = now.Newcomer, Offers = offers ?? new(), IsLoan = now.IsLoan };
            if (read(news) is { } rest) GameEvents.NextFrame("an email with news", rest);
        });
    }

    /// <summary>
    /// The game writes rumours in the middle of a long function, and only a function with a return value that is hard to hook knows about whom.
    /// But it puts the player's nick and the club's name in the text. Null if that could mean more than one.
    /// </summary>
    private static Sending? Named(DataEmail email)
    {
        var text = $"{email.Subject}\n{email.BodyBeforeContent}";
        var players = Longest(GlobalValues.DataTeam.GetAllPlayersAndAcademy().Snapshot().Select(p => (p, p.Nick)));
        var teams = Longest(DataTeams.ERSTable().Snapshot().Where(t => !DataTeam.IsOwnedByUser(t)).Select(t => (t, t.Name)));
        return players.Count == 1 && teams.Count == 1 ? new(NewsKind.Rumour, players[0], SignedPatch.Team(players[0].TeamId), teams[0]) : null;

        // One name can be a part of another.
        List<T> Longest<T>(IEnumerable<(T Who, string? Name)> all)
        {
            var found = all.Where(a => !string.IsNullOrWhiteSpace(a.Name) && Has(text, a.Name)).ToList();
            return found.Where(f => !found.Any(o => o.Name!.Length > f.Name!.Length && Has(o.Name, f.Name))).Select(f => f.Who).ToList();
        }
    }

    /// <summary>Whether the name is there as words of its own.</summary>
    private static bool Has(string text, string name)
    {
        for (var at = text.IndexOf(name, StringComparison.Ordinal); at >= 0; at = text.IndexOf(name, at + 1, StringComparison.Ordinal))
            if ((at == 0 || !char.IsLetterOrDigit(text[at - 1])) && (at + name.Length == text.Length || !char.IsLetterOrDigit(text[at + name.Length]))) return true;
        return false;
    }
}

[HarmonyPatch(typeof(DataEmails), nameof(DataEmails.Add))]
internal static class EmailAddedPatch
{
    /// <param name="__state">Whether the email is held back.</param>
    private static bool Prefix(DataEmail? email, out bool __state)
    {
        __state = NewsEmails.Holds(email);
        return !__state;
    }

    private static void Postfix(DataEmail? email, bool __state)
    {
        if (!__state) NewsEmails.Added(email);
    }
}

// Each of these only remembers what the game is sending, for as long as its function runs. The game's function runs in any case.

/// <summary>By now the new player has the place in the line-up.</summary>
[HarmonyPatch(typeof(AiAcquisitionPasses), nameof(AiAcquisitionPasses.SendBenchAndListEmail))]
internal static class BenchedNewsPatch
{
    private static void Prefix(DataTeam? team, DataPlayer? listedPlayer, DataPlayer? newSigning, out NewsEmails.Sending? __state) => __state = NewsEmails.Begin(new(NewsKind.Benched, listedPlayer, team, Newcomer: newSigning));
    private static void Finalizer(NewsEmails.Sending? __state) => NewsEmails.End(__state);
}

[HarmonyPatch(typeof(TransferEmailComposer), nameof(TransferEmailComposer.SendRenewalDeclineEmail))]
internal static class NotRenewedNewsPatch
{
    private static void Prefix(DataPlayer? player, DataTeam? team, out NewsEmails.Sending? __state) => __state = NewsEmails.Begin(new(NewsKind.NotRenewed, player, team));
    private static void Finalizer(NewsEmails.Sending? __state) => NewsEmails.End(__state);
}

[HarmonyPatch(typeof(AiEventReactionPasses), nameof(AiEventReactionPasses.AIYoungTalentScoutingPass))]
internal static class RumourNewsPatch
{
    private static void Prefix(out NewsEmails.Sending? __state) => __state = NewsEmails.Begin(new(NewsKind.Rumour));
    private static void Finalizer(NewsEmails.Sending? __state) => NewsEmails.End(__state);
}

[HarmonyPatch(typeof(TransferEmailComposer), nameof(TransferEmailComposer.CreateDailyTransferNewsEmail))]
internal static class TransfersNewsPatch
{
    private static void Prefix(out NewsEmails.Sending? __state) => __state = NewsEmails.Begin(new(NewsKind.Transfers));
    private static void Finalizer(NewsEmails.Sending? __state) => NewsEmails.End(__state);
}

[HarmonyPatch(typeof(UserEventEngine), nameof(UserEventEngine.CheckRetirementAnnouncements))]
internal static class RetirementNewsPatch
{
    private static void Prefix(out NewsEmails.Sending? __state) => __state = NewsEmails.Begin(new(NewsKind.Retirement));
    private static void Finalizer(NewsEmails.Sending? __state) => NewsEmails.End(__state);
}

[HarmonyPatch(typeof(UserEventEngine), nameof(UserEventEngine.IsRetirementNewsworthy))]
internal static class NewsworthyPatch
{
    private static void Postfix(DataPlayer? dp, DataTeam? team, bool __result) => NewsEmails.Announces(dp, team, __result);
}

/// <summary>The player only leaves a little later.</summary>
[HarmonyPatch(typeof(TransferEmailComposer), nameof(TransferEmailComposer.SendTransferAgreedEmail))]
internal static class SaleNewsPatch
{
    private static void Prefix(DataPlayer? player, DataTeam? buyerTeam, DataTeam? sellerTeam, bool isLoan, out NewsEmails.Sending? __state) =>
        __state = NewsEmails.Begin(new(NewsKind.Sale, player, sellerTeam, buyerTeam, IsLoan: isLoan));
    private static void Finalizer(NewsEmails.Sending? __state) => NewsEmails.End(__state);
}

/// <summary>By now the player is in the team.</summary>
[HarmonyPatch(typeof(ContractEngine), nameof(ContractEngine.SendPlayerTransferConfirmationEmail))]
internal static class SigningNewsPatch
{
    private static void Prefix(ContractOffer? transferOffer, out NewsEmails.Sending? __state) => __state = NewsEmails.Begin(new(NewsKind.Signing, Offer: transferOffer));
    private static void Finalizer(NewsEmails.Sending? __state) => NewsEmails.End(__state);
}

[HarmonyPatch(typeof(AiListingPasses), nameof(AiListingPasses.AISeasonEndClearoutSpikePass))]
internal static class SeasonEndNewsPatch
{
    private static void Prefix(out NewsEmails.Sending? __state) => __state = NewsEmails.Begin(new(NewsKind.SeasonEnd));
    private static void Finalizer(NewsEmails.Sending? __state) => NewsEmails.End(__state);
}
