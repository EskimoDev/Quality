using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using static QualityLib.TestTools.TestCommands;

namespace QualityLib.TestTools;

/// <summary>Measures how fast the game is. The frame limit is off while it runs. Compare runs on the same computer, from the same clean career.</summary>
internal static class Bench
{
    private static readonly Dictionary<string, (double Ms, int Count, double Worst)> Parts = new();
    private static readonly List<float> Frames = new();
    private static bool _on;
    private static Harmony _harmony = null!;

    internal static void Register(Harmony harmony)
    {
        _harmony = harmony;
        TestCommands.Register("bench", "bench days <count> [frames a second]|load <times>|pages|scouting <times>|statistics [times]|save <times>|frames <seconds>: measures the game's speed, without a frame limit unless you give one. On its own, measures frames for one second.", Run);
        TestCommands.Register("speed", "speed on|off|check: turns the library's speed-ups on or off, or on while checking every remembered answer.", a =>
        {
            Speed.Checking = a[0] == "check";
            Speed.FasterTransferMarket = Speed.FasterScouting = a[0] != "off";
            Speed.PauseBetweenDays = a[0] == "off" ? 1f : 0f;
            (Speed.Remembered, Speed.Different) = (0, 0);
        });
        TestCommands.Register("timing", "timing <Class.Function> ...: from now on, shows how long each call of these game functions takes.", names =>
        {
            foreach (var name in names)
            {
                var parts = name.Split('.');
                var type = typeof(GlobalValues).Assembly.GetTypes().FirstOrDefault(t => t.Name == parts[0]);
                if (type == null) throw new TestFailed($"the game has no class {parts[0]}");
                foreach (var method in AccessTools.GetDeclaredMethods(type).Where(m => m.Name == parts[1] && !m.IsGenericMethod))
                    harmony.Patch(method, prefix: new HarmonyMethod(typeof(Bench), nameof(Before)) { priority = Priority.First }, finalizer: new HarmonyMethod(typeof(Bench), nameof(Show)));
            }
        });
        TestCommands.Register("checked", "Shows what speed check found.", _ => Print($"{Speed.Remembered} remembered, {Speed.Different} different"));
        TestCommands.Register("started", "Shows how long the game took to reach the main menu.", _ => Print($"main menu after {_menuAfter:0.0} s"));
        TestCommands.Register("world", "Prints a fingerprint of every player and team, to compare two runs of the same days.", _ => World());
        TestCommands.Register("unhook", "Takes out every change QualityLib makes to the game, until the next start. Only for comparing speed.", _ => Harmony.UnpatchID(QualityLib.Plugin.Id));
        Time(harmony, typeof(SlotController), nameof(SlotController.AutoSave));
        Time(harmony, typeof(SlotController), nameof(SlotController.SafeBackup));
        Time(harmony, typeof(CalendarController), nameof(CalendarController.CheckForEvents));
        harmony.Patch(AccessTools.Method(typeof(CalendarController), nameof(CalendarController.RecordHandler)), prefix: new HarmonyMethod(typeof(Bench), nameof(Handler)));
    }

    private static void Time(Harmony harmony, Type type, string method) =>
        harmony.Patch(AccessTools.Method(type, method), prefix: new HarmonyMethod(typeof(Bench), nameof(Before)) { priority = Priority.First }, finalizer: new HarmonyMethod(typeof(Bench), nameof(After)));

    private static void Before(out long __state) => __state = Stopwatch.GetTimestamp();
    private static void After(long __state, System.Reflection.MethodBase __originalMethod) => Add(Hooks.NameOf(__originalMethod), (Stopwatch.GetTimestamp() - __state) * 1000d / Stopwatch.Frequency);

    private static void Show(long __state, System.Reflection.MethodBase __originalMethod) =>
        Print($"{__originalMethod.DeclaringType?.Name}.{__originalMethod.Name} {(Stopwatch.GetTimestamp() - __state) * 1000d / Stopwatch.Frequency:0.0} ms");

    private static void Handler(Il2CppSystem.Action action, Il2CppSystem.Diagnostics.Stopwatch watch)
    {
        if (_on) Add($"day: {action.Method?.DeclaringType?.Name}.{action.Method?.Name}", watch.Elapsed.TotalMilliseconds);
    }

    private static void Add(string part, double ms)
    {
        if (!_on) return;
        lock (Parts)
        {
            var now = Parts.GetValueOrDefault(part);
            Parts[part] = (now.Ms + ms, now.Count + 1, Math.Max(now.Worst, ms));
        }
    }

