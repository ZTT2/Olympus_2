using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services;

/// <summary>Inputs for one barrier of a CT design (NCRP 147 DLP method).</summary>
public readonly record struct CtBarrierInputs(
    double? HeadProceduresPerWeek,
    double? BodyProceduresPerWeek,
    double? HeadDlp,
    double? BodyDlp,
    double? ContrastRepeatPercent,
    int? Kvp,
    string? Material,
    double? Distance,
    double? Occupancy,
    double? DesignGoal,
    bool IsPrimary = false,
    IReadOnlyList<SourceShare>? Sources = null);

/// <summary>
/// NCRP 147 CT shielding (DLP method). The weekly secondary kerma at 1 m,
///
///   K¹_wk = (1 + f) · (N_head · κ_head · DLP_head + N_body · 1.2 · κ_body · DLP_body),
///
/// is spread over the included isocentres by share and inverse square, K(0) = Σ sᵢ · K¹_wk / dᵢ²;
/// then B = P / (T · K(0)) and the thickness comes from the CT-scatter Archer fit (lead, concrete). Other
/// materials fall back to the NCRP 147 Table A.1 primary-beam fit at the same kVp, with a warning.
/// CT barriers are secondary barriers: no use factor and no preshielding.
/// </summary>
public static class CtShieldingCalculator
{
    private readonly record struct UsedFit(double Alpha, double Beta, double Gamma, string Source, bool Fallback);

    private static UsedFit? FitFor(int kvp, string material)
    {
        if (NcrpCtData.Get(kvp, material) is { } ct)
            return new UsedFit(ct.Alpha, ct.Beta, ct.Gamma, $"{NcrpCtData.Citation}, {kvp} kVp", false);
        if (NcrpTableA1.Get(kvp, material) is { } a1)
            return new UsedFit(a1.Alpha, a1.Beta, a1.Gamma, $"NCRP 147 Table A.1 primary beam, {kvp} kVp", true);
        return null;
    }

    /// <summary>Weekly secondary air kerma at 1 m from the isocentre (mGy/wk), or null when the workload is incomplete.</summary>
    public static double? WeeklyKermaAt1m(double? headN, double? bodyN, double? headDlp, double? bodyDlp, double? contrastPercent)
    {
        var head = headN is > 0 ? headN.Value : 0;
        var body = bodyN is > 0 ? bodyN.Value : 0;
        if (head <= 0 && body <= 0) return null;
        if (head > 0 && headDlp is not > 0) return null;
        if (body > 0 && bodyDlp is not > 0) return null;
        var k = head * (head > 0 ? NcrpCtData.HeadKermaPerProcedure(headDlp!.Value) : 0)
                + body * (body > 0 ? NcrpCtData.BodyKermaPerProcedure(bodyDlp!.Value) : 0);
        return k * NcrpCtData.ContrastFactor(contrastPercent);
    }

