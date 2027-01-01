using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using QualityLib;

namespace Quality;

internal sealed class JobBook
{
    public int Format = 1;
    public string Club = "";
    public DateTime Joined, Month, Round;
    public int Start, Goal, GoalOnArrival;
    public bool Playoffs;
    public double Reputation;
    public List<(DateTime Day, int Points)> Titles = new();
    public int? Won;
    public int GoalsMet, GoalsJudged;
    public string Leaving = "";
    public List<JobSpell> Record = new();
    public List<string> Open = new();
    public Dictionary<string, DateTime> Applications = new();
    public List<JobOffer> Offers = new();
    public int Serial;
    public long Letter;
    public string Next = "", Dismissal = "", Question = "";
    public DateTime Due;
    public List<string> Choices = new();
    public Dictionary<string, DateTime> Bans = new();
}

internal sealed record JobSpell(string Club, DateTime From, DateTime To, int Start, int End, int Titles,
    int Goal, int Met, int Judged, string Reason);

internal sealed class JobOffer
{
    public string Club = "", Key = "";
    public long Letter;
    public DateTime Deadline;
    public int Goal, Budget, Place;
}

internal static partial class Jobs
{
    private static readonly CareerData<JobBook> Data = new(Plugin.Id + ".jobs") { SaveChanges = false };
    private static ConfigEntry<bool> _enabled = null!, _results = null!;
    internal static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;
    internal static JobBook? Book => _enabled.Value && Data.SaveChanges && GameEvents.IsCareerOpen ? ReadBook() : null;

    // The menu can ask for Book before Start runs, while SaveChanges still belongs to the last career.
    private static JobBook? ReadBook() => Data.ReadIf(json => json.GetProperty("Format").GetInt32() == 1);

    internal static void Attach(ConfigFile file)
    {
        _enabled = file.Bind("Jobs", "SwitchClubs", false, "Receive job offers and continue at another club after dismissal.");
        _results = file.Bind("Jobs", "SackForResults", false, "Allow dismissal for missing the annual goal by a long way.");
        ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Switch clubs"))
            .Toggle(T("Switch clubs"), _enabled, T("Get job offers in January and July. If you lose your job, choose another club to keep playing."))
            .Toggle(T("Can be sacked for bad results"), _results, T("With Switch clubs on, falling far short of the goal can cost you your job in January. The game's protection against dismissal still applies."));
        _enabled.SettingChanged += (_, _) => { Start(); EmailCards.QueueRefresh(); };
        // Turning Jobs off must still let the next save include changes already made.
        GameEvents.CareerOpened += () => { Data.SaveChanges = false; Start(); };
        GameEvents.TournamentFinished += Finished;
        ClubMove.After += Moved;
        DayAdvance.After(Plugin.Id, NewDay);
        DayAdvance.Before(Plugin.Id, Leaving);
        JobsMail.Attach();
        JobsPage.Attach();
        AttachHooks(new Harmony(Plugin.Id + ".jobs"));
    }

    private static void Start()
    {
        _checked = default;
        if (_enabled.Value && GameEvents.IsCareerOpen && ReadBook() is { } book)
        {
            if (book.Club != GlobalValues.TeamId)
            {
                Join(book, GlobalValues.DataTeam, 0);
                book.Reputation = Standing(book.Start);
            }
            else if (book.Month < new DateTime(Today.Year, Today.Month, 1))
            {
                // Don't judge a season that passed while Switch clubs was off.
                if (book.Month.Year < Today.Year)
                {
                    book.Goal = Target(Place(GlobalValues.DataTeam));
                    book.Playoffs = false;
                }
                book.Month = Today;
            }
            book.Won ??= book.Titles.Count(t => t.Day >= book.Joined);
            Data.SaveChanges = true;
        }
        else if (_enabled.Value && GameEvents.IsCareerOpen)
            Messages.Show(T("Quality can't read the jobs file in this career. Jobs is off and the file is unchanged."));
        JobsPage.Reset();
        ModPages.Refresh();
    }

    private static void Join(JobBook book, DataTeam team, int goal)
    {
        book.Club = team.Id;
        book.Joined = book.Month = Today;
        book.Start = Place(team);
        book.Goal = goal == 0 ? Target(book.Start) : goal;
        book.Playoffs = false;
        book.Won = book.GoalsMet = book.GoalsJudged = 0;
        book.Leaving = "";
        book.Next = book.Question = book.Dismissal = "";
        _checked = default;
        book.Due = default;
        book.Choices.Clear();
        book.Open.Clear();
        book.Applications.Clear();
        book.Offers.Clear();
    }

