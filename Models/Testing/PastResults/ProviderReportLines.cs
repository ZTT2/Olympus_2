using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Models.Import;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Models.Testing.PastResults;

/// <summary>
/// Reads the result lines of a report's section against the tests of its unit's suite (Q38): the test's name at the start of the line,
/// then its value, unit, limits and pass or fail. A line is Matched only when all of it was read and agrees; anything else is a check
/// for a person, with the reason. Linear-time expressions only, because the file is untrusted. Pure.
/// </summary>
public static partial class ProviderReportLines
{
    private const RegexOptions Safe = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking;

    private const string Num = @"[+\-−]?\d[\d.,]*";

    /// <summary>The lines after a test's name that can hold its value, when the report puts each cell on its own line.</summary>
    private const int MaxCellLines = 6;

    [GeneratedRegex(@"\b(?:not acceptable|unacceptable|acceptable|unsatisfactory|satisfactory|non[- ]?compliant|not compliant|compliant|not performed|not tested|not done|not applicable|n/a|passed|passes|pass|failed|fails|fail|recorded|informational)\b", Safe)]
    private static partial Regex StatusWord();

    [GeneratedRegex(@"\b(?:not|no|never|didn't|did not|does not|cannot|without)\s+(?:a\s+)?(?:pass|passed|fail|failed|recorded)\b", Safe)]
    private static partial Regex Denied();

    [GeneratedRegex(@"^\(?(?:\d{1,2}(?:\.\d{1,2}){0,3}[.):]?|[a-z][.)]|[•\-–*▪·])\s+", Safe)]
    private static partial Regex Numbering();

    [GeneratedRegex(@"\b(?:acceptable|acceptance|action|passing|allowed|regulatory|specified)?\s*(?:limits?|tolerances?|criteri(?:a|on)|levels?|range|specifications?|spec|required|requirements?)\b\s*[:=]?", Safe)]
    private static partial Regex LimitWord();

    [GeneratedRegex(@"(?:±|\+/-|\+-)\s*(\d[\d.,]*)\s*(%|mm al|[a-zµμ]{1,5}(?:/[a-z]{1,4})?)?", Safe)]
    private static partial Regex PlusMinus();

    [GeneratedRegex(@"(≤|≥|<=|>=|=<|<|>|\bmax(?:imum)?\.?:?\s|\bmin(?:imum)?\.?:?\s|\bless than(?: or equal to)?\s|\bgreater than(?: or equal to)?\s|\bat most\s|\bat least\s|\bno(?:t)? more than\s|\bno(?:t)? less than\s|\bup to\s)\s*([+\-−]?\d[\d.,]*)\s*(%|mm al|[a-zµμ]{1,5}(?:/[a-z]{1,4})?)?", Safe)]
    private static partial Regex OneSided();

    [GeneratedRegex(@"([+\-−]?\d[\d.,]*)(\s(?:-|–|to)\s|-|–)(\d[\d.,]*|[\-−]\d[\d.,]*)\s*(%|mm al|[a-zµμ]{1,5}(?:/[a-z]{1,4})?)?", Safe)]
    private static partial Regex Range();

    [GeneratedRegex(Num, Safe)]
    private static partial Regex AnyNumber();

