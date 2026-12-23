global using static QualityLib.Words;

namespace QualityLib;

/// <summary>Every text the player sees goes through here, so it can be translated. See docs/translations.md.</summary>
internal static class Words
{
    private static readonly QualityLib.Translations Texts = QualityLib.Translations.Of(Plugin.Id);

    /// <summary>The text in the player's language. Also for numbers and dates with a format, such as {date:d MMM}.</summary>
    internal static string T(string english) => Texts.Text(english);
    internal static string T(QualityLib.Phrase english) => Texts.Text(english);

    /// <summary>A text that depends on a number.</summary>
    internal static string T(long number, string one, string many) => Texts.Count(number, one, many);
    internal static string T(long number, string one, QualityLib.Phrase many) => Texts.Count(number, one, many);
    internal static string T(long number, QualityLib.Phrase one, QualityLib.Phrase many) => Texts.Count(number, one, many);

    /// <summary>A name that must stay English in the code, for example because it is saved. The menu looks it up when it is shown.</summary>
    internal static string Mark(string english) => english;
}
