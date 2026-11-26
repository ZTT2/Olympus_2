using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;

namespace Olympus_2.Services;

/// <summary>
/// The photon energy a verification measures at: a check-source nuclide (its transmission curves from
/// <see cref="RadionuclideDataService"/>) or an x-ray beam (NCRP 147 Table A.1 at the nearest tabulated kVp).
/// Lead equivalence depends on energy, so every lead equivalent is quoted with <see cref="Label"/>.
/// </summary>
public sealed partial class VerificationEnergy
{
    private readonly Func<string?, double, double?> _transmission;
    private readonly Func<string?, double, double?> _thickness;
    private readonly Func<string?, string?> _source;

    private VerificationEnergy(string label, string? note, Func<string?, double, double?> transmission,
        Func<string?, double, double?> thickness, Func<string?, string?> source)
    {
        Label = label;
        Note = note;
        _transmission = transmission;
        _thickness = thickness;
        _source = source;
    }

    /// <summary>"Cs-137" or "100 kVp": the energy every lead equivalent is quoted at.</summary>
    public string Label { get; }

    /// <summary>Anything worth stating with the results (e.g. the kVp was rounded to the table).</summary>
    public string? Note { get; }

    /// <summary>Transmission through <paramref name="mm"/> of the material, or null when there is no data.</summary>
    public double? Transmission(string? material, double mm) => mm <= 0 ? 1 : _transmission(material, mm);

    /// <summary>Thickness of the material giving transmission <paramref name="b"/>, or null when there is no data.</summary>
    public double? Thickness(string? material, double b) => b >= 1 ? 0 : b <= 0 ? null : _thickness(material, b);

    /// <summary>Lead thickness (mm) giving transmission <paramref name="b"/>.</summary>
    public double? LeadThickness(double b) => Thickness("Lead", b);

    /// <summary>Lead equivalent (mm) of <paramref name="mm"/> of the material at this energy.</summary>
    public double? LeadEquivalentOf(string? material, double mm) =>
        IsLead(material) ? mm : Transmission(material, mm) is { } b ? LeadThickness(b) : null;

    /// <summary>Where the material's curve comes from (for reports), or null.</summary>
    public string? DataSource(string? material) => _source(material);

    public static VerificationEnergy ForNuclide(Radionuclide nuclide) =>
        new(nuclide.Name, nuclide.HasUserEnteredValues ? $"{nuclide.Name}: includes user-entered values ({RadionuclideDataService.FileName})" : null,
            nuclide.Transmission, nuclide.Thickness, nuclide.DataSource);

    /// <summary>
    /// NCRP 147 Table A.1 at the tabulated kVp nearest <paramref name="kvp"/>. The 40 and 45 kVp rows have no lead fit, so
    /// a kVp that lands on one of them uses the next row with lead data (50 kVp), never the 35 kVp molybdenum-anode row.
    /// </summary>
    public static VerificationEnergy ForKvp(int kvp)
    {
        var table = NcrpTableA1.KvpValues;
        var nearest = table.OrderBy(k => Math.Abs(k - kvp)).ThenBy(k => k).First();
        var used = NcrpTableA1.Get(nearest, "Lead") is not null
            ? nearest
            : table.Where(k => k > nearest && NcrpTableA1.Get(k, "Lead") is not null).DefaultIfEmpty(nearest).First();
        var notes = new List<string>();
        if (used != nearest)
            notes.Add($"Table A.1 has no lead fit at {nearest.ToString(CultureInfo.InvariantCulture)} kVp; NCRP 147 Table A.1 at {used.ToString(CultureInfo.InvariantCulture)} kVp is used");
        else if (used != kvp)
            notes.Add($"{kvp.ToString(CultureInfo.InvariantCulture)} kVp is not tabulated; NCRP 147 Table A.1 at {used.ToString(CultureInfo.InvariantCulture)} kVp is used");
        if (NcrpTableA1.IsMolybdenumAnode(used)) notes.Add("Table A.1 below 40 kVp is for molybdenum-anode tubes");
        notes.Add("Table A.1 fits are for broad primary beams");

        return new VerificationEnergy($"{used.ToString(CultureInfo.InvariantCulture)} kVp", string.Join("; ", notes),
            (material, mm) => NcrpTableA1.Get(used, material) is { } f ? ArcherCalculator.Transmission(mm, f.Alpha, f.Beta, f.Gamma) : null,
            (material, b) => NcrpTableA1.Get(used, material) is { } f ? ArcherCalculator.Thickness(b, f.Alpha, f.Beta, f.Gamma) : null,
            material => NcrpTableA1.Get(used, material) is null ? null : $"NCRP 147 Table A.1, {used.ToString(CultureInfo.InvariantCulture)} kVp");
    }

