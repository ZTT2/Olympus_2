using Olympus.Simulation.Criteria;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus.Simulation.Truth;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Steps 6.7b and 6.7c on painted volumes (no pipeline run): the ROI presets, expected values (the reference volume, else the spectrum
/// estimate), the ACR-style metrics with true values, and the criteria tables of both editions.
/// </summary>
public class GroundTruthTests
{
    private static readonly PhantomDefinition Acr = BuiltInDefinitions.Phantoms.Get("acr-ct-464@1");

    private const double NoiseSd = 5.0, RodContrast = 6.0, Module2Background = 90.0, EdgeOffset = 3.0, SliceMm = 5.0;

    private static readonly Dictionary<string, double> InsertHu = new()
    {
        ["water"] = 0, ["air"] = -1000, ["polyethylene"] = -95, ["acrylic"] = 120, ["bone"] = 955,
    };

    [Fact]
    public void The_ACR_2017_preset_uses_80_percent_inserts_100_mm2_low_contrast_and_400_mm2_uniformity_one_diameter_in()
    {
        var rois = TruthRois.For(Acr, PhantomPlacement.Default, RoiPreset.Acr2017).ToDictionary(r => r.Id);
        Assert.Equal(10.0, rois["bone"].RadiusMm, 6);        // 25 mm insert × 80 % / 2
        Assert.Equal(20.0, rois["water"].RadiusMm, 6);       // 50 mm water insert × 80 % / 2
        Assert.Equal(100.0, Math.PI * rois[TruthRois.Rod].RadiusMm * rois[TruthRois.Rod].RadiusMm, 6);
        Assert.Equal(rois[TruthRois.Rod].RadiusMm, rois[TruthRois.RodBackground].RadiusMm);
        double u = Math.Sqrt(400.0 / Math.PI);
        Assert.Equal(u, rois[TruthRois.UniformityCentre].RadiusMm, 6);
        // 12 o'clock is anterior: scanner −y (display up); the 2017 manual leaves one ROI diameter (2u) between the ROI and the 100 mm
        // edge, so the ROI's centre is 3u in (the 2004 rule put the centre 2u in)
        Assert.Equal(0.0, rois[TruthRois.Edge("12")].XMm, 6);
        Assert.Equal(-(100 - 3 * u), rois[TruthRois.Edge("12")].YMm, 6);
        Assert.Equal(100 - 3 * u, rois[TruthRois.Edge("3")].XMm, 6);
        Assert.Equal(2 * u, 100 - (rois[TruthRois.Edge("3")].XMm + u), 6);
        Assert.Equal(80.0, rois[TruthRois.UniformityCentre].ZMm, 6);
        // the background ROI sits on the rod ring, as far from the centre as the rod
        double Radius(TruthRoi r) => Math.Sqrt(r.XMm * r.XMm + r.YMm * r.YMm);
        Assert.Equal(Radius(rois[TruthRois.Rod]), Radius(rois[TruthRois.RodBackground]), 6);
    }

    [Fact]
    public void The_70_percent_preset_takes_70_percent_of_each_diameter()
    {
        var rois = TruthRois.For(Acr, PhantomPlacement.Default, RoiPreset.SeventyPercentOfDiameter).ToDictionary(r => r.Id);
        Assert.Equal(8.75, rois["acrylic"].RadiusMm, 6);
        Assert.Equal(17.5, rois["water"].RadiusMm, 6);
        Assert.Equal(8.75, rois[TruthRois.Rod].RadiusMm, 6);
        // the 70 % preset keeps the 2004 testing instructions' edge ROI: its centre one ROI diameter from the edge
        double u = Math.Sqrt(400.0 / Math.PI);
        Assert.Equal(100 - 2 * u, rois[TruthRois.Edge("3")].XMm, 6);
    }

    [Fact]
    public void True_values_come_from_a_reference_whose_spacing_was_rounded_through_DICOM()
    {
        // The reconstruction is read back from DICOM, whose pixel spacing keeps six decimals (0.48828125 → 0.488281): the
        // reference made in memory is still the same grid, so the true values are there (checkpoint B: they stayed "—").
        CtImageVolume reference = Paint(noise: 0), measured = Paint(noise: NoiseSd);
        measured = measured with { PixelSpacingMm = Math.Round(measured.PixelSpacingMm, 6) };
        Assert.NotEqual(reference.PixelSpacingMm, measured.PixelSpacingMm);
        var metrics = AcrCtMetrics.Compute(new AcrMetricInputs(Acr, PhantomPlacement.Default, measured, reference, SliceMm)).ToDictionary(m => m.Test);
        Assert.NotNull(metrics["water"].True);
        Assert.NotNull(metrics["noise"].True);
        Assert.NotNull(metrics["uniformity"].True);
        Assert.NotNull(metrics["ct-number:bone"].True);
    }

    /// <summary>A11-15: a wire ramp outside the image is "not measurable", not "0 wires / 0.0 mm" judged against the nominal width.</summary>
    [Fact]
    public void A_wire_ramp_outside_the_image_is_not_measurable_not_zero_wires()
    {
        CtImageVolume image = Paint(noise: NoiseSd);
        CtImageVolume away = image with { FirstPixelCentreMm = (image.FirstPixelCentreMm.Item1 + 500.0, image.FirstPixelCentreMm.Item2 + 500.0) };
        var slice = AcrCtMetrics.Compute(new AcrMetricInputs(Acr, PhantomPlacement.Default, away, null, SliceMm)).Single(m => m.Test == "slice-width");
        Assert.Null(slice.Measured);
        Assert.NotNull(slice.Missing);
        Assert.Contains("outside the image", slice.Missing, StringComparison.Ordinal);
    }

    /// <summary>A11-16: a reference whose pixel grid is shifted (same size) is not "the same grid", so no true values are taken from it.</summary>
    [Fact]
    public void A_reference_on_a_shifted_pixel_grid_gives_no_true_values()
    {
        CtImageVolume reference = Paint(noise: 0), measured = Paint(noise: NoiseSd);
        reference = reference with { FirstPixelCentreMm = (reference.FirstPixelCentreMm.Item1 + 10.0, reference.FirstPixelCentreMm.Item2) };
        var metrics = AcrCtMetrics.Compute(new AcrMetricInputs(Acr, PhantomPlacement.Default, measured, reference, SliceMm)).ToDictionary(m => m.Test);
        Assert.Null(metrics["water"].True);
    }

    [Fact]
    public void A_noise_free_image_has_no_CNR_and_no_verdict()
    {
        CtImageVolume image = Paint(noise: 0);
        var metrics = AcrCtMetrics.Compute(new AcrMetricInputs(Acr, PhantomPlacement.Default, image, image, SliceMm)).ToDictionary(m => m.Test);
        Assert.Null(metrics["cnr"].Measured);
        Assert.Null(metrics["cnr"].Judged);
        Assert.Equal(AcrCtMetrics.NotMeasurableNoNoise, metrics["cnr"].Missing);
    }

    [Fact]
    public void The_water_CT_number_is_one_row_per_measurement()
    {
        // With module 3 reconstructed the daily water CT number is its centre ROI; the module-1 insert is "CT number: Water".
        CtImageVolume image = Paint(noise: NoiseSd);
        var metrics = AcrCtMetrics.Compute(new AcrMetricInputs(Acr, PhantomPlacement.Default, image, null, SliceMm));
        Assert.Equal(TruthRois.UniformityCentre, metrics.Single(m => m.Test == "water").RoiId);
        Assert.Equal("water", metrics.Single(m => m.Test == "ct-number:water").RoiId);
        // Without a module-3 slice there is no second water row that repeats the insert
        var module1Only = image with { SliceCentresZMm = [0.0], Hu = image.Hu[..(image.Rows * image.Columns)] };
        var only = AcrCtMetrics.Compute(new AcrMetricInputs(Acr, PhantomPlacement.Default, module1Only, null, SliceMm));
        Assert.DoesNotContain(only, m => m.Test == "water");
        Assert.Single(only, m => m.RoiId == "water");
    }

    [Fact]
    public void The_spectrum_estimate_orders_the_inserts_and_puts_water_at_0_HU()
    {
        double Hu(string insert) => GroundTruth.SpectrumEstimateHu(Acr, Materials.PhantomMaterialLibrary.BuiltIn, TruthRois.InsertRegion(insert), 120);
        Assert.InRange(Hu("water"), -2, 2);
        Assert.True(Hu("air") < Hu("polyethylene") && Hu("polyethylene") < Hu("water") && Hu("water") < Hu("acrylic") && Hu("acrylic") < Hu("bone"));
    }

    [Fact]
    public void Expected_values_come_from_the_reference_and_measured_ones_from_the_image()
    {
        CtImageVolume reference = Paint(noise: 0), measured = Paint(noise: NoiseSd);
        var rois = TruthRois.For(Acr, PhantomPlacement.Default, RoiPreset.Acr2017);
        var rows = GroundTruth.Measure(rois, measured, reference).ToDictionary(r => r.Roi.Id);

        Assert.True(rows["bone"].ExpectedFromReference);
        Assert.Equal(955, rows["bone"].ExpectedHu!.Value, 6);
        Assert.InRange(rows["bone"].Measured!.MeanHu, 953, 957);
        Assert.InRange(rows["bone"].Measured!.SdHu, 4, 6);
        Assert.InRange(rows["bone"].DifferenceHu!.Value, -2, 2);

        // no reference yet: the estimate stands in, and is labelled so
        var estimated = GroundTruth.Measure(rois, measured, null, roi => roi.Id == "water" ? 0.5 : null).ToDictionary(r => r.Roi.Id);
        Assert.False(estimated["water"].ExpectedFromReference);
        Assert.Equal(0.5, estimated["water"].ExpectedHu);
        Assert.Null(estimated["bone"].ExpectedHu);
    }

    [Fact]
    public void The_ACR_metrics_report_measured_and_true_values()
    {
        CtImageVolume reference = Paint(noise: 0), measured = Paint(noise: NoiseSd);
        var metrics = AcrCtMetrics.Compute(new AcrMetricInputs(Acr, PhantomPlacement.Default, measured, reference, SliceMm)).ToDictionary(m => m.Test);

        Assert.InRange(metrics["water"].Measured!.Value, -1.5, 1.5);
        Assert.Equal(0, metrics["water"].True!.Value, 6);
        Assert.Equal(EdgeOffset, metrics["uniformity"].True!.Value, 6);
        Assert.InRange(metrics["uniformity"].Measured!.Value, EdgeOffset - 1.5, EdgeOffset + 1.5);
        Assert.InRange(metrics["noise"].Measured!.Value, NoiseSd * 0.85, NoiseSd * 1.15);
        Assert.InRange(metrics["noise"].True!.Value, NoiseSd * 0.85, NoiseSd * 1.15);
        Assert.InRange(metrics["cnr"].True!.Value, RodContrast / NoiseSd * 0.8, RodContrast / NoiseSd * 1.2);
        Assert.InRange(metrics["cnr"].Measured!.Value, 0.5, 2.0);
        Assert.Equal(SliceMm, metrics["slice-width"].True);
        Assert.Equal(4.5, metrics["slice-width"].Measured!.Value, 6);    // nine painted wires (z −2 to +2 mm, 0.5 mm apart) per ramp
        Assert.Equal(0.5, metrics["slice-width"].Judged!.Value, 6);
        Assert.Equal(AcrWindows.CtNumber, metrics["ct-number:bone"].Window);
        Assert.Equal(AcrWindows.Resolution, metrics["resolution"].Window);
        // no module-4 slice was painted: the resolution says what it needs
        Assert.Null(metrics["resolution"].Measured);
        Assert.Contains("z 120", metrics["resolution"].Missing);
    }

    [Fact]
    public void Low_contrast_d_prime_of_the_6_and_25_mm_rods_matches_the_white_noise_closed_form()
    {
        CtImageVolume reference = Paint(noise: 0), measured = Paint(noise: NoiseSd);
        var metrics = AcrCtMetrics.Compute(new AcrMetricInputs(Acr, PhantomPlacement.Default, measured, reference, SliceMm)).ToDictionary(m => m.Test);

        // NPW d′ of an unblurred disc in white noise: C·√(πR²) / (σ·Δx) (the NPS of white noise is σ²Δx²)
        foreach (double d in LowContrastDetectability.RodDiametersMm)
        {
            var row = metrics[LowContrastDetectability.TestKey(d)];
            double closedForm = RodContrast * Math.Sqrt(Math.PI * d * d / 4) / (NoiseSd * measured.PixelSpacingMm);
            Assert.Equal(TruthTest.LowContrast, row.Group);
            Assert.InRange(row.True!.Value, closedForm * 0.9, closedForm * 1.1);
            Assert.InRange(row.Measured!.Value, closedForm * 0.8, closedForm * 1.2);
            Assert.Contains("px", row.Detail);
        }
        // the NPS ROIs are at least 128 px at 0.45 mm wide (the 25 mm rod's transform must be resolved)
        Assert.Contains("128 px", metrics[LowContrastDetectability.TestKey(25)].Detail);
        // no criteria table judges d′
        Assert.Equal(CriteriaOutcome.NoLimit, CriteriaTables.Get(CriteriaTables.AcrCt2017).Evaluate(LowContrastDetectability.TestKey(6), ProtocolFamily.AdultAbdomen, 1).Outcome);
    }

    [Fact]
    public void Low_contrast_d_prime_needs_noise_and_the_noise_free_reference()
    {
        CtImageVolume clean = Paint(noise: 0), noisy = Paint(noise: NoiseSd);
        var noiseFree = AcrCtMetrics.Compute(new AcrMetricInputs(Acr, PhantomPlacement.Default, clean, clean, SliceMm)).ToDictionary(m => m.Test);
        var noReference = AcrCtMetrics.Compute(new AcrMetricInputs(Acr, PhantomPlacement.Default, noisy, null, SliceMm)).ToDictionary(m => m.Test);

        Assert.Equal(AcrCtMetrics.NotMeasurableNoNoise, noiseFree[LowContrastDetectability.TestKey(6)].Missing);
        Assert.Equal(LowContrastDetectability.NeedsReference, noReference[LowContrastDetectability.TestKey(25)].Missing);
        Assert.Null(noReference[LowContrastDetectability.TestKey(25)].Measured);
    }

    [Fact]
    public void The_two_ACR_editions_differ_where_the_documents_do()
    {
        CriteriaTable t2017 = CriteriaTables.Get(CriteriaTables.AcrCt2017), t2004 = CriteriaTables.Get(CriteriaTables.AcrCt2004);
        Assert.Equal("ACR CT 2017", t2017.Name);
        Assert.Equal([CriteriaTables.AcrCt2017, CriteriaTables.AcrCt2004], CriteriaTables.ForModality("CT").Select(t => t.KeyAtVersion));

        // polyethylene: −107 to −84 (2017) against −107 to −87 (2004)
        Assert.Equal(CriteriaOutcome.Pass, t2017.Evaluate("ct-number:polyethylene", ProtocolFamily.AdultAbdomen, -85).Outcome);
        Assert.Equal(CriteriaOutcome.Fail, t2004.Evaluate("ct-number:polyethylene", ProtocolFamily.AdultAbdomen, -85).Outcome);
        Assert.Equal("−107 to −84", t2017.Evaluate("ct-number:polyethylene", ProtocolFamily.AdultHead, -95).LimitText);
        // adult-abdomen limiting resolution: ≥ 6 lp/cm (2017) against ≥ 5 (2004); HRC ≥ 8 against ≥ 6
        Assert.Equal(CriteriaOutcome.Fail, t2017.Evaluate("resolution", ProtocolFamily.AdultAbdomen, 5).Outcome);
        Assert.Equal(CriteriaOutcome.Pass, t2004.Evaluate("resolution", ProtocolFamily.AdultAbdomen, 5).Outcome);
        Assert.Equal(CriteriaOutcome.Fail, t2017.Evaluate("resolution", ProtocolFamily.HighResolutionChest, 7).Outcome);
        Assert.Equal(CriteriaOutcome.Pass, t2004.Evaluate("resolution", ProtocolFamily.HighResolutionChest, 7).Outcome);
        Assert.Equal(CriteriaOutcome.NoLimit, t2017.Evaluate("resolution", ProtocolFamily.AdultHead, 4).Outcome);
        // uniformity: should 5, must 7 (2017) against 5 (2004)
        Assert.Equal(CriteriaOutcome.PassOutsideShould, t2017.Evaluate("uniformity", ProtocolFamily.AdultHead, 6).Outcome);
        Assert.Equal(CriteriaOutcome.Fail, t2004.Evaluate("uniformity", ProtocolFamily.AdultHead, 6).Outcome);
        // CNR by family (2017 only); slice width only in 2004; noise has no ACR limit
        Assert.Equal(CriteriaOutcome.Pass, t2017.Evaluate("cnr", ProtocolFamily.PediatricAbdomen, 0.5).Outcome);
        Assert.Equal(CriteriaOutcome.Fail, t2017.Evaluate("cnr", ProtocolFamily.AdultAbdomen, 0.5).Outcome);
        Assert.Equal(CriteriaOutcome.NoLimit, t2004.Evaluate("cnr", ProtocolFamily.AdultAbdomen, 0.5).Outcome);
        Assert.Equal(CriteriaOutcome.Pass, t2004.Evaluate("slice-width", ProtocolFamily.AdultAbdomen, 1.0).Outcome);
        Assert.Equal(CriteriaOutcome.NoLimit, t2017.Evaluate("slice-width", ProtocolFamily.AdultAbdomen, 1.0).Outcome);
        Assert.Equal(CriteriaOutcome.NoLimit, t2017.Evaluate("noise", ProtocolFamily.AdultAbdomen, 5).Outcome);
        Assert.All(CriteriaTables.All.SelectMany(t => t.Limits), l => Assert.False(string.IsNullOrWhiteSpace(l.Source)));
    }

    [Fact]
    public void The_reference_recipe_turns_off_scatter_and_noise_only()
    {
        SimulationRecipe reference = GroundTruth.ReferenceRecipe(SimulationRecipe.Realistic);
        Assert.Equal(Compute.ScatterModel.Off, reference.Scatter);
        Assert.False(reference.QuantumNoise);
        Assert.Equal(SimulationRecipe.Realistic with { Scatter = Compute.ScatterModel.Off, QuantumNoise = false }, reference);
    }

    /// <summary>
    /// A 512² volume over 250 mm with slices at z 0, 40 and 80 mm painted from the ACR regions' centres: module 1 body 0 HU with the
    /// inserts at their nominal HU and the wires within ±2.5 mm of the slice bright; module 2 at 90 HU with the 25 mm rod 6 HU higher;
    /// module 3 at 0 HU with the outer ring 3 HU higher (so every edge ROI reads +3); Gaussian noise of SD <paramref name="noise"/>.
    /// </summary>
    private static CtImageVolume Paint(double noise)
    {
        const int n = 512;
        const double fov = 250.0, spacing = fov / n, wireHu = 2000, wireHalfWidthMm = 0.3, wireHalfLengthMm = 2.0;
        double first = -fov / 2 + spacing / 2;
        double[] zs = [0.0, 40.0, 80.0];
        var hu = new float[zs.Length * n * n];
        var random = new Random(7);
        var placement = PhantomPlacement.Default;
        var inserts = InsertHu.Select(p => (CtImageMeasure.RegionCentre(Acr, TruthRois.InsertRegion(p.Key), placement), p.Value,
            Radius: p.Key == "water" ? 25.0 : 12.5)).ToList();
        var rod = CtImageMeasure.RegionCentre(Acr, "m2/rod-25mm", placement);
        var wires = Acr.AllRegions.Where(r => r.Id.Contains("-wire-", StringComparison.Ordinal))
            .Select(r => (Xy: CtImageMeasure.RegionCentre(Acr, r.Id, placement), Z: r.Solid.Transform!.TranslationMm.Z)).ToList();
        double edgeFrom = 100 - TruthRois.Acr2017EdgeInsetRadii * Math.Sqrt(400.0 / Math.PI) - Math.Sqrt(400.0 / Math.PI) - 1;
        for (int s = 0; s < zs.Length; s++)
            for (int row = 0; row < n; row++)
                for (int col = 0; col < n; col++)
                {
                    double x = first + col * spacing, y = first + row * spacing, r = Math.Sqrt(x * x + y * y), v;
                    if (r >= 100) v = -1000;
                    else if (s == 0)
                    {
                        v = 0;
                        foreach (var (c, value, radius) in inserts)
                            if (Math.Pow(x - c.X, 2) + Math.Pow(y - c.Y, 2) < radius * radius) v = value;
                        foreach (var (xy, z) in wires)
                            if (Math.Abs(z - zs[s]) < SliceMm / 2 && Math.Abs(x - xy.X) < wireHalfWidthMm && Math.Abs(y - xy.Y) < wireHalfLengthMm) v = wireHu;
                    }
                    else if (s == 1) v = Module2Background + (Math.Pow(x - rod.X, 2) + Math.Pow(y - rod.Y, 2) < 12.5 * 12.5 ? RodContrast : 0);
                    else v = r > edgeFrom ? EdgeOffset : 0;
                    hu[(s * n + row) * n + col] = (float)(v + noise * Gaussian(random));
                }
        return new CtImageVolume
        {
            Columns = n, Rows = n, PixelSpacingMm = spacing, SliceThicknessMm = SliceMm, FirstPixelCentreMm = (first, first), SliceCentresZMm = zs,
            Hu = hu, Method = "FBP", Kernel = "Standard",
        };
    }

    private static double Gaussian(Random random) => Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
}
