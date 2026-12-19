using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Dosimetry;

/// <summary>One mammography exposure read from a dose report or an image header (B5.17). No patient identifier: the key is a hash.</summary>
public sealed record MammoExam
{
    public int? Id { get; init; }
    public int UnitId { get; init; }
    public DateTime? StudyDate { get; init; }

    /// <summary>SHA-256 of the Study Instance UID, the event number (RDSR) or the SOP Instance UID (image): the duplicate check.</summary>
    public string ExamKeyHash { get; init; } = string.Empty;

    /// <summary>"RDSR" or "Image": where the exposure was read.</summary>
    public string Source { get; init; } = MammoExams.FromReport;

    /// <summary>SHA-256 of the Study Instance UID: groups an image exposure with its study's dose report.</summary>
    public string StudyUidHash { get; init; } = string.Empty;

    public string? ImportedBy { get; init; }
    public string? Laterality { get; init; }
    public string? View { get; init; }
    public bool IsTomo { get; init; }
    public double? Kvp { get; init; }
    public string? Target { get; init; }
    public string? Filter { get; init; }
    public double? ThicknessMm { get; init; }
    public double? Mas { get; init; }
    public double? SidCm { get; init; }
    public double? ForceN { get; init; }

    /// <summary>The dose the unit reports as the average glandular (organ) dose, mGy.</summary>
    public double? HeaderAgdMgy { get; init; }

    /// <summary>The entrance surface air kerma the unit reports (Entrance Exposure at RP, or Entrance Dose in mGy), mGy.</summary>
    public double? EsakMgy { get; init; }

    /// <summary>The HVL the report gives (mm Al), when it does.</summary>
    public double? HvlMm { get; init; }

    public DateTime? ImportedDate { get; init; }
    public string ModeText => IsTomo ? "DBT" : "2D";
    public string TargetFilterText => string.IsNullOrWhiteSpace(Target) && string.IsNullOrWhiteSpace(Filter) ? "—" : $"{BreastDoseFactors.Short(Target)}/{BreastDoseFactors.Short(Filter)}";
}

/// <summary>
/// What the Dance model needs from a unit (B5.17): its last measured tube output, the beam's HVL and the geometry the output was
/// measured in. The output and HVL are the unit's signed test values (DOS.12 offers the output); the practice types them when no test
/// has them. The kVp exponent and the output height are editable assumptions, not published constants.
/// </summary>
public sealed record BreastUnitInputs
{
    /// <summary>Tube output in mGy per mAs at the measuring point.</summary>
    public double? OutputMgyPerMas { get; init; }

    /// <summary>The tube voltage the output was measured at (kV); the output is scaled to an exam's kVp by (kVp ÷ this)^exponent.</summary>
    public double? OutputKvp { get; init; }

    /// <summary>How far above the detector (cm) the output was measured: 4.5 cm above the breast support is the usual point.</summary>
    public double OutputHeightCm { get; init; } = 4.5;

    /// <summary>Output scales with kVp to this power (assumed 2; mammography outputs rise a little faster, so check it on your unit).</summary>
    public double KvpExponent { get; init; } = 2;

    /// <summary>The beam HVL in mm Al from the signed test.</summary>
    public double? HvlMm { get; init; }

    /// <summary>The target/filter the output and HVL were measured with ("W/Rh"); blank when not recorded. Both apply to that combination only.</summary>
    public string? TargetFilter { get; init; }

    /// <summary>The source-to-detector distance (cm) used when an exam's header has none.</summary>
    public double DefaultSidCm { get; init; } = 66;

    /// <summary>Where the output came from ("Signed test of 12/06/2026"); blank when typed.</summary>
    public string? Source { get; init; }

    public bool IsComplete => OutputMgyPerMas is > 0 && HvlMm is > 0;

    public static string Key(int unitId) => $"BreastDose.Unit.{unitId}";

    /// <summary>"output|kvp|height|exponent|hvl|sid|source|target/filter" in invariant numbers.</summary>
    public string ToText()
    {
        static string N(double? v) => v?.ToString("0.####", CultureInfo.InvariantCulture) ?? string.Empty;
        return string.Join('|', N(OutputMgyPerMas), N(OutputKvp), N(OutputHeightCm), N(KvpExponent), N(HvlMm), N(DefaultSidCm), Source ?? string.Empty, TargetFilter ?? string.Empty);
    }