    private static void Moved(DataTeam old, DataTeam team)
    {
        if (Book is not { } book) return;
        book.Record.Add(Spell(book, old, Today));
        if (Today < book.Joined.AddYears(1)) Change(book, -5);
        book.Bans[old.Id] = Today.AddDays(180);
        Join(book, team, team.Id == book.Next ? book.GoalOnArrival : 0);
        JobsPage.Reset();
        EmailCards.QueueRefresh();
    }

    internal static JobSpell Spell(JobBook book, DataTeam team, DateTime to = default) =>
        new(book.Club, book.Joined, to, book.Start, Place(team), book.Won ?? 0, book.Goal, book.GoalsMet, book.GoalsJudged, book.Leaving);

    internal static int Place(DataTeam team) => AnalystEventEngine.WorldPlace(team) is > 0 and var place ? place : 200;
    internal static double Standing(int place) => Math.Max(0, 100 * (1 - Math.Log(place) / Math.Log(200)));
    private static void Change(JobBook book, double by) => book.Reputation = Math.Clamp(book.Reputation + by, 0, 100);
    internal static int Target(int place) => place <= 8 ? -1 : (int)Math.Ceiling(place / 5d) * 5;
    internal static string Goal(int goal) => goal < 0 ? T("Major play-offs") : T($"World top {goal}");
    internal static string Known(double score) => T($"Known in the top {(int)Math.Round(Math.Pow(200, 1 - score / 100))}");

    private static void Finished(DataTournament tournament)
    {
        if (Book is not { } book || tournament.FinalList?.Snapshot().FirstOrDefault(r => r.TeamId == book.Club) is not { } result) return;
        if (tournament.Tier == TournamentType.Major && result.Place is > 0 and <= 8) book.Playoffs = true;
        if (result.Place != 1) return;
        book.Won++;
        book.Titles.Add((Today, tournament.Tier switch
        {
            TournamentType.Major => 6, TournamentType.T1 => 4, TournamentType.T2 => 3, TournamentType.T3 => 2, _ => 1
        }));
    }

    private static void Month(JobBook book, DateTime today)
    {
        var place = Place(GlobalValues.DataTeam);
        var goal = book.Goal;
        var met = goal < 0 ? book.Playoffs : place <= goal;
        var far = !met && place > Math.Max(8, goal) * 1.5;
        var results = _results.Value && !GlobalValues.ManagerUndismissable && book.Next == "" && book.Dismissal == "";
        book.Titles.RemoveAll(t => t.Day <= today.AddYears(-2));
        var target = Standing(place) + Math.Clamp(book.Start - place, 0, 10) + book.Titles.Sum(t => t.Points);
        Change(book, (target - book.Reputation) / 12);
        if (book.Month.Year < today.Year)
        {
            var judge = book.Joined < new DateTime(book.Month.Year, 7, 1);
            book.Playoffs = false;
            if (judge)
            {
                Change(book, met ? 3 : -3);
                book.GoalsJudged++;
                if (met) book.GoalsMet++;
            }
            if (judge && results && far) book.Dismissal = "results";
            else book.Goal = Target(place);
            if (judge && book.Dismissal == "")
                Emails.Send(met ? T("Goal reached") : T("Goal missed"), T($"Our goal was {Goal(goal)}. This year we want to reach {Goal(book.Goal)}."));
        }
        else if (today.Month == 7 && results && far)
            Emails.Send(T("Your job is at risk"), T($"We are far behind our goal of reaching {Goal(goal)}. If this continues, we will change managers in January."));
        book.Month = today;
    }

    private static void NewDay()
    {
        if (Book is not { } book) return;
        var today = Today;
        if (book.Month.Month != today.Month || book.Month.Year != today.Year) Month(book, today);
        if (book.Dismissal != "") { Choice(book); return; }
        if (book.Next != "") { TryStart(book); return; }
        if (book.Offers.Count != 0)
        {
            book.Open.RemoveAll(id => book.Offers.Any(o => o.Club == id && o.Deadline < today));
            book.Offers.RemoveAll(o => o.Deadline < today);
            EmailCards.QueueRefresh(); // The earliest starting day changes even before the offer expires.
        }
        foreach (var pair in book.Applications.Where(a => a.Value <= today).ToList())
        {
            book.Applications.Remove(pair.Key);
            if (DataTeams.Get(pair.Key) is not { IsDisbanded: false } club) continue;
            if (Roll(club.Id, pair.Value) % 100 < Chance(book.Reputation - Standing(Place(club)))) Offer(club);
            else Emails.Send(T($"Your application to {club.Name}"), T("Thank you for your interest. We have decided to appoint someone else."), EmailAuthorFactory.Create(club));
        }
        if (NextRound(today.AddDays(-1)) == today) Round();
    }

