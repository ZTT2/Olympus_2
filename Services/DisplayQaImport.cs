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
        ("ratio", "Luminance ratio Lmax / Lmin"), ("gsdfErr", "Largest GSDF error, % (its size: the sign is dropped)")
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
        "gsdfErr = GSDF Error; Max GSDF Error; Maximum GSDF Error; Luminance Response Error; DICOM Deviation; GSDF Deviation\n";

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
/// <param name="RatioHeader">The name the file gave the luminance ratio, which says whether it includes the ambient light.</param>
public sealed record DisplayQaRecord(string? Serial, string? Name, string? Date, IReadOnlyDictionary<string, double> Values, string? RatioHeader = null);

/// <summary>What <see cref="DisplayQaImport.Convert"/> made of a file: the CSV for the table import preview and what to tell the user. <paramref name="Refusal"/> is set (and nothing is imported) when the displays do not fit the table.</summary>
public sealed record DisplayQaConversion(string Csv, string Note, IReadOnlyList<string> Warnings, string? Refusal = null);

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
        records = records.Select(r => WithLminFromRatio(r, warnings)).ToList();
        return (records, warnings);
    }

    /// <summary>
    /// Lmin from the ratio when the file has none, with a warning that says so. A "luminance ratio" includes the ambient light
    /// (TG-18: LR = (Lmax + Lamb) / (Lmin + Lamb)), so with Lamb known Lmin = (Lmax + Lamb) / LR − Lamb; any other ratio is Lmax / Lmin.
    /// </summary>
    private static DisplayQaRecord WithLminFromRatio(DisplayQaRecord r, List<string> warnings)
    {
        if (r.Values.ContainsKey("lmin") || !r.Values.TryGetValue("ratio", out var ratio) || !r.Values.TryGetValue("lmax", out var lmax) || ratio <= 0) return r;
        var who = r.Serial ?? r.Name ?? "a display";
        double lmin;
        string how;
        if (r.Values.TryGetValue("lamb", out var lamb) && Key(r.RatioHeader).Contains("luminanceratio", StringComparison.Ordinal))
        {
            lmin = (lmax + lamb) / ratio - lamb;
            how = "(Lmax + Lamb) / ratio − Lamb";
        }
        else
        {
            lmin = lmax / ratio;
            how = "Lmax / ratio";
        }

        if (!(lmin > 0))
        {
            warnings.Add($"Lmin of {who} could not be calculated from the ratio ({how} is not above zero), so it was left out.");
            return r;
        }

        warnings.Add($"Lmin of {who} calculated from the ratio ({how}); check it, the file gave no Lmin.");
        return r with { Values = new Dictionary<string, double>(r.Values) { ["lmin"] = Math.Round(lmin, 4) } };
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

    // A number: digits with optional thousands separators (comma, dot, space, apostrophe), a decimal part and an exponent.
    [GeneratedRegex(@"(?<sign>[-+])?(?<int>\d{1,3}(?:[,. \u00A0'’]\d{3})+|\d+)(?:(?<dec>[.,])(?<frac>\d+))?(?<exp>[eE][-+]?\d+)?", RegexOptions.CultureInvariant)]
    private static partial Regex NumberPattern();

    private static Match FirstNumber(string raw) => NumberPattern().Match(raw.Replace('−', '-').Replace('–', '-'));

    /// <summary>
    /// The first number in <paramref name="raw"/>: "478.5", "478,5" and "0,52" (decimal comma), "1,234.5" and "1.234,5" (thousands
    /// separators, the last separator being the decimal point), "1 234,5", and "4.8E+02" (exponent). A lone comma before exactly three
    /// digits ("1,234") is a thousands separator unless the number starts with 0 ("0,521"); a lone dot is always a decimal point.
    /// </summary>
    internal static double? Number(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var m = FirstNumber(raw);
        return m.Success ? Parse(m) : null;
    }

    private static bool IsSeparator(char c) => c is ',' or '.' or ' ' or '\u00A0' or '\'' or '’';

    private static double? Parse(Match m)
    {
        var integer = m.Groups["int"].Value;
        var hasDecimal = m.Groups["dec"].Success;
        var separators = integer.Count(IsSeparator);
        var digits = new string(integer.Where(char.IsDigit).ToArray());
        var fraction = hasDecimal ? m.Groups["frac"].Value : "";
        if (separators == 1 && !hasDecimal)
        {
            // One separator and nothing after: "1,234" (thousands) against "0,521" or "1.234" (a decimal point).
            var at = integer.IndexOf(integer.First(IsSeparator));
            var separator = integer[at];
            if (separator == ',' ? integer.StartsWith('0') : separator == '.')
            {
                digits = integer[..at];
                fraction = integer[(at + 1)..];
            }
        }
        else if (separators > 1 && !hasDecimal && integer.Where(IsSeparator).Distinct().Count() > 1)
        {
            return null;   // "1,234.567,8": not a number
        }

        var text = (m.Groups["sign"].Value == "-" ? "-" : "") + digits + (fraction.Length > 0 ? "." + fraction : "") + m.Groups["exp"].Value;
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    /// <summary>The text after the number in <paramref name="raw"/> ("480 cd/m²" gives "cd/m²"): the unit, when there is one.</summary>
    private static string UnitText(string raw)
    {
        var clean = raw.Replace('−', '-').Replace('–', '-');
        var m = FirstNumber(clean);
        return m.Success ? clean[(m.Index + m.Length)..].Trim() : "";
    }

    /// <summary>One foot-lambert in cd/m² (1 fL = 3.426 cd/m²).</summary>
    public const double CdPerSquareMetrePerFootLambert = 3.426;

    private static readonly string[] LuminanceKeys = ["lmax", "lmin", "lamb", "cal"];

    /// <summary>The cd/m² per unit of <paramref name="unit"/>: 1 for cd/m² (also nit, or no unit written), 3.426 for fL; null for lux (an illuminance, not a luminance); NaN when the unit is not known.</summary>
    private static double? LuminanceFactor(string unit)
    {
        var u = new string(unit.ToLowerInvariant().Where(c => !char.IsWhiteSpace(c) && c != '.').ToArray()).Replace('²', '2').Replace("^", "");
        return u switch
        {
            "" or "cd/m2" or "cdm2" or "cd/m" or "cd" or "nit" or "nits" => 1,
            "fl" or "ft-l" or "ftl" or "footlambert" or "footlamberts" or "foot-lambert" or "foot-lamberts" => CdPerSquareMetrePerFootLambert,
            "lux" or "lx" => null,
            _ => double.NaN
        };
    }

    private static string Label(string quantity) => quantity switch { "lmax" => "Lmax", "lmin" => "Lmin", "lamb" => "Lamb", "cal" => "The calibration target", _ => quantity };

    private static DisplayQaRecord? Record(IReadOnlyDictionary<string, string> found, List<string>? warnings = null)
    {
        var values = new Dictionary<string, double>();
        var who = found.GetValueOrDefault("serial")?.Trim().NullIfBlank() ?? found.GetValueOrDefault("name")?.Trim().NullIfBlank() ?? "a display";
        foreach (var q in new[] { "lmax", "lmin", "lamb", "cal", "ratio", "gsdfErr" })
        {
            if (!found.TryGetValue(q, out var raw) || Number(raw) is not { } n) continue;
            if (LuminanceKeys.Contains(q))
            {
                var unit = UnitText(raw);
                var factor = LuminanceFactor(unit);
                if (factor is null)
                {
                    warnings?.Add($"{Label(q)} of {who} is in {unit}, which measures illuminance, not luminance; it was not imported. Give it in cd/m².");
                    continue;
                }

                if (double.IsNaN(factor.Value)) warnings?.Add($"{Label(q)} of {who} has the unit “{unit}”, which is not known; it was taken as cd/m².");
                else n *= factor.Value;
            }

            // The GSDF error is kept as its size: a file may give it signed or in either direction.
            values[q] = q == "gsdfErr" ? Math.Abs(n) : n;
        }

        if (values.Count == 0) return null;
        return new DisplayQaRecord(found.GetValueOrDefault("serial")?.Trim().NullIfBlank(), found.GetValueOrDefault("name")?.Trim().NullIfBlank(),
            found.GetValueOrDefault("date")?.Trim().NullIfBlank(), values, found.GetValueOrDefault("ratioHeader"));
    }

    /// <summary>A luminance cell with the unit its header gave ("Lmax (fL)" and the cell "137"), so the unit travels with the value.</summary>
    private static string WithUnit(string quantity, string cell, string? unit) =>
        !LuminanceKeys.Contains(quantity) || string.IsNullOrWhiteSpace(unit) || UnitText(cell).Length > 0 ? cell : cell.Trim() + " " + unit.Trim();

    /// <summary>The unit in a header's closing brackets ("Lmax (fL)" or "Lmax [cd/m²]"), or null.</summary>
    private static string? HeaderUnit(string header)
    {
        var m = Regex.Match(header, @"[\(\[]([^\)\]]*)[\)\]]\s*$");
        return m.Success && m.Groups[1].Value.Trim().Length > 0 ? m.Groups[1].Value.Trim() : null;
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
        var units = headers.Select(HeaderUnit).ToList();
        foreach (var unknown in headers.Where(h => h.Trim().Length > 0 && QuantityOf(h, mapping) is null).Take(12))
            warnings.Add($"Column “{unknown.Trim()}” is not in the display QA names table, so it was left out.");
        var records = new List<DisplayQaRecord>();
        for (var i = headerAt + 1; i < lines.Count; i++)
        {
            var cells = MeterImport.Split(lines[i], delimiter);
            var found = new Dictionary<string, string>();
            for (var c = 0; c < cells.Count && c < quantities.Count; c++)
                if (quantities[c] is { } q && cells[c].Trim().Length > 0)
                {
                    found[q] = WithUnit(q, cells[c], units[c]);
                    if (q == "ratio") found["ratioHeader"] = headers[c];
                }

            if (Record(found, warnings) is { } record) records.Add(record);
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
        if (doc.Root is { } root) Walk(root, new Dictionary<string, string>(), mapping, records, warnings);
        if (records.Count == 0) warnings.Add("No luminance values found: none of the element or attribute names is in the display QA names table.");
        return records;
    }

    /// <summary>
    /// An element that names a serial is one display (everything under it is its values). Otherwise the structure is followed down to
    /// the repeated elements that hold values, one display each; a file with a single display and no serial is one record. A leaf
    /// that is a quantity (<c>&lt;Lmax&gt;480&lt;/Lmax&gt;</c>) or a name/value pair (<c>&lt;Measurement name="Lmax" value="480"/&gt;</c>) is a
    /// value of its parent, never a display of its own.
    /// </summary>
    private static void Walk(XElement element, Dictionary<string, string> inherited, IReadOnlyDictionary<string, List<string>> mapping, List<DisplayQaRecord> records, List<string> warnings)
    {
        var flat = Flat(element, mapping);
        var identity = new Dictionary<string, string>(inherited);
        foreach (var key in new[] { "serial", "name", "date" })
            if (flat.TryGetValue(key, out var v) && OwnIdentity(element, key, mapping)) identity[key] = v;

        if (OwnIdentity(element, "serial", mapping))
        {
            foreach (var (k, v) in identity) flat[k] = v;
            if (Record(flat, warnings) is { } display) records.Add(display);
            return;
        }

        var containers = element.Elements().Where(c => !IsValueLeaf(c, mapping) && (c.HasElements || c.HasAttributes)).ToList();
        if (containers.Count == 0)
        {
            foreach (var (k, v) in identity) flat[k] = v;
            if (Record(flat, warnings) is { } single) records.Add(single);
            return;
        }

        foreach (var child in containers) Walk(child, identity, mapping, records, warnings);
    }

    /// <summary>A leaf element that names a quantity and carries its value: <c>&lt;Property name="Serial Number" value="S1"/&gt;</c> or <c>&lt;Measurement name="Lmax"&gt;480&lt;/Measurement&gt;</c>.</summary>
    private static bool IsPair(XElement e, IReadOnlyDictionary<string, List<string>> mapping, out string quantity, out string value)
    {
        quantity = value = "";
        if (e.HasElements) return false;
        var name = e.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals("name", StringComparison.OrdinalIgnoreCase) || a.Name.LocalName.Equals("key", StringComparison.OrdinalIgnoreCase));
        if (name is null || QuantityOf(name.Value, mapping) is not { } q) return false;
        var raw = e.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals("value", StringComparison.OrdinalIgnoreCase))?.Value ?? e.Value;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        quantity = q;
        value = raw.Trim();
        return true;
    }

    private static bool IsValueLeaf(XElement e, IReadOnlyDictionary<string, List<string>> mapping) =>
        !e.HasElements && (QuantityOf(e.Name.LocalName, mapping) is not null || IsPair(e, mapping, out _, out _));

    private static bool OwnIdentity(XElement e, string key, IReadOnlyDictionary<string, List<string>> mapping) =>
        e.Attributes().Any(a => QuantityOf(a.Name.LocalName, mapping) == key)
        || e.Elements().Any(c => !c.HasElements && (QuantityOf(c.Name.LocalName, mapping) == key || IsPair(c, mapping, out var q, out _) && q == key));

    private static readonly string[] IdentityKeys = ["serial", "name", "date", "ratioHeader"];

    /// <summary>Every quantity under <paramref name="element"/> (attributes, leaf elements, name/value pairs).</summary>
    private static Dictionary<string, string> Flat(XElement element, IReadOnlyDictionary<string, List<string>> mapping)
    {
        var into = new Dictionary<string, string>();
        var dates = new Dictionary<string, DateTime?>();
        Flatten(element, mapping, into, dates, null);
        return into;
    }

    private static DateTime? DateOf(XElement e, IReadOnlyDictionary<string, List<string>> mapping)
    {
        foreach (var a in e.Attributes())
            if (QuantityOf(a.Name.LocalName, mapping) == "date") return ParseDate(a.Value);
        return null;
    }

    internal static DateTime? ParseDate(string? text) =>
        DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d)
        || DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out d) ? d : null;

    /// <summary>Identity (serial, name, date) keeps the first; a measured quantity keeps the NEWEST (the one with the latest date, else the last in the file).</summary>
    private static void Offer(Dictionary<string, string> into, Dictionary<string, DateTime?> dates, string quantity, string value, DateTime? date)
    {
        if (IdentityKeys.Contains(quantity)) { into.TryAdd(quantity, value); return; }
        if (into.ContainsKey(quantity) && dates.GetValueOrDefault(quantity) is { } had && (date is null || date < had)) return;
        into[quantity] = value;
        dates[quantity] = date;
    }

    private static string? UnitAttribute(XElement e) =>
        e.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals("unit", StringComparison.OrdinalIgnoreCase) || a.Name.LocalName.Equals("units", StringComparison.OrdinalIgnoreCase))?.Value;

    private static void Flatten(XElement element, IReadOnlyDictionary<string, List<string>> mapping, Dictionary<string, string> into, Dictionary<string, DateTime?> dates, DateTime? groupDate)
    {
        var date = DateOf(element, mapping) ?? groupDate;
        // <Measurement name="Lmax" value="480"/>: a value of the parent. Its "name" attribute names the quantity; it is not the display's name.
        if (IsPair(element, mapping, out var pairQuantity, out var pairValue))
        {
            Offer(into, dates, pairQuantity, WithUnit(pairQuantity, pairValue, UnitAttribute(element)), date);
            if (pairQuantity == "ratio") Offer(into, dates, "ratioHeader", element.Attributes().First(a => a.Name.LocalName.Equals("name", StringComparison.OrdinalIgnoreCase) || a.Name.LocalName.Equals("key", StringComparison.OrdinalIgnoreCase)).Value, null);
            return;
        }

        foreach (var attribute in element.Attributes())
            if (QuantityOf(attribute.Name.LocalName, mapping) is { } q)
            {
                Offer(into, dates, q, attribute.Value, date);
                if (q == "ratio") Offer(into, dates, "ratioHeader", attribute.Name.LocalName, null);
            }

        if (!element.HasElements && QuantityOf(element.Name.LocalName, mapping) is { } own && element.Value.Length > 0)
        {
            Offer(into, dates, own, WithUnit(own, element.Value, UnitAttribute(element)), date);
            if (own == "ratio") Offer(into, dates, "ratioHeader", element.Name.LocalName, null);
        }

        foreach (var child in element.Elements()) Flatten(child, mapping, into, dates, date);
    }

    // ------------------------------------------------------------------ text copied from a PDF report

    private static List<DisplayQaRecord> FromLines(string text, IReadOnlyDictionary<string, List<string>> mapping, List<string> warnings)
    {
        var found = new Dictionary<string, string>();
        var records = new List<DisplayQaRecord>();
        foreach (var raw in text.Replace("\r", "").Split('\n'))
        {
            var m = Regex.Match(raw, @"^\s*(?<name>[^:=\t]{2,40}?)\s*[:=\t]\s*(?<value>\S.*)$");
            // "Lmax 480 cd/m²": no separator, the name then a number.
            if (!m.Success || QuantityOf(m.Groups["name"].Value, mapping) is null) m = Regex.Match(raw, @"^\s*(?<name>.*?[^\d\s])\s+(?<value>[-+−]?\d.*)$");
            if (!m.Success || QuantityOf(m.Groups["name"].Value, mapping) is not { } q) continue;
            // A repeated quantity, or a serial after values, starts the next display's block.
            var isIdentity = q is "serial" or "name" or "date";
            var hasValues = found.Keys.Any(k => k is not ("serial" or "name" or "date"));
            if (isIdentity ? hasValues : found.ContainsKey(q))
            {
                if (Record(found, warnings) is { } done) records.Add(done);
                found = isIdentity ? [] : found.Where(p => p.Key is "serial" or "name" or "date").ToDictionary(p => p.Key, p => p.Value);
            }

            found[q] = m.Groups["value"].Value;
            if (q == "ratio") found["ratioHeader"] = m.Groups["name"].Value;
        }

        if (Record(found, warnings) is { } last) records.Add(last);
        if (records.Count == 0) warnings.Add("No display QA values were found in the text.");
        return records;
    }

    // ------------------------------------------------------------------ into a table of the testing dialog

    private static readonly string[] TableColumns = ["serial", "lmax", "lmin", "lamb", "cal", "gsdfErr"];

    /// <summary>
    /// Turns a display QA export into the CSV the table import preview reads, for a table that has display columns (at least two of
    /// lmax, lmin, lamb, gsdfErr; the mammography monitor suite's luminance table): one row per display. A display goes in the row whose
    /// stored serial matches its serial; any other goes in a free row (no serial, nothing entered), preferring the rows after the last
    /// used row, and never into a row that holds another display's serial or any entry. A serial that appears more than once in the file
    /// keeps its newest measurement. When more displays need a row than the table has free, nothing is converted (<see cref="DisplayQaConversion.Refusal"/>).
    /// Null when the table is not a display table or the text holds no display QA values (the normal import then reads the file as it always did).
    /// </summary>
    public static DisplayQaConversion? Convert(string text, PageTable table, TableCells cells, IReadOnlyDictionary<string, List<string>>? mapping = null)
    {
        var columns = table.Columns.Where(c => c.Kind != PageColumn.Calculated).Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        if (new[] { "lmax", "lmin", "lamb", "gsdfErr" }.Count(columns.Contains) < 2) return null;
        var (records, warnings) = Parse(text, mapping);
        if (records.Count == 0) return null;
        records = NewestPerSerial(records, warnings);

        var fixedRows = table.Rows.Mode == PageRows.Fixed && table.Rows.Labels is { Count: > 0 };
        string Norm(string? s) => Key(s);
        bool Used(int r) => cells.RowUsed(r) || Norm(cells.Stored(r, "serial")).Length > 0;
        var known = Math.Max(fixedRows ? table.Rows.Labels!.Count : cells.RowCount, cells.HighestStoredRow);
        var taken = new HashSet<int>();
        var targets = new List<(int Row, DisplayQaRecord Record)>();
        var unmatched = new List<DisplayQaRecord>();
        foreach (var record in records)
        {
            var row = -1;   // rows count from 1, as the table's cells do
            if (Norm(record.Serial).Length > 0)
                for (var r = 1; r <= known && row < 0; r++)
                    if (!taken.Contains(r) && Norm(cells.Stored(r, "serial")) == Norm(record.Serial)) row = r;
            if (row < 0) { unmatched.Add(record); continue; }
            taken.Add(row);
            targets.Add((row, record));
        }

        var lastUsed = Enumerable.Range(1, known).Where(r => Used(r) || taken.Contains(r)).DefaultIfEmpty(0).Max();
        var rowCount = fixedRows ? table.Rows.Labels!.Count : Math.Max(known, lastUsed + unmatched.Count);
        var free = Enumerable.Range(1, rowCount).Where(r => !Used(r) && !taken.Contains(r)).ToList();
        if (unmatched.Count > free.Count)
        {
            var refusal = $"The file has {records.Count} display{(records.Count == 1 ? "" : "s")}: {targets.Count} match a row by serial number and {unmatched.Count} need a free row, " +
                          $"but the table has {free.Count}. Nothing was imported. Clear the rows you don't need, or import the displays from separate files.";
            return new DisplayQaConversion("", "", warnings, refusal);
        }

        // The rows after the last used one first, then any earlier free row.
        var order = free.Where(r => r > lastUsed).Concat(free.Where(r => r <= lastUsed)).ToList();
        for (var i = 0; i < unmatched.Count; i++) targets.Add((order[i], unmatched[i]));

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

    /// <summary>One record per serial: the one with the newest date (the later in the file when the dates are equal or unreadable).</summary>
    private static List<DisplayQaRecord> NewestPerSerial(List<DisplayQaRecord> records, List<string> warnings)
    {
        var keep = new List<DisplayQaRecord>();
        foreach (var group in records.GroupBy(r => Key(r.Serial).Length > 0 ? Key(r.Serial) : "\0" + records.IndexOf(r)))
        {
            var all = group.ToList();
            if (all.Count == 1) { keep.Add(all[0]); continue; }
            var best = all.Select((r, i) => (Record: r, Index: i, Date: ParseDate(r.Date))).OrderBy(x => x.Date ?? DateTime.MinValue).ThenBy(x => x.Index).Last();
            keep.Add(best.Record);
            warnings.Add($"The display {all[0].Serial} appears {all.Count} times in the file; the newest ({(best.Record.Date ?? "last in the file")}) was used.");
        }

        return keep.OrderBy(r => records.IndexOf(r)).ToList();
    }

    private static string Csv(string s) => s.IndexOfAny([',', '"', '\n']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
}
