using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Olympus_2.Services.Privacy;

/// <summary>One labelled patient detail in a text: its kind and where its value stands.</summary>
public readonly record struct PatientSpan(string Kind, int Start, int Length);

/// <summary>
/// The patient labels of the patient-detail scan (B3.29) and where their values stand in a text: patient name or ID, first, last or
/// family name, surname, MRN or MR# (with a 4+ digit number), medical record or hospital number, date of birth, accession, NHS or social
/// security number. A name's value runs to the end of its line or a tab or wide gap (a name can hold commas); another value stops at a
/// comma, a semicolon, a tab or a wide gap. A line of labels only labels what follows: a stack of single labels (Patient Name / MRN / DOB)
/// pairs with the same number of value lines after it; a line of several labels is a table header, and every line after it up to a blank
/// line is cut. Pure.
/// </summary>
public static partial class PatientLabels
{
    [GeneratedRegex(@"(?<![A-Za-z])(?:patient(?:'s)?[\s_-]*(?:name|id|no\.?|number|#)|patient(?=\s*:)|pt\.?\s*(?:name|id)|(?:first|last|given|family)[\s_-]*name|surname|mrn|mr\s*#(?=\s*\d{4})|medical[\s_-]+record[\s_-]*(?:no\.?|number|#)?|hospital[\s_-]*(?:no\.?|number|#|id)|date[\s_-]+of[\s_-]+birth|d\.?o\.?b\.?|birth[\s_-]*date|accession(?:[\s_-]*(?:no\.?|number|#))?|nhs[\s_-]*(?:no\.?|number)|ssn|social[\s_-]+security[\s_-]+(?:no\.?|number))(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Label();

    // what may stand between a label and its value
    [GeneratedRegex(@"\G[\s:#=.\-]*", RegexOptions.CultureInvariant)]
    private static partial Regex Separator();

    // where a value that is not a name stops
    [GeneratedRegex(@"[,;\t]|\s{3,}", RegexOptions.CultureInvariant)]
    private static partial Regex ValueEnd();

    // where a name stops: a tab or a wide gap (a name may hold commas)
    [GeneratedRegex(@"\t|\s{3,}", RegexOptions.CultureInvariant)]
    private static partial Regex NameEnd();

    // what is left of a label-only line once its labels are taken out
    [GeneratedRegex(@"^[\s:#=.\-,;|]*$", RegexOptions.CultureInvariant)]
    private static partial Regex OnlySeparators();

    public const string NameKind = "patient name";

    /// <summary>The label as one kind: "Pt. name", "Surname" and "patient's name" are all "patient name".</summary>
    public static string KindOf(string label)
    {
        var l = new string(label.ToLowerInvariant().Where(char.IsLetter).ToArray());
        return l switch
        {
            _ when l.StartsWith("mrn", StringComparison.Ordinal) || l == "mr" || l.StartsWith("medicalrecord", StringComparison.Ordinal) => "MRN",
            _ when l.StartsWith("hospital", StringComparison.Ordinal) => "hospital number",
            _ when l.Contains("birth", StringComparison.Ordinal) || l is "dob" => "date of birth",
            _ when l.StartsWith("accession", StringComparison.Ordinal) => "accession number",
            _ when l.StartsWith("nhs", StringComparison.Ordinal) => "NHS number",
            _ when l.StartsWith("ssn", StringComparison.Ordinal) || l.StartsWith("socialsecurity", StringComparison.Ordinal) => "social security number",
            _ when l.EndsWith("name", StringComparison.Ordinal) || l == "surname" || l == "patient" => NameKind,
            _ => "patient ID"
        };
    }

    /// <summary>True when <paramref name="cell"/> is a patient label and nothing more (a column header), with its kind.</summary>
    public static bool IsLabelOnly(string cell, out string kind)
    {
        var text = cell.Trim().Trim('"').Trim().TrimEnd(':', '#').Trim();
        var m = Label().Match(text);
        kind = m.Success ? KindOf(m.Value) : string.Empty;
        return m.Success && m.Index == 0 && m.Length == text.Length;
    }

    /// <summary>True when <paramref name="line"/> holds patient labels and nothing else (separators aside).</summary>
    private static bool IsLabelLine(string line, out List<Match> labels)
    {
        labels = Label().Matches(line).Cast<Match>().ToList();
        return labels.Count > 0 && OnlySeparators().IsMatch(Label().Replace(line, string.Empty));
    }

    /// <summary>The labelled values in <paramref name="text"/>, in order (a value already cut out, "[removed]", is left out).</summary>
    public static List<PatientSpan> Find(string? text)
    {
        var spans = new List<PatientSpan>();
        if (string.IsNullOrEmpty(text)) return spans;
        var lines = Lines(text);
        string LineText(int k) => text.Substring(lines[k].Start, lines[k].Length);
        PatientSpan WholeLine(int k, string kind)
        {
            var value = LineText(k);
            var lead = value.Length - value.TrimStart().Length;
            return new PatientSpan(kind, lines[k].Start + lead, value.Trim().Length);
        }

        var n = 0;
        while (n < lines.Count)
        {
            var line = LineText(n);
            if (IsLabelLine(line, out var labels))
            {
                // a block of label-only lines: a table header (several labels on a line) or a stack of single labels
                var block = new List<List<Match>> { labels };
                var next = n + 1;
                while (next < lines.Count && IsLabelLine(LineText(next), out var more))
                {
                    block.Add(more);
                    next++;
                }

                var kinds = block.SelectMany(b => b).Select(m => KindOf(m.Value)).ToList();
                if (block.Any(b => b.Count > 1))
                {
                    for (; next < lines.Count && LineText(next).Trim().Length > 0; next++) spans.AddRange(kinds.Distinct().Select(k => WholeLine(next, k)));
                }
                else
                {
                    var paired = 0;
                    for (; next < lines.Count && paired < kinds.Count; next++)
                        if (LineText(next).Trim().Length > 0) spans.Add(WholeLine(next, kinds[paired++]));
                }

                n = next;
                continue;
            }

            for (var i = 0; i < labels.Count; i++)
            {
                var kind = KindOf(labels[i].Value);
                var from = labels[i].Index + labels[i].Length;
                from += Separator().Match(line, from).Length;
                var to = i + 1 < labels.Count ? labels[i + 1].Index : line.Length;
                if (to > from && (kind == NameKind ? NameEnd() : ValueEnd()).Match(line, from, to - from) is { Success: true } end) to = end.Index;
                var value = to > from ? line[from..to].TrimEnd(' ', '\r', '\t', ',', ';') : string.Empty;
                if (value.Length > 0) spans.Add(new PatientSpan(kind, lines[n].Start + from, value.Length));
            }

            n++;
        }

        return spans.Where(s => s.Length > 0 && text.Substring(s.Start, s.Length) != Assistant.AssistantPrivacy.Removed).ToList();
    }

    /// <summary>Each line's start and length (without its line break).</summary>
    private static List<(int Start, int Length)> Lines(string text)
    {
        var lines = new List<(int, int)>();
        var start = 0;
        for (var i = 0; i <= text.Length; i++)
        {
            if (i < text.Length && text[i] != '\n') continue;
            var end = i > start && text[i - 1] == '\r' ? i - 1 : i;
            lines.Add((start, end - start));
            start = i + 1;
        }

        return lines;
    }

    /// <summary><paramref name="text"/> with every span replaced by "[removed]" (overlapping spans are joined).</summary>
    public static string Cut(string text, IEnumerable<PatientSpan> spans)
    {
        var merged = new List<(int Start, int End)>();
        foreach (var s in spans.OrderBy(s => s.Start))
        {
            if (merged.Count > 0 && s.Start <= merged[^1].End) merged[^1] = (merged[^1].Start, Math.Max(merged[^1].End, s.Start + s.Length));
            else merged.Add((s.Start, s.Start + s.Length));
        }

        var result = new System.Text.StringBuilder(text);
        foreach (var (start, end) in Enumerable.Reverse(merged)) result.Remove(start, end - start).Insert(start, Assistant.AssistantPrivacy.Removed);
        return result.ToString();
    }
}
