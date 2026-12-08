using System.Globalization;
using Olympus.PhantomQa;
using Olympus.PhantomQa.Mr;
using Olympus.Simulation.Criteria;
using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Tests.Imaging;

/// <summary>Phantom reading fill (ADD-015 Phase 2): which MRI practice suite cells an ACR MRI large phantom analysis fills.</summary>
public class PhantomReadingMapMriTests
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    private static IReadOnlyList<SuitePage> MriPages()
    {
        var file = PracticeDefaults.Files.Single(f => f.Modality == Modalities.MRI).SuiteFile;
        return SuiteJson.ReadFile(PracticeDefaults.ReadResource(file)).Result.Definition!.Pages;
    }

    private static PhantomFillSource Source(double echoTime, string name = "ACR T1", bool localizer = true, double signal = 1000)
    {
        var readings = new Dictionary<string, double>
        {
            [PhantomReadings.EchoTimeMs] = echoTime,
            [AcrMriLargeAnalyzer.DiameterReading(1, 90)] = 190.4, [AcrMriLargeAnalyzer.DiameterReading(1, 0)] = 189.6,
            [AcrMriLargeAnalyzer.DiameterReading(5, 90)] = 190.2, [AcrMriLargeAnalyzer.DiameterReading(5, 0)] = 189.8,
            [AcrMriLargeAnalyzer.DiameterReading(5, 45)] = 190.9, [AcrMriLargeAnalyzer.DiameterReading(5, 135)] = 189.1,
            [AcrMriLargeAnalyzer.RampTopReading] = 26.4, [AcrMriLargeAnalyzer.RampBottomReading] = 24.6,
            [AcrMriLargeAnalyzer.BarReading(1, false)] = 40.0, [AcrMriLargeAnalyzer.BarReading(1, true)] = 42.5,
            [AcrMriLargeAnalyzer.BarReading(11, false)] = 41.0, [AcrMriLargeAnalyzer.BarReading(11, true)] = 40.0,
            [PhantomReadings.Mean(AcrMriLargeAnalyzer.UniformityLargeRoi)] = signal,
            [PhantomReadings.Mean(AcrMriLargeAnalyzer.UniformityHighRoi)] = signal * 1.04,
            [PhantomReadings.Mean(AcrMriLargeAnalyzer.UniformityLowRoi)] = signal * 0.95,
        };
        if (localizer) readings[AcrMriLargeAnalyzer.LengthReading] = 148.3;
        foreach (var (side, mean) in new[] { ("Top", 6.25), ("Bottom", 6.5), ("Left", 5.75), ("Right", 5.5) })
        {
            readings[PhantomReadings.Mean(AcrMriLargeAnalyzer.GhostRoiId(side))] = mean;
            readings[PhantomReadings.Sd(AcrMriLargeAnalyzer.GhostRoiId(side))] = 3.126;
        }
        return new PhantomFillSource(name, AcrMriLargeAnalyzer.AnalyzerId, ProtocolFamily.MrBelowThreeTesla, new Dictionary<string, double>(),
            new Dictionary<string, double>(), readings, name);
    }

    private static PhantomFillPlan Plan(IReadOnlyList<PhantomFillSource> sources, Dictionary<(string Table, string Column, int Row), string>? stored = null) =>
        PhantomReadingMap.Plan(sources, MriPages(), (_, table, column, row) => stored?.GetValueOrDefault((table, column, row)), Culture);

    private static PhantomCellFill Cell(PhantomFillPlan plan, string table, int row, string column) =>
        plan.Cells.Single(c => c.TableId == table && c.Row == row && c.ColumnId == column);

    [Fact]
    public void The_T1_series_fills_geometry_thickness_position_and_coil_row_1()
    {
        var plan = Plan([Source(20)]);

        Assert.All(plan.Cells, c => Assert.True(c.Ticked));
        Assert.Equal("148.3", Cell(plan, "measurements", 1, "measured").New);   // Sag. Localizer - Vertical
        Assert.Equal("190.4", Cell(plan, "measurements", 2, "measured").New);   // Slice 1 - Vertical
        Assert.Equal("189.6", Cell(plan, "measurements", 3, "measured").New);   // Slice 1 - Horizontal
        Assert.Equal("190.9", Cell(plan, "measurements", 6, "measured").New);   // Slice 5 - UL to LR
        Assert.Equal("189.1", Cell(plan, "measurements", 7, "measured").New);   // Slice 5 - UR to LL
        Assert.Equal("26.4", Cell(plan, "protocols", 1, "topLength").New);
        Assert.Equal("24.6", Cell(plan, "protocols", 1, "bottomLength").New);
        Assert.Equal("2.5", Cell(plan, "bars", 1, "diff").New);
        Assert.Equal("1.0", Cell(plan, "bars", 2, "diff").New);
        Assert.Equal("1000.0", Cell(plan, "volume", 1, "sigMean").New);
        Assert.Equal("1040.0", Cell(plan, "volume", 1, "sigMax").New);
        Assert.Equal("950.0", Cell(plan, "volume", 1, "sigMin").New);
        Assert.Equal("6.25", Cell(plan, "volume", 1, "tMean").New);
        Assert.Equal("3.13", Cell(plan, "volume", 1, "rSd").New);
        Assert.DoesNotContain(plan.Cells, c => c.TableId is "holes" or "spokes" || c.Row > 2 && c.TableId is "bars" || c.TableId == "volume" && c.Row != 1);
        Assert.Contains(plan.Notes, n => n.Contains("read by eye", StringComparison.Ordinal));
    }

    [Fact]
    public void The_longer_bar_is_filled_only_where_it_differs_from_the_default()
    {
        // the suite's defaults are Right (slice 1) and Left (slice 11); this T1 has the right bar longer on slice 1, the left on slice 11
        var plan = Plan([Source(20)]);
        Assert.DoesNotContain(plan.Cells, c => c.TableId == "bars" && c.ColumnId == "longer");

        var flipped = Source(20);
        var readings = (Dictionary<string, double>)flipped.Readings;
        readings[AcrMriLargeAnalyzer.BarReading(1, true)] = 38.0;
        var cell = Cell(Plan([flipped]), "bars", 1, "longer");
        Assert.Equal("Left", cell.New);
    }

    [Fact]
    public void The_T2_series_fills_the_T2_rows_and_leaves_geometry_to_the_T1()
    {
        var plan = Plan([Source(80, "ACR T2", signal: 600), Source(20)]);

        Assert.Equal("ACR T1", Cell(plan, "measurements", 2, "measured").Source);
        Assert.Equal("ACR T2", Cell(plan, "protocols", 2, "topLength").Source);
        Assert.Equal("ACR T2", Cell(plan, "bars", 3, "diff").Source);
        Assert.Equal("ACR T2", Cell(plan, "bars", 4, "diff").Source);
        Assert.Equal("600.0", Cell(plan, "volume", 2, "sigMean").New);
        Assert.Equal("1000.0", Cell(plan, "volume", 1, "sigMean").New);
    }

    [Fact]
    public void A_second_T2_series_never_takes_the_longer_bar_the_first_left_at_its_default()
    {
        var site = Source(80, "SITE AX T2");
        ((Dictionary<string, double>)site.Readings)[AcrMriLargeAnalyzer.BarReading(11, true)] = 45.0;   // the site series says Right on slice 11
        var plan = Plan([Source(80, "ACR T2"), site]);
        Assert.DoesNotContain(plan.Cells, c => c.TableId == "bars" && c.ColumnId == "longer");
    }

    [Fact]
    public void A_medium_phantom_analysis_says_the_geometry_constants_are_the_large_phantoms()
    {
        var medium = Source(20);
        ((Dictionary<string, double>)medium.Readings)[AcrMriLargeAnalyzer.PhantomDiameterReading] = 165;
        Assert.Contains(Plan([medium]).Notes, n => n.Contains("medium phantom", StringComparison.Ordinal));
        Assert.DoesNotContain(Plan([Source(20)]).Notes, n => n.Contains("medium phantom", StringComparison.Ordinal));
    }

    [Fact]
    public void Without_an_echo_time_the_description_decides_T1_or_T2()
    {
        var t2 = Source(80, "ACR T2");
        ((Dictionary<string, double>)t2.Readings).Remove(PhantomReadings.EchoTimeMs);
        Assert.True(PhantomReadingMap.IsT2(t2));
        Assert.False(PhantomReadingMap.IsT2(Source(20)));
    }

    [Fact]
    public void A_typed_reading_starts_unticked_and_no_localizer_says_where_to_get_the_length()
    {
        var plan = Plan([Source(20, localizer: false)], new() { [("protocols", "topLength", 1)] = "27.0" });

        var typed = Cell(plan, "protocols", 1, "topLength");
        Assert.False(typed.Ticked);
        Assert.Equal("27.0", typed.Old);
        Assert.DoesNotContain(plan.Cells, c => c.TableId == "measurements" && c.Row == 1);
        Assert.Contains(plan.Notes, n => n.Contains("sagittal localizer", StringComparison.Ordinal));
    }

    [Fact]
    public void An_MRI_analysis_finds_nothing_to_fill_in_the_CT_suite()
    {
        var file = PracticeDefaults.Files.Single(f => f.Modality == Modalities.CT).SuiteFile;
        var ct = SuiteJson.ReadFile(PracticeDefaults.ReadResource(file)).Result.Definition!.Pages;
        var plan = PhantomReadingMap.Plan([Source(20)], ct, (_, _, _, _) => null, Culture);
        Assert.Empty(plan.Cells);
    }
}
