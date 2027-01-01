using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using UnityEngine;
using static Quality.CupPage;

namespace Quality;

/// <summary>The daily figures go away when the Cup ends. Keep the letter until delivery, even on the day of the final.</summary>
internal sealed class CupLetter
{
    public CupEvent Event;
    public int Year, Day;
    public string Subject = "", Body = "";
}

internal static class CupMail
{
    private const string Offer = "cup-offer", Report = "cup-report";

    internal static void Attach()
    {
        // A game save may have reached disk before the library's card file.
        EmailCards.RegisterFor(Plugin.Id, Offer, e => About(e)?.Day == 1, Draw);
        EmailCards.RegisterQuestion(Plugin.Id, Offer, card => Offered(card.Email) != null);
        EmailCards.Register(Plugin.Id, Report, DrawPageButton);
        MailPage.RegisterCard(Plugin.Id, Report, day => day == "0" ? MailGroup.AwardsAndRankings : MailGroup.Matches);
    }

    private static string Prefix(CupEvent ev) => QualityPlus.Id + ev switch
    {
        CupEvent.Masters => ".masters.", CupEvent.JanuaryCup => ".january.", CupEvent.MayCup => ".may.", _ => ".cup."
    };
    private static string Key(CupEvent ev, int year, int day) => $"{Prefix(ev)}{year}.{day}";
    private static DataEmail? Find(string key, string? country = null) => DataEmails.Emails.Snapshot()
        .FirstOrDefault(e => e != null && e.Author.AuthorId == key && (country == null || e.Author.Country == country));

    /// <summary>Which event and day a letter is about. 1 is the offer and 0 the end of the event. Null for every other email.</summary>
    private static (CupEvent Event, int Year, int Day)? About(DataEmail? mail)
    {
        if (mail?.Author.AuthorId is not { } key || !key.StartsWith(QualityPlus.Id, StringComparison.Ordinal)) return null;
        foreach (var ev in Enum.GetValues<CupEvent>())
        {
            if (!key.StartsWith(Prefix(ev), StringComparison.Ordinal)) continue;
            var parts = key.Substring(Prefix(ev).Length).Split('.');
            return parts.Length == 2 && int.TryParse(parts[0], out var year) && int.TryParse(parts[1], out var day) ? (ev, year, day) : null;
        }
        return null;
    }

    private static void DrawPageButton(Panel panel, EmailCard card)
    {
        if (About(card.Email) == null) return;
        card.Frame = Color.clear;
        panel.Box(54f, box => PageButton(box, 6f));
    }

    private static void PageButton(RectTransform box, float y) =>
        NativeUi.Button(box, T("International"), International.Open, ButtonColor.Blue)
            .Place(10f, y, Mathf.Min(260f, box.rect.width - 20f)).Rect.name = "Cup open";

    private static CupEdition? Offered(DataEmail mail) =>
        WorldCup.Coming is { Job: CupJob.Offered } cup && WorldCup.Today < cup.Lock
        && mail.Author.AuthorId == Key(cup.Event, cup.Year, 1) && mail.Author.Country == cup.Offer ? cup : null;

    // Mail alone cannot reconstruct a played score. Check before the draw, catch-up or an offer to replay.
    internal static bool MissingResults(CupBook book)
    {
        foreach (var mail in DataEmails.Emails.Snapshot())
        {
            if (About(mail) is not { } about || about.Day == 1) continue;
            var (ev, year, day) = about;
            if (book.Find(ev, year) is not { } cup) return true;
            var recorded = day switch
            {
                0 => cup.End != CupEnd.Playing || cup.PlayedLive(8),
                5 when cup.IsRest(5) => cup.RestReported,
                _ => cup.Results.Exists(m => m.Day == day) || cup.PlayedLive(day)
            };
            if (!recorded) return true;
        }
        return false;
    }

    internal static string Goal(CupGoal goal) => goal switch
    {
        CupGoal.SemiFinal => T("Reach the semi-finals"),
        CupGoal.QuarterFinal => T("Reach the quarter-finals"),
        CupGoal.MapWin => T("Win a map"),
        CupGoal.Final => T("Reach the final"),
        CupGoal.Groups => T("Get through the qualifier"),
        CupGoal.LastSixteen => T("Reach the round of 16"),
        _ => T("Win a group match")
    };

