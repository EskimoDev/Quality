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
    private static readonly Rules<Func<ChatQuestion, ChatReply>> Registered = new("chat", Mark("chats"));

    /// <summary>Adds a rule. The first rule that does not return Leave decides, including for follow-up questions.</summary>
    public static void Register(string modId, Func<ChatQuestion, ChatReply> rule) => Registered.Add(modId, rule);

    private static (ChatReply Reply, string Mod) Ask(ChatQuestion question) => Registered.First(rule => rule(question), ChatReply.Leave);

    /// <summary>The question of every open chat that can be answered, as your rule gets it.</summary>
    public static IEnumerable<ChatQuestion> Waiting => DataTalks.Talks.Snapshot()
        .Where(talk => talk is { IsEnd: false } && DataTalks.CanBeAnswered(talk))
        .Select(talk => QuestionIn(talk, out _)).OfType<ChatQuestion>();

    private static ChatQuestion? QuestionIn(DataTalk talk, out TalkMessage last)
    {
        last = null!;
        if (talk.Messages is not { Count: > 0 } messages) return null;
        last = messages[messages.Count - 1];
        return last?.Message == null ? null : new ChatQuestion(last.Message.Subject, talk.User, last.DynamicValue);
    }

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
        if (QuestionIn(talk, out var last) is not { } asked) return null;
        var (reply, mod) = Ask(asked);
        if (reply == ChatReply.Leave) return null;
        var subject = asked.Subject;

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

        var page = ContractForm.Current;
        talk.IsEnd = true; // Applies the outcome, including morale, bookings and changes to contracts.
        openedOffer = OfferIsOpen(page);
        var subject = plan.Steps[0].Subject;
        var name = Skips.NameOf(talk.User);
        var note = subject switch
        {
            DialogSubject.user_sick => T($"Acknowledged illness reported by {name}"),
            DialogSubject.user_injured => T($"Acknowledged injury reported by {name}"),
            DialogSubject.treatment_of_the_injured => plan.Reply switch
            {
                ChatReply.Yes => T($"Physio {name}: Let them recover"), ChatReply.No => T($"Physio {name}: Keep playing"), _ => T($"Physio {name}: Assess first"),
            },
            _ => plan.Reply switch
            {
                ChatReply.Yes => T($"Said yes to {name}: {NameOf(subject)}"), ChatReply.No => T($"Said no to {name}: {NameOf(subject)}"), _ => T($"Said maybe to {name}: {NameOf(subject)}"),
            },
        };
        Skips.Note(plan.Mod, note);
        return true;
    }

    /// <summary>What a chat is about. The game has no words for these, so they are its own names for them.</summary>
    private static string NameOf(DialogSubject subject) => T(Skips.Plain(subject.ToString()));

    // The ones a rule is likely to answer, so that they are in the language files.
    // Translators: what a chat was about, as in "Said yes to Nick: five star hotel"
    private static readonly string[] Subjects =
    {
        Mark("contract renewal"), Mark("contract renewal newcomer"), Mark("psychological help"), Mark("mainsquad not full"), Mark("players not active"),
        Mark("player complaints about office"), Mark("transfer request bad streak"), Mark("transfer request prestige decline"),
        Mark("transfer request morale collapse"), Mark("transfer request ambition mismatch"), Mark("transfer request low loyalty"), Mark("vacation"),
        Mark("wage demand"), Mark("business class tickets"), Mark("five star hotel"), Mark("training stopped due to event"), Mark("photoshoot"),
        Mark("charity stream"), Mark("social media promotion"), Mark("technical training of the team"), Mark("psychology training of the team"),
        Mark("physio training of the team"), Mark("sponsors needed"), Mark("sponsors better"), Mark("increase the transfer budget"),
        Mark("purchasing new peripherals"), Mark("bench sitting"), Mark("fire sale news"), Mark("form surge interest"), Mark("contract expiry interest"),
    };

    /// <param name="page">The contract form that was behind a page before the answer.</param>
    private static bool OfferIsOpen(ContractForm? page)
    {
        var popups = PopupCreator.Instance;
        if (popups == null) return false;
        // The form behind a mod's page is switched on too, but no chat opened it.
        return OfferWindow.Current == null && IsShowing(popups._popupTransferOffer)
            || (page == null || ContractForm.Current != page) && IsShowing(popups._popupContractOffer);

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
