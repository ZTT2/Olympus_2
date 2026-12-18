using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Dosimetry;

/// <summary>One value the physicist enters for a calculation.</summary>
public sealed record DoseField(string Key, string Label, string Unit, string? Hint = null, bool Optional = false);

/// <summary>The outcome of a worksheet: results (by name, with units in the name), the working shown step by step, and any problem.</summary>
public sealed record DoseCalculation(IReadOnlyDictionary<string, double?> Results, IReadOnlyList<string> Steps, string? Problem)
{
    public bool IsComplete => Problem is null && Results.Count > 0;

    /// <summary>A flag shown beside a result, by result name (an SSDE outside its fit range, A04-06); the numbers are unchanged.</summary>
    public IReadOnlyDictionary<string, string> ResultFlags { get; init; } = new Dictionary<string, string>();
}

/// <summary>
/// The worksheets for each exam type: which values to enter, and how they become a dose. The same worksheet drives the
/// editor (live), the stored report and its PDF, so what the client reads is exactly what was calculated.
/// </summary>
public static class DoseWorksheet
{
    // Methods
    public const string RadiographOutput = "Tube output × mAs";
    public const string FluoroRateTime = "Air kerma rate × screening time";
    public const string FluoroReferenceKerma = "From the unit's reference air kerma (Ka,r)";
    public const string CtDlp = "CTDIvol × scan length";
    public const string FetalCtInRange = "CT, fetus within the scanned range";
    public const string FetalFromEntrance = "Entrance dose × depth-dose fraction";
    public const string FetalEntered = "Estimated by another method (entered)";

    // Result names
    public const string EsdPerExposure = "Entrance surface dose per exposure (mGy)";
    public const string EsdTotal = "Entrance surface dose, all exposures (mGy)";
    public const string SkinDose = "Estimated skin dose (mGy)";
    public const string Dlp = "Dose-length product (mGy·cm)";
    public const string EffectiveDose = "Effective dose (mSv)";
    public const string Ssde = "Size-specific dose estimate (mGy)";
    public const string FetalDose = "Fetal dose (mGy)";

    /// <summary>The radiography worksheet's projection (DOS.14): text, compared with the built-in guidance levels.</summary>
    public const string ProjectionKey = "projection";

    /// <summary>Worksheet fields that hold text, not a number (skipped by the calculation's number check).</summary>
    private static bool IsTextField(string key) => key is "region" or ProjectionKey or FactorSourceKey;

    /// <summary>The fluoroscopy worksheet's display factors and their source (B3.07): the displayed values stay as typed.</summary>
    public const string KarFactorKey = "karFactor", KapFactorKey = "kapFactor", FactorSourceKey = "factorSource";

    /// <summary>The corrected KAP of a fluoroscopy report with a KAP display factor (B3.07).</summary>
    public const string KapCorrected = "Kerma-area product, display factor applied (Gy·cm²)";

    public static IReadOnlyList<string> MethodsFor(string examType) => examType switch
    {
        DoseReport.Radiography => new[] { RadiographOutput },
        DoseReport.Fluoroscopy => new[] { FluoroRateTime, FluoroReferenceKerma },
        DoseReport.Ct => new[] { CtDlp },
        DoseReport.Fetal => new[] { FetalCtInRange, FetalFromEntrance, FetalEntered },
        _ => Array.Empty<string>()
    };

