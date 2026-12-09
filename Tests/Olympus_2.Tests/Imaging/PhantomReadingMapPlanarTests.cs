using System.Globalization;
using FellowOakDicom;
using Olympus.PhantomQa;
using Olympus.PhantomQa.Fluoro;
using Olympus.PhantomQa.Us;
using Olympus.Simulation.Criteria;
using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services.Dicom;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.PhantomAnalysis;

namespace Olympus_2.Tests.Imaging;

/// <summary>Phantom reading fill for fluoroscopy and ultrasound images (item 31): which practice suite cells their analyses fill.</summary>
public class PhantomReadingMapPlanarTests
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    private static IReadOnlyList<SuitePage> Pages(string modality)
    {
        var file = PracticeDefaults.Files.Single(f => f.Modality == modality).SuiteFile;
        return SuiteJson.ReadFile(PracticeDefaults.ReadResource(file)).Result.Definition!.Pages;
    }

    private static PhantomFillPlan Plan(string modality, PhantomFillSource source, Dictionary<(string Table, string Column, int Row), string>? stored = null) =>
        PhantomReadingMap.Plan([source], Pages(modality), (_, table, column, row) => stored?.GetValueOrDefault((table, column, row)), Culture);

    private static PhantomCellFill Cell(PhantomFillPlan plan, string table, int row, string column) =>
        plan.Cells.Single(c => c.TableId == table && c.Row == row && c.ColumnId == column);

    private static PhantomFillSource Fluoro(Dictionary<string, double>? confirmed = null) => new("Mesh spot", FluoroAnalyzer.AnalyzerId,
        ProtocolFamily.MrBelowThreeTesla, new Dictionary<string, double> { [FluoroAnalyzer.UniformityTest] = 4 },
        confirmed ?? new Dictionary<string, double> { [FluoroAnalyzer.MeshTest] = 30, [FluoroAnalyzer.LowContrastTargetTest] = 3.1, [FluoroAnalyzer.LowContrastLevelTest] = 0.8 },
        new Dictionary<string, double> { [PhantomReadings.Kvp] = 72, [FluoroAnalyzer.TubeCurrentReading] = 2.4 }, "Mesh spot");

    private static PhantomFillSource Ultrasound(string description = "C1-6 phantom", Dictionary<string, double>? confirmed = null) => new(description,
        UltrasoundAnalyzer.AnalyzerId, ProtocolFamily.MrBelowThreeTesla, new Dictionary<string, double>(),
        confirmed ?? new Dictionary<string, double> { [UltrasoundAnalyzer.RingDownTest] = 3, [UltrasoundAnalyzer.CystAxialTest] = 5.5 },
        new Dictionary<string, double>
        {
            [UltrasoundAnalyzer.PenetrationReading] = 92, [UltrasoundAnalyzer.VerticalReading] = 70.4, [UltrasoundAnalyzer.VerticalTargetReading] = 70,
            [UltrasoundAnalyzer.HorizontalReading] = 40.2, [UltrasoundAnalyzer.HorizontalTargetReading] = 40,
        }, description);

    [Fact]
    public void A_confirmed_fluoroscopy_image_fills_the_image_quality_rows_with_its_technique()
    {
        var plan = Plan(Modalities.FluoroRoom, Fluoro());

        Assert.Equal("72", Cell(plan, "highContrast", 1, "kvp").New);
        Assert.Equal("2.4", Cell(plan, "highContrast", 1, "cur").New);
        Assert.Equal("30", Cell(plan, "highContrast", 1, "mesh").New);
        Assert.Equal("3.1", Cell(plan, "lowContrast", 1, "target").New);
        Assert.Equal("0.8", Cell(plan, "lowContrast", 1, "contrast").New);
        Assert.All(plan.Cells, c => Assert.True(c.Ticked));
        Assert.Equal(7, plan.Cells.Count);
    }

    [Fact]
    public void A_fluoroscopy_reading_goes_to_the_next_free_row_and_is_not_filled_twice()
    {
        var stored = new Dictionary<(string, string, int), string> { [("highContrast", "mesh", 1)] = "24", [("highContrast", "kvp", 1)] = "80" };
        var plan = Plan(Modalities.FluoroRoom, Fluoro(), stored);
        Assert.Equal("30", Cell(plan, "highContrast", 2, "mesh").New);
        Assert.DoesNotContain(plan.Cells, c => c.TableId == "highContrast" && c.Row == 1);

        // once entered, a second fill finds its own row and has nothing new to write
        foreach (var c in plan.Cells) stored[(c.TableId, c.ColumnId, c.Row)] = c.New;
        Assert.Empty(Plan(Modalities.FluoroRoom, Fluoro(), stored).Cells);
    }

    [Fact]
    public void An_unconfirmed_fluoroscopy_image_fills_nothing_and_says_what_to_confirm()
    {
        var plan = Plan(Modalities.FluoroRoom, Fluoro(new Dictionary<string, double>()));

        Assert.Empty(plan.Cells);
        Assert.Contains(plan.Notes, n => n.Contains("confirm the finest mesh", StringComparison.Ordinal));
    }

    [Fact]
    public void The_mini_c_arm_takes_the_tube_current_in_microamps()
    {
        var plan = Plan(Modalities.FluoroMiniCArm, Fluoro());

        Assert.Equal("2400", Cell(plan, "highContrast", 1, "cur").New);
    }

    [Fact]
    public void An_ultrasound_image_fills_its_transducers_row_in_the_pages_units()
    {
        var stored = new Dictionary<(string, string, int), string> { [("inventory", "model", 1)] = "L12-5", [("inventory", "model", 2)] = "C1-6" };
        var plan = Plan(Modalities.Ultrasound, Ultrasound(), stored);

        Assert.All(plan.Cells, c => Assert.Equal(2, c.Row));
        Assert.Equal("9.2", Cell(plan, "eval", 2, "dop").New);          // cm
        Assert.Equal("7.0", Cell(plan, "eval", 2, "vertT").New);
        Assert.Equal("7.04", Cell(plan, "eval", 2, "vertM").New);
        Assert.Equal("4.0", Cell(plan, "eval", 2, "horizT").New);
        Assert.Equal("4.02", Cell(plan, "eval", 2, "horizM").New);
        Assert.Equal("3", Cell(plan, "eval", 2, "ringDown").New);       // mm
        Assert.Equal("5.5", Cell(plan, "eval", 2, "axial").New);
        Assert.DoesNotContain(plan.Cells, c => c.ColumnId == "lateral");  // not confirmed yet
        Assert.DoesNotContain(plan.Notes, n => n.Contains("check it is the right transducer", StringComparison.Ordinal));
    }

    [Fact]
    public void An_ultrasound_image_naming_no_transducer_takes_the_first_free_row_and_says_so()
    {
        var plan = Plan(Modalities.Ultrasound, Ultrasound("Phantom"));

        Assert.All(plan.Cells, c => Assert.Equal(1, c.Row));
        Assert.Contains(plan.Notes, n => n.Contains("check it is the right transducer", StringComparison.Ordinal));
    }

    [Fact]
    public void A_pin_target_typed_for_other_pins_is_left_alone()
    {
        var stored = new Dictionary<(string, string, int), string> { [("eval", "vertT", 1)] = "4" };
        var plan = Plan(Modalities.Ultrasound, Ultrasound("Phantom"), stored);

        Assert.DoesNotContain(plan.Cells, c => c.ColumnId is "vertT" or "vertM");
        Assert.Equal("4.02", Cell(plan, "eval", 1, "horizM").New);
        Assert.Contains(plan.Notes, n => n.Contains("left as typed", StringComparison.Ordinal));
    }

    [Fact]
    public void The_validation_compares_the_ultrasound_readings_typed_for_the_same_pins()
    {
        var typed = new Dictionary<(string, string, int), string> { [("eval", "vertT", 1)] = "7", [("eval", "vertM", 1)] = "7.1", [("eval", "dop", 1)] = "9" };
        var checks = PhantomValidation.Compare("Test", [Ultrasound("Phantom")], Pages(Modalities.Ultrasound),
            (_, table, column, row) => typed.GetValueOrDefault((table, column, row)), Culture);

        Assert.Equal(2, checks.Count);   // the depth and the vertical distance; the target only places the row
        Assert.All(checks, c => Assert.True(c.Agrees));
    }

    [Fact]
    public void The_largest_centimetre_region_of_an_ultrasound_header_gives_the_scale()
    {
        var ds = new DicomDataset();
        DicomDataset Region(ushort units, uint x0, uint y0, uint x1, uint y1, double delta) => new()
        {
            { DicomTag.RegionSpatialFormat, (ushort)1 }, { DicomTag.PhysicalUnitsXDirection, units }, { DicomTag.PhysicalUnitsYDirection, units },
            { DicomTag.RegionLocationMinX0, x0 }, { DicomTag.RegionLocationMinY0, y0 }, { DicomTag.RegionLocationMaxX1, x1 }, { DicomTag.RegionLocationMaxY1, y1 },
            { DicomTag.PhysicalDeltaX, delta }, { DicomTag.PhysicalDeltaY, delta },
        };
        ds.Add(new DicomSequence(DicomTag.SequenceOfUltrasoundRegions, Region(3, 10, 10, 60, 60, 0.05), Region(3, 100, 50, 499, 849, 0.02), Region(4, 0, 0, 900, 900, 0.1)));

        var region = UltrasoundRegions.Of(ds);

        Assert.Equal(new UltrasoundRegion(100, 50, 499, 849, 0.2, 0.2), region);
        Assert.Null(UltrasoundRegions.Of(new DicomDataset()));
    }

    [Fact]
    public void Lines_of_a_phantom_without_criteria_have_no_verdict()
    {
        var window = new QaWindow("Image", 255, 128);
        var metrics = new[]
        {
            new QaMetric(UltrasoundAnalyzer.PenetrationTest, "Depth", "Depth of penetration", "cm", 9.2, null, 9.2, "", null, null, window),
            new QaMetric(UltrasoundAnalyzer.RingDownTest, "Read by eye", "Ring-down", "mm", null, null, null, "", null, null, window, Manual: true),
        };
        var lines = PhantomAnalysisLines.Build(metrics, null, new Dictionary<string, double>(), null, ProtocolFamily.AdultHead, BaselineTolerances.Default)
            .SelectMany(g => g.Lines).ToList();

        Assert.Null(lines[0].Verdict);
        Assert.Equal(string.Empty, lines[0].LimitText);
        Assert.Equal(PhantomAnalysisLines.ToReadText, lines[1].MeasuredText);
    }

    [Fact]
    public void The_fill_preview_offers_no_protocol_family_for_a_fluoroscopy_or_ultrasound_series()
    {
        var preview = new PhantomFillPreviewViewModel([Ultrasound(), Fluoro()], _ => new PhantomFillPlan([], []));

        Assert.All(preview.Sources, s => Assert.False(s.HasFamilyChoice));
    }
}
