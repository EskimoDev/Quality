using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace QualityLib;

/// <summary>
/// The file with the tournaments of finished years for <see cref="Statistics"/>. It is only written when something in it is new. It has a file of
/// its own because it is several times as large as the one for <see cref="Seasons"/>.
/// </summary>
internal sealed class StatisticsArchive : CareerFile
{
    /// <summary>One tournament.</summary>
    public sealed class Event
    {
        public string Id = "", Name = "", Logo = "", Mvp = "";
        public int Tier;
        public bool IsLan, IsOver;
        public DateTime Begin, End;
        /// <summary>For each team its place in <see cref="Year.Ids"/>, then its numbers.</summary>
        public List<string> Teams = new();
        /// <summary>For each player the places of them and their team in <see cref="Year.Ids"/>, where they finished, and their numbers.</summary>
        public List<string> Players = new();
    }

    public sealed class Year
    {
        // Short on purpose, as there are about 4000 players and 800 teams in the tournaments of a year.
        /// <summary>Every player and team once.</summary>
        public List<string> Ids = new();
        public List<Event> Events = new();

        /// <summary>Uses nothing of the game, so it can run on any thread.</summary>
        internal List<Statistics.Summary> Unpack() => Events.Select(e =>
        {
            var summary = new Statistics.Summary(e.Id, e.Name, e.Logo, (TournamentType)e.Tier, e.IsLan, e.Begin, e.End, e.IsOver, e.Mvp);
            foreach (var team in e.Teams)
            {
                var parts = team.Split('|');
                summary.Teams[Ids[Number(parts[0])]] = TeamLine.Unpack(parts[1]);
            }
            foreach (var player in e.Players)
            {
                var parts = player.Split('|');
                summary.Add(Ids[Number(parts[0])], new(PlayerStats.Unpack(parts[6]), Number(parts[3]), Number(parts[4]), Number(parts[5]), 1, Ids[Number(parts[1])]), Number(parts[2]));
            }
            return summary;
        }).ToList();

        private static int Number(string text) => int.Parse(text, CultureInfo.InvariantCulture);
    }

    public sealed class Kept
    {
        public int Version;
        /// <summary>The averages the ratings were worked out with.</summary>
        public int Averages;
        /// <summary>How far <see cref="WatchedMaps"/> had looked back. If it looks again, it can find watched maps that change the ratings.</summary>
        public DateTime LookedBackTo;
        /// <summary>The career's first day.</summary>
        public long Start;
        public Dictionary<int, Year> Years = new();
    }

    /// <summary>Raise it when the format changes.</summary>
    private const int Version = 1;

    /// <summary>Of this version of the library. The career's own number follows only once a day has passed.</summary>
    private const int Averages = WatchedMaps.Averages;

    private static readonly StatisticsArchive Career = new();
    private Kept? _value;
    private byte[]? _bytes;
    private int _career = -1;
    private bool _changed;

    private StatisticsArchive() : base(Plugin.Id + ".statistics") { }

    internal static Kept Now
    {
        get
        {
            if (Career._career != GameEvents.Career) Career.Open();
            var (kept, lookedBackTo) = (Career._value!, LibraryData.Now.WatchedMaps.LookedBackTo);
            if (kept.LookedBackTo != lookedBackTo)
            {
                if (kept.Years.Count > 0) Changed();
                kept.Years.Clear();
                kept.LookedBackTo = lookedBackTo;
            }
            return kept;
        }
    }

    private void Open()
    {
        Kept? read = null;
        try { read = Read<Kept>(); }
        catch (Exception e) { Plugin.Logger.LogError($"The statistics kept with this career could not be opened, so they are made again: {e}"); }
        var start = GlobalValues.StartGameDate.Ticks;
        var fits = read is { Version: Version, Years: not null } && read.Averages == Averages && read.Start == start;
        (_value, _bytes, _career, _changed) = (fits ? read! : new() { Version = Version, Averages = Averages, Start = start }, null, GameEvents.Career, read != null && !fits);
        // After an older save is put back, years can still have to happen, and they won't go the same way.
        foreach (var year in _value.Years.Keys.Where(y => y >= Seasons.ThisYear).ToList()) _changed |= _value.Years.Remove(year);
    }

    /// <summary>A finished year, or null if it has to be read from the game.</summary>
    internal static Year? Of(int year) => GameEvents.IsCareerOpen && year < Seasons.ThisYear ? Now.Years.GetValueOrDefault(year) : null;

    /// <summary>
    /// Whether the ratings of past years are final. In the first days with the mod, <see cref="WatchedMaps.LookBack"/> still finds watched maps,
    /// one month further back each day.
    /// </summary>
    internal static bool CanKeep => LibraryData.Now.WatchedMaps is var watched && watched.Averages == Averages
        && watched.LookedBackTo <= new DateTime(GlobalValues.CurrentDate.Ticks).Date.AddYears(-1);

    internal static void Add(int year, IEnumerable<Statistics.Summary> tournaments)
    {
        var (kept, places) = (new Year(), new Dictionary<string, int>());
        string Place(string id)
        {
            if (!places.TryGetValue(id, out var place))
            {
                places[id] = place = kept.Ids.Count;
                kept.Ids.Add(id);
            }
            return place.ToString(CultureInfo.InvariantCulture);
        }
        string Player(string id, PlayerLine line, int place) =>
            FormattableString.Invariant($"{Place(id)}|{Place(line.TeamId)}|{place}|{line.MapsWon}|{line.Headshots}|{line.MapMvps}|{Pack(line.Stats)}");
        foreach (var t in tournaments)
            kept.Events.Add(new()
            {
                Id = t.Id, Name = t.Name, Logo = t.LogoKey, Mvp = t.MvpId, Tier = (int)t.Tier, IsLan = t.IsLan, IsOver = t.IsOver, Begin = t.Begin, End = t.End,
                Teams = t.Teams.Select(team => $"{Place(team.Key)}|{team.Value.Pack()}").ToList(),
                Players = t.Players.Select(player => Player(player.Key, player.Value.Line, player.Value.Place)).ToList(),
            });
        Now.Years[year] = kept;
        Changed();
    }

    internal static void Forget(int year)
    {
        if (Now.Years.Remove(year)) Changed();
    }

    private static void Changed() => (Career._changed, Career._bytes) = (true, null);

    private const int ScoreField = 11, Lift = 1_000_000;
    private static readonly PlayerStats Lifted = PlayerStats.Unpack($"0,0,0,0,0,0,0,0,0,0,0,{Lift}");

    /// <summary>
    /// <see cref="PlayerStats.Pack"/> rounds rating times rounds to one decimal. Over the 40 rounds of a short tournament that moves the rating by
    /// up to 0.001, enough to show another second decimal. Here it gets six. A rating never goes below 0, so the number is lifted first.
    /// </summary>
    private static string Pack(PlayerStats stats)
    {
        var fields = stats.Pack().Split(',');
        fields[ScoreField] = (stats.Rounds == 0 ? 0 : (stats + Lifted).Rating * stats.Rounds - Lift).ToString("0.######", CultureInfo.InvariantCulture);
        return string.Join(",", fields);
    }

    // Kept as changed until the career is closed, in case a save fails. The bytes are kept too, so that only the first save has to make them.
    private protected override byte[]? Bytes => _changed && _career == GameEvents.Career ? _bytes ??= JsonSerializer.SerializeToUtf8Bytes(_value, Format) : null;

    private protected override void Close() => (_value, _bytes, _career, _changed) = (null, null, -1, false);
}
