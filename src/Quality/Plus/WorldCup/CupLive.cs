using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using QualityLib;

namespace Quality;

/// <summary>
/// A World Cup match in the game's own live match. The game only plays matches between clubs, so both countries are lent a team until it is over.
/// While they exist nothing is saved, and the career gets everything back on every way out. Only the result goes into the Cup.
/// </summary>
internal static class CupLive
{
    // Always the same ids, so that anything left in a save can be found again.
    private const string Prefix = QualityPlus.Id + ".cup-live.", One = Prefix + "one", Two = Prefix + "two", Match = Prefix + "match";
    private static readonly Harmony Hooks = new(QualityPlus.Id + ".live");

    /// <summary>What the career lends for a match, and what it has to get back.</summary>
    private sealed class Loan
    {
        internal CupEdition Cup = null!;
        internal DateTime Date;
        internal CupTeam First = null!, Second = null!;
        internal readonly List<DataTeam> Teams = new();
        /// <summary>The five of each side by player id, as they were lent. An injury during the match doesn't change who plays it.</summary>
        internal readonly List<List<string>> Sides = new();
        /// <summary>The team of the country the player coaches. Null if they only watch.</summary>
        internal DataTeam? Ours;
        internal string ClubId = "";
        internal DataTeam? Club;
        internal AbandonedMapState? Abandoned;
        internal StrategyManager Strategies = null!, Copy = null!;
        internal CupSeries? Result;
        /// <summary>Only while the game's "Exit with technical loss" runs.</summary>
        internal SimulationMod? Left;
        internal readonly IntPtr World = DataTeams.Instance._dataDict.Pointer;
        internal UnityEngine.Awaitable? Loading;
        internal int Frames;
        internal bool Over, FlagsBack, Valid;
        /// <summary>Only for the window before the match. Nothing is played, and it ends by itself when that window goes.</summary>
        internal bool Preview;
        internal string? PreviewPage;
    }

    /// <summary>The id of the match both for the window before it and for the match itself.</summary>
    internal const string MatchId = Match;
    internal static bool IsPreview => _loan is { Preview: true };
    /// <summary>A match is on, or its result hasn't reached the event yet.</summary>
    internal static bool IsPlaying => _loan is { Preview: false } || _completed != null;
    internal static bool IsFirst(string? teamId) => teamId == One;

    private static Loan? _loan, _completed;
    private static bool _dirty, _resetFlags;
    private static IntPtr _cleanupWorld;
    private static long _warnAgain;
    private static StrategyManager? _saving;
    private static bool _failed;

    private sealed record Hook(Type Type, string Name, string? Before = null, string? After = null, string? Finally = null, Type[]? Takes = null)
    {
        internal System.Reflection.MethodInfo Method => AccessTools.Method(Type, Name, Takes) ?? throw new MissingMethodException(Type.Name, Name);
    }

