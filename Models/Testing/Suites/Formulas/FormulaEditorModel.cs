using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Testing.Suites.Formulas;

/// <summary>The colour class of a span of formula source in the formula editor.</summary>
public enum HighlightClass { Input, Test, Unit, Const, Function, Symbol, Number, String, Comment, Error, Plain }

/// <summary>
/// A span of the formula source drawn in one colour class. <c>Message</c> is set on error runs (the
/// problem shown when hovering).
/// </summary>
public sealed record HighlightRun(int Start, int Length, HighlightClass Class, string? Message);

/// <summary>
/// One entry of the formula editor's completion list. <c>Insert</c> replaces the typed prefix;
/// <c>Detail</c> is a short description, an input's readings rule or a Greek letter.
/// </summary>
public sealed record Completion(string Label, string Insert, string? Detail);

/// <summary>
/// The UI-free logic of the formula editor (<c>Controls/FormulaEditor</c>): colour classes, completions,
/// bracket matching and click-to-fix, written on the suite engine. Positions are 0-based offsets into the
/// formula text exactly as typed (the suite lexer reads <c>×</c>, <c>≤</c> and curly quotes in place, so the
/// editor does not rewrite the text). No method throws for any input.
/// </summary>
public static class FormulaEditorModel
{
    /// <summary>The properties of an input that follow its id in a <c>{id.property}</c> variable.</summary>
    public static readonly IReadOnlyList<string> InputProperties = new[]
    {
        "average", "mean", "target", "sd", "cov", "min", "max", "range", "sum", "count", "median", "first", "last", "worst"
    };

    // Words drawn as symbols: operator words, big operators and cases.
    private static readonly HashSet<string> SymbolWords = new(StringComparer.Ordinal)
    {
        "times", "dot", "and", "or", "not", "lt", "lt.eq", "gt", "gt.eq", "eq", "eq.not",
        "sum", "product", "cases",
    };

    private static readonly string[] Keywords = { "sum", "product", "cases" };

    private static readonly (string Name, string Letter)[] Greek =
    {
        ("alpha", "α"), ("beta", "β"), ("gamma", "γ"), ("delta", "δ"), ("epsilon", "ε"), ("zeta", "ζ"),
        ("eta", "η"), ("theta", "θ"), ("iota", "ι"), ("kappa", "κ"), ("lambda", "λ"), ("mu", "μ"),
        ("nu", "ν"), ("xi", "ξ"), ("omicron", "ο"), ("pi", "π"), ("rho", "ρ"), ("sigma", "σ"),
        ("tau", "τ"), ("upsilon", "υ"), ("phi", "φ"), ("chi", "χ"), ("psi", "ψ"), ("omega", "ω"),
    };

    private static readonly string[] Namespaces = { "test.", "unit.", "const." };
    private static readonly string[] BuiltInConstants = { "pi", "e" };

    /// <summary>
    /// Colour runs for <paramref name="source"/>: lexer token classes with the problems found laid over them
    /// as error runs. With a <paramref name="context"/> the problems are the validator's; without one they
    /// are only the parse errors. The runs cover the source without gaps or overlaps, in order.
    /// </summary>
    public static IReadOnlyList<HighlightRun> Highlight(string source, ValidationContext? context)
    {
        var s = source ?? string.Empty;
        return HighlightWithErrors(s, ErrorsOf(s, context));
    }

    /// <summary>
    /// The problems of <paramref name="source"/>: validator errors with a context, parse errors without.
    /// Empty for blank text; never throws.
    /// </summary>
    public static IReadOnlyList<FormulaError> ErrorsOf(string source, ValidationContext? context)
    {
        var s = source ?? string.Empty;
        if (string.IsNullOrWhiteSpace(s)) return Array.Empty<FormulaError>();
        try
        {
            return context is null ? FormulaParser.Parse(s).Errors : FormulaValidator.Validate(s, context).Errors;
        }
        catch (Exception)
        {
            return Array.Empty<FormulaError>();
        }
    }

