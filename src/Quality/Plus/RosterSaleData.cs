using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using QualityLib;

namespace Quality;

/// <summary>
/// The roster letters of one career. Version 1. A damaged or newer file is left on disk. Missing parts are empty.
/// An entry dated after today is dropped, because this career has not reached it.
/// </summary>
internal static class RosterSaleData
{
    internal const int Ok = 0, Damaged = 1, Newer = 2, OtherCareer = 3;
    private const int Version = 1;
    private const string Name = QualityPlus.Id + ".roster";
    private static readonly CareerData<Record> Data = new(Name) { SaveChanges = false };
    private static bool _sold;

    internal static int Day => (int)(Today.Ticks / TimeSpan.TicksPerDay);
    internal static int WorldId => GlobalValues.WorldSeed;
    internal static bool Saving => Data.SaveChanges;
    /// <summary>A damaged, newer or other-career file. Nothing may act on it, and it is not written.</summary>
    internal static bool LeftAlone => GameEvents.IsCareerOpen && Data.Value.Bad;
    internal static SaleFile Current
    {
        get
        {
            var live = Data.Value;
            if (live.Bad) return live.File ?? new SaleFile();
            if (live.File == null) live.File = new SaleFile { Version = Version, World = WorldId };
            return live.File;
        }
    }
    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;
    private static string PathOf => Path.Combine(BackupStorage.GetSlotPath(SlotController.CurrentSlot), "Mods", Name + ".json");

    internal static void Opened()
    {
        if (!GameEvents.IsCareerOpen) return;
        Data.SaveChanges = _sold = false;
        var live = Data.Value; // Another part can have asked for it before this.
        if (!live.IsRead && File.Exists(PathOf)) { live.Bad = true; live.Code = Damaged; }
        if (live.Bad)
        {
            Data.SaveChanges = false;
            if (live.Code == Newer) Plugin.Logger.LogWarning("The roster sale file is newer, so it was left alone.");
            else if (live.Code == OtherCareer) Plugin.Logger.LogWarning("The roster sale file belongs to another career, so it was left alone.");
            else Plugin.Logger.LogWarning("The roster sale file is damaged, so it was left alone.");
            return;
        }
        live.File ??= new SaleFile { Version = Version, World = WorldId };
        Data.SaveChanges = RosterSale.IsOn;
    }

    internal static void AllowSave(bool on)
    {
        if (!GameEvents.IsCareerOpen) return;
        Data.SaveChanges = (on || _sold) && !Data.Value.Bad;
    }

    /// <summary>A sale can't be undone by the switch, so it is written until the career closes, also with the switch off.</summary>
    internal static void SaleDone()
    {
        _sold = true;
        AllowSave(true);
    }

    internal static void Reset()
    {
        if (!GameEvents.IsCareerOpen) return;
        _sold = false;
        var live = Data.Value;
        live.Bad = false;
        live.Code = Ok;
        live.File = new SaleFile { Version = Version, World = WorldId };
        Data.SaveChanges = RosterSale.IsOn;
    }

    internal static string Export() => JsonSerializer.Serialize(Data.Value.File ?? new SaleFile());

    internal static bool Import(string json)
    {
        var record = FromText(json, Day, WorldId);
        if (record.Bad || record.File == null) return false;
        var live = Data.Value;
        live.Bad = false;
        live.Code = Ok;
        live.File = record.File;
        Data.SaveChanges = RosterSale.IsOn;
        return true;
    }

