using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services.Assistant;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>One test proposed from a standards PDF (B4.15): what it is, where it was read and who read it.</summary>
public sealed class StandardDraftTest
{
    public const string RulesReader = "Rules";
    public const string ClaudeReader = "Claude";

    public string Name { get; init; } = string.Empty;
    public string Section { get; init; } = string.Empty;

    /// <summary>The suite test kind: <see cref="SuiteTest.Numeric"/>, <see cref="SuiteTest.Checklist"/> or <see cref="SuiteTest.Informational"/>.</summary>
    public string Kind { get; init; } = SuiteTest.Informational;

    /// <summary>The requirement in the app's own words (a paraphrase, never the standard's sentence).</summary>
    public string Requirement { get; init; } = string.Empty;
    public List<SuiteInput> Inputs { get; init; } = new();
    public string? Formula { get; init; }
    public string? Unit { get; init; }
    public string? Min { get; init; }
    public string? Max { get; init; }

    /// <summary>The page of the PDF it was read from (1-based). A limit is only kept with a page.</summary>
    public int? Page { get; init; }

    /// <summary>The words read it from, shown to the user for checking; never saved in the suite.</summary>
    public string? Evidence { get; init; }
    public string Reader { get; init; } = RulesReader;

    /// <summary>Why a limit was dropped or something needs a look; null when nothing.</summary>
    public string? Note { get; init; }

    public bool IsAiMade => Reader == ClaudeReader;
    public bool HasLimit => Min is not null || Max is not null;

    /// <summary>"max 2 mGy", "−5 to 5 %", "no limit read".</summary>
    public string LimitText
    {
        get
        {
            var unit = string.IsNullOrWhiteSpace(Unit) ? "" : " " + Unit;
            return (Min, Max) switch
            {
                (null, null) => "no limit read",
                (not null, null) => $"min {Min}{unit}",
                (null, not null) => $"max {Max}{unit}",
                _ => $"{Min} to {Max}{unit}"
            };
        }
    }
}

/// <summary>
/// Draft a suite from a standards PDF (B4.15). Reads the PDF's page texts into proposed tests with a page and the words they came from. The rules
/// pass reads headings as sections and lines with a tolerance (±x, at most x, at least x, between x and y); the Claude pass (when a key is set)
/// reads further and paraphrases. Whatever reads, <see cref="Verify"/> keeps a limit only when the words it came from are on the cited page and
/// hold its numbers, and never saves a limit without a page. Proposals go to Accept or Skip; an accepted one is added to the modality suite's draft, never published.
/// </summary>
public static partial class StandardDraft
{
    // "1,000" (a comma and exactly three digits) is a thousands separator; "1,5" is a decimal comma.
    private const string NumberBody = @"\d{1,3}(?:,\d{3})+(?!\d)(?:\.\d+)?|\d+(?:[.,]\d+)?";
    private const string Number = "(" + NumberBody + ")";

    // Longer units first, and none followed by a letter (so "s" is not read from "seconds" nor "mm" from "mmHg").
    private const string UnitPattern =
        @"\s*((?:mGy·cm|mGy\.cm|mGy/min|mGy/mAs|mGy|µGy|uGy|mSv|kVp|kV|lp/mm|lp/cm|cd/m²|cd/m2|mAs|mA|mm|cm|ms|HU|degrees|degree|%|°|s)(?!\p{L}))?";

    [GeneratedRegex(@"[±]\s*" + Number + UnitPattern)]
    private static partial Regex PlusMinusRx();

    [GeneratedRegex(@"(?:≤|<=|not (?:to )?exceed|no more than|at most|less than|below)\s*" + Number + UnitPattern, RegexOptions.IgnoreCase)]
    private static partial Regex MaxRx();

    [GeneratedRegex(@"(?:≥|>=|at least|no less than|not less than|greater than|above)\s*" + Number + UnitPattern, RegexOptions.IgnoreCase)]
    private static partial Regex MinRx();

