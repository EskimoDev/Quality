using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>A page with how often each tactic wins rounds, by map, side and what the opponent bought. It only reads.</summary>
internal sealed class TacticResults
{
    private const int FewRounds = 20;
    private static string[] Sides => new[] { T("Attack"), T("Defence") }; // In the order of TeamSide.
    private static (string Name, int Months)[] Periods => new[] { (T("Last month"), 1), (T("Last 3 months"), 3), (T("Last 6 months"), 6), (T("Last 12 months"), 12), (T("Whole career"), 0) };
    private static (string Name, BuyType Buy)[] Buys => new[] { (T("Pistol"), BuyType.Pistol), (T("Eco"), BuyType.Eco), (T("Force buy"), BuyType.Force), (T("Semi-buy"), BuyType.SemiBuy), (T("Full buy"), BuyType.FullBuy) };

    /// <summary>What has to be known about a match, kept because opening an old one takes the game a moment.</summary>
    private sealed record Played(DateTime Date, string Team1Id, string Team2Id, HashSet<string> Watched);

    private readonly ConfigEntry<bool> _on;
    private readonly Dictionary<string, Played> _matches = new();
    private readonly Dictionary<(string Tactic, string Map, TeamSide Side), Dictionary<BuyType, (int Played, int Won)>> _tactics = new();
    private readonly Sorting _sorting = new(2, down: true);
    private (long Day, int Records, IntPtr Newest, int Period) _countedFor; // A full list keeps its length, so the newest round counts too.
    private int _left, _skipped, _rest, _period = 1, _side;
    private string? _map;

    internal TacticResults(ConfigFile file)
    {
        _on = file.Bind("Ratings", "TacticResults", false, "Adds a page with how often each of your tactics wins rounds in matches you watched.");
        ModPages.Add(Plugin.Id, "tactic-results", _ => T("How your tactics do"), Draw, button: T("Tactic results"), after: "tactic", isShown: () => _on.Value);
        _on.SettingChanged += (_, _) => ModPages.Refresh();
        GameEvents.CareerOpened += () => { _countedFor = default; _map = null; _matches.Clear(); };
        GameEvents.MatchFinished += _ => _countedFor = default;
    }

    internal void AddRow() => ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Ratings"))
        .Header(T("Tactics"))
        .Toggle(T("How your tactics do"), _on, T("A page below Strategies with how often each tactic wins rounds, by map, side and what the opponent bought. Only counts matches you watched."));

    private void Draw(ModPage page, Panel panel)
    {
        panel.Dropdown(Periods.Select(p => p.Name).ToList(), _period, at => { _period = at; page.Refresh(); });
        if (!Count())
        {
            panel.Note(T("Still counting rounds."));
            page.Refresh();
            return;
        }

        var maps = _tactics.Keys.Select(t => t.Map).Distinct().OrderBy(NameOf).ToList();
        if (_map != null && !maps.Contains(_map)) _map = null;
        if (maps.Count > 0)
        {
            panel.Dropdown(maps.Select(NameOf).Prepend(T("All maps")).ToList(), _map == null ? 0 : maps.IndexOf(_map) + 1, at => { _map = at == 0 ? null : maps[at - 1]; page.Refresh(); });
            panel.Tabs(Sides, _side, at => { _side = at; page.Refresh(); });
            DrawTable(panel);
        }
        else panel.Note(T("No rounds from watched matches in this period."));

        if (_skipped > 0) panel.Note(T(_skipped, "1 round from skipped matches is left out. There the game works out the round first and then notes down one of your tactics at random, so it says nothing about the tactic.",
            $"{_skipped} rounds from skipped matches are left out. There the game works out the round first and then notes down one of your tactics at random, so it says nothing about the tactic."));
        panel.Note(T("Practice matches you watched count too. The game keeps the last 30,000 rounds of all your careers together, so the oldest can be missing."));
    }