    private static readonly Hook[] All =
    {
        // Nothing is written while the two teams exist. Enqueue is only the net behind AutoSave.
        new(typeof(SlotController), nameof(SlotController.AutoSave), nameof(MaySave)),
        new(typeof(SaveWriter), nameof(SaveWriter.Enqueue), nameof(MayEnqueue)),
        new(typeof(SlotController), nameof(SlotController.GetSlotInctance), nameof(MaySnapshot), nameof(CleanSnapshot)),
        new(typeof(StrategyManager), "get_nextIdIndex", nameof(TacticNumber)),
        new(typeof(DG.Tweening.Core.DOTweenComponent), "Update", After: nameof(Tick)),
        new(typeof(StrategyPersistance), nameof(StrategyPersistance.Save), nameof(IsNormal)),
        new(typeof(StrategyPersistance), nameof(StrategyPersistance.SaveUsageStats), nameof(IsNormal)),
        new(typeof(StrategyPersistance), nameof(StrategyPersistance.WriteTactics), nameof(IsNormal)),
        // Statistics, form and ranking all come from the recorder.
        new(typeof(MatchStatsRecorder), nameof(MatchStatsRecorder.CreateRecorder), nameof(IsNormal)),
        new(typeof(SimulationMod), nameof(SimulationMod.AutosaveMatchRecording), nameof(IsNormal)),
        // Trying out a tactic would start another match in place of this one.
        new(typeof(TacticsCreatorUi), nameof(TacticsCreatorUi.OnPlaytest), nameof(IsNormal)),
        // These ask which club is the player's.
        new(typeof(SimulationMod), nameof(SimulationMod.StartSimulation), nameof(Enter), Finally: nameof(Started)),
        new(typeof(SimulationMod), nameof(SimulationMod.ReturnToMainGame), nameof(Enter), Finally: nameof(Leave), Takes: new[] { typeof(bool) }),
        new(typeof(SimulationMod), nameof(SimulationMod.ReturnToMainGame), nameof(Leaving), Finally: nameof(Stayed), Takes: new[] { typeof(bool) }),
        new(typeof(BombCarrierOptionUi), nameof(BombCarrierOptionUi.GetCarrierSlot), nameof(Enter), Finally: nameof(Leave)),
        new(typeof(TacticsCreatorUi), nameof(TacticsCreatorUi.SetupBombCarrier), nameof(Enter), Finally: nameof(Leave)),
        // The odds of a map. A hook on MatchOddsCalculator itself would make Matches.OddsAreChanged true for every match of the club.
        new(typeof(MapTrainingEngine), nameof(MapTrainingEngine.GetEffectiveMapStrength), nameof(EnterFor), Finally: nameof(Leave)),
        // The end. The game comes here only when the whole series has been played.
        new(typeof(SimulationMod), nameof(SimulationMod.ReturnToMainGame), nameof(Finished), Takes: new[] { typeof(Il2CppStructArray<int>) }),
        new(typeof(SceneController), nameof(SceneController.LoadScene), nameof(ChangeScene)),
        new(typeof(MatchesEngine), nameof(MatchesEngine.Start), nameof(BackInCareer)),
        // What the player sees.
        new(typeof(SimUi), nameof(SimUi.Init), After: nameof(Name)),
        new(typeof(ImageLoader), nameof(ImageLoader.Init), nameof(Flag)),
    };

    internal static void Attach()
    {
        Connect();
        SlotController.OnException += (Il2CppSystem.Action<SlotException>)(Action<SlotException>)(error =>
        {
            if (_saving != null && error?.Type == SlotExceptionType.AutoSave) _failed = true;
        });
        GameEvents.CareerOpened += () =>
        {
            _completed = null;
            EndPreview();
            GiveBack();
        };
    }

    private static void Connect()
    {
        try
        {
            Hooks.UnpatchSelf(); // The tests take one away and connect again. None may be there twice.
            foreach (var hook in All)
                Hooks.Patch(hook.Method, Before(hook.Before), hook.After == null ? null : new HarmonyMethod(typeof(CupLive), hook.After),
                    finalizer: hook.Finally == null ? null : new HarmonyMethod(typeof(CupLive), hook.Finally));
        }
        catch (Exception e)
        {
            Hooks.UnpatchSelf();
            Plugin.Logger.LogError($"World Cup matches can't be watched, only calculated. {e}");
        }

        static HarmonyMethod? Before(string? name) => name == null ? null : new HarmonyMethod(typeof(CupLive), name) { priority = Priority.First };
    }

    /// <summary>Whether everything a live match relies on is in place. Without it matches are only calculated.</summary>
    internal static bool Ready
    {
        get
        {
            static bool Has(IEnumerable<Patch> patches, string? name) => name == null ||
                patches.Any(p => p.owner == Hooks.Id && p.PatchMethod == AccessTools.Method(typeof(CupLive), name));
            try
            {
                return All.All(hook => Harmony.GetPatchInfo(hook.Method) is { } info &&
                    Has(info.Prefixes, hook.Before) && Has(info.Postfixes, hook.After) && Has(info.Finalizers, hook.Finally));
            }
            catch (Exception e)
            {
                Plugin.Logger.LogWarning($"Could not check whether World Cup matches can be watched. {e.Message}");
                return false;
            }
        }
    }

