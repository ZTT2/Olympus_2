using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Services;

/// <summary>
/// The column names of display QA software exports (Barco QAWeb, EIZO RadiCS and similar) that stand for each TG-270 quantity (B5.26). One line
/// per quantity: <c>lmax = Lmax; Max Luminance; White Luminance</c> (the key, then the headers or XML names that mean it, tried in order, case
/// and spaces ignored). The shipped lists are the names such exports are likely to use, written without a real export to check them: a
/// file whose names are not here shows what it did not recognise, and the table is editable (Administration › Practice). Keys: serial, name,
/// date, lmax, lmin, lamb, cal, ratio, gsdfErr.
/// </summary>
public static class DisplayQaMapping
{
    public const string SettingKey = "Display.QaMapping";

    /// <summary>The quantities, in the order the table shows them, with what each is.</summary>
    public static readonly IReadOnlyList<(string Key, string Meaning)> Quantities =
    [
        ("serial", "Display serial number"), ("name", "Display name or model"), ("date", "Date of the measurement"),
        ("lmax", "Lmax, cd/m²"), ("lmin", "Lmin, cd/m²"), ("lamb", "Lamb, cd/m²"), ("cal", "Calibration target (white level), cd/m²"),
        ("ratio", "Luminance ratio Lmax / Lmin"), ("gsdfErr", "Largest GSDF error, %")
    ];

    public const string Defaults =
        "serial = Serial Number; Serial; SerialNumber; S/N; Display Serial; Monitor Serial; Device Serial; Serial No\n" +
        "name = Display Name; Display; Monitor; Model; Display Model; Name\n" +
        "date = Date; Test Date; Measurement Date; Date/Time; Timestamp\n" +
        "lmax = Lmax; L max; Max Luminance; Maximum Luminance; White Luminance; Luminance Max; Lum Max\n" +
        "lmin = Lmin; L min; Min Luminance; Minimum Luminance; Black Luminance; Luminance Min; Lum Min\n" +
        "lamb = Lamb; L amb; Ambient Luminance; Ambient Light; Ambient Light Luminance; Lambient\n" +
        "cal = Target Luminance; Calibration Target; Calibration Level; Calibration Luminance; Target\n" +
        "ratio = Luminance Ratio; Contrast Ratio; Lmax/Lmin; Lmax / Lmin\n" +
        "gsdfErr = GSDF Error; Max GSDF Error; Maximum GSDF Error; Max Deviation; Luminance Response Error; DICOM Deviation; GSDF Deviation\n";

    /// <summary>The mapping text in use: the saved one, else <see cref="Defaults"/>.</summary>
    public static string Text() => AppSettings.Get(SettingKey) is { Length: > 0 } saved ? saved : Defaults;

    public static void Save(string? text)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        if (string.IsNullOrWhiteSpace(text) || text.Trim() == Defaults.Trim()) AppSettings.Remove(connection, SettingKey);
        else AppSettings.Set(connection, SettingKey, text.Trim());
    }

    /// <summary>The mapping text read: key to its names. A key missing from the text keeps its shipped names; a line that can't be read is listed in <paramref name="problems"/>.</summary>
    public static Dictionary<string, List<string>> Parse(string text, List<string>? problems = null)
    {
        var map = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in text.Replace("\r", "").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var eq = line.IndexOf('=');
            var key = eq > 0 ? line[..eq].Trim() : "";
            if (!Quantities.Any(q => string.Equals(q.Key, key, StringComparison.OrdinalIgnoreCase)))
            {
                problems?.Add($"“{line}”: the line must start with one of {string.Join(", ", Quantities.Select(q => q.Key))} and “=”.");
                continue;
            }

            map[key] = line[(eq + 1)..].Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();
        }

        if (text != Defaults)
            foreach (var (key, names) in Parse(Defaults)) map.TryAdd(key, names);
        return map;
    }
}

/// <summary>One display's row in a QA export: the serial, name and date as written and each quantity found (cd/m², % for the GSDF error).</summary>
public sealed record DisplayQaRecord(string? Serial, string? Name, string? Date, IReadOnlyDictionary<string, double> Values);

/// <summary>What <see cref="DisplayQaImport.Convert"/> made of a file: the CSV for the table import preview and what to tell the user.</summary>
public sealed record DisplayQaConversion(string Csv, string Note, IReadOnlyList<string> Warnings);

