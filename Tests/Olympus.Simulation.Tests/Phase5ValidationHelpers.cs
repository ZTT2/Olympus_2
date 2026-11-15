using System.Globalization;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;

namespace Olympus.Simulation.Tests;

/// <summary>Shared set-up and image measurements of <see cref="Phase5ValidationPhysicsTests"/>.</summary>
public partial class Phase5ValidationPhysicsTests
{
    private static readonly string Report = Path.Combine(Path.GetTempPath(), "olympus-phase5-report.txt");
    private static readonly PhantomDefinition Acr = BuiltInDefinitions.Phantoms.Get("acr-ct-464@1");

    /// <summary>Kernel tables on disk, so a re-run does not regenerate them (about two minutes per kV).</summary>
    private static readonly IScatterKernelCache Kernels = new DirectoryScatterKernelCache(Path.Combine(Path.GetTempPath(), "olympus-scatter-kernels-p5"));

    /// <summary>One pipeline and stage cache for the whole class: runs that share a primary (same kV and slices) reuse it.</summary>
    private static readonly CtAcquisitionPipeline Shared = new(ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0) { ScatterKernels = Kernels }),
        new InMemoryStageCache());

    private static readonly CultureInfo C = CultureInfo.InvariantCulture;

    private static void Log(string line) => File.AppendAllLines(Report, [line]);

    private static string F(double v, string format = "F1") => v.ToString(format, C);

    /// <summary>The reference: noise-free, scatter-free polyenergetic Realistic reconstruction with the ideal water correction (and the bone correction).</summary>
    private static SimulationRecipe ReferenceRecipe => SimulationRecipe.Realistic with { Scatter = ScatterModel.Off, QuantumNoise = false };

    private static CtAcquisitionRequest Request(double kv, double[] slicesZMm, SimulationRecipe recipe, double mAs = PresetMAs, FbpKernel? kernel = null, ulong seed = 1) => new()
    {
        Phantom = Acr,
        Unit = CtTestHelpers.Unit,
        Kv = kv,
        MAs = mAs,
        SliceZMm = slicesZMm,
        SliceThicknessMm = PresetSliceMm,
        Recipe = recipe,
        Kernel = kernel ?? FbpKernel.Standard,
        FieldOfViewMm = PresetFovMm,
        Seed = seed,
    };

    private static CtImageVolume Run(CtAcquisitionRequest r, out SimulationFingerprint fingerprint)
    {
        CtAcquisitionResult result = Shared.Run(r, null, TestContext.Current.CancellationToken);
        fingerprint = result.Fingerprint;
        return result.Volume;
    }

    private static CtImageVolume Run(CtAcquisitionRequest r) => Run(r, out _);

    private static double X(CtImageVolume v, int col) => v.FirstPixelCentreMm.X + col * v.PixelSpacingMm;

    private static double Y(CtImageVolume v, int row) => v.FirstPixelCentreMm.Y + row * v.PixelSpacingMm;

    private static int SliceAt(CtImageVolume v, double z)
    {
        for (int s = 0; s < v.SliceCount; s++) if (Math.Abs(v.SliceCentresZMm[s] - z) < 1e-6) return s;
        throw new ArgumentException($"No slice at z = {z} mm.", nameof(z));
    }

    /// <summary>Mean and SD of the pixels of slice z whose centre lies within <paramref name="radiusMm"/> of (x, y).</summary>
    private static (double Mean, double Sd) Roi(CtImageVolume v, double z, double x, double y, double radiusMm)
    {
        int s = SliceAt(v, z);
        double sum = 0, sum2 = 0;
        int n = 0;
        for (int row = 0; row < v.Rows; row++)
            for (int col = 0; col < v.Columns; col++)
            {
                double dx = X(v, col) - x, dy = Y(v, row) - y;
                if (dx * dx + dy * dy >= radiusMm * radiusMm) continue;
                double h = v.At(s, row, col);
                sum += h;
                sum2 += h * h;
                n++;
            }
        Assert.True(n > 1, "empty ROI");
        double mean = sum / n;
        return (mean, Math.Sqrt(Math.Max(0, (sum2 - n * mean * mean) / (n - 1))));
    }

    /// <summary>Bilinear sample of slice z at (x, y) mm.</summary>
    private static double Sample(CtImageVolume v, double z, double x, double y)
    {
        int s = SliceAt(v, z);
        double u = (x - v.FirstPixelCentreMm.X) / v.PixelSpacingMm, w = (y - v.FirstPixelCentreMm.Y) / v.PixelSpacingMm;
        int j = (int)Math.Floor(u), i = (int)Math.Floor(w);
        if (i < 0 || j < 0 || i + 1 >= v.Rows || j + 1 >= v.Columns) return double.NaN;
        double fx = u - j, fy = w - i;
        return (1 - fy) * ((1 - fx) * v.At(s, i, j) + fx * v.At(s, i, j + 1)) + fy * ((1 - fx) * v.At(s, i + 1, j) + fx * v.At(s, i + 1, j + 1));
    }

    /// <summary>The scanner-frame (x, y) of a region's own translation (the default placement flips y).</summary>
    private static (double X, double Y) Centre(string regionId)
    {
        PhantomRegion r = Acr.AllRegions.Single(x => x.Id == regionId);
        Vec3 t = r.Solid.Transform!.TranslationMm;
        return (t.X, -t.Y);
    }

    /// <summary>Module-1 inserts: name, scanner-frame centre, acr-ct-2017 range (digest A, ACR 2017 manual p74), and whether water-like (±3 HU against the reference).</summary>
    private static readonly (string Name, double X, double Y, double Lo, double Hi, bool WaterLike)[] Inserts =
    [
        ("polyethylene", -AcrOffset, -AcrOffset, -107, -84, true), ("bone", AcrOffset, -AcrOffset, 850, 970, false),
        ("acrylic", -AcrOffset, AcrOffset, 110, 135, true), ("air", AcrOffset, AcrOffset, -1005, -970, false),
        ("water", -AcrOffset * Math.Sqrt(2.0), 0.0, -7, 7, true),
    ];

    private const double AcrOffset = Olympus.Simulation.Phantoms.BuiltIns.AcrCt464.InsertOffsetMm;

    /// <summary>ROI radius in the 25 mm inserts: 200 mm² (ACR 2004 testing instructions §5.2, digest A).</summary>
    private static readonly double InsertRoiMm = Math.Sqrt(200.0 / Math.PI);

    /// <summary>Insert means (HU) of slice z.</summary>
    private static Dictionary<string, double> InsertMeans(CtImageVolume v, double z) =>
        Inserts.ToDictionary(i => i.Name, i => Roi(v, z, i.X, i.Y, InsertRoiMm).Mean);

    private static string Describe(Dictionary<string, double> hu) => string.Join(", ", hu.Select(p => $"{p.Key} {F(p.Value)}"));

    /// <summary>
    /// ACR uniformity: 400 mm² ROIs at the centre and at 12, 3, 6, 9 o'clock one ROI diameter in from the 100 mm edge (digest A);
    /// returns the centre mean and the four edge-minus-centre differences.
    /// </summary>
    private static (double Centre, double[] EdgeMinusCentre) Uniformity(CtImageVolume v, double z)
    {
        double r = Math.Sqrt(400.0 / Math.PI), at = 100.0 - 2 * r;
        double centre = Roi(v, z, 0, 0, r).Mean;
        double[] edges = new[] { (0.0, -at), (at, 0.0), (0.0, at), (-at, 0.0) }.Select(p => Roi(v, z, p.Item1, p.Item2, r).Mean - centre).ToArray();
        return (centre, edges);
    }

    /// <summary>Modulation threshold for a visible bar pattern: 5 % of the ideal square wave's fundamental (see the class summary).</summary>
    private const double VisibleModulation = 0.05;

    private const double BarHalfWindowMm = 6.0, BarHalfHeightMm = 3.0, BarStepMm = 0.02;

    private sealed record BarPattern(double LpPerCm, double CentreX, double CentreY, double DirX, double DirY);

    private static List<BarPattern> BarPatterns() => Acr.AllRegions
        .Where(r => r.Id.StartsWith("m4/bars-", StringComparison.Ordinal) && !r.Id.Contains("-bar-", StringComparison.Ordinal))
        .Select(r =>
        {
            TransformSpec t = ((BoxSpec)r.Solid).Transform!;
            double f = double.Parse(r.Id["m4/bars-".Length..^"lpcm".Length], C), turn = t.RotationDeg * Math.PI / 180;
            return new BarPattern(f, t.TranslationMm.X, -t.TranslationMm.Y, Math.Cos(turn), -Math.Sin(turn));
        }).OrderBy(p => p.LpPerCm).ToList();

    /// <summary>Modulation per bar pattern of slice z: Hann-windowed amplitude at the bar frequency over the ideal square wave's (2/π)·ΔHU.</summary>
    private static List<(double LpPerCm, double Modulation)> BarModulation(CtImageVolume v, double z, double contrastHu)
    {
        var result = new List<(double, double)>();
        int n = (int)Math.Round(2 * BarHalfWindowMm / BarStepMm) + 1, across = (int)Math.Round(2 * BarHalfHeightMm / BarStepMm) + 1;
        foreach (BarPattern p in BarPatterns())
        {
            var profile = new double[n];
            for (int k = 0; k < n; k++)
            {
                double u = -BarHalfWindowMm + k * BarStepMm, sum = 0;
                for (int l = 0; l < across; l++)
                {
                    double w = -BarHalfHeightMm + l * BarStepMm;
                    sum += Sample(v, z, p.CentreX + u * p.DirX - w * p.DirY, p.CentreY + u * p.DirY + w * p.DirX);
                }
                profile[k] = sum / across;
            }
            double f = p.LpPerCm / 10.0, mean = profile.Average(), re = 0, im = 0, gain = 0;
            for (int k = 0; k < n; k++)
            {
                double u = -BarHalfWindowMm + k * BarStepMm, hann = 0.5 * (1 + Math.Cos(Math.PI * u / BarHalfWindowMm));
                re += hann * (profile[k] - mean) * Math.Cos(2 * Math.PI * f * u);
                im += hann * (profile[k] - mean) * Math.Sin(2 * Math.PI * f * u);
                gain += hann;
            }
            result.Add((p.LpPerCm, 2 * Math.Sqrt(re * re + im * im) / gain / (2.0 / Math.PI * contrastHu)));
        }
        return result;
    }

    /// <summary>Limiting resolution: the highest frequency below which every pattern is visible (modulation ≥ the threshold), lp/cm (0 if none).</summary>
    private static double Limiting(List<(double LpPerCm, double Modulation)> m)
    {
        double limit = 0;
        foreach ((double f, double mod) in m.OrderBy(x => x.LpPerCm))
        {
            if (mod < VisibleModulation) break;
            limit = f;
        }
        return limit;
    }

    /// <summary>
    /// Slice width from a wire ramp (ACR 2004 §5.9): each wire's brightness is the mean over ±1.5 mm along it at its in-plane position
    /// minus the local background (±6–8 mm beside the ramp); wires at least half as bright as the brightest wires (mean of the top three)
    /// are counted; width = count × the ramp's 0.5 mm z step.
    /// </summary>
    private static (double WidthMm, int Count) SliceWidth(CtImageVolume v, double z, string ramp)
    {
        var wires = Acr.AllRegions.Where(r => r.Id.StartsWith($"m1/{ramp}-wire-", StringComparison.Ordinal)).Select(r => Centre(r.Id)).ToList();
        double y0 = wires[0].Y;
        double bg = new[] { -7.0, 7.0 }.Average(dy => Enumerable.Range(-20, 41).Average(k => Sample(v, z, k * 0.5, y0 + dy)));
        double[] bright = wires.Select(w => Enumerable.Range(-15, 31).Average(k => Sample(v, z, w.X, w.Y + 0.1 * k)) - bg).ToArray();
        double top = bright.OrderByDescending(b => b).Take(3).Average();
        int count = bright.Count(b => b >= 0.5 * top);
        return (count * Olympus.Simulation.Phantoms.Generators.WireRampGenerator.AcrZStepMm, count);
    }
}