    // The start

    /// <summary>Opens a match of today. The player coaches if one side is their country, and otherwise watches.</summary>
    /// <param name="country">One of the two sides.</param>
    internal static void Watch(CupEdition cup, DateTime date, string country)
    {
        if (_loan != null || _completed != null || WorldCup.Current != cup || WorldCup.Today != date || cup.Live != null || !WorldCup.Unplayed(cup, date)) return;
        try
        {
            GiveBack();
            if (_dirty) return;
            var (first, second) = cup.Games(cup.DayOf(date)).FirstOrDefault(g => g.One.Country == country || g.Two.Country == country);
            if (first == null || second == null || !IsIdle() || CupSquads.PlayersOf(cup, first).Count != 5 || CupSquads.PlayersOf(cup, second).Count != 5)
            {
                CantStart();
                return;
            }
            // Whatever happens in the match, this is what a restart comes back to. It also writes the club's own tactics.
            if (!SaveCareer())
            {
                Messages.Show(T("The career or CSWC could not be saved. Check the save folder and try again."), 15f);
                return;
            }
            Lend(cup, date, first, second);
            _loan!.Loading = SceneController.Instance.LoadScene(GameState.Simulating, null);
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Could not start the World Cup match. {e}");
            if (_loan != null) _loan.Over = true;
            GiveBack();
            CantStart();
        }

        static void CantStart() => Messages.Show(T("The match can't start now. You can still calculate the result."));
    }

    /// <summary>Lends both teams for the game's window before a match. Nothing is saved or changed for it.</summary>
    /// <returns>False if the career isn't ready for it. Then nothing is lent.</returns>
    internal static bool Preview(CupEdition cup, DateTime date, CupTeam us, CupTeam them)
    {
        if (_loan != null || _completed != null || WorldCup.Current != cup || WorldCup.Today != date || !WorldCup.Waiting(cup, date)) return false;
        try
        {
            GiveBack();
            if (_dirty || !IsIdle() || CupSquads.PlayersOf(cup, us).Count != 5 || CupSquads.PlayersOf(cup, them).Count != 5) return false;
            // The window takes the first team as the player's own when neither is the club.
            Lend(cup, date, us, them, preview: true);
            return true;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Could not prepare the window before a World Cup match. {e}");
            if (_loan != null) _loan.Over = true;
            GiveBack();
            return false;
        }
    }

    /// <summary>Takes both teams back and closes the window, if that is still open.</summary>
    internal static void EndPreview()
    {
        if (_loan is not { Preview: true } loan) return;
        loan.Over = true;
        GiveBack();
        CupPopup.Hide();
    }

    // The game's tactics save normally allocates a new number just to write it to disk.
    private static bool TacticNumber(StrategyManager __instance, ref int __result)
    {
        if (_saving?.Pointer != __instance.Pointer) return true;
        __result = __instance._nextIdIndex;
        return false;
    }

