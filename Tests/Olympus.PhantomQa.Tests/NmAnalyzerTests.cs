using Olympus.PhantomQa.Nm;

namespace Olympus.PhantomQa.Tests;

/// <summary>The nuclear-medicine analyses (B5.11, B5.12, B5.14): a gamma-camera flood, the ACR PET phantom, the NEMA image quality phantom and PET/CT registration, on painted images with known answers.</summary>
public class NmAnalyzerTests
{

    // ------------------------------------------------------------------ flood

    private static QaSeries Flood(int size, double pixelMm, Func<int, int, double> counts, string description = "Flood")
    {
        var values = new float[size * size];
        for (int r = 0; r < size; r++)
            for (int c = 0; c < size; c++) values[r * size + c] = (float)counts(c, r);
        return new QaSeries("NM", string.Empty, [new QaSlice(values, size, size, pixelMm, pixelMm, [0, 0, 0], [1, 0, 0, 0, 1, 0], 0)],
            new Dictionary<string, string> { [QaAttributes.SeriesDescription] = description });
    }

    private static PhantomAnalysisResult AnalyseFlood(QaSeries s, FloodSettings? settings = null) =>
        new GammaFloodAnalyzer(settings).Analyse(PhantomAnalysisInputs.Of(GammaFloodAnalyzer.ImageRole, s), PhantomAnalysisSettings.For(GammaFloodAnalyzer.NemaPreset),
            TestContext.Current.CancellationToken);

    private static double M(PhantomAnalysisResult r, string test) => r.Metrics.Single(m => m.Test == test).Measured!.Value;

    [Fact]
    public void A_perfect_flood_has_no_non_uniformity_and_is_rebinned_to_6_4_mm()
    {
        var result = AnalyseFlood(Flood(128, 3.2, (_, _) => 2500));
        Assert.Equal(2.0, result.Readings[GammaFloodAnalyzer.BinReading]);
        Assert.Equal(6.4, result.Readings[GammaFloodAnalyzer.PixelReading], 6);
        Assert.Equal(0, M(result, GammaFloodAnalyzer.UfovIntegralTest), 6);
        Assert.Equal(0, M(result, GammaFloodAnalyzer.CfovDifferentialTest), 6);
        Assert.Equal(10000, M(result, GammaFloodAnalyzer.CountsTest), 6);
        Assert.Equal(1.0, result.Readings[GammaFloodAnalyzer.HeadReading]);
    }

    [Fact]
    public void A_linear_gradient_gives_the_integral_and_the_5_pixel_differential_uniformity_of_its_slope()
    {
        // 10 % across the width: the smoothed range is (max − min) ÷ (max + min) ≈ 5 %, and 4 steps of 0.1 ÷ 63 give 0.32 % along the rows only
        var result = AnalyseFlood(Flood(128, 3.2, (c, _) => 2500 * (1 + 0.1 * (c / 127.0 - 0.5))));
        Assert.InRange(M(result, GammaFloodAnalyzer.UfovIntegralTest), 4.7, 5.05);
        Assert.InRange(M(result, GammaFloodAnalyzer.UfovXTest), 0.29, 0.34);
        Assert.Equal(0, M(result, GammaFloodAnalyzer.UfovYTest), 6);
        // the CFOV is 75 % of the width: about 75 % of the integral
        Assert.InRange(M(result, GammaFloodAnalyzer.CfovIntegralTest), 3.4, 3.9);
        Assert.Equal(M(result, GammaFloodAnalyzer.UfovXTest), M(result, GammaFloodAnalyzer.UfovDifferentialTest), 9);
    }

