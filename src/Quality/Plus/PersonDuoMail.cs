using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

/// <summary>The letters of two friends. The game saves only a plain sentence, and the card draws the rest, so Hide works at once.</summary>
internal static partial class PersonCharacter
{
    private const string DuoCard = "person-duo", WishKey = "wish-", OpenKey = "open-", EndKey = "end-", JoinKey = "join-";

    private static void AttachDuoMail()
    {
        EmailCards.Register(Plugin.Id, DuoCard, DrawDuo);
        // A skip stops for them together with the other letters of players, see AttachMail.
        EmailCards.RegisterQuestion(Plugin.Id, DuoCard, card => { lock (Gate) return Questions().OfType<Parting>().Any(p => WishKey + p.Id == card.Data && Matches(card.Email, p)); });
    }

    private static IEnumerable<Question> DuoQuestions() => (Current?.Sections?.Duos?.Partings ?? new()).Where(IsOpen).ToList();

    private static bool AreShown(string one, string other) => Visible(one) && Visible(other) && DataPlayers.Get(one) != null && DataPlayers.Get(other) != null;
    private static bool IsShown(Parting row) => AreShown(row.Stays, row.Left);
    private static string ClubName(string id) => id == "" ? "" : DataTeams.Get(id)?.Name ?? "";

    // The player writes, as in the other letters about a player. If one of the pair is hidden as it is sent, the board does and nobody is named.
    private static long PostDuo(DataPlayer? from, string data, string subject, string body) =>
        EmailCards.Send(Plugin.Id, DuoCard, data, subject, body, from == null ? null : EmailAuthorFactory.Create(from)).Date.Ticks;

    private static string Nick(string id) => DataPlayers.Get(id)?.Nick ?? "";

    /// <summary>For a letter that asks something. Our file can be one save behind the game's on the same day, and then the letter of this morning is used again.</summary>
    private static long PostOnce(DataPlayer? from, string data, string subject, string body) => Reuse(data, subject) ?? PostDuo(from, data, subject, body);

    private static long? Reuse(string data, string subject)
    {
        var duos = Current!.Sections!.Duos!;
        if (DataEmails.Emails.Snapshot().LastOrDefault(e => e != null && e.Subject == subject && DayNumber(e.Date) == Today
                && !duos.Partings.Exists(p => p.SentTicks == e.Date.Ticks) && !duos.Joins.Exists(j => j.SentTicks == e.Date.Ticks)
                && !duos.Benched.Exists(b => b.SentTicks == e.Date.Ticks)) is not { } mail) return null;
        EmailCards.Attach(mail, Plugin.Id, DuoCard, data);
        return mail.Date.Ticks;
    }

    private static string WishSubject(Parting row, int until) => IsShown(row) ? T($"{Nick(row.Stays)}: I'd like to follow {Nick(row.Left)}")
        : T($"A player wants to follow a friend: answer by {Date(until):d MMMM yyyy}");

    /// <summary>For a letter of this morning that the game's save has an answer to already.</summary>
    private static void FindWish(Parting row)
    {
        (row.Subject, row.Sent) = (WishSubject(row, Today + DuoDays), Today);
        row.SentTicks = Reuse(WishKey + row.Id, row.Subject) ?? 0;
    }

    private static void WriteWish(Parting row)
    {
        row.Subject = WishSubject(row, row.Until);
        (row.Sent, row.SentTicks) = (Today, 0); // The game counts the new one before Send returns.
        row.SentTicks = PostOnce(IsShown(row) ? DataPlayers.Get(row.Stays) : null, WishKey + row.Id, row.Subject, T($"There is something to settle by {Date(row.Until):d MMMM yyyy}."));
        row.Stop = true;
    }

    private static void WriteOpen(Parting row) => PostDuo(IsShown(row) ? DataPlayers.Get(row.Stays) : null, OpenKey + row.Id,
        IsShown(row) ? T($"{ClubName(row.Club)} may now buy {Nick(row.Stays)}") : T("The 26 weeks for a player are over"), T("There is news about your answer."));

