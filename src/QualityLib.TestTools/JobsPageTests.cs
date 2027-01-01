using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.TestCommands;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

internal static class JobsPageTests
{
    private const string Name = PlusTests.Mod + ".jobs";
    private static ModPage Page => ModPages.All.Single(p => p.Name == Name);
    private static string[] Texts => HallOfFameTests.Texts(Page.Content);
    private static bool ButtonOn(string name) => Active<Button>().Any(b => b.name == name);
    private static bool Picked(string id) => Page.Content != null && Page.Content.GetComponentsInChildren<RectTransform>().Any(r => r.name == "Jobs " + id);

    internal static void Register()
    {
        TestCommands.Register("jobspage", "jobspage [open|record] [pick <club>] [cost] or jobspage vacancy [cost]: turn on Switch clubs and open Jobs.", Command);
        Test("menu, posters and cost", Posters);
        Test("apply and reply", Apply);
        Test("resign and reload", Resign);
        Test("bad results off", () => Results(false, false));
        Test("protected manager", () => Results(true, true));
        Test("warning and dismissal", () => Results(true, false));
        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("clubs page " + name, PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    internal static Wait Ready() => Wait.Until(() => GamePages.Current == Name && ModPages.IsShown && !Page.Stale && ButtonOn("Tab Your record"), "Jobs", 5f);

    private static IEnumerable<Wait> Command(string[] args)
    {
        if (!GameEvents.IsCareerOpen) Fail("open a career first");
        var record = args.FirstOrDefault() == "record";
        var vacancy = args.FirstOrDefault() == "vacancy";
        var start = record || vacancy || args.FirstOrDefault() == "open" ? 1 : 0;
        var cost = args.LastOrDefault() == "cost";
        var end = args.Length - (cost ? 1 : 0);
        var id = "";
        if (start < end)
        {
            if (vacancy || args[start] != "pick" || end == start + 1) Fail("jobspage [open|record] [pick <club>] [cost] or jobspage vacancy [cost]");
            var name = string.Join(" ", args[(start + 1)..end]);
            id = JobsTests.FindClub(name, DataTeams.ERSTable().Snapshot()).Id;
        }
        ModMenu.Close();
        JobsTests.Enable();
        if (Ask("Jobs", "get_Book") == null) Fail("no job record for this career");
        if (vacancy) id = JobsTests.Vacancy();
        Ask("JobsPage", "OpenTab", record, id);
        yield return Ready();
        if (id != "" && !Picked(id)) Fail("that club isn't on this tab");
        if (vacancy) Check(ButtonOn("Apply for job"), "no Apply button on the selected vacancy");
        if (cost) foreach (var wait in Cost(false)) yield return wait;
    }

    private static IEnumerable<Wait> Cost(bool check)
    {
        var page = Page;
        var draw = page.Draw;
        var times = new List<double>();
        page.Draw = (p, panel) =>
        {
            var watch = Stopwatch.StartNew();
            draw(p, panel);
            times.Add(watch.Elapsed.TotalMilliseconds);
        };
        try
        {
            for (var i = 0; i < 10; i++)
            {
                page.Refresh();
                yield return Ready();
            }
        }
        finally { page.Draw = draw; }
        Check(times.Count >= 10, "missing Jobs drawings");
        times.Sort();
        var middle = times[times.Count / 2];
        Print($"Jobs: {times.Count} redraws, {middle:0.0} ms in the middle, {times[^1]:0.0} ms at most");
        if (check) Check(times[^1] < 70, $"slowest Jobs redraw took {times[^1]:0.0} ms");
    }

    private static IEnumerable<Wait> Posters()
    {
        ModMenu.Close();
        Check(!ButtonOn(Name), "Jobs in the menu with Switch clubs off");
        JobsTests.Enable();
        yield return Wait.Pause(0.1f);
        var rows = MainWindows._instance._topLogo._allLeftButtons.Where(b => b != null && b.gameObject.activeInHierarchy)
            .OrderBy(b => b.transform.GetSiblingIndex()).Select(b => b.name).ToList();
        Check(rows.Contains(Name) && rows.IndexOf(Name) == rows.IndexOf("finances") + 1, "Jobs isn't below Finances");
        Click(Name);
        yield return Ready();
        Check(Texts.Any(t => t.Contains("Next round of jobs")), "no date before the first round");
        Ask("Jobs", "Round");
        var open = JobsTests.Ids("Open");
        var extra = JobsTests.OfferClubs().Where(t => !open.Contains(t.Id)).Take(8 - open.Length).ToList();
        foreach (var team in extra) Ask("Jobs", "Offer", team);
        var club = extra[0];
        yield return Ready();
        Check(ButtonOn("Open job offer"), "the first club hasn't made an offer");
        foreach (var wait in Cost(true)) yield return wait;
        string[] Small() => Page.Content!.GetComponentsInChildren<Button>().Select(b => b.name).Where(n => n.StartsWith("Pick job ")).ToArray();
        var first = Small();
        Same(6, first.Length, "small posters on the first page");
        var numbers = Page.Content!.GetComponentsInChildren<RectTransform>().Single(r => r.name == "PageNumbers");
        if (numbers.GetComponent<Pagination>() is { } game) game.SetPage(1);
        else numbers.Find("Next").GetComponent<Button>().onClick.Invoke();
        yield return Ready();
        Same(1, Small().Except(first).Count(), "seventh small poster after turning the page");
        foreach (var wait in TestCommands.Run("jobspage open pick " + club.Id)) yield return wait;
        Check(Texts.Contains(club.Name.ToUpperInvariant()), "wrong club on the big poster");
        var before = DataEmails.Emails.Count;
        Click("Open job offer");
        yield return Wait.Until(() => ButtonOn("Accept job"), "the answer buttons", 5f);
        Same(before, DataEmails.Emails.Count, "opening the existing letter sent another one");
        Check(Active<EmailView>().Any(v => v._email?.Subject == "Job offer from " + club.Name), "wrong offer opened");
        JobsTests.Enable(false);
        yield return Wait.Pause(0.1f);
        Check(!ButtonOn(Name), "Jobs stayed in the menu after switching off");
    }

    private static IEnumerable<Wait> Apply()
    {
        JobsTests.Enable();
        Ask("Jobs", "Round");
        foreach (var wait in TestCommands.Run("jobspage")) yield return wait;
        var club = JobsTests.Ids("Open").Select(id => DataTeams.Get(id)).First(t =>
            ButtonOn("Pick job " + t.Id) && !DataEmails.Emails.Snapshot().Any(e => e.Subject == "Job offer from " + t.Name));
        Click("Pick job " + club.Id);
        yield return Ready();
        Check(Picked(club.Id), "the small poster didn't move up");
        Click("Apply for job");
        yield return Ready();
        Check(Texts.Any(t => t.Contains("Waiting for replies") && t.Contains(club.Name)), "no pending application");
        bool Reply() => DataEmails.Emails.Snapshot().Any(e => e.Subject == "Job offer from " + club.Name || e.Subject == "Your application to " + club.Name);
        for (var day = 1; day <= 7; day++)
        {
            GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
            Ask("Jobs", "NewDay");
            if (day < 3) Check(!Reply(), "answer before day three");
        }
        Check(Reply(), "no answer after seven days");
    }

    internal static DataTeam QuietChoice()
    {
        var choices = JobsTests.Ids("Choices");
        Check(choices.Length >= 3 && ButtonOn("Choose job"), "no choice of three clubs on Jobs");
        return choices.Select(id => DataTeams.Get(id)).FirstOrDefault(ClubMove.IsQuietDay)
            ?? throw new TestFailed("no quiet choice among " + string.Join(", ", choices));
    }

    internal static IEnumerable<Wait> ClickChoice(DataTeam next)
    {
        if (!Picked(next.Id))
        {
            Click("Pick job " + next.Id);
            yield return Ready();
        }
        Click("Choose job");
    }

    internal static IEnumerable<Wait> Choose(DataTeam next)
    {
        foreach (var wait in ClickChoice(next)) yield return wait;
        yield return Wait.Until(() => GlobalValues.TeamId == next.Id, "the new club", 5f);
    }

    private static IEnumerable<Wait> Resign()
    {
        Situation.Clear();
        var old = GlobalValues.TeamId;
        var name = GlobalValues.DataTeam.Name;
        JobsRoundTests.StartWithQuietChoice();
        foreach (var wait in TestCommands.Run("jobspage record")) yield return wait;
        Click("Resign");
        yield return Wait.Pause(0.4f);
        var question = PopupCreator.Instance._popupYesNo;
        Check(question.gameObject.activeInHierarchy && !ButtonOn("Choose job"), "no question before leaving");
        Same(old, GlobalValues.TeamId, "left before answering");
        NativeTests.Press(question.GetComponentsInChildren<Button>().Last().GetComponent<RectTransform>());
        yield return Wait.Until(() => ButtonOn("Choose job"), "the clubs after resigning", 5f);
        Check(Situation.DayIsHeld(), "Continue didn't wait for a club");
        yield return Ready();
        var next = QuietChoice();
        foreach (var wait in Choose(next)) yield return wait;
        Check(!Situation.DayIsHeld(), "Continue still waiting after the move");
        var id = next.Id;
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        Same(id, GlobalValues.TeamId, "club after loading");
        foreach (var wait in TestCommands.Run("jobspage record pick " + old)) yield return wait;
        Check(Texts.Contains("RESIGNED") && Texts.Contains(name.ToUpperInvariant()), "missing resignation on the old poster");
        Check(!ButtonOn("Resign"), "can resign from the old club");
    }

    private static IEnumerable<Wait> Results(bool on, bool protectedManager)
    {
        Situation.Clear();
        GlobalValues.ManagerUndismissable = protectedManager;
        Set(PlusTests.Mod, "SackForResults", on);
        var team = GlobalValues.DataTeam;
        team.ERS = 100000;
        Check(AnalystEventEngine.WorldPlace(team) <= 8, "couldn't start in the top eight");
        JobsTests.Enable();
        team.ERS = DataTeam.MinERS;
        Check(AnalystEventEngine.WorldPlace(team) > 12, "the club is still close to the goal");
        var year = GlobalValues.CurrentDate.Year;
        GlobalValues.CurrentDate = new(new DateTime(year, 7, 1).Ticks);
        Ask("Jobs", "NewDay");
        bool Letter(string subject) => DataEmails.Emails.Snapshot().Any(e => e.Subject == subject);
        var sack = on && !protectedManager;
        Same(sack, Letter("Your job is at risk"), "July warning");
        GlobalValues.CurrentDate = new(new DateTime(year + 1, 1, 1).Ticks);
        Ask("Jobs", "NewDay");
        Same(sack, Letter("Choose your next club"), "January dismissal");
        if (!sack)
        {
            Check(Letter("Goal missed"), "missing ordinary year-end letter");
            yield break;
        }
        Check(Situation.DayIsHeld(), "the day passed after dismissal");
        yield return Ready();
        Check(ButtonOn("Choose job"), "Continue didn't open the choice on Jobs");
    }
}