    private static bool IsLead(string? material) => string.Equals(material, "Lead", StringComparison.OrdinalIgnoreCase);
}

/// <summary>The outcome of one measurement point.</summary>
public sealed record PointEvaluation(
    string Result,
    string Reason,
    double? Transmission,
    double? InferredLeadEquivalent,
    double? SpecifiedLeadEquivalent,
    bool BelowDetection,
    bool? MeetsRequired,
    double? ExpectedOpenReading,
    IReadOnlyList<string> Warnings);

/// <summary>
/// Shielding verification calculation (pure; no database or UI):
///
///   net open      = open − background            net shielded = shielded − background
///   open at d_s   = net open · (d_o / d_s)²       when the open reading was taken at another distance d_o
///   B             = net shielded / open at d_s
///   inferred Pb   = lead thickness giving B at the check energy (nuclide or kVp)
///   specified Pb  = lead equivalent of the specified material and thickness at the same energy
///   Pass          when inferred Pb ≥ pass fraction (0.9) × specified Pb
///
/// A shielded reading at or below detection gives an upper bound on B and so a lower bound on the lead
/// equivalent ("≥ X mm Pb"): Pass when X meets the specification, otherwise Inconclusive. Detection: in
/// count mode with a count time, Currie's L_D = 2.71 + 4.65·√(background counts); otherwise a net shielded
/// reading ≤ 0, bounded by the background itself. Open readings are cross-checked against Γ·A(t)/d² (check
/// source) or tube output × mAs / d² (x-ray, integrated units), not for counts.
/// </summary>
public static class ShieldingVerificationCalculator
{
    // ------------------------------------------------------------------ energy and reference readings

    /// <summary>The energy the verification measures at, or null with the reason.</summary>
    public static VerificationEnergy? EnergyFor(ShieldingVerification v, out string? problem)
    {
        problem = null;
        if (v.IsXRay)
        {
            if (v.XrayKvp is { } kvp and > 0) return VerificationEnergy.ForKvp(kvp);
            problem = "Enter the beam kVp.";
            return null;
        }

        if (string.IsNullOrWhiteSpace(v.SourceNuclide))
        {
            problem = "Choose the check source's nuclide.";
            return null;
        }

        if (RadionuclideDataService.Get(v.SourceNuclide) is { } nuclide) return VerificationEnergy.ForNuclide(nuclide);
        problem = RadionuclideDataService.BlockedMessage ?? $"There is no data for {v.SourceNuclide}.";
        return null;
    }

    /// <summary>The check source's activity at the survey moment, MBq (decay-corrected from its reference moment).</summary>
    public static double? DecayCorrectedActivityMBq(ShieldingVerification v)
    {
        if (v.SourceActivityMBq is not { } a) return null;
        if (v.SourceReferenceMoment is not { } reference) return a;
        if (RadionuclideDataService.Get(v.SourceNuclide) is not { } n) return null;
        // Both times, or the old date-only calculation (no time zone, no partial-day shift).
        return v.SourceReferenceTime is not null && v.SurveyTime is not null
            ? n.ActivityAt(a, reference, v.SurveyMoment)
            : n.ActivityAtDay(a, v.SourceReferenceDate!.Value, v.Date);
    }