    private static bool SaveCareer()
    {
        if (WorldCup.Book is not { } book || _saving != null) return false;
        try
        {
            SaveWriter.WaitForPendingSave();
            WorldCup.PrepareSave(book);
            _failed = false;
            _saving = StrategyPersistance.Instance._strategyManager;
            var before = SaveWriter._writer;
            SlotController.AutoSave();
            var writer = SaveWriter._writer;
            SaveWriter.WaitForPendingSave();
            return writer != null && writer.Pointer != before?.Pointer && !_failed && SaveWriter._failure == null && WorldCup.Saved(book);
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"Could not verify the World Cup save. {e.Message}");
            return false;
        }
        finally { _saving = null; }
    }

    private static bool IsIdle() => Ready && SceneController.Instance?.CurrentState == GameState.Managing && !WorldHandover.InProgress
        && CalendarController.Instance is { IsDayInProgress: false } && !Skips.IsSkipping && !GlobalValues.IsTutorial
        && GlobalValues.CurrentMatch == null && GlobalValues.SuspendedUserMatch == null && !GlobalValues.WatchingMatch
        && string.IsNullOrEmpty(GlobalValues.TrainingMatch) && SimulationMod.PendingReplay == null
        && StrategyPersistance.Instance?._strategyManager != null;

    private static void Lend(CupEdition cup, DateTime date, CupTeam first, CupTeam second, bool preview = false)
    {
        // Read and copied before anything changes, so that an error here leaves nothing to put back.
        var strategies = StrategyPersistance.Instance._strategyManager;
        var loan = new Loan
        {
            Cup = cup, Date = date, First = first, Second = second, ClubId = GlobalValues.TeamId, Club = GlobalValues.DataTeam,
            Abandoned = GlobalValues.AbandonedWatchedMap, Strategies = strategies, Copy = preview ? strategies : CopyOf(strategies),
            Preview = preview, PreviewPage = preview ? GamePages.Current : null
        };
        loan.Teams.Add(TeamOf(cup, One, first, "#176AB2"));
        loan.Teams.Add(TeamOf(cup, Two, second, "#C04432"));
        loan.Sides.AddRange(loan.Teams.Select(t => t.MainSquad.Snapshot()));
        loan.Ours = cup.Coach == "" ? null : cup.Coach == first.Country ? loan.Teams[0] : cup.Coach == second.Country ? loan.Teams[1] : null;

        _loan = loan; // Blocks saving from here on.
        if (!preview && MatchStatsRecorder._instance != null) MatchStatsRecorder.ClearRecorder(); // One of an earlier match would go on counting.
        foreach (var team in loan.Teams) DataTeams.Add(team);
        var match = new DataMatch
        {
            Id = Match, Team1Id = One, Team2Id = Two, TournamentId = "", Type = TypeMatch.None, Date = GlobalValues.CurrentDate,
            SeriesType = cup.OneMap(cup.DayOf(date)) ? SeriesType.Bo1 : SeriesType.Bo3
        };
        if (match.Team1?.Pointer != loan.Teams[0].Pointer || match.Team2?.Pointer != loan.Teams[1].Pointer)
            throw new InvalidOperationException("The game doesn't find the national teams.");
        if (!preview) StrategyPersistance.Instance._strategyManager = loan.Copy;
        GlobalValues.CurrentMatch = match;
        GlobalValues.WatchingMatch = loan.Ours == null;
    }

    private static DataTeam TeamOf(CupEdition cup, string id, CupTeam country, string colour)
    {
        var five = CupSquads.MatchLineup(cup, country);
        var team = country.MatchTeam(cup, five, id);
        team.Name = team.Nick = CupPage.NameOf(country.Country);
        team.Country = five[0].Country;
        team.Description = team.LogoKey = "";
        team.HexColor = team.AltHexColor = colour;
        team.Rating = five.Average(p => p.Rating);
        return team;
    }

    /// <summary>The country picks from the same strategies and tactics as the club, and can change them for this match without touching the club's.</summary>
    private static StrategyManager CopyOf(StrategyManager from) => new()
    {
        strategies = from.strategies?.Select(Strategy).ToArray(), tactics = from.tactics?.Select(Tactic).ToArray(),
        defaultTactics = from.defaultTactics?.Select(Tactic).ToArray(), usageStats = new TacticsUsageStats(), _nextIdIndex = from._nextIdIndex
    };

    private static TacticsData Tactic(TacticsData from)
    {
        var copy = from.Clone().Cast<TacticsData>();
        copy.bombCarrierPlayerId = ""; // Someone of the club.
        return copy;
    }

    private static StrategyData Strategy(StrategyData from) => new()
    {
        id = from.id, name = from.name, desc = from.desc, iconNo = from.iconNo, mapId = from.mapId, teamSide = from.teamSide, isCustom = from.isCustom,
        pistolRoundSetup = Words(from.pistolRoundSetup), fullBuyRoundSetup = Words(from.fullBuyRoundSetup), semiBuyRoundSetup = Words(from.semiBuyRoundSetup),
        forceRoundSetup = Words(from.forceRoundSetup), ecoRoundSetup = Words(from.ecoRoundSetup)
    };

    private static Il2CppStringArray? Words(Il2CppStringArray? from) => from == null ? null : new Il2CppStringArray(from.ToArray());

    // The end

    private static bool SameWorld(Loan loan) => loan.World == DataTeams.Instance._dataDict.Pointer &&
        DataTeams.Instance._dataDict.TryGetValue(loan.ClubId, out var club) && club.Pointer == loan.Club?.Pointer;

    private static void End()
    {
        if (_loan is not { } loan) return;
        if (loan.Preview) { EndPreview(); return; }
        var notify = !loan.Over && SameWorld(loan);
        if (notify)
        {
            loan.Over = true;
            if (loan.Left is { } sim) loan.Result ??= CupSeries.Abandoned(sim, loan.Cup, loan.Cup.DayOf(loan.Date), loan.First, loan.Second, One, loan.Cup.Coach, loan.Sides);
            if (loan.Result is { } result && !loan.Cup.Results.Exists(m => m.Day == result.Day))
            {
                loan.Cup.Live = result;
                _completed = loan;
            }
        }
        GiveBack();
        if (notify) GamePages.WhenFree("home", () => Tell(loan.Cup, loan.Date, loan.Result));
    }

    private static void Tell(CupEdition cup, DateTime date, CupSeries? result)
    {
        if (!IsNormal() || WorldCup.Today != date || WorldCup.Book is not { } book || WorldCup.Current != cup && !book.History.Contains(cup)) return;
        if (result != null)
        {
            if (cup.Results.Contains(result)) CupMatch.Open(cup, result);
            else if (cup.Live == result) WorldCup.Calculate(cup, date);
        }
        else if (cup.Live == null && WorldCup.Unplayed(cup, date))
            Messages.Show(T("The match has no result. You can play it again or calculate the result."), 12f);
    }

    // Handover ends on both paths through LoadScene. Let Unity run Start before checking this loan.
    private static void Tick()
    {
        if (_loan == null && _completed == null && !_dirty) return;
        try
        {
            if (WorldHandover.InProgress) return;
            if (_dirty)
            {
                if (Environment.TickCount64 >= _warnAgain) GiveBack();
                return;
            }
            if (_loan is { Preview: true } preview)
            {
                // However the window went away, the teams go with it.
                if (!CupPopup.IsOpen || GamePages.Current != preview.PreviewPage || SceneController.Instance?.CurrentState != GameState.Managing
                    || GlobalValues.CurrentMatch?.Id != Match) EndPreview();
                return;
            }
            if (_loan is { Over: false } loan && loan.Frames < 2)
            {
                if (++loan.Frames < 2) return;
                if (!SameWorld(loan)) { _loan = null; GiveBack(); return; }
                try { loan.Loading?.PropagateExceptionAndRelease(); }
                catch (Exception e)
                {
                    loan.Valid = false;
                    Plugin.Logger.LogWarning($"World Cup scene failed to load. {e}");
                }
                loan.Loading = null;
                if (!loan.Valid || SceneController.Instance.CurrentState != GameState.Simulating)
                {
                    loan.Over = true;
                    GiveBack();
                    Messages.Show(T("The match can't start now. You can still calculate the result."), 15f, null, null, true);
                    if (SceneController.Instance.CurrentState != GameState.Managing)
                        SceneController.Instance.LoadScene(GameState.Managing, null);
                }
            }
            if (_completed is not { } done || _loan != null || _dirty) return;
            if (!SameWorld(done) || !GameEvents.IsCareerOpen) { _completed = null; return; }
            if (SceneController.Instance.CurrentState != GameState.Managing || CalendarController.Instance is not { IsDayInProgress: false }
                || Skips.IsSkipping || GlobalValues.CurrentMatch != null || GlobalValues.SuspendedUserMatch != null) return;
            _completed = null;
            if (done.Cup.Live == done.Result) WorldCup.PostLive();
            if (!SaveCareer()) Messages.Show(T("The career or CSWC could not be saved. Check the save folder and try again."), 20f, null, null, true);
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Could not finish the World Cup transition. {e}");
            if (IsPreview) EndPreview();
            else if (_loan is { Over: false } interrupted)
            {
                interrupted.Over = true;
                GiveBack();
                Messages.Show(T("The match can't start now. You can still calculate the result."), 15f, null, null, true);
            }
        }
    }

    /// <summary>Also runs without a loan when a slot itself contains Cup objects.</summary>
    private static void GiveBack()
    {
        _dirty = true;
        try
        {
            var world = DataTeams.Instance._dataDict.Pointer;
            if (_cleanupWorld != world)
            {
                _cleanupWorld = world;
                _resetFlags = false;
                _warnAgain = 0;
            }
            if (_loan is { } old && !SameWorld(old)) _loan = null;
            var loan = _loan;
            if (loan != null)
            {
                Step(() => { if (GlobalValues.TeamId is One or Two || GlobalValues.DataTeam?.Id is One or Two) PutClubBack(loan); });
                Step(() =>
                {
                    if (StrategyPersistance.Instance is { } keeper && keeper._strategyManager?.Pointer == loan.Copy.Pointer)
                        keeper._strategyManager = loan.Strategies;
                });
            }
            if (loan != null || GlobalValues.CurrentMatch?.Id == Match || GlobalValues.SuspendedUserMatch?.Id == Match ||
                GlobalValues.AbandonedWatchedMap?.MatchId == Match || MatchStatsRecorder._instance?._match?.Id == Match) _resetFlags = true;
            Step(() => { if (GlobalValues.CurrentMatch?.Id == Match) GlobalValues.CurrentMatch = null; });
            Step(() => { if (GlobalValues.SuspendedUserMatch?.Id == Match) GlobalValues.SuspendedUserMatch = null; });
            Step(() => { if (MatchStatsRecorder._instance?._match?.Id == Match) MatchStatsRecorder.ClearRecorder(); });
            if (_resetFlags) Step(() =>
            {
                GlobalValues.WatchingMatch = false;
                if (loan != null || GlobalValues.AbandonedWatchedMap?.MatchId == Match) GlobalValues.AbandonedWatchedMap = loan?.Abandoned;
                if (loan != null) loan.FlagsBack = GlobalValues.AbandonedWatchedMap?.Pointer == loan.Abandoned?.Pointer;
            });
            var found = false;
            foreach (var id in new[] { One, Two })
            {
                Step(() => { if (TeamStatsDatabase.Instance._dataDict.ContainsKey(id)) TeamStatsDatabase.Remove(id); });
                Step(() =>
                {
                    if (!DataTeams.Instance._dataDict.ContainsKey(id)) return;
                    found = true;
                    DataTeams.Remove(id);
                });
            }
            if (found)
            {
                Step(DataTeams.InvalidateMaxErsCache);
                Step(MapTrainingEngine.InvalidateLeagueAveragePowerCache);
            }
            if (!IsLeft(One) && !IsLeft(Two) && GlobalValues.CurrentMatch?.Id != Match && GlobalValues.SuspendedUserMatch?.Id != Match
                && GlobalValues.TeamId is not (One or Two) && GlobalValues.DataTeam?.Id is not (One or Two)
                && MatchStatsRecorder._instance?._match?.Id != Match && GlobalValues.AbandonedWatchedMap?.MatchId != Match
                && (!_resetFlags || !GlobalValues.WatchingMatch) && (loan == null || loan.FlagsBack && GlobalValues.TeamId == loan.ClubId
                    && GlobalValues.DataTeam?.Pointer == loan.Club?.Pointer && StrategyPersistance.Instance?._strategyManager?.Pointer == loan.Strategies.Pointer))
            {
                _loan = null;
                _dirty = _resetFlags = false;
                _warnAgain = 0;
                return;
            }
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check the career after a World Cup match. {e}"); }
        if (Environment.TickCount64 < _warnAgain) return;
        _warnAgain = Environment.TickCount64 + 20000;
        var worldAtWarning = _cleanupWorld;
        Messages.Show(T("Saving is blocked because CSWC match data remains. Retry cleanup or restore a career backup from before the match."),
            20f, T("Retry"), () => { if (_dirty && _cleanupWorld == worldAtWarning) GiveBack(); }, () => _dirty && _cleanupWorld == worldAtWarning);

        static void Step(Action run)
        {
            try { run(); }
            catch (Exception e) { Plugin.Logger.LogError($"Could not put something back after a World Cup match. {e}"); }
        }
    }

    private static void PutClubBack(Loan loan)
    {
        GlobalValues.DataTeam = loan.Club;
        GlobalValues.TeamId = loan.ClubId;
    }

    private static bool IsLeft(string id) => DataTeams.Instance._dataDict.ContainsKey(id) || TeamStatsDatabase.Instance._dataDict.ContainsKey(id);

    private static bool IsNormal() => _loan == null && !_dirty;

    private static bool MaySave()
    {
        EndPreview(); // A save is worth more than an open window, and the day goes on waiting.
        if (_dirty || _loan is { Over: true } || _loan == null && (GlobalValues.TeamId is One or Two || GlobalValues.CurrentMatch?.Id == Match))
            GiveBack();
        return IsNormal();
    }

    // A job already contains bytes. Never admit one on the strength of cleanup performed at enqueue time.
    private static bool MayEnqueue() => IsNormal();

    private static bool MaySnapshot() => _loan is { Over: false, Preview: false } || MaySave();

    // A backup mod can call GetSlotInctance during Enter, then serialize or enqueue it long after Leave.
    private static void CleanSnapshot(ref SlotController.SlotData? __result)
    {
        if (__result == null || _loan is not { } loan) return;
        var slot = __result;
        __result = null;
        try
        {
            if (!SameWorld(loan) || loan.Over) return;
            var teams = new Il2CppSystem.Collections.Generic.List<DataTeam>();
            foreach (var team in slot.Teams) if (team.Id is not (One or Two)) teams.Add(team);
            var stats = new Il2CppSystem.Collections.Generic.Dictionary<string, EntityStats>();
            foreach (var row in slot.TeamsStats) if (row.Key is not (One or Two)) stats.Add(row.Key, row.Value);
            slot.Teams = teams;
            slot.TeamsStats = stats;
            slot.GlobalValuesData.TeamId = loan.ClubId;
            slot.GlobalValuesData.CurrentMatch = null;
            slot.StrategyDatas = loan.Strategies.strategies;
            __result = slot;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not prepare a clean career snapshot. {e}"); }
    }

    /// <summary>The country stands in for the player's club, but only inside the few functions that ask. Everything else still sees the club.</summary>
    private static void Enter(out Loan? __state)
    {
        __state = null;
        // One of these can call another. Only the outermost puts the club back.
        if (_loan is not { Over: false, Ours: { } ours } loan || GlobalValues.TeamId == ours.Id || !SameWorld(loan)) return;
        __state = loan;
        GlobalValues.TeamId = ours.Id;
        GlobalValues.DataTeam = ours;
    }

    /// <summary>The game counts a team's training only for the player's club, and goes by picks and bans for all others.</summary>
    private static void EnterFor(string? __0, out Loan? __state)
    {
        __state = null;
        if (_loan is { Ours: { } ours } && ours.Id == __0) Enter(out __state);
    }

    private static void Leave(Loan? __state)
    {
        if (__state != null && _loan == __state && SameWorld(__state)) PutClubBack(__state);
    }

    private static Exception? Started(SimulationMod __instance, Loan? __state, Exception? __exception)
    {
        Leave(__state);
        if (_loan is not { Over: false } loan) return __exception;
        try
        {
            var wrong = __exception?.ToString() ?? Wrong(__instance, loan);
            if (wrong == null)
            {
                loan.Valid = true;
                return null;
            }
            Plugin.Logger.LogWarning($"The World Cup match started wrongly and is stopped. {wrong}");
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check the World Cup match, so it is stopped. {e}"); }
        loan.Valid = false; // Tick takes the player back after the handover.
        loan.Frames = 1;
        return null;
    }

    /// <summary>What isn't as it should be in a match that has just started, or null.</summary>
    private static string? Wrong(SimulationMod sim, Loan loan)
    {
        if (sim.teams is not { Length: 2 } sides) return "There aren't two teams.";
        for (var i = 0; i < 2; i++)
        {
            if (sides[i].id != loan.Teams[i].Id || sides[i].players.Length != 5 || !loan.Sides[i].ToHashSet().SetEquals(sides[i].players.Select(p => p.id))) return $"Team {i + 1} has the wrong players.";
        }
        if (loan.Ours == null ? !sim.isWatching : sim.isWatching || sim.playerTeamId != loan.Ours.Id) return "The player is on the wrong side.";
        if (sim.strategyManager?.Pointer != loan.Copy.Pointer) return "It uses the club's strategies.";
        return MatchStatsRecorder._instance == null ? null : "It is recorded for the career.";
    }

    private static void Finished(SimulationMod __instance)
    {
        if (_loan is not { Over: false, Result: null } loan) return;
        try { loan.Result = CupSeries.Watched(__instance, loan.Cup, loan.Cup.DayOf(loan.Date), loan.First, loan.Second, One, loan.Sides); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not read the result of the World Cup match. {e}"); }
    }

    // On the end screen this starts the next map or completes the series through the other overload.
    // Otherwise End takes the mark only if the exit actually changes scenes.
    private static void Leaving(SimulationMod __instance, bool __0)
    {
        if (!__0 && _loan is { Over: false, Valid: true, Ours: not null } loan && !__instance.MatchEndScreenUp) loan.Left = __instance;
    }

    private static void Stayed()
    {
        if (_loan is { } loan) loan.Left = null;
    }

    private static void ChangeScene(GameState __0)
    {
        try
        {
            EndPreview();
            if (__0 != GameState.Simulating) End();
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not end the World Cup match. {e}"); }
    }

    // The net below ChangeScene. The game settles whatever match it still finds here.
    private static void BackInCareer()
    {
        try
        {
            End();
            GiveBack();
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not clear a World Cup match. {e}"); }
    }

    private static void Name(SimUi __instance)
    {
        try
        {
            if (_loan is not { } loan) return;
            __instance.tourneyNameTxt.text = CupPage.EventName(loan.Cup.Event);
            __instance.tourneyStageTxt.text = CupOverview.StageOf(loan.Cup, new CupSeries { Day = loan.Cup.DayOf(loan.Date), One = loan.First.Country });
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not name the World Cup match. {e}"); }
    }

    private static bool Flag(ImageLoader __instance, string __0, ImageLoaderType __1, bool __2)
    {
        try
        {
            if (_loan == null || __1 != ImageLoaderType.TEAM || _loan.Teams.Find(t => t.Id == __0) is not { } team) return true;
            __instance.Init(team.Country, ImageLoaderType.FLAG, __2);
            return false;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Could not show a flag in the World Cup match. {e}");
            return true;
        }
    }
}
