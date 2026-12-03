using System.Globalization;
using System.Numerics;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Physics.Ct;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// D182's open item: are the posterior-fossa fringes (1–2 HU, 4–5 lp/cm) made by the reconstruction? The head phantom's posterior-fossa
/// slice (Gaussian 5 mm profile, noise-free) is projected in 2-D and reconstructed several ways with the HeadStandard kernel on the 512,
/// 247 mm grid; each is compared with a gold FBP (parallel, 4x views and 4x bins). Explicit: it needs the downloaded phantom. Writes the
/// difference images and images (float32 HU) and a report to %LOCALAPPDATA%\Temp\olympus-recon-fringes. Found (D185): linear rebinning makes the
/// 4–5 lp/cm fringes (cubic in both angles removes them), the linear backprojector on 0.29 mm bins a 9–14 lp/cm hatch (filtered upsampling
/// removes it). Environment: OLYMPUS_FR_Z slice z, OLYMPUS_FR_FAN=1 the fan variants, OLYMPUS_FR_ROT degrees to turn the head, OLYMPUS_FR_LP
/// a low-pass of the object (lp/cm), OLYMPUS_FR_FINE the object grid factor.
/// </summary>
public class ReconFringeTests
{
    private const string DefaultOvox = @"D:\Olympus\Olympus2_DataResources\RealAnatomy\phantoms\cq500-ct-98-head-6.ovox"; // or OLYMPUS_OVOX
    private static readonly double SliceZ = double.TryParse(Environment.GetEnvironmentVariable("OLYMPUS_FR_Z"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double fz) ? fz : -19.0;
    private const double FovMm = 247.0, MuWater = 0.0195;
    private const int M = 512;

    [Fact(Explicit = true)]
    public void Which_step_of_the_reconstruction_makes_the_fringes()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string path = Environment.GetEnvironmentVariable("OLYMPUS_OVOX") ?? DefaultOvox;
        Assert.True(File.Exists(path), $"no phantom at {path}");
        CtVoxelVolume head;
        using (FileStream f = File.OpenRead(path)) head = OvoxFormat.Read(f).Volume;

        // The object: the slice summed over the Gaussian profile (FWHM 1.05 x 5 mm), on a fine 0.25 mm grid, as mu (1/mm).
        int fineFactor = int.TryParse(Environment.GetEnvironmentVariable("OLYMPUS_FR_FINE"), out int ff) ? ff : 2;
        var fine = new ReconstructionGrid(M * fineFactor, FovMm / (M * fineFactor));
        float[] mu = SliceMu(head, fine);
        if (double.TryParse(Environment.GetEnvironmentVariable("OLYMPUS_FR_LP"), NumberStyles.Float, CultureInfo.InvariantCulture, out double lp)) LowPass(mu, fine, lp);

        FanBeamGeometry fan = FanBeamGeometry.FromUnit(Unit);
        FanToParallelTaps taps = FanToParallelRebinning.Taps(fan);
        var grid = ReconstructionGrid.ForFieldOfView(M, FovMm);
        FbpKernel kernel = FbpKernel.HeadStandard;
        double[] z = [SliceZ];

        // One fine parallel sinogram (4x views, 4x bins); the engine's sampling is every 4th view and bin of it.
        var fineLayout = new ParallelSinogram(z, taps.ParallelViews * 4, taps.Bins * 4 - 3, taps.BinSpacingMm / 4, FanToParallelTaps.FirstAngleRad);
        Project(fineLayout, fine, mu);
        double fineDs = fineLayout.BinSpacingMm, pitchMm = fan.SourceToIsocentreMm * fan.ChannelPitchRad;
        double focalMm = fan.FocalSpotFwhmMm * (fan.SourceToDetectorMm - fan.SourceToIsocentreMm) / fan.SourceToDetectorMm;

        float[] Recon(ParallelSinogram s) => PixelDrivenBackprojection.Backproject(RampFilter.Apply(s, kernel), grid, 0, null, ct);
        ParallelSinogram Engine(ParallelSinogram f)
        {
            var e = new ParallelSinogram(z, taps.ParallelViews, taps.Bins, taps.BinSpacingMm, FanToParallelTaps.FirstAngleRad);
            for (int j = 0; j < e.Views; j++)
                for (int i = 0; i < e.Bins; i++) e.Values[e.Index(0, j, i)] = f.Values[f.Index(0, 4 * j, 4 * i)];
            return e;
        }
        // Aperture as sub-ray points across the channel (null: a true box), then the focal spot (Gaussian), on the fine bins.
        ParallelSinogram Measured(int? subRays)
        {
            var w = new List<(double Offset, double W)>();
            if (subRays is { } n) for (int k = 0; k < n; k++) w.Add((((k + 0.5) / n - 0.5) * pitchMm / fineDs, 1.0 / n));
            else { int h = (int)Math.Round(pitchMm / fineDs / 2); for (int k = -h; k <= h; k++) w.Add((k, (Math.Abs(k) == h ? 0.5 : 1.0) / (2.0 * h))); }
            double sigma = focalMm / 2.3548 / fineDs;
            int g = (int)Math.Ceiling(3 * sigma);
            var gw = Enumerable.Range(-g, 2 * g + 1).Select(k => Math.Exp(-0.5 * k * k / (sigma * sigma))).ToArray();
            double gs = gw.Sum();
            var outS = fineLayout.EmptyLike();
            int bins = fineLayout.Bins;
            System.Threading.Tasks.Parallel.For(0, fineLayout.Views, j =>
            {
                long q = fineLayout.Index(0, j, 0);
                var a = new double[bins];
                for (int i = 0; i < bins; i++)
                    foreach ((double o, double ww) in w)
                    {
                        double u = i + o; int i0 = (int)Math.Floor(u); double fr = u - i0;
                        double v0 = i0 >= 0 && i0 < bins ? fineLayout.Values[q + i0] : 0, v1 = i0 + 1 >= 0 && i0 + 1 < bins ? fineLayout.Values[q + i0 + 1] : 0;
                        a[i] += ww * (v0 + fr * (v1 - v0));
                    }
                for (int i = 0; i < bins; i++)
                {
                    double sum = 0;
                    for (int k = -g; k <= g; k++) { int ii = i + k; if (ii >= 0 && ii < bins) sum += gw[k + g] * a[ii]; }
                    outS.Values[q + i] = (float)(sum / gs);
                }
            });
            return outS;
        }

        float[] gold = Recon(fineLayout);
        ParallelSinogram box = Measured(null), sub3 = Measured(3), sub5 = Measured(5);
        float[] goldBlur = Recon(box);
        var results = new List<(string Name, float[] Image, float[] Gold)>
        {
            ("nominal rays, engine sampling", Recon(Engine(fineLayout)), gold),
            ("box aperture + focal, engine sampling", Recon(Engine(box)), goldBlur),
            ("3 sub-rays + focal, engine sampling", Recon(Engine(sub3)), goldBlur),
            ("5 sub-rays + focal, engine sampling", Recon(Engine(sub5)), goldBlur),
        };
        if (Environment.GetEnvironmentVariable("OLYMPUS_FR_FAN") == "1")
        {
            FanBeamGeometry g1 = fan;
            results.Add(("fan + rebin, nominal rays", Fbp.ReconstructMu(ImageForwardProjector.Project(mu, fine, g1, z, 0, ct), g1, kernel, grid, null, 0, null, ct), gold));
            results.Add(("fan + rebin, 5 detector x 5 focal sub-rays", Fbp.ReconstructMu(FanProject(mu, fine, g1, 5, 5), g1, kernel, grid, null, 0, null, ct), goldBlur));
            // Sinogram-domain look: rebinned nominal fan against the ideal parallel sinogram on the same (theta, s) grid.
            ParallelSinogram rebinned = FanToParallelRebinning.Rebin(ImageForwardProjector.Project(mu, fine, g1, z, 0, ct), g1, 0, ct);
            ParallelSinogram ideal = Engine(fineLayout);
            var err = new float[ideal.Values.Length];
            for (int i = 0; i < err.Length; i++) err[i] = rebinned.Values[i] - ideal.Values[i];
            string sd = Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? Path.GetTempPath(), "Temp", "olympus-recon-fringes");
            Directory.CreateDirectory(sd);
            Write(sd, $"sinoerr_{ideal.Views}x{ideal.Bins}", err);
            Write(sd, $"sinoideal_{ideal.Views}x{ideal.Bins}", ideal.Values);
            Sinogram nominalFan = ImageForwardProjector.Project(mu, fine, g1, z, 0, ct);
            float[] Rb(bool cg, bool cb) => PixelDrivenBackprojection.Backproject(RampFilter.Apply(RebinHarness(nominalFan, g1, taps, cg, cb), kernel), grid, 0, null, ct);
            results.Add(("harness rebin, linear (should match 4)", Rb(false, false), gold));
            results.Add(("harness rebin, cubic in gamma", Rb(true, false), gold));
            results.Add(("harness rebin, cubic in gamma and beta", Rb(true, true), gold));
            FanBeamGeometry g4 = new(fan.SourceToIsocentreMm, fan.SourceToDetectorMm, fan.Channels * 4, fan.ChannelPitchRad / 4, true, fan.ViewsPerRotation, fan.FocalSpotFwhmMm);
            results.Add(("fan + rebin, 4x channels, nominal", Fbp.ReconstructMu(ImageForwardProjector.Project(mu, fine, g4, z, 0, ct), g4, kernel, grid, null, 0, null, ct), gold));
        }
        string dir = Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? Path.GetTempPath(), "Temp", "olympus-recon-fringes");
        Directory.CreateDirectory(dir);
        bool[] brain = BrainMask(gold);
        (int cx, int cy) = PosteriorFossaCentre(brain);
        var lines = new List<string> { $"fine grid {fine.Matrix} @ {fine.PixelSpacingMm:F3} mm; parallel {taps.ParallelViews} views x {taps.Bins} bins @ {taps.BinSpacingMm:F3} mm; box centre col {cx} row {cy}" };
        Write(dir, "input", Hu(mu)); Write(dir, "gold", Hu(gold)); Write(dir, "goldblur", Hu(goldBlur));
        for (int k = 0; k < results.Count; k++)
        {
            var d = new float[M * M];
            for (int i = 0; i < d.Length; i++) d[i] = (float)((results[k].Image[i] - results[k].Gold[i]) / MuWater * 1000.0);
            Write(dir, $"diff{k}", d);
            Write(dir, $"img{k}", Hu(results[k].Image));
            double rms = Math.Sqrt(brain.Select((b, i) => b ? (double)d[i] * d[i] : 0).Sum() / Math.Max(1, brain.Count(b => b)));
            (double band, double peak) = BandPower(d, cx, cy, 128, grid.PixelSpacingMm);
            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"{k} {results[k].Name}: brain RMS {rms:F2} HU, 3-6 lp/cm RMS in the box {band:F2} HU, peak at {peak:F1} lp/cm"));
        }
        File.WriteAllLines(Path.Combine(dir, "report.txt"), lines);
        TestContext.Current.SendDiagnosticMessage(string.Join(" | ", lines));
    }

    private static float[] SliceMu(CtVoxelVolume head, ReconstructionGrid g)
    {
        double sigma = 1.05 * 5.0 / 2.3548;
        var weights = new List<(double Z, double W)>();
        for (double dz = -3 * sigma; dz <= 3 * sigma + 1e-9; dz += head.DzMm / 2) weights.Add((SliceZ + dz, Math.Exp(-0.5 * dz * dz / (sigma * sigma))));
        double wSum = weights.Sum(w => w.W);
        var mu = new float[g.Matrix * g.Matrix];
        System.Threading.Tasks.Parallel.For(0, g.Matrix, row =>
        {
            for (int col = 0; col < g.Matrix; col++)
            {
                double hu = 0;
                double rot = double.TryParse(Environment.GetEnvironmentVariable("OLYMPUS_FR_ROT"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double rd) ? rd * Math.PI / 180 : 0.0;
                double px = g.X(col) * Math.Cos(rot) - g.Y(row) * Math.Sin(rot), py = g.X(col) * Math.Sin(rot) + g.Y(row) * Math.Cos(rot);
                foreach ((double zz, double w) in weights) hu += w * head.Sample(new Vec3(px, py, zz));
                hu /= wSum;
                mu[row * g.Matrix + col] = (float)Math.Max(0.0, MuWater * (1.0 + hu / 1000.0));
            }
        });
        return mu;
    }

    /// <summary>Fan projection with sub-rays across the channel aperture (box) and the focal spot (Gaussian weights within ±1.5 sigma).</summary>
    private static Sinogram FanProject(float[] img, ReconstructionGrid g, FanBeamGeometry geo, int detSub, int focalSub)
    {
        var sino = new Sinogram([SliceZ], geo.ViewsPerRotation, geo.Channels);
        double sigma = geo.FocalSpotFwhmMm / 2.3548;
        var focal = Enumerable.Range(0, focalSub).Select(k => focalSub == 1 ? (0.0, 1.0) : ((k / (focalSub - 1.0) - 0.5) * 3 * sigma, 0.0))
            .Select(f => (f.Item1, Math.Exp(-0.5 * f.Item1 * f.Item1 / (sigma * sigma)))).ToArray();
        double fw = focal.Sum(f => f.Item2);
        System.Threading.Tasks.Parallel.For(0, geo.ViewsPerRotation, view =>
        {
            long dst = sino.Index(0, view, 0);
            for (int c = 0; c < geo.Channels; c++)
            {
                double sum = 0;
                foreach ((double off, double w) in focal)
                {
                    Vec3 from = geo.SourcePosition(view, 0.0, off);
                    for (int k = 0; k < detSub; k++)
                    {
                        double gamma = geo.ChannelAngleRad(c) + ((k + 0.5) / detSub - 0.5) * geo.DetectorApertureRad;
                        Vec3 to = geo.DetectorPoint(view, gamma, 0.0);
                        sum += w * Joseph(img, g, from.X, from.Y, to.X - from.X, to.Y - from.Y);
                    }
                }
                sino.Values[dst + c] = (float)(sum / (fw * detSub));
            }
        });
        return sino;
    }

    private static double Joseph(float[] img, ReconstructionGrid grid, double sx, double sy, double dx, double dy)
    {
        int m = grid.Matrix;
        double ps = grid.PixelSpacingMm, x0 = grid.X(0), y0 = grid.Y(0), len = Math.Sqrt(dx * dx + dy * dy), sum = 0;
        bool alongX = Math.Abs(dx) >= Math.Abs(dy);
        double slope = alongX ? dy / dx : dx / dy, weight = ps * len / Math.Abs(alongX ? dx : dy);
        for (int a = 0; a < m; a++)
        {
            double v = alongX ? (sy + (grid.X(a) - sx) * slope - y0) / ps : (sx + (grid.Y(a) - sy) * slope - x0) / ps;
            int i = (int)Math.Floor(v);
            if (i < -1 || i >= m) continue;
            double f = v - i;
            double p0 = i >= 0 ? (alongX ? img[i * m + a] : img[a * m + i]) : 0, p1 = i + 1 < m ? (alongX ? img[(i + 1) * m + a] : img[a * m + i + 1]) : 0;
            sum += p0 + f * (p1 - p0);
        }
        return sum * weight;
    }
    /// <summary>A copy of the fan-to-parallel rebinner with linear or Keys cubic (a = −0.5) interpolation in gamma and/or beta.</summary>
    private static ParallelSinogram RebinHarness(Sinogram fan, FanBeamGeometry geo, FanToParallelTaps taps, bool cubicGamma, bool cubicBeta)
    {
        double r = geo.SourceToIsocentreMm, dBeta = 2 * Math.PI / geo.ViewsPerRotation;
        var merged = new List<(double G, int C, double Add)>();
        for (int c = 0; c < geo.Channels; c++)
        {
            double gm = geo.ChannelAngleRad(c);
            merged.Add((gm, c, gm / dBeta));
            merged.Add((-gm, c, (Math.PI + gm) / dBeta));
        }
        merged.Sort((a, b) => a.G.CompareTo(b.G));
        double[] gs = merged.Select(m => m.G).ToArray();
        var par = new ParallelSinogram(fan.RowZMm, taps.ParallelViews, taps.Bins, taps.BinSpacingMm, FanToParallelTaps.FirstAngleRad);
        int views = fan.Views, half = (taps.Bins - 1) / 2;
        static double[] Keys(double f) => [((-0.5 * f + 1.0) * f - 0.5) * f, (1.5 * f - 2.5) * f * f + 1.0, ((-1.5 * f + 2.0) * f + 0.5) * f, (0.5 * f - 0.5) * f * f];
        double Read(int c, double pos)
        {
            double fl = Math.Floor(pos); int v = (int)fl; double f = pos - fl;
            double At(int vv) => fan.Values[fan.Index(0, ((vv % views) + views) % views, c)];
            if (!cubicBeta) return At(v) + f * (At(v + 1) - At(v));
            double[] w = Keys(f);
            return w[0] * At(v - 1) + w[1] * At(v) + w[2] * At(v + 1) + w[3] * At(v + 2);
        }
        System.Threading.Tasks.Parallel.For(0, par.Views, j =>
        {
            for (int i = 0; i < par.Bins; i++)
            {
                double gamma = Math.Asin(Math.Clamp((i - half) * par.BinSpacingMm / r, -1, 1));
                int k = Array.BinarySearch(gs, gamma); int k0 = Math.Clamp(k >= 0 ? k : ~k - 1, 1, gs.Length - 3);
                double f = (gamma - gs[k0]) / (gs[k0 + 1] - gs[k0]);
                double Sample(int kk) => Read(merged[kk].C, j * taps.ViewStep + merged[kk].Add);
                double val;
                if (!cubicGamma) val = (1 - f) * Sample(k0) + f * Sample(k0 + 1);
                else { double[] w = Keys(Math.Clamp(f, 0, 1)); val = w[0] * Sample(k0 - 1) + w[1] * Sample(k0) + w[2] * Sample(k0 + 1) + w[3] * Sample(k0 + 2); }
                par.Values[par.Index(0, j, i)] = (float)val;
            }
        });
        return par;
    }
    /// <summary>Raised-cosine low-pass of the slice: flat to <paramref name="lpCm"/> − 1.5 lp/cm, zero above <paramref name="lpCm"/> + 1.5 (radial).</summary>
    private static void LowPass(float[] img, ReconstructionGrid g, double lpCm)
    {
        int n = g.Matrix;
        double water = MuWater;
        var a = new Complex[n, n];
        for (int r = 0; r < n; r++) for (int c = 0; c < n; c++) a[r, c] = img[r * n + c] - water;
        Fft2(a, n);
        for (int r = 0; r < n; r++)
            for (int c = 0; c < n; c++)
            {
                int kr = r <= n / 2 ? r : r - n, kc = c <= n / 2 ? c : c - n;
                double f = Math.Sqrt(kr * kr + kc * kc) / (n * g.PixelSpacingMm) * 10.0;
                double w = f <= lpCm - 1.5 ? 1.0 : f >= lpCm + 1.5 ? 0.0 : 0.5 * (1 + Math.Cos(Math.PI * (f - lpCm + 1.5) / 3.0));
                a[r, c] = Complex.Conjugate(a[r, c] * w);
            }
        Fft2(a, n); // inverse via conjugation
        for (int r = 0; r < n; r++) for (int c = 0; c < n; c++) img[r * n + c] = (float)Math.Max(0.0, Complex.Conjugate(a[r, c]).Real / (n * n) + water);
    }
    private static void Project(ParallelSinogram layout, ReconstructionGrid g, float[] mu)
    {
        var p = new ParallelJosephProjector(layout, g);
        double[] img = mu.Select(v => (double)v).ToArray();
        System.Threading.Tasks.Parallel.For(0, layout.Views, () => new double[layout.Bins], (j, _, bins) =>
        {
            Array.Clear(bins);
            p.ForwardView(img, j, bins);
            long q = layout.Index(0, j, 0);
            for (int i = 0; i < layout.Bins; i++) layout.Values[q + i] = (float)bins[i];
            return bins;
        }, _ => { });
    }

    private static float[] Hu(float[] mu) => mu.Select(v => (float)((v / MuWater - 1.0) * 1000.0)).ToArray();

    private static bool[] BrainMask(float[] mu)
    {
        float[] hu = Hu(mu);
        var mask = new bool[hu.Length];
        for (int r = 3; r < M - 3; r++)
            for (int c = 3; c < M - 3; c++)
            {
                bool all = true;
                for (int dr = -3; dr <= 3 && all; dr++)
                    for (int dc = -3; dc <= 3 && all; dc++)
                        all = hu[(r + dr) * M + c + dc] is > 10 and < 70;
                mask[r * M + c] = all;
            }
        return mask;
    }

    /// <summary>Centroid of the brain pixels (the posterior fossa slice is mostly cerebellum).</summary>
    private static (int, int) PosteriorFossaCentre(bool[] brain)
    {
        double sx = 0, sy = 0;
        int n = 0;
        for (int i = 0; i < brain.Length; i++)
            if (brain[i]) { sx += i % M; sy += i / M; n++; }
        return n == 0 ? (M / 2, M / 2) : ((int)(sx / n), (int)(sy / n));
    }

    /// <summary>RMS (HU) of the 3–6 lp/cm band in a box (Hann-windowed) and the frequency of the strongest band component.</summary>
    private static (double Band, double PeakLpCm) BandPower(float[] d, int cx, int cy, int n, double ps)
    {
        var f = new Complex[n, n];
        for (int r = 0; r < n; r++)
            for (int c = 0; c < n; c++)
            {
                int rr = Math.Clamp(cy - n / 2 + r, 0, M - 1), cc = Math.Clamp(cx - n / 2 + c, 0, M - 1);
                double w = Math.Sin(Math.PI * (r + 0.5) / n) * Math.Sin(Math.PI * (c + 0.5) / n);
                f[r, c] = d[rr * M + cc] * w;
            }
        Fft2(f, n);
        double band = 0, best = 0, peak = 0, wPow = 0;
        for (int r = 0; r < n; r++)
            for (int c = 0; c < n; c++)
            {
                double w = Math.Sin(Math.PI * (r + 0.5) / n) * Math.Sin(Math.PI * (c + 0.5) / n);
                wPow += w * w;
            }
        for (int r = 0; r < n; r++)
            for (int c = 0; c < n; c++)
            {
                int kr = r <= n / 2 ? r : r - n, kc = c <= n / 2 ? c : c - n;
                double lpcm = Math.Sqrt(kr * kr + kc * kc) / (n * ps) * 10.0;
                double p = f[r, c].Magnitude * f[r, c].Magnitude;
                if (lpcm is >= 3 and <= 6)
                {
                    band += p;
                    if (p > best) { best = p; peak = lpcm; }
                }
            }
        return (Math.Sqrt(band / (n * n) / wPow), peak);
    }

    private static void Fft2(Complex[,] a, int n)
    {
        var line = new Complex[n];
        for (int r = 0; r < n; r++) { for (int c = 0; c < n; c++) line[c] = a[r, c]; Fft(line); for (int c = 0; c < n; c++) a[r, c] = line[c]; }
        for (int c = 0; c < n; c++) { for (int r = 0; r < n; r++) line[r] = a[r, c]; Fft(line); for (int r = 0; r < n; r++) a[r, c] = line[r]; }
    }

    private static void Fft(Complex[] x)
    {
        int n = x.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) (x[i], x[j]) = (x[j], x[i]);
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            Complex w = Complex.FromPolarCoordinates(1, -2 * Math.PI / len);
            for (int i = 0; i < n; i += len)
            {
                Complex u = 1;
                for (int k = 0; k < len / 2; k++, u *= w)
                {
                    Complex a = x[i + k], b = x[i + k + len / 2] * u;
                    x[i + k] = a + b;
                    x[i + k + len / 2] = a - b;
                }
            }
        }
    }

    private static void Write(string dir, string name, float[] values)
    {
        var bytes = new byte[values.Length * sizeof(float)];
        Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
        File.WriteAllBytes(Path.Combine(dir, name + ".f32"), bytes);
    }
}