    /// <summary>
    /// Expected unshielded reading at <paramref name="distanceMetres"/> in the verification's reading unit:
    /// Γ·A(t)/d² for a check source (rate units), tube output × mAs/60/d² for an x-ray beam (integrated units).
    /// Null for counts or when something is missing.
    /// </summary>
    public static double? ExpectedOpenReading(ShieldingVerification v, double distanceMetres, double? tubeOutput = null)
    {
        if (distanceMetres <= 0 || ReadingUnits.IsCount(v.ReadingUnit)) return null;
        if (v.IsXRay)
        {
            if (!ReadingUnits.IsIntegrate(v.ReadingUnit) || tubeOutput is not { } output || v.XrayMas is not { } mas) return null;
            var microGray = output * (mas / 60.0) * 1000 / (distanceMetres * distanceMetres); // mGy/(mA·min) × mA·min → µGy
            return ReadingUnits.FromMicroGray(microGray, v.ReadingUnit);
        }

        if (ReadingUnits.IsIntegrate(v.ReadingUnit)) return null;
        if (RadionuclideDataService.Get(v.SourceNuclide) is not { } n || DecayCorrectedActivityMBq(v) is not { } activity) return null;
        return n.AirKermaRate(activity, distanceMetres) is { } rate ? ReadingUnits.FromMicroGray(rate, v.ReadingUnit) : null;
    }

    /// <summary>
    /// Currie detection limit L_D = 2.71 + 4.65·√B for a net count rate, in the reading unit (cpm); null outside
    /// count mode or without a count time.
    /// </summary>
    public static double? CurrieDetectionLimit(double backgroundCpm, double countTimeSeconds)
    {
        if (countTimeSeconds <= 0 || backgroundCpm < 0) return null;
        var minutes = countTimeSeconds / 60.0;
        var counts = backgroundCpm * minutes;
        return (2.71 + 4.65 * Math.Sqrt(counts)) / minutes;
    }

    // ------------------------------------------------------------------ one point

