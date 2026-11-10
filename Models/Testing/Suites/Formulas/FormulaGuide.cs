using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Olympus_2.Models.Testing.Suites.Formulas;

/// <summary>
/// The formula-language guide (docs/formula-language.md) embedded in the assembly: its text for the reference
/// panel, its code-block examples, and the descriptions of its function tables (§3 and §3.1).
/// </summary>
public static class FormulaGuide
{
    private const string ResourceName = "Docs.formula-language.md";

    // Labels at the start of a line or after whitespace; "min: … max: …" can share one line.
    private static readonly Regex LabelSplit =
        new(@"(?:^|\s+)(?:formula|min|max):\s*", RegexOptions.CultureInvariant);

    private static readonly Regex CodeSpan = new("`([^`]+)`", RegexOptions.CultureInvariant);
    private static readonly Regex CallStart = new(@"^([a-z]+)\(", RegexOptions.CultureInvariant);
    private static readonly Regex CellSplit = new(@"(?<!\\)\|", RegexOptions.CultureInvariant);
    private static readonly Regex FunctionCall = new(@"\b[a-z]+\(", RegexOptions.CultureInvariant);

    // Syntax that looks like a call in the §3 table but is not a function.
    private static readonly HashSet<string> SyntaxWords = new(StringComparer.Ordinal) { "sum", "product", "cases" };

    private static readonly Lazy<string> MarkdownText = new(LoadMarkdown);
    private static readonly Lazy<IReadOnlyList<string>> ExampleList = new(() => FindExamples(MarkdownText.Value));
    private static readonly Lazy<IReadOnlyDictionary<string, string>> FunctionRows =
        new(() => FindFunctionRows(MarkdownText.Value));

    /// <summary>The embedded guide.</summary>
    public static string Markdown => MarkdownText.Value;

    /// <summary>Every fenced code block line that contains "{" or a function call, split at the labels formula:, min: and max:.</summary>
    public static IReadOnlyList<string> Examples => ExampleList.Value;

    /// <summary>The description of a function from the guide's §3 / §3.1 tables (second column), or null.</summary>
    public static string? DescriptionFor(string functionName) =>
        functionName is not null && FunctionRows.Value.TryGetValue(functionName, out var text) ? text : null;

    /// <summary>The names of the functions the guide's §3 / §3.1 tables describe (syntax such as sum and cases excluded).</summary>
    internal static IReadOnlyList<string> FunctionNames => FunctionRows.Value.Keys.ToList();

    private static string LoadMarkdown()
    {
        using var stream = typeof(FormulaGuide).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null) return string.Empty;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static IEnumerable<string> Lines(string markdown) =>
        markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

    private static IReadOnlyList<string> FindExamples(string markdown)
    {
        var examples = new List<string>();
        var inFence = false;
        foreach (var line in Lines(markdown))
        {
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                inFence = !inFence;
                continue;
            }
            if (!inFence || !(line.Contains('{') || FunctionCall.IsMatch(line))) continue;
            foreach (var part in LabelSplit.Split(line))
            {
                var example = part.Trim();
                if (example.Length > 0) examples.Add(example);
            }
        }
        return examples;
    }

    private static IReadOnlyDictionary<string, string> FindFunctionRows(string markdown)
    {
        var rows = new Dictionary<string, string>(StringComparer.Ordinal);
        var inTables = false;
        foreach (var line in Lines(markdown))
        {
            if (line.StartsWith('#'))
            {
                var heading = line.TrimStart('#').Trim();
                inTables = heading.StartsWith("3. ", StringComparison.Ordinal) ||
                           heading.StartsWith("3.1 ", StringComparison.Ordinal);
                continue;
            }
            if (!inTables || !line.TrimStart().StartsWith('|')) continue;

            var cells = CellSplit.Split(line.Trim()).Select(c => c.Trim()).ToList();
            // "| a | b |" splits into an empty first and last element.
            if (cells.Count > 0 && cells[0].Length == 0) cells.RemoveAt(0);
            if (cells.Count > 0 && cells[^1].Length == 0) cells.RemoveAt(cells.Count - 1);
            if (cells.Count < 2 || cells[0].StartsWith("---", StringComparison.Ordinal)) continue;

            var description = cells[1].Replace("`", string.Empty);
            foreach (Match span in CodeSpan.Matches(cells[0]))
            {
                var call = CallStart.Match(span.Groups[1].Value);
                if (!call.Success) continue;
                var name = call.Groups[1].Value;
                if (SyntaxWords.Contains(name)) continue;
                rows.TryAdd(name, description);
            }
        }
        return rows;
    }
}