    [GeneratedRegex(@"between\s*" + Number + @"\s*and\s*" + Number + UnitPattern, RegexOptions.IgnoreCase)]
    private static partial Regex BetweenRx();

    [GeneratedRegex(@"^\s*(?:\d+(?:\.\d+){0,3}|[A-Z]\.|Appendix\s+[A-Z])\s+([A-Z][^.!?]{3,80})$")]
    private static partial Regex HeadingRx();

    [GeneratedRegex(NumberBody)]
    private static partial Regex NumberRx();

    [GeneratedRegex(@"^\d{1,3}(?:,\d{3})+(?:\.\d+)?$")]
    private static partial Regex ThousandsRx();

    [GeneratedRegex(@"\{([A-Za-z][A-Za-z0-9]*)")]
    private static partial Regex FormulaInputRx();

    [GeneratedRegex(@"^[a-z][A-Za-z0-9]*$")]
    private static partial Regex InputIdRx();

    /// <summary>The proposals the rules read from the page texts (page 1 is the first entry).</summary>
    public static List<StandardDraftTest> RulesPass(IReadOnlyList<string> pages)
    {
        var found = new List<StandardDraftTest>();
        var section = "From the standard";
        for (var p = 0; p < pages.Count; p++)
        {
            foreach (var raw in pages[p].Split('\n'))
            {
                var line = Regex.Replace(raw, @"\s+", " ").Trim();
                if (line.Length < 8 || line.Length > 400) continue;
                if (HeadingRx().Match(line) is { Success: true } heading && !ContainsLimit(line))
                {
                    section = heading.Groups[1].Value.Trim();
                    continue;
                }
                if (ReadLine(line, section, p + 1) is { } test) found.Add(test);
            }
        }
        return found;
    }

    private static bool ContainsLimit(string line) => PlusMinusRx().IsMatch(line) || MaxRx().IsMatch(line) || MinRx().IsMatch(line) || BetweenRx().IsMatch(line);

    private static StandardDraftTest? ReadLine(string line, string section, int page)
    {
        string kind = "max", unit = "", a = "", b = "";
        Match m;
        if ((m = PlusMinusRx().Match(line)).Success) { kind = "pm"; a = m.Groups[1].Value; unit = m.Groups[2].Value; }
        else if ((m = BetweenRx().Match(line)).Success) { kind = "range"; a = m.Groups[1].Value; b = m.Groups[2].Value; unit = m.Groups[3].Value; }
        else if ((m = MaxRx().Match(line)).Success) { kind = "max"; a = m.Groups[1].Value; unit = m.Groups[2].Value; }
        else if ((m = MinRx().Match(line)).Success) { kind = "min"; a = m.Groups[1].Value; unit = m.Groups[2].Value; }
        else return null;

        var label = line[..m.Index].Trim(' ', '.', ':', '-', '–', ',', '|', '\t');
        label = Regex.Replace(label, @"(\s+\b(?:shall|must|should|be|is|are|within|to|not|exceed|a|an|the)\b)+\s*$", "", RegexOptions.IgnoreCase).Trim(' ', ',', ':', '-', '–');
        if (label.Count(char.IsLetter) < 4)
        {
            var tail = Regex.Replace(line[(m.Index + m.Length)..], @"^\s*(?:for|of|in|on)\s+(?:the\s+)?", "", RegexOptions.IgnoreCase).Trim(' ', '.', ',', ':');
            label = tail.Count(char.IsLetter) >= 4 ? tail : section;
        }
        if (label.Length > 120) label = label[..120].Trim();
        label = char.ToUpperInvariant(label[0]) + label[1..];

        var n1 = Normalise(a);
        var n2 = b.Length > 0 ? Normalise(b) : null;
        var u = unit.Trim();
        var isPercent = u == "%";
        var inputs = new List<SuiteInput>();
        string formula;
        string? min = null, max = null;
        string resultUnit = u;
        switch (kind)
        {
            case "pm" when isPercent:
                inputs.Add(new SuiteInput { Id = "x", Label = "Measured value" });
                inputs.Add(new SuiteInput { Id = "reference", Label = "Reference or baseline value" });
                formula = "percenterror({x}, {reference})";
                min = "-" + n1; max = n1;
                break;
            case "pm":
                inputs.Add(new SuiteInput { Id = "x", Label = "Deviation from target", Unit = Nul(u) });
                formula = "{x}";
                min = "-" + n1; max = n1;
                break;
            case "range":
                inputs.Add(new SuiteInput { Id = "x", Label = "Measured value", Unit = Nul(u) });
                formula = "{x}";
                (min, max) = double.Parse(n1, CultureInfo.InvariantCulture) <= double.Parse(n2!, CultureInfo.InvariantCulture) ? (n1, n2) : (n2, n1);
                break;
            case "min":
                inputs.Add(new SuiteInput { Id = "x", Label = "Measured value", Unit = Nul(u) });
                formula = "{x}";
                min = n1;
                break;
            default:
                inputs.Add(new SuiteInput { Id = "x", Label = "Measured value", Unit = Nul(u) });
                formula = "{x}";
                max = n1;
                break;
        }
        var draft = new StandardDraftTest
        {
            Name = label,
            Section = section,
            Kind = SuiteTest.Numeric,
            Requirement = Paraphrase(kind, n1, n2, u),
            Inputs = inputs,
            Formula = formula,
            Unit = isPercent && kind == "pm" ? "%" : Nul(resultUnit),
            Min = min,
            Max = max,
            Page = page,
            Evidence = line,
            Reader = StandardDraftTest.RulesReader
        };
        return draft;
    }

