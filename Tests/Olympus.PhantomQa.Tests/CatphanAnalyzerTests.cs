using Olympus.PhantomQa.Ct;
using Olympus.Simulation.Physics.Ct;

namespace Olympus.PhantomQa.Tests;

/// <summary>The Catphan analysis (B5.01) on a painted 504-layout phantom with known inserts, holes, ramps, bead and targets.</summary>
public class CatphanAnalyzerTests
{
    private const int Size = 300;
    private const double Spacing = 0.7, Thickness = 5.0;
    private static readonly CatphanModel Model = CatphanModel.C504;

    /// <summary>The painted phantom: body 75 mm at (3, −4), turned <paramref name="rotation"/>° (and seen from the other end when <paramref name="mirrored"/>).</summary>
    private static CtImageVolume Paint(double rotation = 17, bool mirrored = false, bool reverseZ = false, double noiseSd = 4, double beadSigma = 0.55, bool inserts = true, double? beadAtZ = null)
    {
        double first = -(Size - 1) / 2.0 * Spacing;
        double[] zs = Enumerable.Range(0, 25).Select(i => i * 5.0).ToArray();   // 0 .. 120
        double z404 = 70, z528 = 100, z515 = 40, z486 = 5;
        const double cx0 = 3, cy0 = -4;
        double sign = mirrored ? -1 : 1;
        var values = new float[zs.Length * Size * Size];
        Parallel.For(0, zs.Length, s =>
        {
            double z = zs[s];
            var random = new Random(100 + s);
            string module = Math.Abs(z - z404) <= 12.5 ? "404" : Math.Abs(z - z528) <= 12.5 ? "528" : Math.Abs(z - z515) <= 12.5 ? "515" : Math.Abs(z - z486) <= 12.5 ? "486" : "plain";
            for (int row = 0; row < Size; row++)
                for (int col = 0; col < Size; col++)
                {
                    double x = first + col * Spacing - cx0, y = first + row * Spacing - cy0, r = Math.Sqrt(x * x + y * y);
                    double hu = -1000;
                    if (r <= 75)
                    {
                        hu = 20 + noiseSd * MrPainter.Gaussian(random);
                        double angle = Math.Atan2(y, x) * 180 / Math.PI;
                        switch (module)
                        {
                            case "404" when inserts:
                                foreach (var i in Model.Inserts)
                                {
                                    double a = (sign * i.AngleDeg + rotation) * Math.PI / 180;
                                    double dx = x - 58.7 * Math.Cos(a), dy = y - 58.7 * Math.Sin(a);
                                    if (dx * dx + dy * dy <= 6.1 * 6.1) hu = i.NominalHu + noiseSd * MrPainter.Gaussian(random);
                                }
                                // four air holes, 3 mm across, at the corners of a 50 mm square
                                for (int k = 0; k < 4; k++)
                                {
                                    double a = (45 + 90 * k + rotation) * Math.PI / 180;
                                    double dx = x - 35.355 * Math.Cos(a), dy = y - 35.355 * Math.Sin(a);
                                    if (dx * dx + dy * dy <= 1.5 * 1.5) hu = -1000;
                                }
                                // four ramps along the tangent at 38 mm; the line is 5 / tan 23° = 11.8 mm long
                                for (int k = 0; k < 4; k++)
                                {
                                    double a = (rotation + 90 * k) * Math.PI / 180, ux = Math.Cos(a), uy = Math.Sin(a);
                                    double along = x * -uy + y * ux, radial = x * ux + y * uy - 38;
                                    double half = Thickness / Math.Tan(23 * Math.PI / 180) / 2;
                                    double edge = 0.5 * (Erf((along + half) / 0.6) - Erf((along - half) / 0.6));
                                    hu += 350 * edge * Math.Exp(-0.5 * radial * radial / (0.6 * 0.6));
                                }
                                break;
                            case "528":
                                if (r is >= 44 and <= 52 && Math.Sin(40 * Math.PI / 180 * angle) > 0) hu += 400;
                                double bx = sign * 0 + Rot(15, -10, rotation).X, by = Rot(15, -10, rotation).Y;
                                if (beadAtZ is null || Math.Abs(z - beadAtZ.Value) <= 2.5)
                                hu += 900 * Math.Exp(-0.5 * ((x - bx) * (x - bx) + (y - by) * (y - by)) / (beadSigma * beadSigma));
                                break;
                            case "515":
                                foreach (var t in Model.Targets)
                                {
                                    double a = (sign * t.AngleDeg + rotation) * Math.PI / 180;
                                    double dx = x - t.RadiusMm * Math.Cos(a), dy = y - t.RadiusMm * Math.Sin(a);
                                    if (dx * dx + dy * dy <= t.DiameterMm * t.DiameterMm / 4) hu += t.ContrastPercent * 10;
                                }
                                break;
                            case "486" when y < -35:
                                hu += 6;
                                break;
                        }
                    }
                    values[(s * Size + row) * Size + col] = (float)hu;
                }
        });
        var z2 = reverseZ ? zs.Select(z => 120 - z).Reverse().ToArray() : zs;
        if (reverseZ)
        {
            // the same planes in the opposite z order of the same list: plane i now sits at z2[i]
            var flipped = new float[values.Length];
            for (int s = 0; s < zs.Length; s++) Array.Copy(values, (zs.Length - 1 - s) * Size * Size, flipped, s * Size * Size, Size * Size);
            values = flipped;
        }
        return new CtImageVolume
        {
            Columns = Size, Rows = Size, PixelSpacingMm = Spacing, SliceThicknessMm = Thickness, FirstPixelCentreMm = (first, first),
            SliceCentresZMm = z2, Hu = values, Method = "FBP", Kernel = "Standard",
        };
    }

