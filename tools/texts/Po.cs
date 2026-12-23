using System.Text;

/// <summary>Reads and writes .po files, the usual format for translations.</summary>
static class Po
{
    internal static Dictionary<string, string[]> Read(string file, Action<int> onMistake)
    {
        var texts = new Dictionary<string, string[]>();
        var forms = new SortedDictionary<int, string>();
        var (key, at, where) = ((string?)null, 0, "");
        foreach (var raw in file.Split('\n').Append("msgid \"\""))
        {
            at++;
            var line = raw.Trim();
            if (line == "" || line[0] == '#') continue;
            var quote = line.IndexOf('"');
            var word = quote < 0 ? line : line[..quote].TrimEnd();
            if (word == "msgid")
            {
                if (!string.IsNullOrEmpty(key) && forms.Count > 0 && !forms.ContainsValue("")) texts[key] = forms.Values.ToArray();
                (key, _) = ("", 0);
                forms.Clear();
            }
            if (quote < 0 || Unquote(line[quote..]) is not { } value) { onMistake(at); key = null; continue; }
            if (word != "") where = word;
            if (where == "msgid") key += value;
            else if (where.StartsWith("msgstr"))
            {
                var form = where.Length == 9 ? where[7] - '0' : 0;
                forms[form] = forms.GetValueOrDefault(form, "") + value;
            }
            else if (where != "msgid_plural") { onMistake(at); key = null; }
        }
        return texts;
    }

    internal static string Write(string mod, string code, Language language, List<Text> texts, Dictionary<string, string[]> known)
    {
        var file = new StringBuilder();
        file.Append($"""
            # {mod} in {language.Name}.
            #
            # Is something wrong? Change the text between the quotes after msgstr, and leave msgid as it is.
            # Keep {"{0}"}, {"{1}"} and so on: the game puts a name or a number there. They may move to another place.
            # A text with nothing after msgstr stays English. More: https://eskimodev.github.io/Quality/correct-a-translation
            msgid ""
            msgstr ""
            "Language: {code}\n"
            "Content-Type: text/plain; charset=UTF-8\n"
            "Content-Transfer-Encoding: 8bit\n"
            "Plural-Forms: {language.Rule}\n"

            """.ReplaceLineEndings("\n"));
        foreach (var text in texts)
        {
            file.Append('\n');
            foreach (var hint in text.Hints) file.Append($"#. {hint}\n");
            file.Append($"#: {string.Join(" ", text.Files)}\n");
            Add("msgid", text.Id);
            if (text.Many != null) Add("msgid_plural", text.Many);
            var forms = known.GetValueOrDefault(text.Id);
            if (text.Many == null) Add("msgstr", forms?[0] ?? "");
            else for (var i = 0; i < Math.Max(language.Forms, forms?.Length ?? 0); i++) Add($"msgstr[{i}]", forms?.ElementAtOrDefault(i) ?? "");
        }
        return file.ToString();

        void Add(string word, string value) => file.Append(word).Append(" \"").Append(value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\t", "\\t")).Append("\"\n");
    }

    private static string? Unquote(string quoted)
    {
        if (quoted.Length < 2 || quoted[^1] != '"') return null;
        var text = new StringBuilder();
        for (var i = 1; i < quoted.Length - 1; i++)
        {
            if (quoted[i] == '"') return null;
            if (quoted[i] != '\\') { text.Append(quoted[i]); continue; }
            if (++i == quoted.Length - 1) return null;
            text.Append(quoted[i] switch { 'n' => '\n', 't' => '\t', var other => other });
        }
        return text.ToString();
    }
}
