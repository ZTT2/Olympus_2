using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Olympus_2.Models.Testing;

/// <summary>What a value read from a calibration certificate fills on Record Calibration.</summary>
public enum CertificateField
{
    CalibrationDate,
    DueDate,
    CertificateNumber,
    Laboratory,
    SerialNumber,
    CalibrationFactor,
    QualityFactors,
    Uncertainty,
    Coverage
}

/// <summary>
/// One value found on a certificate (B3.24): the field, the value as the form takes it, the page (from 1), the line it was read from,
/// and who read it ("Rules" or "Claude"). Shown for review before anything is used.
/// </summary>
public sealed record CertificateFinding(CertificateField Field, string Value, int Page, string Snippet, string Source = CalibrationCertificateReader.RulesSource,
    string? Qualifier = null, string? Note = null)
{
    /// <summary>The field's name, with the beam quality or series the value is for ("Calibration factor · RQR 5").</summary>
    public string Label => Qualifier is { Length: > 0 } q ? $"{FieldName} · {q}" : FieldName;

    private string FieldName => Field switch
    {
        CertificateField.CalibrationDate => "Calibrated",
        CertificateField.DueDate => "Calibration due",
        CertificateField.CertificateNumber => "Certificate number",
        CertificateField.Laboratory => "Laboratory",
        CertificateField.SerialNumber => "Serial number",
        CertificateField.CalibrationFactor => "Calibration factor",
        CertificateField.QualityFactors => "Beam-quality factors",
        CertificateField.Uncertainty => "Uncertainty",
        _ => "Coverage factor (k)"
    };

    /// <summary>"p.1", or "Claude" for a value the assistant gave without a page.</summary>
    public string PageText => Page > 0 ? $"p.{Page}" : Source;
}

/// <summary>
/// Reads a laboratory calibration certificate's text (B3.24, b2 #15): calibration and due dates, certificate number, laboratory,
/// serial number, the calibration coefficient, the beam-quality correction factors k<sub>Q</sub> by tube voltage, the expanded
/// uncertainty and its coverage factor. Rules first (labels and patterns that ADCL and manufacturer certificates use); the Claude
/// assistant may add to them (<see cref="Services.CertificateAssistant"/>). Nothing is stored here: the findings are shown with their
/// page for the physicist to tick before the form is filled, and the form is saved by hand.
/// <para>
/// IEC 61267 beam qualities are given as their tube voltage: RQR 2–10 and RQA 2–10 are 40, 50, 60, 70, 80, 90, 100, 120 and 150 kV;
/// RQR-M 1–4 are 25, 28, 30 and 35 kV; RQT 8–10 are 100, 120 and 150 kV (IEC 61267:2005, Tables 2, 4, 6 and 8). A line that also says
/// "70 kV" uses that.
/// </para>
/// </summary>
public static partial class CalibrationCertificateReader
{
    public const string RulesSource = "Rules";

    /// <summary>A beam-quality factor is accepted between these (a k<sub>Q</sub> far from 1 is something else on the line).</summary>
    public const double MinFactor = 0.7, MaxFactor = 1.3;

    private static readonly Dictionary<string, double[]> QualityKv = new(StringComparer.OrdinalIgnoreCase)
    {
        ["RQR"] = [0, 0, 40, 50, 60, 70, 80, 90, 100, 120, 150],
        ["RQA"] = [0, 0, 40, 50, 60, 70, 80, 90, 100, 120, 150],
        ["RQT"] = [0, 0, 0, 0, 0, 0, 0, 0, 100, 120, 150],
        ["RQR-M"] = [0, 25, 28, 30, 35],
    };

    /// <summary>The tube voltage of an IEC 61267 quality ("RQR 5" → 70), or null.</summary>
    public static double? KvOf(string series, int number)
    {
        var key = series.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();
        if (key == "RQRM") key = "RQR-M";
        return QualityKv.TryGetValue(key, out var table) && number >= 0 && number < table.Length && table[number] > 0 ? table[number] : null;
    }

    /// <summary>An expanded uncertainty above this (per cent) is not a calibration uncertainty (a confidence level, a tolerance …).</summary>
    public const double MaxUncertaintyPercent = 20;

