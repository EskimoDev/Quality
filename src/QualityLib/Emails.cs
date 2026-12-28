using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace QualityLib;

public enum EmailReply
{
    /// <summary>Leave the email for the player.</summary>
    Leave,
    /// <summary>Press the email's confirm button (the green one).</summary>
    Confirm,
    /// <summary>Press the email's other button.</summary>
    Cancel,
}

/// <summary>
/// Presses the buttons on emails that hold up the day, when the player presses Continue or skip.
/// Check the type of email.Content to know what you are answering. If a button opens a window, the day still stops there.
/// Rules are asked often, so they must only decide, never change anything. For tournament invitations use Invitations, and for transfers and contracts use Offers.
/// </summary>
public static class Emails
{
    private static readonly Rules<Func<DataEmail, EmailReply>> Registered = new("email", Mark("emails"));

    /// <summary>Adds a rule. The first rule that does not return Leave decides.</summary>
    public static void Register(string modId, Func<DataEmail, EmailReply> rule) => Registered.Add(modId, rule);

    internal static void Settle()
    {
        // Copied first: some buttons add a new email to the same list.
        foreach (var email in DataEmails.Emails.Snapshot())
        {
            if (!IsWaiting(email)) continue;
            var (reply, mod) = Decide(email);
            if (reply == EmailReply.Leave) continue;
            var fine = email.Content.TryCast<LawsuitEmailContent>()?.LawsuitData?.FineAmount;
            if (reply == EmailReply.Confirm) email.Content.Actions.Confirm();
            else email.Content.Actions.Cancel();
            Skips.Note(mod, fine is { } claim ? reply == EmailReply.Confirm ? T($"Went to court over a claim of ${claim:N0}") : T($"Settled a claim of ${claim:N0} for half")
                : reply == EmailReply.Confirm ? T($"Confirmed: {Skips.Plain(email.Subject)}") : T($"Declined: {Skips.Plain(email.Subject)}"));
        }
    }

    internal static bool AreWaiting => DataEmails.Emails.Snapshot().Any(e => e is { IsActive: true });

    internal static bool AllHaveReplies()
    {
        foreach (var email in DataEmails.Emails.Snapshot())
            if (IsWaiting(email) && !Invitations.HasReply(email) && !Offers.HasReply(email) && Decide(email).Reply == EmailReply.Leave) return false;
        return true;
    }

    private static bool IsWaiting(DataEmail? email) => email is { IsActive: true, Content: not null };

    private static (EmailReply Reply, string Mod) Decide(DataEmail email)
    {
        var answer = Registered.First(rule => rule(email), EmailReply.Leave);
        if (answer.Answer == EmailReply.Leave) return answer;
        var actions = email.Content.Actions;
        var button = answer.Answer == EmailReply.Confirm ? actions?.GetConfirmState() : actions?.GetCancelState();
        return button is { Visible: true, Interactable: true } ? answer : (EmailReply.Leave, "");
    }

    /// <summary>
    /// Puts an email in the inbox. It doesn't hold up the day, and it stays readable without your mod. Name people and teams with
    /// <see cref="Link(DataUser)"/>, so the player can click them.
    /// </summary>
    /// <param name="from">Who sends it. Get one from the game's EmailAuthorFactory, or leave it out for the club's board.</param>
    public static DataEmail Send(string subject, string body, EmailAuthor? from = null)
    {
        var email = Write(subject, body, from);
        DataEmails.Add(email);
        return email;
    }

    internal static DataEmail Write(string subject, string body, EmailAuthor? from) =>
        new(from ?? EmailAuthorFactory.CreateBoardOfDirectorsAuthor(GlobalValues.DataTeam), true, null)
        {
            Subject = subject, Greetings = "", BodyBeforeContent = body, BodyAfterContent = "", Closing = "", IsActive = false, IsRead = false,
        };

    /// <summary>Opens an email as a click on its row does, on the new Mail page and on the game's own. Does nothing while a day is passing.</summary>
    public static void Open(DataEmail email)
    {
        if (CalendarController.Instance is { IsDayInProgress: true }) return; // The day may be adding emails right now.
        if (GamePages.Current == "inbox" || GamePages.Open("inbox")) MainWindows._instance._currentWindow?.TryCast<InboxWindow>()?.ClickEmail(email);
    }

    /// <summary>A name the player can click in an email.</summary>
    public static string Link(DataUser person) => LinkFormatter.Format(person, default);

    /// <inheritdoc cref="Link(DataUser)"/>
    public static string Link(DataTeam team) => LinkFormatter.Format(team, default);

