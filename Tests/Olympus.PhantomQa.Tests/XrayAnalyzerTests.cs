using Olympus.PhantomQa.Xray;
using Olympus.Simulation.Criteria;

namespace Olympus.PhantomQa.Tests;

/// <summary>The X-ray phantom analyses (improvement #31): the detector flat field and the ACR digital mammography phantom, on painted images with known answers.</summary>
public class XrayAnalyzerTests
{
    private static readonly FlatFieldAnalyzer Flat = new();
    private static readonly AcrMammoAnalyzer Mammo = new();

    private static double Gaussian(Random r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());

    /// <summary>A single-image series: <paramref name="value"/> gives each pixel's value from its column and row.</summary>
    private static QaSeries Image(string modality, int rows, int cols, double spacing, Func<int, int, double> value, double noiseSd, string? description = null,
        int images = 1)
    {
        var random = new Random(7);
        var slices = new List<QaSlice>();
        for (int i = 0; i < images; i++)
        {
            var values = new float[rows * cols];
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                    values[r * cols + c] = (float)(value(c, r) + noiseSd * Gaussian(random));
            slices.Add(new QaSlice(values, rows, cols, spacing, spacing, [0, 0, i], [1, 0, 0, 0, 1, 0], i));
        }
        var attributes = new Dictionary<string, string> { [QaAttributes.Kvp] = "28", [QaAttributes.ExposureMas] = "120" };
        if (description is not null) attributes[QaAttributes.SeriesDescription] = description;
        return new QaSeries(modality, string.Empty, slices, attributes);
    }

    private static QaMetric Metric(PhantomAnalysisResult r, string test) => r.Metrics.Single(m => m.Test == test);

    // ------------------------------------------------------------------ flat field

    /// <summary>600 × 500 pixels of 0.5 mm: a field of 1000 with a 10 % left-to-right gradient (the heel effect), noise SD 10, and a collimated band of 50 along the top and left.</summary>
    private static QaSeries FlatImage(string modality = "DX", string? description = null, Func<int, int, double>? extra = null) =>
        Image(modality, 500, 600, 0.5, (c, r) => c < 40 || r < 30 ? 50 : 1000 * (1 + 0.1 * ((c - 40) / 560.0 - 0.5)) + (extra?.Invoke(c, r) ?? 0), 10, description);

    private static PhantomAnalysisResult AnalyseFlat(QaSeries series) =>
        Flat.Analyse(PhantomAnalysisInputs.Of(FlatFieldAnalyzer.ImageRole, series), PhantomAnalysisSettings.For(FlatFieldAnalyzer.Tg150Preset),
            TestContext.Current.CancellationToken);

    [Fact]
    public void A_flat_field_gives_the_five_ROI_means_uniformity_and_SNR_inside_the_exposed_field()
    {
        var result = AnalyseFlat(FlatImage());

        Assert.Equal(5, result.Rois.Count);
        // the collimated band is left out: the centre ROI sits in the middle of the exposed field (x 20–300 mm, y 15–250 mm)
        var centre = result.Rois.Single(r => r.Id == FlatFieldAnalyzer.CentreRoi);
        Assert.InRange(centre.XMm, 158, 162);
        Assert.InRange(centre.YMm, 131, 134);
        Assert.InRange(result.Readings[PhantomReadings.Mean(FlatFieldAnalyzer.CentreRoi)], 995, 1005);
        Assert.InRange(result.Readings[PhantomReadings.Sd(FlatFieldAnalyzer.CentreRoi)], 9, 11);
        // the quadrant ROIs sit a quarter of the field from the centre: the gradient puts them 2.5 % either side
        Assert.InRange(Metric(result, FlatFieldAnalyzer.UniformityTest).Measured!.Value, 2.2, 2.8);
        Assert.InRange(result.Readings[PhantomReadings.Mean("ff-ul")], 970, 980);
        Assert.InRange(Metric(result, FlatFieldAnalyzer.SnrTest).Measured!.Value, 90, 110);
        Assert.InRange(Metric(result, FlatFieldAnalyzer.GlobalUniformityTest).Measured!.Value, 8, 11);
        Assert.InRange(Metric(result, FlatFieldAnalyzer.LocalUniformityTest).Measured!.Value, 0, 1.5);
        Assert.True(Metric(result, FlatFieldAnalyzer.ArtifactsTest).Manual);
        Assert.Equal(28.0, result.Readings[PhantomReadings.Kvp]);
        Assert.Equal(120.0, result.Readings[PhantomReadings.ExposureMas]);
        Assert.Contains(result.Fit.Notes, n => n.Contains("Exposed field", StringComparison.Ordinal));
    }

