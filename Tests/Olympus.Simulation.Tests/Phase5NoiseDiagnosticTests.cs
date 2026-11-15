using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Pipeline;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Diagnostic (explicit, no assertion) of the noise ratio SD(80 kV)/SD(120 kV) of the Realistic recipe (Phase 5 item 5): the module-3
/// centre ROI (400 mm², z = 80) at 110 mAs, 5 mm, Standard, for variants that switch one physics effect at a time (scatter off, Monte
/// Carlo scatter without the correction, the full recipe, electronic noise off, the pre-retune 6/30 mm body bowtie), each as the pixel SD
/// of the noisy image and of its difference from its noise-free twin; plus the line-integral prediction from the detector's quanta at
/// the centre channel (sqrt(N·q) at 120 over 80 kV) and the HU scale (μ_water − μ_air) of each kV. Appends to the Phase 5 report.
/// </summary>
public partial class Phase5ValidationPhysicsTests
{
    [Fact(Explicit = true)]
    public void Noise_ratio_diagnostics()
    {
        double roi = Math.Sqrt(400.0 / Math.PI);
        double[] slices = [80.0];
        CtUnitParameters ct = CtTestHelpers.Unit.Ct!;
        SimulatedUnitDefinition oldBowtie = CtTestHelpers.Unit with
        {
            Ct = ct with { Bowties = ct.Bowties.Select(b => b.Name == "body" ? b with { CentreThicknessMm = 6.0, MaxThicknessMm = 30.0 } : b).ToList() },
        };
        SimulationRecipe off = SimulationRecipe.Realistic with { Scatter = ScatterModel.Off };
        var variants = new (string Name, SimulationRecipe Recipe, SimulatedUnitDefinition Unit, EnergyIntegratingDetector Detector)[]
        {
            ("scatter off", off, CtTestHelpers.Unit, EnergyIntegratingDetector.GenericGos),
            ("scatter off, electronic noise off", off, CtTestHelpers.Unit, EnergyIntegratingDetector.GenericGos with { ElectronicNoiseSigmaCounts = 0 }),
            ("scatter off, pre-retune bowtie 6/30 mm", off, oldBowtie, EnergyIntegratingDetector.GenericGos),
            ("MC scatter, correction off", SimulationRecipe.Realistic with { ScatterCorrection = new ScatterCorrectionOptions { Enabled = false } },
                CtTestHelpers.Unit, EnergyIntegratingDetector.GenericGos),
            ("Realistic (MC + correction)", SimulationRecipe.Realistic, CtTestHelpers.Unit, EnergyIntegratingDetector.GenericGos),
        };
        Log("== Noise ratio diagnostics (module 3 centre 400 mm², z = 80, 110 mAs, 5 mm, Standard) ==");
        foreach (var (name, recipe, unit, detector) in variants)
        {
            var sd = new Dictionary<double, (double Noisy, double Pure, double Scale, double PredictedP)>();
            foreach (double kv in new[] { 80.0, 120.0 })
            {
                CtAcquisitionRequest noisyRequest = Request(kv, slices, recipe, UserMAs) with { Unit = unit, Detector = detector };
                CtAcquisitionResult noisy = Shared.Run(noisyRequest, null, TestContext.Current.CancellationToken);
                CtAcquisitionResult clean = Shared.Run(noisyRequest with { Recipe = recipe with { QuantumNoise = false } }, null, TestContext.Current.CancellationToken);
                // line-integral noise at the centre channel of view 0: Var(p) = 1 / (N_incident · mAs · slice · q(p))
                CtBeam beam = CtBeam.ForUnit(unit, kv, "body");
                FanBeamGeometry g = FanBeamGeometry.FromUnit(unit);
                var quanta = DetectorQuanta.Build(beam, g, detector, AntiScatterGrid.GenericCt(g.SourceToDetectorMm * g.ChannelPitchRad));
                int centre = g.Channels / 2;
                double p = clean.NoiseFreeProjections![0, 0, centre];
                double sdP = 1.0 / Math.Sqrt(quanta.IncidentPhotonsPerMasPerMm(centre) * UserMAs * PresetSliceMm * quanta.QuantaPerIncidentPhoton(centre, p));
                sd[kv] = (Roi(noisy.Volume, 80, 0, 0, roi).Sd, DifferenceSd(noisy.Volume, clean.Volume, 80, roi),
                    clean.Calibration.WaterPerMm - clean.Calibration.AirPerMm, sdP);
                Log($"  {name}, {F(kv, "F0")} kV: SD {F(sd[kv].Noisy, "F2")} HU (pure noise {F(sd[kv].Pure, "F2")}), centre-channel p {F(p, "F3")}, SD(p) {F(1e3 * sdP, "F3")} e-3, mu_w - mu_air {F(sd[kv].Scale, "F5")} /mm");
            }
            double predicted = sd[80].PredictedP / sd[120].PredictedP * sd[120].Scale / sd[80].Scale;
            Log($"  {name}: SD(80)/SD(120) image {F(sd[80].Noisy / sd[120].Noisy, "F3")}, pure noise {F(sd[80].Pure / sd[120].Pure, "F3")}, centre-ray prediction {F(predicted, "F3")} (SD(p) ratio {F(sd[80].PredictedP / sd[120].PredictedP, "F3")} x HU-scale ratio {F(sd[120].Scale / sd[80].Scale, "F3")}); user 2.043");
        }
        // noise-free structure in the uniformity ROI: the bead plane (z = 80; the slice's 8 row centres miss the beads) against z = 90
        CtImageVolume reference = Run(Request(120, [80.0, 90.0], ReferenceRecipe));
        CtImageVolume realistic = Run(Request(120, [80.0, 90.0], SimulationRecipe.Realistic with { QuantumNoise = false }));
        Log($"  noise-free 120 kV, 400 mm² centre ROI pixel SD: reference z = 80 (bead plane) {F(Roi(reference, 80, 0, 0, roi).Sd, "F2")} HU, z = 90 {F(Roi(reference, 90, 0, 0, roi).Sd, "F2")} HU; "
            + $"Realistic (MC scatter + correction) z = 80 {F(Roi(realistic, 80, 0, 0, roi).Sd, "F2")} HU, z = 90 {F(Roi(realistic, 90, 0, 0, roi).Sd, "F2")} HU");
    }