    /// <summary>Deletes emails, but never one that is still waiting for an answer. Returns how many.</summary>
    public static int Delete(Func<DataEmail, bool> which)
    {
        var gone = DataEmails.Emails.Snapshot().Where(e => e is { IsActive: false } && which(e)).ToList();
        // The game redraws the inbox for every email it deletes, so only the last one goes that way.
        foreach (var email in gone.SkipLast(1)) DataEmails.Emails.Remove(email);
        if (gone.Count > 0) DataEmails.Delete(gone[^1]);
        return gone.Count;
    }
}

/// <summary>The game sends an email about every day's transfers.</summary>
public static class TransferNews
{
    /// <summary>How many days of transfers go in one email. 1 is the game's own way, and 0 stops them.</summary>
    public static int Days
    {
        get => _days;
        set
        {
            if (value != 1) Plugin.Need(Mark("transfer news once a week"), typeof(TransferNewsPatch));
            _days = value;
        }
    }
    private static int _days = 1;

    /// <summary>
    /// Which deals the game's email may have. Asked on the day they are agreed, away from the main thread, so only read from the game. Without any
    /// left there is no email. Null keeps them all.
    /// </summary>
    public static Func<ContractOffer, bool>? Keep
    {
        get => _keep;
        set
        {
            if (value != null) Plugin.Need(Mark("transfer news about chosen clubs"), typeof(TransferNewsPatch));
            _keep = value;
        }
    }
    private static Func<ContractOffer, bool>? _keep;

    // While the game is given the shorter list.
    [ThreadStatic] private static bool _isCut;

    /// <summary>Has the game send its email with only the deals to keep. True if it is done with, false if there is nothing to leave out.</summary>
    internal static bool Cut(Il2CppSystem.Collections.Generic.List<ContractOffer> offers)
    {
        if (_sending || _isCut || _keep is not { } keep || !GameEvents.IsCareerOpen) return false;
        var all = offers.Snapshot();
        // The game goes on to use its own list, so that one stays as it is.
        var kept = new Il2CppSystem.Collections.Generic.List<ContractOffer>();
        foreach (var offer in all) if (offer == null || keep(offer)) kept.Add(offer);
        if (kept.Count == all.Count) return false;
        if (kept.Count == 0) return true;
        _isCut = true;
        try { Ui.Safely("the shorter transfer news", () => TransferEmailComposer.CreateDailyTransferNewsEmail(kept)); }
        finally { _isCut = false; }
        return true;
    }

    public sealed class Kept
    {
        public DateTime Since;
        public List<string> Offers = new();
    }

    // The game writes the news on the thread that works out the transfers.
    private static readonly ConcurrentQueue<string> Heard = new();
    private static bool _sending;

    static TransferNews() => DayAdvance.After(Plugin.Id, SendWhenDue);

    /// <summary>Takes the day's news. True if the game shouldn't send it.</summary>
    internal static bool Take(Il2CppSystem.Collections.Generic.List<ContractOffer> offers)
    {
        if (_sending || _days == 1) return false;
        foreach (var offer in offers.Snapshot())
        {
            // The game only reports deals of the best 100 teams and the player's own. Asked here for each deal, as there will be many more in one email.
            var teams = new[] { offer.TeamInput, offer.TeamOutput }.Where(id => !string.IsNullOrEmpty(id)).Select(id => DataTeams.Get(id)).Where(t => t != null).ToList();
            if (teams.Any(t => DataTeam.IsOwnedByUser(t.Id) || DataTeams.GetERSPlace(t) <= TransferEmailComposer.NewsWorldRankCutoff)) Heard.Enqueue(offer.Id);
        }
        return true;
    }

    private static void SendWhenDue()
    {
        var kept = LibraryData.Now.TransferNews;
        while (Heard.TryDequeue(out var id)) kept.Offers.Add(id);
        var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
        if (kept.Since == default || kept.Since > today) kept.Since = today;
        if (_days == 0) kept.Offers.Clear();
        if (_days < 1 || kept.Offers.Count == 0 || (today - kept.Since).Days < _days) return;

        var offers = new Il2CppSystem.Collections.Generic.List<ContractOffer>();
        foreach (var offer in DataOffers.ContractTransfers.Snapshot()) if (kept.Offers.Contains(offer.Id)) offers.Add(offer);
        (kept.Since, kept.Offers) = (today, new());
        if (offers.Count == 0) return;
        _sending = true;
        try { TransferEmailComposer.CreateDailyTransferNewsEmail(offers); }
        finally { _sending = false; }
    }
}

[HarmonyPatch(typeof(TransferEmailComposer), nameof(TransferEmailComposer.CreateDailyTransferNewsEmail))]
internal static class TransferNewsPatch
{
    private static bool Prefix(Il2CppSystem.Collections.Generic.List<ContractOffer>? offers)
    {
        try { return offers == null || !TransferNews.Cut(offers) && !TransferNews.Take(offers); }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Could not shorten the transfer news or keep it for later: {e}");
            return true;
        }
    }
}
