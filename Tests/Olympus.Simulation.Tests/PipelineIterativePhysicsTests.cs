using System.Globalization;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Simulation.Pipeline;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.9b3 (explicit, physics tier): the iterative methods through the whole pipeline at Realistic's views and sub-rays (1000, 5 × 5;
/// no scatter, water BHC, 200 mm water cylinder, 120 kV, 200 mAs, 5 mm, Br40 on 0.7 mm pixels: 180 mm field, 256², unlimited). The
/// S3 noise SD over FBP's in the central 60 mm (two seeds, noisy minus the noise-free run) is the profile's S3 target ± 0.05; on a unit
/// with an edited detector aperture (1.2 mm, no table) the one-point water check runs, scales κ and brings S3 within ± 0.05 too. Every
/// number goes to the test output and to %TEMP%/olympus-ir-pipeline-report.txt.
/// </summary>
public class PipelineIterativePhysicsTests
{
    private const double Tolerance = 0.05, FieldMm = 180.0, RoiMm = 30.0, EditedApertureMm = 1.2;
    private static readonly ulong[] Seeds = [21, 22];
    private static readonly string ReportPath = Path.Combine(Path.GetTempPath(), "olympus-ir-pipeline-report.txt");
    private static readonly SimulationRecipe Recipe = new("Test", 256, 1000, true, 5, 5, true, true, ScatterModel.Off, true);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static void Report(string line)
    {
        TestContext.Current.TestOutputHelper?.WriteLine(line);
        File.AppendAllText(ReportPath, line + Environment.NewLine);
    }

    private static string F(double v, string format = "0.000") => v.ToString(format, CultureInfo.InvariantCulture);

    private static CtAcquisitionRequest Request(SimulatedUnitDefinition unit, ReconstructionMethod method, ulong seed, bool noise = true) => new()
    {
        Phantom = BuiltInDefinitions.Phantoms.Get(CtAcquisitionPipeline.CalibrationPhantomKeyAtVersion),
        Unit = unit,
        Kv = 120,
        MAs = 200,
        Recipe = Recipe with { Method = method, QuantumNoise = noise },
        Kernel = KernelCatalogue.For(unit).Resolve("Br40"),
        SliceThicknessMm = 5.0,
        FieldOfViewMm = FieldMm,
        Seed = seed,
    };

    /// <summary>The noise SD of <paramref name="method"/> over FBP's (noisy minus noise-free, central ROI, both seeds).</summary>
    private static (double Ratio, IterativeFingerprint? Plan) Ratio(SimulatedUnitDefinition unit, ReconstructionMethod method)
    {
        var pipeline = new CtAcquisitionPipeline(ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0)), new InMemoryStageCache());
        double SumSquares(ReconstructionMethod m)
        {
            float[] clean = pipeline.Run(Request(unit, m, 0, noise: false), null, Ct).Volume.Hu;
            double sum = 0;
            foreach (ulong seed in Seeds)
            {
                CtImageVolume v = pipeline.Run(Request(unit, m, seed), null, Ct).Volume;
                for (int row = 0; row < v.Rows; row++)
                    for (int col = 0; col < v.Columns; col++)
                    {
                        double x = v.FirstPixelCentreMm.X + col * v.PixelSpacingMm, y = v.FirstPixelCentreMm.Y + row * v.PixelSpacingMm;
                        if (x * x + y * y >= RoiMm * RoiMm) continue;
                        double d = v.Hu[row * v.Columns + col] - clean[row * v.Columns + col];
                        sum += d * d;
                    }
            }
            return sum;
        }
        double ratio = Math.Sqrt(SumSquares(method) / SumSquares(ReconstructionMethod.Fbp));
        return (ratio, pipeline.Run(Request(unit, method, Seeds[0]), null, Ct).Fingerprint.Iterative);
    }

    [Theory(Explicit = true)]
    [InlineData(ReconstructionMethod.SafireStyle, false)]
    [InlineData(ReconstructionMethod.AdmireStyle, false)]
    [InlineData(ReconstructionMethod.SafireStyle, true)]
    public void S3_through_the_pipeline_meets_its_target_with_the_water_check_on_a_unit_without_a_table(ReconstructionMethod method, bool edited)
    {
        CtUnitParameters ct = Unit.Ct!;
        SimulatedUnitDefinition unit = edited ? Unit with { Ct = ct with { Detector = ct.Detector with { ApertureMm = EditedApertureMm } } } : Unit;
        (double ratio, IterativeFingerprint? plan) = Ratio(unit, method);
        IrProfile profile = method == ReconstructionMethod.AdmireStyle ? IrProfile.AdmireStyle : IrProfile.SafireStyle;
        double target = IrStrengthTable.BuiltIn.Profile(profile).Targets[2];
        Report($"5.9b3 pipeline {method}{(edited ? $", aperture {EditedApertureMm} mm (no table)" : "")}, Br40 0.7 mm, 200 mAs, 5 mm: S3 noise ratio {F(ratio)} (target {F(target, "0.00")}); "
            + $"kappa {F(plan!.Kappa, "0.0000")}, Ni {plan.ImageLoops}, table calibrated {plan.TableCalibratedForUnit}, scale {F(plan.KappaScale, "0.0000")}, {plan.NoiseRatioBasis}");
        Assert.Equal(!edited, plan.TableCalibratedForUnit);
        if (edited) Assert.NotEqual(1.0, plan.KappaScale);
        Assert.InRange(ratio, target - Tolerance, target + Tolerance);
    }
}