    /// <summary>
    /// Colour runs for <paramref name="source"/> from lexer tokens, with <paramref name="errors"/>
    /// (positions into the same string) laid over them. The editor calls this with no errors on every
    /// keystroke and with the validator's errors after the debounce.
    /// </summary>
    internal static IReadOnlyList<HighlightRun> HighlightWithErrors(string source, IReadOnlyList<FormulaError> errors)
    {
        var s = source ?? string.Empty;
        var n = s.Length;
        if (n == 0) return Array.Empty<HighlightRun>();

        var classes = new HighlightClass[n];
        var messages = new string?[n];
        for (var i = 0; i < n; i++) classes[i] = HighlightClass.Plain;

        var lexed = FormulaLexer.Tokenize(s);
        foreach (var token in lexed.Tokens)
        {
            if (token.Kind == TokenKind.End) continue;
            Paint(classes, token.Start, token.Length, ClassOf(token));
        }
        foreach (var (start, length) in CommentSpans(s, lexed))
            Paint(classes, start, length, HighlightClass.Comment);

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

    private static void Paint(HighlightClass[] classes, int start, int length, HighlightClass cls)
    {
        var end = Math.Min(classes.Length, start + length);
        for (var i = Math.Max(0, start); i < end; i++) classes[i] = cls;
    }

    private static HighlightClass ClassOf(Token token) => token.Kind switch
    {
        TokenKind.Variable => token.Text.StartsWith("test.", StringComparison.Ordinal) ? HighlightClass.Test
            : token.Text.StartsWith("unit.", StringComparison.Ordinal) || IsComponentOrHybrid(token.Text) ? HighlightClass.Unit
            : token.Text.StartsWith("const.", StringComparison.Ordinal) ? HighlightClass.Const
            : HighlightClass.Input,
        TokenKind.Word when FormulaFunctions.IsKnown(token.Text) => HighlightClass.Function,
        TokenKind.Word when SymbolWords.Contains(token.Text) || Greek.Any(g => g.Name == token.Text) => HighlightClass.Symbol,
        TokenKind.Number => HighlightClass.Number,
        TokenKind.String => HighlightClass.String,
        _ => HighlightClass.Plain,
    };

    // The lexer drops comments, so they are found in the gaps between tokens: from "//" to the end of the line.
    // Where the lexer gave up (an unclosed "{" or quote) nothing after that point is read.
    private static List<(int Start, int Length)> CommentSpans(string s, LexResult lexed)
    {
        var limit = s.Length;
        foreach (var error in lexed.Errors)
        {
            if (error.Code == "F102" || error.Message.Contains("no closing quote", StringComparison.Ordinal))
                limit = Math.Min(limit, error.Start);
        }

        var spans = new List<(int, int)>();
        var pos = 0;
        foreach (var token in lexed.Tokens)
        {
            var gapEnd = token.Kind == TokenKind.End ? limit : Math.Min(token.Start, limit);
            FindComments(s, pos, gapEnd, spans);
            pos = Math.Max(pos, token.Start + token.Length);
        }
        return spans;
    }

    private static void FindComments(string s, int from, int to, List<(int, int)> spans)
    {
        var i = from;
        while (i < to)
        {
            var at = s.IndexOf("//", i, to - i, StringComparison.Ordinal);
            if (at < 0) return;
            var end = at;
            while (end < s.Length && s[end] is not ('\n' or '\r')) end++;
            spans.Add((at, end - at));
            i = end;
        }
    }

    /// <summary>
    /// Completions at <paramref name="caret"/>: after <c>{</c> the suite's inputs (and <c>result</c> in a
    /// limit), then <c>test.</c>, <c>unit.</c>, <c>const.</c>; after <c>{test.</c> the other numeric tests
    /// (inserting <c>id.result}</c>); after <c>{unit.</c> / <c>{const.</c> their names; after <c>{id.</c>
    /// the input properties; after a bare word prefix the functions (inserting <c>name(</c>), the big
    /// operators and <c>cases</c>, then the Greek symbols; with no prefix outside a variable, every function
    /// (Ctrl+Space). Entries are filtered by the typed prefix (case ignored); none inside a string or comment.
    /// </summary>
    public static IReadOnlyList<Completion> Completions(string source, int caret, ValidationContext? context)
    {
        var s = source ?? string.Empty;
        if (caret < 0 || caret > s.Length) return Array.Empty<Completion>();
        if (InsideStringOrComment(s, caret)) return Array.Empty<Completion>();

        var start = PrefixStart(s, caret);
        var prefix = s.Substring(start, caret - start);
        var before = start > 0 ? s[start - 1] : '\0';
        var list = new List<Completion>();
        var conditionOnly = context?.Part == FormulaPart.When;
        var pageFormula = context?.Part is FormulaPart.PageColumn or FormulaPart.PageCell;
        var applies = context?.Part == FormulaPart.Applies;

        if (before == '{')
        {
            if (context is not null && !conditionOnly)
            {
                if (context.Part == FormulaPart.PageColumn && context.Table is { } ownTable)
                    foreach (var column in ownTable.Columns.Values.Where(c => c.Kind != PageColumn.Text && !c.IsYesNo && !c.IsText)) list.Add(new Completion(column.Id,column.Id+"}",column.Label));
                foreach (var id in pageFormula || applies ? Array.Empty<string>() : context.InputIds)
                    list.Add(new Completion(id, id + "}", ReadingsDetail(context.ReadingsRule(id))));
                if (context.IsLimit) list.Add(new Completion("result", "result}", "the test's result"));
            }
            if (!conditionOnly && context?.Pages.Count > 0) list.Add(new Completion("data.","data.","input page"));
            if (context?.Part == FormulaPart.PageColumn) list.Add(new Completion("row.","row.","row statistic"));
            foreach (var ns in Namespaces)
            {
                if ((conditionOnly || pageFormula || applies) && ns == "test.") continue;
                list.Add(new Completion(ns, ns, NamespaceDetail(ns)));
            }
            // For-each tests read their component; suites with a hybrid link read {hybrid.…} (D119).
            if (context?.ForEach is { } kind && !conditionOnly && !pageFormula && !applies && ForEachKinds.IsKnown(kind))
                list.Add(new Completion(ForEachKinds.VariablePrefix(kind) + ".", ForEachKinds.VariablePrefix(kind) + ".", "component under test"));
            if (context?.HybridAttributes is not null && !pageFormula && !applies)
                list.Add(new Completion(ForEachKinds.HybridPrefix + ".", ForEachKinds.HybridPrefix + ".", "hybrid CT / MR model"));
        }
        else if (before == '.')
        {
            var path = ReferencePathBefore(s, start - 1);
            if (path is null) return Array.Empty<Completion>();
            if (!conditionOnly && context is not null && (path == "data" || path.StartsWith("data.",StringComparison.Ordinal) || path == "row" && context.Part == FormulaPart.PageColumn))
            {
                var stats = new[] { "mean","average","sd","cov","min","max","count","sum","median","range" };
                var parts = path.Split('.');
                if (path == "row") foreach (var stat in stats.Append("n")) list.Add(new Completion(stat,stat+"}","row statistic"));
                else if (parts.Length == 1) foreach (var page in context.Pages.Values) list.Add(new Completion(page.Id,page.Id+".","input page"));
                else if (context.Pages.TryGetValue(parts[1],out var page))
                {
                    if (parts.Length == 2)
                    {
                        foreach (var table in page.Tables.Values) list.Add(new Completion(table.Id,table.Id+".",table.Label));
                        foreach (var cell in page.Cells.Values.Where(c => !c.IsYesNo && !c.IsText && !applies)) list.Add(new Completion(cell.Id,cell.Id+"}",cell.Label));
                    }
                    else if (page.Tables.TryGetValue(parts[2],out var table))
                    {
                        if (parts.Length == 3)
                        {
                            foreach (var column in table.Columns.Values.Where(c => c.Kind != PageColumn.Text && !c.IsYesNo && !c.IsText && (!applies || c.Kind == PageColumn.Choice))) list.Add(new Completion(column.Id,column.Id+(column.Kind == PageColumn.Choice ? "." : "}"),column.Label));
                            if (!applies) { list.Add(new Completion("rows","rows}","highest used row")); list.Add(new Completion("r1","r1}","row list")); }
                        }
                        else if (parts.Length == 4 && System.Text.RegularExpressions.Regex.IsMatch(parts[3],"^r[0-9]+$")) foreach (var stat in stats) list.Add(new Completion(stat,stat+"}","row statistic"));
                    }
                }
                return prefix.Length == 0 ? list : list.Where(c => c.Label.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)).ToList();
            }
            switch (path)
            {
                case "test":
                    if (context is not null && !conditionOnly)
                    {
                        foreach (var (id, checklist) in context.Tests)
                        {
                            if (checklist || string.Equals(id, context.TestId, StringComparison.Ordinal)) continue;
                            list.Add(new Completion(id, id + ".result}", "another test"));
                        }
                    }
                    break;
                case "unit":
                    if (context is not null)
                    {
                        foreach (var (key, info) in context.UnitAttributes)
                            list.Add(new Completion(key, key + "}", info.Label));
                    }
                    break;
                case "probe" or "detector" or "collimator":
                    if (context is not null && context.ForEach == ForEachKinds.KindOfPrefix(path))
                        foreach (var (key, info) in context.ComponentAttributes)
                            list.Add(new Completion(key, key + "}", info.Label));
                    break;
                case "hybrid":
                    if (context?.HybridAttributes is { } hybrid)
                        foreach (var (key, info) in hybrid)
                            list.Add(new Completion(key, key + "}", info.Label));
                    break;
                case "const":
                    var constants = (context?.ConstantIds ?? Array.Empty<string>()).Concat(BuiltInConstants)
                        .Distinct(StringComparer.Ordinal);
                    foreach (var name in constants) list.Add(new Completion(name, name + "}", "constant"));
                    break;
                default:
                    if (path.StartsWith("test.", StringComparison.Ordinal))
                    {
                        list.Add(new Completion("result", "result}", "the test's result"));
                    }
                    else if (path.Contains('.'))
                    {
                        return Array.Empty<Completion>();
                    }
                    else if (context is not null && !conditionOnly && context.InputIds.Contains(path, StringComparer.Ordinal))
                    {
                        foreach (var property in InputProperties)
                            list.Add(new Completion(property, property + "}", null));
                    }
                    break;
            }
        }
        else
        {
            if (prefix.Length > 0 && !char.IsLetter(prefix[0])) return Array.Empty<Completion>();
            foreach (var name in FormulaFunctions.Names) list.Add(new Completion(name, name + "(", "function"));
            foreach (var keyword in Keywords)
                list.Add(new Completion(keyword, keyword, keyword == "cases" ? "cases" : "big operator"));
            if (prefix.Length > 0)
            {
                foreach (var (name, letter) in Greek) list.Add(new Completion(name, name, letter));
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

    // The path between the "{" and the "." at dotIndex, or null when the dot is not inside a variable.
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
        var lexed = FormulaLexer.Tokenize(s);
        foreach (var token in lexed.Tokens)
        {
            if (token.Start >= caret) break;
            if (token.Kind == TokenKind.String && caret < token.Start + token.Length) return true;
        }
        // A string with no closing quote: the lexer reports it and stops there.
        foreach (var error in lexed.Errors)
        {
            if (error.Message.Contains("no closing quote", StringComparison.Ordinal)
                && error.Start < caret && caret <= error.Start + error.Length) return true;
        }
        foreach (var (start, length) in CommentSpans(s, lexed))
        {
            if (start < caret && caret <= start + length) return true;
        }
        return false;
    }

    private static string ReadingsDetail(string rule) => rule switch
    {
        "1" => "input",
        "n" => "input, readings",
        _ => $"input, {rule} readings",
    };

    private static bool IsComponentOrHybrid(string text)
    {
        var dot = text.IndexOf('.');
        if (dot <= 0) return false;
        var prefix = text[..dot];
        return prefix == ForEachKinds.HybridPrefix || ForEachKinds.KindOfPrefix(prefix) is not null;
    }

    private static string NamespaceDetail(string ns) => ns switch
    {
        "test." => "result of another test",
        "unit." => "unit attribute",
        _ => "constant",
    };

    /// <summary>
    /// The bracket pair next to <paramref name="caret"/> — <c>()</c>, <c>[]</c> or a variable's
    /// <c>{}</c> — as the opening bracket's position and the length up to and including the closing
    /// one; the bracket just before the caret is tried first, then the one after it. Brackets inside
    /// strings and comments are ignored. Null when there is no matched bracket at the caret.
    /// </summary>
    public static (int Start, int Length)? MatchingBracket(string source, int caret)
    {
        var s = source ?? string.Empty;
        if (caret < 0 || caret > s.Length || s.Length == 0) return null;
        var tokens = FormulaLexer.Tokenize(s).Tokens;

        var pairs = new List<(int Open, int Close)>();
        var stack = new Stack<(int Index, TokenKind Kind)>();
        foreach (var token in tokens)
        {
            switch (token.Kind)
            {
                case TokenKind.Variable:
                    pairs.Add((token.Start, token.Start + token.Length - 1));
                    break;
                case TokenKind.LParen:
                case TokenKind.LBracket:
                    stack.Push((token.Start, token.Kind));
                    break;
                case TokenKind.RParen:
                case TokenKind.RBracket:
                    var open = token.Kind == TokenKind.RParen ? TokenKind.LParen : TokenKind.LBracket;
                    if (stack.Count > 0 && stack.Peek().Kind == open) pairs.Add((stack.Pop().Index, token.Start));
                    else stack.Clear(); // a mismatch: brackets before it cannot be paired reliably
                    break;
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
    /// The text that would replace <paramref name="error"/>'s span in <paramref name="source"/> to fix it
    /// (unknown input, constant, test, unit attribute or property with a "did you mean" suggestion), or null
    /// when the error offers no fix or its span lies outside the source.
    /// </summary>
    public static string? FixFor(string source, FormulaError error)
    {
        if (error?.Suggestion is not { Length: > 0 } hint) return null;
        var s = source ?? string.Empty;
        if (error.Start < 0 || error.Length <= 0 || error.Start + error.Length > s.Length) return null;
        var span = s.Substring(error.Start, error.Length);
        switch (error.Code)
        {
            case "F201":
                if (span.StartsWith("{const.", StringComparison.Ordinal)) return "{const." + hint + "}";
                // Keep the property after the id: {kvp8.target} fixes to {kvp80.target}.
                var body = span.EndsWith("}", StringComparison.Ordinal) ? span.Substring(1, span.Length - 2) : span.Substring(1);
                var firstDot = body.IndexOf('.');
                return "{" + hint + (firstDot < 0 ? string.Empty : body.Substring(firstDot)) + "}";
            case "F103":
                return hint.StartsWith("{const.", StringComparison.Ordinal) ? hint : null;
            case "F206":
                return "{test." + hint + ".result}";
            case "F215":
                return "{unit." + hint + "}";
            case "F202":
                var dot = span.LastIndexOf('.');
                return dot < 0 ? null : span.Substring(0, dot + 1) + hint + "}";
            default:
                return null;
        }
    }

    /// <summary>
    /// <paramref name="source"/> with <paramref name="error"/>'s span replaced by its fix
    /// (<see cref="FixFor"/>), or null when the error has no fix or its span lies outside the source.
    /// </summary>
    public static string? ApplyFix(string source, FormulaError error)
    {
        var fix = FixFor(source, error);
        if (fix is null) return null;
        var s = source ?? string.Empty;
        return s.Substring(0, error.Start) + fix + s.Substring(error.Start + error.Length);
    }
}