    private static void WriteEnd(Parting row) => PostDuo(IsShown(row) ? DataPlayers.Get(row.Stays) : null, EndKey + row.Id,
        !IsShown(row) ? row.Sold ? T("A player follows a friend") : T("A player stays")
        : row.Sold ? T($"{Nick(row.Stays)} follows {Nick(row.Left)}") : T($"{Nick(row.Stays)} stays"), T("There is news about your answer."));

    private static void WriteJoin(Joining row) => row.SentTicks = PostOnce(AreShown(row.Mine, row.Friend) ? DataPlayers.Get(row.Friend) : null, $"{JoinKey}{row.Mine}|{row.Friend}",
        AreShown(row.Mine, row.Friend) ? T($"{Nick(row.Friend)}: I'd like to join {Nick(row.Mine)}") : T($"A player would like to join a friend: until {Date(row.Until):d MMMM yyyy}"),
        T($"There is something to settle by {Date(row.Until):d MMMM yyyy}."));

    /// <summary>The answers are on the card, so a letter that was deleted is sent again.</summary>
    private static void OpenDuo(Parting row)
    {
        if (CalendarController.Instance is { IsDayInProgress: true }) return;
        if (LetterOf(row) == null)
        {
            Change(book => WithPart(book, DuoName, _ =>
            {
                if (!IsOpen(row)) return;
                var stop = row.Stop;
                WriteWish(row);
                row.Stop = stop; // The player is reading it right now.
            }));
            EmailCards.Refresh();
        }
        OpenMail(LetterOf(row));
    }

    private static void DrawDuo(Panel panel, EmailCard card)
    {
        lock (Gate)
        {
            if (Current?.Sections?.Duos is not { } duos) return; // It rests, so nobody knows.
            if (card.Data.StartsWith(JoinKey, StringComparison.Ordinal))
            {
                DrawJoin(panel, card, duos.Joins.Find(j => $"{JoinKey}{j.Mine}|{j.Friend}" == card.Data && j.SentTicks == card.Email.Date.Ticks));
                return;
            }
            if (card.Data.StartsWith(BenchKey, StringComparison.Ordinal))
            {
                DrawBench(panel, card, duos);
                return;
            }
            if (duos.Partings.Find(p => card.Data.EndsWith("-" + p.Id, StringComparison.Ordinal)) is not { } row || DataPlayers.Get(row.Stays) is not { } player)
            {
                panel.Note(T("There is nothing left to answer here."));
                return;
            }
            card.HidesLetter = true;
            var shown = IsShown(row);
            if (card.Data.StartsWith(OpenKey, StringComparison.Ordinal))
            {
                if (shown) panel.Note(T($"{ClubName(row.Club)} may now buy {player.Nick}"));
                panel.Note(T($"The 26 weeks are over. {ClubName(row.Club)} has until {Date(row.Until):d MMMM yyyy}, for ${row.Price:N0}."));
            }
            else if (card.Data.StartsWith(EndKey, StringComparison.Ordinal))
            {
                if (shown) panel.Note(row.Sold ? T($"{player.Nick} follows {DataPlayers.Get(row.Left).Nick}") : T($"{player.Nick} stays"));
                panel.Note(HowItWent(player, row));
            }
            else DrawWish(panel, player, row, card.Email.Author.AuthorId);
            if (shown) Links(panel, Emails.Link(player), Emails.Link(DataPlayers.Get(row.Left)), DataTeams.Get(row.Club) is { } club ? Emails.Link(club) : "");
        }
    }

