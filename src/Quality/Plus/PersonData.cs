using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using QualityLib;

namespace Quality;

internal static partial class PersonCharacter
{
    private const string Id = Plugin.Id + ".person";
    private const int Format = 2, WrongDay = -1;
    private static readonly CareerData<Record> Data = new(Id) { SaveChanges = false };
    private static int _format = Format;
    internal static string Status => !GameEvents.IsCareerOpen || _format == Format ? "" : _format == WrongDay
        ? T("The dates of this save and its characters differ. QP Personality is resting and its file is unchanged.")
        : _format > Format
        ? T("This career needs a newer Quality. QP Personality is resting and its file is unchanged.")
        : T("Quality couldn't read the characters in this career. QP Personality is resting and its file is unchanged.");

    private sealed class Book
    {
        public int Format { get; set; }
        public int Rule { get; set; }
        public int Seed { get; set; }
        /// <summary>The game's own number of this career. A new career in the same slot has another one.</summary>
        public int World { get; set; }
        /// <summary>What was usual at each rating the first time, for both groups of each attribute: slope, start and spread.</summary>
        public double[] Usual { get; set; } = Array.Empty<double>();
        public int Start { get; set; }
        public int Saved { get; set; }
        public int CountedTo { get; set; }
        public int CountFrom { get; set; }
        public bool Paused { get; set; }
        /// <summary>The career went on without this file for so long that its open matters end.</summary>
        public bool Outdated { get; set; }
        public Dictionary<string, Club> Clubs { get; set; } = new();
        public Dictionary<string, int[]> People { get; set; } = null!;
        public string WatchingFor { get; set; } = "";
        public int WatchDay { get; set; }
        public Dictionary<string, int> Watching { get; set; } = new();
        public Dictionary<string, int> Wages { get; set; } = new();
        public HashSet<string> Neutral { get; set; } = new();
        public HashSet<string> Hidden { get; set; } = new();
        public Dictionary<string, Dictionary<string, Dictionary<PersonTrait, DateTime>>> Known { get; set; } = new();

        // Keep optional sections across saves.
        [JsonExtensionData] public Dictionary<string, JsonElement> Other { get; set; } = new();
        /// <summary>The ones about IGL changes, once this part is on. Written back into Other with each save.</summary>
        internal Sections? Sections;
        /// <summary>The career went on without this file since it was written.</summary>
        internal bool Unseen;

        internal bool Valid(int today) => Format == PersonCharacter.Format && Rule is >= 1 and <= PersonNumbers.Rule && Start > 0 && Start <= today
            && Usual is { Length: 0 or 24 } && Usual.All(double.IsFinite) && Enumerable.Range(0, Usual.Length / 3).All(i => Usual[3 * i + 2] > 0)
            && CountedTo >= Start && CountedTo <= today && CountFrom >= 0 && CountFrom <= today
            && Clubs != null && Clubs.All(c => !string.IsNullOrEmpty(c.Key) && c.Value.Valid())
            && People != null && People.All(p => !string.IsNullOrWhiteSpace(p.Key) && p.Value is { Length: MadeWith + 1 } row
                && row[MadeWith] >= 1 && row[MadeWith] <= Rule
                && row.Take(4).All(n => n is >= -2000 and <= 2000)
                && row.Skip(4).Take(4).All(n => Math.Abs((double)n) <= PersonNumbers.Limit * 100)
                && row[Blocked] is >= 0 and < 16 && row[Seen] >= 0 && row[Seen] <= today - Start
                && Enumerable.Range(0, 4).All(i => (row[Blocked] & (1 << i)) != 0 || Math.Abs(row[i]) / 100d >= PersonNumbers.Lean))
            && Watching != null && WatchDay >= 0 && WatchDay <= today && Watching.All(w => w.Value >= Start && w.Value <= WatchDay)
            && Wages != null && Wages.All(w => !string.IsNullOrEmpty(w.Key) && w.Value > 0)
            && Neutral != null && Hidden != null && Neutral.All(People.ContainsKey) && Hidden.All(People.ContainsKey)
            && Known != null && Known.All(c => !string.IsNullOrEmpty(c.Key) && c.Value != null && c.Value.All(p =>
                People.ContainsKey(p.Key) && p.Value != null && p.Value.All(d => Enum.IsDefined(d.Key) && d.Value != default)));
    }