    internal static Record FromText(string json, int today, int world)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return From(doc.RootElement, today, world);
        }
        catch (Exception) { return new Record { Bad = true, Code = Damaged }; }
    }

    internal static Record From(JsonElement root, int today, int world)
    {
        if (root.ValueKind != JsonValueKind.Object) return new Record { Bad = true, Code = Damaged };
        var version = root.TryGetProperty("Version", out var found) && found.TryGetInt32(out var number) ? number : Version;
        if (version > Version) return new Record { Bad = true, Code = Newer };
        if (root.TryGetProperty("World", out var worldValue) && worldValue.TryGetInt32(out var stored) && stored != 0 && world != 0 && stored != world)
            return new Record { Bad = true, Code = OtherCareer };
        SaleFile file;
        try { file = root.Deserialize<SaleFile>() ?? new SaleFile(); }
        catch (Exception) { return new Record { Bad = true, Code = Damaged }; }
        file.Version = Version;
        file.Club ??= "";
        file.Done ??= new List<Done>();
        file.BuyBack ??= new List<Hold>();
        foreach (var done in file.Done)
        {
            if (done == null) continue;
            if (done.Ids == null) done.Ids = new List<string>();
            if (done.Buyer == null) done.Buyer = "";
        }
        file.Done.RemoveAll(d => d == null || string.IsNullOrEmpty(d.Id) || d.Day <= 0 || d.Day > today);
        file.BuyBack.RemoveAll(b => b == null || string.IsNullOrEmpty(b.Id) || b.From <= 0 || b.From > today);
        if (file.LastLetter > today) file.LastLetter = 0;
        if (file.LastSale > today) file.LastSale = 0;
        if (file.Again > today) file.Again = 0;
        if (file.Again <= 0) file.Again = file.ReplyFrom = file.RepliedOn = 0;
        if (file.ReplyFrom > 0) file.ReplyFrom = Math.Clamp(file.ReplyFrom, file.Again, file.Again + RosterSaleRules.AnswerDays);
        if (file.RepliedOn > today || file.RepliedOn < file.Again) file.RepliedOn = 0; // The answer hasn't come yet.
        if (file.RollWeek > today / 7) { file.RollWeek = 0; file.Rolled = false; file.RollHit = false; }
        if (file.Open != null && (string.IsNullOrEmpty(file.Open.Key) || string.IsNullOrEmpty(file.Open.Buyer) || file.Open.Sent <= 0 || file.Open.Sent > today || !float.IsFinite(file.Open.Factor)))
            file.Open = null;
        if (file.Open != null)
        {
            file.Open.Players ??= new List<Seat>();
            file.Open.Players.RemoveAll(p => p == null || string.IsNullOrEmpty(p.Id));
            if (file.Open.Players.Select(p => p.Id).Distinct().Count() < file.Open.Players.Count) return new Record { Bad = true, Code = Damaged };
            file.Open.Subject ??= "";
            if (!Settle(file.Open, today)) file.Open = null;
        }
        return new Record { File = file };
    }

    /// <summary>Dates that are missing or make no sense get the ordinary ones, and an answer from a later day hasn't been given yet. False if the letter is over.</summary>
    private static bool Settle(Letter letter, int today)
    {
        var last = letter.Sent + RosterSaleRules.AnswerDays;
        if (letter.Deadline < letter.Sent || letter.Deadline > last) letter.Deadline = last;
        if (letter.Asked && letter.AskedOn > today)
        {
            if (letter.Offered > 0) letter.Price = letter.Offered;
            letter.Asked = false;
            letter.AskedOn = letter.Offered = 0;
        }
        if (!letter.Asked) foreach (var seat in letter.Players) seat.Kept = false;
        if (!letter.Answered || letter.AnsweredOn > today)
        {
            letter.Answered = letter.Accepted = false;
            letter.AnsweredOn = letter.Leave = 0;
            return true;
        }
        if (letter.Accepted && letter.Leave <= letter.Sent) letter.Leave = Math.Max(letter.Sent, letter.AnsweredOn) + 1;
        if (letter.Leave > today + 1) letter.Leave = today + 1; // A wait for a tournament goes on day by day.
        return letter.Accepted;
    }

    internal static int AddMonths(int day, int months) =>
        (int)(new DateTime(day * TimeSpan.TicksPerDay).AddMonths(months).Ticks / TimeSpan.TicksPerDay);

    [JsonConverter(typeof(RecordConverter))]
    internal sealed class Record
    {
        internal SaleFile? File;
        internal bool Bad, IsRead;
        internal int Code;
    }

    internal sealed class SaleFile
    {
        public int Version { get; set; } = RosterSaleData.Version;
        public int World { get; set; }
        public int Saved { get; set; }
        /// <summary>The club of the last letter or offer. Empty before the first one.</summary>
        public string Club { get; set; } = "";
        public Letter? Open { get; set; }
        public List<Done> Done { get; set; } = new();
        public int LastLetter { get; set; }
        public int LastSale { get; set; }
        public List<Hold> BuyBack { get; set; } = new();
        public int RollWeek { get; set; }
        public bool Rolled { get; set; }
        public bool RollHit { get; set; }
        /// <summary>The day the player last offered the roster. The next time is counted from it.</summary>
        public int Again { get; set; }
        /// <summary>The first day a club can answer that. 0 if nothing was offered.</summary>
        public int ReplyFrom { get; set; }
        /// <summary>The day of the letter or of the no. 0 while the roster is on offer.</summary>
        public int RepliedOn { get; set; }
        /// <summary>Offered by the test tools, without the 180 days.</summary>
        public bool AnyPlayers { get; set; }
        [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
    }

    internal sealed class Letter
    {
        public string Key { get; set; } = "";
        public string Buyer { get; set; } = "";
        public bool Academy { get; set; }
        public int Sent { get; set; }
        public int Deadline { get; set; }
        public float Factor { get; set; }
        public int Price { get; set; }
        public List<Seat> Players { get; set; } = new();
        public long Mail { get; set; }
        public string Subject { get; set; } = "";
        public bool Answered { get; set; }
        public bool Accepted { get; set; }
        public int AnsweredOn { get; set; }
        public int Leave { get; set; }
        public bool Loose { get; set; }
        /// <summary>What the roster was worth when the letter was sent. 0 in a letter from before this was kept.</summary>
        public int Market { get; set; }
        /// <summary>The buyer has answered a new price or fewer players. That happens once.</summary>
        public bool Asked { get; set; }
        public int AskedOn { get; set; }
        /// <summary>The price before that.</summary>
        public int Offered { get; set; }
    }

    internal sealed class Seat
    {
        public string Id { get; set; } = "";
        public int Value { get; set; }
        public bool Yes { get; set; }
        /// <summary>Wants to go, but the player keeps them.</summary>
        public bool Kept { get; set; }
        [JsonIgnore] public bool Goes => Yes && !Kept;
    }

    internal sealed class Done
    {
        public string Id { get; set; } = "";
        public int Day { get; set; }
        public List<string> Ids { get; set; } = new();
        public bool Money { get; set; }
        public bool Points { get; set; }
        public string Buyer { get; set; } = "";
        public bool Academy { get; set; }
        public int Price { get; set; }
    }

    internal sealed class Hold
    {
        public string Id { get; set; } = "";
        public int From { get; set; }
        public int Until { get; set; }
    }

    private sealed class RecordConverter : JsonConverter<Record>
    {
        public override bool HandleNull => true;
        public override Record Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            try
            {
                using var json = JsonDocument.ParseValue(ref reader);
                var record = From(json.RootElement, Day, WorldId);
                record.IsRead = true;
                return record;
            }
            catch (Exception e)
            {
                Plugin.Logger.LogWarning($"The roster sale file can't be read, so it was left alone. {e.Message}");
                return new Record { Bad = true, Code = Damaged, IsRead = true };
            }
        }

        public override void Write(Utf8JsonWriter writer, Record value, JsonSerializerOptions options)
        {
            var file = value.File ?? new SaleFile();
            file.Version = Version;
            file.World = WorldId;
            file.Saved = Day;
            JsonSerializer.Serialize(writer, file, options);
        }
    }
}