    public static IReadOnlyList<DoseField> FieldsFor(string examType, string? method)
    {
        method ??= MethodsFor(examType).FirstOrDefault();
        var fields = method switch
        {
            RadiographOutput => new List<DoseField>
            {
                new(ProjectionKey, "Projection", "", "Optional, compared with its typical value: " + RadiographyReferenceLevels.Names, Optional: true),
                new("kvp", "Tube voltage", "kV", "Recorded for the report; the output must be measured at this kV", Optional: true),
                new("output", "Tube output at the reference distance", "mGy/mAs", "Measured air kerma per mAs"),
                new("refDistance", "Reference distance", "cm", "Where the output was measured, from the focus"),
                new("mas", "Exposure", "mAs"),
                new("fsd", "Focus-to-skin distance", "cm"),
                new("bsf", "Backscatter factor", "", "Typically 1.3–1.4 for diagnostic beams"),
                new("exposures", "Number of exposures", "", "Leave empty for one", Optional: true),
            },
            FluoroRateTime => new List<DoseField>
            {
                new("rate", "Air kerma rate at the reference distance", "mGy/min"),
                new("refDistance", "Reference distance", "cm", "From the focus"),
                new("minutes", "Screening time", "min"),
                new("fsd", "Focus-to-skin distance", "cm"),
                new("bsf", "Backscatter factor", ""),
            },
            FluoroReferenceKerma => new List<DoseField>
            {
                new("kar", "Reference air kerma (Ka,r)", "mGy", "As displayed or recorded by the unit"),
                new("kap", "Kerma-area product", "Gy·cm²", "Recorded for the report", Optional: true),
                new(KarFactorKey, "Ka,r display factor", "", "Measured ÷ displayed Ka,r at the unit's test; empty for none (the displayed Ka,r is kept)", Optional: true),
                new(KapFactorKey, "KAP display factor", "", "Measured ÷ displayed KAP at the unit's test; empty for none", Optional: true),
                new(FactorSourceKey, "Display factor from", "", "The test the factors come from, printed with the working", Optional: true),
                new("firp", "Focus to interventional reference point", "cm", "Source-to-isocentre distance minus 15 cm"),
                new("fsd", "Focus-to-skin distance", "cm"),
                new("bsf", "Backscatter factor", ""),
                new("table", "Table and pad transmission", "", "Fraction 0–1; 1 when the beam doesn't pass the table"),
            },
            CtDlp => new List<DoseField>
            {
                new("ctdi", "CTDIvol", "mGy"),
                new("length", "Scan length", "cm"),
                new("region", "Body region", "", "Head, Neck, Chest, Abdomen or Pelvis (for effective dose)", Optional: true),
                new("phantom", "CTDI phantom", "cm", "16 or 32 (for SSDE)", Optional: true),
                new("ap", "AP dimension", "cm", "For SSDE", Optional: true),
                new("lat", "Lateral dimension", "cm", "For SSDE", Optional: true),
            },
            FetalCtInRange => new List<DoseField>
            {
                new("ga", "Gestational age", "weeks", Optional: true),
                new("ctdi", "CTDIvol of the series covering the uterus", "mGy", "Add the series together when several cover it"),
            },
            FetalFromEntrance => new List<DoseField>
            {
                new("ga", "Gestational age", "weeks", Optional: true),
                new("esd", "Entrance surface dose", "mGy", "From a radiography or fluoroscopy worksheet"),
                new("fraction", "Depth-dose fraction at the fetal depth", "", "From depth-dose data for the beam quality (0–1)"),
            },
            FetalEntered => new List<DoseField>
            {
                new("ga", "Gestational age", "weeks", Optional: true),
                new("fetal", "Fetal dose", "mGy", "Describe the method in the notes"),
            },
            _ => new List<DoseField>()
        };
        return fields;
    }

    /// <summary>A calculation from stored inputs (a saved report, re-read each time it is built): <see cref="NumberText.TryParseStored"/>.</summary>
    public static DoseCalculation Calculate(string examType, string? method, IReadOnlyDictionary<string, string?> inputs) =>
        Calculate(examType, method, inputs, typed: false);