    private void DrawTable(Panel panel)
    {
        var shown = _tactics.Where(t => (int)t.Key.Side == _side && (_map == null || t.Key.Map == _map)).ToList();
        if (shown.Count == 0) { panel.Note(T("No rounds on this side.")); return; }

        var tactics = StrategyPersistance.Instance._strategyManager;
        panel.SortedTable(_sorting, new Column[] { new(T("Tactic")), new(T("Map"), 110f), new(T("Rounds"), 90f, Right: true), new(T("Won"), 80f, Right: true) }
            .Concat(Buys.Select(b => new Column(b.Name, 120f, Right: true))).ToArray());
        foreach (var ((id, map, _), buys) in shown)
        {
            var (played, won) = (buys.Values.Sum(b => b.Played), buys.Values.Sum(b => b.Won));
            var tone = played < FewRounds ? Tone.Soft : Tone.Normal;
            var name = tactics.GetTacticsById(id)?.name;
            panel.Row(new Cell[] { new(string.IsNullOrEmpty(name) ? T("Deleted tactic") : name, tone), new(NameOf(map), tone), new($"{played}", tone), Share(played, won, T($"{(double)won / played:P0}")) }
                .Concat(Buys.Select(b => buys.TryGetValue(b.Buy, out var part) ? Share(part.Played, part.Won, T($"{(double)part.Won / part.Played:P0} of {part.Played}")) : new Cell("-", Tone.Soft))).ToArray());
        }
        panel.Note(T($"The last five columns are the rounds won against what the opponent bought. Numbers from fewer than {FewRounds} rounds are grey and stay at the bottom when you sort by them."));

        // Without a number a cell stays below the others, so one lucky round is never the best tactic.
        static Cell Share(int played, int won, string text) => played < FewRounds ? new(text, Tone.Soft) : new(text) { Number = (double)won / played };
    }

    /// <summary>The game writes maps in lower case here.</summary>
    private static string NameOf(string map) => Enum.TryParse<MapType>(map, true, out var known) ? $"{known}" : map;

    /// <summary>Goes through the rounds from the newest back, a few at a time. True once all are counted.</summary>
    private bool Count()
    {
        const int budget = 4, rest = 10;
        var store = StrategyPersistance.Instance;
        var records = store == null ? null : store._strategyManager?.usageStats?.records;
        var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
        var count = records?.Count ?? 0;
        var newest = count == 0 ? IntPtr.Zero : records![count - 1]?.Pointer ?? IntPtr.Zero;
        var now = (today.Ticks, count, newest, _period);
        if (now != _countedFor)
        {
            (_countedFor, _left, _skipped) = (now, count, 0);
            _tactics.Clear();
        }
        if (records == null) return true;
        if (_left > 0 && _rest > 0)
        {
            _rest--;
            return false;
        }

        var from = Periods[_period].Months is > 0 and var months ? today.AddMonths(-months) : DateTime.MinValue;
        var watch = Stopwatch.StartNew();
        while (_left > 0 && watch.ElapsedMilliseconds < budget)
        {
            var record = records[--_left];
            if (record == null || string.IsNullOrEmpty(record.tacticId) || MatchOf(record) is not { } match) continue;
            if (match.Date < from) { _left = 0; break; } // The rest of this career is older still.

            var map = (record.map ?? "").ToLowerInvariant();
            // If you leave a map early the game can mark all of it as skipped. Only watched rounds name the opponent's tactic.
            if (!match.Watched.Contains(map) && string.IsNullOrEmpty(record.opponentTacticId)) { _skipped++; continue; }
            var key = (record.tacticId, map, record.side);
            if (!_tactics.TryGetValue(key, out var buys)) _tactics[key] = buys = new();
            var (played, won) = buys.GetValueOrDefault(record.opponentBuyType);
            buys[record.opponentBuyType] = (played + 1, won + (record.won ? 1 : 0));
        }
        if (watch.ElapsedMilliseconds > budget * 5) _rest = rest; // Opening an old month held up this frame, so the game gets a few to itself first.
        return _left == 0;
    }

    /// <summary>The match a round was in, or null if it isn't a finished one of this career. The game keeps the rounds of all careers in one list.</summary>
    private Played? MatchOf(TacticUsageRecord record)
    {
        var id = record.matchId;
        if (string.IsNullOrEmpty(id)) return null;
        if (!_matches.TryGetValue(id, out var played))
        {
            if (!MatchStorage.IsIndexed(id) || MatchStorage.Get(id) is not { IsMatchOver: true } match) return null;
            var watched = new HashSet<string>();
            foreach (var map in match.MapStats.Snapshot())
            {
                if (map?._playerStats == null) continue;
                foreach (var player in map._playerStats)
                {
                    if (player.Value.CountsAsLiveSim) watched.Add($"{map.Map}".ToLowerInvariant());
                    break; // It is the same for everyone on the map.
                }
            }
            _matches[id] = played = new(new(match.Date.Ticks), match.Team1Id, match.Team2Id, watched);
        }
        var rival = record.opponentTeamId;
        return string.IsNullOrEmpty(rival) || rival == played.Team1Id || rival == played.Team2Id ? played : null;
    }
}
