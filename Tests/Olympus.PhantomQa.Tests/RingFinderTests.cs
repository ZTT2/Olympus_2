using Olympus.PhantomQa.Ct;
using Olympus.Simulation.Physics.Ct;

namespace Olympus.PhantomQa.Tests;

/// <summary>The ring artifact finder (B5.02) on a painted water cylinder with a ring of known radius, width, amplitude and centre.</summary>
public class RingFinderTests
{
    private const int Size = 320;
    private const double Spacing = 0.8;

    /// <summary>A water cylinder (radius 100 mm at (5, −3)) with cupping and noise; rings of (radius, amplitude HU, FWHM mm) about the rotation centre (−2, 4).</summary>
    private static CtImageVolume Water(double noiseSd, params (double Radius, double Amplitude, double Fwhm)[] rings) => Water(noiseSd, 0, rings);

    private static CtImageVolume Water(double noiseSd, double shiftX, params (double Radius, double Amplitude, double Fwhm)[] rings)
    {
        double first = -(Size - 1) / 2.0 * Spacing;
        var random = new Random(11);
        var values = new float[3 * Size * Size];
        for (int s = 0; s < 3; s++)
            for (int row = 0; row < Size; row++)
                for (int col = 0; col < Size; col++)
                {
                    double x = first + col * Spacing, y = first + row * Spacing;
                    double px = x - 5 - shiftX, py = y + 3;
                    bool inside = px * px + py * py <= 100 * 100;
                    double noise = noiseSd * Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
                    double hu = 2 - 8 * (px * px + py * py) / (100 * 100) + noise;   // cupping
                    double rr = Math.Sqrt((x + 2) * (x + 2) + (y - 4) * (y - 4));
                    foreach (var (radius, amplitude, fwhm) in rings)
                    {
                        double sigma = fwhm / 2.355;
                        hu += amplitude * Math.Exp(-0.5 * Math.Pow((rr - radius) / sigma, 2));
                    }
                    values[(s * Size + row) * Size + col] = inside ? (float)hu : -1000f;
                }
        return new CtImageVolume
        {
            Columns = Size, Rows = Size, PixelSpacingMm = Spacing, SliceThicknessMm = 1.25, FirstPixelCentreMm = (first, first),
            SliceCentresZMm = [0.0, 1.25, 2.5], Hu = values, Method = "FBP", Kernel = "Sharp",
        };
    }

    private static readonly Circle Phantom = new(5, -3, 100);

    [Fact]
    public void A_phantom_far_off_the_image_centre_still_has_its_ring_found_about_the_image_centre()
    {
        // the phantom's centre is 37 mm from the rotation centre (the image centre, give or take 4 mm), beyond the 16 mm search
        var scan = RingFinder.Find(Water(2, 35, (40, 6, 2.0)), 1, new Circle(40, -3, 100), 1.5, TestContext.Current.CancellationToken);

        var ring = Assert.Single(scan.Rings);
        Assert.InRange(ring.RadiusMm, 39.2, 40.8);
        Assert.InRange(scan.CentreXMm, -4, 0);
        Assert.True(scan.PhantomBeyondSearch);
        Assert.False(RingFinder.Find(Water(3), 1, Phantom, 1.5, TestContext.Current.CancellationToken).PhantomBeyondSearch);
    }

    [Fact]
    public void A_ring_about_the_rotation_centre_is_found_with_its_radius_width_and_amplitude()
    {
        var scan = RingFinder.Find(Water(3, (40, 4, 2.0)), 1, Phantom, 1.5, TestContext.Current.CancellationToken);

        var ring = Assert.Single(scan.Rings);
        Assert.InRange(ring.RadiusMm, 39.2, 40.8);
        Assert.InRange(ring.AmplitudeHu, 2.8, 4.6);
        Assert.InRange(ring.WidthMm, 1.2, 3.6);
        // the centre search moved from the phantom's centre (5, −3) to the ring's (−2, 4)
        Assert.InRange(scan.CentreXMm, -4, 0);
        Assert.InRange(scan.CentreYMm, 2, 6);
    }

    [Fact]
    public void A_negative_ring_and_two_rings_are_told_apart()
    {
        var scan = RingFinder.Find(Water(3, (25, -4, 2.0), (60, 5, 2.4)), 1, Phantom, 1.5, TestContext.Current.CancellationToken);

        Assert.Equal(2, scan.Rings.Count);
        var inner = scan.Rings.OrderBy(r => r.RadiusMm).First();
        Assert.InRange(inner.RadiusMm, 24.2, 25.8);
        Assert.True(inner.AmplitudeHu < 0);
        Assert.InRange(scan.Rings.Max(r => r.RadiusMm), 59.2, 60.8);
    }

    [Fact]
    public void A_clean_cupped_water_image_has_no_rings()
    {
        var scan = RingFinder.Find(Water(3), 1, Phantom, 1.5, TestContext.Current.CancellationToken);

        Assert.Empty(scan.Rings);
        Assert.True(scan.ThresholdHu >= 1.5);
    }

    [Fact]
    public void The_channel_is_the_radius_over_the_pitch_at_the_isocentre()
    {
        // 1 mm detector elements at SID 541 and SDD 949 are 0.57 mm at the isocentre: a ring at 100 mm lies about 175 channels from the centre
        Assert.Equal(949 * Math.Asin(100 / 541.0), RingFinder.ChannelOffset(100, 1.0, 541, 949), 1);
    }

    [Fact]
    public void The_water_analysis_adds_the_rings_with_their_circles_and_the_channel_when_the_geometry_is_typed()
    {
        var analyzer = new WaterCtAnalyzer();
        var typed = new PhantomAnalysisSettings(WaterCtAnalyzer.DailyPreset, new Dictionary<string, int>())
        {
            Parameters = new Dictionary<string, double>
            {
                [WaterCtAnalyzer.DetectorPitchParameter] = 1.0, [WaterCtAnalyzer.SidParameter] = 541, [WaterCtAnalyzer.SddParameter] = 949,
            },
        };

        var result = analyzer.Analyse(PhantomAnalysisInputs.Of(WaterCtAnalyzer.AxialRole, AcrPainter.Series(Water(3, (40, 4, 2.0)))), typed, TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Metrics.Single(m => m.Test == WaterCtAnalyzer.RingCountTest).Measured);
        var ring = result.Metrics.Single(m => m.Test == WaterCtAnalyzer.RingTest(1));
        Assert.InRange(ring.Measured!.Value, 39.2, 40.8);
        Assert.Contains("channel", ring.Detail);
        Assert.Contains(result.Rois, r => r.Id == "ring-1" && Math.Abs(r.RadiusMm - 40) < 1);
        // the existing results are still there
        Assert.Contains(result.Metrics, m => m.Test == WaterCtAnalyzer.WaterTest);
        Assert.Contains(result.Metrics, m => m.Test == WaterCtAnalyzer.ArtifactsTest && m.Manual);
    }
}
