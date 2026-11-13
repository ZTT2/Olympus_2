using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Tests.Suites;

/// <summary>
/// The example suite in <c>docs/examples/xray-room-suite</c> (made from the radiographic survey spreadsheet): the file
/// reads, has no validation error, and with its demo values every test it can work out gives a result.
/// </summary>
public class XRayRoomExampleSuiteTests
{
    private static string? RepoRoot(string start)
    {
        var dir = start;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Olympus_2.sln"))) dir = Path.GetDirectoryName(dir);
        return dir;
    }

    private static string ThisFile([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;

    private static SuiteDefinition Read()
    {
        var dir = RepoRoot(AppContext.BaseDirectory) ?? RepoRoot(Path.GetDirectoryName(ThisFile())!);
        Assert.NotNull(dir);
        var path = Path.Combine(dir!, "docs", "examples", "xray-room-suite", "xray-room.olympus-suite.json");
        var read = SuiteJson.Read(File.ReadAllText(path));
        Assert.True(read.Ok, string.Join("; ", read.Errors.Select(e => $"{e.Path}: {e.Message}")));
        return read.Definition!;
    }

    [Fact]
    public void The_file_reads_and_has_no_validation_error()
    {
        var definition = Read();
        Assert.Equal(53, definition.Tests.Count);
        var errors = SuiteValidator.Validate(definition, modality: Modalities.XRayRoom).Where(p => p.IsError).ToList();
        Assert.True(errors.Count == 0, string.Join("\n", errors.Select(e => $"{e.Code} {e.TestId}: {e.Message}")));
    }

    [Fact]
    public void Every_layer_resolves_and_patches_the_aec_limits()
    {
        var definition = Read();
        foreach (var (make, max) in new[] { ("Siemens", 6.0), ("GE", 10.0), ("Philips", 10.0), ("AGFA", 20.0) })
        {
            var resolved = SuiteResolver.Resolve(definition, make, "Any", new Dictionary<string, UnitAttributeValue>());
            var aec = resolved.Tests.Single(t => t.Test.Id == "aecTable").Test;
            Assert.Equal(max.ToString(System.Globalization.CultureInfo.InvariantCulture), aec.Limits!.Max);
        }
    }

    [Fact]
    public void With_the_demo_values_the_tests_give_results()
    {
        var definition = Read();
        var pages = definition.Pages.ToDictionary(p => p.Id, p =>
        {
            var entries = new PageEntries();
            foreach (var (key, value) in PageDemoData.Fill(p))
                if (PageKeys.TryParse(key, out var k))
                {
                    if (k.Table is not null && k.Column is not null && k.Row is { } row) entries.TableCell(k.Table, k.Column, row, value);
                    else if (k.Cell is not null) entries.Cell(k.Cell, value);
                }
            return PageSlots.From(p, entries);
        }, StringComparer.Ordinal);
        var unit = new Dictionary<string, UnitAttributeValue>(StringComparer.Ordinal)
        {
            ["manufactureDate"] = new("Manufacture date", FormulaValue.Of(20100101.0)),
            ["aecChambers"] = new("AEC chambers", FormulaValue.Of(3.0)),
            ["detectorType"] = new("Detector type", FormulaValue.Of("DR flat panel")),
            ["pixelPitch"] = new("Pixel pitch", FormulaValue.Of(139.0)),
        };
        foreach (var kv in new[] { 40, 50, 60, 70, 80, 90, 100, 110, 120, 130, 140 })
            unit[FleetAverages.Key($"output{kv}", "mean")] = new("Fleet", FormulaValue.Of(7e-6 * kv * kv / 0.00877 * Math.Pow(39.5 / 40, 2)));

        var results = SuiteTestEvaluator.EvaluateSuite(definition.Tests, definition.Constants,
            new Dictionary<string, IReadOnlyDictionary<string, string?>>(), unit: unit, pages: pages).ToDictionary(r => r.TestId);

        // Checklists have no answers in demo data, and fluoroscopy scatter is Not performed (the demo room has no
        // fluoroscopy); every other test must give a value.
        Assert.Equal(TestStatus.NotPerformed, results["scatterFluoro"].Evaluation.Status);
        // The infant chart is Incomplete on purpose: the spreadsheet gives no thickness for 4 of its 6 views (an open point).
        Assert.Equal("E317", results["eseInfant"].Error?.Code);
        var withoutValue = results.Values.Where(r => r.Evaluation.Value is null && definition.Find(r.TestId)!.Kind != SuiteTest.Checklist
                                                     && r.TestId is not ("scatterFluoro" or "eseInfant"))
            .Select(r => $"{r.TestId}: {r.Error?.Code} {r.Error?.Message}").ToList();
        Assert.True(withoutValue.Count == 0, string.Join("\n", withoutValue));

        Assert.Equal(TestStatus.Pass, results["beamQuality"].Evaluation.Status);
        Assert.Equal(TestStatus.Pass, results["kvpAccuracy"].Evaluation.Status);
        Assert.Equal(TestStatus.Recorded, results["outputFit"].Evaluation.Status);
        Assert.True(results["outputFit"].Evaluation.Value > 0.99);
        Assert.True(results["eseAdult"].Evaluation.Value > 0);

        // The app calculates only what a test reads: every calculated column and cell must be read, or it shows blank.
        var blank = new List<string>();
        foreach (var page in definition.Pages)
        {
            var slots = pages[page.Id];
            foreach (var table in page.Tables)
                foreach (var column in table.Columns.Where(c => c.Kind == PageColumn.Calculated))
                    foreach (var row in slots.Tables[table.Id].UsedRows)
                        if (slots.Tables[table.Id].Cell(column.Id, row) is { Value: null, Error: null }) blank.Add($"{page.Id}.{table.Id}.{column.Id}#{row}");
            foreach (var cell in page.Cells.Where(c => c.Kind == PageColumn.Calculated))
                if (slots.Cells[cell.Id] is { Value: null, Error: null }) blank.Add($"{page.Id}.{cell.Id}");
        }
        Assert.True(blank.Count == 0, "Calculated but never shown: " + string.Join(", ", blank.Distinct().Take(10)));
    }
}
