using System.Text.Json;
using Olympus.Simulation.Physics.Ct.ReconKernels;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.7d2 (explicit, physics tier): older Siemens kernel names (VA40 scheme, e.g. B30f) through the mapping in
/// <c>siemens-style.json</c>. Their nominal ρ10 (Siemens' table ρ50 × the shape's MTF10/MTF50 ratio) inside their VA40 description bands
/// (pure; B60, mapped by measurement to Br56, is reported only); their reached ρ10 (the calibration's wire on <c>generic-ct-64@1</c>, Realistic) within 10 % of the DKFZ MTF10 for B30f, B40f
/// and B50f (independent) and B60f (a replay: B60 was mapped by that measurement); the B20, B40 and H40 noise SD ratios reported against VA40's σ bands (not asserted: the bands are "rough ratios").
/// </summary>
public partial class SiemensKernelRealismPhysicsTests
{
    /// <summary>The noise-ratio exposure (VA40's σ is "for a fixed dose equivalent"): 120 kV, 200 mAs, 5 mm.</summary>
    private const double OlderNoiseKv = 120.0, OlderNoiseMAs = 200.0, OlderNoiseSliceMm = 5.0;

    [Fact(Explicit = true)]
    public void Older_kernels_nominal_rho10_lie_inside_their_va40_bands()
    {
        using JsonDocument targets = OlderKernelMappingTests.Targets();
        Dictionary<string, (double Lo, double Hi)> bands = OlderKernelMappingTests.Va40Rho10Bands(targets);
        var failures = new List<string>();
        Report("== Older kernels: nominal rho10 (table rho50 x the shape's MTF10/MTF50) against VA40's bands ==");
        foreach ((string older, (double lo, double hi)) in bands)
        {
            KernelName k = KernelName.Of(older);
            double r = OlderKernelMappingTests.NominalRho10(k);
            if (OlderKernelMappingTests.MeasurementPicked.ContainsKey(older))
            {
                // Mapped by measurement (the DKFZ MTF10 check below), not by the band-centre rule: the nominal ρ10 is reported only.
                Report($"  {older} -> {k.ShortName} (mapped by measurement, DKFZ MTF10; reported): nominal rho10 {F(r)} lp/cm, band {lo}-{hi}");
                continue;
            }
            bool ok = r >= lo && r <= hi;
            Report($"  {older} -> {k.ShortName}: nominal rho10 {F(r)} lp/cm, band {lo}-{hi} {(ok ? "PASS" : "FAIL")}");
            if (!ok) failures.Add($"{older}: {F(r)} outside {lo}-{hi}");
        }
        foreach (JsonElement e in targets.RootElement.GetProperty("va40").GetProperty("twins").EnumerateArray())
        {
            string older = e.GetProperty("older").GetString()!, twin = e.GetProperty("twin").GetString()!;
            KernelName k = KernelName.Of(older);
            (double lo, double hi) = bands[twin];
            Report($"  {older} -> {k.ShortName} (twin {twin}'s index; reported): nominal rho10 {F(OlderKernelMappingTests.NominalRho10(k))} lp/cm, {twin}'s band {lo}-{hi}");
        }
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    [Theory(Explicit = true)]
    [InlineData("B30f")]
    [InlineData("B40f")]
    [InlineData("B50f")]
    public void Older_kernels_reached_rho10_is_within_10_percent_of_the_dkfz_mtf10(string older) => CheckDkfzMtf10(older);

    /// <summary>
    /// Replay, not validation: B60 was mapped to Br56 by this very measurement (the Br index whose reached ρ10 lies closest to the DKFZ MTF10),
    /// so this guards the mapping against drift only.
    /// </summary>
    [Fact(Explicit = true)]
    public void B60_reached_rho10_replays_the_dkfz_mtf10_it_was_mapped_by() => CheckDkfzMtf10("B60f");

    private static void CheckDkfzMtf10(string older)
    {
        using JsonDocument targets = OlderKernelMappingTests.Targets();
        JsonElement dkfz = targets.RootElement.GetProperty("dkfzMtf10");
        double tol = dkfz.GetProperty("relativeTolerance").GetDouble();
        double mtf10 = dkfz.GetProperty("kernels").EnumerateArray().Single(e => e.GetProperty("older").GetString() == older).GetProperty("mtf10LpPerCm").GetDouble();
        (KernelCalibration c, double edge50, double edge10) = Measured(older, RealisticSystem());
        bool ok = Within(c.WireRho10LpPerCm, mtf10, tol);
        Report($"== {older} -> {c.Kernel.Kernel.ShortName}: reached rho10 (wire) {F(c.WireRho10LpPerCm)} vs DKFZ MTF10 {mtf10} ({Pct(c.WireRho10LpPerCm / mtf10)}, tol ±{F(100 * tol, "0")} %) {(ok ? "PASS" : "FAIL")}; "
            + $"target rho10 {F(c.TargetRho10LpPerCm)}, projected edge {F(edge50)}/{F(edge10)}; {KernelCalibrator.Describe(c)}");
        Assert.True(ok, $"{older} -> {c.Kernel.Kernel.ShortName}: reached rho10 {F(c.WireRho10LpPerCm)} vs DKFZ {mtf10} ({Pct(c.WireRho10LpPerCm / mtf10)})");
    }

    [Fact(Explicit = true)]
    public void Older_kernel_noise_ratios_are_reported_against_va40_sigma_bands()
    {
        using JsonDocument targets = OlderKernelMappingTests.Targets();
        JsonElement va40 = targets.RootElement.GetProperty("va40");
        var sigma = va40.GetProperty("categories").EnumerateArray().ToDictionary(c => c.GetProperty("category").GetString()!, c => Pair(c.GetProperty("sigmaHu")));
        var category = va40.GetProperty("olderKernels").EnumerateArray().ToDictionary(o => o.GetProperty("older").GetString()!, o => o.GetProperty("category").GetString()!);
        var pairs = va40.GetProperty("noiseRatios").EnumerateArray().Select(p => (Older: p.GetProperty("older").GetString()!, Reference: p.GetProperty("reference").GetString()!)).ToList();
        string[] names = pairs.SelectMany(p => new[] { p.Older, p.Reference }).Distinct().Select(n => n + "f").ToArray();
        Dictionary<string, double> sd = NoiseSd(OlderNoiseKv, OlderNoiseMAs, OlderNoiseSliceMm, names);
        Report($"== Older kernels' noise SD ratios (ACR module 3 centre r {NoiseRoiRadiusMm} mm, {F(OlderNoiseKv, "0")} kV, {F(OlderNoiseMAs, "0")} mAs, {F(OlderNoiseSliceMm, "0")} mm, Realistic, scatter off; reported) ==");
        Report("  SD " + string.Join(", ", names.Select(n => $"{n} ({KernelName.Of(n).ShortName}) {F(sd[n], "0.00")} HU")));
        foreach ((string older, string reference) in pairs)
        {
            (double lo, double hi) = sigma[category[older]];
            (double rlo, double rhi) = sigma[category[reference]];
            double ratio = sd[older + "f"] / sd[reference + "f"], bandLo = lo / rhi, bandHi = hi / rlo;
            Report($"  {older}/{reference} {F(ratio)}; VA40 sigma {lo}-{hi} over {rlo}-{rhi} gives {F(bandLo)}-{F(bandHi)} {(ratio >= bandLo && ratio <= bandHi ? "inside" : "outside")}");
            Assert.True(double.IsFinite(ratio) && ratio > 0, $"{older}/{reference}: {ratio}");
        }
    }
}
