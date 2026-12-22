using System;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static QualityLib.TestTools.TestCommands;

namespace QualityLib.TestTools;

internal static class BuiltInCommands
{
    private static bool _hold;
    private static int _academyPoints;

    internal static void Register()
    {
        Career.MinimumRankingPoints += team => team.Id == GlobalValues.DataTeam?.GetAcademyTeam()?.Id ? _academyPoints : 0;
        DayAdvance.Before(Plugin.Id, day =>
        {
            Print($"about to leave {GlobalValues.CurrentDate.ToString("dd MMM yyyy")}{(_hold ? ", held" : "")}");
            if (_hold) day.Stop();
        });
        TestCommands.Register("hold", "hold on|off: stops the day from advancing, through the library's day hook.", a => _hold = a[0] == "on");
        TestCommands.Register("help", "Lists every command.", _ => { foreach (var (name, command) in All) Print($"{name}: {command.Help}"); });

        // Getting around
        TestCommands.Register("load", "load <slot>: opens a career from the main menu.", a => Resources.FindObjectsOfTypeAll<MainMenuInitializer>()[0].LoadSave(a[0]));
        TestCommands.Register("buttons", "Lists the buttons on screen.", _ => { foreach (var b in Active<Button>()) Print($"[{b.name}] '{Caption(b)}' {(b.IsInteractable() ? "" : "greyed out")}"); });
        TestCommands.Register("click", "click <text>: presses the button with this name, or containing this text.", a => Click(string.Join(' ', a)));
        TestCommands.Register("tap", "tap <x> <y>: clicks a spot in the game, for things that are not buttons. Both go from 0 to 1, starting at the top left. Works while minimised.", a => Tap(float.Parse(a[0]), float.Parse(a[1])));
        TestCommands.Register("press", "press continue|skip: presses the game's own button.", a => Press(a.FirstOrDefault() == "skip" ? "LoopContinue" : "ContinueBtn"));
        TestCommands.Register("slide", "slide <row> <value>: moves a mod options slider.", a => Row<Slider>(a).value = float.Parse(a[^1]));
        TestCommands.Register("type", "type <row> <word>: types into a mod options text box. Use \"\" to empty it.", a => { var box = Row<TMP_InputField>(a); box.text = Value(a[^1]); box.onEndEdit.Invoke(box.text); });
        TestCommands.Register("scroll", "scroll <0-1>: scrolls every list on screen, 1 is the top.", a => { foreach (var s in Active<ScrollRect>()) s.verticalNormalizedPosition = float.Parse(a[0]); });
        TestCommands.Register("shot", "shot <name>: saves a screenshot in BepInEx, also while minimised.", a => ScreenCapture.CaptureScreenshot(Path.Combine(Paths.BepInExRootPath, $"shot-{a[0]}.png")));

        // Looking at the career
        TestCommands.Register("state", "Shows the date, budgets and everything waiting for an answer.", _ => State());
        TestCommands.Register("settle", "Answers waiting prompts as Continue would, without moving to the next day.", _ => Print($"day held up: {CalendarController.Instance.CheckForEvents()}"));
        TestCommands.Register("lock", "Shows whether Continue can be pressed.", _ => Lock());

        // Raising prompts through the game's own functions
        TestCommands.Register("chat", "chat <subject> <role>: a staff member raises a chat, such as chat five_star_hotel EventManager.", a => Chat(Enum.Parse<DialogSubject>(a[0]), Enum.Parse<StaffRole>(a[1])));
        TestCommands.Register("bench", "A player asks for playing time.", _ => TalkEventEngine.Instance.CreateDialogBySubject(DialogSubject.bench_sitting, Player(), ""));
        TestCommands.Register("ignore", "Closes every open chat unanswered.", _ => { foreach (var t in DataTalks.Talks.Snapshot().Where(t => !t.IsEnd)) DataTalks.IgnoreTalk(t); });
        TestCommands.Register("lawsuit", "Sends a legal case.", _ => LawsuitEventEngine.Instance.SendLawsuit());
        TestCommands.Register("bonus", "Sends the monthly media revenue.", _ => FinancesEventEngine.Instance.SendMonthlyBonus());
        TestCommands.Register("sponsorincome", "Completes every sponsor goal, unclaimed, and sends the sponsor income.", _ =>
        {
            foreach (var goal in GlobalValues.DataTeam.GetSponsors().Snapshot().SelectMany(s => s.SponsorQuests.Snapshot()))
            {
                goal.IsCompleted = true;
                goal.IsClaimed = false;
            }
            SponsorsEventEngine.Instance.SendPassiveIncome();
        });
        TestCommands.Register("clearemails", "Clears every email that holds up the day.", _ => { foreach (var e in DataEmails.Emails.Snapshot().Where(e => e.IsActive)) DataEmails.Deactivate(e); });
        TestCommands.Register("tournaments", "Lists scheduled tournaments and which team each would invite.", _ =>
        {
            var academy = GlobalValues.DataTeam.GetAcademyTeam();
            foreach (var t in Invitations.Scheduled.OrderBy(t => t.DateRegistration.Ticks))
                Print($"{t.Id} {t.Name} ({t.TierRow}) {t.State}, opens {t.DateRegistration.ToString("dd MMM")}, starts {t.DateStart.ToString("dd MMM")}, ends {t.DateEnd.ToString("dd MMM")}"
                    + $"{(Invitations.WouldInvite(t, GlobalValues.DataTeam) ? ", main" : "")}{(academy != null && Invitations.WouldInvite(t, academy) ? ", academy" : "")}{(t.IsParticipant ? ", MAIN IS IN" : "")}{(t.IsAcademyParticipant ? ", ACADEMY IS IN" : "")}");
        });
        TestCommands.Register("teams", "Shows ranking, skill, morale and fitness for the main team and academy.", _ =>
        {
            foreach (var team in new[] { GlobalValues.DataTeam, GlobalValues.DataTeam.GetAcademyTeam() }.Where(t => t != null))
            {
                Print($"{team.Name}: {team.ERS} points, ranked {DataTeams.GetFullSquadERSPlace(team)}");
                foreach (var m in team.GetAllMembers().Snapshot())
                    Print($"  {m.RawRole} rating {m.Rating:0.0}{(m.TryCast<DataPlayer>() is { } p ? $", potential {p.Potential:0.00}" : "")}, {m.MentalStatus?.CurrentStatus}, {m.PhysicalStatus?.CurrentStatus}");
            }
        });
        TestCommands.Register("academy", "academy <ers>: gives the club an academy with five free agents if it has none, and holds its ranking points at this number or more.", a =>
        {
            var team = GlobalValues.DataTeam.GetAcademyTeam();
            if (team == null) FinancesEventEngine.Instance.CreateOwnAcademy(team = new DataTeam { Name = "Test Academy", Description = "" });
            foreach (var player in DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot()
                         .Where(p => string.IsNullOrEmpty(p.TeamId)).Take(Math.Max(0, 5 - team.MainSquad.Count))) team.AddUser(player);
            _academyPoints = int.Parse(a[0]);
            Career.RefreshRanking();
            Print($"{team.Name} is ranked {DataTeams.GetFullSquadERSPlace(team)}");
        });
        TestCommands.Register("invites", "Lists the invitations waiting for an answer.", _ =>
        {
            foreach (var i in Invitations.Pending) Print($"{(i.ForAcademy ? "academy" : "main")}: {i.Tournament.Name} ({i.Tournament.TierRow}), can register {i.CanRegister}");
        });
        TestCommands.Register("invite", "invite <tournament id> main|academy: opens registration and sends the invitation.", a =>
        {
            var t = Invitations.Scheduled.First(t => t.Id == a[0]);
            t.State = TournamentState.Registration;
            if (a[1] == "academy") TournamentEngine.Instance.SendAcademyInviteEmail(t);
            else TournamentEngine.Instance.SendInviteEmail(t);
        });
        TestCommands.Register("add", "add <budget> <amount>: such as add UNALLOCATED 5000.", a =>
        {
            DataFinances.Club.Add(Enum.Parse<BudgetType>(a[0]), int.Parse(a[1]));
            DataFinances.OnChangeBudget?.Invoke();
        });
        TestCommands.Register("set", "set <plugin id> <key> <value>: changes a mod's setting. Use Section:Key if sections share a key.", a =>
        {
            var config = ((BasePlugin)IL2CPPChainloader.Instance.Plugins[a[0]].Instance).Config;
            var name = a[1].Split(':'); // "Section:Key" when two sections share a key. The start of the section is enough.
            foreach (var key in config.Keys.Where(k => k.Key == name[^1] && (name.Length == 1 || k.Section.StartsWith(name[0]))).ToArray()) config[key].SetSerializedValue(Value(a[2]));
            DayAdvance.Refresh();
            if (CalendarController.Instance != null) CalendarController.Instance.SetButtonActive(false);
        });
    }

