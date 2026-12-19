using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Olympus_2.Services.Privacy;

/// <summary>One labelled patient detail in a text: its kind and where its value stands.</summary>
public readonly record struct PatientSpan(string Kind, int Start, int Length);

/// <summary>
/// The patient labels of the patient-detail scan (B3.29) and where their values stand in a text: patient name or ID, first, last or
/// family name, surname, MRN or MR#, medical record or hospital number, date of birth, accession, NHS or social security number. A name's
/// value runs to the end of its line (a name can hold commas); another value stops at a comma, a semicolon, a tab or a wide gap. A line that
/// holds only labels (a table's header) labels the next line, which counts as the value. Pure.
/// </summary>
public static partial class PatientLabels
{
    [GeneratedRegex(@"(?<![A-Za-z])(?:patient(?:'s)?[\s_-]*(?:name|id|no\.?|number|#)|patient(?=\s*:)|pt\.?\s*(?:name|id)|(?:first|last|given|family)[\s_-]*name|surname|mrn|mr\s*#|medical[\s_-]+record[\s_-]*(?:no\.?|number|#)?|hospital[\s_-]*(?:no\.?|number|#|id)|date[\s_-]+of[\s_-]+birth|d\.?o\.?b\.?|birth[\s_-]*date|accession(?:[\s_-]*(?:no\.?|number|#))?|nhs[\s_-]*(?:no\.?|number)|ssn|social[\s_-]+security[\s_-]+(?:no\.?|number))(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Label();

    // what may stand between a label and its value
    [GeneratedRegex(@"\G[\s:#=.\-]*", RegexOptions.CultureInvariant)]
    private static partial Regex Separator();

    // where a value that is not a name stops
    [GeneratedRegex(@"[,;\t]|\s{3,}", RegexOptions.CultureInvariant)]
    private static partial Regex ValueEnd();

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

    /// <summary>The labelled values in <paramref name="text"/>, in order (a value already cut out, "[removed]", is left out).</summary>
    public static List<PatientSpan> Find(string? text)
    {
        var spans = new List<PatientSpan>();
        if (string.IsNullOrEmpty(text)) return spans;
        var lines = Lines(text);
        for (var n = 0; n < lines.Count; n++)
        {
            var (start, length) = lines[n];
            var line = text.Substring(start, length);
            var labels = Label().Matches(line).Cast<Match>().ToList();
            if (labels.Count == 0) continue;
            var found = new List<PatientSpan>();
            for (var i = 0; i < labels.Count; i++)
            {
                var kind = KindOf(labels[i].Value);
                var from = labels[i].Index + labels[i].Length;
                from += Separator().Match(line, from).Length;
                var to = i + 1 < labels.Count ? labels[i + 1].Index : line.Length;
                if (kind != NameKind && ValueEnd().Match(line, from, to - from) is { Success: true } end) to = end.Index;
                var value = line[from..to].TrimEnd(' ', '\r', '\t', ',', ';');
                if (value.Length > 0) found.Add(new PatientSpan(kind, start + from, value.Length));
            }

            if (found.Count == 0)
            {
                // a line of labels only (a table header): the next line with text is the value
                var next = Enumerable.Range(n + 1, lines.Count - n - 1).Select(k => lines[k])
                    .FirstOrDefault(l => text.Substring(l.Start, l.Length).Trim().Length > 0);
                if (next.Length > 0)
                {
                    var value = text.Substring(next.Start, next.Length);
                    var lead = value.Length - value.TrimStart().Length;
                    var span = value.Trim().Length;
                    found.AddRange(labels.Select(l => KindOf(l.Value)).Distinct().Select(k => new PatientSpan(k, next.Start + lead, span)));
                }
            }

            spans.AddRange(found.Where(s => text.Substring(s.Start, s.Length) != Assistant.AssistantPrivacy.Removed));
        }

        return spans;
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