    // Also what Match day asks. The January Cup and the May Cup share their texts, with the name of the event in them.
    internal static string Question(CupEdition cup, string name) => cup.IsSmall
        ? T($"Will you coach {name} at the {EventName(cup.Event)} on {DatesOf(cup)}?")
        : cup.IsMasters ? T($"Will you coach {name} at the Nations Masters from {cup.First:d MMMM} to {cup.Last:d MMMM yyyy}?")
        : T($"Will you coach {name} at the CSWC from {cup.FirstMatch.Day} to {cup.Last:d MMMM yyyy}?");

    internal static string Terms(CupEdition cup) => cup.Event == CupEvent.WorldCup
        ? T("You keep your club job. There is no pay. Please reply before 2 January.")
        : T($"You keep your club job. There is no pay. Please reply before {cup.Lock:d MMMM}.");

    internal static string Won(CupEdition cup, string name) => cup.IsSmall ? T($"{name} won the {cup.Year} {EventName(cup.Event)}.")
        : cup.IsMasters ? T($"{name} won the {cup.Year} Nations Masters.") : T($"{name} won the {cup.Year} CSWC.");

    private static string Cancelled(CupEdition cup) => cup.IsSmall ? T($"{cup.Year} {EventName(cup.Event)} cancelled")
        : cup.IsMasters ? T($"{cup.Year} Nations Masters cancelled") : T($"{cup.Year} CSWC cancelled");

    // With both rounds on one day there are two reports of the same date, so they name the round.
    private static string Dated(CupEdition cup, int day) => CupEdition.IsQualifier(day) ? T($"CSWC qualifier, {(day == -2 ? T("First round") : T("Second round"))}, {cup.DateOf(day):d MMMM yyyy}")
        : cup.OneDay && cup.IsSmall ? T($"{EventName(cup.Event)}, {(day == 7 ? T("Semi-finals") : T("Final"))}, {cup.DateOf(day):d MMMM yyyy}")
        : cup.IsSmall ? T($"{EventName(cup.Event)}, {cup.DateOf(day):d MMMM yyyy}")
        : cup.IsMasters ? T($"Nations Masters, {cup.DateOf(day):d MMMM yyyy}") : T($"CSWC, {cup.DateOf(day):d MMMM yyyy}");

    private static string Winners(CupEdition cup, int day, string names) => cup.OneDay && cup.IsSmall && day == 7 ? T($"Today's {EventName(cup.Event)} semi-final winners were {names}.")
        : cup.OneDay && cup.IsSmall ? T($"{names} won today's {EventName(cup.Event)} final.")
        : cup.IsSmall ? T($"Today's {EventName(cup.Event)} winners were {names}.")
        : cup.IsMasters ? T($"Today's Nations Masters winners were {names}.") : T($"Today's CSWC winners were {names}.");

    /// <summary>What the day before the quarter-finals is: free, or the one on which the squads of a Masters lock.</summary>
    private static string DayBefore(CupEdition cup) => cup.IsMasters ? T("The squads are locked.") : T("Day off");

    internal static string Subject(CupEdition cup, string name) =>
        cup.IsSmall ? T($"{EventName(cup.Event)} offer from {name}") : cup.IsMasters ? T($"Nations Masters offer from {name}") : T($"CSWC offer from {name}");

    /// <summary>Who runs a country's team: always the same made-up name. Real bodies are nearly all a federation or an association, so none is called that.</summary>
    internal static string Federation(string country)
    {
        var name = NameOf(country);
        var seed = 2166136261u;
        foreach (var letter in country) seed = unchecked((seed ^ letter) * 16777619u);
        return ((seed >> 8) % 6) switch
        {
            0 => T($"{name} Esports Union"),
            1 => T($"{name} Esports Council"),
            2 => T($"{name} National Esports Board"),
            3 => T($"{name} Esports Committee"),
            4 => T($"{name} National Team Office"),
            _ => T($"Esports House {name}")
        };
    }

    /// <summary>The name on the letter of an offer. One from an older version keeps the name it came with.</summary>
    internal static string Sender(CupEdition cup) => Find(Key(cup.Event, cup.Year, 1), cup.Offer)?.Author?.Name is { Length: > 0 } name ? name : Federation(cup.Offer);

