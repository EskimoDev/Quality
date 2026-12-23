using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>Finds the texts in C# files: T("..."), T($"...{name}..."), T(number, "one", $"{number} many") and Mark("...").</summary>
static class Source
{
    // What a text is part of says how long it can be. A letter takes about 9 pixels.
    private static readonly Dictionary<string, string> Kinds = new()
    {
        ["Table"] = "Column title", ["SortedTable"] = "Column title", ["Numbers"] = "Below a number, keep it short",
        ["Button"] = "Button, at most 28 letters", ["Buttons"] = "Button, at most 28 letters", ["WindowAction"] = "Button, at most 28 letters",
        ["Header"] = "Heading", ["SubPage"] = "Name of a page in the menu, at most 22 letters", ["Profile"] = "Label of a fact, at most 16 letters",
        ["Send"] = "Email", ["Window"] = "Title of a window", ["Note"] = "Explanation",
    };

    // The rows of the options menu: first the label, then choices, then an explanation.
    private static readonly HashSet<string> Rows = new() { "Toggle", "Choice", "EnumChoice", "Slider", "Text", "Key", "OnlyIf", "Button" };

    internal static List<Text> Collect(string folder, Action<string> onMistake)
    {
        var texts = new Dictionary<string, Text>();
        foreach (var path in Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories).Where(f => !Regex.IsMatch(f, @"[\\/](obj|bin)[\\/]")).Order(StringComparer.Ordinal))
        {
            var file = Path.GetFileName(path);
            var root = CSharpSyntaxTree.ParseText(File.ReadAllText(path), new CSharpParseOptions(LanguageVersion.Latest)).GetRoot();
            var constants = root.DescendantNodes().OfType<FieldDeclarationSyntax>().Where(f => f.Modifiers.Any(SyntaxKind.ConstKeyword)).SelectMany(f => f.Declaration.Variables)
                .Where(v => v.Initializer?.Value is LiteralExpressionSyntax { RawKind: (int)SyntaxKind.NumericLiteralExpression }).ToLookup(v => v.Identifier.Text, v => v.Initializer!.Value.ToString());
            foreach (var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                var name = call.Expression is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.Text: "Words" } } member ? member.Name.Identifier.Text : (call.Expression as IdentifierNameSyntax)?.Identifier.Text;
                if (name is not "T" && (name is not "Mark" || call.ArgumentList.Arguments.Count != 1)) continue;
                var given = call.ArgumentList.Arguments.Select(a => a.Expression).ToList();
                var line = $"{file}, line {call.GetLocation().GetLineSpan().StartLinePosition.Line + 1}";
                var literals = given.Where(IsText).ToList();
                // A text that was put together first can't be found in any file. T(name) on its own is fine: that name has a Mark somewhere.
                if (literals.Count < given.Count && given.Any(g => g.DescendantNodes().Any(IsText) && !IsText(g) && !g.DescendantNodes().OfType<InvocationExpressionSyntax>().Any()))
                    onMistake($"{line}: give T the text itself, not a choice between texts");
                if (literals.Count == 0) continue;
                if (given.Count != (literals.Count == 2 ? 3 : 1)) { onMistake($"{line}: can't tell what the text is"); continue; }
                var (id, _) = Read(literals[0], constants);
                var (many, hint) = Read(literals[^1], constants);
                if (id.Length == 0 || !Regex.Replace(id, @"\{\d+\}", "").Any(char.IsLetter)) continue; // Only a number or a date.
                var hints = new List<string>();
                if (KindOf(call) is { } kind) hints.Add(kind);
                if (hint != "") hints.Add(hint);
                if (NoteFor(call) is { } note) hints.Add(note);
                if (!texts.TryGetValue(id, out var text)) texts[id] = text = new(id, literals.Count == 2 ? many : null, new(), new());
                else if (literals.Count == 2 && text.Many == null || literals.Count == 1 && text.Many != null || literals.Count == 2 && text.Many != many)
                    onMistake($"{line}: \"{id}\" is also used in another way, with or without a number. Change the English a little");
                text.Files.Add(file);
                foreach (var one in hints.Where(h => !text.Hints.Contains(h))) text.Hints.Add(one);
            }
        }
        return texts.Values.ToList();
    }

    private static bool IsText(SyntaxNode node) => node is InterpolatedStringExpressionSyntax or LiteralExpressionSyntax { RawKind: (int)SyntaxKind.StringLiteralExpression };

    /// <summary>The text as QualityLib looks it up: {name} becomes {0}, and spaces around it don't count.</summary>
    private static (string Text, string Hint) Read(ExpressionSyntax node, ILookup<string, string> constants)
    {
        if (node is LiteralExpressionSyntax plain) return (plain.Token.ValueText.Trim(), "");
        var (text, parts) = (new StringBuilder(), new List<string>());
        foreach (var piece in ((InterpolatedStringExpressionSyntax)node).Contents)
        {
            if (piece is InterpolatedStringTextSyntax words) { text.Append(words.TextToken.ValueText); continue; }
            var part = (InterpolationSyntax)piece;
            var name = Regex.Replace(part.Expression.ToString(), @"\s+", " ");
            var value = constants[name].FirstOrDefault();
            text.Append($"{{{parts.Count}}}");
            parts.Add($"{{{parts.Count}}} = {(name.Length > 70 ? name[..70] + "..." : name)}{(value == null ? "" : $", which is {value}")}");
        }
        return (text.ToString().Trim(), string.Join(", ", parts));
    }

    /// <summary>A comment that starts with "Translators:", in front of the line or the statement.</summary>
    private static string? NoteFor(SyntaxNode call) => call.AncestorsAndSelf().TakeWhile(n => n is not TypeDeclarationSyntax)
        .SelectMany(n => n.GetLeadingTrivia().Concat(n is MemberAccessExpressionSyntax member ? member.OperatorToken.LeadingTrivia : default)
            .Concat(n is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax outer } ? outer.OperatorToken.LeadingTrivia : default))
        .Select(t => Regex.Match(t.ToString(), @"^// Translators: (.+?)\s*$")).FirstOrDefault(m => m.Success)?.Groups[1].Value;

    private static string? KindOf(SyntaxNode call)
    {
        var (inLambda, width) = (false, "");
        foreach (var around in call.Ancestors())
        {
            if (around is StatementSyntax or MemberDeclarationSyntax) return null;
            if (around is LambdaExpressionSyntax) inLambda = true;
            // new("Maps", 60f) is a column of 60 pixels.
            if (around is BaseObjectCreationExpressionSyntax { ArgumentList.Arguments: [_, { Expression: LiteralExpressionSyntax { Token.Value: float or int } pixels }, ..] })
                width = $", at most {Convert.ToInt32(pixels.Token.Value) / 9} letters";
            if (around is not InvocationExpressionSyntax outer || outer.Expression.Span.Contains(call.Span)) continue;
            var name = outer.Expression is MemberAccessExpressionSyntax member ? member.Name.Identifier.Text : outer.Expression.ToString();
            var at = outer.ArgumentList.Arguments.IndexOf(a => a.Span.Contains(call.Span));
            if (Rows.Contains(name) && outer.ArgumentList.Arguments.Count > 2)
                return inLambda || outer.ArgumentList.Arguments[at].Expression is ArrayCreationExpressionSyntax or ImplicitArrayCreationExpressionSyntax ? "Choice in the options menu, at most 28 letters"
                    : at == 0 ? "Option in the menu" : name == "Button" && at == 1 ? Kinds[name] : "Explanation under an option";
            if (name is "Group" or "Panel" or "Select" or "ToArray" or "ToList") continue;
            return inLambda || !Kinds.TryGetValue(name, out var kind) ? null : kind + width;
        }
        return null;
    }
}
