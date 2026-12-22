using System;
using System.Linq;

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
    private static readonly Rules<Func<DataEmail, EmailReply>> Registered = new("email");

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
            Skips.Note(mod, fine is { } claim ? reply == EmailReply.Confirm ? $"Went to court over a claim of ${claim:N0}" : $"Settled a claim of ${claim:N0} for half"
                : $"{(reply == EmailReply.Confirm ? "Confirmed" : "Declined")}: {Skips.Plain(email.Subject)}");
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
}