    internal static string Invitation(CupEdition cup, CupTeam team, string name) =>
        Question(cup, name) + "\n" + Terms(cup) + "\n"
        + T($"Target: {Goal(cup.Goal)}.") + "\n\n"
        + T($"Provisional five: {string.Join(", ", team.Five.Select(p => NickOf(p.Id)))}.");

    private static void Invite(CupBook book, CupEdition cup)
    {
        var key = Key(cup.Event, cup.Year, 1);
        // Keep the invitation the player actually received if that country still qualifies.
        var last = book.LastJob;
        if (Find(key, cup.Offer) == null && Find(key) is { } old
            && (last == null || last.Met || last.Coach != old.Author.Country)
            && cup.Provisional.Find(t => t.Country == old.Author.Country) is { } original)
            (cup.Offer, cup.Goal) = (original.Country, cup.Target(original.Seed));
        if (Find(key, cup.Offer) is { } existing)
        {
            if (Offered(existing) == cup && MailPage.GroupOf(existing) != MailGroup.ToAnswer)
                EmailCards.Attach(existing, Plugin.Id, Offer, key);
        }
        else
        {
            if (cup.Provisional.Find(t => t.Country == cup.Offer) is not { } team) return; // It fell out of the field, so there is nothing to coach.
            var name = NameOf(cup.Offer);
            var from = new EmailAuthor
            {
                Type = EmailAuthorType.Tournament, Name = Federation(cup.Offer), Role = T("National teams"),
                Address = "cswc@federation.example", AuthorId = key, Country = cup.Offer,
                ImageType = ImageLoaderType.FLAG, ImageId = DataPlayers.Get(team.Five.First().Id)?.Country ?? cup.Offer
            };
            EmailCards.Send(Plugin.Id, Offer, key, Subject(cup, name), Invitation(cup, team, name), from);
            if (Find(key, cup.Offer) == null) return;
        }
        cup.Invited = true;
    }

    private static void Draw(Panel panel, EmailCard card)
    {
        if (Offered(card.Email) is not { } cup || cup.Provisional.Find(t => t.Country == cup.Offer) is not { } team)
        {
            DrawPageButton(panel, card);
            return;
        }
        var five = team.Five.ToList();
        card.Frame = Color.clear;
        panel.Box(364f, box =>
        {
            var width = box.rect.width;
            for (var i = 0; i < five.Count; i++)
            {
                var row = RowAt(box, i, 4f + i * 49f, width, 49f);
                row.name = "Cup candidate";
                PlayerAt(row, five[i], 49f, width * .46f, width - 14f);
            }
            var button = Mathf.Min(190f, (width - 40f) / 2);
            CupMatchDay.ReplyButtons(box, cup, 10f, 260f, button, 20f);
            PageButton(box, 310f);
        });
    }