    private static void DrawWish(Panel panel, DataPlayer player, Parting row, string from)
    {
        var (shown, club) = (IsShown(row), ClubName(row.Club));
        if (shown) panel.Note(from == player.Id ? T($"I'd like to follow {DataPlayers.Get(row.Left).Nick} to {club}.")
            : T($"{player.Nick}: I'd like to follow {DataPlayers.Get(row.Left).Nick} to {club}."));
        if (!IsOpen(row))
        {
            panel.Note(HowItWent(player, row));
            return;
        }
        panel.Note(T($"Answer by {Date(row.Until):d MMMM yyyy}. No answer counts as no."));
        var who = shown ? player.Nick : T("The player");
        var (price, wage) = (player.TransferCost, player.Salary);
        AnswerRow(panel, T("Let the clubs talk"), T($"Only {club} may buy, for ${price:N0}, until {Date(Today + SearchDays):d MMMM yyyy}. If they agree, the move is settled at once."),
            ButtonColor.Green, CanTalk(player), () => AnswerWish(row.Id, FollowAnswer.Talk, price, wage));
        var canPay = DataFinances.Club.OperationalBudget >= wage;
        AnswerRow(panel, T("Ask for time"), canPay ? T($"${wage:N0} now. {who} stays until {Date(Today + AgreementDays):d MMMM yyyy}, then {club} may buy at that day's price.")
            : T($"You need ${wage:N0}."), ButtonColor.Yellow, canPay, () => AnswerWish(row.Id, FollowAnswer.Time, price, wage));
        AnswerRow(panel, T("No"), !shown || !TraitShown(row.Stays, PersonTrait.Aim) ? T($"{who} won't like it.") : row.Aim switch
        {
            < 0 => T("A notice follows, with four weeks to settle it."),
            > 0 => T("Nothing more follows."),
            _ => T($"Down one more step. {who} stays.")
        }, ButtonColor.Red, true, () => AnswerWish(row.Id, FollowAnswer.No, price, wage));
    }

    private static string HowItWent(DataPlayer player, Parting row)
    {
        var (shown, club) = (IsShown(row), ClubName(row.Club));
        var who = shown ? player.Nick : T("The player");
        var whom = shown ? player.Nick : T("the player");
        if (row.Sold || row.State == Follow.Booked)
        {
            var bought = T($"{club} bought {whom} for ${row.Price:N0}.");
            return row.Sold && shown && !HasMoved(row) ? bought + " " + T("They play together again.") : bought;
        }
        if (row.State == Follow.Talks) return T($"{club} has until {Date(row.Until):d MMMM yyyy}. You'll hear how it went.");
        if (row.State == Follow.Time) return T($"Agreed. {who} stays until {Date(row.Until):d MMMM yyyy}.");
        if (row.SaidNo) return T("You said no.");
        if (row.State == Follow.No) return T("The deadline has passed.");
        if (row.State != Follow.Over || row.Why is not { } why) return T("There is nothing left to answer here.");
        var reason = why switch
        {
            NoSale.Money => T($"They can't pay ${row.Price:N0}."),
            NoSale.Squad => T("Their squad is full."),
            NoSale.Role => T($"They have no place for {whom}'s role."),
            NoSale.Five => T("It would leave you with fewer than five players."),
            NoSale.Level => T($"{who} isn't the level they look for."),
            NoSale.Fell => T("The deal fell through."),
            NoSale.Left => T($"{(shown ? DataPlayers.Get(row.Left).Nick : T("The other player"))} has left {club}."),
            _ => T("They can't deal right now.")
        };
        return $"{T($"{club} didn't buy.")} {reason}" + (row.Back ? " " + T("One step of morale comes back.") : "");
    }

    private static void DrawJoin(Panel panel, EmailCard card, Joining? row)
    {
        if (row == null || DataPlayers.Get(row.Friend) is not { } player)
        {
            panel.Note(T("There is nothing left to answer here."));
            return;
        }
        card.HidesLetter = true;
        var shown = AreShown(row.Mine, row.Friend);
        if (shown) panel.Note(T($"{player.Nick}: I'd like to join {DataPlayers.Get(row.Mine).Nick} at {GlobalValues.DataTeam.Name}. {ClubName(PlusContracts.ClubOf(player.TeamId))} still wants its price."));
        if (!HasDoor(row.Friend)) panel.Note(T("The deadline has passed."));
        else
            AnswerRow(panel, T($"Show {(shown ? player.Nick : T("the player"))}"), T($"Easier to convince until {Date(row.Until):d MMMM yyyy}. The price stays the same."),
                ButtonColor.Green, true, () => GamePages.OpenPlayer(player));
    }

    private static void Links(Panel panel, params string[] links) => panel.Box(30f, box =>
    {
        var x = 10f;
        foreach (var link in links.Where(l => l != ""))
        {
            var part = NativeUi.Text(box, link, 16f);
            var width = part.Rect.sizeDelta.x;
            CardParts.OpenLinks(part.Place(x, 4f, width, 22f));
            x += width + 22f;
        }
    });
}
