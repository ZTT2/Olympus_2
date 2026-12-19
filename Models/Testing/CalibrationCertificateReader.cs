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
public sealed record CertificateFinding(CertificateField Field, string Value, int Page, string Snippet, string Source = CalibrationCertificateReader.RulesSource)
{
    public string Label => Field switch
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

    /// <summary>The findings in <paramref name="pageTexts"/> (one text per page); <paramref name="usDates"/>: 03/04/2026 is 4 March (US) rather than 3 April.</summary>
    public static IReadOnlyList<CertificateFinding> Read(IReadOnlyList<string> pageTexts, bool usDates = true)
    {
        var found = new List<CertificateFinding>();
        var factors = new List<(double Kv, double Factor, int Page, string Line)>();
        for (var p = 0; p < pageTexts.Count; p++)
        {
            var lines = (pageTexts[p] ?? string.Empty).Replace("\r", "", StringComparison.Ordinal).Split('\n')
                .Select(l => Regex.Replace(l, @"\s+", " ").Trim()).Where(l => l.Length > 0).ToList();
            for (var i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                var next = i + 1 < lines.Count ? lines[i + 1] : string.Empty;
                void Add(CertificateField field, string value) => found.Add(new CertificateFinding(field, value, p + 1, Snip(line)));

                if (DueLabel().IsMatch(line) && FirstDate(After(line, DueLabel()), usDates) is { } due) Add(CertificateField.DueDate, due.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                else if (DueLabel().IsMatch(line) && After(line, DueLabel()).Trim().Length == 0 && FirstDate(next, usDates) is { } dueNext) Add(CertificateField.DueDate, dueNext.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                else if (CalibratedLabel().IsMatch(line) && FirstDate(After(line, CalibratedLabel()), usDates) is { } cal) Add(CertificateField.CalibrationDate, cal.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                else if (CalibratedLabel().IsMatch(line) && After(line, CalibratedLabel()).Trim().Length == 0 && FirstDate(next, usDates) is { } calNext) Add(CertificateField.CalibrationDate, calNext.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

                if (CertificateNumber().Match(line) is { Success: true } cert) Add(CertificateField.CertificateNumber, cert.Groups["v"].Value.TrimEnd('.', ','));
                if (Serial().Match(line) is { Success: true } serial) Add(CertificateField.SerialNumber, serial.Groups["v"].Value.TrimEnd('.', ','));
                if (Laboratory().IsMatch(line) && line.Length <= 80 && !line.Contains(':', StringComparison.Ordinal)) Add(CertificateField.Laboratory, line);
                if (Coefficient().Match(line) is { Success: true } n && Number(n.Groups["v"].Value) is { } coefficient)
                    Add(CertificateField.CalibrationFactor, Format(coefficient) + (n.Groups["u"].Success ? " " + n.Groups["u"].Value : string.Empty));
                if (UncertaintyRx().Match(line) is { Success: true } u) Add(CertificateField.Uncertainty, u.Groups["v"].Value + " %");
                if (CoverageRx().Match(line) is { Success: true } k) Add(CertificateField.Coverage, k.Groups["v"].Value);
                if (QualityFactor(line) is { } q) factors.Add((q.Kv, q.Factor, p + 1, line));
            }
        }

        if (factors.Count > 0)
        {
            var byKv = factors.GroupBy(f => f.Kv).Select(g => g.First()).OrderBy(f => f.Kv).ToList();
            found.Add(new CertificateFinding(CertificateField.QualityFactors, InstrumentCorrections.FormatQualityFactors(byKv.Select(f => new QualityFactor(f.Kv, f.Factor)).ToList()) ?? string.Empty,
                byKv[0].Page, string.Join(" · ", byKv.Select(f => Snip(f.Line, 40)))));
        }

        // one finding per field: the first on the earliest page (a certificate repeats its number in each page's header)
        return found.GroupBy(f => f.Field).Select(g => g.First()).OrderBy(f => f.Field).ToList();
    }

    /// <summary>The voltage and k<sub>Q</sub> on a line of a factors table ("RQR 5 (70 kV) 1.012", "80 kVp  2.85 mm Al  1.005"), or null.</summary>
    internal static (double Kv, double Factor)? QualityFactor(string line)
    {
        double? kv = null;
        var rest = line;
        if (KvRx().Match(line) is { Success: true } kvMatch && Number(kvMatch.Groups["v"].Value) is { } explicitKv)
        {
            kv = explicitKv;
            rest = line.Remove(kvMatch.Index, kvMatch.Length);
        }
        if (QualityRx().Match(line) is { Success: true } q)
        {
            kv ??= KvOf(q.Groups["s"].Value, int.Parse(q.Groups["n"].Value, CultureInfo.InvariantCulture));
            rest = rest.Replace(q.Value, " ", StringComparison.Ordinal);
        }
        if (kv is not { } voltage || voltage < 20 || voltage > 160) return null;
        // the factor: a number with three or more decimals near 1 (HVLs, kVs and percentages are left out)
        foreach (Match m in FactorRx().Matches(rest))
            if (Number(m.Value) is { } f && f >= MinFactor && f <= MaxFactor) return (voltage, f);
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

    private static double? Number(string text) =>
        double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;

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

    [GeneratedRegex(@"uncertainty[^0-9%\n]{0,60}?(?<v>[0-9]+([.,][0-9]+)?)\s*%", RegexOptions.IgnoreCase)]
    private static partial Regex UncertaintyRx();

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