    private static (double X, double Y) Rot(double x, double y, double deg)
    {
        double a = deg * Math.PI / 180;
        return (x * Math.Cos(a) - y * Math.Sin(a), x * Math.Sin(a) + y * Math.Cos(a));
    }

    private static double Erf(double x)
    {
        // Abramowitz and Stegun 7.1.26
        double t = 1 / (1 + 0.3275911 * Math.Abs(x));
        double y = 1 - (((((1.061405429 * t - 1.453152027) * t) + 1.421413741) * t - 0.284496736) * t + 0.254829592) * t * Math.Exp(-x * x);
        return x >= 0 ? y : -y;
    }

    private static PhantomAnalysisResult Analyse(CtImageVolume v, string? preset = null, Dictionary<string, int>? pins = null) =>
        new CatphanAnalyzer().Analyse(PhantomAnalysisInputs.Of(CatphanAnalyzer.AxialRole, AcrPainter.Series(v)),
            new PhantomAnalysisSettings(preset ?? Model.Id, pins ?? new Dictionary<string, int>()), TestContext.Current.CancellationToken);

    private static double M(PhantomAnalysisResult r, string test) => r.Metrics.Single(m => m.Test == test).Measured!.Value;

    private static readonly Lazy<PhantomAnalysisResult> Standard = new(() => Analyse(Paint()));

    [Fact]
    public void Every_insert_reads_its_nominal_ct_number_and_the_rotation_is_found()
    {
        var r = Standard.Value;

        foreach (var insert in Model.Inserts)
            Assert.InRange(M(r, CatphanAnalyzer.HuTest(insert.Id)), insert.NominalHu - 4, insert.NominalHu + 4);
        Assert.InRange(r.Fit.RotationDeg, 16, 18);
        Assert.False(r.Fit.Reversed);
        Assert.InRange(M(r, CatphanAnalyzer.InsertFitTest), 0, 5);
        Assert.Equal(StationState.Found, r.Fit.Stations.Single(s => s.Station == CatphanAnalyzer.Ctp404Station).State);
        Assert.Equal(70.0, r.Fit.Stations.Single(s => s.Station == CatphanAnalyzer.Ctp404Station).ZMm);
    }