    internal static T[] Active<T>() where T : Component => Resources.FindObjectsOfTypeAll<T>().Where(c => c.gameObject.activeInHierarchy).ToArray();

    private static string Value(string word) => word == "\"\"" ? "" : word;

    private static string Caption(Component c) => string.Join(" ", c.GetComponentsInChildren<TMP_Text>().Select(t => t.text)).Trim();

    private static void Click(string wanted)
    {
        var usable = Active<Button>().Where(b => b.IsInteractable()).ToArray();
        var button = usable.FirstOrDefault(b => b.name == wanted) ?? usable.FirstOrDefault(b => Caption(b).Contains(wanted, StringComparison.OrdinalIgnoreCase));
        if (button == null) { Print("NOT FOUND"); return; }
        Print($"[{button.name}] '{Caption(button)}'");
        button.onClick.Invoke();
    }

    /// <summary>Sends the click through the game's own event system, so the mouse is never moved.</summary>
    private static void Tap(float x, float y)
    {
        var pointer = new PointerEventData(EventSystem.current) { position = new Vector2(x * Screen.width, (1 - y) * Screen.height), button = PointerEventData.InputButton.Left, clickCount = 1 };
        var hits = new Il2CppSystem.Collections.Generic.List<RaycastResult>();
        EventSystem.current.RaycastAll(pointer, hits);
        if (hits.Count == 0) { Print("nothing there"); return; }
        var hit = hits[0].gameObject;
        pointer.pointerCurrentRaycast = pointer.pointerPressRaycast = hits[0];
        ExecuteEvents.ExecuteHierarchy(hit, pointer, ExecuteEvents.pointerDownHandler);
        ExecuteEvents.ExecuteHierarchy(hit, pointer, ExecuteEvents.pointerUpHandler);
        var clicked = ExecuteEvents.ExecuteHierarchy(hit, pointer, ExecuteEvents.pointerClickHandler);
        Print($"{hit.name}{(clicked == null ? ", which takes no clicks" : $", clicked {clicked.name}")}");
    }