    [JsonConverter(typeof(RecordConverter))]
    private sealed class Record
    {
        internal Book? Book;
        internal bool OtherCareer;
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
                // The game doesn't always empty a slot before a new career.
                if (root.TryGetProperty("World", out var world) && world.GetInt32() is not 0 and var number
                    && GlobalValues.WorldSeed != 0 && number != GlobalValues.WorldSeed) return new() { OtherCareer = true };
                var format = root.GetProperty("Format").GetInt32();
                if (format > Format) return new() { Book = new() { Format = format } };
                if (root.GetProperty("Rule").GetInt32() > PersonNumbers.Rule) return new() { Book = new() { Format = PersonCharacter.Format + 1 } };
                if (format == Format && root.GetProperty("Saved").GetInt32() > Today)
                    return new() { Book = new() { Format = WrongDay } };
                if (format == Format && !root.TryGetProperty("Clubs", out _)) throw new JsonException("Missing clubs.");
                if (root.TryGetProperty("Seed", out _) && root.Deserialize<Book>() is { } book)
                {
                    if (format == 1 && book.Clubs.Count == 0)
                    {
                        // The first builds had no line of the career's own and no rule number for each player.
                        (book.Format, book.CountedTo) = (Format, Today);
                        foreach (var (id, row) in book.People.ToArray())
                            if (row.Length == MadeWith) book.People[id] = row.Append(1).ToArray();
                    }
                    if (!book.Valid(Today)) throw new JsonException("Invalid character record.");
                    // Days without Quality, after an error or with a failed write. Nothing was counted, so they are a pause.
                    if (format == Format && book.Saved < Today)
                        (book.Paused, book.Unseen, book.Outdated) = (true, true, book.Outdated || Today - book.Saved > PlusNumbers.CountedDays);
                    return new() { Book = book };
                }
                throw new JsonException("Incomplete character record.");
            }
            catch (Exception e)
            {
                Plugin.Logger.LogError($"QP Personality left a damaged file alone. {e.Message}");
                return new() { Book = new() };
            }
        }

        // CareerData normally indents every number on a line of its own.
        public override void Write(Utf8JsonWriter writer, Record value, JsonSerializerOptions options)
        {
            lock (Gate)
            {
                (value.Book!.Saved, value.Book.World) = (Today, GlobalValues.WorldSeed);
                KeepSections(value.Book);
                writer.WriteRawValue(JsonSerializer.SerializeToUtf8Bytes(value.Book), skipInputValidation: true);
            }
        }
    }

    private static bool Exists => File.Exists(Path.Combine(BackupStorage.GetSlotPath(SlotController.CurrentSlot), "Mods", Id + ".json"));

    /// <summary>Whether the open career already has characters, also while they rest.</summary>
    internal static bool IsKept { get { lock (Gate) return GameEvents.IsCareerOpen && Exists && !Data.Value.OtherCareer; } }

    /// <param name="starts">Whether a career without a record gets one.</param>
    private static Book? Open(bool starts = true)
    {
        var record = Data.Value;
        if (record.Book == null)
        {
            // CareerData also returns an empty record for unreadable JSON. Keep the original as well as its backup.
            if (Exists && !record.OtherCareer)
                record.Book = new();
            else if (!starts) return null;
            else record.Book = new()
            {
                Format = Format, Rule = PersonNumbers.Rule, Start = Today, CountedTo = Today, People = new(),
                Seed = Seed(17, SlotController.CurrentSlot)
            };
        }
        _format = record.Book.Format;
        if (_format == Format) return record.Book;
        Messages.Show(Status, 15f, null, null, true);
        return null;
    }
}