    [Fact]
    public void A_local_defect_shows_in_the_local_non_uniformity()
    {
        // a 15 mm square 6 % brighter in the lower right
        var result = AnalyseFlat(FlatImage(extra: (c, r) => c is >= 450 and < 480 && r is >= 380 and < 410 ? 60 : 0));
        Assert.InRange(Metric(result, FlatFieldAnalyzer.LocalUniformityTest).Measured!.Value, 2, 8);
    }

    [Fact]
    public void An_image_with_no_uniform_exposure_is_refused_and_a_non_positive_one_is_not_judged()
    {
        Assert.Throws<PhantomAnalysisException>(() => AnalyseFlat(Image("DX", 200, 200, 0.5, (c, r) => c is > 95 and < 105 ? 1000 : 10, 1)));
        var negative = AnalyseFlat(Image("CR", 200, 200, 0.5, (_, _) => -500, 5));
        Assert.NotNull(Metric(negative, FlatFieldAnalyzer.UniformityTest).Missing);
    }

    [Fact]
    public void The_flat_field_analysis_reads_DX_CR_and_MG_and_is_chosen_for_an_MG_image_named_as_a_flat_field()
    {
        Assert.Null(Flat.CanAnalyse(FlatImage("CR")));
        Assert.Null(Flat.CanAnalyse(FlatImage("MG")));
        Assert.NotNull(Flat.CanAnalyse(FlatImage("CT")));
        Assert.Equal(FlatFieldAnalyzer.AnalyzerId, PhantomAnalyzers.Choose("CR", "Chest")!.Id);
        Assert.Equal(AcrMammoAnalyzer.AnalyzerId, PhantomAnalyzers.Choose("MG", "ACR phantom")!.Id);
        Assert.Equal(FlatFieldAnalyzer.AnalyzerId, PhantomAnalyzers.Choose("MG", "Flat field 4 cm PMMA")!.Id);
        Assert.Equal(ProtocolFamily.RadiographyWall, Flat.GuessFamily(FlatImage(description: "Flat field wall stand")));
        Assert.Equal(ProtocolFamily.RadiographyTable, Flat.GuessFamily(FlatImage(description: "Flat field")));
        Assert.Equal(ProtocolFamily.Mammography, Flat.GuessFamily(FlatImage("MG")));
        Assert.Contains(PhantomAnalyzers.ForModality("MG"), a => a.Id == FlatFieldAnalyzer.AnalyzerId);
    }

    // ------------------------------------------------------------------ ACR digital mammography phantom

    /// <summary>
    /// 1000 × 800 pixels of 0.2 mm (200 × 160 mm): the phantom (1000, noise SD 10) from the chest wall (left) to x 150 mm and y 20–140 mm,
    /// direct exposure (3000) around it; a disk of radius 5 mm at (60, 50) mm, <paramref name="disk"/> below the background; two faint
    /// masses (radius 4 mm, 15 below) at (100, 90) and (40, 110) mm; bright specks.
    /// </summary>
    private static QaSeries MammoImage(double disk = 80, int images = 1) =>
        Image("MG", 800, 1000, 0.2, (c, r) =>
        {
            double x = c * 0.2, y = r * 0.2;
            if (x > 150 || y < 20 || y > 140) return 3000;
            double v = 1000;
            if (Math.Pow(x - 60, 2) + Math.Pow(y - 50, 2) <= 25) v -= disk;
            if (Math.Pow(x - 100, 2) + Math.Pow(y - 90, 2) <= 16 || Math.Pow(x - 40, 2) + Math.Pow(y - 110, 2) <= 16) v -= 15;
            if (c % 50 == 0 && r % 50 == 0) v += 200;
            return v;
        }, 10, "ACR DM phantom", images);

    private static PhantomAnalysisResult AnalyseMammo(QaSeries series) =>
        Mammo.Analyse(PhantomAnalysisInputs.Of(AcrMammoAnalyzer.ImageRole, series), PhantomAnalysisSettings.For(AcrMammoAnalyzer.DiskPreset),
            TestContext.Current.CancellationToken);

