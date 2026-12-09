using System.Text.RegularExpressions;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>Fleet export: signed results by make and model with nothing that identifies a site, unit or person; Aggregate by model.</summary>
public class FleetExportTests
{
    private static readonly string[] Identifying = { "site", "address", "serial", "room", "physicist", "session", "date", "signed" };

    private static FleetResult Result(int unit, string model, string test, double? value, string status, string make = "Siemens") =>
        new(unit, "X-Ray", make, model, null, 2019, test, "kVp accuracy", null, value, 1, "%", status, new DateTime(2026, 10, 1));

    [Fact]
    public void The_export_has_no_identifying_columns_or_values_and_numbers_units_within_the_file()
    {
        using var db = TestDatabase.Create();
        var units = new[] { ("Alpha Hospital", "SN-A1"), ("Beta Clinic", "SN-B2"), ("Gamma Imaging", "SN-C3") }
            .Select(s => db.AddSiteAndUnit(s.Item1, s.Item2).Unit).ToList();
        foreach (var unit in units)
        {
            var id = TestingTestData.CompleteSession(unit, new DateTime(2026, 10, 3)).Id!.Value;
            TestManager.Sign(id, "Dr Quinn", "PhD", new DateTime(2026, 10, 5));
        }
        TestingTestData.CompleteSession(units[0], new DateTime(2026, 11, 4));   // not signed: left out

        var results = FleetExport.Read(null, new DateTime(2026, 10, 1), new DateTime(2026, 11, 1));
        var rows = FleetExport.Anonymise(results, new Random(42));
        var csv = FleetCsv.Build(rows);

        Assert.DoesNotContain(FleetCsv.Headers, h => Identifying.Any(word => h.Contains(word, StringComparison.OrdinalIgnoreCase)));
        foreach (var text in new[] { "Alpha Hospital", "Beta Clinic", "SN-A1", "SN-B2", "SN-C3", "Dr Quinn", "Tester", "1 Main St", "Anchorage", "2026-10-03", "2026-10-05" })
            Assert.DoesNotContain(text, csv, StringComparison.OrdinalIgnoreCase);

        Assert.NotEmpty(rows);
        Assert.All(results, r => Assert.Equal(new DateTime(2026, 10, 1), r.Month));   // the November session is not signed
        Assert.All(rows, r => Assert.Equal(ModalityGroup.ForModality(Modalities.XRayRoom)!.Name, r.Result.Modality));
        // One code per unit, stable within the file, and none of them the database id.
        Assert.Equal(3, rows.Select(r => r.UnitCode).Distinct().Count());
        Assert.All(rows.GroupBy(r => r.Result.UnitId), g => Assert.Single(g.Select(r => r.UnitCode).Distinct()));
        Assert.All(rows, r => Assert.Matches("^U[0-9]{3}$", r.UnitCode));
        var lines = csv.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.All(lines.Skip(1), line => Assert.Matches(",2026-10$", line));

        Assert.Empty(FleetExport.Read("CT", new DateTime(2026, 10, 1), new DateTime(2026, 11, 1)));
        Assert.Equal(results.Count, FleetExport.Read(results[0].Modality, new DateTime(2026, 10, 1), new DateTime(2026, 10, 1)).Count);
    }

    [Fact]
    public void Only_numeric_inputs_are_written_and_the_apps_own_marks_are_left_out()
    {
        Assert.Equal("kv1=80; mas=2.5",
            FleetExport.NumericInputs("""{"mas":"2.5","kv1":"80","room":"Room 3","note":"Dr Quinn",":strictLimits":"1"}"""));
        Assert.Null(FleetExport.NumericInputs(null));
        Assert.Null(FleetExport.NumericInputs("""{"note":"text only"}"""));
    }

    [Fact]
    public void Aggregation_works_out_units_results_mean_sd_min_max_and_pass_rate_per_model_and_test()
    {
        var results = new[]
        {
            Result(1, "Ysio", "kvp", 1, TestStatus.Pass),
            Result(1, "Ysio", "kvp", 2, TestStatus.Pass),
            Result(2, "ysio ", "kvp", 3, TestStatus.Fail, make: "SIEMENS"),   // the same model, by case and spacing
            Result(3, "Ysio", "kvp", 4, TestStatus.Recorded),                   // a value, not in the pass rate
        };

        var aggregate = FleetExport.Aggregate(results);

        var row = Assert.Single(aggregate.Rows);
        Assert.Equal(0, aggregate.SuppressedGroups);
        Assert.Equal(("kvp", 3, 4), (row.TestId, row.Units, row.Results));
        Assert.Equal(2.5, row.Mean!.Value, 10);
        Assert.Equal(Math.Sqrt(5.0 / 3.0), row.StandardDeviation!.Value, 10);   // sample SD of 1, 2, 3, 4
        Assert.Equal((1.0, 4.0), (row.Min, row.Max));
        Assert.Equal(2.0 / 3.0, row.PassRate!.Value, 10);

        var csv = FleetCsv.BuildAggregate(aggregate.Rows).Split(Environment.NewLine);
        Assert.Equal(string.Join(",", FleetCsv.AggregateHeaders), csv[0]);
        Assert.Equal("X-Ray,Siemens,Ysio,kvp,kVp accuracy,%,3,4,2.500,1.291,1.0,4.0,66.7", csv[1]);
    }

    [Fact]
    public void A_model_and_test_with_results_from_fewer_than_three_units_is_left_out_and_counted()
    {
        var results = new List<FleetResult>
        {
            Result(1, "Ysio", "kvp", 1, TestStatus.Pass), Result(2, "Ysio", "kvp", 1, TestStatus.Pass), Result(3, "Ysio", "kvp", 1, TestStatus.Pass),
            Result(1, "Ysio", "hvl", 3, TestStatus.Pass), Result(2, "Ysio", "hvl", 3, TestStatus.Pass),          // 2 units: left out
            Result(4, "Luminos", "kvp", 1, TestStatus.Pass), Result(4, "Luminos", "kvp", 2, TestStatus.Pass),    // 1 unit, 2 results: left out
        };

        var aggregate = FleetExport.Aggregate(results);

        var kept = Assert.Single(aggregate.Rows);
        Assert.Equal(("Ysio", "kvp"), (kept.Model, kept.TestId));
        Assert.Equal(2, aggregate.SuppressedGroups);
        Assert.Equal(FleetExport.MinimumUnits, kept.Units);
    }

    [Fact]
    public void The_file_name_names_the_modality_and_months()
    {
        Assert.Equal("Fleet export CT 2026-01 to 2026-12.csv", FleetCsv.FileName("CT", new DateTime(2026, 1, 1), new DateTime(2026, 12, 1), false));
        Assert.Equal("Fleet averages All modalities 2026-03.csv", FleetCsv.FileName(null, new DateTime(2026, 3, 1), new DateTime(2026, 3, 1), true));
    }

    [Fact]
    public void The_codes_are_random_for_each_export()
    {
        var results = Enumerable.Range(1, 20).Select(u => Result(u, "Ysio", "kvp", u, TestStatus.Pass)).ToList();
        var first = FleetExport.Anonymise(results, new Random(1)).ToDictionary(r => r.Result.UnitId, r => r.UnitCode);
        var second = FleetExport.Anonymise(results, new Random(2)).ToDictionary(r => r.Result.UnitId, r => r.UnitCode);
        Assert.NotEqual(first, second);
        Assert.Equal(20, first.Values.Distinct().Count());
        Assert.DoesNotMatch("^U001,U002,U003,U004", string.Join(",", first.OrderBy(p => p.Key).Select(p => p.Value)));
    }
}