    [Fact]
    public void A_hot_spot_shows_in_the_differential_uniformity_and_a_collimated_edge_is_left_out_of_the_UFOV()
    {
        var result = AnalyseFlood(Flood(128, 3.2, (c, r) => c < 8 || r < 8 || c > 119 || r > 119 ? 100 : 2500 + (c is 60 or 61 && r is 60 or 61 ? 500 : 0)));
        Assert.True(M(result, GammaFloodAnalyzer.UfovDifferentialTest) > 2);
        Assert.True(M(result, GammaFloodAnalyzer.UfovIntegralTest) > 2);
        Assert.Contains("UFOV 346 × 346", result.Metrics[0].Detail, StringComparison.Ordinal);   // 56 of 64 binned pixels (the 4-pixel border either side is excluded), then the one-pixel erosion leaves 54 = 346 mm
    }

    [Fact]
    public void A_low_count_flood_is_warned_about_and_a_dark_image_is_refused()
    {
        var result = AnalyseFlood(Flood(128, 3.2, (_, _) => 20));
        Assert.Contains(result.Fit.Notes, n => n.Contains("not comparable with the NEMA", StringComparison.Ordinal));
        Assert.Throws<PhantomAnalysisException>(() => AnalyseFlood(Flood(128, 3.2, (_, _) => 0)));
    }

