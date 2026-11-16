using System.Globalization;
using System.Text;
using Olympus.Simulation.Physics.Ct;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.9a (explicit): the noise variance map against 64 seeded noise realisations of the generic unit (Realistic geometry: 1000
/// views, quarter offset; 120 kV, 100 mAs, 5 mm, electronic noise on), FBP with the Standard kernel on 256² over 250 mm. Phantom: a
/// 200 mm water-like cylinder with a denser 30 mm insert off centre, noise-free fan sinogram from the closed-form chords. In each ROI
/// (≥ 300 pixels; centre, off-centre, insert, air) the map's SD (√ of the mean map variance) must lie within 4 standard errors of the
/// empirical SD (per-pixel variance over the realisations, averaged over the ROI; its standard error from the spread of the 64
/// per-realisation ROI values, which carries the pixels' correlation). The SDs with the rebinning covariance and with the backprojection
/// interpolation covariance left out are reported beside it.
/// </summary>
public class NoiseVarianceMapPhysicsTests
{
    private const int Realisations = 64;
    private const int Views = 1000;
    private const int Matrix = 256;
    private const double Kv = 120, MAs = 100, SliceMm = 5;
    private const double MuWaterPerMm = 0.019; // water-like at the 120 kV effective energy (the quanta tables read p as water path)
    private const double MuInsertExtraPerMm = 0.02;
    private const double RoiRadiusMm = 10.0;
    private const int MinimumRoiPixels = 300;
    private const double StandardErrors = 4.0;
    private const ulong FirstSeed = 5900;

    private static readonly Disc[] Phantom = [new(0, 0, 100, MuWaterPerMm), new(50, 30, 15, MuInsertExtraPerMm)];

    private static readonly (string Name, double X, double Y)[] Rois =
        [("centre", 0, 0), ("x +60", 60, 0), ("y -70", 0, -70), ("(-55, 45)", -55, 45), ("insert", 50, 30), ("air", 0, 113)];

    [Fact(Explicit = true)]
    public void Map_sd_is_within_four_standard_errors_of_64_realisations()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        FanBeamGeometry g = UnitGeometry(Views);
        var grid = ReconstructionGrid.ForFieldOfView(Matrix, Fbp.DefaultFieldOfViewMm);
        DetectorQuanta quanta = DetectorQuanta.Build(CtBeam.ForUnit(Unit, Kv), g, EnergyIntegratingDetector.GenericGos, AntiScatterGrid.GenericCt(1.0));
        Sinogram mean = FanSinogram(g, Phantom);
        var settings = new NoiseSettings(MAs, SliceMm, FirstSeed, EnergyIntegratingDetector.GenericGos.ElectronicNoiseSigmaCounts);

        var images = new float[Realisations][];
        for (int r = 0; r < Realisations; r++)
        {
            Sinogram noisy = QuantumNoise.Apply(mean, quanta, settings with { Seed = FirstSeed + (ulong)r }, 0, ct);
            images[r] = Fbp.ReconstructMu(noisy, g, FbpKernel.Standard, grid, cancellationToken: ct);
        }

        Sinogram variance = NoiseVarianceMap.FanVariance(mean, quanta, settings, 0, ct);
        (int bins, double ds) = NoiseVarianceMap.ParallelSampling(g);
        double[] response = RampFilter.Response(bins, ds, FbpKernel.Standard);
        float[] map = NoiseVarianceMap.Compute(variance, g, FbpKernel.Standard, grid, 0, ct);
        float[] noRebin = NoiseVarianceMap.Compute(variance, g, response, grid, new NoiseMapTerms(false, true), 0, ct);
        float[] noInterpolation = NoiseVarianceMap.Compute(variance, g, response, grid, new NoiseMapTerms(true, false), 0, ct);

        CultureInfo c = CultureInfo.InvariantCulture;
        var report = new StringBuilder(string.Create(c,
            $"5.9a noise map vs {Realisations} realisations (HU at μ {MuWaterPerMm}/mm): ROI, pixels, empirical SD ± SE, map SD (z), without rebin cov, without interp cov\n"));
        var failures = new List<string>();
        foreach ((string name, double x, double y) in Rois)
        {
            int[] pixels = RoiPixels(grid, x, y);
            Assert.True(pixels.Length >= MinimumRoiPixels, $"{name}: {pixels.Length} pixels");
            (double sd, double se) = EmpiricalSd(images, pixels);
            double mapSd = MapSd(map, pixels), z = (mapSd - sd) / se;
            report.AppendLine(string.Create(c,
                $"{name,-10} {pixels.Length,4}  {Hu(sd),7:F3} ± {Hu(se):F3}  {Hu(mapSd),7:F3} ({z,5:F2})  {Hu(MapSd(noRebin, pixels)),7:F3} ({MapSd(noRebin, pixels) / sd - 1,6:P1})  {Hu(MapSd(noInterpolation, pixels)),7:F3} ({MapSd(noInterpolation, pixels) / sd - 1,6:P1})"));
            if (Math.Abs(z) > StandardErrors) failures.Add(name);
        }
        TestContext.Current.TestOutputHelper?.WriteLine(report.ToString());
        Assert.True(failures.Count == 0, $"outside {StandardErrors} SE: {string.Join(", ", failures)}\n{report}");
    }

    private static double Hu(double muSd) => 1000.0 * muSd / MuWaterPerMm;

    private static int[] RoiPixels(ReconstructionGrid grid, double x, double y)
    {
        var list = new List<int>();
        for (int row = 0; row < grid.Matrix; row++)
            for (int col = 0; col < grid.Matrix; col++)
            {
                double dx = grid.X(col) - x, dy = grid.Y(row) - y;
                if (dx * dx + dy * dy < RoiRadiusMm * RoiRadiusMm) list.Add(row * grid.Matrix + col);
            }
        return list.ToArray();
    }

    private static double MapSd(float[] map, int[] pixels) => Math.Sqrt(pixels.Average(i => (double)map[i]));

    /// <summary>
    /// SD from the per-pixel variance over realisations (unbiased: × n/(n − 1)), averaged over the ROI, and its standard error from the
    /// n per-realisation ROI means of the squared deviations (SE(SD) = SE(variance)/(2·SD)).
    /// </summary>
    private static (double Sd, double Se) EmpiricalSd(float[][] images, int[] pixels)
    {
        int n = images.Length;
        var pixelMean = new double[pixels.Length];
        for (int p = 0; p < pixels.Length; p++) pixelMean[p] = images.Average(img => (double)img[pixels[p]]);
        var perRealisation = new double[n];
        for (int r = 0; r < n; r++)
        {
            double sum = 0.0;
            for (int p = 0; p < pixels.Length; p++)
            {
                double d = images[r][pixels[p]] - pixelMean[p];
                sum += d * d;
            }
            perRealisation[r] = sum / pixels.Length * n / (n - 1);
        }
        double variance = perRealisation.Average();
        double seVariance = Math.Sqrt(perRealisation.Sum(v => (v - variance) * (v - variance)) / (n - 1) / n);
        double sd = Math.Sqrt(variance);
        return (sd, seVariance / (2.0 * sd));
    }
}
