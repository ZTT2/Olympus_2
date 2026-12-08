using System.Globalization;
using Olympus.PhantomQa;
using Olympus.PhantomQa.Ct;
using Olympus.Simulation.Criteria;
using Olympus.Simulation.Truth;
using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Tests.Imaging;

/// <summary>Phantom reading fill (ADD-015 Phase 1): which CT (ACR) practice suite cells an ACR CT phantom analysis fills.</summary>
public class PhantomReadingMapTests
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    private static IReadOnlyList<SuitePage> CtPages()
    {
        var file = PracticeDefaults.Files.Single(f => f.Modality == Modalities.CT).SuiteFile;
        return SuiteJson.ReadFile(PracticeDefaults.ReadResource(file)).Result.Definition!.Pages;
    }

    private static PhantomFillSource Source(ProtocolFamily family, string name = "ACR Abdomen", double kvp = 120, double offset = 0,
        Dictionary<string, double>? confirmed = null, bool beads = true)
    {
        var readings = new Dictionary<string, double>
        {
            [PhantomReadings.Kvp] = kvp, [PhantomReadings.SliceThicknessMm] = 5,
            [PhantomReadings.Mean("water")] = 1.2 + offset, [PhantomReadings.Mean("polyethylene")] = -95.4, [PhantomReadings.Mean("acrylic")] = 121.6,
            [PhantomReadings.Mean("bone")] = 912.3, [PhantomReadings.Mean("air")] = -992.1,
            [PhantomReadings.Mean(TruthRois.Rod)] = 92.5, [PhantomReadings.Mean(TruthRois.RodBackground)] = 86.1, [PhantomReadings.Sd(TruthRois.RodBackground)] = 4.04,
            [PhantomReadings.Mean(TruthRois.UniformityCentre)] = 0.4,
        };
        foreach (var (hour, _, _) in TruthRois.EdgeHours) readings[PhantomReadings.Mean(TruthRois.Edge(hour))] = 1.0 + int.Parse(hour, Culture) / 10.0;
        if (beads) readings[PhantomReadings.BeadDistanceMm] = 100.3;
        return new PhantomFillSource(name, AcrCt464Analyzer.AnalyzerId, family, new Dictionary<string, double> { ["resolution"] = 6.5 },
            confirmed ?? new Dictionary<string, double>(), readings, name);
    }

    private static PhantomFillPlan Plan(IReadOnlyList<PhantomFillSource> sources, Dictionary<(string Table, string Column, int Row), string>? stored = null) =>
        PhantomReadingMap.Plan(sources, CtPages(), (_, table, column, row) => stored?.GetValueOrDefault((table, column, row)), Culture);

    private static PhantomCellFill Cell(PhantomFillPlan plan, string table, int row, string column) =>
        plan.Cells.Single(c => c.TableId == table && c.Row == row && c.ColumnId == column);

    [Fact]
    public void An_adult_abdomen_analysis_fills_its_rows_of_the_phantom_tables()
    {
        var plan = Plan([Source(ProtocolFamily.AdultAbdomen)]);

        Assert.All(plan.Cells, c => Assert.Equal("phantom", c.PageId));
        Assert.All(plan.Cells, c => Assert.True(c.Ticked));
        Assert.Equal("1.2", Cell(plan, "ctNumbers", 2, "water").New);          // row 2 is Adult Abdomen
        Assert.Equal("912.3", Cell(plan, "ctNumbers", 2, "teflon").New);       // the bone insert is the suite's Teflon
        Assert.Equal("4.0", Cell(plan, "contrast", 2, "bsd").New);
        Assert.Equal("6.5", Cell(plan, "resolution", 1, "lp").New);            // resolution row 1 is Adult Abdomen
        Assert.Equal("0.4", Cell(plan, "uniformity", 1, "avg").New);           // Center of Field
        Assert.Equal("1.3", Cell(plan, "uniformity", 2, "avg").New);           // 3 o'clock
        Assert.Equal("120", Cell(plan, "ctKvp", 1, "kvp").New);
        Assert.Equal("ACR Abdomen", Cell(plan, "ctKvp", 1, "technique").New);
        Assert.Equal("100.3", Cell(plan, "distance", 1, "meas").New);
        Assert.DoesNotContain(plan.Cells, c => c.TableId == "thickness");      // the wire count is not confirmed yet
        Assert.Empty(plan.Notes);
    }

    [Fact]
    public void The_wire_count_fills_image_thickness_only_once_confirmed_on_the_row_of_its_width()
    {
        var plan = Plan([Source(ProtocolFamily.AdultAbdomen, confirmed: new() { ["slice-width"] = 5.25 })]);
        var meas = Cell(plan, "thickness", 2, "meas");                          // the 5 mm row (defaults 2.5, 5, 7.5)
        Assert.Equal("5.25", meas.New);
        Assert.DoesNotContain(plan.Cells, c => c.TableId == "thickness" && c.ColumnId == "sel");   // the default already says 5
    }

    [Fact]
    public void A_head_analysis_fills_the_head_rows_and_has_no_resolution_row()
    {
        var plan = Plan([Source(ProtocolFamily.AdultAbdomen), Source(ProtocolFamily.AdultHead, "ACR Head", offset: 2)]);
        Assert.Equal("3.2", Cell(plan, "ctNumbers", 1, "water").New);
        Assert.Equal("1.2", Cell(plan, "ctNumbers", 2, "water").New);
        Assert.Contains(plan.Notes, n => n.Contains("ACR Head", StringComparison.Ordinal) && n.Contains("Adult Head", StringComparison.Ordinal));
        Assert.Single(plan.Cells, c => c.TableId == "uniformity" && c.Row == 1);   // uniformity from the abdomen only
        // same kVp: one kVp row, filled by the abdomen series
        Assert.Single(plan.Cells, c => c.TableId == "ctKvp" && c.ColumnId == "water");
    }

    [Fact]
    public void The_abdomen_goes_first_whatever_the_order_and_another_kvp_takes_the_next_row()
    {
        var plan = Plan([Source(ProtocolFamily.AdultHead, "ACR Head 100 kV", kvp: 100, offset: 3), Source(ProtocolFamily.AdultAbdomen)]);
        Assert.Equal("0.4", Cell(plan, "uniformity", 1, "avg").New);
        Assert.Equal("120", Cell(plan, "ctKvp", 1, "kvp").New);
        Assert.Equal("100", Cell(plan, "ctKvp", 2, "kvp").New);
        Assert.Equal("4.2", Cell(plan, "ctKvp", 2, "water").New);
    }

    [Fact]
    public void A_typed_value_starts_unticked_and_an_equal_one_is_left_out()
    {
        var stored = new Dictionary<(string, string, int), string> { [("ctNumbers", "water", 2)] = "3.0", [("ctNumbers", "air", 2)] = "-992.1" };
        var plan = Plan([Source(ProtocolFamily.AdultAbdomen)], stored);
        var water = Cell(plan, "ctNumbers", 2, "water");
        Assert.False(water.Ticked);
        Assert.Equal("3.0", water.Old);
        Assert.DoesNotContain(plan.Cells, c => c.TableId == "ctNumbers" && c.ColumnId == "air");
    }

    [Fact]
    public void An_existing_kvp_row_is_reused_and_a_pediatric_family_maps_to_its_row()
    {
        var stored = new Dictionary<(string, string, int), string> { [("ctKvp", "kvp", 1)] = "80", [("ctKvp", "kvp", 3)] = "120" };
        var plan = Plan([Source(ProtocolFamily.PediatricHead, "Ped Head")], stored);
        Assert.Equal("1.2", Cell(plan, "ctKvp", 3, "water").New);
        Assert.DoesNotContain(plan.Cells, c => c.TableId == "ctKvp" && c.ColumnId == "kvp");
        Assert.Equal("1.2", Cell(plan, "ctNumbers", 3, "water").New);           // row 3 is Pediatric Head
        Assert.DoesNotContain(plan.Cells, c => c.TableId == "resolution");
    }
}