    private static void Press(string name)
    {
        var button = Active<Button>().First(b => b.name == name);
        if (button.IsInteractable()) button.onClick.Invoke();
        else Print("GREYED OUT");
    }

    private static T Row<T>(string[] words) where T : Component
    {
        var label = string.Join(' ', words[..^1]);
        return Active<T>().First(c => c.name == label || c.transform.parent.name == label);
    }

    private static DataPlayer Player() => GlobalValues.DataTeam.GetAllMembers().Snapshot().Select(m => m.TryCast<DataPlayer>()).First(p => p != null)!;

    private static void Chat(DialogSubject subject, StaffRole role)
    {
        var about = subject switch
        {
            DialogSubject.business_class_tickets or DialogSubject.five_star_hotel => GlobalValues.TeamId,
            DialogSubject.form_surge_interest => DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot().First(p => !string.IsNullOrEmpty(p.TeamId) && p.TeamId != GlobalValues.TeamId).Id,
            _ => "",
        };
        TalkEventEngine.Instance.CreateDialogBySubject(subject, DataStaffs.GetMyStaffByRole(role), about);
    }

    private static void Lock() => Print($"{GlobalValues.CurrentDate.ToString("dd MMM yyyy")}, Continue {(CalendarController.Instance.IsContinueInteractable ? "usable" : "greyed out")}");

    private static void State()
    {
        Lock();
        var c = DataFinances.Club;
        Print($"transfers {c.TransferBudget:N0}, wages {c.WageBudget:N0}, operating {c.OperationalBudget:N0}, marketing {c.MarketingBudget:N0}, unallocated {c.UnlocatedBudget:N0}");
        foreach (var t in DataTalks.Talks.Snapshot().Where(t => !t.IsEnd)) Print($"chat from {t.User?.Name}: {t.Messages[t.Messages.Count - 1].Message?.Text}");
        Print($"queued chats {DataTalks.Pools.Count}");
        var emails = DataEmails.Emails.Snapshot().Where(e => e.IsActive).ToList();
        foreach (var e in emails.TakeLast(8)) Print($"email: {e.Subject} ({e.Content?.GetIl2CppType().Name})");
        if (emails.Count > 8) Print($"and {emails.Count - 8} older emails");
        if (SponsorsEventEngine.Instance?.HasCompletedQuests() == true) Print("sponsor goal reward waiting");
    }
}
