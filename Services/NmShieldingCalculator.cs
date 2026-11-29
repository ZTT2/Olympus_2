using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services;

/// <summary>Inputs for one barrier of a nuclear medicine design (AAPM TG-108 method).</summary>
/// <param name="DesignGoal">P in mSv/week.</param>
/// <param name="HourlyCheck">Also hold the barrier to 0.02 mSv in any one hour (applied to uncontrolled areas, P &lt; 0.1 mSv/wk).</param>
public readonly record struct NmBarrierInputs(
    IReadOnlyList<NmSourceInput> Sources,
    string? Material,
    double? Occupancy,
    double? DesignGoal,
    bool HourlyCheck = true);

/// <summary>
/// Nuclear medicine and PET shielding by the AAPM TG-108 method, for any nuclide in the radionuclide data.
/// For each source location i (a patient or a vial):
///
///   Dᵢ = Nᵢ · A₀ · F · f_body · v · Γ · t · R_t / dᵢ²      µSv/week at the occupied point, unshielded
///   F   = e^(−λ·t_delay)                                   decay before arriving
///   R_t = 1.443 · (T½ / t) · (1 − e^(−0.693·t/T½))         decay during the time t at the location
///   f_body = body transmission (TG-108: 0.64 for F-18 patients; 1 for vials), v = 0.85 if the patient voids
///
/// Each location is attenuated by its own nuclide's transmission curve, so the thickness is solved
/// numerically from T · Σ Dᵢ · Bᵢ(x) = P. With the hourly check, the worst (first) hour at each location
/// Hᵢ = A₀ · F · f_body · v · Γ · t₁ · R_t₁ / dᵢ² (t₁ = min(t, 1 h)) must also satisfy Σ Hᵢ · Bᵢ(x) ≤ 20 µSv;
/// the larger thickness governs.
/// </summary>
public static class NmShieldingCalculator
{
    public const double HourlyLimitMicroSv = 20;   // 0.02 mSv in any one hour
    public const double VoidingFactor = 0.85;

    /// <summary>TG-108 reduction factor R_t for decay during <paramref name="hours"/>.</summary>
    public static double ReductionFactor(double halfLifeHours, double hours) =>
        hours <= 0 ? 1 : 1.443 * halfLifeHours / hours * (1 - Math.Exp(-0.693 * hours / halfLifeHours));

    private sealed record Term(NmSourceInput Source, Radionuclide Nuclide, double Weekly, double Hourly);

