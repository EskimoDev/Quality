using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

/// <summary>Somebody of the main team is benched, and their friends mind. A letter comes first, and only those it names can lose a step.</summary>
internal static partial class PersonCharacter
{
    private const string BenchKey = "bench-";

    private sealed class Benching : Unread
    {
        public string Id { get; set; } = "";
        /// <summary>The day by the game's own date. It tells one time on the bench from the next, so it never moves.</summary>
        public int From { get; set; }
        /// <summary>Those the letter names, the best friend first.</summary>
        public List<string> Friends { get; set; } = new();
        /// <summary>The day of the letter.</summary>
        public int Warned { get; set; }
        /// <summary>The day it cost a step, or 0. A step lost then is found again by it, so it never moves either.</summary>
        public int Cost { get; set; }
        /// <summary>The last day to come back into the five, once it has cost a step.</summary>
        public int Until { get; set; }
        /// <summary>Whose step can still come back.</summary>
        public List<string> Lost { get; set; } = new();
        public string Subject { get; set; } = "";
        public long SentTicks { get; set; }
        public bool Stop { get; set; }

        /// <summary>The first day it can cost a step.</summary>
        internal int Due => Math.Max(From + BenchDays, Warned + BenchNotice);
        internal bool Valid(int today) => !string.IsNullOrWhiteSpace(Id) && From > 0 && From <= today && Warned > 0 && Warned <= today && Cost >= 0 && Cost <= today
            && Until >= 0 && Until <= today + BenchBack && Friends != null && UniqueIds(Friends) && Lost != null && UniqueIds(Lost) && Subject != null;
    }

    private sealed partial class DuoSection
    {
        public List<Benching> Benched { get; set; } = new();

        private bool BenchFits(int today) => Benched != null && Benched.All(b => b?.Valid(today) == true) && UniqueIds(Benched.Select(b => b.Id));

        private void ResumeBench(Passed passed, int days)
        {
            if (passed != Passed.Pause)
            {
                Benched.Clear();
                return;
            }
            foreach (var row in Benched)
                if (row.Cost == 0) row.Warned += days;
                else if (row.Until >= Day) row.Until += days;
        }
    }

    private static void AttachBench() => DayAdvance.Before(Plugin.Id, day => Change(book => WithPart(book, DuoName, sections =>
    {
        var news = sections.Duos!.Benched.Where(b => b.Stop).ToList();
        foreach (var row in news) row.Stop = false;
        if (news.Count > 0) StopFor(day, news[0].Subject, news[0].SentTicks); // One letter for all of a morning.
    })));

    /// <summary>Stops a skip for a letter that asks nothing.</summary>
    private static void StopFor(DayAdvancing day, string subject, long ticks)
    {
        if (!Skips.IsSkipping) return;
        day.Stop();
        Messages.Show(T("Skip stopped") + "\n" + subject, 20f, T("Open email"), () => OpenMail(FindMail(subject, ticks)));
    }

    /// <summary>The day somebody of the main team left the five, or null. A new signing who hasn't been in it doesn't count.</summary>
    private static int? BenchedOn(DataPlayer? player) => player != null && IsWith(player) && PlusCharacter.DaysBenched(player, GlobalValues.DataTeam) != null
        && player.BenchedSinceDate.Date.Ticks > player.JoinDate.Date.Ticks ? DayNumber(player.BenchedSinceDate) : null;

    /// <summary>The friends in the main team, in the five or on the bench too.</summary>
    private static List<string> BenchFriends(string id) => BondsOf(id).Where(b => b.Level > Feeling.None && IsBeside(b.Id)).Select(b => b.Id).ToList();

    private static bool IsBeside(string id) => DataPlayers.Get(id) is { } player && IsWith(player) && player.TeamId == GlobalValues.TeamId;

