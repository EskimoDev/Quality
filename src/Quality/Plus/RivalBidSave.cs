using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using QualityLib;

namespace Quality;

// Like club plans, a contest needs to follow the game save even when the other file is older.
internal static class ContractNote
{
    internal static void Write<T>(ref DataTransaction? note, string tag, string title, T copy)
    {
        var text = $"{title}{tag}{Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(copy))}]</size>";
        if (note != null) note.Description = text;
        else
        {
            var books = DataFinances.Club.Transactions;
            books.Add(note = new DataTransaction(0, FinanceType.TRANSFER, BudgetType.TRANSFER, text, books));
        }
    }

    internal static T? Read<T>(out DataTransaction? note, string tag) where T : class
    {
        note = DataFinances.Club.Transactions.Snapshot().LastOrDefault(t => t.Amount == 0 && t.Description?.Contains(tag, StringComparison.Ordinal) == true);
        if (note == null) return null;
        var text = note.Description;
        var start = text.LastIndexOf(tag, StringComparison.Ordinal) + tag.Length;
        var bytes = Convert.FromBase64String(text[start..text.IndexOf(']', start)]);
        return JsonSerializer.Deserialize<T>(bytes) ?? throw new JsonException("Missing contract data.");
    }
}

internal static partial class RivalBids
{
    internal const string Key = "RivalBids";
    private const string Note = "<size=0>[QP:rivals:1:";
    private static DataTransaction? _note;
    private static Book _book = new();

    private sealed class Book
    {
        public Dictionary<string, DateTime> Starts { get; set; } = new();
        public Contest? Live { get; set; }
        public PlusClauses.Renewal? Returned { get; set; }
    }

    private static void Record()
    {
        ContractNote.Write(ref _note, Note, T(Name), _book);
        PlusContracts.Extras[Key] = JsonSerializer.SerializeToElement(_book);
    }

    /// <summary>A contest ends without a letter when you leave the club, and the move itself takes your offer back. The waits start again, like those for clauses.</summary>
    internal static void ChangeClub()
    {
        _book = new();
        _note = null;
        _stop = null;
        PlusContracts.Extras.Remove(Key);
    }

    internal static void Open()
    {
        _book = new();
        _stop = null;
        PlusContracts.Extras.Remove(Key);
        try
        {
            if (ContractNote.Read<Book>(out _note, Note) is not { } book) return;
            _book = book;
            PlusContracts.Extras[Key] = JsonSerializer.SerializeToElement(book);
            // The native offer and its answer always take precedence. Never create a missing talk or repeat a booking.
            if (book.Returned is { } old && DataOffers.ContractOffers.Snapshot().Find(o => o.Id == old.Id && o._isActiveNegolations) is { } returned)
                PlusContracts.KeepOffer(returned, old.Terms, old.Id);
            if (book.Live is not { } bid) return;
            if (Original(bid) is not { } sent || Today > bid.Until)
            {
                book.Live = null;
                Record();
                return;
            }
            PlusContracts.KeepOffer(sent, bid.Answer.Terms, sent.Id);
            if (!Switch.Value || bid.Club != GlobalValues.TeamId) Rest();
            else if (!bid.Final && bid.Letter != 0 && Letter(bid) is { } mail && MailPage.GroupOf(mail) != MailGroup.ToAnswer)
            {
                EmailCards.Attach(mail, Plugin.Id, Key, bid.Id);
                bid.Letter = mail.Date.Ticks;
                Record();
            }
        }
        catch (Exception e)
        {
            _book = new();
            _note = null; // The next contest gets an entry of its own, and this one stays as it is.
            Plugin.Logger.LogError($"Could not restore rival bids. The game will answer the offer. {e}");
        }
    }
}