    /// <summary>
    /// One point. <paramref name="designEnergies"/> (<see cref="DesignEnergy.For"/>) convert a lead specification, and the
    /// required lead equivalent, of a non-lead barrier from the design energy to the check energy (<see cref="LeadSpecification"/>).
    /// </summary>
    public static PointEvaluation EvaluatePoint(ShieldingVerification v, ShieldingVerificationBarrier barrier,
        ShieldingVerificationPoint p, VerificationEnergy? energy, string? energyProblem = null, double? tubeOutput = null,
        IReadOnlyList<VerificationEnergy>? designEnergies = null)
    {
        var warnings = new List<string>();
        PointEvaluation Incomplete(string reason, double? b = null) =>
            new(VerificationResults.Incomplete, reason, b, null, null, false, null, null, warnings);

        if (p.OpenReading is not { } open || p.ShieldedReading is not { } shielded)
            return Incomplete("Enter the open and shielded readings.");
        if (open < 0 || shielded < 0) return Incomplete("Readings can't be negative.");

        if (v.MeterMaxReading is { } max && max > 0 && (open > max || shielded > max))
            warnings.Add("A reading is above the meter's maximum");

        if (v.IsCheckSource && ReferenceTimes.DayOnlyProblem(v.SourceNuclide, v.SourceReferenceDate, v.SourceReferenceTime, v.SurveyTime) is { } dayOnly)
            warnings.Add(dayOnly);

        var background = p.PointBackground ?? v.Background ?? 0;
        var netOpen = open - background;
        if (netOpen <= 0) return Incomplete("The open reading isn't above background.");

        // Inverse-square correction of the open reading to the shielded geometry.
        var shieldedDistance = p.ShieldedDistance;
        var openDistance = p.OpenDistance ?? shieldedDistance;
        var openAtShielded = netOpen;
        if (p.OpenDistance is { } od && od > 0)
        {
            if (shieldedDistance is not { } sd || sd <= 0)
                return Incomplete("Enter the source and detector distances to correct the open reading.");
            openAtShielded = netOpen * (od / sd) * (od / sd);
        }

        // Cross-check the open reading against the reference value.
        double? expected = null;
        if (openDistance is { } refDistance && refDistance > 0)
        {
            expected = ExpectedOpenReading(v, refDistance, tubeOutput);
            if (expected is { } e && e > 0 && v.ReferenceTolerancePercent > 0)
            {
                var difference = (netOpen - e) / e * 100;
                if (Math.Abs(difference) > v.ReferenceTolerancePercent)
                    warnings.Add($"Open reading differs from the expected {Fmt(e)} {v.ReadingUnit} by {difference.ToString("+0;-0", CultureInfo.CurrentCulture)} %");
            }
        }

        // Transmission, or an upper bound on it when the shielded reading is below detection.
        var netShielded = shielded - background;
        double? limit = null;
        if (v.DetectionMode == DetectionModes.Count && p.CountTimeSeconds is { } t && t > 0)
            limit = CurrieDetectionLimit(background, t);

        bool below;
        double b;
        if (limit is { } ld)
        {
            below = netShielded < ld;
            b = (below ? ld : netShielded) / openAtShielded;
        }
        else if (netShielded <= 0)
        {
            if (background <= 0)
                return Incomplete("The shielded reading is at background, and with no background entered the transmission can't be bounded.");
            below = true;
            b = background / openAtShielded;
        }
        else
        {
            below = false;
            b = netShielded / openAtShielded;
        }

        b = Math.Min(b, 1);

        if (energy is null) return Incomplete(energyProblem ?? "The check energy isn't known.", b);
        if (energy.LeadThickness(b) is not { } inferred)
            return Incomplete($"There is no lead transmission data at {energy.Label}.", b);

        // The specification, as a lead equivalent at the same energy (a lead specification on a non-lead barrier
        // through the wall's material at the design energy first).
        var specification = barrier.SpecifiedThickness;
        double? specifiedPb = null;
        string? specProblem = null;
        string? conversion = null;
        if (string.IsNullOrWhiteSpace(specification))
            specProblem = "The design gives no specified thickness to compare with.";
        else if (!ThicknessParser.TryParse(specification, out var mm, out var isLead, out var readProblem))
            specProblem = $"The specified thickness \"{specification}\" can't be read: {readProblem}.";
        else if (LeadSpecification.Resolve(barrier.Material, mm, isLead, designEnergies, out var conversionProblem) is not { } spec0)
            specProblem = conversionProblem;
        else if (energy.LeadEquivalentOf(spec0.Material, spec0.Millimetres) is { } pb)
        {
            specifiedPb = pb;
            conversion = spec0.Note;
        }
        else
            specProblem = $"There is no {spec0.Material ?? "material"} transmission data at {energy.Label} to convert the specification to lead.";

        // The required lead equivalent of a non-lead barrier is a value at the design energy: compared at the check energy.
        var required = barrier.RequiredLeadEquivalent is { } r0
            ? LeadSpecification.RequiredAtCheckEnergy(barrier.Material, r0, designEnergies, energy)
            : null;
        bool? meetsRequired = required is { } req
            ? inferred >= req ? true : below ? null : false
            : null;

        var inferredText = (below ? "≥ " : "") + Fmt(inferred) + " mm Pb";
        if (specifiedPb is not { } spec)
            return new PointEvaluation(VerificationResults.Incomplete, $"Inferred {inferredText} at {energy.Label}. {specProblem}",
                b, inferred, null, below, meetsRequired, expected, warnings);

        var needed = v.PassFraction * spec;
        var comparison = $"inferred {inferredText}, specified {Fmt(spec)} mm Pb at {energy.Label} (pass ≥ {Fmt(needed)})" +
                         (conversion is null ? "" : $"; {conversion}");
        string result;
        if (inferred >= needed) result = VerificationResults.Pass;
        else if (below) result = VerificationResults.Inconclusive;
        else result = VerificationResults.Fail;

        var reason = result switch
        {
            VerificationResults.Pass => "Meets the specification: " + comparison,
            VerificationResults.Inconclusive => "Below detection, and the lower bound doesn't reach the specification: " + comparison,
            _ => "Below the specification: " + comparison
        };
        return new PointEvaluation(result, reason, b, inferred, spec, below, meetsRequired, expected, warnings);
    }

    /// <summary>Copies a point's evaluation onto it (warnings are appended to the reason).</summary>
    public static void Apply(ShieldingVerificationPoint p, PointEvaluation e)
    {
        p.Result = e.Result;
        p.ResultReason = e.Warnings.Count == 0 ? e.Reason : e.Reason + " Warning: " + string.Join("; ", e.Warnings) + ".";
        p.Transmission = e.Transmission;
        p.InferredLeadEquivalent = e.InferredLeadEquivalent;
        p.SpecifiedLeadEquivalent = e.SpecifiedLeadEquivalent;
        p.BelowDetection = e.BelowDetection;
        p.MeetsRequired = e.MeetsRequired;
    }