/// <summary>
/// Reads the exported report of display QA software (Barco QAWeb, EIZO RadiCS; CSV or XML, or text copied from a PDF report) into
/// TG-270 quantities per display (B5.26): Lmax, Lmin, Lamb, the calibration target, the luminance ratio and the largest GSDF error
/// (AAPM TG-270, "Display quality assurance", 2019; AAPM TG-18 for the GSDF). It is written from the documented shapes of such exports
/// without a real file: the names it knows are an editable table (<see cref="DisplayQaMapping"/>) and what it doesn't recognise is
/// reported, never guessed. Only a file the user opens is read; no network.
/// </summary>
public static partial class DisplayQaImport
{
    /// <summary>The records in <paramref name="text"/> (XML when it starts with &lt;, a CSV with a header row, else lines of "name: value").</summary>
    public static (List<DisplayQaRecord> Records, List<string> Warnings) Parse(string text, IReadOnlyDictionary<string, List<string>>? mapping = null)
    {
        mapping ??= DisplayQaMapping.Parse(DisplayQaMapping.Text());
        text = text.TrimStart('\uFEFF').Trim();
        var warnings = new List<string>();
        if (text.Length == 0) return ([], ["The file is empty."]);
        List<DisplayQaRecord> records;
        if (text.StartsWith('<')) records = FromXml(text, mapping, warnings);
        else
        {
            records = FromCsv(text, mapping, warnings);
            if (records.Count == 0 && warnings.Count == 0 || records.Count == 0 && text.Contains(':')) records = FromLines(text, mapping, warnings);
        }

        // A luminance ratio but no Lmin: Lmin follows from the ratio (a convenience for exports that give only Lmax and the ratio).
        records = records.Select(r => r.Values.ContainsKey("lmin") || !r.Values.TryGetValue("ratio", out var ratio) || !r.Values.TryGetValue("lmax", out var lmax) || ratio <= 0
            ? r : r with { Values = new Dictionary<string, double>(r.Values) { ["lmin"] = Math.Round(lmax / ratio, 4) } }).ToList();
        return (records, warnings);
    }

    internal static string Key(string? name) => Regex.Replace(name ?? "", @"[^\p{L}\p{N}]", "").ToLowerInvariant();

    private static string? QuantityOf(string? name, IReadOnlyDictionary<string, List<string>> mapping)
    {
        var key = Key(name);
        if (key.Length == 0) return null;
        // Header units in brackets ("Lmax (cd/m²)") are not part of the name.
        var bare = Key(Regex.Replace(name!, @"\s*[\(\[][^\)\]]*[\)\]]\s*$", ""));
        foreach (var (quantity, names) in mapping)
            if (names.Any(n => Key(n) == key || Key(n) == bare)) return quantity;
        return null;
    }

    internal static double? Number(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var m = Regex.Match(raw.Replace('−', '-').Replace('\u00A0', ' '), @"[-+]?\d+(?:[.,]\d+)?");
        if (!m.Success) return null;
        return double.TryParse(m.Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    private static DisplayQaRecord? Record(IReadOnlyDictionary<string, string> found)
    {
        var values = new Dictionary<string, double>();
        foreach (var q in new[] { "lmax", "lmin", "lamb", "cal", "ratio", "gsdfErr" })
            if (found.TryGetValue(q, out var raw) && Number(raw) is { } n) values[q] = n;
        if (values.Count == 0) return null;
        return new DisplayQaRecord(found.GetValueOrDefault("serial")?.Trim().NullIfBlank(), found.GetValueOrDefault("name")?.Trim().NullIfBlank(),
            found.GetValueOrDefault("date")?.Trim().NullIfBlank(), values);
    }

    // ------------------------------------------------------------------ CSV

    private static List<DisplayQaRecord> FromCsv(string text, IReadOnlyDictionary<string, List<string>> mapping, List<string> warnings)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
        // The header row is the first line with at least two names we know (exports often start with a title or the software's name).
        var headerAt = -1;
        List<string> headers = [];
        for (var i = 0; i < Math.Min(lines.Count, 30); i++)
        {
            var cells = MeterImport.Split(lines[i], MeterImport.DetectDelimiter(lines[i]));
            if (cells.Count(c => QuantityOf(c, mapping) is not null) >= 2) { headerAt = i; headers = cells; break; }
        }

        if (headerAt < 0) return [];
        var delimiter = MeterImport.DetectDelimiter(lines[headerAt]);
        var quantities = headers.Select(h => QuantityOf(h, mapping)).ToList();
        foreach (var unknown in headers.Where(h => h.Trim().Length > 0 && QuantityOf(h, mapping) is null).Take(12))
            warnings.Add($"Column “{unknown.Trim()}” is not in the display QA names table, so it was left out.");
        var records = new List<DisplayQaRecord>();
        for (var i = headerAt + 1; i < lines.Count; i++)
        {
            var cells = MeterImport.Split(lines[i], delimiter);
            var found = new Dictionary<string, string>();
            for (var c = 0; c < cells.Count && c < quantities.Count; c++)
                if (quantities[c] is { } q && cells[c].Trim().Length > 0) found[q] = cells[c];
            if (Record(found) is { } record) records.Add(record);
            else warnings.Add($"Line {i + 1}: no luminance values, skipped.");
        }

        return records;
    }

    // ------------------------------------------------------------------ XML

    private static List<DisplayQaRecord> FromXml(string text, IReadOnlyDictionary<string, List<string>> mapping, List<string> warnings)
    {
        XDocument doc;
        try
        {
            using var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersFromEntities = 0 });
            doc = XDocument.Load(reader);
        }
        catch (XmlException e)
        {
            warnings.Add("The file is not valid XML: " + e.Message);
            return [];
        }