    public static BreastUnitInputs Parse(string? text)
    {
        var p = (text ?? string.Empty).Split('|');
        double? D(int i) => i < p.Length && double.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) && v > 0 ? v : null;
        return new BreastUnitInputs
        {
            OutputMgyPerMas = D(0), OutputKvp = D(1), OutputHeightCm = D(2) ?? 4.5, KvpExponent = D(3) ?? 2, HvlMm = D(4), DefaultSidCm = D(5) ?? 66,
            Source = p.Length > 6 ? p[6].NullIfBlank() : null, TargetFilter = p.Length > 7 ? p[7].NullIfBlank() : null
        };
    }

    public static BreastUnitInputs Read(int unitId) => Parse(AppSettings.Get(Key(unitId)));

    public static void Save(int unitId, BreastUnitInputs inputs)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        AppSettings.Set(connection, Key(unitId), inputs.ToText());
    }

    /// <summary>The inputs with the output of the unit's last signed test (DOS.12) filled in when none is saved yet.</summary>
    public static BreastUnitInputs ReadWithTestOutput(int unitId)
    {
        var saved = Read(unitId);
        if (saved.OutputMgyPerMas is not null) return saved;
        return Models.Testing.MeasuredUnitValues.LastTubeOutput(unitId) is { } v
            ? saved with { OutputMgyPerMas = v.Value, OutputKvp = v.Kvp, Source = v.SourceText }
            : saved;
    }
}

/// <summary>The Dance model's result for one exposure with every factor, so the working can be shown.</summary>
public sealed record BreastDoseEstimate(double KMgy, double G, double C, double S, double T, double AgdMgy, IReadOnlyList<string> Notes)
{
    /// <summary>The text added to the estimate and its flag while c is 1: the breast is taken to be 50 % glandular.</summary>
    public const string GlandularityAssumed = "50 % glandularity assumed (c = 1)";

    /// <summary>True while c is 1, i.e. no glandularity correction for the patient's breast was applied.</summary>
    public bool AssumesFiftyPercentGlandularity => Math.Abs(C - 1) < 1e-9;

    public string Working => $"AGD = K {DoseMonitoringStats.Format(KMgy)} × g {G:0.###} × c {C:0.###} × s {S:0.###}" + (T != 1 ? $" × T {T:0.###}" : string.Empty) +
                             $" = {DoseMonitoringStats.Format(AgdMgy)} mGy" + (AssumesFiftyPercentGlandularity ? $" ({GlandularityAssumed})" : string.Empty);
}

/// <summary>
/// Dance model of average glandular dose (B5.17, pure): AGD = K·g·c·s (·T for tomosynthesis), K the incident air kerma at the upper
/// surface of the compressed breast without backscatter (Dance 2000; Dance 2011 for T). K is computed from the unit's measured output,
/// the exposure's mAs and the inverse square law from the output's measuring point to the breast's upper surface.
/// </summary>
public static class BreastDoseModel
{
    /// <summary>Why an exam's target/filter rules the estimate out: the unit's output and HVL were measured with another combination. Null when they agree or none was recorded.</summary>
    public static string? TargetFilterMismatch(MammoExam exam, BreastUnitInputs unit)
    {
        if (string.IsNullOrWhiteSpace(unit.TargetFilter) || string.IsNullOrWhiteSpace(exam.Target) && string.IsNullOrWhiteSpace(exam.Filter)) return null;
        var parts = unit.TargetFilter.Split('/', '-', StringSplitOptions.TrimEntries);
        var measured = parts.Length == 2 ? $"{BreastDoseFactors.Short(parts[0])}/{BreastDoseFactors.Short(parts[1])}" : unit.TargetFilter.Trim();
        var examTf = $"{BreastDoseFactors.Short(exam.Target)}/{BreastDoseFactors.Short(exam.Filter)}";
        return string.Equals(measured, examTf, StringComparison.OrdinalIgnoreCase)
            ? null
            : $"Output and HVL were measured with {measured}, this exam used {examTf}";
    }