    // ------------------------------------------------------------------ the whole verification

    /// <summary>
    /// Evaluates every point, then each barrier's sections — Thickness (the worst of its points; none = Not tested),
    /// Inspection and Void test (<see cref="ShieldingVerificationSections"/>) — and the barrier as the worst of its
    /// tested sections (any void fails it), then the verification (the worst barrier; an untested barrier or no
    /// barriers makes it Incomplete). <paramref name="design"/> supplies the tube output for the x-ray cross-check.
    /// </summary>
    public static void Evaluate(ShieldingVerification v, ShieldingDesign? design = null)
    {
        var energy = EnergyFor(v, out var problem);
        var tubeOutput = design?.TubeOutput;

        foreach (var barrier in v.Barriers)
        {
            var points = v.PointsFor(barrier).ToList();
            var designEnergies = DesignEnergy.For(design, barrier);
            foreach (var p in points)
                Apply(p, EvaluatePoint(v, barrier, p, energy, problem, tubeOutput, designEnergies));

            SectionResult thickness;
            if (points.Count == 0)
            {
                thickness = new SectionResult(VerificationResults.NotTested, "No points measured.");
            }
            else
            {
                var worst = points.OrderBy(p => VerificationResults.Rank(p.Result)).ThenBy(p => p.InferredLeadEquivalent ?? double.MaxValue).First();
                thickness = new SectionResult(worst.Result ?? VerificationResults.Incomplete,
                    points.Count == 1 ? worst.ResultReason ?? "" : $"{PointName(worst, points)}: {worst.ResultReason}");
            }

            var inspection = ShieldingVerificationSections.EvaluateInspection(barrier, v.InspectionFor(barrier));
            var voidTest = ShieldingVerificationSections.EvaluateVoidTest(v, barrier, points, v.VoidsFor(barrier).ToList(), energy, tubeOutput,
                designEnergies: designEnergies);
            barrier.ThicknessResult = thickness.Result;
            barrier.InspectionResult = inspection.Result;
            barrier.VoidThreshold = voidTest.Threshold;

            var combined = ShieldingVerificationSections.Combine(thickness, inspection, voidTest.Section);
            barrier.Result = combined.Result;
            barrier.ResultReason = combined.Reason;
        }

        foreach (var orphan in v.Points.Where(p => v.Barriers.All(b => b.BarrierKey != p.BarrierKey)))
        {
            orphan.Result = VerificationResults.Incomplete;
            orphan.ResultReason = "The point's barrier is not in this verification.";
        }

        if (v.Barriers.Count == 0)
        {
            v.Result = VerificationResults.Incomplete;
            v.ResultReason = "The design has no barriers to verify.";
            return;
        }

        var governing = v.Barriers.OrderBy(b => VerificationResults.Rank(b.Result)).First();
        var untested = v.Barriers.Count(b => b.Result == VerificationResults.NotTested);
        if (governing.Result == VerificationResults.NotTested)
        {
            v.Result = VerificationResults.Incomplete;
            v.ResultReason = untested == 1 ? $"{governing.Label} has not been tested." : $"{untested.ToString(CultureInfo.CurrentCulture)} barriers have not been tested.";
        }
        else
        {
            v.Result = governing.Result;
            v.ResultReason = governing.Result == VerificationResults.Pass
                ? $"Every barrier meets its specification at {energy?.Label}."
                : $"{governing.Label}: {governing.ResultReason}";
            if (untested > 0 && governing.Result != VerificationResults.Pass)
                v.ResultReason += $" ({untested.ToString(CultureInfo.CurrentCulture)} not tested.)";
        }
    }

    private static string PointName(ShieldingVerificationPoint p, List<ShieldingVerificationPoint> points) =>
        string.IsNullOrWhiteSpace(p.Label) ? $"Point {(points.IndexOf(p) + 1).ToString(CultureInfo.CurrentCulture)}" : p.Label!;

    private static string Fmt(double d) => d.ToString(d >= 10 ? "0.#" : "0.##", CultureInfo.CurrentCulture);
}
