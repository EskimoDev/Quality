using System;
using System.Collections.Generic;
using System.Linq;

namespace QualityLib;

public enum ChatReply
{
    /// <summary>Leave the chat for the player.</summary>
    Leave,
    Yes,
    No,
    /// <summary>The non-committal answer, where the chat has one.</summary>
    Maybe,
}

/// <summary>A question a staff member or player is waiting to have answered.</summary>
public readonly struct ChatQuestion
{
    internal ChatQuestion(DialogSubject subject, DataUser? author, string? about)
    {
        Subject = subject;
        Author = author;
        About = about ?? "";
    }

    public DialogSubject Subject { get; }
    public DataUser? Author { get; }
    /// <summary>What the chat is about, usually the id of a player or team. Often empty.</summary>
    public string About { get; }

    public bool IsFrom(StaffRole role) => Author?.TryCast<DataStaff>()?.Role == role;
}

/// <summary>
/// Answers chats when the player presses Continue or skip. Continue stays usable while every waiting chat has an answer.
/// Rules are asked often, so they must only decide, never change anything.
/// </summary>
public static class Chats
{
    private const int MaxChats = 50, MaxSteps = 40;
    private static readonly Rules<Func<ChatQuestion, ChatReply>> Registered = new("chat", "chats");

    /// <summary>Adds a rule. The first rule that does not return Leave decides, including for follow-up questions.</summary>
    public static void Register(string modId, Func<ChatQuestion, ChatReply> rule) => Registered.Add(modId, rule);

    private static (ChatReply Reply, string Mod) Ask(ChatQuestion question) => Registered.First(rule => rule(question), ChatReply.Leave);

    /// <summary>Answers every chat that has a rule. Returns true if an answer opened an offer the player has to fill in.</summary>
    internal static bool Settle()
    {
        var engine = TalkEventEngine.Instance;
        if (engine == null) return false;

        for (var i = 0; i < MaxChats; i++)
        {
            var stillOpen = false;
            foreach (var talk in DataTalks.Talks.Snapshot())
            {
                if (talk == null || talk.IsEnd) continue;
                if (DataTalks.CanBeAnswered(talk) && Answer(engine, talk, out var openedOffer))
                {
                    if (openedOffer) return true;
                    continue;
                }
                stillOpen = true;
            }

            // Queued chats only open once no chat is waiting, and one at a time, exactly as the game does it.
            if (stillOpen || !NextQueuedHasReply()) return false;
            var before = DataTalks.Pools.Count;
            engine.CreateDialogsByPool();
            if (DataTalks.Pools.Count >= before) return false;
        }
        return false;
    }

    internal static bool AreWaiting => DataTalks.Pools?.Count > 0 || DataTalks.Talks.Snapshot().Any(t => t is { IsEnd: false });

    internal static bool AllHaveReplies()
    {
        foreach (var talk in DataTalks.Talks.Snapshot())
        {
            if (talk == null || talk.IsEnd) continue;
            if (Plan(talk) == null) return false;
        }
        return true;
    }

    private static bool NextQueuedHasReply()
    {
        var pools = DataTalks.Pools;
        if (pools == null || pools.Count == 0) return false;
        var next = pools[0];
        var dialog = DataChatDialogs.ReturnChatDialogById(next.IdDialog);
        return dialog != null && Ask(new(dialog.Subject, next.User, next.DynamicValue)).Reply != ChatReply.Leave;
    }

    // Look through the follow-ups first. Never agree to something we can't finish, such as a vacation.
    private static (List<ChatMessage> Steps, ChatReply Reply, string Mod)? Plan(DataTalk talk)
    {
        if (talk.Messages is not { Count: > 0 } messages) return null;
        var last = messages[messages.Count - 1];
        if (last.Message == null) return null;
        var subject = last.Message.Subject;
        var (reply, mod) = Ask(new(subject, talk.User, last.DynamicValue));
        if (reply == ChatReply.Leave) return null;

        var type = reply switch
        {
            ChatReply.Yes => TypeMessage.ANSWER_POSITIVE,
            ChatReply.No => TypeMessage.ANSWER_NEGATIVE,
            _ => TypeMessage.ANSWER_NEUTRAL,
        };
        var steps = new List<ChatMessage>();
        var message = last.Message;
        while (steps.Count < MaxSteps && message.Subject == subject)
        {
            if (message.Type != TypeMessage.QUESTION)
            {
                if (message.NextMessagesId is not { Count: > 0 } next) return null;
                message = DataChatDialogs.ReturnMessageById(last.IdDialog, next[0]);
                if (message == null) return null;
                steps.Add(message);
                continue;
            }

            // AnswersOffered reads the dialog id and message, and filters out unavailable replies.
            var question = steps.Count == 0 ? last : new TalkMessage { IdDialog = last.IdDialog, Message = message };
            var answers = TalkContent.AnswersOffered(question, talk.User);
            var answer = Pick(answers, type);
            if (answer == null && steps.Count > 0 && subject == DialogSubject.treatment_of_the_injured && answers?.Count == 1)
                answer = answers[0];
            if (answer == null || answer.Subject != subject) return null;
            steps.Add(answer);
            if (answer.IsLastMessage()) return (steps, reply, mod);
            message = answer;
        }
        return null;
    }

    private static bool Answer(TalkEventEngine engine, DataTalk talk, out bool openedOffer)
    {
        openedOffer = false;
        if (Plan(talk) is not { } plan) return false;
        var messages = talk.Messages;
        foreach (var step in plan.Steps)
        {
            var count = messages.Count;
            var last = messages[count - 1];
            if (last.Message.Type == TypeMessage.QUESTION) last.IsRead = true;
            engine.CreateMessage(talk, last.IdDialog, step.Id);
            if (messages.Count != count + 1 || messages[count].Message.Id != step.Id) return false;
        }

        talk.IsEnd = true; // Applies the outcome, including morale, bookings and changes to contracts.
        openedOffer = OfferIsOpen();
        var subject = plan.Steps[0].Subject;
        var name = Skips.NameOf(talk.User);
        var note = subject switch
        {
            DialogSubject.user_sick => $"Acknowledged illness reported by {name}",
            DialogSubject.user_injured => $"Acknowledged injury reported by {name}",
            DialogSubject.treatment_of_the_injured => $"Physio {name}: " + (plan.Reply switch
            {
                ChatReply.Yes => "Let them recover", ChatReply.No => "Keep playing", _ => "Assess first",
            }),
            _ => $"Said {plan.Reply.ToString().ToLowerInvariant()} to {name}: {Skips.Plain(subject.ToString())}",
        };
        Skips.Note(plan.Mod, note);
        return true;
    }

    private static bool OfferIsOpen()
    {
        var popups = PopupCreator.Instance;
        if (popups == null) return false;
        return IsShowing(popups._popupTransferOffer) || IsShowing(popups._popupContractOffer);

        static bool IsShowing(UnityEngine.Component popup) => popup != null && popup.gameObject.activeInHierarchy;
    }

    private static ChatMessage? Pick(Il2CppSystem.Collections.Generic.List<ChatMessage> answers, TypeMessage type)
    {
        if (answers == null) return null;
        for (var i = 0; i < answers.Count; i++)
            if (answers[i].Type == type) return answers[i];
        return null;
    }
}

public static class GameLists
{
    /// <summary>Copies a game list, so it is safe to loop over while the game changes it.</summary>
    public static List<T> Snapshot<T>(this Il2CppSystem.Collections.Generic.List<T>? source)
    {
        var copy = new List<T>();
        if (source != null)
            for (var i = 0; i < source.Count; i++) copy.Add(source[i]);
        return copy;
    }
}
