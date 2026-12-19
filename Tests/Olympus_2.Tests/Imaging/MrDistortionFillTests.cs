using System.Globalization;
using Olympus.PhantomQa;
using Olympus.PhantomQa.Mr;
using Olympus.Simulation.Criteria;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.ViewModels.PhantomAnalysis;

namespace Olympus_2.Tests.Imaging;

/// <summary>
/// The MR distortion map (B4.05) in the app: its readings fill the MRI suite's MR Simulation page, the suite's test judges each DSV's
/// maximum against its editable limit, and the analysis maps become the shared heat map with the analysis's bands.
/// </summary>
public class MrDistortionFillTests
{
    private static SuiteDefinition Mri() =>
        SuiteJson.ReadFile(PracticeDefaults.ReadResource(PracticeDefaults.Files.Single(f => f.Modality == Modalities.MRI).SuiteFile)).Result.Definition!;

    private static PhantomFillSource Source(DistortionCorrection correction = DistortionCorrection.ThreeD)
    {
        var readings = new Dictionary<string, double>
        {
            [MrDistortionAnalyzer.CorrectionReading] = (int)correction, [MrDistortionAnalyzer.SpacingReading] = 20,
        };
        double[] diameters = [200, 300, 400], max = [0.62, 1.48, 2.31], mean = [0.21, 0.44, 0.71];
        for (int n = 1; n <= 3; n++)
        {
            readings[MrDistortionAnalyzer.DsvReading(n, "diameter")] = diameters[n - 1];
            readings[MrDistortionAnalyzer.DsvReading(n, "points")] = 100 * n;
            readings[MrDistortionAnalyzer.DsvReading(n, "max")] = max[n - 1];
            readings[MrDistortionAnalyzer.DsvReading(n, "mean")] = mean[n - 1];
        }
        return new PhantomFillSource("3D T1 grid", MrDistortionAnalyzer.AnalyzerId, ProtocolFamily.MrBelowThreeTesla, new Dictionary<string, double>(),
            new Dictionary<string, double>(), readings, "3D T1 grid");
    }

    [Fact]
    public void A_distortion_map_fills_each_DSV_row_the_correction_and_marks_the_phantom_scanned()
    {
        var plan = PhantomReadingMap.Plan([Source()], Mri().Pages, (_, _, _, _) => null, CultureInfo.InvariantCulture);
        string Cell(string table, int row, string column) => plan.Cells.Single(c => c.TableId == table && c.Row == row && c.ColumnId == column).New;
        Assert.Equal("300", Cell("dsv", 2, "diameter"));
        Assert.Equal("2.31", Cell("dsv", 3, "maxMm"));
        Assert.Equal("0.21", Cell("dsv", 1, "meanMm"));
        Assert.Equal("3D", Cell("acquisition", 1, "correction"));
        Assert.Equal("20", Cell("acquisition", 1, "spacing"));
        Assert.Equal("Yes", Cell("tested", 1, "performed"));
        Assert.All(plan.Cells, c => Assert.Equal("mrSim", c.PageId));
        Assert.Empty(plan.Notes);
    }

    [Fact]
    public void An_unknown_correction_is_left_for_the_physicist()
    {
        var plan = PhantomReadingMap.Plan([Source(DistortionCorrection.Unknown)], Mri().Pages, (_, _, _, _) => null, CultureInfo.InvariantCulture);
        Assert.DoesNotContain(plan.Cells, c => c.ColumnId == "correction");
    }

    [Theory]
    [InlineData(0.62, 1.48, 2.31, TestStatus.Fail)]   // 400 mm DSV over its 2 mm limit
    [InlineData(0.62, 1.48, 1.9, TestStatus.Pass)]
    [InlineData(1.2, 1.48, 1.9, TestStatus.Fail)]     // 200 mm DSV over its 1 mm limit
    public void The_suite_test_judges_each_DSV_against_its_limit(double max200, double max300, double max400, string expected)
    {
        var result = Evaluate(performed: "Yes", [(200, max200), (300, max300), (400, max400)]);
        Assert.Equal(expected, result.Evaluation.Status);
    }

    [Fact]
    public void The_test_does_not_apply_until_the_phantom_is_scanned()
    {
        var result = Evaluate(performed: "No", [(200, 3.0)]);
        Assert.NotEqual(TestStatus.Fail, result.Evaluation.Status);
        Assert.NotEqual(TestStatus.Pass, result.Evaluation.Status);
    }

    private static SuiteTestResult Evaluate(string performed, (double Diameter, double Max)[] rows)
    {
        var definition = Mri();
        var unit = new Dictionary<string, UnitAttributeValue>(StringComparer.Ordinal)
        {
            ["make"] = new("Make", FormulaValue.Of("Siemens")), ["brand"] = new("Brand", FormulaValue.Of("Siemens")),
            ["model"] = new("Model", FormulaValue.Of("MAGNETOM Sola")), ["fieldStrength"] = new("fieldStrength", FormulaValue.Of(1.5)),
        };
        var resolved = SuiteResolver.Resolve(definition, "Siemens", "MAGNETOM Sola", unit);
        var entries = new PageEntries();
        entries.TableCell("tested", "performed", 1, performed);
        for (int r = 0; r < rows.Length; r++)
        {
            entries.TableCell("dsv", "diameter", r + 1, rows[r].Diameter.ToString(CultureInfo.InvariantCulture));
            entries.TableCell("dsv", "maxMm", r + 1, rows[r].Max.ToString(CultureInfo.InvariantCulture));
        }
        var pages = resolved.Pages.ToDictionary(p => p.Id, p => PageSlots.From(p, p.Id == "mrSim" ? entries : new PageEntries()), StringComparer.Ordinal);
        var results = SuiteTestEvaluator.EvaluateSuite(resolved.TestList.Where(t => t.Id == "mrSimDistortion").ToList(), definition.Constants,
            new Dictionary<string, IReadOnlyDictionary<string, string?>>(), notPerformed: new HashSet<string>(), unit: unit, pages: pages);
        return results.Single();
    }

    [Fact]
    public void A_map_becomes_the_heat_map_with_the_analysis_bands()
    {
        var map = new QaGridMap("z 0 mm", ["-20", "0", "+20"], ["-20", "0", "+20"],
            [[0.4, 1.5, null], [0.2, 0.0, 0.3], [2.6, 0.9, 1.0]], "mm", 1, 2);
        var view = PhantomMapView.From(map);
        Assert.Equal(HeatTone.Ok, view.Scale.ToneOf(view.Data.At(0, 0)!.Value));
        Assert.Equal(HeatTone.Warn, view.Scale.ToneOf(view.Data.At(0, 1)!.Value));
        Assert.Null(view.Data.At(0, 2));
        Assert.Equal(HeatTone.Bad, view.Scale.ToneOf(view.Data.At(2, 0)!.Value));
        Assert.Equal(HeatTone.Ok, view.Scale.ToneOf(view.Data.At(2, 2)!.Value));
    }

    [Fact]
    public void A_choice_option_shows_a_drop_down_and_keeps_its_index()
    {
        var row = new PhantomOptionRow(MrDistortionAnalyzer.Markers);
        Assert.True(row.IsChoice);
        Assert.False(row.IsNumber);
        Assert.Equal(0, row.ChoiceIndex);
        row.ChoiceIndex = 1;
        Assert.Equal(1, row.Effective);
        Assert.False(new PhantomOptionRow(MrDistortionAnalyzer.Spacing).IsChoice);
    }
}
