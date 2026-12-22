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
    private static readonly Rules<Func<ChatQuestion, ChatReply>> Registered = new("chat");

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
            var count = talk.Messages?.Count ?? 0;
            if (count == 0) return false;
            var last = talk.Messages![count - 1];
            if (last.Message == null || Ask(new(last.Message.Subject, talk.User, last.DynamicValue)).Reply == ChatReply.Leave) return false;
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

    /// <summary>Plays a chat to its end the way the chat window does. Returns false, leaving it open, if the player should decide.</summary>
    private static bool Answer(TalkEventEngine engine, DataTalk talk, out bool openedOffer)
    {
        openedOffer = false;
        for (var step = 0; step < MaxSteps && !talk.IsEnd; step++)
        {
            var messages = talk.Messages;
            if (messages == null || messages.Count == 0) return false;
            var count = messages.Count;
            var last = messages[count - 1];
            var message = last.Message;
            if (message == null) return false;

            var (reply, mod) = Ask(new(message.Subject, talk.User, last.DynamicValue));
            if (reply == ChatReply.Leave) return false;

            if (message.Type != TypeMessage.QUESTION)
            {
                // The author's follow-up, such as "Last check - should I proceed?".
                if (message.NextMessagesId == null || message.NextMessagesId.Count == 0) return false;
                engine.CreateMessage(talk, last.IdDialog, message.NextMessagesId[0]);
                if (messages.Count == count) return false;
                continue;
            }

            var answer = Pick(TalkContent.AnswersOffered(last, talk.User), reply switch
            {
                ChatReply.Yes => TypeMessage.ANSWER_POSITIVE,
                ChatReply.No => TypeMessage.ANSWER_NEGATIVE,
                _ => TypeMessage.ANSWER_NEUTRAL,
            });
            if (answer == null) return false;

            last.IsRead = true;
            engine.CreateMessage(talk, last.IdDialog, answer.Id);
            if (messages.Count == count) return false;
            if (!answer.IsLastMessage()) continue;

            talk.IsEnd = true; // Also applies the outcome: booking, morale, or opening the offer.
            openedOffer = OfferIsOpen();
            Skips.Note(mod, $"Said {reply.ToString().ToLowerInvariant()} to {Skips.NameOf(talk.User)}: {Skips.Plain(message.Subject.ToString())}");
        }
        return talk.IsEnd;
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