        var records = new List<DisplayQaRecord>();
        if (doc.Root is { } root) Walk(root, new Dictionary<string, string>(), mapping, records);
        if (records.Count == 0) warnings.Add("No luminance values found: none of the element or attribute names is in the display QA names table.");
        return records;
    }

    /// <summary>
    /// An element that names a serial is one display (everything under it is its values). Otherwise the structure is followed down to
    /// the repeated elements that hold values, one display each; a file with a single display and no serial is one record.
    /// </summary>
    private static void Walk(XElement element, Dictionary<string, string> inherited, IReadOnlyDictionary<string, List<string>> mapping, List<DisplayQaRecord> records)
    {
        var flat = new Dictionary<string, string>();
        Flatten(element, mapping, flat);
        var identity = new Dictionary<string, string>(inherited);
        foreach (var key in new[] { "serial", "name", "date" })
            if (flat.TryGetValue(key, out var v) && OwnIdentity(element, key, mapping)) identity[key] = v;

        if (OwnIdentity(element, "serial", mapping))
        {
            foreach (var (k, v) in identity) flat[k] = v;
            if (Record(flat) is { } display) records.Add(display);
            return;
        }

        var containers = element.Elements().Where(c => c.HasElements || c.HasAttributes).ToList();
        if (containers.Count == 0)
        {
            foreach (var (k, v) in identity) flat[k] = v;
            if (Record(flat) is { } single) records.Add(single);
            return;
        }

        foreach (var child in containers) Walk(child, identity, mapping, records);
    }

    private static bool OwnIdentity(XElement e, string key, IReadOnlyDictionary<string, List<string>> mapping) =>
        e.Attributes().Any(a => QuantityOf(a.Name.LocalName, mapping) == key) || e.Elements().Any(c => !c.HasElements && QuantityOf(c.Name.LocalName, mapping) == key);

    /// <summary>Every quantity under <paramref name="element"/> (attributes, leaf elements, name/value pairs); the first of each wins.</summary>
    private static void Flatten(XElement element, IReadOnlyDictionary<string, List<string>> mapping, Dictionary<string, string> into)
    {
        foreach (var attribute in element.Attributes())
            if (QuantityOf(attribute.Name.LocalName, mapping) is { } q) into.TryAdd(q, attribute.Value);
        // <Measurement name="Lmax" value="480"/> or <Measurement name="Lmax">480</Measurement>
        if (element.Attribute("name") is { } nameAttr && QuantityOf(nameAttr.Value, mapping) is { } named &&
            (element.Attribute("value")?.Value ?? (element.HasElements ? null : element.Value)) is { Length: > 0 } value)
            into.TryAdd(named, value);
        if (!element.HasElements && QuantityOf(element.Name.LocalName, mapping) is { } own && element.Value.Length > 0) into.TryAdd(own, element.Value);
        foreach (var child in element.Elements()) Flatten(child, mapping, into);
    }

    // ------------------------------------------------------------------ text copied from a PDF report

    private static List<DisplayQaRecord> FromLines(string text, IReadOnlyDictionary<string, List<string>> mapping, List<string> warnings)
    {
        var found = new Dictionary<string, string>();
        var records = new List<DisplayQaRecord>();
        foreach (var raw in text.Replace("\r", "").Split('\n'))
        {
            var m = Regex.Match(raw, @"^\s*(?<name>[^:=\t]{2,40}?)\s*[:=\t]\s*(?<value>\S.*)$");
            if (!m.Success || QuantityOf(m.Groups["name"].Value, mapping) is not { } q) continue;
            // A repeated quantity, or a serial after values, starts the next display's block.
            var isIdentity = q is "serial" or "name" or "date";
            var hasValues = found.Keys.Any(k => k is not ("serial" or "name" or "date"));
            if (isIdentity ? hasValues : found.ContainsKey(q))
            {
                if (Record(found) is { } done) records.Add(done);
                found = isIdentity ? [] : found.Where(p => p.Key is "serial" or "name" or "date").ToDictionary(p => p.Key, p => p.Value);
            }

            found[q] = m.Groups["value"].Value;
        }

        if (Record(found) is { } last) records.Add(last);
        if (records.Count == 0) warnings.Add("No display QA values were found in the text.");
        return records;
    }

    // ------------------------------------------------------------------ into a table of the testing dialog

    private static readonly string[] TableColumns = ["serial", "lmax", "lmin", "lamb", "cal", "gsdfErr"];

    /// <summary>
    /// Turns a display QA export into the CSV the table import preview reads, for a table that has display columns (at least two of
    /// lmax, lmin, lamb, gsdfErr; the mammography monitor suite's luminance table): one row per display, each in the table row whose stored
    /// serial matches the display's serial, else the next free row. Null when the table is not a display table or the text holds no
    /// display QA values (the normal import then reads the file as it always did).
    /// </summary>
    public static DisplayQaConversion? Convert(string text, PageTable table, TableCells cells, IReadOnlyDictionary<string, List<string>>? mapping = null)
    {
        var columns = table.Columns.Where(c => c.Kind != PageColumn.Calculated).Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        if (new[] { "lmax", "lmin", "lamb", "gsdfErr" }.Count(columns.Contains) < 2) return null;
        var (records, warnings) = Parse(text, mapping);
        if (records.Count == 0) return null;

        var fixedRows = table.Rows.Mode == PageRows.Fixed && table.Rows.Labels is { Count: > 0 };
        var rowCount = fixedRows ? table.Rows.Labels!.Count : Math.Max(cells.RowCount, records.Count);
        var taken = new HashSet<int>();
        var targets = new List<(int Row, DisplayQaRecord Record)>();
        string Norm(string? s) => Key(s);
        foreach (var record in records)
        {
            int row = -1;   // rows count from 1, as the table's cells do
            if (Norm(record.Serial).Length > 0)
                for (var r = 1; r <= rowCount && row < 0; r++)
                    if (!taken.Contains(r) && Norm(cells.Stored(r, "serial")) == Norm(record.Serial)) row = r;
            if (row < 0)
                for (var r = 1; r <= rowCount && row < 0; r++)
                    if (!taken.Contains(r) && string.IsNullOrWhiteSpace(cells.Stored(r, "serial"))) row = r;
            if (row < 0 && !fixedRows) row = taken.Count + 1;
            if (row < 0)
            {
                warnings.Add($"The display {record.Serial ?? record.Name ?? "?"} has no free row in the table ({rowCount} rows), so it was left out.");
                continue;
            }

            taken.Add(row);
            targets.Add((row, record));
        }

        var used = TableColumns.Where(columns.Contains).ToList();
        var sb = new StringBuilder();
        var labelHeader = fixedRows ? table.RowLabel ?? "Row" : null;
        sb.AppendLine(string.Join(",", (labelHeader is null ? [] : new[] { labelHeader }).Concat(used).Select(Csv)));
        foreach (var (row, record) in targets.OrderBy(t => t.Row))
        {
            var cellsOut = new List<string>();
            if (labelHeader is not null) cellsOut.Add(table.Rows.Labels![row - 1]);
            foreach (var column in used)
                cellsOut.Add(column == "serial" ? record.Serial ?? "" : record.Values.TryGetValue(column, out var v) ? v.ToString("0.####", CultureInfo.InvariantCulture) : "");
            sb.AppendLine(string.Join(",", cellsOut.Select(Csv)));
        }

        var shown = string.Join(", ", targets.Select(t => t.Record.Serial ?? t.Record.Name ?? "display"));
        var note = $"Read as a display QA export: {targets.Count} display{(targets.Count == 1 ? "" : "s")} ({shown}). Check the values in the preview; the column names come from the display QA names table.";
        return new DisplayQaConversion(sb.ToString(), note, warnings);
    }

    private static string Csv(string s) => s.IndexOfAny([',', '"', '\n']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
}