    [Fact]
    public void The_other_modules_are_placed_at_the_models_offsets()
    {
        var stations = Standard.Value.Fit.Stations;

        Assert.Equal(100.0, stations.Single(s => s.Station == CatphanAnalyzer.Ctp528Station).ZMm);
        Assert.Equal(40.0, stations.Single(s => s.Station == CatphanAnalyzer.Ctp515Station).ZMm);
        Assert.Equal(5.0, stations.Single(s => s.Station == CatphanAnalyzer.Ctp486Station).ZMm);
        Assert.All(stations.Where(s => s.Station != CatphanAnalyzer.Ctp404Station), s => Assert.Equal(StationState.Placed, s.State));
    }

    [Fact]
    public void Geometry_holes_are_50_mm_apart_and_the_ramps_give_the_slice_thickness()
    {
        var r = Standard.Value;

        Assert.InRange(M(r, CatphanAnalyzer.GeometryMeanTest), 49.6, 50.4);
        for (int i = 1; i <= 4; i++) Assert.InRange(M(r, CatphanAnalyzer.GeometrySideTest(i)), 49.4, 50.6);
        // 11.8 mm long lines × tan 23° = 5 mm
        Assert.InRange(M(r, CatphanAnalyzer.ThicknessTest), 4.4, 5.6);
        Assert.Equal(Thickness, r.Metrics.Single(m => m.Test == CatphanAnalyzer.ThicknessTest).Expected);
    }

    [Fact]
    public void Uniformity_noise_and_the_bead_mtf_are_measured_on_their_modules()
    {
        var r = Standard.Value;

        Assert.InRange(M(r, CatphanAnalyzer.UniformityCentreTest), 18, 22);
        Assert.InRange(M(r, CatphanAnalyzer.UniformityTest), 4, 8);
        Assert.InRange(M(r, CatphanAnalyzer.NoiseTest), 3.2, 4.8);
        // a Gaussian point-spread function of σ 0.55 mm has its 50 % MTF at 0.1874 / σ = 0.341 lp/mm = 3.41 lp/cm, and 10 % at 0.3224 / σ = 5.86 lp/cm
        Assert.InRange(M(r, CatphanAnalyzer.Mtf50Test), 3.1, 3.7);
        Assert.InRange(M(r, CatphanAnalyzer.Mtf10Test), 5.3, 6.4);
        Assert.True(r.Metrics.Single(m => m.Test == CatphanAnalyzer.LimitingResolutionTest).Manual);
    }

    [Fact]
    public void Low_contrast_targets_give_a_cnr_from_their_contrast_over_the_background_sd()
    {
        var r = Standard.Value;

        // the 15 mm target is +10 HU over a background SD of 4 HU: CNR 2.5
        Assert.InRange(M(r, CatphanAnalyzer.CnrTest("lc-1-15")), 2.1, 2.9);
        Assert.Contains("object SNR", r.Metrics.Single(m => m.Test == CatphanAnalyzer.CnrTest("lc-1-15")).Detail, StringComparison.Ordinal);
        // the large targets are detectable, the 2 mm one (about 3 pixels) is not
        Assert.InRange(M(r, CatphanAnalyzer.RoseCountTest), 5, 8);
        Assert.Contains(r.Fit.Notes, n => n.Contains("placeholders", StringComparison.Ordinal));
    }

    [Fact]
    public void A_phantom_seen_from_the_other_end_is_matched_by_its_mirrored_layout()
    {
        var r = Analyse(Paint(rotation: -25, mirrored: true));

        Assert.True(r.Fit.Reversed);
        Assert.InRange((r.Fit.RotationDeg + 360) % 360, 334, 336);   // −25° is 335°
        Assert.InRange(M(r, CatphanAnalyzer.HuTest("teflon")), 985, 995);
        Assert.InRange(M(r, CatphanAnalyzer.CnrTest("lc-1-15")), 2.1, 2.9);
    }

