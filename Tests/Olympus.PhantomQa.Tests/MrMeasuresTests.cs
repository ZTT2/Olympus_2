using Olympus.PhantomQa.Mr;

namespace Olympus.PhantomQa.Tests;

/// <summary>The ACR MRI measures on painted images with known answers (ADD-015 Phase 4).</summary>
public class MrMeasuresTests
{
    private const int Size = 256;
    private const double Spacing = 0.9765625, Water = 1000;

    /// <summary>A 256² image (250 mm field of view) of the 190 mm phantom, centred at (cx, cy) mm from the image centre, painted by <paramref name="inside"/> (signal at x, y mm from the phantom centre).</summary>
    private static MrPlane Paint(Func<double, double, double> inside, double cx = 0, double cy = 0, double diameter = MrMeasures.DiameterMm,
        Func<double, double, double>? outside = null)
    {
        var v = new float[Size * Size];
        double half = (Size - 1) / 2.0;
        for (int r = 0; r < Size; r++)
            for (int c = 0; c < Size; c++)
            {
                // 4 × 4 sub-samples: a pixel on an edge takes its share of signal, as a scanner's does
                double sum = 0;
                for (int i = 0; i < 4; i++)
                    for (int j = 0; j < 4; j++)
                    {
                        double x = (c - half + (i + 0.5) / 4 - 0.5) * Spacing - cx, y = (r - half + (j + 0.5) / 4 - 0.5) * Spacing - cy;
                        sum += x * x + y * y <= diameter * diameter / 4 ? inside(x, y) : outside?.Invoke(x + cx, y + cy) ?? 0;
                    }
                v[r * Size + c] = (float)(sum / 16);
            }
        return new MrPlane(v, Size, Size, Spacing, Spacing);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(7, -5)]
    public void The_diameter_is_the_phantom_width_at_half_signal(double cx, double cy)
    {
        var p = Paint((_, _) => Water, cx, cy, diameter: 191);
        foreach (double angle in new[] { 0.0, 90, 45, 135 }) Assert.InRange(MrMeasures.Diameter(p, angle)!.Value, 190.6, 191.4);
    }

    [Fact]
    public void Slice_thickness_comes_from_the_two_ramps()
    {
        // insert: 12 mm dark band across the centre; ramps 1 mm high at y = −3 and +3 mm, 55 and 45 mm long
        var p = Paint((x, y) => Math.Abs(y) > 6 ? Water
            : Math.Abs(y + 3) < 0.5 && Math.Abs(x) < 27.5 ? Water * 0.8
            : Math.Abs(y - 3) < 0.5 && Math.Abs(x - 4) < 22.5 ? Water * 0.8 : 0);
        var ramps = MrMeasures.Ramps(p)!.Value;
        Assert.InRange(ramps.Top, 54, 56);
        Assert.InRange(ramps.Bottom, 44, 46);
        double thickness = MrMeasures.RampFactor * ramps.Top * ramps.Bottom / (ramps.Top + ramps.Bottom);
        Assert.InRange(thickness, 4.9, 5.0); // 0.2 × 55 × 45 ÷ 100 = 4.95
    }

    [Fact]
    public void The_wedge_bars_give_a_signed_length_difference()
    {
        // two 5 mm wide dark bars from the top edge, left 33 mm and right 36 mm long (the phantom's top is at y = −95)
        var p = Paint((x, y) => x is > -5.5 and < -0.5 && y < -95 + 33 || x is > 0.5 and < 5.5 && y < -95 + 36 ? 0 : Water);
        var bars = MrMeasures.WedgeBars(p)!.Value;
        Assert.InRange(bars.Right - bars.Left, 2.5, 3.5);
    }

    [Fact]
    public void A_wedge_bar_too_short_to_find_is_missing_not_a_pass()
    {
        // left bar 33 mm, right bar 8 mm: the right side has no bar, so the reading is missing rather than the left bar read twice
        var p = Paint((x, y) => x is > -5.5 and < -0.5 && y < -95 + 33 || x is > 0.5 and < 5.5 && y < -95 + 8 ? 0 : Water);
        Assert.Null(MrMeasures.WedgeBars(p));
    }

    [Fact]
    public void A_much_shorter_wedge_bar_fails_the_slice_position()
    {
        // left 33 mm, right 20 mm: right − left ≈ −13 mm, well over the 5 mm limit
        var p = Paint((x, y) => x is > -5.5 and < -0.5 && y < -95 + 33 || x is > 0.5 and < 5.5 && y < -95 + 20 ? 0 : Water);
        var bars = MrMeasures.WedgeBars(p)!.Value;
        Assert.InRange(bars.Right - bars.Left, -13.5, -12.5);
    }

    [Theory]
    [InlineData("1.5", false)]
    [InlineData("2.89", true)]
    [InlineData("3", true)]
    public void The_protocol_family_follows_the_field_strength(string tesla, bool threeTesla)
    {
        var series = new QaSeries("MR", string.Empty, [], new Dictionary<string, string> { [QaAttributes.MagneticFieldStrengthT] = tesla });
        Assert.Equal(threeTesla ? Olympus.Simulation.Criteria.ProtocolFamily.MrThreeTesla : Olympus.Simulation.Criteria.ProtocolFamily.MrBelowThreeTesla,
            new AcrMriLargeAnalyzer().GuessFamily(series));
    }