    public static BarrierResult Calculate(CtBarrierInputs i)
    {
        var steps = new List<string>();
        BarrierResult Fail(string problem) => new(null, null, null, null, 0, problem, problem);

        var head = i.HeadProceduresPerWeek is > 0 ? i.HeadProceduresPerWeek.Value : 0;
        var body = i.BodyProceduresPerWeek is > 0 ? i.BodyProceduresPerWeek.Value : 0;
        if (head <= 0 && body <= 0)
            return Fail("Enter head or body procedures per week");
        if (head > 0 && i.HeadDlp is not > 0)
            return Fail("Enter the head DLP per procedure");
        if (body > 0 && i.BodyDlp is not > 0)
            return Fail("Enter the body DLP per procedure");
        if (i.Kvp is not { } kvp || Array.IndexOf(NcrpCtData.KvpValues, kvp) < 0)
            return Fail("Select the CT kVp (120 or 140)");
        if (i.Occupancy is not > 0)
            return Fail("Enter the occupancy factor T");
        if (i.DesignGoal is not > 0)
            return Fail("Enter the design goal P");
        if (string.IsNullOrWhiteSpace(i.Material) || !ShieldingOptions.CalculationMaterials.Contains(i.Material, ShieldingMaterials.Comparer))
            return Fail($"No transmission data for material '{i.Material}'");

        var shares = i.Sources is { Count: > 0 } s ? s : null;
        if (shares is null && i.Distance is not > 0)
            return Fail("Enter the distance d");
        if (shares is not null && shares.Any(x => x.Distance <= 0))
            return Fail($"{shares.First(x => x.Distance <= 0).Label}: the source is on the barrier");

        var fit = FitFor(kvp, i.Material!);
        if (fit is null)
            return Fail($"No {kvp} kVp transmission data for {i.Material}");

        // ---- Weekly kerma at 1 m
        var factor = NcrpCtData.ContrastFactor(i.ContrastRepeatPercent);
        var k1Week = 0.0;
        if (head > 0)
        {
            var kh = NcrpCtData.HeadKermaPerProcedure(i.HeadDlp!.Value);
            k1Week += head * kh;
            steps.Add($"K¹sec(head) = κ_head·DLP = 9×10⁻⁵ cm⁻¹ × {i.HeadDlp:0.#} mGy·cm = {kh:0.####} mGy/procedure");
        }

        if (body > 0)
        {
            var kb = NcrpCtData.BodyKermaPerProcedure(i.BodyDlp!.Value);
            k1Week += body * kb;
            steps.Add($"K¹sec(body) = 1.2·κ_body·DLP = 1.2 × 3×10⁻⁴ cm⁻¹ × {i.BodyDlp:0.#} mGy·cm = {kb:0.####} mGy/procedure");
        }

        k1Week *= factor;
        steps.Add($"K¹ per week at 1 m = ({head:0.#} head + {body:0.#} body procedures) × contrast allowance {factor:0.##} = {k1Week:G4} mGy/wk");

        // ---- Unshielded kerma at the occupied point
        double k0;
        if (shares is null)
        {
            var d = i.Distance!.Value;
            k0 = k1Week / (d * d);
            steps.Add($"K(0) = K¹/d² = {k1Week:G4}/{d:0.##}² = {k0:G4} mGy/wk");
        }
        else
        {
            k0 = 0;
            steps.Add(shares.Count == 1 ? "Isocentre:" : $"{shares.Count} isocentres combined: K(0) = Σ sᵢ·K¹/dᵢ²");
            foreach (var x in shares)
            {
                var part = x.Fraction * k1Week / (x.Distance * x.Distance);
                k0 += part;
                steps.Add($"  {x.Label}: share {x.Fraction:0.###}, d = {x.Distance:0.##} m → {part:G4} mGy/wk");
            }

            steps.Add($"K(0) total = {k0:G4} mGy/wk");
        }

        var b = i.DesignGoal!.Value / (i.Occupancy!.Value * k0);
        steps.Add($"B = P/(T·K(0)) = {i.DesignGoal:0.###}/({i.Occupancy:0.###}·{k0:G4}) = {b:0.###E+0}");

        var f = fit.Value;
        var x0 = ArcherCalculator.Thickness(b, f.Alpha, f.Beta, f.Gamma);
        steps.Add($"x = {x0:0.##} mm {i.Material} ({f.Source}: α={f.Alpha}, β={f.Beta}, γ={f.Gamma})");
        if (b >= 1) steps.Add("B ≥ 1: no shielding required");

        double? leadEq = null;
        if (ShieldingMaterials.IsLead(i.Material))
            leadEq = x0;
        else if (FitFor(kvp, ShieldingMaterials.Lead) is { } lf)
        {
            leadEq = ArcherCalculator.Thickness(b, lf.Alpha, lf.Beta, lf.Gamma);
            steps.Add($"Lead equivalent: {leadEq:0.##} mm Pb");
        }

        var warnings = new List<string>();
        if (f.Fallback)
            warnings.Add($"NCRP 147 has no CT-scatter fit for {i.Material}; the Table A.1 primary-beam fit at {kvp} kVp was used and may underestimate the thickness needed.");
        if (i.IsPrimary)
            warnings.Add("CT barriers are calculated as secondary barriers (NCRP 147 §5.6); the primary setting is ignored.");
        var warning = warnings.Count == 0 ? null : string.Join(" ", warnings);
        if (warning is not null) steps.Add("Note: " + warning);

        return new BarrierResult(Math.Max(0, x0), leadEq, b, k0, 0, null, string.Join(Environment.NewLine, steps), warning);
    }
}
