using System.Globalization;
using Olympus.PhantomQa;
using Olympus.PhantomQa.Ct;
using Olympus.Simulation.Criteria;
using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services.Imaging;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Imaging;

/// <summary>Phantom analysis validation (ADD-015 Phase 5): the analysis of a signed test's series held against the readings typed there.</summary>
public class PhantomValidationTests
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    private static IReadOnlyList<SuitePage> CtPages()
    {
        var file = PracticeDefaults.Files.Single(f => f.Modality == Modalities.CT).SuiteFile;
        return SuiteJson.ReadFile(PracticeDefaults.ReadResource(file)).Result.Definition!.Pages;
    }

    private static PhantomFillSource Source() => new("ACR Abdomen", AcrCt464Analyzer.AnalyzerId, ProtocolFamily.AdultAbdomen,
        new Dictionary<string, double>(), new Dictionary<string, double>(),
        new Dictionary<string, double>
        {
            [PhantomReadings.Kvp] = 120, [PhantomReadings.Mean("water")] = 1.2, [PhantomReadings.Mean("bone")] = 912.3,
            [PhantomReadings.Mean("air")] = -992.1,
        }, "ACR Abdomen");

    private static IReadOnlyList<PhantomCheck> Compare(Dictionary<(string Table, string Column, int Row), string> typed) =>
        PhantomValidation.Compare("Unit 1, 2026-01-01", [Source()], CtPages(), (_, t, c, r) => typed.GetValueOrDefault((t, c, r)), Culture);

    [Fact]
    public void Typed_readings_are_compared_within_1_or_3_percent_and_untyped_cells_are_skipped()
    {
        var checks = Compare(new()
        {
            [("ctNumbers", "water", 2)] = "1.9",     // 0.7 off: within 1 HU
            [("ctNumbers", "teflon", 2)] = "950",    // 37.7 off: more than 3 % of 950
            [("ctKvp", "kvp", 1)] = "120",           // places the row, not a reading
        });

        var water = Assert.Single(checks, c => c.Typed == "1.9");
        Assert.True(water.Agrees);
        Assert.Equal(-0.7, water.Difference!.Value, 3);
        var teflon = Assert.Single(checks, c => c.Typed == "950");
        Assert.False(teflon.Agrees);
        Assert.Equal(2, checks.Count);                                  // air was analysed but not typed, so it is not compared
        Assert.All(checks, c => Assert.Equal("Unit 1, 2026-01-01", c.Test));
    }

    [Fact]
    public void The_tolerance_is_1_or_3_percent_whichever_is_larger()
    {
        Assert.Equal(1, PhantomValidation.Tolerance(5));
        Assert.Equal(30, PhantomValidation.Tolerance(-1000), 6);
    }

    [Fact]
    public void The_csv_has_a_header_quotes_text_and_writes_invariant_numbers()
    {
        var csv = PhantomValidation.Csv([new PhantomCheck("A \"B\"", "S", "T", "R", "C", "W", "1,5", "1.2", -0.3, true)]);
        var lines = csv.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("Test,Series,Table,Row,Column,Measured,Typed,Analysed,Difference,Agrees", lines[0]);
        Assert.Equal("\"A \"\"B\"\"\",\"S\",\"T\",\"R\",\"C\",\"W\",\"1,5\",\"1.2\",-0.3,yes", lines[1]);
    }

    [Fact]
    public void The_summary_counts_agreeing_and_differing_readings()
    {
        var check = new PhantomCheck("t", "s", "T", "R", "C", "W", "1", "1", 0, true);
        var report = new PhantomValidationReport([check, check with { Agrees = false }], 1, 2, ["skipped"]);
        Assert.Equal("Compared 2 readings in 1 signed test: 1 agree (within 1 or 3 %), 1 differ. 1 series could not be analysed. Saved x.csv.",
            AdminViewModel.PhantomValidationSummary(report, "x.csv"));
        Assert.StartsWith("No signed test", AdminViewModel.PhantomValidationSummary(new PhantomValidationReport([], 0, 0, []), "x.csv"));
    }
}