    /// <summary>The requirement in the app's own words, built from the numbers read.</summary>
    private static string Paraphrase(string kind, string a, string? b, string unit)
    {
        var u = unit.Length > 0 ? " " + unit : "";
        return kind switch
        {
            "pm" => $"The result is to stay within plus or minus {a}{u}.",
            "range" => $"The result is to lie between {a} and {b}{u}.",
            "min" => $"The result is to be at least {a}{u}.",
            _ => $"The result is to be at most {a}{u}."
        };
    }

    private static string? Nul(string s) => string.IsNullOrWhiteSpace(s) ? null : s;

    private static string Normalise(string number) =>
        double.Parse(Plain(number), CultureInfo.InvariantCulture).ToString("0.########", CultureInfo.InvariantCulture);

    /// <summary>A number as written, in invariant form: "1,000" loses its thousands separator, "1,5" becomes "1.5".</summary>
    private static string Plain(string number)
    {
        var s = number.Trim();
        return ThousandsRx().IsMatch(s) ? s.Replace(",", "", StringComparison.Ordinal) : s.Replace(',', '.');
    }

    /// <summary>The numbers written in <paramref name="text"/>, normalised and without sign ("±4 HU" gives 4).</summary>
    private static HashSet<string> NumbersIn(string text) =>
        NumberRx().Matches(text).Select(m => Normalise(m.Value)).ToHashSet(StringComparer.Ordinal);

    /// <summary>True when the limit's number (without its sign) is written in the evidence.</summary>
    private static bool InEvidence(string? limit, HashSet<string> numbers) =>
        limit is null || (double.TryParse(limit, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) &&
                          numbers.Contains(Math.Abs(v).ToString("0.########", CultureInfo.InvariantCulture)));

