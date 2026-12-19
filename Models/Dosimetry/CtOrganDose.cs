using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Olympus_2.Data;

namespace Olympus_2.Models.Dosimetry;

/// <summary>A named position on the reference body, cm below the top of the head (the vertex).</summary>
public sealed record BodyLandmark(string Name, double CmFromVertex);

/// <summary>
/// One organ of the coefficient table: its extent along the body (cm below the vertex on the reference adult), the coefficient h (organ dose per
/// CTDIvol for an organ wholly inside the scanned range, a reference-size adult at 120 kV) and the length over which the dose of an organ outside the
/// range falls by a factor of e (scatter). <see cref="Sex"/> is "F" or "M" for an organ only one sex has, else empty.
/// </summary>
public sealed record OrganEntry(string Name, double TopCm, double BottomCm, double Coefficient, double FalloffCm, string Sex);

/// <summary>A tube-voltage correction of the coefficients (1 at the table's reference voltage).</summary>
public sealed record KvpFactor(double Kvp, double Factor);

/// <summary>Which protocol words start a scan at which landmark (for the estimate of a study that knows only its length).</summary>
public sealed record StartRule(string Keyword, string Landmark);

/// <summary>The organ dose coefficient table as the practice holds it: editable data, with its source named and whether it is a placeholder.</summary>
public sealed record OrganDoseTable(string Source, bool IsPlaceholder, double ReferenceHeightCm, double ReferenceDiameterCm,
    IReadOnlyList<BodyLandmark> Landmarks, IReadOnlyList<OrganEntry> Organs, IReadOnlyList<KvpFactor> KvpFactors, IReadOnlyList<StartRule> StartRules)
{
    public const string SettingKey = "Dose.OrganDose.Table";

    /// <summary>
    /// The built-in table is a PLACEHOLDER. No organ dose coefficient table with a licence that lets this app ship it was available, and typing
    /// coefficients from memory would pass guesses off as data. It holds the engine's format: approximate organ positions on a reference adult
    /// and a coefficient of 1.0 (organ dose = CTDIvol for an organ inside the scan), a tube voltage factor of 1.0, and a fall-off of 5 cm outside the
    /// scan. Replace it with coefficients from a published table (for example the ICRP Publication 110 voxel phantoms with ICRP 103 weighting, or the NCICT or
    /// CT-Expo tables, whichever the practice is licensed to use) and name the source in the first line.
    /// </summary>
    public const string PlaceholderText = """
        # PLACEHOLDER table: not published data. Replace the numbers with a published coefficient table and name it in the source line.
        source; PLACEHOLDER (no published table loaded): organ dose = CTDIvol inside the scan, falling off by e every 5 cm outside it
        reference; 175; 32
        landmark; Vertex; 0
        landmark; Chin; 22
        landmark; Shoulders; 28
        landmark; Lung apex; 31
        landmark; Carina; 42
        landmark; Diaphragm; 55
        landmark; Lower ribs; 66
        landmark; Iliac crest; 80
        landmark; Femoral heads; 92
        landmark; Pubic symphysis; 96
        landmark; Mid thigh; 120
        landmark; Knees; 135
        kvp; 80; 1
        kvp; 100; 1
        kvp; 120; 1
        kvp; 140; 1
        organ; Brain; 2; 20; 1; 5;
        organ; Eye lenses; 8; 11; 1; 5;
        organ; Thyroid; 24; 30; 1; 5;
        organ; Lungs; 31; 62; 1; 5;
        organ; Breast; 40; 55; 1; 5; F
        organ; Heart; 40; 56; 1; 5;
        organ; Liver; 52; 70; 1; 5;
        organ; Stomach; 52; 68; 1; 5;
        organ; Kidneys; 62; 76; 1; 5;
        organ; Colon; 66; 96; 1; 5;
        organ; Ovaries; 84; 90; 1; 5; F
        organ; Uterus; 86; 94; 1; 5; F
        organ; Bladder; 90; 97; 1; 5;
        organ; Testes; 100; 106; 1; 5; M
        start; HEAD; Vertex
        start; BRAIN; Vertex
        start; NECK; Chin
        start; CHEST; Lung apex
        start; THORAX; Lung apex
        start; LUNG; Lung apex
        start; ABD; Diaphragm
        start; PELVIS; Iliac crest
        """;

    public static OrganDoseTable Placeholder => Parse(PlaceholderText, out _)!;

    /// <summary>The practice's table, else the placeholder; also the placeholder when the database cannot be read.</summary>
    public static OrganDoseTable Read()
    {
        try
        {
            return Parse(AppSettings.Get(SettingKey), out _) ?? Placeholder;
        }
        catch (Exception e) when (e is Microsoft.Data.Sqlite.SqliteException or InvalidOperationException or System.IO.IOException or ArgumentException)
        {
            return Placeholder;
        }
    }

    /// <summary>Saves the practice's table (after it parsed); blank brings the placeholder back.</summary>
    public static void Save(string? text)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        if (string.IsNullOrWhiteSpace(text)) AppSettings.Remove(connection, SettingKey);
        else AppSettings.Set(connection, SettingKey, text);
    }

    /// <summary>The table text: the placeholder's, or the practice's after parsing.</summary>
    public string ToText()
    {
        var text = new StringBuilder();
        if (IsPlaceholder) text.AppendLine("# PLACEHOLDER table: not published data. Replace the numbers with a published coefficient table and name it in the source line.");
        text.AppendLine($"source; {Source}");
        text.AppendLine($"reference; {N(ReferenceHeightCm)}; {N(ReferenceDiameterCm)}");
        foreach (var l in Landmarks) text.AppendLine($"landmark; {l.Name}; {N(l.CmFromVertex)}");
        foreach (var k in KvpFactors) text.AppendLine($"kvp; {N(k.Kvp)}; {N(k.Factor)}");
        foreach (var o in Organs) text.AppendLine($"organ; {o.Name}; {N(o.TopCm)}; {N(o.BottomCm)}; {N(o.Coefficient)}; {N(o.FalloffCm)}; {o.Sex}");
        foreach (var r in StartRules) text.AppendLine($"start; {r.Keyword}; {r.Landmark}");
        return text.ToString();
    }

    private static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>
    /// Parses the table text: lines "key; value; …" (source, reference height and diameter, landmark, kvp, organ, start); blank lines and lines
    /// starting with # are ignored. The table is a placeholder while its source line says so. Null with <paramref name="problem"/> naming the line when it does not read.
    /// </summary>
    public static OrganDoseTable? Parse(string? text, out string? problem)
    {
        problem = null;
        if (string.IsNullOrWhiteSpace(text)) return null;
        string source = string.Empty;
        double height = 175, diameter = 32;
        List<BodyLandmark> landmarks = [];
        List<OrganEntry> organs = [];
        List<KvpFactor> kvps = [];
        List<StartRule> rules = [];
        var lineNo = 0;
        foreach (var raw in text.Split('\n'))
        {
            lineNo++;
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            var parts = line.Split(';', StringSplitOptions.TrimEntries);
            bool Num(int i, out double v) => double.TryParse(parts.ElementAtOrDefault(i), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && double.IsFinite(v);
            switch (parts[0].ToLowerInvariant())
            {
                case "source":
                    source = string.Join("; ", parts.Skip(1));
                    break;
                case "reference" when Num(1, out var h) && Num(2, out var d) && h > 0 && d > 0:
                    (height, diameter) = (h, d);
                    break;
                case "landmark" when parts.Length >= 3 && parts[1].Length > 0 && Num(2, out var z):
                    landmarks.Add(new BodyLandmark(parts[1], z));
                    break;
                case "kvp" when Num(1, out var kv) && Num(2, out var f) && kv > 0 && f > 0:
                    kvps.Add(new KvpFactor(kv, f));
                    break;
                case "organ" when parts.Length >= 6 && parts[1].Length > 0 && Num(2, out var top) && Num(3, out var bottom) && Num(4, out var coefficient) && Num(5, out var fall)
                                  && bottom > top && coefficient >= 0 && fall > 0:
                    organs.Add(new OrganEntry(parts[1], top, bottom, coefficient, fall, (parts.ElementAtOrDefault(6) ?? string.Empty).ToUpperInvariant() is "F" or "M" ? parts[6].ToUpperInvariant() : string.Empty));
                    break;
                case "start" when parts.Length >= 3 && parts[1].Length > 0 && parts[2].Length > 0:
                    rules.Add(new StartRule(parts[1].ToUpperInvariant(), parts[2]));
                    break;
                default:
                    problem = $"Line {lineNo} does not read: \"{line}\".";
                    return null;
            }
        }

        if (organs.Count == 0) { problem = "The table has no organ line."; return null; }
        if (landmarks.Count < 2) { problem = "The table needs at least two landmark lines."; return null; }
        if (rules.Any(r => landmarks.All(l => !l.Name.Equals(r.Landmark, StringComparison.OrdinalIgnoreCase)))) { problem = "A start line names a landmark that is not in the table."; return null; }
        if (source.Length == 0) { problem = "The table needs a source line: say where the coefficients come from."; return null; }
        return new OrganDoseTable(source, source.Contains("PLACEHOLDER", StringComparison.OrdinalIgnoreCase), height, diameter, landmarks.OrderBy(l => l.CmFromVertex).ToList(), organs,
            kvps.OrderBy(k => k.Kvp).ToList(), rules);
    }

    public BodyLandmark? Landmark(string? name) => Landmarks.FirstOrDefault(l => l.Name.Equals(name?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>The voltage factor, interpolated between the table's voltages (the end values outside it); 1 when the table has none.</summary>
    public double KvpFactorAt(double kvp)
    {
        if (KvpFactors.Count == 0) return 1;
        if (kvp <= KvpFactors[0].Kvp) return KvpFactors[0].Factor;
        for (var i = 1; i < KvpFactors.Count; i++)
            if (kvp <= KvpFactors[i].Kvp)
            {
                var (a, b) = (KvpFactors[i - 1], KvpFactors[i]);
                return a.Factor + (b.Factor - a.Factor) * (kvp - a.Kvp) / (b.Kvp - a.Kvp);
            }

        return KvpFactors[^1].Factor;
    }
}

/// <summary>One organ's estimated dose.</summary>
public sealed record OrganDoseResult(string Organ, double DoseMgy, double InRangeShare);

/// <summary>
/// Organ dose from CTDIvol (B5.18, pure): the estimate of the dose of each organ of the table for a scan over a range of the body. Organ dose =
/// CTDIvol × h × (the organ's mean share of the scan's dose along its length) × the tube voltage factor × the size factor. The share is 1 where the
/// organ is inside the scanned range and exp(−distance ÷ fall-off) outside it (scatter), averaged along the organ in 0.5 cm steps. The size
/// factor is f(d) ÷ f(reference) with the AAPM Report 204 conversion (<see cref="DoseSsde"/>): the patient's effective diameter against the
/// table's reference diameter. Positions scale with the patient's height. This is an estimate with an uncertainty of the order of ±20 % for
/// organs in the scan and ±40 % or more for organs outside it or when the patient differs from the reference; with the placeholder table it
/// is not an estimate at all.
/// </summary>
public static class CtOrganDose
{
    public const string UncertaintyNote = "An estimate: the uncertainty is of the order of ±20 % for an organ inside the scan and ±40 % or more for one outside it or for a patient who differs from the reference adult.";

    public const string PlaceholderNote = "PLACEHOLDER coefficients: the built-in table holds no published data (organ dose = CTDIvol inside the scan), so these numbers are NOT organ dose estimates. Enter a published table in Dose Monitoring › Organ doses.";

    /// <summary>What a placeholder table's numbers are labelled with wherever they are shown or exported.</summary>
    public const string PlaceholderLabel = "PLACEHOLDER — not organ dose";

    /// <summary>
    /// The organ doses of the table for a scan from <paramref name="scanStartCm"/> to <paramref name="scanEndCm"/> (cm from the vertex of the table's
    /// reference adult). The start is a landmark of that reference body, so it moves with the patient's height like the organs do; the length of the
    /// scan (end − start) is a physical length and does not. <paramref name="phantomCm"/> is the CTDI phantom the CTDIvol refers to (16 for head scans,
    /// else 32): it picks the AAPM 204 size fit. <paramref name="includeSexSpecific"/> false leaves out the organs that belong to one sex (the
    /// patient's sex is not known).
    /// </summary>
    public static IReadOnlyList<OrganDoseResult> Compute(OrganDoseTable table, double ctdivolMgy, double kvp, double scanStartCm, double scanEndCm,
        double? diameterCm = null, double? heightCm = null, string? sex = null, int phantomCm = 32, bool includeSexSpecific = true)
    {
        if (!(ctdivolMgy > 0) || scanEndCm < scanStartCm) return [];
        var scale = heightCm is > 0 ? heightCm.Value / table.ReferenceHeightCm : 1;
        var length = scanEndCm - scanStartCm;
        scanStartCm *= scale;
        scanEndCm = scanStartCm + length;
        var size = diameterCm is { } d and >= DoseSsde.MinDiameterCm and <= DoseSsde.MaxDiameterCm
            ? DoseSsde.Factor(d, phantomCm) / DoseSsde.Factor(table.ReferenceDiameterCm, phantomCm) : 1;
        var voltage = kvp > 0 ? table.KvpFactorAt(kvp) : 1;
        var results = new List<OrganDoseResult>();
        foreach (var organ in table.Organs)
        {
            if (!includeSexSpecific && organ.Sex.Length > 0) continue;
            if (!string.IsNullOrEmpty(sex) && organ.Sex.Length > 0 && !organ.Sex.Equals(sex, StringComparison.OrdinalIgnoreCase)) continue;
            double top = organ.TopCm * scale, bottom = organ.BottomCm * scale, falloff = organ.FalloffCm * scale;
            var steps = Math.Max(1, (int)Math.Ceiling((bottom - top) / 0.5));
            double share = 0, inside = 0;
            for (var i = 0; i < steps; i++)
            {
                var z = top + (i + 0.5) * (bottom - top) / steps;
                var outside = z < scanStartCm ? scanStartCm - z : z > scanEndCm ? z - scanEndCm : 0;
                share += outside == 0 ? 1 : Math.Exp(-outside / falloff);
                if (outside == 0) inside++;
            }

            results.Add(new OrganDoseResult(organ.Name, ctdivolMgy * organ.Coefficient * share / steps * voltage * size, inside / steps));
        }

        return results.OrderByDescending(r => r.DoseMgy).ToList();
    }

    /// <summary>The scan start and end in the table's reference cm for an exam of <paramref name="lengthCm"/> whose protocol or region names a body part; null when it names none the table knows.</summary>
    public static (double Start, double End, string StartName)? RangeFor(OrganDoseTable table, string? protocol, string? region, double lengthCm)
    {
        var text = $"{protocol} {region}".ToUpperInvariant();
        var rule = table.StartRules.FirstOrDefault(r => text.Contains(r.Keyword, StringComparison.Ordinal));
        if (rule is null || table.Landmark(rule.Landmark) is not { } start) return null;
        return (start.CmFromVertex, start.CmFromVertex + lengthCm, start.Name);
    }
}
