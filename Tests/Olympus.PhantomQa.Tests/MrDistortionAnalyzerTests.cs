using Olympus.PhantomQa.Mr;

namespace Olympus.PhantomQa.Tests;

/// <summary>
/// The MR distortion map (B4.05) on a painted 3D grid phantom whose control points sit at a known warp: a 20 mm grid of Gaussian markers
/// (σ 1.4 mm) placed off isocentre and turned a little, each moved by a gradient-non-linearity-like warp d(p) = k·|p|²·p (1 mm at
/// 100 mm from the isocentre, growing with the cube of the distance). The analysis must find every point, take out the set-up shift
/// and rotation, and recover each point's distortion to a fraction of a voxel (2 mm voxels).
/// </summary>
public class MrDistortionAnalyzerTests
{
    private const double Voxel = 2.0, Grid = 20.0, K = 1e-6;
    private static readonly MrDistortionAnalyzer Analyzer = new();
    private static readonly double[] Shift = [3.3, -2.1, 1.7];
    private const double TurnDeg = 1.5;

    private static double[] Warp(double[] p)
    {
        double r2 = p[0] * p[0] + p[1] * p[1] + p[2] * p[2];
        return [K * r2 * p[0], K * r2 * p[1], K * r2 * p[2]];
    }

    /// <summary>Where node (i, j, k) of the phantom sits when set up (shifted and turned about z), before the warp.</summary>
    private static double[] SetUp(int i, int j, int k)
    {
        double a = TurnDeg * Math.PI / 180, x = Grid * i, y = Grid * j;
        return [Math.Cos(a) * x - Math.Sin(a) * y + Shift[0], Math.Sin(a) * x + Math.Cos(a) * y + Shift[1], Grid * k + Shift[2]];
    }

    /// <summary>
    /// The painted series: <paramref name="nx"/> × <paramref name="nx"/> axial slices of 2 mm, <paramref name="nz"/> of them, nodes
    /// −<paramref name="half"/>…+<paramref name="half"/> in x and y and −<paramref name="halfZ"/>…+<paramref name="halfZ"/> in z.
    /// </summary>
    private static QaSeries Painted(int nx = 140, int nz = 70, int half = 6, int halfZ = 2, bool dark = false, double noise = 4, string imageType = "ORIGINAL\\PRIMARY\\M\\DIS3D")
    {
        double x0 = -(nx - 1) / 2.0 * Voxel, z0 = -(nz - 1) / 2.0 * Voxel, sigma = 1.4;
        var volume = new float[nx * nx * nz];
        var random = new Random(7);
        for (int i = 0; i < volume.Length; i++)
        {
            // Box–Muller noise on a slowly shaded background (coil shading, bright on the left)
            double g = Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
            int col = i % nx;
            volume[i] = (float)((dark ? 900 : 40) * (1 + 0.3 * col / nx) + noise * g);
        }
        for (int i = -half; i <= half; i++)
            for (int j = -half; j <= half; j++)
                for (int k = -halfZ; k <= halfZ; k++)
                {
                    var n = SetUp(i, j, k);
                    var d = Warp(n);
                    double px = n[0] + d[0], py = n[1] + d[1], pz = n[2] + d[2];
                    double amplitude = (dark ? -800 : 1000) * (1 - 0.4 * Math.Abs(i) / half);
                    int ci = (int)Math.Round((px - x0) / Voxel), cj = (int)Math.Round((py - x0) / Voxel), ck = (int)Math.Round((pz - z0) / Voxel);
                    for (int kk = ck - 4; kk <= ck + 4; kk++)
                        for (int jj = cj - 4; jj <= cj + 4; jj++)
                            for (int ii = ci - 4; ii <= ci + 4; ii++)
                            {
                                if (ii < 0 || jj < 0 || kk < 0 || ii >= nx || jj >= nx || kk >= nz) continue;
                                double dx = x0 + ii * Voxel - px, dy = x0 + jj * Voxel - py, dz = z0 + kk * Voxel - pz;
                                volume[(kk * nx + jj) * nx + ii] += (float)(amplitude * Math.Exp(-(dx * dx + dy * dy + dz * dz) / (2 * sigma * sigma)));
                            }
                }
        var slices = new List<QaSlice>();
        for (int k = 0; k < nz; k++)
            slices.Add(new QaSlice(volume.AsSpan(k * nx * nx, nx * nx).ToArray(), nx, nx, Voxel, Voxel, [x0, x0, z0 + k * Voxel], [1, 0, 0, 0, 1, 0], nz - 1 - k));
        var attributes = new Dictionary<string, string> { [QaAttributes.ImageType] = imageType, [QaAttributes.Manufacturer] = "SIEMENS" };
        return new QaSeries("MR", string.Empty, slices, attributes);
    }