    [Fact]
    public void The_modules_are_found_whichever_way_the_phantom_was_scanned_along_z()
    {
        var r = Analyse(Paint(reverseZ: true));

        // module 404 stays at z 50 (120 − 70); the 528 module is now at 50 − 30 = 20
        Assert.Equal(50.0, r.Fit.Stations.Single(s => s.Station == CatphanAnalyzer.Ctp404Station).ZMm);
        Assert.Equal(20.0, r.Fit.Stations.Single(s => s.Station == CatphanAnalyzer.Ctp528Station).ZMm);
        Assert.InRange(M(r, CatphanAnalyzer.Mtf50Test), 3.1, 3.7);
        Assert.InRange(M(r, CatphanAnalyzer.UniformityTest), 4, 8);
    }

    [Fact]
    public void A_series_without_the_sensitometry_module_says_so()
    {
        var ex = Assert.Throws<PhantomAnalysisException>(() => Analyse(Paint(inserts: false)));

        Assert.Contains("sensitometry", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_module_offsets_are_those_of_the_pylinac_table_for_each_model()
    {
        Assert.Equal(30, CatphanModel.C504.Module("ctp528")!.OffsetMm);
        Assert.Equal(-70, CatphanModel.C600.Module("ctp528")!.OffsetMm);   // the 600's CTP528 lies on the same side as its other modules
        Assert.Equal(42, CatphanModel.C604.Module("ctp528")!.OffsetMm);
        Assert.DoesNotContain("pylinac defaults", CatphanModel.C604.Source + CatphanModel.C600.Source);
    }

    [Fact]
    public void The_bead_is_looked_for_in_the_slices_around_the_nominal_one()
    {
        // The bead is in the slice at z = 100 but this layout puts the module at +40 mm (z = 110): the best bead within 12 mm is still found.
        var offset = Model with { Id = "catphan-test", Modules = [.. Model.Modules.Select(m => m.Id == "ctp528" ? m with { OffsetMm = 40 } : m)] };
        var r = new CatphanAnalyzer([offset]).Analyse(PhantomAnalysisInputs.Of(CatphanAnalyzer.AxialRole, AcrPainter.Series(Paint(beadAtZ: 100))),
            new PhantomAnalysisSettings(offset.Id, new Dictionary<string, int>()), TestContext.Current.CancellationToken);

        Assert.InRange(M(r, CatphanAnalyzer.Mtf50Test), 3.1, 3.7);
        Assert.InRange(CatphanAnalyzer.BeadSliceRangeMm, 11, 13);
    }

    [Fact]
    public void The_layout_table_round_trips_as_json_and_a_bad_table_is_refused()
    {
        var back = CatphanModel.FromJson(CatphanModel.C604.ToJson());

        Assert.Equal(CatphanModel.C604.Id, back.Id);
        Assert.Equal(-80, back.Module("ctp486")!.OffsetMm);
        Assert.Equal(CatphanModel.C604.Inserts.Count, back.Inserts.Count);
        Assert.Throws<InvalidDataException>(() => CatphanModel.FromJson("{ \"id\": \"x\" }"));
        Assert.Throws<InvalidDataException>(() => CatphanModel.FromJson("not json"));
    }

    [Fact]
    public void The_analyzer_is_chosen_by_a_catphan_description_and_offers_every_model()
    {
        Assert.Equal(CatphanAnalyzer.AnalyzerId, PhantomAnalyzers.Choose("CT", "Catphan 604 monthly QA")!.Id);
        Assert.Equal("catphan-604", CatphanAnalyzer.ModelIdFromText("Catphan 604 monthly"));
        Assert.Equal(CatphanModel.All.Select(m => m.Id), new CatphanAnalyzer().RoiPresets.Select(p => p.Id));
        // a water phantom description still goes to the water analysis
        Assert.Equal(WaterCtAnalyzer.AnalyzerId, PhantomAnalyzers.Choose("CT", "Daily water QA")!.Id);
    }
}