    /// <summary>A week with and without the speed-ups has to end in exactly the same world.</summary>
    internal static IEnumerable<Wait> SameResults()
    {
        var worlds = new List<string>();
        try
        {
            foreach (var on in new[] { false, true })
            {
                foreach (var wait in BuiltInCommands.Fresh(null)) yield return wait;
                Tests.Same(0.2f, Speed.PauseBetweenDays, "the pause for the speed comparison");
                (Speed.FasterTransferMarket, Speed.Checking, Speed.Remembered, Speed.Different) = (on, on, 0, 0);
                // By date, because another mod can be busy saving and ignore a press.
                long Day() => GlobalValues.CurrentDate.Ticks / TimeSpan.TicksPerDay; // The time of day can differ.
                var end = Day() + 7;
                for (var press = 0; press < 14 && Day() < end; press++)
                {
                    Situation.Clear();
                    foreach (var wait in BuiltInCommands.Advance(skip: false)) yield return wait;
                }
                Tests.Same(end, Day(), "the date after a week");
                worlds.Add(Fingerprint());
            }
            Tests.Check(Speed.Remembered > 100_000, $"only {Speed.Remembered} answers were remembered");
            Tests.Same(0, Speed.Different, "wrong answers");
            Tests.Same(worlds[0], worlds[1], "the world after a week");
        }
        finally { Speed.Checking = false; }
    }

    private static double _menuAfter;

    private static void World() => Print($"{GlobalValues.CurrentDate.ToString("dd MMM yyyy")} world {Fingerprint()}");