    private static PhantomAnalysisResult Analyse(QaSeries series, params (QaOption Option, double Value)[] options) =>
        Analyzer.Analyse(PhantomAnalysisInputs.Of(MrDistortionAnalyzer.VolumeRole, series),
            PhantomAnalysisSettings.For(MrDistortionAnalyzer.Preset) with { Options = options.ToDictionary(o => o.Option.Id, o => o.Value) },
            TestContext.Current.CancellationToken);

    private static QaMetric Metric(PhantomAnalysisResult r, string test) => r.Metrics.Single(m => m.Test == test);

    /// <summary>The true distortion magnitudes of the nodes within <paramref name="radius"/> of the isocentre.</summary>
    private static List<double> TrueWithin(double radius, int half = 6, int halfZ = 2)
    {
        var values = new List<double>();
        for (int i = -half; i <= half; i++)
            for (int j = -half; j <= half; j++)
                for (int k = -halfZ; k <= halfZ; k++)
                {
                    var n = SetUp(i, j, k);
                    if (Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]) <= radius)
                    {
                        var d = Warp(n);
                        values.Add(Math.Sqrt(d[0] * d[0] + d[1] * d[1] + d[2] * d[2]));
                    }
                }
        return values;
    }

    [Fact]
    public void Every_point_is_found_and_its_distortion_is_the_known_warp()
    {
        var series = Painted();
        var stack = MrStack.From(series);
        var markers = GridMarkerFinder.Find(stack, Grid, darkMarkers: false, TestContext.Current.CancellationToken);
        Assert.Equal(13 * 13 * 5, markers.Count);
        var fit = GridLattice.Match(markers, Grid, isocentre: true, MrDistortionAnalyzer.FitRadiusMm, [0, 0, 0]);
        Assert.Equal(13 * 13 * 5, fit.Points.Count);
        Assert.Equal(TurnDeg, fit.RotationDeg, 0.1);
        foreach (var p in fit.Points)
        {
            var truth = Warp(p.Nominal);
            Assert.True(Math.Abs(p.Dx - truth[0]) < 0.2 && Math.Abs(p.Dy - truth[1]) < 0.2 && Math.Abs(p.Dz - truth[2]) < 0.2,
                $"Node {p.I},{p.J},{p.K}: measured ({p.Dx:0.00}, {p.Dy:0.00}, {p.Dz:0.00}), true ({truth[0]:0.00}, {truth[1]:0.00}, {truth[2]:0.00})");
        }
    }

    [Fact]
    public void Each_DSV_reports_the_known_maximum_and_mean()
    {
        var result = Analyse(Painted(), (MrDistortionAnalyzer.Dsv1, 200), (MrDistortionAnalyzer.Dsv2, 240), (MrDistortionAnalyzer.Dsv3, 0));
        var inner = TrueWithin(100);
        Assert.Equal(inner.Max(), Metric(result, MrDistortionAnalyzer.DsvTest(200, "max")).Measured!.Value, 0.15);
        Assert.Equal(inner.Average(), Metric(result, MrDistortionAnalyzer.DsvTest(200, "mean")).Measured!.Value, 0.05);
        var outer = TrueWithin(120);
        Assert.Equal(outer.Max(), Metric(result, MrDistortionAnalyzer.DsvTest(240, "max")).Measured!.Value, 0.2);
        Assert.InRange(result.Readings[MrDistortionAnalyzer.DsvReading(1, "points")], inner.Count - 2, inner.Count + 2);
        Assert.DoesNotContain(result.Metrics, m => m.Test.StartsWith("dsv-400", StringComparison.Ordinal));
        Assert.Equal(TurnDeg, Metric(result, MrDistortionAnalyzer.RotationTest).Measured!.Value, 0.1);
        Assert.Equal(Math.Sqrt(Shift[0] * Shift[0] + Shift[1] * Shift[1] + Shift[2] * Shift[2]), Metric(result, MrDistortionAnalyzer.OffsetTest).Measured!.Value, 0.3);
    }

    [Fact]
    public void Each_axial_plane_of_the_grid_gets_a_map_with_one_cell_per_point()
    {
        var result = Analyse(Painted());
        Assert.Equal(5, result.Maps.Count);
        var middle = result.Maps[2];
        Assert.Equal(13, middle.Rows.Count);
        Assert.Equal(13, middle.Columns.Count);
        Assert.All(middle.Values, row => Assert.All(row, v => Assert.NotNull(v)));
        // the centre point barely moves; a corner point of the plane moves most
        Assert.True(middle.Values[6][6] < 0.2);
        Assert.True(middle.Values[0][0] > 2);
        Assert.Equal(1, middle.GoodUpTo);
        Assert.Equal(2, middle.WarnUpTo);
    }

    [Fact]
    public void Dark_markers_in_a_fluid_filled_phantom_are_found_too()
    {
        var series = Painted(nx: 100, nz: 40, half: 4, halfZ: 1, dark: true);
        var result = Analyse(series, (MrDistortionAnalyzer.Markers, 1), (MrDistortionAnalyzer.Dsv1, 150));
        Assert.Equal(9 * 9 * 3, (int)Metric(result, MrDistortionAnalyzer.PointsTest).Measured!.Value);
        var inner = TrueWithin(75, half: 4, halfZ: 1);
        Assert.Equal(inner.Max(), Metric(result, MrDistortionAnalyzer.DsvTest(150, "max")).Measured!.Value, 0.15);
    }

    [Fact]
    public void The_extent_leaves_out_points_beyond_the_phantom_and_counts_the_expected_ones()
    {
        // a 160 mm grid (9 nodes) in x and y and 80 mm (5 nodes) in z: the outer ring of the painted 13 × 13 is not the phantom's
        var result = Analyse(Painted(), (MrDistortionAnalyzer.ExtentX, 160), (MrDistortionAnalyzer.ExtentY, 160), (MrDistortionAnalyzer.ExtentZ, 80),
            (MrDistortionAnalyzer.Dsv1, 200));
        Assert.Equal(9 * 9 * 5, (int)Metric(result, MrDistortionAnalyzer.PointsTest).Measured!.Value);
        Assert.Contains("of the", Metric(result, MrDistortionAnalyzer.DsvTest(200, "max")).Detail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ORIGINAL\\PRIMARY\\M\\DIS3D", 0, DistortionCorrection.ThreeD)]
    [InlineData("ORIGINAL\\PRIMARY\\M\\DIS2D\\NORM", 0, DistortionCorrection.TwoD)]
    [InlineData("ORIGINAL\\PRIMARY\\M\\ND", 0, DistortionCorrection.Off)]
    [InlineData("ORIGINAL\\PRIMARY\\OTHER", 0, DistortionCorrection.Unknown)]
    [InlineData("ORIGINAL\\PRIMARY\\M\\DIS3D", 2, DistortionCorrection.TwoD)]
    public void The_vendor_correction_comes_from_the_header_unless_the_user_sets_it(string imageType, int choice, DistortionCorrection expected)
    {
        var series = new QaSeries("MR", string.Empty, [], new Dictionary<string, string> { [QaAttributes.ImageType] = imageType, [QaAttributes.Manufacturer] = "SIEMENS" });
        Assert.Equal(expected, MrDistortionAnalyzer.CorrectionOf(series, choice).Value);
    }

    [Fact]
    public void The_correction_is_kept_in_the_readings_and_said_in_the_notes()
    {
        var result = Analyse(Painted(nx: 100, nz: 40, half: 4, halfZ: 1, imageType: "ORIGINAL\\PRIMARY\\M\\DIS2D"));
        Assert.Equal((double)(int)DistortionCorrection.TwoD, result.Readings[MrDistortionAnalyzer.CorrectionReading]);
        Assert.Contains(result.Fit.Notes, n => n.Contains("2D", StringComparison.Ordinal));
    }

    [Fact]
    public void Too_few_slices_or_too_few_points_say_why()
    {
        var series = Painted(nx: 60, nz: 3, half: 1, halfZ: 0);
        Assert.NotNull(Analyzer.CanAnalyse(series));
        var ct = new QaSeries("CT", "HU", series.Slices, series.Attributes);
        Assert.NotNull(Analyzer.CanAnalyse(ct));
        var blank = Painted(nx: 60, nz: 10, half: 0, halfZ: 0);
        Assert.Throws<PhantomAnalysisException>(() => Analyse(blank));
    }

    [Fact]
    public void A_grid_series_description_chooses_the_distortion_map()
    {
        Assert.Equal(MrDistortionAnalyzer.AnalyzerId, PhantomAnalyzers.Choose("MR", "3D T1 GRID phantom")?.Id);
        Assert.Equal(AcrMriLargeAnalyzer.AnalyzerId, PhantomAnalyzers.Choose("MR", "ACR T1")?.Id);
    }

    [Fact]
    public void Horn_rotation_recovers_a_known_turn()
    {
        double a = 10 * Math.PI / 180;
        double[,] r = { { Math.Cos(a), -Math.Sin(a), 0 }, { Math.Sin(a), Math.Cos(a), 0 }, { 0, 0, 1 } };
        double[][] pts = [[1, 0, 0], [0, 2, 0], [0, 0, 3], [-1, -1, 1], [2, -1, -2]];
        var h = new double[3, 3];
        foreach (var p in pts)
        {
            double[] q = [r[0, 0] * p[0] + r[0, 1] * p[1], r[1, 0] * p[0] + r[1, 1] * p[1], p[2]];
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++) h[i, j] += p[i] * q[j];
        }
        var found = GridLattice.HornRotation(h);
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++) Assert.Equal(r[i, j], found[i, j], 6);
    }
}
