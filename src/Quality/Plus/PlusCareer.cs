using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using QualityLib;

namespace Quality;

/// <summary>
/// Whether the player wants Quality Plus in the open career. The answer counts only in the save slot it was given in and for the same world, so a copy
/// of a save asks again, and so does a new career in an old slot.
/// </summary>
internal static class PlusCareer
{
    private const int Format = 1;
    private static readonly CareerData<Record> Data = new(QualityPlus.Id + ".career") { SaveChanges = false };

    /// <summary>Null while there is no answer that counts here.</summary>
    internal static bool? Answer => GameEvents.IsCareerOpen ? Data.Value.Answer : null;

    /// <summary>The file has a yes for the same world in another slot.</summary>
    internal static bool IsCopy => GameEvents.IsCareerOpen && Data.Value.IsCopy;

    /// <summary>Nothing is written for a career until there is an answer in it.</summary>
    internal static void Opened() => Data.SaveChanges = false;

    internal static void Give(bool yes)
    {
        if (!GameEvents.IsCareerOpen) return;
        var record = Data.Value;
        (record.Answer, record.Slot, record.World) = (yes, SlotController.CurrentSlot, GlobalValues.WorldSeed);
        Data.SaveChanges = !record.IsNewer; // The answer then counts until the career closes.
    }

    internal static void Restore(bool? answer)
    {
        if (!GameEvents.IsCareerOpen) return;
        if (answer is bool yes) { Give(yes); return; }
        var record = Data.Value;
        record.Answer = null;
        record.IsCopy = false;
        Data.SaveChanges = false;
    }

    [JsonConverter(typeof(RecordConverter))]
    private sealed class Record
    {
        internal bool? Answer;
        internal string Slot = "";
        /// <summary>The game's own number of this career.</summary>
        internal int World;
        internal bool IsCopy, IsNewer;
    }

    private sealed class RecordConverter : JsonConverter<Record>
    {
        public override bool HandleNull => true;
        public override Record Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            using var json = JsonDocument.ParseValue(ref reader);
            try
            {
                var root = json.RootElement;
                if (root.GetProperty("Format").GetInt32() > Format) return new() { IsNewer = true };
                var record = new Record { Slot = root.GetProperty("Slot").GetString() ?? "", World = root.GetProperty("World").GetInt32() };
                var yes = root.GetProperty("Answer").GetBoolean();
                if (record.World == 0 || record.World != GlobalValues.WorldSeed) return new();
                if (record.Slot == SlotController.CurrentSlot) record.Answer = yes;
                else record.IsCopy = yes;
                return record;
            }
            catch (Exception e)
            {
                Plugin.Logger.LogWarning($"The answer about Quality Plus in this career makes no sense, so it asks again. {e.Message}");
                return new();
            }
        }

        public override void Write(Utf8JsonWriter writer, Record value, JsonSerializerOptions options) =>
            JsonSerializer.Serialize(writer, new { Format, value.Answer, value.Slot, value.World }, options);
    }
}