    [Fact]
    public void The_disk_is_found_and_SNR_and_CNR_are_measured_beside_it()
    {
        var result = AnalyseMammo(MammoImage());

        var disk = result.Rois.Single(r => r.Id == AcrMammoAnalyzer.DiskRoi);
        Assert.InRange(disk.XMm, 59, 61);
        Assert.InRange(disk.YMm, 49, 51);
        var background = result.Rois.Single(r => r.Id == AcrMammoAnalyzer.BackgroundRoi);
        double distance = Math.Sqrt(Math.Pow(background.XMm - 60, 2) + Math.Pow(background.YMm - 50, 2));
        Assert.InRange(distance, 10, 15);
        Assert.InRange(result.Readings[PhantomReadings.Mean(AcrMammoAnalyzer.DiskRoi)], 915, 925);
        Assert.InRange(result.Readings[PhantomReadings.Mean(AcrMammoAnalyzer.BackgroundRoi)], 995, 1005);
        Assert.InRange(result.Readings[PhantomReadings.Sd(AcrMammoAnalyzer.BackgroundRoi)], 8.5, 11.5);
        Assert.InRange(Metric(result, AcrMammoAnalyzer.SnrTest).Measured!.Value, 85, 115);
        Assert.InRange(Metric(result, AcrMammoAnalyzer.CnrTest).Measured!.Value, 6.5, 9.5);
        Assert.Equal(1.0, result.Readings[AcrMammoAnalyzer.ImageCountReading]);
        // the scores and artifacts are read by eye, with no suggested value
        foreach (string test in new[] { AcrMammoAnalyzer.FibersTest, AcrMammoAnalyzer.SpecksTest, AcrMammoAnalyzer.MassesTest, AcrMammoAnalyzer.ArtifactsTest })
        {
            Assert.True(Metric(result, test).Manual);
            Assert.Null(Metric(result, test).Measured);
        }
    }

    [Fact]
    public void Without_a_disk_the_CNR_is_left_unmeasured_and_the_faint_masses_are_not_taken_for_it()
    {
        var result = AnalyseMammo(MammoImage(disk: 0));

        Assert.DoesNotContain(result.Rois, r => r.Id == AcrMammoAnalyzer.DiskRoi);
        Assert.NotNull(Metric(result, AcrMammoAnalyzer.CnrTest).Missing);
        Assert.NotNull(Metric(result, AcrMammoAnalyzer.SnrTest).Measured);
        Assert.Contains(result.Fit.Notes, n => n.Contains("not found", StringComparison.Ordinal));
    }

    [Fact]
    public void A_series_of_planes_is_measured_on_the_middle_or_the_pinned_image()
    {
        var series = MammoImage(images: 3);
        var middle = AnalyseMammo(series);
        Assert.Equal(1, middle.Fit.Stations.Single().ViewerIndex);
        Assert.Equal(3.0, middle.Readings[AcrMammoAnalyzer.ImageCountReading]);
        var pinned = Mammo.Analyse(PhantomAnalysisInputs.Of(AcrMammoAnalyzer.ImageRole, series),
            new PhantomAnalysisSettings(AcrMammoAnalyzer.DiskPreset, new Dictionary<string, int> { [AcrMammoAnalyzer.ImageStation] = 2 }),
            TestContext.Current.CancellationToken);
        Assert.Equal(StationState.Pinned, pinned.Fit.Stations.Single().State);
        Assert.Equal(2, pinned.Fit.Stations.Single().ViewerIndex);
    }

    [Fact]
    public void The_ACR_DM_criteria_judge_the_three_scores()
    {
        var table = CriteriaTables.ForModality("MG").Single();
        Assert.Equal(CriteriaOutcome.Pass, table.Evaluate(AcrMammoAnalyzer.FibersTest, ProtocolFamily.Mammography, 2).Outcome);
        Assert.Equal(CriteriaOutcome.Fail, table.Evaluate(AcrMammoAnalyzer.SpecksTest, ProtocolFamily.Mammography, 2.5).Outcome);
        Assert.Equal(CriteriaOutcome.Fail, table.Evaluate(AcrMammoAnalyzer.MassesTest, ProtocolFamily.Mammography, 1.5).Outcome);
        Assert.Empty(CriteriaTables.ForModality("DX").Single().Limits);
    }
}