    public static BarrierResult Calculate(NmBarrierInputs i)
    {
        BarrierResult Fail(string problem) => new(null, null, null, null, 0, problem, problem);

        // A radionuclide-data.json that can't be parsed at all blocks every NM calculation until it is fixed or removed (A14-22, Q13).
        if (RadionuclideDataService.BlockedMessage is { } blocked)
            return Fail(blocked);
        if (i.Sources is not { Count: > 0 })
            return Fail("Place a nuclear medicine source location on the floorplan");
        if (i.Occupancy is not > 0)
            return Fail("Enter the occupancy factor T");
        if (i.DesignGoal is not > 0)
            return Fail("Enter the design goal P");
        if (string.IsNullOrWhiteSpace(i.Material) || !ShieldingOptions.CalculationMaterials.Contains(i.Material, ShieldingMaterials.Comparer))
            return Fail($"No transmission data for material '{i.Material}'");

        var steps = new List<string>();
        var terms = new List<Term>();
        var notes = new List<string>();
        foreach (var s in i.Sources)
        {
            if (string.IsNullOrWhiteSpace(s.Nuclide))
                return Fail($"{s.Label}: choose a nuclide");
            if (RadionuclideDataService.Get(s.Nuclide) is not { } n)
                return Fail($"{s.Label}: no data for {s.Nuclide}");
            if (n.DoseRateConstant is not { } gamma)
                return Fail($"{s.Label}: no dose rate constant for {n.Name}");
            if (s.ActivityMBq <= 0)
                return Fail($"{s.Label}: enter the activity per patient");
            if (s.PatientsPerWeek <= 0)
                return Fail($"{s.Label}: enter the patients per week");
            if (s.HoursAtLocation <= 0)
                return Fail($"{s.Label}: enter the time at the location");
            if (s.DelayHours < 0)
                return Fail($"{s.Label}: the delay can't be negative");
            if (!n.HasData(i.Material))
                return Fail($"{s.Label}: no {i.Material} transmission data for {n.Name}");

            var f = n.DecayFactor(s.DelayHours);
            var body = s.IsVial ? 1 : s.BodyTransmission is > 0 and <= 1 ? s.BodyTransmission.Value : n.DefaultBodyTransmission;
            var v = s.VoidsBeforeArriving && !s.IsVial ? VoidingFactor : 1;
            var rt = ReductionFactor(n.HalfLifeHours, s.HoursAtLocation);
            var d2 = s.Distance * s.Distance;
            var perPatient = s.ActivityMBq * f * body * v * gamma * s.HoursAtLocation * rt / d2;
            var weekly = s.PatientsPerWeek * perPatient;
            var t1 = Math.Min(s.HoursAtLocation, 1);
            var hourly = s.ActivityMBq * f * body * v * gamma * t1 * ReductionFactor(n.HalfLifeHours, t1) / d2;
            terms.Add(new Term(s, n, weekly, hourly));

            steps.Add($"{s.Label}: {n.Name}, {s.PatientsPerWeek:0.#}/wk × {s.ActivityMBq:0.#} MBq, F = {f:0.###} ({s.DelayHours:0.##} h delay), " +
                      $"{(s.IsVial ? "vial" : $"body {body:0.##}")}{(v < 1 ? ", voided × 0.85" : "")}, Γ = {gamma:0.####}, " +
                      $"t = {s.HoursAtLocation:0.##} h, R_t = {rt:0.###}, d = {s.Distance:0.##} m → {weekly / 1000:G4} mSv/wk");
            if (n.DoseRateFromAirKerma && !notes.Any(x => x.Contains(n.Name)))
                notes.Add($"{n.Name}: no tabulated effective dose rate constant; the air-kerma rate constant was used as dose (1 µGy ≈ 1 µSv).");
        }

        var p = i.DesignGoal.Value * 1000;   // µSv/wk
        var t = i.Occupancy.Value;
        var weeklyTotal = terms.Sum(x => x.Weekly);
        steps.Add($"Unshielded dose = {weeklyTotal / 1000:G4} mSv/wk; goal P/T = {i.DesignGoal:0.###}/{t:0.###} mSv/wk");

        double Weekly(string material, double x) => t * terms.Sum(z => z.Weekly * z.Nuclide.Transmission(material, x)!.Value);
        double Hourly(string material, double x) => terms.Sum(z => z.Hourly * z.Nuclide.Transmission(material, x)!.Value);

        var xWeek = Solve(x => Weekly(i.Material!, x), p);
        if (xWeek is null)
            return Fail($"No practical thickness of {i.Material} meets the weekly goal");

        var hourlyApplies = i.HourlyCheck && i.DesignGoal.Value < 0.1;
        double? xHour = null;
        if (hourlyApplies)
        {
            steps.Add($"Worst hour, unshielded = {terms.Sum(z => z.Hourly):G4} µSv (limit 20 µSv in any hour)");
            xHour = Solve(x => Hourly(i.Material!, x), HourlyLimitMicroSv);
            if (xHour is null)
                return Fail($"No practical thickness of {i.Material} meets 0.02 mSv in any hour");
        }

        var hourGoverns = xHour > xWeek;
        var required = hourGoverns ? xHour!.Value : xWeek.Value;
        steps.Add($"x (weekly) = {xWeek:0.##} mm {i.Material}" + (xHour is { } xh ? $"; x (any hour) = {xh:0.##} mm" : ""));
        if (hourGoverns) steps.Add("The 0.02 mSv-in-any-hour limit governs.");
        if (required <= 0) steps.Add("No shielding required");

        var sources = string.Join("; ", terms.Select(z => z.Nuclide.DataSource(i.Material)).Distinct());
        steps.Add($"Transmission: {sources}");

        double? leadEq = null;
        if (ShieldingMaterials.IsLead(i.Material))
            leadEq = required;
        else if (terms.All(z => z.Nuclide.HasData(ShieldingMaterials.Lead)))
        {
            var pbWeek = Solve(x => Weekly(ShieldingMaterials.Lead, x), p) ?? 0;
            var pbHour = hourlyApplies ? Solve(x => Hourly(ShieldingMaterials.Lead, x), HourlyLimitMicroSv) ?? 0 : 0;
            leadEq = Math.Max(pbWeek, pbHour);
            steps.Add($"Lead equivalent: {leadEq:0.##} mm Pb");
        }

        var warning = notes.Count == 0 ? null : string.Join(" ", notes);
        if (warning is not null) steps.Add("Note: " + warning);
        var b = p / (t * weeklyTotal);
        return new BarrierResult(required, leadEq, b, weeklyTotal / 1000, 0, null, string.Join(Environment.NewLine, steps), warning);
    }

    /// <summary>Smallest x ≥ 0 (mm) with dose(x) ≤ goal, by bisection; null when even 2 m of material isn't enough.</summary>
    internal static double? Solve(Func<double, double> dose, double goal)
    {
        if (dose(0) <= goal) return 0;
        double lo = 0, hi = 1;
        while (dose(hi) > goal)
        {
            lo = hi;
            hi *= 2;
            if (hi > 2048) return null;
        }

        for (var k = 0; k < 200 && hi - lo > 1e-9; k++)
        {
            var mid = (lo + hi) / 2;
            if (dose(mid) > goal) lo = mid; else hi = mid;
        }

        return hi;
    }
}