    internal static DateTime NextRound(DateTime day)
    {
        var winter = new DateTime(day.Year, 1, 12);
        var summer = new DateTime(day.Year, 7, 8);
        return day < winter ? winter : day < summer ? summer : winter.AddYears(1);
    }

    // The same club and date give the same delay and reply, even in another process.
    private static uint Roll(string id, DateTime day)
    {
        var n = (uint)(day.Ticks / TimeSpan.TicksPerDay);
        foreach (var c in id) n = unchecked(n * 16777619 ^ c);
        return n ^ (n >> 16);
    }

    internal static int Chance(double gap) => gap >= 5 ? 90 : gap >= -3 ? 65 : gap >= -10 ? 25 : 0;
    internal static string Chances(int chance) => chance switch
    {
        90 => T("Very good chance"), 65 => T("Good chance"), 25 => T("Small chance"), _ => ""
    };

    internal static bool Apply(DataTeam club)
    {
        if (Book is not { Next: "", Dismissal: "" } book || club.IsDisbanded || !book.Open.Contains(club.Id) || book.Applications.Count >= 3
            || Chance(book.Reputation - Standing(Place(club))) == 0 || book.Offers.Any(o => o.Club == club.Id)) return false;
        if (!book.Applications.TryAdd(club.Id, Today.AddDays(3 + Roll(club.Id, Today) % 5))) return false;
        book.Open.Remove(club.Id);
        JobsPage.Refresh();
        return true;
    }

    private sealed record Vacancy(DataTeam Club, int Place, int Fall, double Gap);

    private static List<Vacancy> Candidates(JobBook book)
    {
        var since = new DateTime(Today.Year, Today.Month, 1).AddMonths(-6);
        var all = new List<Vacancy>();
        foreach (var team in DataTeams.ERSTable().Snapshot())
        {
            if (team == null || team.IsDisbanded || team.IsAcademy || team.Id == book.Club || DataStaffs.GetByRoleAndTeam(StaffRole.CEO, team.Id) == null) continue;
            var place = Place(team);
            var before = Rankings.History(team).FirstOrDefault(m => m.Month == since).Place;
            all.Add(new(team, place, before > 0 ? place - before : 0, book.Reputation - Standing(place)));
        }
        return all.OrderByDescending(v => v.Fall).ThenBy(v => v.Club.Id, StringComparer.Ordinal).ToList();
    }

    // If even five points is too much to ask, take the next best chances.
    private static IEnumerable<Vacancy> WithinReach(IEnumerable<Vacancy> clubs) =>
        clubs.OrderByDescending(v => Chance(v.Gap)).ThenBy(v => v.Place).Take(3);

    internal static void Round()
    {
        if (Book is not { Next: "", Dismissal: "" } book || book.Round == Today) return;
        var candidates = Candidates(book).Where(v => Chance(v.Gap) > 0 && (v.Place <= 200 || book.Reputation <= 10)).ToList();
        var near = candidates.Where(v => v.Gap <= 25).ToList();
        var home = Standing(Place(GlobalValues.DataTeam));
        var close = near.Where(v => Standing(v.Place) >= home - 3).Take(2).ToList();
        var levels = near.GroupBy(v => v.Gap switch { < -3 => 0, < 5 => 1, < 15 => 2, _ => 3 });
        book.Open = WithinReach(candidates).Concat(close).Concat(levels.Select(g => g.First())).Concat(near)
            .Concat(candidates.OrderBy(v => v.Place)) // At the very top there may be fewer than seven nearby.
            .Select(v => v.Club.Id).Distinct().Take(7).ToList();
        book.Round = Today;
        foreach (var job in close)
            if (!book.Applications.ContainsKey(job.Club.Id)) Offer(job.Club);
        JobsPage.Reset();
    }

    internal static bool Offer(DataTeam team)
    {
        if (Book is not { Next: "", Dismissal: "" } book || team.Id == book.Club || team.IsDisbanded || team.IsAcademy
            || book.Offers.Any(o => o.Club == team.Id)) return false;
        var place = Place(team);
        var offer = new JobOffer { Club = team.Id, Key = (++book.Serial).ToString(), Deadline = Today.AddDays(6),
            Goal = Target(place), Place = place, Budget = ClubBudget.For(team).Transfer };
        book.Offers.Add(offer);
        JobsMail.Send(team, offer);
        JobsPage.Refresh();
        return true;
    }
}