    [GeneratedRegex(@"\p{L}+", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Word();

    /// <summary>Column words a table repeats on a line; they say nothing about the result.</summary>
    private static readonly HashSet<string> Fillers = new(StringComparer.OrdinalIgnoreCase)
        { "measured", "result", "results", "value", "reading", "status", "mean", "average", "unit", "units", "outcome", "measurement" };

    /// <summary>True when a line seems to give a result: a pass or fail word, or a number with something said about it.</summary>
    public static bool LooksLikeResult(string text) => Statuses(text).Count == 1 && text.Length <= 200 && text.Any(char.IsLetter);

    /// <summary>The different results a text's words say. "Pass/Fail", a column's header, says both.</summary>
    private static List<string> Statuses(string text) => StatusWord().Matches(LimitWord().Replace(text, " ")).Select(m => PastResultText.StatusOf(m.Value)).Where(s => s is not null).Select(s => s!).Distinct().ToList();

    /// <summary>The results of a section's lines for the tests of one suite; run again when the person chooses another unit.</summary>
    public static ReportResults Match(IReadOnlyList<ReportLine> body, IReadOnlyList<SuiteTest> tests)
    {
        var names = tests.SelectMany(t => ResolvedSuite.IdSet(t).Select(id => (Key: CsvMapping.Key(id), Test: t, IsId: true)).Prepend((Key: CsvMapping.Key(t.Name), Test: t, IsId: false)))
            .Where(n => n.Key.Length > 0).GroupBy(n => n.Key, StringComparer.Ordinal)
            .Where(g => g.Select(n => n.Test.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1)   // a name two tests share names neither
            .ToDictionary(g => g.Key, g => g.OrderBy(n => n.IsId).First(), StringComparer.Ordinal);
        var results = new List<ReportResult>();
        var others = 0;
        for (var i = 0; i < body.Count; i++)
        {
            var line = body[i];
            if (NameAt(line.Text, names) is not { } name)
            {
                if (Unknown(line) is { } unknown) results.Add(unknown);
                else if (line.Text.Any(char.IsDigit)) others++;
                continue;
            }

            var rest = line.Text[name.End..];
            var source = line.Text;
            var joined = false;
            if (Statuses(rest).Count == 0 && !WithoutBrackets(rest).Any(char.IsDigit) && !Word().Matches(WithoutBrackets(rest)).Any(w => !Fillers.Contains(w.Value)))
            {
                // The name alone: a table whose cells are lines of their own. Nothing after the next test's name, and only up to its result.
                for (var next = i + 1; next < body.Count && next <= i + MaxCellLines && NameAt(body[next].Text, names) is null && body[next].Text.Length <= 60; next++)
                {
                    rest += " " + body[next].Text;
                    source += " " + body[next].Text;
                    joined = true;
                    i = next;
                    if (Statuses(body[next].Text).Count > 0) break;
                }

                if (!rest.Any(char.IsDigit) && Statuses(rest).Count == 0) continue;   // a heading, or a name in running text
            }

            results.Add(Read(line, source, name.Test, name.Text, name.IsId, rest, joined));
        }

        for (var i = 0; i < results.Count; i++)
            if (results[i].TestId is { } id && results.Count(r => string.Equals(r.TestId, id, StringComparison.OrdinalIgnoreCase)) > 1)
                results[i] = results[i] with { Checks = results[i].Checks.Append("The report names this test more than once. Keep one.").ToList() };
        return new ReportResults(results, others);
    }

    private static string WithoutBrackets(string rest) => rest.TrimStart() is ['(' or '[', ..] t && t.IndexOfAny([')', ']']) is > 0 and <= 21 and var end ? t[(end + 1)..] : rest;

    private readonly record struct Name(SuiteTest Test, string Text, int End, bool IsId);

    /// <summary>The longest test name the text starts with, after a number such as "4.2".</summary>
    private static Name? NameAt(string text, IReadOnlyDictionary<string, (string Key, SuiteTest Test, bool IsId)> names)
    {
        // With the numbering first: a test's own name can start with a number.
        return From(text, 0, names) ?? (Numbering().Match(text) is { Success: true } m ? From(text, m.Length, names) : null);

        static Name? From(string text, int start, IReadOnlyDictionary<string, (string Key, SuiteTest Test, bool IsId)> names)
        {
            Name? best = null;
            for (var end = start + 1; end <= text.Length && end - start <= 160; end++)
            {
                var atWordEnd = char.IsLetterOrDigit(text[end - 1]) && (end == text.Length || !char.IsLetterOrDigit(text[end]));
                if (atWordEnd && names.TryGetValue(CsvMapping.Key(text[start..end]), out var n)) best = new Name(n.Test, text[start..end], end, n.IsId);
            }

            return best;
        }
    }

    /// <summary>A line with a result that names no test of the suite: the person says which test it is, or leaves it out.</summary>
    private static ReportResult? Unknown(ReportLine line)
    {
        if (!LooksLikeResult(line.Text)) return null;
        var start = Numbering().Match(line.Text) is { Success: true } m ? m.Length : 0;
        var text = line.Text[start..];
        var ends = new[] { StatusWord().Match(text), AnyNumber().Match(text), LimitWord().Match(text) }.Where(x => x.Success).Select(x => x.Index).ToList();
        var name = text[..ends.Min()].Trim(' ', ':', '-', '–', '.', ',', '|', '≤', '≥', '<', '>', '±', '(', '[');
        if (name.Count(char.IsLetter) < 2 || name.Length > 80) return null;
        var read = ReadRest(text[ends.Min()..], null);
        return new ReportResult(line.Number, line.Page, line.Text, name, null, read.Value, read.Unit, read.Status, read.Min, read.Max, read.LimitText,
            read.Checks.Prepend("No test of this unit's suite has this name. Choose the test.").ToList());
    }

    private static ReportResult Read(ReportLine line, string source, SuiteTest test, string name, bool isId, string rest, bool joined)
    {
        var read = ReadRest(rest, test);
        var checks = read.Checks;
        if (isId) checks.Insert(0, $"The report says \"{name}\", a short name of {test.Name}.");
        if (joined) checks.Add("The values stand on the lines after the test's name.");
        return new ReportResult(line.Number, line.Page, source, name, test.Id, read.Value, read.Unit, read.Status, read.Min, read.Max, read.LimitText, checks);
    }

    private sealed record Rest(string? Value, string? Unit, string? Status, string? Min, string? Max, string? LimitText, List<string> Checks);

    /// <summary>Takes the pass or fail, then the limits, then the value out of the text behind a test's name; what stays is a check.</summary>
    private static Rest ReadRest(string text, SuiteTest? test)
    {
        var checks = new List<string>();
        var testUnit = test?.ResultUnit;

        string? headerUnit = null;
        if (text.TrimStart() is ['(' or '[', ..] bracketed && bracketed.IndexOfAny([')', ']']) is > 1 and <= 21 and var close)
        {
            var inside = bracketed[1..close].Trim();
            if (test is null || PastResultText.SameUnit(inside, testUnit))
            {
                headerUnit = inside;
                text = bracketed[(close + 1)..];
            }
        }

        // The limits' words first, so that "acceptable range" is not a result.
        var limitWords = LimitWord().Replace(text, " ‖ ");
        string? status = null;
        var statuses = Statuses(text);
        if (Denied().IsMatch(text)) checks.Add("The line says \"not\" with its result. Choose pass or fail.");
        else if (statuses.Count > 1) checks.Add($"The line says {string.Join(" and ", statuses)}. Choose one.");
        else if (statuses.Count == 0) checks.Add("No pass or fail on the line.");
        else status = statuses[0];
        var left = StatusWord().Replace(limitWords, " ");

        string? min = null, max = null, limitText = null;
        var limits = new List<(int Index, string Text, string? Min, string? Max, string? Unit, bool Sure)>();
        foreach (Match m in PlusMinus().Matches(left))
        {
            // "± 5 %" is a limit of a deviation only where no number stands before it: "2.1 ± 0.3" is an uncertainty or a nominal value.
            var before = left[..m.Index].TrimEnd();
            var sure = before.Length == 0 || !(char.IsDigit(before[^1]) || before.EndsWith('%'));
            limits.Add((m.Index, m.Value, "-" + m.Groups[1].Value, m.Groups[1].Value, Unit(m.Groups[2]), sure));
        }

        left = Blank(left, limits);
        var oneSided = OneSided().Matches(left).Select(m =>
        {
            var sign = m.Groups[1].Value.Trim().ToLowerInvariant();
            var isMax = sign is "≤" or "<=" or "=<" or "<" || sign.StartsWith("max", StringComparison.Ordinal) || sign.StartsWith("less", StringComparison.Ordinal)
                        || sign is "at most" or "up to" || sign.EndsWith("more than", StringComparison.Ordinal);
            return (m.Index, m.Value, isMax ? null : m.Groups[2].Value, isMax ? m.Groups[2].Value : null, Unit(m.Groups[3]), true);
        }).ToList();
        left = Blank(left, oneSided);
        limits.AddRange(oneSided!);
        var ranges = Range().Matches(left).Select(m => (m.Index, m.Value, (string?)m.Groups[1].Value, (string?)m.Groups[3].Value, Unit(m.Groups[4]), true)).ToList();
        left = Blank(left, ranges);
        limits.AddRange(ranges);

        if (limits.Count > 0)
        {
            limitText = string.Join(" ", limits.OrderBy(l => l.Index).Select(l => l.Text.Trim()));
            foreach (var limit in limits)
            {
                if (!limit.Sure || (limit.Min is not null && min is not null) || (limit.Max is not null && max is not null)) checks.Add($"The limit \"{limitText}\" can be read in more than one way. Type the limits.");
                else if (limit.Unit is not null && test is not null && !PastResultText.SameUnit(limit.Unit, testUnit)) checks.Add($"The limit \"{limit.Text.Trim()}\" is not in {testUnit.TextOr("the test's unit")}. Type the limits.");
                else
                {
                    min ??= Plain(limit.Min);
                    max ??= Plain(limit.Max);
                    continue;
                }

                min = max = null;
                break;
            }
        }

        var numbers = Numbers(left, out var words);
        string? value = null, unit = null;
        if (numbers.Count == 1) (value, unit, _) = numbers[0];
        else if (numbers.Count > 1)
        {
            // The one number in the test's own unit is most likely the result, but a person says so.
            var own = numbers.Where(n => n.Unit is not null && !string.IsNullOrWhiteSpace(testUnit) && PastResultText.SameUnit(n.Unit, testUnit)).ToList();
            if (own.Count == 1) (value, unit, _) = own[0];
            checks.Add($"{numbers.Count} numbers on the line: {string.Join(", ", numbers.Select(n => n.Text))}. {(value is null ? "Type the value." : "Check the value.")}");
        }

        unit ??= headerUnit;
        if (value is not null)
        {
            if (PastResultText.Number(value, out var problem) is not { } number) checks.Add(problem!);
            else if (status is not null && TooFar(number.Value, min, max) is { } outside && outside == (status == TestStatus.Pass) && status is TestStatus.Pass or TestStatus.Fail)
                checks.Add(outside ? "The line says pass, and the value is outside the limits." : "The line says fail, and the value is inside the limits.");
            if (test is { IsChecklist: true }) checks.Add("This test is a checklist: it has pass or fail, not a value.");
            else if (unit is null && !string.IsNullOrWhiteSpace(testUnit)) checks.Add($"No unit on the line. Olympus keeps this test in {testUnit}.");
            else if (unit is not null && test is not null && !PastResultText.SameUnit(unit, testUnit)) checks.Add($"The value is in {unit}, and Olympus keeps this test in {testUnit.TextOr("no unit")}.");
        }
        else if (numbers.Count == 0 && test is { IsChecklist: false } && status is not TestStatus.NotPerformed) checks.Add("No value on the line.");

        if (words.Count > 0) checks.Add($"Not read: \"{string.Join(" ", words)}\".");
        return new Rest(value, unit, status, min, max, limitText, checks);

        static string? Unit(Group g) => g.Success && g.Value.Length > 0 ? g.Value : null;
        static string Blank(string text, IEnumerable<(int Index, string Text, string? Min, string? Max, string? Unit, bool Sure)> parts)
        {
            var chars = text.ToCharArray();
            foreach (var p in parts) Array.Fill(chars, ' ', p.Index, p.Text.Length);
            return new string(chars);
        }
    }

    private static string? Plain(string? limit) => limit?.TrimEnd('.', ',').Replace("--", string.Empty, StringComparison.Ordinal);

    /// <summary>Whether the value is outside the limits; null when there is no limit that can be read.</summary>
    private static bool? TooFar(double value, string? min, string? max)
    {
        var low = min is null ? null : PastResultText.Number(min, out _);
        var high = max is null ? null : PastResultText.Number(max, out _);
        return low is null && high is null ? null : value < low?.Value || value > high?.Value;
    }

    private readonly record struct Found(string Value, string? Unit, string Text);

    /// <summary>The numbers of a text, each with the unit behind it, and the words that are neither.</summary>
    private static List<Found> Numbers(string text, out List<string> words)
    {
        var numbers = new List<Found>();
        words = new List<string>();
        var tokens = text.Split([' ', '|', ';', '‖'], StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < tokens.Length; i++)
        {
            var token = tokens[i].Trim('(', ')', '[', ']', ',', ':', '=');
            if (AnyNumber().Match(token) is { Success: true, Index: 0 } m)
            {
                var value = m.Value.TrimEnd('.', ',');
                var tail = token[m.Length..].NullIfBlank();
                // The unit is the next word when it looks like one: "%", "mm" and "Al", "mGy".
                if (tail is null && i + 1 < tokens.Length && IsUnit(tokens[i + 1]))
                {
                    tail = tokens[++i].Trim('(', ')', '[', ']', ',', ';');
                    if (tail.Equals("mm", StringComparison.OrdinalIgnoreCase) && i + 1 < tokens.Length && tokens[i + 1].Trim('.', ',').Equals("Al", StringComparison.OrdinalIgnoreCase)) tail += " " + tokens[++i].Trim('.', ',');
                }

                numbers.Add(new Found(value, tail, tail is null ? value : $"{value} {tail}"));
            }
            else if (token.Any(char.IsLetter) && !Fillers.Contains(token.Trim('.'))) words.Add(token);
        }

        return numbers;
    }

    private static bool IsUnit(string token)
    {
        var t = token.Trim('(', ')', '[', ']', ',', ';');
        if (t is "%" or "°" or "‰") return true;
        return t.Length is >= 1 and <= 12 && Units.Contains(PastResultText.UnitKey(t));
    }

    /// <summary>The units reports write behind a value, as compared.</summary>
    private static readonly HashSet<string> Units = new(StringComparer.OrdinalIgnoreCase)
    {
        "kV", "kVp", "mA", "mAs", "ms", "s", "sec", "min", "mm", "cm", "m", "µm", "mGy", "µGy", "Gy", "cGy", "mGy/min", "µGy/s", "mGy/mAs", "mR", "mR/mAs", "R", "R/min", "mrad", "rad", "mSv", "µSv", "HU",
        "lp/mm", "lp/cm", "lp", "COV", "CV", "Hz", "MHz", "T", "mT", "G", "ppm", "dB", "deg", "degrees", "°C", "%", "percent", "pct", "mL", "cpm", "cps", "MBq", "mCi", "µCi", "Bq", "kBq", "N", "kg", "lb", "lbs", "cd/m²", "cd/m2", "lux"
    };
}