    /// <summary>The estimate; null when the exam lacks thickness, kVp or mAs, the unit lacks an output or an HVL, or the exam's target/filter differs from the one measured.</summary>
    public static BreastDoseEstimate? Estimate(MammoExam exam, BreastUnitInputs unit, BreastDoseFactors factors)
    {
        if (exam.ThicknessMm is not > 0 || exam.Kvp is not > 0 || exam.Mas is not > 0 || unit.OutputMgyPerMas is not > 0) return null;
        if (TargetFilterMismatch(exam, unit) is not null) return null;
        var hvl = exam.HvlMm ?? unit.HvlMm;
        if (hvl is not > 0) return null;
        var notes = new List<string>();
        var sid = exam.SidCm is > 0 ? exam.SidCm.Value : unit.DefaultSidCm;
        var thicknessCm = exam.ThicknessMm.Value / 10;
        var distanceToOutput = sid - unit.OutputHeightCm;
        var distanceToSurface = sid - thicknessCm;
        if (distanceToOutput <= 0 || distanceToSurface <= 0) return null;
        var output = unit.OutputMgyPerMas.Value;
        if (unit.OutputKvp is > 0) output *= Math.Pow(exam.Kvp.Value / unit.OutputKvp.Value, unit.KvpExponent);
        var k = output * exam.Mas.Value * Math.Pow(distanceToOutput / distanceToSurface, 2);
        var g = factors.GFactor(thicknessCm, hvl.Value);
        var c = factors.CFactor(thicknessCm);
        var s = factors.SFactor(exam.Target, exam.Filter, thicknessCm, exam.IsTomo);
        if (s is null) notes.Add("Target/filter not in the s table: s taken as 1.");
        if (string.IsNullOrWhiteSpace(unit.TargetFilter)) notes.Add("The target/filter the output and HVL were measured with is not recorded: they are applied to every exam.");
        if (Math.Abs(c - 1) < 1e-9) notes.Add(BreastDoseEstimate.GlandularityAssumed + ".");
        var t = exam.IsTomo ? factors.TFactor(thicknessCm) : 1;
        if (thicknessCm < factors.G[0].Thickness || thicknessCm > factors.G[^1].Thickness) notes.Add("Thickness outside the g table: the nearest row was used.");
        return new BreastDoseEstimate(k, g, c, s ?? 1, t, k * g * c * (s ?? 1) * t, notes);
    }
}

/// <summary>One exam with its estimate and what the cross-check found (B5.17).</summary>
public sealed record BreastExamReview(MammoExam Exam, BreastDoseEstimate? Estimate, double? DifferencePercent, bool Differs, bool Outlier, string? OutlierNote,
    string? NoEstimateReason = null)
{
    public string DateText => Exam.StudyDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "—";
    public string ViewText => string.Join(' ', new[] { Exam.Laterality, Exam.View }.Where(v => !string.IsNullOrWhiteSpace(v))) is { Length: > 0 } t ? t : "—";
    public string ThicknessText => Exam.ThicknessMm is { } t ? t.ToString("0", CultureInfo.CurrentCulture) : "—";
    public string KvpText => Exam.Kvp is { } k ? k.ToString("0.#", CultureInfo.CurrentCulture) : "—";
    public string HeaderText => DoseMonitoringStats.Format(Exam.HeaderAgdMgy);
    public string EstimateText => DoseMonitoringStats.Format(Estimate?.AgdMgy);
    public string EsakText => DoseMonitoringStats.Format(Exam.EsakMgy);
    public string DifferenceText => DifferencePercent is { } d ? d.ToString("+0.#;-0.#;0", CultureInfo.CurrentCulture) + " %" : "—";

    /// <summary>"Differs from the estimate", "Outlier for its thickness", both, or "No estimate" when the unit has no output or HVL.</summary>
    public string FlagText => Estimate is null && Exam.HeaderAgdMgy is null ? "No dose"
        : string.Join("; ", new[]
        {
            Differs ? "Header differs from the estimate" + (Estimate?.AssumesFiftyPercentGlandularity == true ? $" ({BreastDoseEstimate.GlandularityAssumed})" : string.Empty) : null,
            Outlier ? OutlierNote ?? "Outlier for its thickness" : null
        }.OfType<string>()) is { Length: > 0 } t ? t
        : Estimate is null ? NoEstimateReason is { } why ? "No estimate: " + why : "No estimate (output or HVL missing)"
        : Estimate.AssumesFiftyPercentGlandularity ? "Agrees (" + BreastDoseEstimate.GlandularityAssumed + ")" : "Agrees";

    public string FlagClass => Differs || Outlier ? "Fail" : Estimate is null ? "Neutral" : "Pass";
}