    // Called with the whole day's results, including days caught up after a missed save. Zero is the one news item.
    internal static void Queue(CupBook book, CupEdition cup, int day)
    {
        var letter = new CupLetter { Event = cup.Event, Year = cup.Year, Day = day };
        try
        {
            if (day != 0)
            {
                letter.Subject = Dated(cup, day);
                letter.Body = Summary(cup, day);
            }
            else if (cup.End == CupEnd.Finished)
            {
                letter.Subject = Won(cup, NameOf(cup.Champion));
                var final = cup.Results.Single(m => m.Day == 8);
                letter.Body = T($"Final: {NameOf(final.One)} {CupOverview.ScoreOf(final)} {NameOf(final.Two)}.");
                if (cup.Mvp != "") letter.Body += "\n" + T($"MVP: {NickOf(cup.Mvp)}");
            }
            else
            {
                letter.Subject = Cancelled(cup);
                letter.Body = CupOverview.ReasonOf(cup) ?? letter.Subject;
            }
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"Using a short World Cup report. {e}");
            letter.Subject = day != 0 ? Dated(cup, day) : cup.End == CupEnd.Finished ? Won(cup, cup.Champion) : Cancelled(cup);
            letter.Body = cup.IsRest(day) ? DayBefore(cup) : day == 0 ? letter.Subject
                : Winners(cup, day, string.Join(", ", cup.Results.Where(m => m.Day == day).Select(m => m.Winner)));
        }
        book.Pending.Add(letter);
    }

    private static string Summary(CupEdition cup, int day)
    {
        if (cup.IsRest(day))
        {
            var pairs = cup.Games(6).Select(g => T($"{NameOf(g.One.Country)} v {NameOf(g.Two.Country)}"));
            return DayBefore(cup) + "\n" + T($"Tomorrow's quarter-finals: {string.Join(", ", pairs)}.");
        }
        var games = cup.Results.Where(m => m.Day == day).ToList();
        var winners = string.Join(", ", games.Select(m => NameOf(m.Winner)));
        var lines = new List<string>();
        if (day == -2)
        {
            // Also those who had no opponent.
            Now(T("In the CSWC"), CupEdition.CupStatus.In);
            Now(T("Second chance"), CupEdition.CupStatus.SecondChance);
            Now(T("Plays again"), CupEdition.CupStatus.PlaysAgain);
        }
        else if (day == -1) lines.Add(T($"{T("In the CSWC")}: {winners}."));
        else lines.Add(Winners(cup, day, winners));
        var outNow = day == 4 ? Enumerable.Range(0, cup.IsWide ? 8 : 4).SelectMany(i => cup.Table(i).Skip(2)).Select(t => t.Country)
            : games.Where(m => day == -1 || day >= 5 || day == -2 && cup.Field.Find(t => t.Country == m.Loser)?.Seed > CupEdition.Places).Select(m => m.Loser);
        var lost = string.Join(", ", outNow.Select(NameOf));
        if (lost != "") lines.Add(T($"Out: {lost}."));
        var players = games.SelectMany(m => m.Maps).SelectMany(m => m.Players).GroupBy(p => p.Id)
            .Select(g => CupFigures.Total(g.ToList())).OrderByDescending(p => p.Rating).ToList();
        if (players.FirstOrDefault() is { } best) lines.Add(T($"Star: {NickOf(best.Id)} ({NameOf(best.Country)}), rating {best.Rating:0.00}."));
        var ours = players.Where(p => DataPlayers.Get(p.Id) is { } player && DataTeam.IsOwnedByUser(player.TeamId))
            .Select(p => T($"{NickOf(p.Id)} {p.Kills}/{p.Deaths}, rating {p.Rating:0.00}")).ToList();
        if (ours.Count > 0) lines.Add(T($"Your club: {string.Join(" · ", ours)}."));
        var friends = string.Join(", ", games.SelectMany(m => m.Friends).Distinct().Select(NickOf));
        if (friends != "") lines.Add(T($"Playing together helped {friends}."));
        return string.Join("\n", lines);

        void Now(string label, CupEdition.CupStatus status)
        {
            var names = string.Join(", ", cup.Field.Where(t => t.Seed > CupEdition.Invitees && cup.Status(t) == status).OrderBy(t => t.Seed).Select(t => NameOf(t.Country)));
            if (names != "") lines.Add(T($"{label}: {names}."));
        }
    }

    internal static void Deliver(CupBook book)
    {
        try
        {
            if (WorldCup.Coming is { Job: CupJob.Offered, Invited: false } cup && WorldCup.Today < cup.Lock) Invite(book, cup);
            while (book.Pending.Count > 0)
            {
                var letter = book.Pending[0];
                var key = Key(letter.Event, letter.Year, letter.Day);
                var sent = Find(key) != null;
                if (!sent)
                {
                    var from = EmailAuthorFactory.CreateNews(NewsSource.EMTV);
                    from.AuthorId = key;
                    from.Address = "news@emtv.gg";
                    EmailCards.Send(Plugin.Id, Report, $"{letter.Day}", letter.Subject, letter.Body, from);
                    // A patched Add can fail without returning an error. Retry only when the inbox really lacks this entry.
                    if (Find(key) == null) return;
                }
                book.Pending.RemoveAt(0);
                if (!sent && letter.Day == 0) WorldCup.Report(book.History.Single(h => h.Event == letter.Event && h.Year == letter.Year));
            }
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not deliver World Cup mail. {e}"); }
    }
}
