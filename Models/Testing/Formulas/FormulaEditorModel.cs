using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Testing.Formulas;

/// <summary>The colour class of a span of formula source in the formula editor.</summary>
public enum HighlightClass { Input, Test, Unit, Const, Function, Symbol, Number, String, Comment, Error, Plain }

/// <summary>
/// A span of the normalized formula source (<see cref="FormulaLexer.Normalize"/>) drawn in one colour
/// class. <c>Message</c> is set on error runs (the problem shown when hovering).
/// </summary>
public sealed record HighlightRun(int Start, int Length, HighlightClass Class, string? Message);

/// <summary>
/// One entry of the formula editor's completion list. <c>Insert</c> replaces the typed prefix;
/// <c>Detail</c> is a function's description, an input's symbol or a Greek letter.
/// </summary>
public sealed record Completion(string Label, string Insert, string? Detail);

/// <summary>
/// The UI-free logic of the formula editor (<c>Controls/FormulaEditor</c>): colour classes, completions,
/// bracket matching and click-to-fix. Positions are 0-based offsets into the normalized source; the
/// editor always holds normalized text, so its caret positions can be passed straight in.
/// No method throws for any input.
/// </summary>
public static class FormulaEditorModel
{
    // Words drawn as symbols: operator words, big operators and cases (parser keywords), Greek letters.
    private static readonly HashSet<string> SymbolWords = new(StringComparer.Ordinal)
    {
        "times", "dot", "and", "or", "not", "lt", "lt.eq", "gt", "gt.eq", "eq", "eq.not",
        "sum", "product", "cases",
    };

    private static readonly string[] Namespaces = { "test.", "unit.", "const." };
    private static readonly string[] BuiltInConstants = { "pi", "e" };

    /// <summary>
    /// Colour runs for <paramref name="source"/>: lexer token classes with the validator's problems
    /// (checked against <paramref name="schema"/>, null = no names) laid over them as error runs.
    /// The runs cover the normalized source without gaps or overlaps, in order.
    /// </summary>
    public static IReadOnlyList<HighlightRun> Highlight(string source, FormulaSchema? schema, FormulaKind kind)
    {
        var s = FormulaLexer.Normalize(source ?? string.Empty);
        IReadOnlyList<FormulaError> errors;
        try
        {
            errors = string.IsNullOrWhiteSpace(s)
                ? Array.Empty<FormulaError>()
                : FormulaValidator.Validate(s, schema ?? FormulaSchema.Empty, kind);
        }
        catch (Exception)
        {
            errors = Array.Empty<FormulaError>();
        }
        return Highlight(s, errors);
    }

    /// <summary>
    /// Colour runs for the normalized <paramref name="normalized"/> from lexer tokens, with
    /// <paramref name="errors"/> (positions into the same string) laid over them. The editor calls
    /// this with no errors on every keystroke and with the validator's errors after the debounce.
    /// </summary>
    internal static IReadOnlyList<HighlightRun> Highlight(string normalized, IReadOnlyList<FormulaError> errors)
    {
        var s = normalized ?? string.Empty;
        var n = s.Length;
        if (n == 0) return Array.Empty<HighlightRun>();

        var classes = new HighlightClass[n];
        var messages = new string?[n];
        for (var i = 0; i < n; i++) classes[i] = HighlightClass.Plain;

        foreach (var token in FormulaLexer.Tokenize(s))
        {
            var cls = ClassOf(token);
            var end = Math.Min(n, token.Start + token.Length);
            for (var i = Math.Max(0, token.Start); i < end; i++)
            {
                classes[i] = cls;
                messages[i] = cls == HighlightClass.Error ? token.Message : null;
            }
        }

        foreach (var error in errors ?? Array.Empty<FormulaError>())
        {
            if (error is null) continue;
            // A problem with no length (e.g. "missing ')'" at the end) marks one character so it can be seen.
            var start = Math.Max(0, error.Start);
            var length = Math.Max(0, error.Length);
            if (length == 0)
            {
                if (start >= n) start = n - 1;
                length = 1;
            }
            var end = Math.Min(n, start + length);
            for (var i = start; i < end; i++)
            {
                classes[i] = HighlightClass.Error;
                messages[i] = error.Message;
            }
        }

        var runs = new List<HighlightRun>();
        var runStart = 0;
        for (var i = 1; i <= n; i++)
        {
            if (i < n && classes[i] == classes[runStart] && messages[i] == messages[runStart]) continue;
            runs.Add(new HighlightRun(runStart, i - runStart, classes[runStart], messages[runStart]));
            runStart = i;
        }
        return runs;
    }