/// <summary>
/// The cross-check of mammography exams (B5.17, pure): the header dose against the Dance estimate (flagged when they differ by more
/// than a threshold) and each exam against the site's spread for its thickness band and mode (Tukey fences). The 3 mGy limit of the
/// MQSA phantom test is not a per-patient limit and is not used here.
/// </summary>
public static class BreastDoseReview
{
    public const double DefaultThresholdPercent = 25;

    /// <summary>The width of a thickness band for the spread, mm.</summary>
    public const double BandMm = 10;

    /// <summary>A band needs this many exposures with a dose before its spread is used.</summary>
    public const int MinimumPerBand = 8;

    public static IReadOnlyList<BreastExamReview> Review(IEnumerable<MammoExam> exams, Func<int, BreastUnitInputs> unitInputs, BreastDoseFactors factors,
        double thresholdPercent = DefaultThresholdPercent)
    {
        var list = exams.ToList();
        var inputs = list.Select(e => e.UnitId).Distinct().ToDictionary(u => u, unitInputs);
        var estimates = list.Select(e => BreastDoseModel.Estimate(e, inputs[e.UnitId], factors)).ToList();
        double? Dose(int i) => list[i].HeaderAgdMgy ?? estimates[i]?.AgdMgy;
        var fences = list.Select((e, i) => (Exam: e, Index: i, Dose: Dose(i)))
            .Where(x => x.Exam.ThicknessMm is > 0 && x.Dose is > 0)
            .GroupBy(x => (x.Exam.IsTomo, Band: (int)Math.Floor(x.Exam.ThicknessMm!.Value / BandMm)))
            .Where(g => g.Count() >= MinimumPerBand)
            .ToDictionary(g => g.Key, g =>
            {
                var values = g.Select(x => x.Dose!.Value).ToList();
                var q1 = DoseMonitoringStats.Percentile(values, 25)!.Value;
                var q3 = DoseMonitoringStats.Percentile(values, 75)!.Value;
                return (Low: q1 - 1.5 * (q3 - q1), High: q3 + 1.5 * (q3 - q1), Median: DoseMonitoringStats.Percentile(values, 50)!.Value);
            });
        var rows = new List<BreastExamReview>();
        for (var i = 0; i < list.Count; i++)
        {
            var e = list[i];
            var est = estimates[i];
            double? diff = e.HeaderAgdMgy is > 0 && est is { AgdMgy: > 0 } ? (e.HeaderAgdMgy.Value - est.AgdMgy) / est.AgdMgy * 100 : null;
            var outlier = false;
            string? note = null;
            if (e.ThicknessMm is > 0 && Dose(i) is { } dose && fences.TryGetValue((e.IsTomo, (int)Math.Floor(e.ThicknessMm.Value / BandMm)), out var f) && (dose > f.High || dose < f.Low))
            {
                outlier = true;
                note = $"Outlier for {(int)Math.Floor(e.ThicknessMm.Value / BandMm) * BandMm:0}–{((int)Math.Floor(e.ThicknessMm.Value / BandMm) + 1) * BandMm:0} mm (median {DoseMonitoringStats.Format(f.Median)} mGy)";
            }
            rows.Add(new BreastExamReview(e, est, diff, diff is { } d && Math.Abs(d) > thresholdPercent, outlier, note,
                est is null ? BreastDoseModel.TargetFilterMismatch(e, inputs[e.UnitId]) : null));
        }

        return rows;
    }

    public static readonly IReadOnlyList<string> CsvHeaders = new[]
    {
        "Date", "View", "Mode", "Thickness (mm)", "kVp", "Target/filter", "Header AGD (mGy)", "Dance estimate (mGy)", "Difference (%)", "ESAK (mGy)", "Flag"
    };

    public static IEnumerable<IEnumerable<string?>> CsvRows(IEnumerable<BreastExamReview> rows)
    {
        static string? N(double? v) => v?.ToString("0.###", CultureInfo.InvariantCulture);
        foreach (var r in rows)
            yield return new[]
            {
                r.DateText, r.ViewText, r.Exam.ModeText, N(r.Exam.ThicknessMm), N(r.Exam.Kvp), r.Exam.TargetFilterText, N(r.Exam.HeaderAgdMgy), N(r.Estimate?.AgdMgy),
                N(r.DifferencePercent), N(r.Exam.EsakMgy), r.FlagText
            };
    }
}
