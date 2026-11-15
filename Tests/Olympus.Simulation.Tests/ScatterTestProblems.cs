using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Physics.Xray;

namespace Olympus.Simulation.Tests;

/// <summary>Monte Carlo scatter problems shared by the fast and the explicit physics tests.</summary>
internal static class ScatterTestProblems
{
    /// <summary>IAEA DRP Table 6.1: 80 kV, 3 mm Al (SpekPy, 12° anode).</summary>
    public static XraySpectrum Iaea80kV { get; } = TungstenSpectra.Unfiltered(80, 12).Filter(FilterMaterials.Aluminium, 3.0);

    /// <summary>Detector bins of the 17 × 17 grid (25 mm pitch) at 0, 5 and 10 cm from the centre (4 bins per ring off centre).</summary>
    public static readonly int[] Ring0 = [8 * 17 + 8];
    public static readonly int[] Ring5 = [8 * 17 + 6, 8 * 17 + 10, 6 * 17 + 8, 10 * 17 + 8];
    public static readonly int[] Ring10 = [8 * 17 + 4, 8 * 17 + 12, 4 * 17 + 8, 12 * 17 + 8];

    /// <summary>
    /// The IAEA geometry: focus at the origin, beam along +z; 200 mm PMMA slab (300 × 300 mm) from z = 750 to 950 mm; field
    /// 300 × 300 mm defined at the receptor (z = 1000 mm, 50 mm air gap); 17 × 17 bins of 25 mm on the receptor plane.
    /// </summary>
    public static MonteCarloScatter Iaea(int forcedBins, int historiesPerBatch = 2048, int threads = 0, bool uncollided = false, double voxelMm = 10.0)
    {
        int nxy = (int)Math.Round(300 / voxelMm), nz = (int)Math.Round(200 / voxelMm);
        TransportGrid grid = TransportGrid.FromFunction(new Vec3(-150, -150, 750), voxelMm, nxy, nxy, nz, [BuiltInMaterials.Pmma],
            (_, _, _) => (0, BuiltInMaterials.Pmma.DensityGPerCm3.Value));
        var source = new ScatterSource(Vec3.Zero, new Vec3(0, 0, 1), new Vec3(1, 0, 0), new Vec3(0, 1, 0), 1000, 150, 150, ScatterSpectrum.Uniform(Iaea80kV));
        var det = new PlanarScatterDetector(new Vec3(0, 0, 1000), new Vec3(0, 0, -1), new Vec3(1, 0, 0), new Vec3(0, 1, 0), 25, 25, 17, 17);
        var options = new MonteCarloScatterOptions
        {
            ForcedDetectionBins = forcedBins, HistoriesPerBatch = historiesPerBatch, MaxDegreeOfParallelism = threads, TallyUncollided = uncollided,
        };
        return new MonteCarloScatter(grid, source, det, ScatterResponses.PhotonCounting, options);
    }

    /// <summary>Mean of <paramref name="values"/> over <paramref name="bins"/>.</summary>
    public static double Ring(double[] values, int[] bins) => bins.Average(b => values[b]);

    /// <summary>Mean and relative standard error of <paramref name="f"/> over <paramref name="groups"/> groups of batches (batch index mod groups).</summary>
    public static (double Mean, double RelativeError) Batched(ScatterTally[] batches, Func<ScatterTally, double> f, int groups = 16)
    {
        double[] v = Enumerable.Range(0, groups).Select(g =>
        {
            var t = new ScatterTally(batches[0].Scatter.Length);
            for (int b = g; b < batches.Length; b += groups) t.Add(batches[b]);
            return f(t);
        }).ToArray();
        double m = v.Average(), sd = Math.Sqrt(v.Sum(x => (x - m) * (x - m)) / (groups - 1));
        return (m, sd / Math.Sqrt(groups) / Math.Abs(m));
    }

    /// <summary>Mean per history of the sum of <paramref name="batches"/>.</summary>
    public static ScatterTally Sum(IEnumerable<ScatterTally> batches)
    {
        ScatterTally? sum = null;
        foreach (ScatterTally t in batches)
        {
            sum ??= new ScatterTally(t.Scatter.Length);
            sum.Add(t);
        }
        return sum ?? throw new ArgumentException("No batches.", nameof(batches));
    }
}
