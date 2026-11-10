using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Models.Reporting;

/// <summary>One finding about a test report template (R601 to R607, W651).</summary>
/// <param name="Code">The problem code, such as R602.</param>
/// <param name="Severity">One of <see cref="ProblemSeverity"/>.</param>
/// <param name="BlockId">The block it concerns, or null.</param>
/// <param name="Message">Plain-English text for the administrator.</param>
public sealed record TemplateProblem(string Code, string Severity, string? BlockId, string Message);

/// <summary>Checks the validator cannot make itself: whether a template image exists, whether a font is installed, and how a block naming a test the suite lacks is judged.</summary>
/// <param name="ImageExists">Whether a template image path names a stored picture; null skips the check (R606).</param>
/// <param name="FontInstalled">Whether a font family is installed here; null skips the check (W651).</param>
/// <param name="SuiteReferencesAreErrors">True to make R603 for a test or section the suite lacks an error (a release publish) instead of a warning.</param>
/// <param name="SuiteName">The name of the suite (with its version) for the R603 message; null names the suite's scope.</param>
public sealed record TemplateChecks(Func<string, bool>? ImageExists = null, Func<string, bool>? FontInstalled = null, bool SuiteReferencesAreErrors = false, string? SuiteName = null);

/// <summary>Validates a test report template before it is published (spec section 6).</summary>
public static class TemplateValidator
{
    private static readonly Regex IdPattern = new("^b[0-9]+$", RegexOptions.Compiled);