    /// <summary>Says whether two careers are the same, player by player and club by club.</summary>
    internal static string Fingerprint()
    {
        var text = new System.Text.StringBuilder();
        foreach (var p in DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot())
            text.Append(p.Id).Append(p.TeamId).Append(p.Rating.ToString("R")).Append(p.MentalStatus?.CurrentStatus).Append(p.PhysicalStatus?.CurrentStatus).Append(p.Contract?.EndDate.Ticks);
        foreach (var t in DataTeams.List.Cast<Il2CppSystem.Collections.Generic.List<DataTeam>>().Snapshot()) text.Append(t.Id).Append(t.ERS).Append(t.TransferBudget);
        return Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(text.ToString())))[..12];
    }

    internal static void Frame()
    {
        if (_menuAfter == 0 && SceneController.Instance?.CurrentState == GameState.MainMenu) _menuAfter = (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalSeconds;
        if (_on) Frames.Add(UnityEngine.Time.unscaledDeltaTime * 1000f);
    }

    private static IEnumerable<Wait> Run(string[] words)
    {
        var (sync, rate) = (QualitySettings.vSyncCount, Application.targetFrameRate);
        (QualitySettings.vSyncCount, Application.targetFrameRate) = (0, words.Length > 2 ? int.Parse(words[2]) : -1);
        try
        {
            var times = words.Length > 1 ? int.Parse(words[1]) : words.FirstOrDefault() == "statistics" ? 5 : 1;
            var steps = words.FirstOrDefault() switch { "days" => Days(times), "load" => Loads(times), "save" => Saves(times), "pages" => Pages(), "scouting" => Scouting(times), "statistics" => StatisticsPages(Math.Max(1, times)), "frames" or null => JustFrames(times), _ => throw new TestFailed("bench days, load, save, pages, scouting, statistics or frames") };
            foreach (var wait in steps) yield return wait;
        }
        finally
        {
            _on = false;
            (QualitySettings.vSyncCount, Application.targetFrameRate) = (sync, rate);
        }
    }

    private static Stopwatch Start()
    {
        lock (Parts) Parts.Clear();
        Frames.Clear();
        _on = true;
        return Stopwatch.StartNew();
    }

    private static string FrameTimes()
    {
        var sorted = Frames.Skip(1).OrderBy(f => f).ToList();
        return sorted.Count == 0 ? "no frames" : $"{sorted.Count} frames, average {sorted.Average():0.00} ms, slowest 1% {sorted[(int)(sorted.Count * 0.99)]:0.0} ms, worst {sorted[^1]:0} ms, {sorted.Count(f => f > 33f)} over 33 ms, {sorted.Count(f => f > 100f)} over 100 ms";
    }

    private static IEnumerable<Wait> Days(int count)
    {
        int Day() => (int)(GlobalValues.CurrentDate.Ticks / TimeSpan.TicksPerDay);
        var first = Day();
        double seconds = 0;
        long offloaded = 0, tick = 0;
        var frames = 0;
        var starts = 0;
        Start();
        while (Day() - first < count && starts < 6)
        {
            if (BuiltInCommands.Active<PopupStartDebugMatch>().FirstOrDefault() is { } match)
            {
                var result = Stopwatch.StartNew();
                match.FastResult();
                Add("instant match result", result.Elapsed.TotalMilliseconds);
                yield return Wait.Pause(0.5f);
                if (match.gameObject.activeInHierarchy) match.Close();
                starts = 0;
            }
            Situation.Clear();
            var from = Day();
            var watch = Stopwatch.StartNew();
            BuiltInCommands.Press("LoopContinue");
            var (today, frame) = (from, UnityEngine.Time.frameCount);
            yield return Wait.Pause(0.05f);
            yield return Wait.Until(() =>
            {
                if (Day() != today) { today = Day(); offloaded += CalendarController._offloadedWorkMs; tick += CalendarController._dayTickMs; }
                return !CalendarController.Instance.IsDayInProgress;
            }, "the day to finish", 600f);
            frames += UnityEngine.Time.frameCount - frame;
            starts++;
            if (Day() > from) { seconds += watch.Elapsed.TotalSeconds; starts = 0; }
            yield return Wait.Pause(0.5f);
        }
        _on = false;
        var days = Day() - first;
        Print($"{days} days in {seconds:0.0} s, {seconds / Math.Max(1, days):0.00} s a day. {frames / Math.Max(1, days)} frames a day, main thread steps {tick / Math.Max(1, days)} ms, background work {offloaded / Math.Max(1, days)} ms");
        foreach (var (part, (ms, n, worst)) in Parts.OrderByDescending(p => p.Value.Ms).Take(16)) Print($"  {ms / Math.Max(1, days),7:0.0} ms a day, worst {worst,5:0} ms, {n,4} times: {part}");
    }

    private static IEnumerable<Wait> Loads(int times)
    {
        for (var i = 0; i < times; i++)
        {
            Stopwatch? watch = null;
            foreach (var wait in BuiltInCommands.Load(SlotController.CurrentSlot, () => watch = Start())) yield return wait;
            Print($"loaded in {watch!.Elapsed.TotalSeconds:0.0} s");
        }
    }

    private static IEnumerable<Wait> Saves(int times)
    {
        for (var i = 0; i < times; i++)
        {
            var watch = Start();
            SlotController.AutoSave();
            var stopped = watch.Elapsed.TotalMilliseconds;
            SaveWriter.WaitForPendingSave();
            Print($"the game stood still for {stopped:0} ms, all written after {watch.Elapsed.TotalMilliseconds:0} ms");
            yield return Wait.Pause(0.5f);
        }
    }

    private static IEnumerable<Wait> JustFrames(int seconds)
    {
        Start();
        yield return Wait.Pause(seconds);
        Print(FrameTimes());
    }

    /// <summary>Opens Scouting and changes its order again and again, with its speed-up off and on.</summary>
    private static IEnumerable<Wait> Scouting(int times)
    {
        var before = Speed.FasterScouting;
        try
        {
            foreach (var on in new[] { false, true })
            {
                Speed.FasterScouting = on;
                var opened = new List<double>();
                for (var i = 0; i <= times; i++)
                {
                    MainWindows._instance.SwitchWindows("home");
                    yield return Wait.Pause(0.6f);
                    var watch = Stopwatch.StartNew();
                    MainWindows._instance.SwitchWindows("scouting");
                    if (i > 0) opened.Add(watch.Elapsed.TotalMilliseconds); // The first time also builds the page.
                    yield return Wait.Pause(0.6f);
                }
                Print($"scouting, faster {(on ? "on" : "off")}: average {opened.Average():0.0} ms, fastest {opened.Min():0.0} ms, slowest {opened.Max():0.0} ms, {times} times");

                var headers = BuiltInCommands.Active<PlayerScouting>()[0]._sortHeaders;
                var (sorted, draws) = (new List<double>(), 0);
                for (var i = 0; i < times; i++)
                {
                    var watch = Stopwatch.StartNew();
                    draws = ScoutingOnceTests.Drawn(() => ScoutingOnceTests.ChangeOrder(headers));
                    sorted.Add(watch.Elapsed.TotalMilliseconds);
                    yield return Wait.Pause(0.1f);
                }
                Print($"one change of the sort order, faster {(on ? "on" : "off")}: {draws} calls to MemberScouting.Refresh, average {sorted.Average():0.0} ms, fastest {sorted.Min():0.0} ms, slowest {sorted.Max():0.0} ms, {times} times");
            }
        }
        finally { Speed.FasterScouting = before; }
    }

    /// <summary>What is on the open page. Quality makes new objects when it draws, so these numbers change then.</summary>
    private static (IntPtr Page, int First, int Last) Look()
    {
        if (MainWindows._instance._currentWindow is not { } page || page == null) return default;
        if (Filled() is not { } part || part == null || part.childCount == 0) return (page.Pointer, 0, 0);
        var last = part;
        while (last.childCount > 0) last = last.GetChild(last.childCount - 1);
        return (page.Pointer, part.GetChild(0).GetInstanceID(), last.GetInstanceID());
    }

    /// <summary>What Quality put in the place of the game's Statistics page or Statistic tab.</summary>
    private static Transform? Filled()
    {
        var page = MainWindows._instance._currentWindow;
        if (page == null) return null;
        var place = page.TryCast<Player>() is { } player ? player._statistic?.transform : page.transform;
        return place == null ? null : place.Find("QualityPart");
    }

    private static UnityEngine.UI.Button InPart(string name, int at = 0)
    {
        var found = Filled()!.GetComponentsInChildren<UnityEngine.UI.Button>().Where(b => b.name == name && (name != "Row" || b.transform.parent.name == "Rows")).ToArray();
        return found.Length > 0 ? found[at % found.Length] : throw new TestFailed($"Quality's page has no {name}");
    }

    /// <summary>Clicks, and follows the page until nothing has changed for a while and everything is read.</summary>
    /// <param name="into">The time of the click itself, of the longest frame after it, and until the page was drawn. Null if it isn't measured.</param>
    private static IEnumerable<Wait> Clicked(Action click, List<(double Call, double Frame, double Drawn)>? into = null)
    {
        const double quiet = 400, longest = 30_000;
        var seen = Look();
        Frames.Clear();
        _on = into != null;
        var watch = Stopwatch.StartNew();
        click();
        var call = watch.Elapsed.TotalMilliseconds;
        var (changed, drawn, now) = (true, 0d, 0d);
        while (now < longest && (changed || now - drawn < quiet || QualityLib.Statistics.IsReading))
        {
            yield return Wait.Pause(0f);
            now = watch.Elapsed.TotalMilliseconds;
            if (changed) drawn = now; // The frame that drew it is over.
            var look = Look();
            (changed, seen) = (look != seen, look);
        }
        _on = false;
        into?.Add((call, Frames.Skip(1).DefaultIfEmpty(0f).Max(), drawn)); // The first one is the frame of the click.
    }

    private static bool _watched;

    /// <summary>Opens the Statistics page and a player's Statistic tab in every way a player does, next to some of the game's own pages.</summary>
    private static IEnumerable<Wait> StatisticsPages(int times)
    {
        if (!_watched)
        {
            _watched = true;
            Time(_harmony, typeof(PlayersStatsView), nameof(PlayersStatsView.FillPlayerStatContexts));
            Time(_harmony, typeof(PlayersStatsView), nameof(PlayersStatsView.Renew));
            Time(_harmony, typeof(StatisticTeams), nameof(StatisticTeams.FillTeams));
            Time(_harmony, typeof(StatisticTeams), nameof(StatisticTeams.Renew));
            Time(_harmony, typeof(PlayerStatsView), nameof(PlayerStatsView.Setup));
            Time(_harmony, typeof(RatingLabels), nameof(RatingLabels.OnPlayer));
            Time(_harmony, typeof(GameParts), nameof(GameParts.Tick));
        }
        var players = DataTeams.ERSTable().Snapshot().Take(10).SelectMany(t => t.GetMainSquadPlayers().Snapshot()).ToList();
        if (players.Count < 2) throw new TestFailed("the best teams have no players");
        DataPlayer Someone(int at) => players[at % players.Count];
        void Open(string name) => MainWindows._instance.SwitchWindows(name);
        void Home() => Open("home");
        void Tab(Func<Player, PlayerButtonTopmenu> which) => which(MainWindows._instance._player.Cast<Player>()).GetComponentInChildren<UnityEngine.UI.Button>(true).onClick.Invoke();
        void Attributes() => Tab(p => p._attributesButton);
        void Statistic() => Tab(p => p._statisticButton);
        const int same = 0;

        var steps = new List<(string Name, Action<int>[] Before, Action<int> Click)>
        {
            ("Home", new Action<int>[] { _ => Open("glossary") }, _ => Home()),
            ("Squad", new Action<int>[] { _ => Home() }, _ => Open("squad")),
            ("Tournaments", new Action<int>[] { _ => Home() }, _ => Open("tournaments")),
            ("Statistics", new Action<int>[] { _ => Home() }, _ => Open("statistic")),
            ("a player on Attributes", new Action<int>[] { _ => Home() }, _ => GamePages.OpenPlayer(Someone(same))),
            ("their tab Statistic", new Action<int>[] { _ => Home(), _ => GamePages.OpenPlayer(Someone(same)) }, _ => Statistic()),
            ("the tab again", new Action<int>[] { _ => Attributes() }, _ => Statistic()),
            ("the tab, other player", new Action<int>[] { _ => Home(), i => GamePages.OpenPlayer(Someone(i + 1)) }, _ => Statistic()),
        };

        Print($"milliseconds, {times} times after a first one    the click: first, middle, worst    longest frame after it    until drawn");
        for (var at = 0; at < steps.Count; at++)
        {
            var (name, before, click) = steps[at];
            var found = new List<(double Call, double Frame, double Drawn)>();
            for (var i = 0; i <= times; i++)
            {
                var round = i;
                foreach (var step in before)
                    foreach (var wait in Clicked(() => step(round))) yield return wait;
                if (i <= 1) lock (Parts) Parts.Clear(); // The first time has its own causes.
                foreach (var wait in Clicked(() => click(round), found)) yield return wait;
            }
            string Three(Func<(double Call, double Frame, double Drawn), double> of)
            {
                var again = found.Skip(1).Select(of).OrderBy(ms => ms).ToList();
                return $"{of(found[0]),6:0.0} {again[again.Count / 2],6:0.0} {again[^1],6:0.0}";
            }
            Print($"{name,-24} {Three(f => f.Call)}  |  {Three(f => f.Frame)}  |  {Three(f => f.Drawn)}");
            foreach (var (part, (ms, n, worst)) in Parts.Where(p => p.Value.Ms / times >= 0.1).OrderByDescending(p => p.Value.Ms).ToList())
                Print($"    {ms / times,6:0.0} ms each time, worst {worst,6:0.0} ms, {n,5} calls: {part}");
            if (name != "Statistics" || Filled() == null) continue;
            // Only Quality's own page has these.
            steps.Add(("a row in Players", new Action<int>[] { i => { if (i == 0) Open("statistic"); }, i => { if (i == 0) InPart("Tab Players").onClick.Invoke(); } }, i => InPart("Row", i + 1).onClick.Invoke()));
            steps.Add(("another tab of the page", Array.Empty<Action<int>>(), i => InPart(i % 2 == 0 ? "Tab Teams" : "Tab Players").onClick.Invoke()));
        }
        foreach (var wait in Clicked(Home)) yield return wait;
    }

    private static IEnumerable<Wait> Pages()
    {
        foreach (var again in new[] { false, true })
            foreach (var name in GamePages.Names.Keys.Append("organization").Append("player"))
            {
                MainWindows._instance.SwitchWindows(name == "home" ? "glossary" : "home");
                yield return Wait.Pause(0.6f);
                var watch = Start();
                if (name == "player") GamePages.OpenPlayer(GlobalValues.DataTeam.GetMainSquadPlayers()[0]);
                else MainWindows._instance.SwitchWindows(name);
                var opened = watch.Elapsed.TotalMilliseconds;
                yield return Wait.Pause(0.7f);
                Print($"{name,-13} {(again ? "again" : "first")}: call {opened,5:0} ms, then {FrameTimes()}");
                if (again) continue;
                foreach (var list in BuiltInCommands.Active<UnityEngine.UI.ScrollRect>().Where(l => l.content != null && l.content.rect.height > l.viewport?.rect.height * 1.5f).Take(2))
                {
                    Start();
                    for (var step = 0; step < 40; step++) { list.verticalNormalizedPosition = 1f - step / 40f; yield return Wait.Pause(0f); }
                    Print($"{name,-13} scrolling {list.name}: {FrameTimes()}");
                }
            }
    }
}