    /// <summary>
    /// A calculation; <paramref name="typed"/> when the inputs are being typed in the worksheet, which reads them with
    /// <see cref="TryNumber"/> (current culture, then a point) so "1,5" stays refused on an English computer.
    /// </summary>
    public static DoseCalculation Calculate(string examType, string? method, IReadOnlyDictionary<string, string?> inputs, bool typed)
    {
        method ??= MethodsFor(examType).FirstOrDefault();
        var results = new Dictionary<string, double?>(StringComparer.OrdinalIgnoreCase);
        var flags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var steps = new List<string>();
        var fields = FieldsFor(examType, method);
        var values = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in fields)
        {
            if (IsTextField(field.Key)) continue;
            var text = inputs.TryGetValue(field.Key, out var t) ? t?.Trim() : null;
            if (string.IsNullOrEmpty(text))
            {
                if (field.Optional) continue;
                return new DoseCalculation(results, steps, $"Enter the {field.Label.ToLowerInvariant()}.");
            }

            if (!(typed ? TryNumber(text, out var v) : NumberText.TryParseStored(text, out v)))
                return new DoseCalculation(results, steps, $"{field.Label}: '{text}' is not a number.");
            values[field.Key] = v;
        }

        try
        {
            switch (method)
            {
                case RadiographOutput:
                {
                    var esd = DoseCalculator.RadiographEntranceSurfaceDoseMgy(values["output"], values["mas"], values["refDistance"], values["fsd"], values["bsf"]);
                    var n = values.TryGetValue("exposures", out var e) ? e : 1;
                    if (n < 1 || Math.Abs(n - Math.Round(n)) > 1e-9) return new DoseCalculation(results, steps, "The number of exposures is a whole number, at least 1.");
                    steps.Add($"ESD = {F(values["output"])} mGy/mAs × {F(values["mas"])} mAs × ({F(values["refDistance"])} ÷ {F(values["fsd"])})² × {F(values["bsf"])} = {F(esd)} mGy");
                    results[EsdPerExposure] = esd;
                    if (n > 1)
                    {
                        steps.Add($"Total = {F(esd)} mGy × {n:0} exposures = {F(esd * n)} mGy");
                        results[EsdTotal] = esd * n;
                    }
                    if (RadiographyReferenceLevels.For(inputs.TryGetValue(ProjectionKey, out var projection) ? projection : null) is { } typical)
                        steps.Add($"Typical value for {typical.Projection}: {F(typical.EsdMgy)} mGy per radiograph (IAEA guidance level); this exposure is {(esd > typical.EsdMgy ? "above" : "below")} it.");
                    break;
                }
                case FluoroRateTime:
                {
                    var d = DoseCalculator.FluoroscopyEntranceSurfaceDoseMgy(values["rate"], values["minutes"], values["refDistance"], values["fsd"], values["bsf"]);
                    steps.Add($"D = {F(values["rate"])} mGy/min × {F(values["minutes"])} min × ({F(values["refDistance"])} ÷ {F(values["fsd"])})² × {F(values["bsf"])} = {F(d)} mGy");
                    steps.Add("This assumes one beam position; a moving beam spreads the dose, so this is an upper estimate of peak skin dose.");
                    results[SkinDose] = d;
                    break;
                }
                case FluoroReferenceKerma:
                {
                    var kar = values["kar"];
                    var source = inputs.TryGetValue(FactorSourceKey, out var from) && !string.IsNullOrWhiteSpace(from) ? $" ({from.Trim()})" : string.Empty;
                    if (values.TryGetValue(KarFactorKey, out var karFactor))
                    {
                        if (DisplayFactors.Problem(DisplayFactors.Kar, karFactor) is { } bad) return new DoseCalculation(results, steps, "Ka,r display factor: " + bad);
                        steps.Add($"Ka,r = {F(kar)} mGy displayed × {DisplayFactors.Format(karFactor)} display factor{source} = {F(kar * karFactor)} mGy");
                        kar *= karFactor;
                    }

                    if (values.TryGetValue(KapFactorKey, out var kapFactor))
                    {
                        if (DisplayFactors.Problem(DisplayFactors.Kap, kapFactor) is { } bad) return new DoseCalculation(results, steps, "KAP display factor: " + bad);
                        if (values.TryGetValue("kap", out var kap))
                        {
                            steps.Add($"KAP = {F(kap)} Gy·cm² displayed × {DisplayFactors.Format(kapFactor)} display factor{source} = {F(kap * kapFactor)} Gy·cm²");
                            results[KapCorrected] = kap * kapFactor;
                        }
                    }

                    var d = DoseCalculator.SkinDoseFromReferenceAirKermaMgy(kar, values["firp"], values["fsd"], values["bsf"], values["table"]);
                    steps.Add($"D = {F(kar)} mGy × ({F(values["firp"])} ÷ {F(values["fsd"])})² × {F(values["bsf"])} × {F(values["table"])} = {F(d)} mGy");
                    steps.Add("Ka,r is cumulative over all beam angles, so this is an upper estimate of peak skin dose.");
                    results[SkinDose] = d;
                    break;
                }
                case CtDlp:
                {
                    var dlp = DoseCalculator.DoseLengthProductMgyCm(values["ctdi"], values["length"]);
                    steps.Add($"DLP = {F(values["ctdi"])} mGy × {F(values["length"])} cm = {F(dlp)} mGy·cm");
                    results[Dlp] = dlp;
                    var region = inputs.TryGetValue("region", out var r) ? r?.Trim() : null;
                    if (!string.IsNullOrEmpty(region))
                    {
                        var key = DoseCalculator.CtConversionFactors.Keys.FirstOrDefault(k => string.Equals(k, region, StringComparison.OrdinalIgnoreCase));
                        if (key is null) return new DoseCalculation(results, steps, $"Body region '{region}' has no conversion factor (use Head, Neck, Chest, Abdomen or Pelvis).");
                        var e = DoseCalculator.CtEffectiveDoseMsv(dlp, key)!.Value;
                        steps.Add($"E = {DoseCalculator.CtConversionFactors[key].ToString("0.####", CultureInfo.CurrentCulture)} mSv/(mGy·cm) × {F(dlp)} mGy·cm = {F(e)} mSv ({key}, adult)");
                        results[EffectiveDose] = e;
                    }

                    // While typing only (A04-09): a stored report is rebuilt exactly as it was saved, so a stored 16.4 cm
                    // phantom still rounds to 16 and a stored half pair still gives no SSDE.
                    if (typed && values.TryGetValue("phantom", out var typedPhantom) && typedPhantom is not (16d or 32d))
                        return new DoseCalculation(results, steps, "CTDI phantom: enter 16 or 32 cm.");
                    if (typed && values.ContainsKey("ap") != values.ContainsKey("lat"))
                        return new DoseCalculation(results, steps, "Enter both AP and lateral to calculate SSDE.");

                    if (values.TryGetValue("ap", out var ap) && values.TryGetValue("lat", out var lat))
                    {
                        if (!values.TryGetValue("phantom", out var ph)) return new DoseCalculation(results, steps, "Enter the CTDI phantom (16 or 32 cm) for the SSDE.");
                        var deff = DoseCalculator.EffectiveDiameterCm(ap, lat);
                        var ssde = DoseCalculator.SizeSpecificDoseEstimateMgy(values["ctdi"], deff, (int)Math.Round(ph));
                        steps.Add($"D_eff = √({F(ap)} × {F(lat)}) = {F(deff)} cm; SSDE = f(D_eff, {ph:0} cm phantom) × CTDIvol = {F(ssde)} mGy (AAPM Report 204)");
                        results[Ssde] = ssde;
                        if (SsdeRangeFlag(deff, (int)Math.Round(ph)) is { } flag) flags[Ssde] = flag;
                    }
                    break;
                }
                case FetalCtInRange:
                {
                    var d = DoseCalculator.FetalDoseFromCtMgy(values["ctdi"]);
                    steps.Add($"Fetal dose ≈ CTDIvol = {F(d)} mGy (a conservative estimate for a fetus inside the scanned range)");
                    results[FetalDose] = d;
                    break;
                }
                case FetalFromEntrance:
                {
                    var d = DoseCalculator.FetalDoseFromEntranceMgy(values["esd"], values["fraction"]);
                    steps.Add($"Fetal dose = {F(values["esd"])} mGy × {F(values["fraction"])} = {F(d)} mGy");
                    results[FetalDose] = d;
                    break;
                }
                case FetalEntered:
                {
                    if (values["fetal"] < 0) return new DoseCalculation(results, steps, "The fetal dose can't be negative.");
                    steps.Add($"Fetal dose entered by the physicist: {F(values["fetal"])} mGy");
                    results[FetalDose] = values["fetal"];
                    break;
                }
                default:
                    return new DoseCalculation(results, steps, "Choose a method.");
            }
        }
        catch (ArgumentOutOfRangeException e)
        {
            var field = fields.FirstOrDefault(f => e.ParamName is { } p && (ParamKeys.TryGetValue(p, out var key) ? key == f.Key : p.Contains(f.Key, StringComparison.OrdinalIgnoreCase)));
            return new DoseCalculation(new Dictionary<string, double?>(), steps, field is null ? FirstLine(e.Message) : $"{field.Label}: {FirstLine(e.Message)}");
        }

        if (examType == DoseReport.Fetal && results.TryGetValue(FetalDose, out var fetal) && fetal is { } fd)
            steps.Add(FetalContext(fd));
        return new DoseCalculation(results, steps, null) { ResultFlags = flags };
    }