    private static readonly Regex AccentPattern = new("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);

    private static readonly string[] KnownTags = { "internal" };

    /// <summary>The problems in a layout, for a template of the given scope and, when known, the resolved suite it will be used with.</summary>
    public static IReadOnlyList<TemplateProblem> Validate(ReportLayout layout, string scope, ResolvedSuite? suite, TemplateChecks? checks = null)
    {
        var run = new Run(scope, suite, checks);
        run.CheckPage(layout.Page);
        run.CheckStyles(layout.Styles);
        run.Walk(layout.Header, Region.Header, 0);
        run.Walk(layout.Body, Region.Body, 0);
        run.Walk(layout.Footer, Region.Footer, 0);
        return run.Problems;
    }

    private enum Region { Header, Body, Footer }

    private sealed class Run
    {
        private readonly string _scope;
        private readonly ResolvedSuite? _suite;
        private readonly TemplateChecks? _checks;
        private readonly HashSet<string> _ids = new(StringComparer.Ordinal);

        public Run(string scope, ResolvedSuite? suite, TemplateChecks? checks)
        {
            _scope = scope ?? string.Empty;
            _suite = suite;
            _checks = checks;
        }

        public List<TemplateProblem> Problems { get; } = new();

        private void Error(string code, string? blockId, string message) =>
            Problems.Add(new TemplateProblem(code, ProblemSeverity.Error, blockId, message));

        public void CheckStyles(StyleSettings styles)
        {
            if (!AccentPattern.IsMatch(styles.Accent ?? string.Empty))
                Error("R607", null, $"styles.accent: '{styles.Accent}' is not a colour");
        }

        public void CheckPage(PageSettings page)
        {
            if (page.Size is not ("Letter" or "A4"))
                Error("R607", null, $"page.size: '{page.Size}' is not a choice");
            if (page.Orientation is not ("portrait" or "landscape"))
                Error("R607", null, $"page.orientation: '{page.Orientation}' is not a choice");
            if (page.Margins is < 18 or > 72 || double.IsNaN(page.Margins))
                Error("R607", null, $"page.margins: {Fmt(page.Margins)} is outside 18 to 72");
            if (page.BaseSize is < 8 or > 12 || double.IsNaN(page.BaseSize))
                Error("R607", null, $"page.baseSize: {Fmt(page.BaseSize)} is outside 8 to 12");
            if (_checks?.FontInstalled is { } installed && !installed(page.Font))
                Problems.Add(new TemplateProblem("W651", ProblemSeverity.Warning, null,
                    $"Font '{page.Font}' is not installed here; Lato will be used"));
        }

        public void Walk(IEnumerable<ReportBlock> blocks, Region region, int columnDepth)
        {
            foreach (var block in blocks) CheckBlock(block, region, columnDepth);
        }

        private void CheckBlock(ReportBlock block, Region region, int columnDepth)
        {
            var id = block.Id;
            if (!IdPattern.IsMatch(id ?? string.Empty))
                Error("R607", id, $"Block id '{id}' is not valid; an id is b followed by a number");
            else if (!_ids.Add(id!))
                Error("R607", id, $"Block id {id} is used more than once");

            foreach (var tag in block.Tags)
                if (!KnownTags.Contains(tag, StringComparer.OrdinalIgnoreCase))
                    Error("R607", id, $"Block {id}: '{tag}' is not a tag");

            var description = BlockCatalogue.Find(block.Type);
            if (description is null)
            {
                Error("R601", id, $"Unknown block type '{block.Type}'");
                if (block.Children is not null)
                    foreach (var column in block.Children) Walk(column, region, columnDepth + 1);
                return;
            }

            CheckPlacement(block, description, region, columnDepth);
            CheckChildren(block, columnDepth);

            if (!string.IsNullOrWhiteSpace(block.When))
            {
                var check = FormulaValidator.ValidateBlockWhen(block.When);
                if (check.Errors.Count > 0)
                    Error("R605", id, $"Condition of block {id}: {check.Errors[0].Message}");
            }

            CheckProps(block, description);

            if (block.Children is not null && description.Type == "columns")
                foreach (var column in block.Children) Walk(column, region, columnDepth + 1);
        }

        private void CheckPlacement(ReportBlock block, BlockDescription d, Region region, int columnDepth)
        {
            var needed = region switch
            {
                Region.Header => BlockPlacement.Header,
                Region.Footer => BlockPlacement.Footer,
                _ => BlockPlacement.Body
            };
            var name = d.Label.ToLowerInvariant();
            if (!d.Placement.HasFlag(needed))
            {
                var where = region == Region.Header ? "the header" : region == Region.Footer ? "the footer" : "the body";
                Error("R604", block.Id, $"{Article(name)} can't be placed in {where}");
            }
            else if (columnDepth > 0 && !d.Placement.HasFlag(BlockPlacement.Column))
                Error("R604", block.Id, $"{Article(name)} can't be placed in a column");

            if (d.Type == "columns" && columnDepth >= 2)
                Error("R604", block.Id, "Columns can't be nested more than two levels deep");
        }

        private void CheckChildren(ReportBlock block, int columnDepth)
        {
            if (block.Type != "columns")
            {
                if (block.Children is not null)
                    Error("R604", block.Id, $"Block {block.Id}: only a columns block can have children");
                return;
            }

            var count = block.Children?.Count ?? 0;
            if (count is not (2 or 3))
                Error("R604", block.Id, $"Block {block.Id}: a columns block needs 2 or 3 columns, not {count}");
            else if (block.Numbers("widths").Count != count)
                Error("R604", block.Id, $"Block {block.Id}: the number of widths must equal the number of columns ({count})");
        }

        private void CheckProps(ReportBlock block, BlockDescription d)
        {
            var id = block.Id;
            foreach (var (key, value) in block.Props)
            {
                var p = d.Properties.FirstOrDefault(x => x.Name == key);
                if (p is null)
                {
                    Error("R607", id, $"{d.Type}.{key}: '{key}' is not a property of {d.Type}");
                    continue;
                }

                if (value is null) continue;
                CheckProp(block, d, p, value);
            }
        }

        private void CheckProp(ReportBlock block, BlockDescription d, PropertyDescription p, JsonNode value)
        {
            var id = block.Id;
            var label = $"{d.Type}.{p.Name}";
            switch (p.Kind)
            {
                case PropertyKind.TokenText:
                    if (Text(value) is { } tt) Tokens(id, tt, d.Type is "text" or "heading" && p.Name == "text");
                    break;
                case PropertyKind.TokenTextList:
                    foreach (var line in Texts(value)) Tokens(id, line);
                    break;
                case PropertyKind.InfoRows:
                    if (value is JsonArray rows)
                        foreach (var row in rows.OfType<JsonObject>())
                            if (row.TryGetPropertyValue("value", out var cell) && Text(cell) is { } rv) Tokens(id, rv);
                    break;
                case PropertyKind.Choice:
                    if (Text(value) is { } choice && p.Choices is not null && !p.Choices.Contains(choice, StringComparer.Ordinal))
                        Error("R607", id, $"{label}: '{choice}' is not a choice");
                    break;
                case PropertyKind.OrderedChoices:
                    if (p.Choices is not null)
                    {
                        var noun = p.Name == "columns" ? "column" : "choice";
                        foreach (var item in Texts(value))
                            if (!p.Choices.Contains(item, StringComparer.Ordinal))
                                Error("R607", id, $"{label}: '{item}' is not a {noun}");
                    }

                    break;
                case PropertyKind.Integer:
                case PropertyKind.Number:
                    if (Number(value) is { } n)
                    {
                        if (p.Kind == PropertyKind.Integer && n != Math.Floor(n))
                            Error("R607", id, $"{label}: {Fmt(n)} is not a whole number");
                        else if ((p.Min is { } min && n < min) || (p.Max is { } max && n > max))
                            Error("R607", id, $"{label}: {Fmt(n)} is outside {Range(p)}");
                    }

                    break;
                case PropertyKind.ImagePath:
                    if (Text(value) is { Length: > 0 } path && _checks?.ImageExists is { } exists && !exists(path))
                        Error("R606", id, $"Block {id} names a picture that is missing");
                    break;
                case PropertyKind.Widths:
                    var widths = value is JsonArray w ? w.Select(Number).ToList() : new List<double?>();
                    if (widths.Count is not (2 or 3) || widths.Any(x => x is not > 0))
                        Error("R607", id, $"{label}: needs 2 or 3 positive numbers");
                    break;
                case PropertyKind.TestId:
                    foreach (var name in Texts(value)) NamedTest(id, name);
                    break;
                case PropertyKind.Section:
                    foreach (var name in Texts(value)) NamedSection(id, name);
                    break;
            }
        }

        private void Tokens(string id, string text, bool allowPage = false)
        {
            if (!allowPage && (text.Contains("{page.number}", StringComparison.Ordinal) || text.Contains("{page.count}", StringComparison.Ordinal)))
                Error("R602", id, "Page tokens are only allowed in text and heading blocks");

            foreach (var unknown in ReportTokenNames.UnknownTokens(text))
            {
                var tail = unknown.Suggestion is null ? string.Empty : $" — did you mean {{{unknown.Suggestion}}}?";
                Error("R602", id, $"Unknown token {{{unknown.Token}}}{tail}");
            }
        }

        private bool ScopeIsAny => string.Equals(_scope, "Any", StringComparison.OrdinalIgnoreCase);

        private void NamedTest(string id, string testId)
        {
            if (string.IsNullOrWhiteSpace(testId)) return;
            if (ScopeIsAny)
                Error("R603", id, $"A template whose scope is Any can't name test '{testId}'");
            else if (_suite is not null && _suite.Find(testId) is null)
                SuiteReference(id, $"test '{testId}'");
        }

        private void NamedSection(string id, string section)
        {
            if (string.IsNullOrWhiteSpace(section)) return;
            if (ScopeIsAny)
                Error("R603", id, $"A template whose scope is Any can't name section '{section}'");
            else if (_suite is not null &&
                     !_suite.Tests.Any(t => string.Equals(t.Test.Section, section, StringComparison.OrdinalIgnoreCase)))
                SuiteReference(id, $"section '{section}'");
        }

        private void SuiteReference(string id, string what)
        {
            var severity = _checks?.SuiteReferencesAreErrors == true ? ProblemSeverity.Error : ProblemSeverity.Warning;
            Problems.Add(new TemplateProblem("R603", severity, id, $"Block {id} names {what}, which {_checks?.SuiteName ?? _suite!.Scope} doesn't have"));
        }

        private static string? Text(JsonNode? n) =>
            n is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : null;

        private static IEnumerable<string> Texts(JsonNode? n)
        {
            if (Text(n) is { } single) return new[] { single };
            if (n is JsonArray a) return a.Select(Text).Where(s => s is not null).Select(s => s!).ToList();
            return Array.Empty<string>();
        }

        // An in-memory number (the designer sets one as an int) can't be read as a double with GetValue, so try the number types in turn.
        private static double? Number(JsonNode? n)
        {
            if (n is not JsonValue v || v.GetValueKind() != JsonValueKind.Number) return null;
            if (v.TryGetValue<double>(out var d)) return d;
            if (v.TryGetValue<int>(out var i)) return i;
            if (v.TryGetValue<long>(out var l)) return l;
            if (v.TryGetValue<decimal>(out var m)) return (double)m;
            return null;
        }

        private static string Range(PropertyDescription p) =>
            p.Min is { } min && p.Max is { } max ? $"{Fmt(min)} to {Fmt(max)}"
            : p.Min is { } only ? $"{Fmt(only)} or more"
            : $"{Fmt(p.Max ?? 0)} or less";

        private static string Fmt(double d) => d.ToString("0.##", CultureInfo.InvariantCulture);

        private static string Article(string s) => ("aeiou".Contains(s.FirstOrDefault()) ? "An " : "A ") + s;
    }
}