    /// <summary>
    /// Checks every proposal against the PDF: a limit stays only with a page that exists, (for a Claude proposal) the evidence words found on
    /// that page, and its min and max numbers (normalised, without sign) written in those words; the formula must parse and read only the proposal's inputs, else the plain value is used. A dropped limit leaves the test
    /// informational, with a note. Tests with no name are removed.
    /// </summary>
    public static List<StandardDraftTest> Verify(IEnumerable<StandardDraftTest> proposals, IReadOnlyList<string> pages)
    {
        var result = new List<StandardDraftTest>();
        foreach (var p in proposals)
        {
            if (string.IsNullOrWhiteSpace(p.Name)) continue;
            var note = p.Note;
            var min = p.Min;
            var max = p.Max;
            var kind = p.Kind;
            var inputs = p.Inputs.Where(i => InputIdRx().IsMatch(i.Id)).ToList();
            var formula = p.Formula;
            var pageOk = p.Page is { } pg && pg >= 1 && pg <= pages.Count;
            if ((min is not null || max is not null) && !pageOk)
            {
                min = max = null;
                note = Join(note, "No page was given, so the limit was left out.");
            }
            else if ((min is not null || max is not null) && !EvidenceOnPage(p, pages))
            {
                min = max = null;
                note = Join(note, "The words it came from are not on that page, so the limit was left out.");
            }
            if (min is not null && !double.TryParse(min, NumberStyles.Float, CultureInfo.InvariantCulture, out _) ||
                max is not null && !double.TryParse(max, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            {
                min = max = null;
                note = Join(note, "A limit was not a number, so it was left out.");
            }
            if ((min is not null || max is not null) && NumbersIn(p.Evidence ?? "") is var written &&
                (!InEvidence(min, written) || !InEvidence(max, written)))
            {
                min = max = null;
                note = Join(note, "Unverified: the limit's numbers are not in the words it came from, so the limit was left out.");
            }
            if (kind == SuiteTest.Numeric)
            {
                if (inputs.Count == 0) inputs.Add(new SuiteInput { Id = "x", Label = "Measured value", Unit = p.Unit });
                if (!FormulaOk(formula, inputs))
                {
                    formula = "{" + inputs[0].Id + "}";
                    if (!string.IsNullOrWhiteSpace(p.Formula)) note = Join(note, "The formula could not be used, so the plain value stands in.");
                }
                if (min is null && max is null) kind = SuiteTest.Informational;
            }
            if (kind == SuiteTest.Informational && inputs.Count > 0 && formula is null) formula = "{" + inputs[0].Id + "}";
            result.Add(new StandardDraftTest
            {
                Name = p.Name.Trim(), Section = string.IsNullOrWhiteSpace(p.Section) ? "From the standard" : p.Section.Trim(), Kind = kind,
                Requirement = p.Requirement, Inputs = inputs, Formula = formula, Unit = p.Unit, Min = min, Max = max,
                Page = pageOk ? p.Page : null, Evidence = p.Evidence, Reader = p.Reader, Note = note
            });
        }
        return result;
    }

    private static string Join(string? a, string b) => string.IsNullOrEmpty(a) ? b : a + " " + b;

    private static bool EvidenceOnPage(StandardDraftTest p, IReadOnlyList<string> pages)
    {
        if (p.Reader == StandardDraftTest.RulesReader) return true;
        if (string.IsNullOrWhiteSpace(p.Evidence)) return false;
        var evidence = Squash(p.Evidence);
        return evidence.Length >= 6 && Squash(pages[p.Page!.Value - 1]).Contains(evidence, StringComparison.OrdinalIgnoreCase);
    }

    private static string Squash(string text) => Regex.Replace(text, @"\s+", " ").Trim();

    private static bool FormulaOk(string? formula, IReadOnlyList<SuiteInput> inputs)
    {
        if (string.IsNullOrWhiteSpace(formula)) return false;
        if (FormulaParser.Parse(formula).Errors.Count > 0) return false;
        return FormulaInputRx().Matches(formula).All(m => inputs.Any(i => i.Id == m.Groups[1].Value));
    }

    /// <summary>The tests of the proposals, as suite tests with unique ids not in <paramref name="taken"/>; the reference names the standard and page.</summary>
    public static List<SuiteTest> ToSuiteTests(IEnumerable<StandardDraftTest> accepted, string standardTitle, ISet<string> taken)
    {
        var tests = new List<SuiteTest>();
        foreach (var d in accepted)
        {
            var id = StarterPacks.IdFrom(d.Name);
            var candidate = id;
            for (var n = 2; !taken.Add(candidate); n++)
            {
                var suffix = n.ToString(CultureInfo.InvariantCulture);
                candidate = (id.Length + suffix.Length > 40 ? id[..(40 - suffix.Length)] : id) + suffix;
            }
            var reference = d.Page is { } page ? $"{standardTitle}, p. {page}" : standardTitle;
            var test = new SuiteTest
            {
                Id = candidate,
                Name = d.Name.Length > 200 ? d.Name[..200] : d.Name,
                Section = d.Section,
                Kind = d.Kind,
                Reference = reference,
                Criteria = d.Requirement,
                ResultUnit = d.Unit,
                Decimals = 2,
                Inputs = d.Inputs.Select(i => new SuiteInput { Id = i.Id, Label = i.Label, Unit = i.Unit, Readings = i.Readings }).ToList(),
                Formula = d.Formula,
                Limits = d.HasLimit ? new SuiteLimits { Min = d.Min, Max = d.Max } : null,
                Walkthrough = new TestWalkthrough
                {
                    Purpose = $"Drafted from {reference}{(d.IsAiMade ? " by the Claude API" : "")}. Check the procedure, inputs and limits against the standard before publishing.",
                    Steps = { WalkthroughStep.From($"Do the test as {reference} describes, then enter the result.") }
                }
            };
            if (d.Kind == SuiteTest.Checklist && test.Inputs.Count == 0)
                test.Inputs.Add(new SuiteInput { Id = "item1", Label = d.Requirement.Length > 200 ? d.Requirement[..200] : d.Requirement });
            tests.Add(test);
        }
        return tests;
    }

    /// <summary>Reads a Claude answer's JSON array into unverified proposals (see <see cref="Verify"/>).</summary>
    public static List<StandardDraftTest> ParseAnswer(string text)
    {
        var list = new List<StandardDraftTest>();
        if (ClaudeClient.FirstJson(text, '[') is not JsonArray items) return list;
        foreach (var item in items.OfType<JsonObject>())
        {
            var name = item["name"]?.ToString()?.Trim();
            if (string.IsNullOrWhiteSpace(name)) continue;
            var kind = item["kind"]?.ToString()?.Trim().ToLowerInvariant() switch
            {
                "checklist" => SuiteTest.Checklist,
                "informational" => SuiteTest.Informational,
                _ => SuiteTest.Numeric
            };
            var inputs = new List<SuiteInput>();
            if (item["inputs"] is JsonArray ins)
                foreach (var i in ins.OfType<JsonObject>())
                    if (i["id"]?.ToString() is { Length: > 0 } iid)
                        inputs.Add(new SuiteInput { Id = iid, Label = i["label"]?.ToString() ?? iid, Unit = Nul(i["unit"]?.ToString() ?? "") });
            int? page = int.TryParse(item["page"]?.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var pg) && pg > 0 ? pg : null;
            list.Add(new StandardDraftTest
            {
                Name = name, Section = item["section"]?.ToString() ?? "", Kind = kind, Requirement = item["requirement"]?.ToString() ?? "",
                Inputs = inputs, Formula = Nul(item["formula"]?.ToString() ?? ""), Unit = Nul(item["resultUnit"]?.ToString() ?? ""),
                Min = NumText(item["min"]), Max = NumText(item["max"]), Page = page, Evidence = item["evidence"]?.ToString(),
                Reader = StandardDraftTest.ClaudeReader
            });
        }
        return list;
    }

    private static string? NumText(JsonNode? node)
    {
        var s = node?.ToString()?.Trim();
        return string.IsNullOrEmpty(s) || s == "null" ? null : Plain(s);
    }
}