    /// <summary>
    /// Diagnostic (explicit, no assertion): the noise-free structure the Monte Carlo scatter leaves in the Realistic image (module-1
    /// inserts minus the scatter-free reference at z = 0, and the pixel SD of the module-3 centre ROI at z = 90, which has no beads) for the
    /// transport defaults' stopping rule, 10⁶ and 4 × 10⁶ histories per view unsmoothed, and the Realistic recipe's stopping rule.
    /// </summary>
    [Fact(Explicit = true)]
    public void Scatter_noise_structure_diagnostics()
    {
        double roi = Math.Sqrt(400.0 / Math.PI);
        double[] slices = [0.0, 90.0];
        Dictionary<string, double> reference = InsertMeans(Run(Request(120, slices, ReferenceRecipe)), 0);
        CtScatterOptions o = SimulationRecipe.Realistic.ScatterOptions;
        Log("== Scatter noise structure (120 kV, noise off, MC + correction; insert minus reference at z = 0; ROI SD at z = 90) ==");
        foreach ((string name, CtScatterOptions options) in new[]
        {
            ("the transport default (floor 2e5, target 0.5 HU)", new CtScatterOptions()),
            ("1e6, sigma 0", o with { MinHistoriesPerView = 1_000_000, MaxHistoriesPerView = 1_000_000, FixedSigmaBins = 0.0 }),
            ("4e6, sigma 0", o with { MinHistoriesPerView = 4_000_000, MaxHistoriesPerView = 4_000_000, FixedSigmaBins = 0.0 }),
            ($"Realistic (floor 1e6, target {F(SimulationRecipe.RealisticScatterTargetHu, "F2")} HU, its stopping rule)", o),
        })
        {
            var r = Shared.Run(Request(120, slices, SimulationRecipe.Realistic with { QuantumNoise = false, ScatterOptions = options }), null, TestContext.Current.CancellationToken);
            Dictionary<string, double> hu = InsertMeans(r.Volume, 0);
            RotationScatterFingerprint f = r.Fingerprint.Scatter!.Rotations[0];
            Log($"  {name}: {string.Join(", ", hu.Select(p => $"{p.Key} {F(p.Value - reference[p.Key], "+0.0;-0.0")}"))} HU; z = 90 ROI SD {F(Roi(r.Volume, 90, 0, 0, roi).Sd, "F2")} HU; "
                + $"sigma {F(f.SigmaBinsPerView.Average(), "F2")} bins, {f.HistoriesPerView.Average():N0} histories/view, proxy {F(f.ProxyHuPerView.Max(), "F3")} HU");
        }
    }
}