    [Fact]
    public void The_edge_fraction_and_the_target_pixel_are_editable()
    {
        var result = AnalyseFlood(Flood(64, 6.4, (_, _) => 12000), new FloodSettings(TargetPixelMm: 3.2));
        Assert.Equal(1.0, result.Readings[GammaFloodAnalyzer.BinReading]);
        Assert.Contains(result.Fit.Notes, n => n.Contains("outside 6.4 mm", StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------ PET volumes

    private static QaSeries Volume(string modality, int size, double pixelMm, int slices, double thicknessMm, Func<double, double, double, double> value,
        Dictionary<string, string>? attributes = null, double z0 = 0)
    {
        var list = new List<QaSlice>();
        double x0 = -(size - 1) / 2.0 * pixelMm;
        for (int k = 0; k < slices; k++)
        {
            var values = new float[size * size];
            double z = z0 + k * thicknessMm;
            for (int r = 0; r < size; r++)
                for (int c = 0; c < size; c++) values[r * size + c] = (float)value(x0 + c * pixelMm, x0 + r * pixelMm, z);
            list.Add(new QaSlice(values, size, size, pixelMm, pixelMm, [x0, x0, z], [1, 0, 0, 0, 1, 0], k));
        }
        return new QaSeries(modality, string.Empty, list, attributes ?? []);
    }

    private static Dictionary<string, string> SuvAttributes() => new()
    {
        [NmAttributes.Units] = "BQML", [NmAttributes.InjectedDoseBq] = "1e8", [NmAttributes.WeightKg] = "70", [NmAttributes.HalfLifeSeconds] = "6586.2",
        [NmAttributes.InjectionSeconds] = "36000", [NmAttributes.ScanSeconds] = "39600", [NmAttributes.DecayCorrection] = "START",
    };

    private static double SuvFactorOfHeader() => 70000 / (1e8 * Math.Pow(2, -3600 / 6586.2));

    [Fact]
    public void The_SUV_factor_is_weight_over_the_decayed_dose_and_is_refused_without_its_header_values()
    {
        var series = Volume("PT", 8, 4, 3, 4, (_, _, _) => 1, SuvAttributes());
        var (factor, why) = NmAttributes.SuvFactor(series);
        Assert.Null(why);
        Assert.Equal(SuvFactorOfHeader(), factor!.Value, 9);
        // a scan taken after midnight counts the day more
        var overnight = SuvAttributes();
        overnight[NmAttributes.InjectionSeconds] = "86000";
        overnight[NmAttributes.ScanSeconds] = "3200";
        Assert.Equal(70000 / (1e8 * Math.Pow(2, -3600 / 6586.2)), NmAttributes.SuvFactor(Volume("PT", 8, 4, 3, 4, (_, _, _) => 1, overnight)).Factor!.Value, 9);
        Assert.NotNull(NmAttributes.SuvFactor(Volume("PT", 8, 4, 3, 4, (_, _, _) => 1)).Why);
        var counts = SuvAttributes();
        counts[NmAttributes.Units] = "CNTS";
        Assert.Contains("CNTS", NmAttributes.SuvFactor(Volume("PT", 8, 4, 3, 4, (_, _, _) => 1, counts)).Why, StringComparison.Ordinal);
        var none = SuvAttributes();
        none[NmAttributes.DecayCorrection] = "NONE";
        Assert.Contains("decay corrected", NmAttributes.SuvFactor(Volume("PT", 8, 4, 3, 4, (_, _, _) => 1, none)).Why, StringComparison.Ordinal);
    }

    [Fact]
    public void Decay_correction_ADMIN_does_not_decay_the_dose_again_and_the_dates_count_the_days()
    {
        var admin = SuvAttributes();
        admin[NmAttributes.DecayCorrection] = "ADMIN";
        // already decayed to the injection: weight (g) over the injected dose as it is, whatever the times
        Assert.Equal(70000 / 1e8, NmAttributes.SuvFactor(Volume("PT", 8, 4, 3, 4, (_, _, _) => 1, admin)).Factor!.Value, 12);
        admin.Remove(NmAttributes.InjectionSeconds);
        Assert.Null(NmAttributes.SuvFactor(Volume("PT", 8, 4, 3, 4, (_, _, _) => 1, admin)).Why);   // no times needed

        // START with the dates: injected at 20:00, scanned at 21:00 the next day is 25 h, not 1 h
        var days = SuvAttributes();
        days[NmAttributes.InjectionSeconds] = "72000";
        days[NmAttributes.ScanSeconds] = "75600";
        days[NmAttributes.DayOffset] = "1";
        Assert.Equal(70000 / (1e8 * Math.Pow(2, -(25 * 3600) / 6586.2)), NmAttributes.SuvFactor(Volume("PT", 8, 4, 3, 4, (_, _, _) => 1, days)).Factor!.Value, 12);
        days[NmAttributes.DayOffset] = "0";
        Assert.Equal(70000 / (1e8 * Math.Pow(2, -3600 / 6586.2)), NmAttributes.SuvFactor(Volume("PT", 8, 4, 3, 4, (_, _, _) => 1, days)).Factor!.Value, 12);
        days[NmAttributes.ScanSeconds] = "3600";   // before the injection on the same day: a header error, not a wrap
        Assert.Contains("before the injection", NmAttributes.SuvFactor(Volume("PT", 8, 4, 3, 4, (_, _, _) => 1, days)).Why, StringComparison.Ordinal);
    }

    [Fact]
    public void A_typed_phantom_gives_the_factor_from_its_volume_activity_and_decay()
    {
        // 6000 mL holding 100 MBq at 08:00, scanned one half-life later: SUV 1 at 8333 Bq/mL → 2× the concentration of the undecayed fill
        double f = NmAttributes.TypedFactor(100e6, 6000, 8 * 3600, 8 * 3600 + 6586.2, 6586.2)!.Value;
        Assert.Equal(6000 / (50e6), f, 9);
        Assert.Null(NmAttributes.TypedFactor(0, 6000, 0, 0, 6586.2));
    }

    // ------------------------------------------------------------------ ACR PET

    private static double Disc(double x, double y, double cx, double cy, double d) => (x - cx) * (x - cx) + (y - cy) * (y - cy) <= d * d / 4 ? 1 : 0;

    private static QaSeries AcrPhantom(Dictionary<string, string>? attributes, double hot = 4000, double bg = 1000)
    {
        var table = PetPhantomTable.Acr;
        return Volume("PT", 96, 2.5, 20, 4, (x, y, z) =>
        {
            if (x * x + y * y > 100 * 100) return 0;
            double v = bg;
            if (z is >= 28 and <= 52)
                foreach (var t in table.Targets)
                {
                    var (dx, dy) = t.Offset;
                    if (Disc(x, y, dx + 1.5, dy - 1, t.DiameterMm) > 0) v = t.Hot ? (t.Id == "hot-25" ? hot : 3 * bg) : 0;
                }
            return v;
        }, attributes);
    }

    private static PhantomAnalysisResult AnalyseAcr(QaSeries s) =>
        new AcrPetAnalyzer().Analyse(PhantomAnalysisInputs.Of(AcrPetAnalyzer.ImageRole, s), PhantomAnalysisSettings.For(AcrPetAnalyzer.Preset), TestContext.Current.CancellationToken);

    [Fact]
    public void The_ACR_PET_phantom_gives_background_SUV_hot_SUVmax_and_ratios_to_the_background()
    {
        var result = AnalyseAcr(AcrPhantom(SuvAttributes()));
        double f = SuvFactorOfHeader();
        Assert.Equal(1000 * f, M(result, AcrPetAnalyzer.BackgroundSuvTest), 4);
        Assert.Equal(0, M(result, AcrPetAnalyzer.BackgroundCovTest), 6);
        Assert.Equal(4000 * f, M(result, AcrPetAnalyzer.SuvMaxTest("hot-25")), 4);
        Assert.Equal(4.0, M(result, AcrPetAnalyzer.RatioTest("hot-25")), 6);
        Assert.Equal(3.0, M(result, AcrPetAnalyzer.RatioTest("hot-16")), 6);
        Assert.Equal(3.0, M(result, AcrPetAnalyzer.RatioTest("hot-8")), 6);
        Assert.Equal(0.0, M(result, AcrPetAnalyzer.RatioTest("cold-air")), 6);
        // the inserts sit in slices 28–52 mm (index 7 to 13): the lesion slice is one of them
        var station = result.Fit.Stations.Single();
        Assert.InRange(station.ViewerIndex!.Value, 7, 13);
        Assert.Equal(f, result.Readings[PetReadings.SuvFactor], 9);
        Assert.Equal(4000, result.Readings[PetReadings.Max("hot-25")], 6);
        Assert.Equal(1000, result.Readings[PhantomReadings.Mean(AcrPetAnalyzer.BackgroundRoi)], 6);
        Assert.Equal(7 + 1 + 1, result.Rois.Count + 1);   // background and seven inserts: nine less one
        Assert.Equal(3, result.Metrics.Count(m => m.Manual));
    }

    [Fact]
    public void Without_a_dose_in_the_header_the_ratios_stand_and_the_SUV_is_left_for_the_typed_phantom()
    {
        var result = AnalyseAcr(AcrPhantom(null));
        Assert.Equal(4.0, M(result, AcrPetAnalyzer.RatioTest("hot-25")), 6);
        var suv = result.Metrics.Single(m => m.Test == AcrPetAnalyzer.BackgroundSuvTest);
        Assert.Null(suv.Measured);
        Assert.NotNull(suv.Missing);
        Assert.False(result.Readings.ContainsKey(PetReadings.SuvFactor));
        Assert.Contains(result.Fit.Notes, n => n.Contains("type the phantom's activity", StringComparison.Ordinal));
    }

    [Fact]
    public void A_phantom_layout_is_editable_as_JSON()
    {
        var table = PetPhantomTable.FromJson(PetPhantomTable.Acr.ToJson());
        Assert.Equal(7, table.Targets.Count);
        Assert.Equal(55, table.Targets[0].RadiusMm);
        Assert.Throws<InvalidDataException>(() => PetPhantomTable.FromJson("{ \"name\": 1 "));
        Assert.Throws<InvalidDataException>(() => PetPhantomTable.FromJson("{\"name\":\"x\",\"source\":\"\",\"targets\":[]}"));
    }

    [Fact]
    public void A_series_that_is_not_a_volume_is_refused()
    {
        var flat = Volume("PT", 32, 4, 1, 4, (_, _, _) => 1);
        Assert.NotNull(new AcrPetAnalyzer().CanAnalyse(flat));
        Assert.NotNull(new AcrPetAnalyzer().CanAnalyse(Volume("CT", 32, 4, 5, 4, (_, _, _) => 1)));
    }

    // ------------------------------------------------------------------ NEMA IQ

    [Fact]
    public void The_NEMA_phantom_gives_contrast_recovery_per_sphere_and_background_variability()
    {
        var table = PetPhantomTable.NemaIq;
        var series = Volume("PT", 128, 2.5, 25, 4, (x, y, z) =>
        {
            if (x * x + y * y > 140 * 140) return 0;
            double v = 1000;
            foreach (var t in table.Targets)
            {
                var (dx, dy) = t.Offset;
                double d2 = (x - dx - 1) * (x - dx - 1) + (y - dy + 1) * (y - dy + 1) + (z - 48) * (z - 48);
                if (d2 <= t.DiameterMm * t.DiameterMm / 4) v = t.Id switch { "sphere-22" => 3500, "sphere-28" => 200, "sphere-37" => 0, _ => 4000 };
            }
            return v;
        });
        var result = new NemaIqPetAnalyzer().Analyse(PhantomAnalysisInputs.Of(NemaIqPetAnalyzer.ImageRole, series), PhantomAnalysisSettings.For(NemaIqPetAnalyzer.Preset),
            TestContext.Current.CancellationToken);
        // hot 22 mm: (3.5 − 1) ÷ (4 − 1) = 83 %, a little lower where the ROI takes in a rim pixel; the 17 mm sphere is full strength less the rim pixels of a ROI the size of the sphere
        Assert.InRange(M(result, NemaIqPetAnalyzer.RecoveryTest("sphere-22")), 70, 85);
        Assert.InRange(M(result, NemaIqPetAnalyzer.RecoveryTest("sphere-17")), 70, 101);
        // cold 37 mm: empty, 28 mm: 20 % left
        Assert.InRange(M(result, NemaIqPetAnalyzer.RecoveryTest("sphere-37")), 75, 101);
        Assert.InRange(M(result, NemaIqPetAnalyzer.RecoveryTest("sphere-28")), 55, 85);
        // no noise, a flat background
        Assert.Equal(0, M(result, NemaIqPetAnalyzer.VariabilityTest("sphere-10")), 6);
        Assert.Equal(4.0, result.Readings[NemaIqPetAnalyzer.RatioReading]);
        Assert.Contains(result.Metrics, m => m.Detail.Contains("background ROIs of 10 mm", StringComparison.Ordinal));
    }

    private static QaSeries NemaPhantom(double hotValue, double lungX, double lungY, double lungValue = 0)
    {
        var table = PetPhantomTable.NemaIq;
        // an elliptical (non-circular) phantom, 145 x 110 mm semi-axes, off-centre in the image; the lung insert and the sphere ring sit off the ellipse's centre
        return Volume("PT", 128, 2.5, 25, 4, (x, y, z) =>
        {
            double ex = (x - 5) / 145, ey = y / 110;
            if (ex * ex + ey * ey > 1) return 0;
            if ((x - lungX) * (x - lungX) + (y - lungY) * (y - lungY) <= 25 * 25) return lungValue;
            double v = 1000;
            foreach (var t in table.Targets)
            {
                var (dx, dy) = t.Offset;
                double d2 = (x - lungX - dx) * (x - lungX - dx) + (y - lungY - dy) * (y - lungY - dy) + (z - 48) * (z - 48);
                if (d2 <= t.DiameterMm * t.DiameterMm / 4) v = t.Hot ? hotValue : 0;
            }
            return v;
        });
    }

    [Fact]
    public void The_sphere_ring_is_centred_on_the_lung_insert_and_the_background_ROIs_keep_off_the_lung_and_inside_the_phantom()
    {
        var series = NemaPhantom(4000, -9, 6);
        var result = new NemaIqPetAnalyzer().Analyse(PhantomAnalysisInputs.Of(NemaIqPetAnalyzer.ImageRole, series), PhantomAnalysisSettings.For(NemaIqPetAnalyzer.Preset),
            TestContext.Current.CancellationToken);
        // the 22 mm hot sphere sits at the lung centre + (-57.2, 0): found there, so full recovery (a ROI of its own diameter takes in a few rim voxels)
        Assert.InRange(M(result, NemaIqPetAnalyzer.RecoveryTest("sphere-22")), 65, 101);   // found there (a ROI of its own diameter loses its rim voxels); 0 would mean the ring was centred on the centroid
        Assert.DoesNotContain(result.Fit.Notes, n => n.Contains("No cold lung insert", StringComparison.Ordinal));
        // flat background of 1000 and no noise: any ROI on the lung, a sphere or outside the ellipse would break the zero variability
        foreach (var t in PetPhantomTable.NemaIq.Targets)
            Assert.Equal(0, M(result, NemaIqPetAnalyzer.VariabilityTest(t.Id)), 6);
        Assert.Contains(result.Metrics, m => m.Detail.Contains("background ROIs of 10 mm", StringComparison.Ordinal));
    }

    [Fact]
    public void An_activity_ratio_of_one_gives_no_hot_recovery_instead_of_dividing_by_zero()
    {
        var table = PetPhantomTable.NemaIq with { ActivityRatio = 1 };
        var series = NemaPhantom(1000, 0, 0);
        var result = new NemaIqPetAnalyzer(table).Analyse(PhantomAnalysisInputs.Of(NemaIqPetAnalyzer.ImageRole, series), PhantomAnalysisSettings.For(NemaIqPetAnalyzer.Preset),
            TestContext.Current.CancellationToken);
        var hot = result.Metrics.Single(m => m.Test == NemaIqPetAnalyzer.RecoveryTest("sphere-22"));
        Assert.Null(hot.Measured);
        Assert.Contains("Not computed", hot.Missing ?? string.Empty, StringComparison.Ordinal);
        Assert.NotNull(result.Metrics.Single(m => m.Test == NemaIqPetAnalyzer.RecoveryTest("sphere-37")).Measured);   // a cold sphere does not need the ratio
    }

    [Fact]
    public void Noise_gives_a_background_variability()
    {
        var random = new Random(3);
        double Noise() => Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
        var series = Volume("PT", 128, 2.5, 25, 4, (x, y, _) => x * x + y * y > 140 * 140 ? 0 : 1000 + 100 * Noise());
        var result = new NemaIqPetAnalyzer().Analyse(PhantomAnalysisInputs.Of(NemaIqPetAnalyzer.ImageRole, series), PhantomAnalysisSettings.For(NemaIqPetAnalyzer.Preset),
            TestContext.Current.CancellationToken);
        // 100 on 1000 per voxel, averaged over a 10 mm ROI of about 13 voxels: about 3 %
        Assert.InRange(M(result, NemaIqPetAnalyzer.VariabilityTest("sphere-10")), 1, 6);
        Assert.True(M(result, NemaIqPetAnalyzer.VariabilityTest("sphere-37")) < M(result, NemaIqPetAnalyzer.VariabilityTest("sphere-10")));
    }

    // ------------------------------------------------------------------ registration

    private static double Blob(double x, double y, double z, (double X, double Y, double Z) c, double sigma) =>
        Math.Exp(-((x - c.X) * (x - c.X) + (y - c.Y) * (y - c.Y) + (z - c.Z) * (z - c.Z)) / (2 * sigma * sigma));

    [Fact]
    public void Registration_finds_each_source_in_both_volumes_and_the_offset_per_axis()
    {
        (double X, double Y, double Z)[] sources = [(0, 0, 36), (40, 0, 36), (0, -80, 36)];
        var shift = (X: 2.0, Y: -1.0, Z: 3.0);
        var pet = Volume("PT", 64, 4, 20, 4, (x, y, z) => 100 + 9900 * sources.Max(s => Blob(x, y, z, s, 4)));
        var ct = Volume("CT", 128, 2, 40, 2, (x, y, z) =>
            y > 100 ? 1500 : -1000 + 4000 * sources.Max(s => Blob(x, y, z, (s.X + shift.X, s.Y + shift.Y, s.Z + shift.Z), 3)));
        var inputs = new PhantomAnalysisInputs(new Dictionary<string, QaSeries> { [RegistrationAnalyzer.EmissionRole] = pet, [RegistrationAnalyzer.CtRole] = ct });
        var result = new RegistrationAnalyzer().Analyse(inputs, PhantomAnalysisSettings.For(RegistrationAnalyzer.Preset), TestContext.Current.CancellationToken);
        // emission minus CT: (−2, +1, −3), 3.74 mm, for each of the three
        for (int i = 1; i <= 3; i++)
        {
            Assert.Equal(-2.0, result.Readings[RegistrationAnalyzer.AxisReading(i, 'x')], 0.7);
            Assert.Equal(1.0, result.Readings[RegistrationAnalyzer.AxisReading(i, 'y')], 0.7);
            Assert.Equal(-3.0, result.Readings[RegistrationAnalyzer.AxisReading(i, 'z')], 0.7);
            Assert.InRange(M(result, RegistrationAnalyzer.OffsetTest(i)), 3.0, 4.5);
        }
        Assert.Equal(4.0, result.Readings[RegistrationAnalyzer.PixelReading], 6);
        Assert.Equal(M(result, RegistrationAnalyzer.OffsetTest(1)), result.Rois.Count > 0 ? M(result, RegistrationAnalyzer.OffsetTest(1)) : 0);
        Assert.Contains("within", result.Metrics[0].Detail, StringComparison.Ordinal);
        Assert.Equal(3, result.Rois.Count);
        // a tight limit turns the verdict
        var tight = new RegistrationAnalyzer(2).Analyse(inputs, PhantomAnalysisSettings.For(RegistrationAnalyzer.Preset), TestContext.Current.CancellationToken);
        Assert.Contains("over", tight.Metrics[0].Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Registration_needs_the_CT_and_sources_in_both()
    {
        var pet = Volume("PT", 32, 4, 8, 4, (x, y, z) => 100 + 9900 * Blob(x, y, z, (0, 0, 14), 4));
        var alone = PhantomAnalysisInputs.Of(RegistrationAnalyzer.EmissionRole, pet);
        Assert.Contains("CT", Assert.Throws<PhantomAnalysisException>(() =>
            new RegistrationAnalyzer().Analyse(alone, PhantomAnalysisSettings.For(RegistrationAnalyzer.Preset), TestContext.Current.CancellationToken)).Message, StringComparison.Ordinal);
        var empty = Volume("CT", 32, 4, 8, 4, (_, _, _) => -1000);
        Assert.Throws<PhantomAnalysisException>(() => new RegistrationAnalyzer().Analyse(
            new PhantomAnalysisInputs(new Dictionary<string, QaSeries> { [RegistrationAnalyzer.EmissionRole] = pet, [RegistrationAnalyzer.CtRole] = empty }),
            PhantomAnalysisSettings.For(RegistrationAnalyzer.Preset), TestContext.Current.CancellationToken));
    }

    [Fact]
    public void The_registry_offers_the_nuclear_analyses_for_their_modalities()
    {
        Assert.Equal(GammaFloodAnalyzer.AnalyzerId, PhantomAnalyzers.ForModality("NM")[0].Id);
        Assert.Contains(PhantomAnalyzers.ForModality("NM"), a => a.Id == RegistrationAnalyzer.AnalyzerId);
        Assert.Equal(AcrPetAnalyzer.AnalyzerId, PhantomAnalyzers.Choose("PT", "PET phantom")!.Id);
        Assert.Equal([AcrPetAnalyzer.AnalyzerId, NemaIqPetAnalyzer.AnalyzerId, RegistrationAnalyzer.AnalyzerId], PhantomAnalyzers.ForModality("PT").Select(a => a.Id));
    }
}
