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
        var lines = text.Split('\n');
        var delimiter = Ext(fileName) == "tsv" ? '\t' : Delimiter(lines[0]);
        var columns = new Dictionary<int, string>();
        var offset = 0;
        var header = true;
        foreach (var raw in lines)
        {
            var line = raw.TrimEnd('\r');
            if (line.Trim().Length > 0)
            {
                var cells = Cells(line, delimiter);
                if (header)
                {
                    for (var c = 0; c < cells.Count; c++)
                        if (PatientLabels.IsLabelOnly(line.Substring(cells[c].Start, cells[c].Length), out var kind)) columns[c] = kind;
                    // a header with patient columns counts as found even with no rows under it (its empty span marks it)
                    spans.AddRange(columns.Values.Distinct().Select(k => new PatientSpan(k, offset, 0)));
                    header = false;
                }
                else
                {
                    for (var c = 0; c < cells.Count; c++)
                    {
                        var cell = line.Substring(cells[c].Start, cells[c].Length);
                        if (columns.TryGetValue(c, out var kind))
                        {
                            if (cell.Trim().Trim('"').Trim().Length > 0 && cell.Trim('"') != Assistant.AssistantPrivacy.Removed)
                                spans.Add(new PatientSpan(kind, offset + cells[c].Start, cells[c].Length));
                        }
                        else spans.AddRange(PatientLabels.Find(cell).Select(s => s with { Start = offset + cells[c].Start + s.Start }));
                    }
                }
            }

            offset += raw.Length + 1;
        }

        return spans;
    }

    /// <summary>The delimiter of a csv file: the comma, semicolon or tab its first line has most of.</summary>
    private static char Delimiter(string firstLine) =>
        new[] { ',', ';', '\t' }.OrderByDescending(d => firstLine.Count(c => c == d)).First();

    /// <summary>Each cell's start and length in a line; a quoted cell may hold the delimiter.</summary>
    internal static List<(int Start, int Length)> Cells(string line, char delimiter)
    {
        var cells = new List<(int, int)>();
        var start = 0;
        var quoted = false;
        for (var i = 0; i <= line.Length; i++)
        {
            if (i < line.Length)
            {
                if (line[i] == '"') quoted = !quoted;
                if (quoted || line[i] != delimiter) continue;
            }

            cells.Add((start, i - start));
            start = i + 1;
        }

        return cells;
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
