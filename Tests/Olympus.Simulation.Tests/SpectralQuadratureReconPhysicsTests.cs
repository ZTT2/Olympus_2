using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;

namespace Olympus.Simulation.Tests;

/// <summary>
/// The spectral-quadrature gate in the image (explicit physics test): the ACR module-1 inserts reconstructed through the whole pipeline
/// (water BHC, HU calibration on the water cylinder with the same spectrum handling, no noise) with the quadrature nodes and with the
/// 1 keV sum agree within 0.5 HU at 80 and 140 kV. Results to %TEMP%/olympus-quadrature-recon-report.txt.
/// </summary>
public class SpectralQuadratureReconPhysicsTests
{
    private const double GateHu = 0.5;
    private const double InsertRoiMm = 6.0;

    /// <summary>Insert centres in the scanner frame (HFS maps phantom (x, y) to (x, −y)), mm.</summary>
    private static readonly (string Name, double X, double Y)[] Inserts =
    [
        ("polyethylene", -44.3, -44.3), ("bone", 44.3, -44.3), ("acrylic", -44.3, 44.3), ("air", 44.3, 44.3), ("water", -62.649661, 0.0),
    ];

    private static CtImageVolume Run(CtAcquisitionPipeline pipeline, double kv, bool quadrature) => pipeline.Run(new CtAcquisitionRequest
    {
        Phantom = BuiltInDefinitions.Phantoms.Get("acr-ct-464@1"),
        Unit = CtTestHelpers.Unit,
        Kv = kv,
        MAs = 200,
        Recipe = new SimulationRecipe("Quadrature gate", 256, 500, true, 1, 1, quadrature, true, Olympus.Simulation.Compute.ScatterModel.Off, false),
        Kernel = FbpKernel.Standard,
    }, null, TestContext.Current.CancellationToken).Volume;

    private static double RoiMean(CtImageVolume v, double x, double y)
    {
        double sum = 0.0;
        int n = 0;
        for (int row = 0; row < v.Rows; row++)
            for (int col = 0; col < v.Columns; col++)
            {
                double dx = v.FirstPixelCentreMm.X + col * v.PixelSpacingMm - x, dy = v.FirstPixelCentreMm.Y + row * v.PixelSpacingMm - y;
                if (dx * dx + dy * dy >= InsertRoiMm * InsertRoiMm) continue;
                sum += v.At(0, row, col);
                n++;
            }
        Assert.True(n > 0, "empty ROI");
        return sum / n;
    }

    [Fact(Explicit = true)]
    public void Acr_inserts_reconstruct_to_the_same_hu_with_quadrature_and_the_1_keV_sum_at_80_and_140_kV()
    {
        var pipeline = new CtAcquisitionPipeline(ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0)));
        var lines = new List<string>();
        var failures = new List<string>();
        foreach (double kv in new[] { 80.0, 140.0 })
        {
            CtImageVolume quad = Run(pipeline, kv, true), full = Run(pipeline, kv, false);
            foreach ((string name, double x, double y) in Inserts)
            {
                double q = RoiMean(quad, x, y), f = RoiMean(full, x, y);
                string line = FormattableString.Invariant($"{kv} kV {name}: quadrature {q:F2} HU, 1 keV {f:F2} HU, diff {q - f:F3} HU");
                lines.Add(line);
                if (Math.Abs(q - f) > GateHu) failures.Add(line);
            }
        }
        File.WriteAllLines(Path.Combine(Path.GetTempPath(), "olympus-quadrature-recon-report.txt"), lines);
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }
}