    /// <summary>The findings in <paramref name="pageTexts"/> (one text per page); <paramref name="usDates"/>: 03/04/2026 is 4 March (US) rather than 3 April.</summary>
    public static IReadOnlyList<CertificateFinding> Read(IReadOnlyList<string> pageTexts, bool usDates = true)
    {
        var found = new List<CertificateFinding>();
        var coefficients = new List<(CertificateFinding Finding, int Rank)>();
        var factors = new List<FactorRow>();
        for (var p = 0; p < pageTexts.Count; p++)
        {
            var raw = (pageTexts[p] ?? string.Empty).Replace("\r", "", StringComparison.Ordinal).Split('\n')
                .Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
            int? factorColumn = null;   // the cell under a "kQ" / "correction factor" header in this page's table
            for (var i = 0; i < raw.Count; i++)
            {
                var line = Regex.Replace(raw[i], @"\s+", " ").Trim();
                var next = i + 1 < raw.Count ? Regex.Replace(raw[i + 1], @"\s+", " ").Trim() : string.Empty;
                var page = p + 1;
                void Add(CertificateField field, string value) => found.Add(new CertificateFinding(field, value, page, Snip(line)));
                string Iso(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

                // both dates on one line ("Calibrated: 2026-11-21   Due: 2027-11-21"): each label reads up to the other
                var dueMatch = DueLabel().Match(line);
                var calMatch = CalibratedLabel().Match(line);
                if (dueMatch.Success)
                {
                    var after = Between(line, dueMatch, calMatch);
                    if (FirstDate(after, usDates) is { } due) Add(CertificateField.DueDate, Iso(due));
                    else if (after.Trim().Length == 0 && FirstDate(next, usDates) is { } dueNext) Add(CertificateField.DueDate, Iso(dueNext));
                }
                if (calMatch.Success && !(dueMatch.Success && dueMatch.Index <= calMatch.Index && calMatch.Index < dueMatch.Index + dueMatch.Length))
                {
                    var after = Between(line, calMatch, dueMatch);
                    if (FirstDate(after, usDates) is { } cal) Add(CertificateField.CalibrationDate, Iso(cal));
                    else if (after.Trim().Length == 0 && FirstDate(next, usDates) is { } calNext) Add(CertificateField.CalibrationDate, Iso(calNext));
                }

                if (CertificateNumber().Match(line) is { Success: true } cert) Add(CertificateField.CertificateNumber, cert.Groups["v"].Value.TrimEnd('.', ','));
                if (Serial().Match(line) is { Success: true } serial) Add(CertificateField.SerialNumber, serial.Groups["v"].Value.TrimEnd('.', ','));
                if (Laboratory().IsMatch(line) && line.Length <= 80 && !line.Contains(':', StringComparison.Ordinal)) Add(CertificateField.Laboratory, line);
                foreach (Match n in Coefficient().Matches(line))
                {
                    if (Number(n.Groups["v"].Value) is not { } coefficient) continue;
                    var unit = n.Groups["u"].Success ? " " + Regex.Replace(n.Groups["u"].Value, @"\s+", "") : string.Empty;
                    var quality = QualityName(line);
                    // a results-table line (a unit, a beam quality, short) before a sentence of boilerplate that happens to hold a number
                    var rank = (unit.Length > 0 ? 0 : 2) + (quality is null ? 1 : 0) + (line.Length > 100 ? 2 : 0);
                    coefficients.Add((new CertificateFinding(CertificateField.CalibrationFactor, Format(coefficient) + unit, page, Snip(line), Qualifier: quality), rank));
                }
                if (Uncertainty(line) is { } u) Add(CertificateField.Uncertainty, u + " %");
                if (CoverageRx().Match(line) is { Success: true } k) Add(CertificateField.Coverage, k.Groups["v"].Value);

                if (FactorHeader().IsMatch(line) && !QualityRx().IsMatch(line) && !KvRx().IsMatch(line))
                {
                    var cells = Cells(raw[i]);
                    var at = cells.FindIndex(c => FactorHeader().IsMatch(c));
                    factorColumn = cells.Count > 1 && at >= 0 ? at : null;
                    continue;
                }
                if (QualityFactor(line, factorColumn is { } col ? Cells(raw[i]) is var rowCells && col < rowCells.Count ? rowCells[col] : null : null) is { } q)
                    factors.Add(new FactorRow(q.Series, q.Kv, q.Factor, page, line));
            }
        }

        // calibration coefficients: every distinct one, the results table's first, for the physicist to pick
        found.AddRange(coefficients.OrderBy(c => c.Rank).ThenBy(c => c.Finding.Page)
            .Select(c => c.Finding).DistinctBy(f => (f.Value, f.Qualifier)));
        found.AddRange(FactorFindings(factors));

        // one finding per other field: the first on the earliest page (a certificate repeats its number in each page's header)
        return found.GroupBy(f => f.Field)
            .SelectMany(g => g.Key is CertificateField.CalibrationFactor or CertificateField.QualityFactors ? g : g.Take(1))
            .OrderBy(f => f.Field).ToList();
    }

    private sealed record FactorRow(string Series, double Kv, double Factor, int Page, string Line);

    /// <summary>
    /// One finding per beam series (RQR, RQA, RQT, RQR-M, or plain kV): factors of different series are never merged, and when there are
    /// several each says so. Two factors for the same series and voltage are a conflict: the first is kept and the note says so.
    /// </summary>
    private static IEnumerable<CertificateFinding> FactorFindings(List<FactorRow> factors)
    {
        var series = factors.GroupBy(f => f.Series).ToList();
        foreach (var g in series)
        {
            var byKv = g.GroupBy(f => f.Kv).OrderBy(k => k.Key).ToList();
            var notes = new List<string>();
            if (series.Count > 1)
                notes.Add($"The certificate gives factors for {string.Join(" and ", series.Select(s => SeriesName(s.Key)))}: use the series your beams are closest to.");
            var clashes = byKv.Where(k => k.Select(f => f.Factor).Distinct().Count() > 1).Select(k => k.Key.ToString("0", CultureInfo.InvariantCulture) + " kV").ToList();
            if (clashes.Count > 0) notes.Add($"Two different factors for {string.Join(", ", clashes)}: the first is shown. Check the table.");
            var chosen = byKv.Select(k => k.First()).ToList();
            yield return new CertificateFinding(CertificateField.QualityFactors,
                InstrumentCorrections.FormatQualityFactors(chosen.Select(f => new QualityFactor(f.Kv, f.Factor)).ToList()) ?? string.Empty,
                chosen[0].Page, string.Join(" · ", chosen.Select(f => Snip(f.Line, 40))), Qualifier: series.Count > 1 ? SeriesName(g.Key) : null,
                Note: notes.Count > 0 ? string.Join(" ", notes) : null);
        }
    }

    private static string SeriesName(string series) => series.Length == 0 ? "plain kV" : series;

    /// <summary>The beam quality a line names ("RQR 5", "RQA 9"), or null.</summary>
    private static string? QualityName(string line) =>
        QualityRx().Match(line) is { Success: true } q ? $"{Series(q.Groups["s"].Value)} {int.Parse(q.Groups["n"].Value, CultureInfo.InvariantCulture)}" : null;

    private static string Series(string text)
    {
        var key = text.Replace(" ", "", StringComparison.Ordinal).Replace("-", "", StringComparison.Ordinal).ToUpperInvariant();
        return key == "RQRM" ? "RQR-M" : key;
    }

    /// <summary>A line's table cells: text separated by a tab or two or more spaces.</summary>
    private static List<string> Cells(string rawLine) =>
        Regex.Split(rawLine.Trim(), @"\t+|\s{2,}").Select(c => c.Trim()).Where(c => c.Length > 0).ToList();

    /// <summary>The text after <paramref name="label"/>, up to <paramref name="other"/> when that label comes later on the line.</summary>
    private static string Between(string line, Match label, Match other)
    {
        var start = label.Index + label.Length;
        var end = other.Success && other.Index >= start ? other.Index : line.Length;
        return line[start..end];
    }

    /// <summary>
    /// The expanded uncertainty on a line, per cent, or null: the first number with % after "uncertainty" that is at most
    /// <see cref="MaxUncertaintyPercent"/> and is not a confidence level ("95 % confidence", "confidence level of 95 %").
    /// </summary>
    internal static string? Uncertainty(string line)
    {
        var label = UncertaintyLabel().Match(line);
        if (!label.Success) return null;
        foreach (Match m in PercentRx().Matches(line, label.Index + label.Length))
        {
            var before = line[Math.Max(0, m.Index - 40)..m.Index];
            var after = line[(m.Index + m.Length)..];
            if (LevelBefore().IsMatch(before) || LevelAfter().IsMatch(after)) continue;   // "95 % confidence", "a confidence level of 95 %"
            if (Number(m.Groups["v"].Value) is { } v && v > 0 && v <= MaxUncertaintyPercent) return m.Groups["v"].Value;
        }
        return null;
    }

    /// <summary>
    /// The series, voltage and k<sub>Q</sub> on a line of a factors table ("RQR 5 (70 kV) 1.012", "80 kVp  2.85 mm Al  1.005"), or null.
    /// <paramref name="factorCell"/> is the cell under the table's k<sub>Q</sub> header, preferred to the first number near 1.
    /// </summary>
    internal static (string Series, double Kv, double Factor)? QualityFactor(string line, string? factorCell = null)
    {
        double? kv = null;
        var series = string.Empty;
        var rest = line;
        if (KvRx().Match(line) is { Success: true } kvMatch && Number(kvMatch.Groups["v"].Value) is { } explicitKv)
        {
            kv = explicitKv;
            rest = line.Remove(kvMatch.Index, kvMatch.Length);
        }
        if (QualityRx().Match(line) is { Success: true } q)
        {
            series = Series(q.Groups["s"].Value);
            kv ??= KvOf(q.Groups["s"].Value, int.Parse(q.Groups["n"].Value, CultureInfo.InvariantCulture));
            rest = rest.Replace(q.Value, " ", StringComparison.Ordinal);
        }
        if (kv is not { } voltage || voltage < 20 || voltage > 160) return null;
        if (factorCell is not null && Number(factorCell) is { } cell && cell >= MinFactor && cell <= MaxFactor) return (series, voltage, cell);
        // otherwise: a number with three or more decimals near 1 (HVLs, kVs and percentages are left out)
        foreach (Match m in FactorRx().Matches(rest))
            if (Number(m.Value) is { } f && f >= MinFactor && f <= MaxFactor) return (series, voltage, f);
        return null;
    }

    /// <summary>The first date in <paramref name="text"/> (ISO, "21 Nov 2026", "November 21, 2026", "21-Nov-2026", 11/21/2026).</summary>
    internal static DateTime? FirstDate(string text, bool usDates)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var iso = IsoDate().Match(text);
        var named = NamedDate().Match(text);
        var american = NamedFirst().Match(text);
        var numeric = NumericDate().Match(text);
        var best = new[] { iso, named, american, numeric }.Where(m => m.Success).OrderBy(m => m.Index).FirstOrDefault();
        if (best is null) return null;
        try
        {
            if (best == iso) return new DateTime(int.Parse(iso.Groups["y"].Value, CultureInfo.InvariantCulture), int.Parse(iso.Groups["m"].Value, CultureInfo.InvariantCulture), int.Parse(iso.Groups["d"].Value, CultureInfo.InvariantCulture));
            if (best == named) return new DateTime(Year(named.Groups["y"].Value), Month(named.Groups["m"].Value), int.Parse(named.Groups["d"].Value, CultureInfo.InvariantCulture));
            if (best == american) return new DateTime(Year(american.Groups["y"].Value), Month(american.Groups["m"].Value), int.Parse(american.Groups["d"].Value, CultureInfo.InvariantCulture));
            int a = int.Parse(numeric.Groups["a"].Value, CultureInfo.InvariantCulture), b = int.Parse(numeric.Groups["b"].Value, CultureInfo.InvariantCulture);
            var year = Year(numeric.Groups["y"].Value);
            bool monthFirst = a > 12 ? false : b > 12 || usDates;   // 21/11/2026 can only be 21 November
            if (numeric.Groups["sep"].Value == ".") monthFirst = b > 12;   // 21.11.2026: day first (European) unless it cannot be
            return monthFirst ? new DateTime(year, a, b) : new DateTime(year, b, a);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private static int Year(string y) => y.Length == 2 ? 2000 + int.Parse(y, CultureInfo.InvariantCulture) : int.Parse(y, CultureInfo.InvariantCulture);

    private static int Month(string name) =>
        Array.FindIndex(CultureInfo.InvariantCulture.DateTimeFormat.AbbreviatedMonthNames, m => m.Length > 0 && name.StartsWith(m, StringComparison.OrdinalIgnoreCase)) + 1 is var i && i > 0
            ? i : throw new ArgumentOutOfRangeException(nameof(name));

    private static string After(string line, Regex label) => label.Match(line) is { Success: true } m ? line[(m.Index + m.Length)..] : string.Empty;

    /// <summary>A number as certificates print it: "1.012", "1,012", "8.1E6", "8.1 x 10^6" (superscript exponents are not read).</summary>
    internal static double? Number(string text)
    {
        if (TimesTen().Match(text.Trim()) is { Success: true } sci &&
            double.TryParse(sci.Groups["m"].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var mantissa) &&
            int.TryParse(sci.Groups["e"].Value.Replace('−', '-'), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var exponent))
            return mantissa * Math.Pow(10, exponent) is var value && double.IsFinite(value) ? value : null;
        return double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;
    }

    private static string Format(double v) => Math.Abs(v) >= 1e4 || Math.Abs(v) < 1e-3 ? v.ToString("0.000###E+00", CultureInfo.InvariantCulture) : v.ToString("0.######", CultureInfo.InvariantCulture);

    private static string Snip(string line, int max = 90) => line.Length <= max ? line : line[..(max - 1)] + "…";

    [GeneratedRegex(@"\b(date of calibration|calibration date|calibrated on|calibrated|cal\.? date|date calibrated)\b\s*[:\-]?", RegexOptions.IgnoreCase)]
    private static partial Regex CalibratedLabel();

    [GeneratedRegex(@"\b(calibration due|due date|cal\.? due|recalibration( date| due)?|next calibration( date| due)?|re-?cal(ibration)? date|recommended recalibration|expiration date|expires)\b\s*[:\-]?", RegexOptions.IgnoreCase)]
    private static partial Regex DueLabel();

    [GeneratedRegex(@"\b(certificate|cert\.?|report)\s*(no\.?|number|#|id)\s*[:\-]?\s*(?<v>[A-Z0-9][A-Z0-9\-/\.]{2,})", RegexOptions.IgnoreCase)]
    private static partial Regex CertificateNumber();

    [GeneratedRegex(@"\b(s/n|serial(\s*(no\.?|number|#))?)\s*[:\-#]?\s*(?<v>[A-Z0-9][A-Z0-9\-/]{2,})", RegexOptions.IgnoreCase)]
    private static partial Regex Serial();

    [GeneratedRegex(@"\b(laborator(y|ies)|calibration lab|calibration services|ADCL)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Laboratory();

    [GeneratedRegex(@"\b(calibration (factor|coefficient)|N\s?[_]?(K|cal|D,w|X)|air.kerma calibration coefficient)\b\s*[:=]?\s*(?<v>[0-9]+([.,][0-9]+)?([eE][-+]?[0-9]+|\s*[x×]\s*10\^?[-+]?[0-9]+)?)\s*(?<u>[mcµu]?Gy\s*/\s*[npµu]?C|R\s*/\s*[npµu]?C|Gy/rdg|R/rdg)?", RegexOptions.IgnoreCase)]
    private static partial Regex Coefficient();

    [GeneratedRegex(@"\buncertaint(y|ies)\b", RegexOptions.IgnoreCase)]
    private static partial Regex UncertaintyLabel();

    [GeneratedRegex(@"(confidence|level|probability)(\s+of)?(\s+(approximately|about|at least))?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex LevelBefore();

    [GeneratedRegex(@"^\s*(confidence|level of confidence|coverage probability|probability)", RegexOptions.IgnoreCase)]
    private static partial Regex LevelAfter();

    [GeneratedRegex(@"(?<v>[0-9]+([.,][0-9]+)?)\s*%")]
    private static partial Regex PercentRx();

    [GeneratedRegex(@"^(?<m>[0-9]+([.,][0-9]+)?)\s*[x×*]\s*10\s*\^?\s*(?<e>[-+−]?[0-9]+)$")]
    private static partial Regex TimesTen();

    [GeneratedRegex(@"\b(k\s*_?\s*Q(\s*,\s*Q0)?|correction factors?|beam quality (correction )?factors?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex FactorHeader();

    [GeneratedRegex(@"\bk\s*=\s*(?<v>[1-3]([.,][0-9]+)?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex CoverageRx();

    [GeneratedRegex(@"\b(?<s>RQR\s*-?\s*M|RQR|RQA|RQT)\s*-?\s*(?<n>\d{1,2})\b", RegexOptions.IgnoreCase)]
    private static partial Regex QualityRx();

    [GeneratedRegex(@"(?<v>\d{2,3}([.,]\d)?)\s*kVp?\b", RegexOptions.IgnoreCase)]
    private static partial Regex KvRx();

    [GeneratedRegex(@"(?<![\d.,])\d[.,]\d{3,5}(?![\d])")]
    private static partial Regex FactorRx();

    [GeneratedRegex(@"\b(?<y>(19|20)\d{2})-(?<m>\d{1,2})-(?<d>\d{1,2})\b")]
    private static partial Regex IsoDate();

    [GeneratedRegex(@"\b(?<d>\d{1,2})[\s\-]+(?<m>jan|feb|mar|apr|may|jun|jul|aug|sep|sept|oct|nov|dec)[a-z]*\.?[\s\-,]+(?<y>(19|20)?\d{2})\b", RegexOptions.IgnoreCase)]
    private static partial Regex NamedDate();

    [GeneratedRegex(@"\b(?<m>jan|feb|mar|apr|may|jun|jul|aug|sep|sept|oct|nov|dec)[a-z]*\.?\s+(?<d>\d{1,2}),?\s+(?<y>(19|20)\d{2})\b", RegexOptions.IgnoreCase)]
    private static partial Regex NamedFirst();

    [GeneratedRegex(@"\b(?<a>\d{1,2})(?<sep>[/.])(?<b>\d{1,2})\k<sep>(?<y>(19|20)?\d{2})\b")]
    private static partial Regex NumericDate();
}