    private static HighlightClass ClassOf(FormulaToken token) => token.Kind switch
    {
        TokenKind.Reference => token.Reference switch
        {
            ReferenceKind.Test => HighlightClass.Test,
            ReferenceKind.Unit => HighlightClass.Unit,
            ReferenceKind.Const => HighlightClass.Const,
            _ => HighlightClass.Input,
        },
        TokenKind.Word when FormulaFunctions.TryGet(token.Text, out _) => HighlightClass.Function,
        TokenKind.Word when SymbolWords.Contains(token.Text) || FormulaFunctions.GreekSymbols.Contains(token.Text)
            => HighlightClass.Symbol,
        TokenKind.Number => HighlightClass.Number,
        TokenKind.String => HighlightClass.String,
        TokenKind.Comment => HighlightClass.Comment,
        TokenKind.Error => HighlightClass.Error,
        _ => HighlightClass.Plain,
    };

    /// <summary>
    /// Completions at <paramref name="caret"/>: after <c>{</c> the schema's input ids, then
    /// <c>test.</c>, <c>unit.</c>, <c>const.</c>; after <c>{test.</c> the earlier test ids (inserting
    /// <c>id.result}</c>); after <c>{unit.</c> / <c>{const.</c> their names; after <c>{id.</c> the input
    /// properties; after a bare word prefix the functions (inserting <c>name(</c>) then the Greek
    /// symbols; with no prefix outside a reference, every function (Ctrl+Space). Entries are filtered
    /// by the typed prefix (case ignored); none inside a string or comment.
    /// </summary>
    public static IReadOnlyList<Completion> Completions(string source, int caret, FormulaSchema? schema)
    {
        var s = source ?? string.Empty;
        if (caret < 0 || caret > s.Length) return Array.Empty<Completion>();
        var sc = schema ?? FormulaSchema.Empty;
        if (InsideStringOrComment(s, caret)) return Array.Empty<Completion>();

        var start = PrefixStart(s, caret);
        var prefix = s.Substring(start, caret - start);
        var before = start > 0 ? s[start - 1] : '\0';
        var list = new List<Completion>();

        if (before == '{')
        {
            foreach (var input in sc.Inputs)
                list.Add(new Completion(input.Id, input.Id + "}", input.Symbol ?? ReadingsDetail(input)));
            foreach (var ns in Namespaces) list.Add(new Completion(ns, ns, NamespaceDetail(ns)));
        }
        else if (before == '.')
        {
            var path = ReferencePathBefore(s, start - 1);
            if (path is null) return Array.Empty<Completion>();
            switch (path)
            {
                case "test":
                    foreach (var id in sc.EarlierTestIds) list.Add(new Completion(id, id + ".result}", "earlier test"));
                    break;
                case "unit":
                    foreach (var name in sc.UnitAttributes) list.Add(new Completion(name, name + "}", "unit attribute"));
                    break;
                case "const":
                    foreach (var name in sc.Constants.Concat(BuiltInConstants).Distinct(StringComparer.Ordinal))
                        list.Add(new Completion(name, name + "}", "constant"));
                    break;
                default:
                    if (path.StartsWith("test.", StringComparison.Ordinal))
                    {
                        list.Add(new Completion("result", "result}", "the test's result"));
                    }
                    else if (path.StartsWith("unit.", StringComparison.Ordinal)
                             || path.StartsWith("const.", StringComparison.Ordinal) || path.Contains('.'))
                    {
                        return Array.Empty<Completion>();
                    }
                    else
                    {
                        var input = sc.Inputs.FirstOrDefault(i => i.Id == path);
                        foreach (var property in FormulaValidator.InputProperties)
                        {
                            if (property == "target" && input is { HasTarget: false }) continue;
                            list.Add(new Completion(property, property + "}", input?.Symbol));
                        }
                    }
                    break;
            }
        }
        else
        {
            if (prefix.Length > 0 && !char.IsLetter(prefix[0])) return Array.Empty<Completion>();
            foreach (var f in FormulaFunctions.All) list.Add(new Completion(f.Name, f.Name + "(", f.Description));
            if (prefix.Length > 0)
            {
                var greek = FormulaFunctions.GreekSymbols;
                for (var i = 0; i < greek.Count; i++)
                    list.Add(new Completion(greek[i], greek[i], GreekLetter(i, greek.Count)));
            }
        }

        if (prefix.Length == 0) return list;
        return list.Where(c => c.Label.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>
    /// Start of the identifier being typed before <paramref name="caret"/> (letters, digits and
    /// <c>_</c>); the text from there to the caret is what an accepted completion replaces.
    /// </summary>
    internal static int PrefixStart(string source, int caret)
    {
        var s = source ?? string.Empty;
        var i = Math.Clamp(caret, 0, s.Length);
        while (i > 0 && (char.IsLetterOrDigit(s[i - 1]) || s[i - 1] == '_')) i--;
        return i;
    }

    // The path between the "{" and the "." at dotIndex, or null when the dot is not inside a reference.
    private static string? ReferencePathBefore(string s, int dotIndex)
    {
        var i = dotIndex - 1;
        while (i >= 0 && (char.IsLetterOrDigit(s[i]) || s[i] == '_' || s[i] == '.')) i--;
        if (i < 0 || s[i] != '{') return null;
        var path = s.Substring(i + 1, dotIndex - i - 1).Trim();
        return path.Length == 0 ? null : path;
    }

    private static bool InsideStringOrComment(string s, int caret)
    {
        foreach (var token in FormulaLexer.Tokenize(s))
        {
            if (token.Start >= caret) break;
            var end = token.Start + token.Length;
            if (token.Kind == TokenKind.Comment && caret <= end) return true;
            if (token.Kind == TokenKind.String && caret < end) return true;
            if (token.Kind == TokenKind.Error && token.Text.StartsWith('"') && caret <= end) return true;
        }
        return false;
    }

    private static string ReadingsDetail(InputSchema input) => input.Readings switch
    {
        "1" => "input",
        "n" => "input, readings",
        _ => $"input, {input.Readings} readings",
    };

    private static string NamespaceDetail(string ns) => ns switch
    {
        "test." => "result of an earlier test",
        "unit." => "unit attribute",
        _ => "constant",
    };

    // α…ρ are U+03B1…U+03C1; U+03C2 is the final sigma, so σ…ω follow one code point later.
    private static string? GreekLetter(int index, int count)
    {
        if (count != 24) return null;
        var code = index <= 16 ? 0x3B1 + index : 0x3B2 + index;
        return ((char)code).ToString();
    }

    /// <summary>
    /// The bracket pair next to <paramref name="caret"/> — <c>()</c>, <c>[]</c> or a reference's
    /// <c>{}</c> — as the opening bracket's position and the length up to and including the closing
    /// one; the bracket just before the caret is tried first, then the one after it. Brackets inside
    /// strings and comments are ignored. Null when there is no matched bracket at the caret.
    /// </summary>
    public static (int Start, int Length)? MatchingBracket(string source, int caret)
    {
        var s = source ?? string.Empty;
        if (caret < 0 || caret > s.Length || s.Length == 0) return null;
        var tokens = FormulaLexer.Tokenize(s);

        var pairs = new List<(int Open, int Close)>();
        var stack = new Stack<(int Index, char Bracket)>();
        foreach (var token in tokens)
        {
            if (token.Kind == TokenKind.Reference)
            {
                // Only a closed reference is a pair; an unterminated "{abc" never matches.
                var last = token.Start + token.Length - 1;
                if (token.Length >= 2 && last < s.Length && s[token.Start] == '{' && s[last] == '}')
                    pairs.Add((token.Start, last));
                continue;
            }
            if (token.Kind != TokenKind.Symbol || token.Length != 1) continue;
            var c = token.Text[0];
            if (c is '(' or '[')
            {
                stack.Push((token.Start, c));
            }
            else if (c is ')' or ']')
            {
                var open = c == ')' ? '(' : '[';
                if (stack.Count > 0 && stack.Peek().Bracket == open) pairs.Add((stack.Pop().Index, token.Start));
                else stack.Clear(); // a mismatch: brackets before it cannot be paired reliably
            }
        }

        foreach (var index in new[] { caret - 1, caret })
        {
            if (index < 0 || index >= s.Length) continue;
            foreach (var (open, close) in pairs)
                if (open == index || close == index) return (open, close - open + 1);
        }
        return null;
    }

    /// <summary>
    /// <paramref name="source"/> (normalized) with <paramref name="error"/>'s span replaced by its
    /// <see cref="FormulaError.Replacement"/>, or null when the error has no replacement or its span
    /// lies outside the source.
    /// </summary>
    public static string? ApplyFix(string source, FormulaError error)
    {
        if (error?.Replacement is null) return null;
        var s = FormulaLexer.Normalize(source ?? string.Empty);
        if (error.Start < 0 || error.Length < 0 || error.Start + error.Length > s.Length) return null;
        return s.Substring(0, error.Start) + error.Replacement + s.Substring(error.Start + error.Length);
    }
}
