using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.CupScreens;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;
using static QualityLib.TestTools.WorldCupTests;

namespace QualityLib.TestTools;

/// <summary>
/// World Cup matches in the game's own live match, played by code. A whole match takes minutes even at twelve times the speed, so only one is
/// among the tests. The command plays a best of three, or a match of two other countries.
/// </summary>
internal static class CupLiveTests
{
    internal const string One = PlusTests.Plus + ".cup-live.one", Two = PlusTests.Plus + ".cup-live.two";
    private static int[] _score = Array.Empty<int>(); // Of the last map, as the match screen has it.

    internal static void Register()
    {
        TestCommands.Register("cswclive", "cswclive own|watch|knockout|masters: plays a CSWC match live by itself. Use a test career, which starts over afterwards.",
            words => LoanContractDateTests.WithCleanCareer(() => Staged(() => Command(words.FirstOrDefault() ?? ""))));
        Add("a whole match, coached", () => Whole(true));
        Add("left with the technical loss, with saves asked for", () => Interrupted(true));
        Add("closed halfway, with saves asked for", () => Interrupted(false));
        Add("a technical loss in a best of three", LostSeries);
        Add("a watched result counts once", Once);
        Add("no watching without its hooks", Unhooked);
        Add("failed handover", FailedScene);
        Add("an injury during the match", HurtInMatch);
        Add("failed kickoff save", FailedSave);
        Add("leftovers in a save", Leftovers);

        static void Add(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("world cup live: " + name, PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(() => Staged(run)), fresh: true);
    }

    private static IEnumerable<Wait> Staged(Func<IEnumerable<Wait>> run)
    {
        try
        {
            StageCup(true);
            foreach (var wait in run()) yield return wait;
        }
        finally { Restore(); CloseMessages(); }
    }

    /// <summary>Set by the command only: pictures of the veto, a round and the end screen.</summary>
    private static string _picture = "";
    private static readonly HashSet<string> _pictures = new();

    private static IEnumerable<Wait> Command(string what)
    {
        Check(what is "own" or "watch" or "knockout" or "masters", "use own, watch, knockout or masters");
        _pictures.Clear();
        _picture = what;
        if (what == "masters")
        {
            Restore();
            StageCup(true, masters: true);
            Date = MastersFirst;
            Ask("CupPage", "ShowEvent", Choice("CupEvent", "Masters"));
        }
        if (what == "watch") AccessTools.Field(Of("CupEdition"), "Coach").SetValue(Cup, "");
        if (what == "knockout")
        {
            foreach (var day in WideDays.Where(d => d <= 6))
            {
                Date = OnDay(day);
                if (day < 6) PlayDay();
            }
            Ask("CupPage", "Refresh");
        }
        foreach (var wait in Whole(Call(Cup, "OurDay", Day) is true)) yield return wait;
        TestCommands.Print("played live, and the career is unchanged");
    }

    internal static object? Loan =>AccessTools.Field(Of("CupLive"), "_loan").GetValue(null);
    private static int Day => (int)Call(Cup, "DayOf", Date)!; // As the results count it.
    private static int Played => Rows(Cup, "Results").Cast<object>().Count(m => (int)Field(m, "Day") == Day);
    internal static bool IsThere(string id) => DataTeams.Instance._dataDict.ContainsKey(id) || TeamStatsDatabase.Instance._dataDict.ContainsKey(id);
    private static StrategyManager Manager => StrategyPersistance.Instance._strategyManager;

    private static string Facts(StrategyManager of) => $"{of._nextIdIndex}/{of.usageStats?.records?.Count}/" +
        string.Join(",", of.tactics?.Select(t => $"{t.id} {t.name} {t.bombCarrierPlayerId}") ?? Array.Empty<string>()) + "/" +
        string.Join(",", of.strategies?.Select(s => $"{s.id} {s.name} {string.Join(" ", s.fullBuyRoundSetup ?? Array.Empty<string>())}") ?? Array.Empty<string>());

    /// <summary>The game makes new dice whenever it loads the career's pages, also after a match of the club.</summary>
    internal static void CheckCareer(Dictionary<string, string> before)
    {
        foreach (var (key, value) in WorldCupSnapshot.Take()) Check(key == "dice" || before[key] == value, $"The live match changed {key}.");
    }

    private static void CheckGivenBack(StrategyManager manager, string facts)
    {
        // At once, while the career is still loading. Each save after that counts the club's tactics on by itself.
        Check(!IsThere(One) && !IsThere(Two), "a national team is still there");
        Check(GlobalValues.CurrentMatch == null && GlobalValues.SuspendedUserMatch == null && !GlobalValues.WatchingMatch, "the match is still there");
        Check(Manager.Pointer == manager.Pointer, "the club didn't get its strategies back");
        Same(facts, Facts(manager), "the club's strategies, tactics and their use");
    }

    private static IEnumerable<Wait> Start()
    {
        foreach (var wait in CupPageTests.Open("Match day")) yield return wait;
        NativeTests.Press(Named("Cup watch").First());
        Check(Loan != null, "the button started nothing");
        Check(IsThere(One) && IsThere(Two), "there are no national teams");
        CheckMaps(DataTeams.Get(One), Field(Loan!, "First"));
        CheckMaps(DataTeams.Get(Two), Field(Loan!, "Second"));
        yield return Wait.Until(() => Loan == null || !WorldHandover.InProgress && Active<SimulationMod>().Length > 0, "the live match", 65f);
        Check(Loan != null, "the match was stopped as it started");
    }

    private static void CheckMaps(DataTeam team, object country)
    {
        var levels = (Dictionary<int, float>)Field(country, "Training");
        foreach (var map in MapPractice.All) Same(levels[(int)map], team.MapTraining[map], $"live training on {map}");
        var bans = team.PermaBanMaps.Snapshot();
        var picks = team.PermaPickMaps.Snapshot();
        if (Field(country, "Country").Equals(Field(Cup, "Coach")))
        {
            Check(bans.SequenceEqual(new[] { (MapType)(int)Field(Cup, "Ban"), (MapType)(int)Field(Cup, "Ban2") }), "our live bans");
            Check(picks.SequenceEqual(new[] { (MapType)(int)Field(Cup, "Pick"), (MapType)(int)Field(Cup, "Pick2") }), "our live picks");
            return;
        }
        float Level(MapType map) => levels[(int)map];
        var ranked = MapPractice.Pool.Distinct().Select(Level).OrderBy(v => v).ToList();
        Check(bans.Select(Level).SequenceEqual(ranked.Take(3)), "live bans should start with the weakest map");
        Check(picks.Select(Level).SequenceEqual(ranked.AsEnumerable().Reverse().Take(3)), "live picks should start with the strongest map");
    }

    private static IEnumerable<Wait> Whole(bool coached)
    {
        var (club, manager) = (GlobalValues.TeamId, Manager);
        var before = WorldCupSnapshot.Take();
        var facts = Facts(manager);
        foreach (var wait in Start()) yield return wait;
        Same(facts, Facts(manager), "club tactics at kickoff");
        var sim = Active<SimulationMod>().Single();
        Same(coached, !sim.isWatching, "coaching");
        Same(club, GlobalValues.TeamId, "the club during the match");
        Check(sim.strategyManager.Pointer != manager.Pointer, "the match uses the club's own strategies");
        Check(MatchStatsRecorder._instance == null, "the match is recorded for the career");
        Same(Read<bool>(Cup, "IsMasters") ? "Nations Masters" : "CSWC", sim.ui.tourneyNameTxt.text, "the name of the match");

        foreach (var wait in Play(sim)) yield return wait;
        CheckGivenBack(manager, facts);
        yield return Wait.Until(() => InCareer && Played > 0, "the result in the CSWC", 65f);
        yield return Wait.Until(() => AccessTools.Field(Of("CupLive"), "_completed").GetValue(null) == null, "the result save", 10f);
        var saved = Make("CupBook", File.ReadAllText(CupPath));
        Same(Saved(Rows(Cup, "Results")), Saved(Rows(Field(saved, "Current"), "Results")), "result on disk before another save");
        Same(facts, Facts(manager), "club tactics after the result save");

        var games = Read<bool>(Cup, "IsMasters") ? 4 : Day switch { -2 => FirstRound(Cup), -1 => SecondRound(Cup), <= 4 => 16, 5 => 8, 6 => 4, 7 => 2, _ => 1 };
        Same(games, Played, "matches of the day");
        var maps = Rows(Cup, "Results").Cast<object>().Select(m => Rows(m, "Maps")).Where(m => m.Count > 0).ToList();
        var ours = maps.Where(m => (int)Field(m[m.Count - 1]!, "A") == _score[0] && (int)Field(m[m.Count - 1]!, "B") == _score[1]).ToList();
        Check(ours.Count > 0, $"no match ended {_score[0]}-{_score[1]}");
        foreach (var map in ours.SelectMany(m => m.Cast<object>())) Same(10, Rows(map, "Players").Count, "players with figures");
        if (coached)
        {
            var own = Rows(Rows(Cup, "Results").Cast<object>().Single(m => (int)Field(m, "Day") == Day && Call(m, "Has", Field(Cup, "Coach")) is true), "Maps");
            Same($"{_score[0]}-{_score[1]}", $"{Field(own[own.Count - 1]!, "A")}-{Field(own[own.Count - 1]!, "B")}", "the last map of our match");
        }
        Check(Field(Cup, "Live") == null, "the result waits to be counted again");
        yield return Wait.Until(() => Named("Cup score").Length == 1, "the window of the match", 10f);
        (AccessTools.Field(Of("CupMatch"), "_open").GetValue(null) as NativeWindow)?.Close();
        Ask("WorldCup", "Calculate", Cup, Date);
        Pass(new DayAdvancing());
        Same(games, Played, "matches after Continue");
        CheckCareer(before);
    }

    /// <param name="loss">With the game's own exit, which is a technical loss. Otherwise without it, as when the game closes.</param>
    private static IEnumerable<Wait> Interrupted(bool loss)
    {
        var (club, manager) = (GlobalValues.TeamId, Manager);
        var before = WorldCupSnapshot.Take();
        var facts = Facts(manager);
        foreach (var wait in Start()) yield return wait;
        Same(facts, Facts(manager), "club tactics before early exit");
        var sim = Active<SimulationMod>().Single();
        foreach (var wait in Play(sim, rounds: 1)) yield return wait;
        Check(Loan != null, "the match ended by itself, so this proves nothing");

        // Everything that writes the career or the club's tactics.
        var files = new[] { Path.Combine(BackupStorage.GetSlotPath(SlotController.CurrentSlot), "SlotData.mpack"), MessagePackStorage.GetMsgPackPath("TacticsData_AllCustomTactics"),
            MessagePackStorage.GetMsgPackPath("TacticsData_NextCustomNumber"), MessagePackStorage.GetMsgPackPath("TacticsData_UsageStats") }.Where(File.Exists).ToArray();
        string Written() => string.Join(",", files.Select(f => File.GetLastWriteTimeUtc(f).Ticks));
        var (written, writes) = (Written(), AutosaveTests.Writes());
        SaveNow();
        StrategyPersistance.Instance.Save();
        StrategyPersistance.Instance.SaveUsageStats();
        yield return AutosaveTests.WriterIdle();
        Same(writes, AutosaveTests.Writes(), "saves during the match");
        Same(written, Written(), "files after saves during the match");
        Same(facts, Facts(manager), "the club's tactics after saves during the match");

        // What a crash now would leave: the save from before the match.
        var disk = Field(Make("CupBook", File.ReadAllText(CupPath)), "Current");
        Check(Rows(disk, "Results").Count == 0 && Field(disk, "Live") == null && Call(disk, "OurDay", Day) is true, "the match can't be played again after a crash");

        if (loss) sim.ReturnToMainGame(false); // "Exit with technical loss" in the menu of the match.
        else SceneController.Instance.LoadScene(GameState.Managing, null);
        yield return Wait.Until(() => Loan == null, "the career to get everything back", 10f);
        CheckGivenBack(manager, facts);
        Same(club, GlobalValues.TeamId, "the club");
        yield return Wait.Until(() => InCareer && !WorldHandover.InProgress, "the career", 65f);
        if (loss)
        {
            foreach (var wait in Lost(before)) yield return wait;
            yield break;
        }
        yield return Wait.Until(() => Messages.Count > 0, "the message about the match", 20f);
        Same(0, Played, "results of a match that was left");
        Check(Field(Cup, "Live") == null, "a match that was left has a result");
        CheckCareer(before);

        written = Written();
        SaveNow();
        Check(Written() != written, "the career can't be saved after the match");
        Ask("WorldCup", "Calculate", Cup, Date);
        Ask("WorldCup", "Calculate", Cup, Date);
        Pass(new DayAdvancing());
        Same(FirstRound(Cup), Played, "matches after calculating it");
        (AccessTools.Field(Of("CupMatch"), "_open").GetValue(null) as NativeWindow)?.Close();
    }

    /// <summary>Back in the career after a technical loss in the first round.</summary>
    private static IEnumerable<Wait> Lost(Dictionary<string, string> before)
    {
        yield return Wait.Until(() => Played > 0, "the loss in the CSWC", 20f);
        yield return Wait.Until(() => AccessTools.Field(Of("CupLive"), "_completed").GetValue(null) == null, "the result save", 10f);
        yield return Wait.Until(() => Named("Cup score").Length == 1, "the window of the match", 20f);
        var coach = (string)Field(Cup, "Coach");
        object Ours() => Rows(Cup, "Results").Cast<object>().Single(m => (int)Field(m, "Day") == Day && Call(m, "Has", coach) is true);
        var lost = Saved(Ours());
        Check(Field(Ours(), "TechnicalLoss") is true && !Read<bool>(Ours(), "IsWalkover"), "the exit wasn't recorded as a technical loss");
        Same(coach, Read<string>(Ours(), "Loser"), "the loser");
        Same(0, Rows(Ours(), "Maps").Count, "maps with figures, when none was finished");
        Same((string)Field(Ours(), "One") == coach ? "0 – 1" : "1 – 0", Named("Cup score").Single().GetComponentInChildren<TMPro.TMP_Text>().text, "the score");
        (AccessTools.Field(Of("CupMatch"), "_open").GetValue(null) as NativeWindow)?.Close();
        Same(Saved(Rows(Cup, "Results")), Saved(Rows(Field(Make("CupBook", File.ReadAllText(CupPath)), "Current"), "Results")), "results on disk");

        // The day has its results, and nothing brings them again.
        Ask("WorldCup", "Calculate", Cup, Date);
        var leaving = new DayAdvancing();
        Pass(leaving);
        Check(!leaving.Stopped, "Continue still stops after the loss");
        Same(FirstRound(Cup), Played, "matches of the day");
        Same(lost, Saved(Ours()), "our match after Continue");
        Same(1, Letters.Count(e => e.Author.AuthorId.EndsWith("." + Day)), "daily reports");
        Check(Field(Cup, "Live") == null, "the loss waits to be counted again");
        CheckCareer(before);
    }

    /// <summary>A quarter-final of the Nations Masters, left after a map that was won. The result is made up, because a whole map takes minutes.</summary>
    private static IEnumerable<Wait> LostSeries()
    {
        Restore();
        StageCup(true, masters: true);
        Date = MastersFirst;
        var (cup, coach) = (Cup, (string)Field(Cup, "Coach"));
        var game = ((System.Collections.IEnumerable)Call(cup, "Games", 6)!).Cast<object>()
            .Select(g => (One: (string)Field(Field(g, "Item1"), "Country"), Two: (string)Field(Field(g, "Item2"), "Country"))).Single(g => g.One == coach || g.Two == coach);
        var (first, other) = (game.One == coach, game.One == coach ? game.Two : game.One);
        var live = Make("CupSeries", Saved(new { Day = 6, game.One, game.Two, Winner = other, TechnicalLoss = true, Maps = new[] { new { A = first ? 13 : 5, B = first ? 5 : 13 } } }));
        Same(first ? "0 – 1" : "1 – 0", (string)Ask("CupOverview", "ScoreOf", live)!, "the score after a map that was won");
        AccessTools.Field(cup.GetType(), "Live").SetValue(cup, live);
        AccessTools.Field(cup.GetType(), "Goal").SetValue(cup, Choice("CupGoal", "MapWin"));
        PlayMasters();
        Same("Finished", Field(cup, "End").ToString(), "the Nations Masters");
        var results = Rows(cup, "Results").Cast<object>().ToList();
        Same(7, results.Count, "matches");
        Check(results.Any(m => (int)Field(m, "Day") == 7 && Call(m, "Has", other) is true), "the other country isn't in the semi-finals");
        Same(1, results.Count(m => Call(m, "Has", coach) is true), "our matches");
        Check(Field(cup, "Met") is false, "a map before a technical loss met the target");
        Same(20, (int)Field(Rows(cup, "Field").Cast<object>().Single(t => (string)Field(t, "Country") == coach), "Points"), "our points for the ranking");
        yield break;
    }

    /// <summary>With a result as a live match leaves it, but one the calculation would never give.</summary>
    private static IEnumerable<Wait> Once()
    {
        var plain = Make("CupBook", Saved(Book));
        WorldCupTests.Advance(plain, Date, true);
        var calculated = Rows(Field(plain, "Current"), "Results").Cast<object>().ToList();
        var ours = calculated.FindIndex(m => Call(m, "Has", Field(Cup, "Coach")) is true);
        var live = Make("CupSeries", Saved(calculated[ours]));
        AccessTools.Field(live.GetType(), "Winner").SetValue(live, Read<string>(live, "Loser"));
        var map = Rows(live, "Maps")[0]!;
        AccessTools.Field(map.GetType(), "A").SetValue(map, 99);
        AccessTools.Field(Of("CupEdition"), "Live").SetValue(Cup, live);

        // The game was closed before the day took it.
        var closed = Make("CupBook", Saved(Book));
        AccessTools.Field(Of("CupBook"), "Hold").SetValue(closed, true);
        WorldCupTests.Advance(closed, Date);
        var games = FirstRound(Cup);
        Same(games, Rows(Field(closed, "Current"), "Results").Count, "results before Continue on reopening");
        WorldCupTests.Advance(closed, Date, true);
        CupActionTests.Skipping(() =>
        {
            var day = new DayAdvancing();
            Pass(day);
            Check(!day.Stopped && Played == games,"a finished fixture stopped skip");
        });
        Ask("CupLive", "Tell", Cup, Date, live);
        yield return Wait.Until(() => Named("Cup score").Length == 1, "the result after skip beat Home", 5f);
        foreach (var cup in new[] { Cup, Field(closed, "Current") })
        {
            var results = Rows(cup, "Results").Cast<object>().ToList();
            Same(games, results.Count, "matches of the day");
            for (var i = 0; i < games; i++) Same(Saved(i == ours ? live : calculated[i]), Saved(results[i]), $"match {i + 1}");
            Check(Field(cup, "Live") == null, "the result is still waiting");
        }
        (AccessTools.Field(Of("CupMatch"), "_open").GetValue(null) as NativeWindow)?.Close();
        yield break;
    }

    private static IEnumerable<Wait> Unhooked()
    {
        foreach (var wait in CupPageTests.Open("Match day")) yield return wait;
        Same(1, Named("Cup watch").Length, "buttons to watch");
        try
        {
            var harmony = new Harmony(Plugin.Id + ".unhook");
            harmony.Unpatch(AccessTools.Method(typeof(SimulationMod), nameof(SimulationMod.StartSimulation)), HarmonyPatchType.Finalizer, PlusTests.Plus + ".live");
            Check(Ask("CupLive", "get_Ready") is false, "a prefix without its finalizer was accepted");
            Ask("CupLive", "Connect");
            harmony.Unpatch(AccessTools.Method(typeof(SaveWriter), nameof(SaveWriter.Enqueue)), HarmonyPatchType.All, PlusTests.Plus + ".live");
            foreach (var wait in CupPageTests.Open("Match day")) yield return wait;
            Same(0, Named("Cup watch").Length, "buttons to watch with a hook missing");
            Same(1, Named("Cup calculate").Length, "buttons to calculate with a hook missing");
            Ask("CupLive", "Watch", Cup, Date, Field(Cup, "Coach"));
            Check(Loan == null && !IsThere(One) && !IsThere(Two), "a match started with a hook missing");
        }
        finally { Ask("CupLive", "Connect"); }
        Check(Ask("CupLive", "get_Ready") is true, "the hooks didn't come back");
    }

    internal static bool NoScene(GameState __0) => __0 != GameState.Simulating;

    private static IEnumerable<Wait> FailedScene()
    {
        var block = new Harmony(Plugin.Id + ".blockcup");
        var manager = Manager;
        var facts = Facts(manager);
        var club = GlobalValues.TeamId;
        try
        {
            block.Patch(AccessTools.Method(typeof(SceneController), nameof(SceneController.LoadScene)),
                prefix: new HarmonyMethod(typeof(CupLiveTests), nameof(NoScene)));
            Ask("CupLive", "Watch", Cup, Date, Field(Cup, "Coach"));
            Check(Loan != null && IsThere(One), "didn't reach the scene request");
            CheckOdds(club);

            // Capture exactly when another mod could see the national side as the manager's club.
            var state = new object?[] { null };
            SlotController.SlotData snapshot;
            SaveWriter.PendingFile prepared;
            try
            {
                Ask("CupLive", "Enter", state);
                Check(GlobalValues.TeamId is One or Two, "no team swap");
                snapshot = SlotController.GetSlotInctance(false);
                prepared = MessagePackStorage.PrepareWrite<SlotController.SlotData>("SlotData", snapshot);
                Check(IsThere(One) && IsThere(Two) && GlobalValues.CurrentMatch != null, "snapshot changed the live world");
            }
            finally { Ask("CupLive", "Leave", state); }

            yield return Wait.Until(() => Loan == null, "recovery after the scene never started", 5f);
            CheckGivenBack(manager, facts);
            Check(Ask("CupLive", "IsNormal") is true && Ask("CupLive", "MaySave") is true, "saving or recording stayed disabled");
            Same(club, snapshot.GlobalValuesData.TeamId, "club in delayed snapshot");
            Check(snapshot.GlobalValuesData.CurrentMatch == null && !snapshot.Teams.Snapshot().Any(t => t.Id is One or Two)
                && !snapshot.TeamsStats.ContainsKey(One) && !snapshot.TeamsStats.ContainsKey(Two), "snapshot kept Cup objects");
            Same(manager.strategies?.Pointer, snapshot.StrategyDatas?.Pointer, "strategies in snapshot");
            Check(!System.Text.Encoding.UTF8.GetString(prepared.Bytes.ToArray()).Contains(PlusTests.Plus + ".cup-live."), "prepared bytes kept a Cup id");
        }
        finally
        {
            block.UnpatchSelf();
            if (Loan != null) Ask("CupLive", "End");
        }
    }

    /// <summary>The result names the five who went into the match, also when a substitute would play by now. Without a scene there are no maps to read.</summary>
    private static IEnumerable<Wait> HurtInMatch()
    {
        var block = new Harmony(Plugin.Id + ".blockcup");
        List<string> Playing(object team) => ((System.Collections.IEnumerable)Ask("CupSquads", "Playing", Cup, team)!).Cast<object>().Select(p => (string)Field(p, "Id")).ToList();
        try
        {
            block.Patch(AccessTools.Method(typeof(SceneController), nameof(SceneController.LoadScene)),
                prefix: new HarmonyMethod(typeof(CupLiveTests), nameof(NoScene)));
            Ask("CupLive", "Watch", Cup, Date, Field(Cup, "Coach"));
            Check(Loan != null, "didn't reach the scene request");
            var teams = new[] { Field(Loan!, "First"), Field(Loan!, "Second") };
            var lent = teams.Select(Playing).ToArray();
            foreach (var id in lent.SelectMany(five => five)) DataPlayers.Get(id).PhysicalStatus.CurrentStatus = PhysicalStatusType.Injured;
            SkipIf(teams.Select(Playing).Zip(lent).All(p => p.First.SequenceEqual(p.Second)), "neither side has a fit substitute");
            var left = Ask("CupSeries", "Abandoned", null, Cup, Day, teams[0], teams[1], One, Field(Cup, "Coach"), Field(Loan!, "Sides"))!;
            var errors = Errors.Take(); // There is no live match to read the maps from.
            Check(errors.Count == 1 && errors[0].Contains("a national match that was left"), $"other errors: {string.Join(", ", errors)}");
            Same(string.Join(",", lent[0]), string.Join(",", (List<string>)Field(left, "OnePlayed")), "the first five");
            Same(string.Join(",", lent[1]), string.Join(",", (List<string>)Field(left, "TwoPlayed")), "the second five");
            yield return Wait.Until(() => Loan == null, "recovery after the scene never started", 5f);
        }
        finally
        {
            block.UnpatchSelf();
            if (Loan != null) Ask("CupLive", "End");
        }
    }

    /// <summary>What the game's odds of a map take from the training,outside the functions in which the country stands in for the club.</summary>
    private static void CheckOdds(string club)
    {
        var ours = (DataTeam)Field(Loan!, "Ours");
        var rival = DataTeams.Get(ours.Id == One ? Two : One);
        var map = (MapType)(int)Field(Cup, "Pick"); // Without its training a pick has the same value at every level.
        static float At(DataTeam team, MapType map, float level)
        {
            var before = team.MapTraining[map];
            try
            {
                team.MapTraining[map] = level;
                return MapTrainingEngine.GetEffectiveMapStrength(team.Id, map);
            }
            finally { team.MapTraining[map] = before; }
        }
        Check(At(ours, map, 100f) > At(ours, map, 0f), "our training doesn't count in the odds of a live map");
        Same(At(rival, map, 0f), At(rival, map, 100f), "the opponent's odds, which go by picks and bans");
        Same(club, GlobalValues.TeamId, "the club after the odds");
        // Or no match of the club would count for the win record.
        Check(!AccessTools.GetDeclaredMethods(typeof(MatchOddsCalculator)).Any(m => Harmony.GetPatchInfo(m)?.Owners.Any(o => o.StartsWith(PlusTests.Mod)) == true),
            "Quality has a hook on the game's odds");
    }

    private static IEnumerable<Wait> FailedSave()
    {
        yield return AutosaveTests.WriterIdle();
        SaveNow();
        var facts = Facts(Manager);
        var slot = Path.Combine(BackupStorage.GetSlotPath(SlotController.CurrentSlot), "SlotData.mpack");
        foreach (var path in new[] { slot, CupPath })
        {
            using (new FileStream(path, FileMode.Open, FileAccess.Read, path == slot ? FileShare.None : FileShare.Read))
                Ask("CupLive", "Watch", Cup, Date, Field(Cup, "Coach"));
            var errors = Errors.Take();
            var expected = path == slot ? "[AutoSave]" : ".worldcup.json could not be saved";
            Check(errors.Any(e => e.Contains(expected)) && errors.All(e => e.Contains(expected)), $"expected {expected}, got {string.Join(", ", errors)}");
            Check(Loan == null && !IsThere(One) && !IsThere(Two), "a match started without a recovery save");
            Same(facts, Facts(Manager), "tactics after failed kickoff");
        }
        Check(Ask("CupLive", "SaveCareer") is true, "couldn't retry the save");
    }

    private static IEnumerable<Wait> Leftovers()
    {
        var slot = SlotController.CurrentSlot;
        var club = GlobalValues.DataTeam;
        var id = GlobalValues.TeamId;
        var watching = GlobalValues.WatchingMatch;
        var suspended = GlobalValues.SuspendedUserMatch;
        try
        {
            var country = (DataTeam)Ask("CupLive", "TeamOf", Cup, Two, Rows(Cup, "Field")[1], "#C04432")!;
            DataTeams.Add(country);
            GlobalValues.TeamId = Two;
            GlobalValues.DataTeam = country;
            GlobalValues.SuspendedUserMatch = new DataMatch { Id = PlusTests.Plus + ".cup-live.match" };
            GlobalValues.WatchingMatch = true;
            Ask("CupLive", "BackInCareer");
            Check(!GlobalValues.WatchingMatch && GlobalValues.SuspendedUserMatch == null, "the watched match wasn't cleared");
            Check(!IsThere(Two) && Ask("CupLive", "MaySave") is false && Ask("CupLive", "MayEnqueue") is false,
                "a removed country still selected as club allowed saving");
            Check(SlotController.GetSlotInctance(false) == null, "a snapshot was returned for a missing club");
        }
        finally
        {
            GlobalValues.DataTeam = club;
            GlobalValues.TeamId = id;
            Ask("CupLive", "GiveBack");
            GlobalValues.WatchingMatch = watching;
            GlobalValues.SuspendedUserMatch = suspended;
        }
        Check(Ask("CupLive", "MaySave") is true, "cleanup blocked a clean career");
        DataTeams.Add((DataTeam)Ask("CupLive", "TeamOf", Cup, One, Rows(Cup, "Field")[0], "#176AB2")!);
        SaveNow();
        Check(IsThere(One), "the team was removed before the career was loaded, so this proves nothing");
        foreach (var wait in Load(slot)) yield return wait;
        Check(!IsThere(One) && !IsThere(Two), "a national team from the save is still there");
    }

    // Plays the match

    private static bool Ready(Button? button) => button != null && button.gameObject.activeInHierarchy && button.IsInteractable();

    /// <summary>Until the career has everything back, or until this many rounds are over.</summary>
    private static IEnumerable<Wait> Play(SimulationMod sim, int rounds = int.MaxValue)
    {
        var ui = sim.ui;
        var (last, vetoed, bought, ended) = (-1, -1, -1, -1);
        var (since, confirmed) = (Time.realtimeSinceStartup, 0f);
        while (Loan != null)
        {
            var now = Time.realtimeSinceStartup;
            var played = sim.maps?.Sum(map => map?.playedRounds?.Count ?? 0) ?? 0;
            if (played != last) (last, since) = (played, now);
            if (played >= rounds) yield break;
            if (now - since > 90f) throw new TestFailed($"the match is stuck after {played} rounds, veto step {vetoed}, end screen {sim.MatchEndScreenUp}");
            if (sim.manager != null) sim.manager.simulationSpeed = 12f;
            var scene = sim.MatchEndScreenUp ? "end" : played == 2 ? "round" : ui.mapBans is { } open && open.gameObject.activeInHierarchy ? "veto" : "";
            if (_picture != "" && scene != "" && _pictures.Add(scene))
            {
                yield return Wait.Pause(0.8f);
                foreach (var wait in BuiltInCommands.Capture(Path.Combine(BepInEx.Paths.BepInExRootPath, $"shot-cw-{_picture}-{scene}.png"))) yield return wait;
                since = Time.realtimeSinceStartup;
            }

            if (sim.MatchEndScreenUp)
            {
                if (played != ended)
                {
                    ended = played;
                    // The same exit method advances the series here. Even a failed score read mustn't turn that into a loss.
                    try
                    {
                        Ask("CupLive", "Leaving", sim, false);
                        Check(Field(Loan!, "Left") == null, "the map-end screen marked a technical loss");
                    }
                    finally { Ask("CupLive", "Stayed"); }
                    _score = sim.maps!.Last(m => m != null && m.playedRounds.Count > 0).CalculateScore(One).ToArray();
                    yield return Wait.Pause(1.2f);
                    sim.InitNextMap();
                }
            }
            else if (ui.mapBans is { } veto && veto.gameObject.activeInHierarchy)
            {
                if (Ready(veto.continueBtn))
                {
                    veto.OnPlayBtn();
                    yield return Wait.Pause(0.6f);
                }
                else if (Ready(veto.selecTBtn) || Ready(veto.selecCTBtn))
                {
                    if (Ready(veto.selecTBtn)) veto.OnTBtn(); else veto.OnCTBtn();
                    yield return Wait.Pause(0.3f);
                }
                else if (veto.step != vetoed && veto.mapBanBtns.FirstOrDefault(b => b != null && b.gameObject.activeInHierarchy && b.interactable && !b.picked) is { } map)
                {
                    veto.OnSelectMap(map.id);
                    if (Ready(veto.selectBtn))
                    {
                        vetoed = veto.step;
                        veto.OnSelectBtn();
                    }
                }
            }
            // The end of a map and the tactics of the next one come after the same round, so go by time.
            else if (ui.halfTime.gameObject.activeInHierarchy && now - confirmed > 1.5f)
            {
                yield return Wait.Pause(0.35f);
                if (Loan == null || sim.MatchEndScreenUp) continue;
                if (!sim.isWatching && ui.IsAutoMode()) ui.SetAutoMode(false);
                if (ui.halfAdvanced) ui.SelectAdvancedMatchManagment(false);
                var confirm = ui.halfTacticsConfirmButtons.Where(o => o != null && o.activeInHierarchy).SelectMany(o => o.GetComponentsInChildren<Button>()).FirstOrDefault(Ready);
                if (confirm != null)
                {
                    confirmed = Time.realtimeSinceStartup;
                    confirm.onClick.Invoke();
                }
            }
            else if (!sim.isWatching && ui.nextRoundTactics.gameObject.activeInHierarchy && Ready(ui.nextRoundButton) && played != bought)
            {
                bought = played;
                ui.StopNextRoundTimer();
                var other = ui.nextRoundTactics.buySelectBtns.FirstOrDefault(b => b != null && !b.disabled && Ready(b.btn) && !b.selected);
                if (other != null && played % 3 == 1)
                {
                    other.OnButtonClick();
                    yield return Wait.Pause(0.2f);
                    Check(other.selected, "the match doesn't take the coach's buy");
                }
                ui.nextRoundButton.onClick.Invoke();
            }
            yield return Wait.Pause(0.04f);
        }
    }
}
