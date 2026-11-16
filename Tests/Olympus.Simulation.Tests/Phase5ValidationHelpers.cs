using System.Globalization;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Simulation.Pipeline;

namespace Olympus.Simulation.Tests;

/// <summary>Shared set-up and image measurements of <see cref="Phase5ValidationPhysicsTests"/> (the internal ones are also used by <see cref="SiemensKernelRealismPhysicsTests"/>).</summary>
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

    internal static CtAcquisitionRequest Request(double kv, double[] slicesZMm, SimulationRecipe recipe, double mAs = PresetMAs, IReconKernel? kernel = null, ulong seed = 1,
        double sliceMm = PresetSliceMm, double fieldOfViewMm = PresetFovMm) => new()
    {
        Phantom = Acr,
        Unit = CtTestHelpers.Unit,
        Kv = kv,
        MAs = mAs,
        SliceZMm = slicesZMm,
        SliceThicknessMm = sliceMm,
        Recipe = recipe,
        Kernel = kernel ?? FbpKernel.Standard,
        FieldOfViewMm = fieldOfViewMm,
        Seed = seed,
    };

    internal static CtImageVolume Run(CtAcquisitionRequest r, out SimulationFingerprint fingerprint)
    {
        CtAcquisitionResult result = Shared.Run(r, null, TestContext.Current.CancellationToken);
        fingerprint = result.Fingerprint;
        return result.Volume;
    }

    internal static CtImageVolume Run(CtAcquisitionRequest r) => Run(r, out _);

    private static double X(CtImageVolume v, int col) => v.FirstPixelCentreMm.X + col * v.PixelSpacingMm;

    private static double Y(CtImageVolume v, int row) => v.FirstPixelCentreMm.Y + row * v.PixelSpacingMm;

    private static int SliceAt(CtImageVolume v, double z)
    {
        for (int s = 0; s < v.SliceCount; s++) if (Math.Abs(v.SliceCentresZMm[s] - z) < 1e-6) return s;
        throw new ArgumentException($"No slice at z = {z} mm.", nameof(z));
    }

    /// <summary>Mean and SD of the pixels of slice z whose centre lies within <paramref name="radiusMm"/> of (x, y).</summary>
    internal static (double Mean, double Sd) Roi(CtImageVolume v, double z, double x, double y, double radiusMm)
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

    /// <summary>SD of the pixel-wise difference <paramref name="a"/> − <paramref name="b"/> within <paramref name="radiusMm"/> of the centre of slice z (with b the noise-free twin of a: a's noise without the image's structure).</summary>
    internal static double DifferenceSd(CtImageVolume a, CtImageVolume b, double z, double radiusMm)
    {
        int s = SliceAt(a, z), t = SliceAt(b, z);
        var d = new List<double>();
        for (int row = 0; row < a.Rows; row++)
            for (int col = 0; col < a.Columns; col++)
                if (X(a, col) * X(a, col) + Y(a, row) * Y(a, row) < radiusMm * radiusMm) d.Add(a.At(s, row, col) - b.At(t, row, col));
        double mean = d.Average();
        return Math.Sqrt(d.Sum(x => (x - mean) * (x - mean)) / (d.Count - 1));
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

    /// <summary>
    /// Rose-type visibility factor: a bar pattern is visible when its bar–gap amplitude is at least this many times the pixel noise SD
    /// of a uniform region of the same image (and it is not aliased, <see cref="AliasToleranceLpPerCm"/>). The Rose criterion asks for a
    /// signal of about 3–5 noise SD; 3 is used because the noise is the single-pixel SD while the amplitude is averaged along the bars.
    /// </summary>
    internal const double RoseFactor = 3.0;

    /// <summary>A pattern is aliased when the dominant frequency of its profile differs from its own by more than this, lp/cm (half the 1 lp/cm step between neighbouring patterns).</summary>
    private const double AliasToleranceLpPerCm = 0.5;

    /// <summary>Frequency scan of the alias check: 1 to 20 lp/cm in steps of 0.02 lp/cm.</summary>
    private const double ScanFromLpPerCm = 1.0, ScanToLpPerCm = 20.0, ScanStepLpPerCm = 0.02;

    /// <summary>Half-width of the bar and gap samples around their centres, as a fraction of the bar width (the central half of each).</summary>
    private const double BarSampleHalfFraction = 0.25;

    private const double BarHalfWindowMm = 6.0, BarHalfHeightMm = 3.0, BarStepMm = 0.02;

    private sealed record BarPattern(double LpPerCm, double CentreX, double CentreY, double DirX, double DirY);

    /// <summary>One bar pattern's measurement: bar–gap amplitude (HU), the profile's dominant frequency (lp/cm), the noise SD it is judged against and the verdict.</summary>
    internal sealed record BarVisibility(double LpPerCm, double AmplitudeHu, double MeasuredLpPerCm, double NoiseSdHu)
    {
        public bool Aliased => Math.Abs(MeasuredLpPerCm - LpPerCm) > AliasToleranceLpPerCm;

        public bool Visible => AmplitudeHu >= RoseFactor * NoiseSdHu && !Aliased;
    }

    private static List<BarPattern> BarPatterns() => Acr.AllRegions
        .Where(r => r.Id.StartsWith("m4/bars-", StringComparison.Ordinal) && !r.Id.Contains("-bar-", StringComparison.Ordinal))
        .Select(r =>
        {
            TransformSpec t = ((BoxSpec)r.Solid).Transform!;
            double f = double.Parse(r.Id["m4/bars-".Length..^"lpcm".Length], C), turn = t.RotationDeg * Math.PI / 180;
            return new BarPattern(f, t.TranslationMm.X, -t.TranslationMm.Y, Math.Cos(turn), -Math.Sin(turn));
        }).OrderBy(p => p.LpPerCm).ToList();

    /// <summary>
    /// Per bar pattern of slice z: the profile across the bars (averaged over ±3 mm along them, sampled every 0.02 mm over ±6 mm), the
    /// bar–gap amplitude = mean over the central half of each bar minus mean over the central half of each gap between bars (bar and gap
    /// centres from the generator's layout, bar i at (i − (n − 1)/2)·2w), and the profile's dominant frequency (Hann-windowed amplitude
    /// spectrum scanned from 1 to 20 lp/cm); <paramref name="noiseSdHu"/> is the pixel noise SD of a uniform region of the same image.
    /// </summary>
    internal static List<BarVisibility> Bars(CtImageVolume v, double z, double noiseSdHu)
    {
        var result = new List<BarVisibility>();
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
            double width = Olympus.Simulation.Phantoms.Generators.BarPatternGenerator.BarWidthMm(p.LpPerCm);
            int bars = Olympus.Simulation.Phantoms.Generators.BarPatternGenerator.BarsPerSquare(p.LpPerCm, Olympus.Simulation.Phantoms.BuiltIns.AcrCt464.BarSquareMm);
            var bar = new List<double>();
            var gap = new List<double>();
            for (int k = 0; k < n; k++)
            {
                double u = -BarHalfWindowMm + k * BarStepMm, x = u / (2 * width) + (bars - 1) / 2.0; // bar i centred at x = i, gap at i + ½
                double nearest = Math.Round(x * 2) / 2;
                if (Math.Abs(x - nearest) * 2 * width > BarSampleHalfFraction * width || nearest < 0 || nearest > bars - 1) continue;
                (nearest == Math.Floor(nearest) ? bar : gap).Add(profile[k]);
            }
            result.Add(new BarVisibility(p.LpPerCm, bar.Average() - gap.Average(), DominantLpPerCm(profile), noiseSdHu));
        }
        return result;
    }

    /// <summary>The frequency (lp/cm) of the largest Hann-windowed amplitude of the mean-removed profile, scanned from 1 to 20 lp/cm.</summary>
    private static double DominantLpPerCm(double[] profile)
    {
        double mean = profile.Average(), best = 0, bestF = 0;
        for (double lpcm = ScanFromLpPerCm; lpcm <= ScanToLpPerCm + 1e-9; lpcm += ScanStepLpPerCm)
        {
            double f = lpcm / 10.0, re = 0, im = 0;
            for (int k = 0; k < profile.Length; k++)
            {
                double u = -BarHalfWindowMm + k * BarStepMm, hann = 0.5 * (1 + Math.Cos(Math.PI * u / BarHalfWindowMm));
                re += hann * (profile[k] - mean) * Math.Cos(2 * Math.PI * f * u);
                im += hann * (profile[k] - mean) * Math.Sin(2 * Math.PI * f * u);
            }
            double a = re * re + im * im;
            if (a > best) (best, bestF) = (a, lpcm);
        }
        return bestF;
    }

    /// <summary>Limiting resolution: the highest frequency below which every pattern is visible (<see cref="BarVisibility.Visible"/>), lp/cm (0 if none).</summary>
    internal static double Limiting(List<BarVisibility> bars)
    {
        double limit = 0;
        foreach (BarVisibility b in bars.OrderBy(x => x.LpPerCm))
        {
            if (!b.Visible) break;
            limit = b.LpPerCm;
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