    /// <summary>
    /// "outside the fit range (8–45 cm)" when the effective diameter is outside the diameters the AAPM Report 204 fit was
    /// derived over (<see cref="DoseCalculator.SsdeFitRangeCm"/>, ends inside); null inside it (A04-06). The SSDE is unchanged.
    /// </summary>
    public static string? SsdeRangeFlag(double effectiveDiameterCm, int phantomCm) =>
        DoseCalculator.SsdeFitRangeCm(phantomCm) is { } range && (effectiveDiameterCm < range.Min || effectiveDiameterCm > range.Max)
            ? $"outside the fit range ({range.Min.ToString("0", CultureInfo.CurrentCulture)}–{range.Max.ToString("0", CultureInfo.CurrentCulture)} cm)"
            : null;

    /// <summary>Context for a fetal dose, from published guidance. It is information for the physicist's report, not advice.</summary>
    public static string FetalContext(double fetalDoseMgy) => fetalDoseMgy < 50
        ? "For context: below 50 mGy, no increase in malformations or growth effects has been seen (ACR–SPR practice parameter; ICRP Publication 84)."
        : "For context: at or above 50 mGy, effects depend on gestational age and dose; the physicist should provide a risk assessment (ICRP Publication 84).";

    /// <summary>The calculator parameters whose names do not contain the worksheet key of their field, so an error can name the field.</summary>
    private static readonly Dictionary<string, string> ParamKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["referenceDistanceCm"] = "refDistance", ["focusToSkinCm"] = "fsd", ["backscatterFactor"] = "bsf", ["referenceAirKermaMgy"] = "kar",
        ["focusToReferencePointCm"] = "firp", ["entranceDoseMgy"] = "esd",
    };

    private static string FirstLine(string message) => message.Split('\n')[0].Split(" (Parameter")[0];

    /// <summary>A typed number (worksheet inputs, QC values): current culture, then invariant.</summary>
    public static bool TryNumber(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value) ||
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    /// <summary>
    /// The result lines as the editor and the report show them: "name: value", with the calculation's flag beside a
    /// result that has one (<see cref="DoseCalculation.ResultFlags"/>). <paramref name="results"/> are the calculation's
    /// own in the editor and the stored ones in a report.
    /// </summary>
    public static List<string> ResultLines(IEnumerable<KeyValuePair<string, double?>> results, DoseCalculation calculation) =>
        results.Where(r => r.Value is not null)
            .Select(r => $"{r.Key}: {F(r.Value!.Value)}" + (calculation.ResultFlags.TryGetValue(r.Key, out var flag) ? $" — {flag}" : ""))
            .ToList();

    /// <summary>Three significant figures, which is as many as these estimates support.</summary>
    public static string F(double v) => v == 0 ? "0" : Math.Abs(v) >= 1 ? v.ToString(Math.Abs(v) >= 100 ? "0" : Math.Abs(v) >= 10 ? "0.0" : "0.00", CultureInfo.CurrentCulture) : v.ToString("G3", CultureInfo.CurrentCulture);
}
