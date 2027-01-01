using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Quality;

/// <summary>
/// Options as one short line of letters and digits, such as QUALITY1-1-SB1PA0-, followed by the Home layout if the sender added it, and a
/// checksum. A code can come from anyone, so <see cref="Read"/> only takes numbers the menu itself could have set, and one mistake refuses
/// all of it.
/// </summary>
internal static class ShareCode
{
    internal enum Result { Fine, Damaged, Newer }

    /// <param name="Text">The code in capitals and without spaces. Empty unless it is fine.</param>
    /// <param name="Values">The options by their two letters.</param>
    /// <param name="Unknown">How many options a newer version has added, which are left out.</param>
    /// <param name="Home">Null if the sender didn't add it.</param>
    /// <param name="Options">The list of options the sender's version had.</param>
    internal sealed record Reading(Result Result, string Text, IReadOnlyDictionary<string, long> Values, int Unknown, SharedHome? Home = null, long Options = List)
    {
        /// <summary>Whether the sender's version had this option. If not, the code says nothing about it.</summary>
        internal bool Knows(Option option) => !Since.TryGetValue(option.Id, out var list) || Options >= list;
    }

    // List goes up when an option or a panel is added or a default changes. A code with a lower one then has to leave the new options alone.
    private const int Format = 1, List = 6;
    /// <summary>The options that weren't in the first list, with the list they came in.</summary>
    private static readonly Dictionary<string, int> Since = new() { ["JB"] = 2, ["RM"] = 2, ["MN"] = 2, ["MO"] = 2, ["MP"] = 2, ["MQ"] = 2, ["MR"] = 3, ["UA"] = 3, ["UB"] = 3, ["UC"] = 3, ["UD"] = 3, ["RN"] = 4, ["UE"] = 4, ["CW"] = 4, ["CX"] = 4, ["CY"] = 4, ["YA"] = 5, ["YB"] = 5, ["YS"] = 5, ["YT"] = 5, ["JC"] = 6, ["JD"] = 6 };
    private const string Name = "QUALITY";
    private const int Longest = 1000, MostDigits = 10;

    private static readonly Reading Damaged = new(Result.Damaged, "", new Dictionary<string, long>(), 0);

    /// <summary>What goes into a code: allowed values that aren't the default.</summary>
    internal static List<Option> Changed(bool withMoney, bool withCheats) => OptionTable.All.Where(o => o.Group switch
    {
        OptionGroup.Ordinary => true,
        OptionGroup.Money => withMoney,
        OptionGroup.Cheat => withCheats,
        _ => false,
    } && o.Now is { } now && now != o.Default && o.Say(now) != null).ToList();

    internal static string Write(IEnumerable<Option> options, SharedHome? home)
    {
        var text = $"{Name}{Format}-{List}-{string.Concat(options.Where(o => o.Group != OptionGroup.LeftOut).Select(o => $"{o.Id}{o.Now}"))}";
        if (home != null) text += $"-{home.Write()}";
        return $"{text}-{Checksum(text)}";
    }

    internal static Reading Read(string? text)
    {
        if (text == null || text.Length > Longest) return Damaged;
        var clean = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (c is ' ' or '\t' or '\r' or '\n') continue;
            if (c is >= 'a' and <= 'z') clean.Append((char)(c - 'a' + 'A'));
            else if (IsLetter(c) || IsDigit(c) || c == '-') clean.Append(c);
            else return Damaged;
        }

        var code = clean.ToString();
        var parts = code.Split('-');
        if (parts.Length is not (4 or 5) || !parts[0].StartsWith(Name, StringComparison.Ordinal)) return Damaged;
        if (Number(parts[0][Name.Length..]) is not { } format || Number(parts[1]) is not { } list || format < 1 || list < 1) return Damaged;
        if (parts[^1] != Checksum(code[..code.LastIndexOf('-')])) return Damaged;
        if (format > Format) return Damaged with { Result = Result.Newer };

        var (options, values, unknown) = (parts[2], new Dictionary<string, long>(), new HashSet<string>());
        for (var at = 0; at < options.Length;)
        {
            if (at + 2 >= options.Length || !IsLetter(options[at]) || !IsLetter(options[at + 1])) return Damaged;
            var id = options.Substring(at, 2);
            var start = at += 2;
            while (at < options.Length && IsDigit(options[at])) at++;
            if (Number(options[start..at]) is not { } value || values.ContainsKey(id)) return Damaged;
            if (OptionTable.All.FirstOrDefault(o => o.Id == id) is not { } option)
            {
                if (list <= List || !unknown.Add(id)) return Damaged;
                continue;
            }
            if (option.Group == OptionGroup.LeftOut || option.Say(value) == null) return Damaged;
            values.Add(id, value);
        }
        SharedHome? home = null;
        if (parts.Length == 5 && (home = SharedHome.Read(parts[3], list > List)) == null) return Damaged;
        return new(Result.Fine, code, values, unknown.Count, home, list);
    }

    // Not char.IsLetter or IsDigit, which also take those of other alphabets.
    internal static bool IsLetter(char c) => c is >= 'A' and <= 'Z';
    internal static bool IsDigit(char c) => c is >= '0' and <= '9';

    /// <summary>Up to ten digits, written in the only way there is, so without zeros in front.</summary>
    internal static long? Number(string digits)
    {
        if (digits.Length is 0 or > MostDigits || digits.Length > 1 && digits[0] == '0') return null;
        var number = 0L;
        foreach (var c in digits)
        {
            if (!IsDigit(c)) return null;
            number = number * 10 + (c - '0');
        }
        return number;
    }

    /// <summary>CRC-32. It finds typing mistakes. It doesn't say who made the code.</summary>
    internal static string Checksum(string text)
    {
        var sum = uint.MaxValue;
        foreach (var c in text)
        {
            sum ^= c;
            for (var bit = 0; bit < 8; bit++) sum = (sum & 1) != 0 ? sum >> 1 ^ 0xEDB88320 : sum >> 1;
        }
        return $"{~sum:X8}";
    }
}
