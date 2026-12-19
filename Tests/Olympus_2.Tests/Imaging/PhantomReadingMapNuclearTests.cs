using System.Globalization;
using Olympus.PhantomQa;
using Olympus.PhantomQa.Nm;
using Olympus.Simulation.Criteria;
using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Tests.Imaging;

/// <summary>Phantom reading fill for the nuclear-medicine analyses (B5.11, B5.12, B5.14): the gamma-camera flood, the ACR PET phantom and the registration fill the NM suites' typed rows.</summary>
public class PhantomReadingMapNuclearTests
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    private static IReadOnlyList<SuitePage> Pages(string modality)
    {
        var file = PracticeDefaults.Files.Single(f => f.Modality == modality).SuiteFile;
        return SuiteJson.ReadFile(PracticeDefaults.ReadResource(file)).Result.Definition!.Pages;
    }

    private static PhantomFillPlan Plan(IReadOnlyList<PhantomFillSource> sources, IReadOnlyList<SuitePage> pages) =>
        PhantomReadingMap.Plan(sources, pages, (_, _, _, _) => null, Culture);

    private static PhantomCellFill Cell(PhantomFillPlan plan, string page, string table, int row, string column) =>
        plan.Cells.Single(c => c.PageId == page && c.TableId == table && c.Row == row && c.ColumnId == column);

    private static PhantomFillSource Flood(string name, double head = 2, double counts = 12000)
    {
        var measured = new Dictionary<string, double>
        {
            [GammaFloodAnalyzer.CfovIntegralTest] = 2.34, [GammaFloodAnalyzer.CfovXTest] = 1.1, [GammaFloodAnalyzer.CfovYTest] = 1.2,
            [GammaFloodAnalyzer.UfovIntegralTest] = 3.45, [GammaFloodAnalyzer.UfovXTest] = 1.3, [GammaFloodAnalyzer.UfovYTest] = 1.4,
            [GammaFloodAnalyzer.CfovDifferentialTest] = 1.2, [GammaFloodAnalyzer.UfovDifferentialTest] = 1.4, [GammaFloodAnalyzer.CountsTest] = counts,
        };
        return new PhantomFillSource(name, GammaFloodAnalyzer.AnalyzerId, ProtocolFamily.AdultAbdomen, measured, new Dictionary<string, double>(),
            new Dictionary<string, double> { [GammaFloodAnalyzer.HeadReading] = head }, name);
    }

    [Fact]
    public void A_flood_fills_its_heads_row_of_the_intrinsic_or_the_system_table()
    {
        var pages = Pages(Modalities.NMGammaCamera);
        var intrinsic = Plan([Flood("Intrinsic flood Tc99m")], pages);
        Assert.Equal("2.34", Cell(intrinsic, "intrinsicFlood", "results", 2, "cfovInt").New);
        Assert.Equal("3.45", Cell(intrinsic, "intrinsicFlood", "results", 2, "ufovInt").New);
        Assert.Equal("1.40", Cell(intrinsic, "intrinsicFlood", "results", 2, "ufovDiff").New);
        Assert.DoesNotContain(intrinsic.Cells, c => c.PageId == "systemFlood");
        var system = Plan([Flood("System flood LEHR", head: 1)], pages);
        Assert.Equal("2.34", Cell(system, "systemFlood", "results", 1, "cfovInt").New);
        // the pass/fail column is the suite's own formula
        Assert.DoesNotContain(system.Cells, c => c.ColumnId == "ok");
    }

    [Fact]
    public void A_low_count_flood_says_it_is_not_comparable_with_NEMA_and_an_unnamed_one_goes_to_the_intrinsic_table()
    {
        var plan = Plan([Flood("Flood", counts: 800)], Pages(Modalities.NMGammaCamera));
        Assert.Contains(plan.Notes, n => n.Contains("not comparable", StringComparison.Ordinal));
        Assert.Contains(plan.Notes, n => n.Contains("fills the intrinsic flood", StringComparison.Ordinal));
        Assert.Contains(plan.Cells, c => c.PageId == "intrinsicFlood");
    }

    private static PhantomFillSource Pet(bool header, Dictionary<string, double>? confirmed = null)
    {
        var readings = new Dictionary<string, double> { [PetReadings.ScanHour] = 11, [PetReadings.HalfLifeSeconds] = 6586.2 };
        if (header) readings[PetReadings.SuvFactor] = 0.001;
        foreach (var (_, id) in PhantomReadingMap.PetSuvRows)
        {
            readings[PhantomReadings.Mean(id)] = 1000;
            readings[PetReadings.Max(id)] = id.StartsWith("hot", StringComparison.Ordinal) ? 4000 : 1100;
            readings[PetReadings.Min(id)] = 900;
        }
        return new PhantomFillSource("ACR PET", AcrPetAnalyzer.AnalyzerId, ProtocolFamily.AdultAbdomen, new Dictionary<string, double>(),
            confirmed ?? new Dictionary<string, double>(), readings, "ACR PET");
    }

    [Fact]
    public void The_ACR_PET_phantom_fills_the_measured_SUV_rows_from_the_header_factor()
    {
        var plan = Plan([Pet(true)], Pages(Modalities.NMPET));
        Assert.Equal("4.00", Cell(plan, "suv", "values", 1, "maxSuv").New);   // 25 mm
        Assert.Equal("1.00", Cell(plan, "suv", "values", 1, "meanSuv").New);
        Assert.Equal("0.90", Cell(plan, "suv", "values", 8, "minSuv").New);   // Background
        Assert.Equal("1.10", Cell(plan, "suv", "values", 6, "maxSuv").New);   // Air
        Assert.Equal(24, plan.Cells.Count(c => c.TableId == "values"));
    }

    [Fact]
    public void Without_a_header_factor_the_SUV_waits_for_the_typed_phantom_and_the_typed_values_win()
    {
        var pages = Pages(Modalities.NMPET);
        var none = Plan([Pet(false)], pages);
        Assert.Empty(none.Cells);
        Assert.Contains(none.Notes, n => n.Contains("Confirm the phantom's activity", StringComparison.Ordinal));
        // 6000 mL with 50 MBq at 10:00 scanned at 11:00 (half-life 6586.2 s): 50e6 × 2^(−3600/6586.2) = 34.2 MBq → factor 6000 ÷ 34.2e6
        var typed = new Dictionary<string, double> { [AcrPetAnalyzer.TypedActivityTest] = 50, [AcrPetAnalyzer.TypedVolumeTest] = 6000, [AcrPetAnalyzer.TypedAssayTest] = 10 };
        var plan = Plan([Pet(false, typed)], pages);
        double factor = 6000 / (50e6 * Math.Pow(2, -3600 / 6586.2));
        Assert.Equal((1000 * factor).ToString("0.00", Culture), Cell(plan, "suv", "values", 1, "meanSuv").New);
        var both = Plan([Pet(true, typed)], pages);
        Assert.Equal((1000 * factor).ToString("0.00", Culture), Cell(both, "suv", "values", 1, "meanSuv").New);
    }

    [Fact]
    public void The_registration_fills_the_point_source_rows_with_the_offset_and_the_pixel_size()
    {
        var measured = new Dictionary<string, double> { [RegistrationAnalyzer.OffsetTest(1)] = 1.234, [RegistrationAnalyzer.OffsetTest(2)] = 2.5, [RegistrationAnalyzer.OffsetTest(3)] = 3.1 };
        var source = new PhantomFillSource("PET/CT", RegistrationAnalyzer.AnalyzerId, ProtocolFamily.AdultAbdomen, measured, new Dictionary<string, double>(),
            new Dictionary<string, double> { [RegistrationAnalyzer.PixelReading] = 4.07 }, "PET/CT");
        var plan = Plan([source], Pages(Modalities.NMPET));
        Assert.Equal("1.23", Cell(plan, "coreg", "position", 1, "distance").New);
        Assert.Equal("4.07", Cell(plan, "coreg", "position", 3, "tolerance").New);
        Assert.DoesNotContain(plan.Cells, c => c.TableId == "position" && c.Row > 3);
        Assert.DoesNotContain(plan.Cells, c => c.ColumnId == "over");
    }

    [Fact]
    public void The_NEMA_image_quality_analysis_has_no_suite_row_and_says_so()
    {
        var source = new PhantomFillSource("NEMA IQ", NemaIqPetAnalyzer.AnalyzerId, ProtocolFamily.AdultAbdomen, new Dictionary<string, double>(),
            new Dictionary<string, double>(), new Dictionary<string, double>(), "NEMA IQ");
        Assert.Contains(Plan([source], Pages(Modalities.NMPET)).Notes, n => n.Contains("no readings that analysis fills", StringComparison.Ordinal));
    }
}
