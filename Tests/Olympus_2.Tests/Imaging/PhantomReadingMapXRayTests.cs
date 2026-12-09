using System.Globalization;
using Olympus.PhantomQa;
using Olympus.PhantomQa.Xray;
using Olympus.Simulation.Criteria;
using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels.Simulation;

namespace Olympus_2.Tests.Imaging;

/// <summary>
/// Phantom reading fill for the X-ray analyses (improvement #31): which Mammography (Room) cells the ACR digital mammography phantom and
/// a flat field fill, and which X-Ray (Room) example suite cells a radiography flat field fills.
/// </summary>
public class PhantomReadingMapXRayTests
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    /// <summary>The Mammography (Room) pages for a unit of <paramref name="make"/> (Hologic is the base; GE and Siemens add their pages).</summary>
    private static IReadOnlyList<SuitePage> MammoPages(string? make = null)
    {
        var file = PracticeDefaults.Files.Single(f => f.Modality == Modalities.MammoRoom).SuiteFile;
        var definition = SuiteJson.ReadFile(PracticeDefaults.ReadResource(file)).Result.Definition!;
        return make is null ? definition.Pages : SuiteResolver.Resolve(definition, make, null).Pages;
    }

    private static IReadOnlyList<SuitePage> XRayExamplePages()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Olympus_2.sln"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        var read = SuiteJson.Read(File.ReadAllText(Path.Combine(dir!, "docs", "examples", "xray-room-suite", "xray-room.olympus-suite.json")));
        return read.Definition!.Pages;
    }

    private static PhantomFillSource Mammo(bool scores = true, int images = 1)
    {
        var readings = new Dictionary<string, double>
        {
            [PhantomReadings.Kvp] = 28, [PhantomReadings.ExposureMas] = 120, [AcrMammoAnalyzer.ImageCountReading] = images,
            [PhantomReadings.Mean(AcrMammoAnalyzer.BackgroundRoi)] = 512.34, [PhantomReadings.Sd(AcrMammoAnalyzer.BackgroundRoi)] = 9.876,
            [PhantomReadings.Mean(AcrMammoAnalyzer.DiskRoi)] = 430.1, [PhantomReadings.Sd(AcrMammoAnalyzer.DiskRoi)] = 9.1,
        };
        var confirmed = scores
            ? new Dictionary<string, double> { [AcrMammoAnalyzer.FibersTest] = 3.5, [AcrMammoAnalyzer.SpecksTest] = 4, [AcrMammoAnalyzer.MassesTest] = 3 }
            : new Dictionary<string, double>();
        return new PhantomFillSource("ACR DM", AcrMammoAnalyzer.AnalyzerId, ProtocolFamily.Mammography, new Dictionary<string, double>(), confirmed, readings, "ACR DM");
    }

    private static PhantomFillSource FlatField(ProtocolFamily family)
    {
        var readings = new Dictionary<string, double>();
        double value = 1000;
        foreach (var (id, _, _, _) in FlatFieldAnalyzer.RoiPlaces) readings[PhantomReadings.Mean(id)] = value += 10;
        return new PhantomFillSource("Flat field", FlatFieldAnalyzer.AnalyzerId, family, new Dictionary<string, double>(), new Dictionary<string, double>(), readings, "Flat field");
    }

    private static PhantomFillPlan Plan(IReadOnlyList<PhantomFillSource> sources, IReadOnlyList<SuitePage> pages,
        Dictionary<(string Table, string Column, int Row), string>? stored = null) =>
        PhantomReadingMap.Plan(sources, pages, (_, table, column, row) => stored?.GetValueOrDefault((table, column, row)), Culture);

    private static PhantomCellFill Cell(PhantomFillPlan plan, string page, string table, int row, string column) =>
        plan.Cells.Single(c => c.PageId == page && c.TableId == table && c.Row == row && c.ColumnId == column);

    [Fact]
    public void The_mammography_phantom_fills_the_current_SNR_row_and_the_confirmed_scores()
    {
        var plan = Plan([Mammo()], MammoPages());

        // SNR and CNR: row 3 is "Current"
        Assert.Equal("512.3", Cell(plan, "snr", "meas", 3, "bgMean").New);
        Assert.Equal("9.88", Cell(plan, "snr", "meas", 3, "bgSd").New);
        Assert.Equal("430.1", Cell(plan, "snr", "meas", 3, "sigMean").New);
        Assert.Equal("9.10", Cell(plan, "snr", "meas", 3, "sigSd").New);
        Assert.Equal("28", Cell(plan, "snr", "meas", 3, "kvp").New);
        Assert.Equal("120", Cell(plan, "snr", "meas", 3, "mas").New);
        Assert.DoesNotContain(plan.Cells, c => c.TableId == "meas" && c.Row != 3);
        // the scores, confirmed by eye: Hologic's conventional row and GE's 2D row
        Assert.Equal("3.5", Cell(plan, "phantom", "scores", 1, "fibers").New);
        Assert.Equal("4", Cell(plan, "phantom", "scores", 1, "specks").New);
        Assert.Equal("3", Cell(plan, "phantom", "scores", 1, "masses").New);
        Assert.All(plan.Cells, c => Assert.True(c.Ticked));
        // GE's 2D phantom table
        Assert.Equal("3.5", Cell(Plan([Mammo()], MammoPages("GE")), "gePhantom", "p2d", 1, "fibers").New);
    }

    [Fact]
    public void Unconfirmed_scores_are_left_for_the_physicist_and_a_series_of_planes_fills_the_tomosynthesis_rows()
    {
        var unconfirmed = Plan([Mammo(scores: false)], MammoPages());
        Assert.DoesNotContain(unconfirmed.Cells, c => c.TableId is "scores" or "p2d");
        Assert.Contains(unconfirmed.Notes, n => n.Contains("scored by eye", StringComparison.Ordinal));

        var tomo = Plan([Mammo(images: 40)], MammoPages());
        Assert.Equal("3.5", Cell(tomo, "phantom", "scores", 2, "fibers").New);
        Assert.Equal("3.5", Cell(Plan([Mammo(images: 40)], MammoPages("GE")), "gePhantom", "p3d", 1, "fibers").New);
    }

    [Fact]
    public void A_typed_SNR_reading_starts_unticked()
    {
        var plan = Plan([Mammo()], MammoPages(), new() { [("meas", "bgMean", 3)] = "500" });
        var cell = Cell(plan, "snr", "meas", 3, "bgMean");
        Assert.False(cell.Ticked);
        Assert.Equal("500", cell.Old);
    }

    [Fact]
    public void A_mammography_flat_field_fills_the_Siemens_detector_uniformity_ROIs()
    {
        var plan = Plan([FlatField(ProtocolFamily.Mammography)], MammoPages("Siemens"));
        Assert.Equal(["1010.0", "1020.0", "1030.0", "1040.0", "1050.0"], Enumerable.Range(1, 5).Select(r => Cell(plan, "sieUni", "roi", r, "mpv").New));
    }

    [Fact]
    public void A_radiography_flat_field_fills_its_bucky_row_of_the_uniformity_table()
    {
        var pages = XRayExamplePages();
        var wall = Plan([FlatField(ProtocolFamily.RadiographyWall)], pages);
        Assert.Equal(["1010.0", "1020.0", "1030.0", "1040.0", "1050.0"], new[] { "c", "ul", "ur", "ll", "lr" }.Select(c => Cell(wall, "qap", "uniformity", 2, c).New));
        Assert.DoesNotContain(wall.Cells, c => c.Row == 1);

        var table = Plan([FlatField(ProtocolFamily.RadiographyTable)], pages);
        Assert.Equal("1010.0", Cell(table, "qap", "uniformity", 1, "c").New);
        // the practice X-ray suites have no flat-field table: nothing to fill
        Assert.DoesNotContain(Plan([FlatField(ProtocolFamily.RadiographyTable)], MammoPages()).Cells, c => c.TableId == "uniformity");
    }

    [Fact]
    public void The_validation_compares_typed_mammography_readings_with_the_analysis()
    {
        var typed = new Dictionary<(string Table, string Column, int Row), string> { [("meas", "bgMean", 3)] = "512", [("meas", "sigMean", 3)] = "460" };
        var checks = PhantomValidation.Compare("SNR", [Mammo()], MammoPages(), (_, t, c, r) => typed.GetValueOrDefault((t, c, r)), Culture);
        Assert.True(checks.Single(c => c.Typed == "512").Agrees);
        Assert.False(checks.Single(c => c.Typed == "460").Agrees);
    }

    [Fact]
    public async Task A_DX_image_without_a_patient_position_is_read_on_its_pixel_grid_and_analysed()
    {
        using var t = new TempFolder();
        const int Size = 160;
        var pixels = Enumerable.Range(0, Size * Size).Select(i => 1000 + (i * 7919 % 41) - 20).ToArray();
        var ds = Olympus_2.Services.Imaging.SyntheticDicom.MonoSlice(pixels: pixels, rows: Size, cols: Size, withSpacing: false, modality: "DX");
        ds.Remove(FellowOakDicom.DicomTag.ImagePositionPatient);
        ds.Remove(FellowOakDicom.DicomTag.ImageOrientationPatient);
        ds.AddOrUpdate(FellowOakDicom.DicomTag.ImagerPixelSpacing, "0.5", "0.5");
        ds.AddOrUpdate(FellowOakDicom.DicomTag.KVP, "70");
        ds.AddOrUpdate(FellowOakDicom.DicomTag.Exposure, "10");
        new FellowOakDicom.DicomFile(ds).Save(Path.Combine(t.Path, "flat.dcm"));
        var scan = await Olympus_2.Services.Dicom.DicomSeriesLoader.ScanAsync([t.Path], null, TestContext.Current.CancellationToken);

        var input = Olympus_2.Services.Imaging.PhantomQaSeries.From(scan.Series.Single(), cancellationToken: TestContext.Current.CancellationToken);
        var slice = Assert.Single(input.Slices);
        Assert.Equal([0.0, 0, 0], slice.PositionMm);
        Assert.Equal(0.5, slice.RowSpacingMm);
        Assert.Equal(10.0, input.Number(QaAttributes.ExposureMas));
        var analyzer = PhantomAnalyzers.Choose("DX", "Flat field");
        Assert.IsType<FlatFieldAnalyzer>(analyzer);
        var result = analyzer.Analyse(PhantomAnalysisInputs.Of(FlatFieldAnalyzer.ImageRole, input), PhantomAnalysisSettings.For(FlatFieldAnalyzer.Tg150Preset),
            TestContext.Current.CancellationToken);
        Assert.InRange(result.Readings[PhantomReadings.Mean(FlatFieldAnalyzer.CentreRoi)], 990, 1010);
        Assert.Equal(70.0, result.Readings[PhantomReadings.Kvp]);
    }

    [Fact]
    public void The_X_ray_families_are_chosen_among_themselves()
    {
        Assert.Equal(ProtocolFamilyChoice.XRay, ProtocolFamilyChoice.GroupOf(ProtocolFamily.RadiographyWall));
        Assert.Equal(ProtocolFamilyChoice.Mr, ProtocolFamilyChoice.GroupOf(ProtocolFamily.MrThreeTesla));
        Assert.Equal(ProtocolFamilyChoice.All, ProtocolFamilyChoice.GroupOf(ProtocolFamily.AdultHead));
        Assert.Equal("Wall bucky", ProtocolFamilyChoice.Of(ProtocolFamily.RadiographyWall).Label);
        Assert.Equal("Wall bucky", PhantomReadingMap.DetectorRowLabel(ProtocolFamily.RadiographyWall));
    }
}
