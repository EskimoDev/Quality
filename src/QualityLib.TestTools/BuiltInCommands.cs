using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using BepInEx;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static QualityLib.TestTools.TestCommands;

namespace QualityLib.TestTools;

internal static class BuiltInCommands
{
    private static bool _hold;
    private static int _academyPoints, _daysFinished;

    internal static int AcademyPoints
    {
        get => _academyPoints;
        set => _academyPoints = value;
    }

    internal static void Register()
    {
        Career.MinimumRankingPoints += team => team.Id == GlobalValues.DataTeam?.GetAcademyTeam()?.Id ? _academyPoints : 0;
        DayAdvance.After(Plugin.Id, () => _daysFinished++);
        DayAdvance.Before(Plugin.Id, day =>
        {
            Print($"about to leave {GlobalValues.CurrentDate.ToString("dd MMM yyyy")}{(_hold ? ", held" : "")}");
            if (_hold) day.Stop();
        });
        TestCommands.Register("hold", "hold on|off: stops the day from advancing, through the library's day hook.", a => _hold = a[0] == "on");
        TestCommands.Register("help", "Lists every command.", _ => { foreach (var (name, command) in All) Print($"{name}: {command.Help}"); });

        TestCommands.Register("hooks", "hooks [text]: lists the game functions that more than one mod changes, or every changed function whose name contains the text.", a => { foreach (var line in Hooks.Changed(string.Join(" ", a))) Print(line); });

        // Getting around
        TestCommands.Register("load", "load <slot>: opens a career, from anywhere in the game.", a => Load(a[0]));
        TestCommands.Register("menuclose", "Closes the options menu.", _ => ModMenu.Close());
        TestCommands.Register("menu", "Goes back to the main menu without saving.", _ => MainMenu());
        TestCommands.Register("fresh", "fresh [name]: puts the clean career back, or the one kept under this name, and opens it.", a => Fresh(a.FirstOrDefault()));
        TestCommands.Register("baseline", "baseline <slot> [name]: keeps the career as it was last saved as the clean one that fresh and the tests start from. With a name, as an extra one for fresh <name>.", a => CopyCareer("Save", Kept(a.ElementAtOrDefault(1)), a[0]));
        TestCommands.Register("save", "Saves the career.", _ => SaveNow());
        TestCommands.Register("until", "until <yyyy-mm-dd>: keeps skipping to this date. The club's matches get an instant result, contracts are extended and prompts are ignored.", a => Until(DateTime.ParseExact(a[0], "yyyy-MM-dd", CultureInfo.InvariantCulture)));
        TestCommands.Register("play", "play <yyyy-mm-dd>: skips to this date the way a player would. Matches get an instant result, and only the mods answer prompts, so it stops at anything they leave open.", a => Played(DateTime.Parse(a[0])));
        TestCommands.Register("hover", "hover <object>: moves the mouse onto a button for a moment, as far as the button knows, and says how its colour changes.", a => Hover(string.Join(' ', a)));
        TestCommands.Register("wait", "wait <seconds>: only needed for things no command waits for.", a => Paused(float.Parse(a[0])));
        TestCommands.Register("test", "test [start of a name]: runs the automatic tests and reports pass or fail.", Tests.RunAll);
        TestCommands.Register("tests", "Lists the automatic tests.", _ => { foreach (var name in Tests.Names) Print(name); });
        ToolTests.Register();
        TestCommands.Register("buttons", "Lists the buttons on screen.", _ => { foreach (var b in Active<Button>()) Print($"[{b.name}] '{Caption(b)}' {(b.IsInteractable() ? "" : "greyed out")}"); });
        TestCommands.Register("scrollto", "scrollto <object> <0 to 1>: scrolls the list this object is in, where 0 is the top.", a =>
        {
            var item = Active<RectTransform>().FirstOrDefault(r => r.name.Equals(a[0], StringComparison.OrdinalIgnoreCase));
            var list = item == null ? null : item.GetComponentInParent<ScrollRect>();
            if (list == null) Fail($"no list with {a[0]} is on screen");
            list!.verticalNormalizedPosition = 1f - float.Parse(a[1], CultureInfo.InvariantCulture);
        });
        TestCommands.Register("tree", "tree <object> [depth]: lists what is inside an object on screen, with sizes and layout parts.", a => Tree(a[0], a.Length > 1 ? int.Parse(a[1]) : 4));
        TestCommands.Register("click", "click <text>: presses the button with this name, or containing this text.", a => { Click(string.Join(' ', a)); return Paused(0.3f); });
        TestCommands.Register("tap", "tap <x> <y>: clicks a spot in the game, for things that are not buttons. Both go from 0 to 1, starting at the top left. Works while minimised.", a => Tap(float.Parse(a[0]), float.Parse(a[1])));
        TestCommands.Register("press", "press continue|skip: presses the game's own button.", a => Advance(a.FirstOrDefault() == "skip"));
        TestCommands.Register("slide", "slide <row> <value>: moves a mod options slider.", a => Row<Slider>(a).value = float.Parse(a[^1]));
        TestCommands.Register("type", "type <row> <word>: types into a mod options text box. Use \"\" to empty it.", a => { var box = Row<TMP_InputField>(a); box.text = Value(a[^1]); box.onEndEdit.Invoke(box.text); });
        TestCommands.Register("scroll", "scroll <0-1>: scrolls every list on screen, 1 is the top.", a => { foreach (var s in Active<ScrollRect>()) s.verticalNormalizedPosition = float.Parse(a[0]); });
        TestCommands.Register("shot", "shot <name>: saves a screenshot in BepInEx, also while minimised.", a => Shot(a[0]));
        Shots.Register();

        // Looking at the career
        TestCommands.Register("state", "Shows the date, budgets and everything waiting for an answer.", _ => State());
        TestCommands.Register("settle", "Answers waiting prompts as Continue would, without moving to the next day.", _ => Print($"day held up: {CalendarController.Instance.CheckForEvents()}"));
        TestCommands.Register("lock", "Shows whether Continue can be pressed.", _ => Lock());

        // Raising prompts through the game's own functions
        TestCommands.Register("chat", "chat <subject> <role>: a staff member raises a chat, such as chat five_star_hotel EventManager.", a => Chat(Enum.Parse<DialogSubject>(a[0]), Enum.Parse<StaffRole>(a[1])));
        TestCommands.Register("benchchat", "A player asks for playing time.", _ => TalkEventEngine.Instance.CreateDialogBySubject(DialogSubject.bench_sitting, Player(), ""));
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
            var team = Experiments.Academy();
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
            Tests.Set(a[0], a[1], Value(a[2]));
        });
    }

    internal static T[] Active<T>() where T : Component => Resources.FindObjectsOfTypeAll<T>().Where(c => c.gameObject.activeInHierarchy).ToArray();

    private static string Value(string word) => word == "\"\"" ? "" : word;

    internal static string Caption(Component c) => string.Join(" ", c.GetComponentsInChildren<TMP_Text>().Select(t => t.text)).Trim();

    internal static IEnumerable<Wait> Paused(float seconds) { yield return Wait.Pause(seconds); }

    internal static bool InMainMenu => !WorldHandover.InProgress && SceneController.Instance?.CurrentState == GameState.MainMenu && Active<MainMenuInitializer>().Length > 0;

    internal static bool InCareer => SceneController.Instance?.CurrentState == GameState.Managing && GamePages.IsOpen && CalendarController.Instance != null && !CalendarController.Instance.IsDayInProgress;

    internal static IEnumerable<Wait> MainMenu()
    {
        ModMenu.Close();
        // The old scene still reports its state while a transition is waiting to unload it.
        if (!WorldHandover.InProgress && (SceneController.Instance?.CurrentState is GameState.Managing or GameState.Simulating))
            SceneController.Instance.LoadScene(GameState.MainMenu, null);
        yield return Wait.Until(() => InMainMenu, "the main menu", 60f);
        yield return Wait.Pause(0.1f);
    }

    // The slot is idle here. Copy, restore or edit it before the first click.
    internal static IEnumerable<Wait> Load(string slot, Action? inMenu = null, string? baseline = null)
    {
        var began = Time.realtimeSinceStartup;
        var retries = 0;
        try
        {
            foreach (var wait in MainMenu()) yield return wait;
            CheckMenu();
            inMenu?.Invoke();
            if (baseline != null) CopyCareer(baseline, "Save", slot);
            if (!Directory.Exists(CareerFolder("Save", slot))) Fail($"there is no career in slot {slot}");
            CheckMenu();
            Active<MainMenuInitializer>()[0].LoadSave(slot);
            // If this gets lost, the main menu is still there, and it takes another click.
            var clicked = Time.realtimeSinceStartup;
            yield return Wait.Until(() =>
            {
                if (InMainMenu && Time.realtimeSinceStartup - clicked > 12f)
                {
                    retries++;
                    clicked = Time.realtimeSinceStartup;
                    Active<MainMenuInitializer>()[0].LoadSave(slot);
                }
                return InCareer;
            }, "the career to open", 60f);
            yield return Wait.Until(() => GameEvents.IsCareerOpen, "the career to be ready", 40f);
            yield return Wait.Pause(0.1f);
            // The loading screen still covers everything while it fades out.
            yield return Ready(() => Active<Button>().FirstOrDefault(b => b.name == "glossary") is { } page && CanClick(page), 5f);
            Print($"{GlobalValues.DataTeam.Name}, {GlobalValues.CurrentDate.ToString("dd MMM yyyy")}");
        }
        finally { Runner.Timing($"load {(baseline == null ? "slot" : "fresh")} {Time.realtimeSinceStartup - began:F2}s retries={retries}"); }
    }

    internal static IEnumerable<Wait> RestoreBaseline(string slot)
    {
        foreach (var wait in MainMenu()) yield return wait;
        CheckMenu();
        CopyCareer(Kept(null), "Save", slot);
    }

    private static void CheckMenu()
    {
        if (!InMainMenu || GameEvents.IsCareerOpen) Fail("the game hasn't left the career");
    }

    private static string Kept(string? name) => name == null ? "Baseline" : $"Baseline-{name}";

    private static void Tree(string name, int depth)
    {
        var root = name == "homepage" ? Active<HomeWindow_rd2>().FirstOrDefault()?.transform : name == "settingspage" ? Active<SettingsWindow>().FirstOrDefault()?.transform : name == "graph" ? Active<DiagramController>().FirstOrDefault()?.transform : name == "profile" ? Active<Player>().FirstOrDefault()?.transform : Active<RectTransform>().FirstOrDefault(r => r.name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (root == null) Fail($"nothing on screen is called {name}");
        Show(root!, 0);

        void Show(Transform item, int level)
        {
            var rect = item.TryCast<RectTransform>();
            var parts = item.GetComponents<Component>().Select(c => c.GetIl2CppType().Name).Where(n => n is not ("RectTransform" or "CanvasRenderer"));
            var text = item.GetComponent<TMP_Text>();
            Print($"{new string(' ', level * 2)}{item.name}{(item.gameObject.activeSelf ? "" : " (off)")} {(rect == null ? "" : FormattableString.Invariant($"{rect.rect.width:0}x{rect.rect.height:0} at {rect.anchoredPosition.x:0},{rect.anchoredPosition.y:0} anchors {rect.anchorMin.x:0.#},{rect.anchorMin.y:0.#}-{rect.anchorMax.x:0.#},{rect.anchorMax.y:0.#}"))} [{string.Join(" ", parts)}]{(text == null ? "" : FormattableString.Invariant($" '{text.text}' {text.fontSize} {text.font?.name}"))}");
            if (level < depth) for (var i = 0; i < item.childCount; i++) Show(item.GetChild(i), level + 1);
        }
    }

    internal static void SaveNow()
    {
        SlotController.AutoSave();
        SaveWriter.WaitForPendingSave();
    }

    private static IEnumerable<Wait> Hover(string name)
    {
        var button = Active<Button>().FirstOrDefault(b => b.name == name) ?? throw new TestFailed($"there is no button called {name}");
        var pointer = new PointerEventData(EventSystem.current);
        var face = button.targetGraphic;
        var before = face.canvasRenderer.GetColor();
        button.OnPointerEnter(pointer);
        yield return Wait.Pause(button.colors.fadeDuration + 0.1f);
        Print($"{name}: {before} to {face.canvasRenderer.GetColor()} in {button.colors.fadeDuration} s, picture {button.image?.overrideSprite?.name}");
        button.OnPointerExit(pointer);
        yield return Wait.Pause(button.colors.fadeDuration + 0.1f);
        if (face.canvasRenderer.GetColor() != before) Fail("the button stayed lit");
    }

    private static IEnumerable<Wait> Played(DateTime date)
    {
        for (var stuck = 0; GlobalValues.CurrentDate.Ticks < date.Ticks;)
        {
            var before = GlobalValues.CurrentDate.Ticks;
            var match = Active<PopupStartDebugMatch>().FirstOrDefault();
            if (match != null)
            {
                match.FastResult();
                yield return Wait.Pause(0.5f);
                if (match.gameObject.activeInHierarchy) match.Close();
            }
            Press("LoopContinue");
            yield return Wait.Pause(0.4f);
            yield return Wait.Until(() => !CalendarController.Instance.IsDayInProgress, "the days to finish", 600f);
            stuck = match != null || GlobalValues.CurrentDate.Ticks != before ? 0 : stuck + 1;
            if (stuck < 3) continue;
            State();
            Fail($"the day is held up on {GlobalValues.CurrentDate.ToString("dd MMM yyyy")}");
        }
    }

    /// <summary>One day and no more. A skip can pass several. The clock moves by minutes and each day starts at eight, so only the date counts.</summary>
    internal static IEnumerable<Wait> OneDay() => Until(new DateTime(GlobalValues.CurrentDate.Ticks).Date.AddDays(1), skip: false);

    /// <param name="before">Runs before each press, while everything that waits for an answer is still there.</param>
    internal static IEnumerable<Wait> Until(DateTime date, Action? before = null, bool skip = true)
    {
        var day = DayAdvance.Today;
        var since = Time.realtimeSinceStartup;

        bool Finished()
        {
            var today = DayAdvance.Today;
            if (today != day) (day, since) = (today, Time.realtimeSinceStartup);
            else if (Time.realtimeSinceStartup - since >= 180f)
            {
                try
                {
                    NewYearFacts.Show();
                    if (!CalendarController.Instance.IsDayInProgress) State();
                }
                catch (Exception e) { Print($"Could not read the whole state: {e.Message}"); }
                Fail($"the date hasn't moved for three minutes on {GlobalValues.CurrentDate.ToString("dd MMM yyyy")}");
            }
            return !CalendarController.Instance.IsDayInProgress;
        }

        while (GlobalValues.CurrentDate.Ticks < date.Ticks)
        {
            if (Active<PopupStartDebugMatch>().FirstOrDefault() is { } match)
            {
                match.FastResult();
                yield return Wait.Pause(0.3f);
                if (match.gameObject.activeInHierarchy) match.Close();
            }
            foreach (var member in GlobalValues.DataTeam.GetAllMembers().Snapshot().Concat(GlobalValues.DataTeam.GetAcademyTeam()?.GetAllMembers().Snapshot() ?? new()))
                if (member.Contract is { } contract) contract.EndDate = GlobalValues.CurrentDate.AddYears(2);
            before?.Invoke();
            Situation.Clear();
            LettersTests.AnswerAll(); // An open letter stops every skip.
            Press(skip ? "LoopContinue" : "ContinueBtn"); // On a match day this only opens the match.
            yield return Wait.Pause(0.3f);
            yield return Wait.Until(Finished, "the day to finish", 600f);
            if (!skip) yield return Ready(() => Situation.ContinueIsUsable, 2f);
            if (GlobalValues.CurrentDate.Day == 1) Print(GlobalValues.CurrentDate.ToString("dd MMM yyyy"));
        }
    }

    internal static IEnumerable<Wait> Fresh(string? name, Action? inMenu = null)
    {
        var clean = Path.Combine(SeparateSaves.Folder, Kept(name));
        var slot = Directory.Exists(clean) ? Directory.GetDirectories(clean).Select(Path.GetFileName).FirstOrDefault() : null;
        if (slot == null) Fail("there is no clean career yet. Load one, then use baseline <slot>");
        foreach (var wait in Load(slot!, inMenu, Kept(name))) yield return wait;
    }

    private static string CareerFolder(string folder, string slot)
    {
        // These folders are emptied before copying, so a path instead of a name could delete something else.
        foreach (var name in new[] { folder, slot })
            if (string.IsNullOrWhiteSpace(name) || name.Trim('.') == "" || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) Fail($"\"{name}\" is not a name");
        return Path.Combine(SeparateSaves.Folder, folder, slot);
    }

    private static void CopyCareer(string from, string to, string slot)
    {
        var (source, target) = (CareerFolder(from, slot), CareerFolder(to, slot));
        if (!Directory.Exists(source)) Fail($"there is no career in {source}");
        if (Directory.Exists(target)) Directory.Delete(target, true);
        CopyFolder(source, target);
    }

    internal static void CopyFolder(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var folder in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(target, Path.GetRelativePath(source, folder)));
        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            var copy = Path.Combine(target, Path.GetRelativePath(source, file));
            File.Copy(file, copy);
        }
    }

    // Keep the old pause when the signal is missing. Require two later frames
    // for queued events, layout and objects destroyed at the end of the frame.
    internal static Wait Ready(Func<bool> ready, float fallback)
    {
        var began = Time.realtimeSinceStartup;
        var frame = Time.frameCount;
        var seen = -1;
        return Wait.Until(() =>
        {
            if (Time.realtimeSinceStartup - began >= fallback && Time.frameCount != frame) return true;
            if (Time.frameCount == frame || !ready()) { seen = -1; return false; }
            if (seen < 0) seen = Time.frameCount;
            return Time.frameCount > seen;
        }, "the game to settle", fallback + 1f);
    }

    internal static Wait PageReady(string name, float fallback, string? next = null)
    {
        // A page can have its new name while a transition still covers the next button.
        var button = next == null ? null : Active<Button>().FirstOrDefault(b => b.name == next);
        return Ready(() => InCareer && MainWindows._instance._currentWindowName == name
            && (name != "home" || Active<HomeWindow_rd2>().Length > 0)
            && (next == null || (button != null && CanClick(button))), fallback);
    }

    internal static bool CanClick(Button button)
    {
        if (!button.gameObject.activeInHierarchy || !button.IsInteractable() || EventSystem.current == null) return false;
        var rect = button.GetComponent<RectTransform>();
        var canvas = button.GetComponentInParent<Canvas>()?.rootCanvas;
        if (canvas == null || rect == null) return false;
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        var point = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center));
        var pointer = new PointerEventData(EventSystem.current) { position = point };
        var hits = new Il2CppSystem.Collections.Generic.List<RaycastResult>();
        EventSystem.current.RaycastAll(pointer, hits);
        return hits.Count > 0 && hits[0].gameObject.transform.IsChildOf(button.transform);
    }

    /// <summary>Presses Continue or skip, and waits until the game is ready for the next press.</summary>
    internal static IEnumerable<Wait> Advance(bool skip)
    {
        var from = GlobalValues.CurrentDate.Ticks;
        var button = skip ? "LoopContinue" : "ContinueBtn";
        var began = Time.realtimeSinceStartup;
        var retries = 0;
        var finished = _daysFinished;
        var report = Skips.Last;
        bool Started() => CalendarController.Instance.IsDayInProgress || GlobalValues.CurrentDate.Ticks != from;
        bool Settled() => InCareer && GlobalValues.CurrentDate.Ticks > from && _daysFinished != finished
            && (!skip || Skips.Last != report && Skips.Last?.To == new DateTime(GlobalValues.CurrentDate.Ticks).Date)
            && (Situation.ContinueIsUsable || ModMenu.IsOpen);

        try
        {
            while (true)
            {
                Press(button);
                yield return Ready(Started, 0.5f);
                if (Started() || retries >= 1) break;
                yield return Wait.Pause(3f);
                if (Started()) break;
                retries++;
            }
            do
            {
                yield return Wait.Until(() => !CalendarController.Instance.IsDayInProgress, "the day to finish", 600f);
                yield return Ready(Settled, 0.3f);
            } while (CalendarController.Instance.IsDayInProgress);
            Print($"{new DateTime(from):dd MMM} to {GlobalValues.CurrentDate.ToString("dd MMM yyyy")}");
        }
        finally
        {
            var days = GlobalValues.CurrentDate.Ticks / TimeSpan.TicksPerDay - from / TimeSpan.TicksPerDay;
            Runner.Timing($"advance {button} days={days} {Time.realtimeSinceStartup - began:F2}s retries={retries}");
        }
    }

    private static IEnumerable<Wait> Shot(string name) => Capture(Path.Combine(Paths.BepInExRootPath, $"shot-{name}.png"));

    internal static IEnumerable<Wait> Capture(string file)
    {
        File.Delete(file);
        ScreenCapture.CaptureScreenshot(file);
        yield return Wait.Until(() => File.Exists(file) && new FileInfo(file).Length > 0, "the screenshot");
    }

    /// <summary>The game's dropdowns are not buttons. Their choices are.</summary>
    internal static bool OpenDropdown(string name)
    {
        var field = Active<StyledDropdown>().FirstOrDefault(d => d.name == name && d.IsInteractable());
        field?.OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
        return field != null;
    }

    internal static void Click(string wanted)
    {
        if (OpenDropdown(wanted)) return;
        var usable = Active<Button>().Where(b => b.IsInteractable()).ToArray();
        var button = usable.FirstOrDefault(b => b.name == wanted) ?? usable.FirstOrDefault(b => Caption(b).Contains(wanted, StringComparison.OrdinalIgnoreCase));
        if (button == null) Fail($"nothing to click is called \"{wanted}\"");
        Print($"[{button!.name}] '{Caption(button)}'");
        button.onClick.Invoke();
    }

    /// <summary>Sends the click through the game's own event system, so the mouse is never moved.</summary>
    internal static void Tap(float x, float y)
    {
        var pointer = new PointerEventData(EventSystem.current) { position = new Vector2(x * Screen.width, (1 - y) * Screen.height), button = PointerEventData.InputButton.Left, clickCount = 1 };
        var hits = new Il2CppSystem.Collections.Generic.List<RaycastResult>();
        EventSystem.current.RaycastAll(pointer, hits);
        if (hits.Count == 0) Fail("nothing there");
        var hit = hits[0].gameObject;
        pointer.pointerCurrentRaycast = pointer.pointerPressRaycast = hits[0];
        ExecuteEvents.ExecuteHierarchy(hit, pointer, ExecuteEvents.pointerDownHandler);
        ExecuteEvents.ExecuteHierarchy(hit, pointer, ExecuteEvents.pointerUpHandler);
        var clicked = ExecuteEvents.ExecuteHierarchy(hit, pointer, ExecuteEvents.pointerClickHandler);
        Print($"{hit.name}{(clicked == null ? ", which takes no clicks" : $", clicked {clicked.name}")}");
    }

    internal static void Press(string name)
    {
        var button = Active<Button>().FirstOrDefault(b => b.name == name);
        if (button == null) Fail("the button isn't on screen");
        if (!button!.IsInteractable()) Fail("the button is greyed out");
        button.onClick.Invoke();
    }

    private static T Row<T>(string[] words) where T : Component
    {
        var label = string.Join(' ', words[..^1]);
        return Active<T>().First(c => c.name == label || c.transform.parent.name == label);
    }

    internal static DataPlayer Player() => GlobalValues.DataTeam.GetAllMembers().Snapshot().Select(m => m.TryCast<DataPlayer>()).First(p => p != null)!;

    internal static void Chat(DialogSubject subject, StaffRole role)
    {
        var about = subject switch
        {
            DialogSubject.business_class_tickets or DialogSubject.five_star_hotel => GlobalValues.TeamId,
            DialogSubject.form_surge_interest => DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot().First(p => !string.IsNullOrEmpty(p.TeamId) && p.TeamId != GlobalValues.TeamId).Id,
            // As the game does. A promise that names nobody makes its check of all promises fail, every day.
            DialogSubject.technical_training_of_the_team or DialogSubject.psychology_training_of_the_team or DialogSubject.physio_training_of_the_team => GlobalValues.DataTeam.MainSquad[0],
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
        Print($"queued chats {DataTalks.Pools.Count}{(Skips.IsSkipping ? ", skipping" : "")}");
        var emails = DataEmails.Emails.Snapshot().Where(e => e.IsActive).ToList();
        foreach (var e in emails.TakeLast(8)) Print($"email: {e.Subject} ({e.Content?.GetIl2CppType().Name})");
        if (emails.Count > 8) Print($"and {emails.Count - 8} older emails");
        if (SponsorsEventEngine.Instance?.HasCompletedQuests() == true) Print("sponsor goal reward waiting");
    }
}