    /// <summary>Once a day, after those who left.</summary>
    private static void SettleBench(DuoSection duos)
    {
        duos.Benched.RemoveAll(b => b.Cost == 0 ? BenchedOn(DataPlayers.Get(b.Id)) != b.From : b.Lost.Count == 0 && Today - b.Cost > BenchRest);
        if (Cheats.Loyal) return;
        foreach (var row in duos.Benched.Where(b => b.Lost.Count > 0)) EndBench(row);
        var news = new List<Benching>();
        foreach (var player in GlobalValues.DataTeam.GetAllPlayers().Snapshot())
        {
            if (BenchedOn(player) is not { } since || Today - since is < BenchNotice or > BenchEnd || !CanPlay(player)) continue;
            if (duos.Benched.Find(b => b.Id == player.Id) is { } row)
            {
                if (row.Cost == 0 && Today >= row.Due) CostBench(row);
            }
            // Too late for a week's notice, for example on the first day with characters.
            else if (Today - since <= BenchEnd - BenchNotice && BenchFriends(player.Id) is { Count: > 0 } friends)
                news.Add(new() { Id = player.Id, From = since, Friends = friends, Warned = Today });
        }
        if (news.Count == 0) return;
        duos.Benched.AddRange(news);
        WriteBench(news);
    }

    private static void CostBench(Benching row)
    {
        // Begun. Whatever fails below, it isn't judged again.
        (row.Cost, row.Until) = (Today, Today + BenchBack);
        foreach (var id in row.Friends)
            if (IsBeside(id) && BondOf(row.Id, id) is > Feeling.None and var level && LoseFriendStep(id, level) != null) row.Lost.Add(id);
    }

    /// <summary>Back in the five in time, each step comes back. After that, or once the player has gone, none does.</summary>
    private static void EndBench(Benching row)
    {
        var player = DataPlayers.Get(row.Id);
        var isBack = Today <= row.Until && player != null && IsWith(player) && Starts(player);
        if (!isBack && Today <= row.Until && player != null && IsWith(player)) return;
        foreach (var id in row.Lost)
            if (StepOn(id, row.Cost) is { Returned: false } loss)
            {
                if (isBack) GiveStep(loss);
                else loss.Way = Way.Never;
            }
        row.Lost.Clear();
    }

    // The letter

    /// <summary>The nicks it may show, or empty if the player or every friend is hidden.</summary>
    private static string BenchNames(Benching row) => !Visible(row.Id) || DataPlayers.Get(row.Id) == null ? ""
        : string.Join(", ", row.Friends.Where(id => Visible(id) && DataPlayers.Get(id) != null).Select(Nick));

    private static void WriteBench(List<Benching> news)
    {
        var subject = news.Count == 1 && BenchNames(news[0]) != "" ? T($"On the bench: {Nick(news[0].Id)}") : T("News about the bench");
        foreach (var row in news) row.Subject = subject;
        var ticks = PostOnce(null, BenchKey + Today, subject, T("There is news about the first team."));
        foreach (var row in news) (row.SentTicks, row.Stop) = (ticks, true);
    }

    private static void DrawBench(Panel panel, EmailCard card, DuoSection duos)
    {
        var rows = duos.Benched.Where(b => b.SentTicks == card.Email.Date.Ticks && b.Subject == card.Email.Subject && BenchNames(b) != "").ToList();
        if (rows.Count == 0) return; // The saved sentence is enough then.
        card.HidesLetter = true;
        foreach (var row in rows)
        {
            var nick = Nick(row.Id);
            panel.Note(T($"{nick} has been on the bench since {Date(row.From):d MMMM yyyy}."));
            panel.Note(T($"Still there on {Date(row.Cost > 0 ? row.Cost : row.Due):d MMMM yyyy}, these friends can lose one step of morale: {BenchNames(row)}."));
            panel.Note(T($"The step comes back if {nick} starts again within four weeks of that."));
        }
        Links(panel, rows.Select(b => Emails.Link(DataPlayers.Get(b.Id))).ToArray());
    }
}
