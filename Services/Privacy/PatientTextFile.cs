using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Olympus_2.Services.Privacy;

/// <summary>
/// The plain-text files of the patient-detail scan (B3.29): txt, md, csv and tsv. Reads the text in its encoding (a byte-order mark, or
/// UTF-16 without one, else UTF-8, else Latin-1) and writes the redacted copy back the same way. A csv or tsv file's header row is read
/// too: a header cell that is a patient label marks a patient column, cut out in every row. Pure.
/// </summary>
public static class PatientTextFile
{
    private static readonly string[] Types = ["txt", "md", "csv", "tsv"];

    public static bool Handles(string fileName) => Types.Contains(Ext(fileName), StringComparer.OrdinalIgnoreCase);

    private static string Ext(string fileName) => Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant();

    private static bool IsTable(string fileName) => Ext(fileName) is "csv" or "tsv";

    /// <summary>The text and how it was written (the encoding and whether it had a byte-order mark).</summary>
    public static (string Text, Encoding Encoding, bool Bom) Decode(byte[] data)
    {
        if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF) return (Encoding.UTF8.GetString(data, 3, data.Length - 3), new UTF8Encoding(true), true);
        if (data.Length >= 4 && data[0] == 0xFF && data[1] == 0xFE && data[2] == 0 && data[3] == 0) return (new UTF32Encoding(false, true).GetString(data, 4, data.Length - 4), new UTF32Encoding(false, true), true);
        if (data.Length >= 4 && data[0] == 0 && data[1] == 0 && data[2] == 0xFE && data[3] == 0xFF) return (new UTF32Encoding(true, true).GetString(data, 4, data.Length - 4), new UTF32Encoding(true, true), true);
        if (data.Length >= 2 && data[0] == 0xFF && data[1] == 0xFE) return (Encoding.Unicode.GetString(data, 2, data.Length - 2), Encoding.Unicode, true);
        if (data.Length >= 2 && data[0] == 0xFE && data[1] == 0xFF) return (Encoding.BigEndianUnicode.GetString(data, 2, data.Length - 2), Encoding.BigEndianUnicode, true);
        if (data.Length >= 4)
        {
            // UTF-16 without a mark: most of the high bytes of ASCII text are zero
            int odd = 0, even = 0, pairs = data.Length / 2;
            for (var i = 0; i + 1 < data.Length; i += 2)
            {
                if (data[i] == 0) even++;
                if (data[i + 1] == 0) odd++;
            }

            if (odd > pairs * 0.4 && even < pairs * 0.05) return (Encoding.Unicode.GetString(data), Encoding.Unicode, false);
            if (even > pairs * 0.4 && odd < pairs * 0.05) return (Encoding.BigEndianUnicode.GetString(data), Encoding.BigEndianUnicode, false);
        }

        try
        {
            var strict = new UTF8Encoding(false, true);
            return (strict.GetString(data), new UTF8Encoding(false), false);
        }
        catch (DecoderFallbackException)
        {
            return (Encoding.Latin1.GetString(data), Encoding.Latin1, false);
        }
    }

    /// <summary>The text written back as it was read.</summary>
    public static byte[] Encode(string text, Encoding encoding, bool bom)
    {
        var body = encoding.GetBytes(text);
        return bom ? [.. encoding.GetPreamble(), .. body] : body;
    }

    /// <summary>The labelled values and the patient columns' cells of a file's text.</summary>
    public static List<PatientSpan> Spans(string fileName, string text)
    {
        if (!IsTable(fileName)) return PatientLabels.Find(text);
        var spans = new List<PatientSpan>();
        var delimiter = Ext(fileName) == "tsv" ? '\t' : Delimiter(text);
        var columns = new Dictionary<int, string>();
        foreach (var row in Rows(text, delimiter))
        {
            var cells = row.Select(c => text.Substring(c.Start, c.Length)).ToList();
            if (cells.All(c => Bare(c).Length == 0)) continue;
            if (IsHeader(cells))
            {
                // a header row (also one after a title row or a second table) sets the patient columns afresh
                columns.Clear();
                for (var c = 0; c < cells.Count; c++)
                    if (PatientLabels.IsLabelOnly(cells[c], out var kind)) columns[c] = kind;
                // a header with patient columns counts as found even with no rows under it (its empty span marks it)
                spans.AddRange(columns.Values.Distinct().Select(k => new PatientSpan(k, row[0].Start, 0)));
                continue;
            }

            for (var c = 0; c < cells.Count; c++)
            {
                if (columns.TryGetValue(c, out var kind))
                {
                    if (Bare(cells[c]).Length > 0 && Bare(cells[c]) != Assistant.AssistantPrivacy.Removed) spans.Add(new PatientSpan(kind, row[c].Start, row[c].Length));
                }
                else spans.AddRange(PatientLabels.Find(cells[c]).Select(s => s with { Start = row[c].Start + s.Start }));
            }
        }

        return spans;
    }

    private static string Bare(string cell) => cell.Trim().Trim('"').Trim();

    /// <summary>
    /// A header row: at least one cell is a patient label and no cell holds a digit (a header names its columns; a data row has dates and
    /// numbers). A title row ("QC log, March") has no patient label, so the header under it is still found.
    /// </summary>
    private static bool IsHeader(IReadOnlyList<string> cells) =>
        cells.Any(c => PatientLabels.IsLabelOnly(c, out _)) && !cells.Any(c => c.Any(char.IsAsciiDigit));

    /// <summary>The delimiter of a csv file: the comma, semicolon or tab that the busiest of its first non-blank lines has most of.</summary>
    private static char Delimiter(string text)
    {
        var lines = text.Split('\n').Where(l => l.Trim().Length > 0).Take(10).ToList();
        if (lines.Count == 0) return ',';
        return lines.SelectMany(l => new[] { ',', ';', '\t' }.Select(d => (Delimiter: d, Count: l.Count(c => c == d))))
            .OrderByDescending(x => x.Count).First().Delimiter;
    }

    /// <summary>The rows of a table text, each cell's start and length; a quoted cell may hold the delimiter and line breaks.</summary>
    internal static List<List<(int Start, int Length)>> Rows(string text, char delimiter)
    {
        var rows = new List<List<(int, int)>>();
        var row = new List<(int, int)>();
        var start = 0;
        var quoted = false;
        for (var i = 0; i <= text.Length; i++)
        {
            var c = i < text.Length ? text[i] : '\n';
            if (c == '"') quoted = !quoted;
            if (quoted && i < text.Length) continue;
            if (c != delimiter && c != '\n') continue;
            var end = c == '\n' && i > start && text[i - 1] == '\r' ? i - 1 : i;
            row.Add((start, end - start));
            start = i + 1;
            if (c != '\n') continue;
            rows.Add(row);
            row = [];
        }

        return rows;
    }

    /// <summary>The kinds found in a file's text (a patient column counts even with no rows).</summary>
    public static IReadOnlyList<string> Kinds(string fileName, string text) => Spans(fileName, text).Select(s => s.Kind).Distinct().ToList();

    /// <summary>The redacted copy: each value and patient cell replaced by "[removed]", in the file's own encoding.</summary>
    public static byte[] Redact(string fileName, byte[] data)
    {
        var (text, encoding, bom) = Decode(data);
        return Encode(PatientLabels.Cut(text, Spans(fileName, text).Where(s => s.Length > 0)), encoding, bom);
    }

    /// <summary>True when the copy still holds a value (the re-scan of a redacted copy).</summary>
    public static bool StillHolds(string fileName, byte[] copy)
    {
        var text = Decode(copy).Text;
        return Spans(fileName, text).Any(s => s.Length > 0);
    }
}
