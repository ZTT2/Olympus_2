using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Raster;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Phase 3 "Verified when" (explicit): the ACR phantom projected monoenergetically at 70 keV (1000 views, 3 × 3 sub-rays), FBP onto
/// 512² over 250 mm (Standard kernel), HU-calibrated on the water cylinder with the same settings; every insert within ±1 HU of
/// 1000·(μ − μ_w)/(μ_w − μ_air), the definition the calibration implements (it differs from 1000·(μ − μ_w)/μ_w by ≤ 1.2 HU at ±1000 HU,
/// see <see cref="HuCalibration"/>). Results to %TEMP%/olympus-fbp-acr-report.txt.
/// </summary>
public class FbpPhysicsTests
{
    private const double Kev = 70.0;
    private const double InsertRoiMm = 6.0;

    [Fact(Explicit = true)]
    public void Acr_inserts_reconstruct_to_their_monoenergetic_hu()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        FanBeamGeometry g = UnitGeometry(1000);
        var options = new ProjectorOptions { DetectorSubRays = 3, FocalSpotSubRays = 3 };
        ProjectorSpectrum mono = ProjectorSpectrum.Monoenergetic(Kev, g.Channels);
        var grid = ReconstructionGrid.ForFieldOfView(512, Fbp.DefaultFieldOfViewMm);
        float[] Recon(string key) => Fbp.ReconstructMu(
            new AnalyticProjector(CompiledPhantom.Compile(BuiltInDefinitions.Phantoms.Get(key), PhantomPlacement.Default), PhantomMaterialLibrary.BuiltIn, g, mono, options)
                .Project([0.0], ct), g, FbpKernel.Standard, grid, cancellationToken: ct);
        HuCalibration cal = HuCalibration.Measure(Recon("water-200@1"), grid);
        float[] acr = Recon("acr-ct-464@1");
        double Mu(string key) => MaterialMixing.LinearAttenuationPerCm(PhantomMaterialLibrary.BuiltIn.Resolve(key), Kev);
        double muW = Mu("water"), muAir = Mu("air-dry");
        // Insert centres in the scanner frame: HFS maps phantom (x, y) to (x, −y).
        (string Name, string Material, double X, double Y)[] inserts =
        [
            ("polyethylene", "ldpe", -44.3, -44.3), ("bone", "acr-bone-mimic", 44.3, -44.3), ("acrylic", "pmma", -44.3, 44.3),
            ("air", "air-dry", 44.3, 44.3), ("water", "solid-water-ct", -62.649661, 0.0),
        ];
        var lines = new List<string> { FormattableString.Invariant($"Water calibration: water {cal.WaterPerMm:E5}/mm (mu_w - mu_air = {(muW - muAir) / 10:E5}), air {cal.AirPerMm:E3}/mm") };
        var failures = new List<string>();
        foreach ((string name, string material, double x, double y) in inserts)
        {
            double hu = cal.ToHu(RoiMean(acr, grid, x, y, InsertRoiMm));
            double expected = 1000.0 * (Mu(material) - muW) / (muW - muAir);
            string line = FormattableString.Invariant($"{name}: {hu:F2} HU, expected {expected:F2} HU, diff {hu - expected:F2}");
            lines.Add(line);
            if (Math.Abs(hu - expected) > 1.0) failures.Add(line);
        }
        File.WriteAllLines(Path.Combine(Path.GetTempPath(), "olympus-fbp-acr-report.txt"), lines);
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }
}