    [Fact]
    public void Uniformity_finds_the_brightest_and_darkest_square_centimetre()
    {
        // a left-to-right gradient of ±5 %: PIU ≈ 100 × (1 − 0.1 × 74.4/95 ÷ 2) ≈ 96
        var p = Paint((x, _) => Water * (1 + 0.05 * x / 95));
        var u = MrMeasures.Uniformity(p);
        Assert.InRange(u.Piu, 95.5, 96.5);
        Assert.True(u.HighAt.Col > u.LowAt.Col);
    }

    [Fact]
    public void Ghosting_is_the_phase_encode_excess_over_the_frequency_encode_background()
    {
        var clean = Paint((_, _) => Water, outside: (_, _) => 10);
        Assert.InRange(MrMeasures.Ghosting(clean, Water)!.Value.Ratio, 0, 0.001);
        // a ghost of 50 above and below the phantom: |(60 + 60) − (10 + 10)| ÷ 2000 = 0.05
        var ghosted = Paint((_, _) => Water, outside: (x, _) => Math.Abs(x) < 95 ? 60 : 10);
        Assert.InRange(MrMeasures.Ghosting(ghosted, Water)!.Value.Ratio, 0.045, 0.055);
    }

    [Theory]
    [InlineData(165, "medium")]
    [InlineData(190, "large")]
    public void The_phantom_size_follows_its_width(double diameter, string expected)
    {
        var p = Paint((_, _) => Water, diameter: diameter);
        var size = AcrMriPhantomSize.Of(MrMeasures.Diameter(p, 0));
        Assert.Equal(expected, size.Name);
        Assert.Equal(diameter, size.DiameterMm);
        Assert.Equal("large", AcrMriPhantomSize.Of(null).Name);
    }

    [Fact]
    public void The_medium_phantom_has_its_own_criteria_table()
    {
        Assert.Equal(Olympus.Simulation.Criteria.CriteriaTables.AcrMriMedium2022, Olympus.Simulation.Criteria.CriteriaTables.ForPhantomDiameter(165));
        Assert.Equal(Olympus.Simulation.Criteria.CriteriaTables.AcrMri2005, Olympus.Simulation.Criteria.CriteriaTables.ForPhantomDiameter(190));
        var medium = Olympus.Simulation.Criteria.CriteriaTables.Get(Olympus.Simulation.Criteria.CriteriaTables.AcrMriMedium2022);
        // PIU 89 % passes the large phantom's 87.5 % but fails the medium phantom's 90 % below 3 T
        Assert.Equal(Olympus.Simulation.Criteria.CriteriaOutcome.Fail,
            medium.Evaluate("piu", Olympus.Simulation.Criteria.ProtocolFamily.MrBelowThreeTesla, 89).Outcome);
    }

    [Fact]
    public void The_medium_phantom_keeps_room_for_the_ghosting_ROIs_its_smaller_outside_leaves()
    {
        // the 165 mm phantom 26 mm right of centre in a 250 mm field: 3 mm past the large phantom's 96 mm outside radius, 10 mm past the medium's 89 mm
        var p = Paint((_, _) => Water, cx: 26, diameter: 165, outside: (_, _) => 10);
        Assert.Null(MrMeasures.Ghosting(p, Water));
        Assert.NotNull(MrMeasures.Ghosting(p, Water, AcrMriPhantomSize.Medium.OutsideRadiusMm));
    }

    [Fact]
    public void Each_ghosting_ROI_carries_its_mean_and_pixel_SD()
    {
        var p = Paint((_, _) => Water, outside: (_, _) => 10);
        // the background becomes a checkerboard of 0 and 20: mean 10, SD 10
        for (int i = 0; i < p.Values.Length; i++)
            if (Math.Abs(p.Values[i] - 10) < 1e-3) p.Values[i] = (i / Size + i % Size) % 2 == 0 ? 0 : 20;
        var rois = MrMeasures.Ghosting(p, Water)!.Value.Rois;
        Assert.Equal(new[] { "Top", "Bottom", "Left", "Right" }, rois.Select(g => g.Name));
        Assert.All(rois, g => Assert.InRange(g.Mean, 9, 11));
        Assert.All(rois, g => Assert.InRange(g.Sd, 9.5, 10.5));
    }

    [Fact]
    public void A_gap_too_narrow_for_the_ghosting_ROIs_gives_no_ratio()
    {
        var p = Paint((_, _) => Water, cx: 25);
        Assert.Null(MrMeasures.Ghosting(p, Water));
    }

    [Fact]
    public void The_localizer_length_is_the_median_of_five_profiles()
    {
        // a 148 mm long phantom along the rows (a sagittal localizer) with a dark structure across its middle column
        var v = new float[Size * Size];
        double half = (Size - 1) / 2.0;
        for (int r = 0; r < Size; r++)
            for (int c = 0; c < Size; c++)
            {
                double x = (c - half) * Spacing, y = (r - half) * Spacing;
                v[r * Size + c] = Math.Abs(y) <= 74 && Math.Abs(x) <= 95 && !(Math.Abs(x) < 2 && y > 40) ? (float)Water : 0;
            }
        Assert.InRange(MrMeasures.LocalizerLength(new MrPlane(v, Size, Size, Spacing, Spacing))!.Value, 147, 149);
    }
}
