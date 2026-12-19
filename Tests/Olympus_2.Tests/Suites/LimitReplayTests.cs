using System.Globalization;
using System.Text.Json.Nodes;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Suites;

/// <summary>B4.07 limit replay: stored values judged again by proposed limits, nothing stored changes.</summary>
public class LimitReplayTests
{
    private static SuiteDefinition Def(string? min, string? max, string? pass = null) => new()
    {
        Tests =
        {
            new SuiteTest
            {
                Id = "kvp", Name = "kVp accuracy", Inputs = { new SuiteInput { Id = "x", Label = "X" } }, Formula = "{x}", Decimals = 1, ResultUnit = "%",
                Limits = new SuiteLimits { Min = min, Max = max, Pass = pass }
            }
        }
    };

    private static LimitReplaySession Session(int id, double value, string status, double? min, double? max, string site = "Cedar", string unit = "CT 1",
        string make = "Siemens") =>
        new(new TestSession
        {
            Id = id, UnitId = id, TestDate = new DateTime(2026, 3, id),
            Results =
            {
                new TestResult
                {
                    TestId = "kvp", TestName = "kVp accuracy", Status = status, ResultValue = value, Decimals = 1, ResultUnit = "%", LimitMin = min, LimitMax = max,
                    Inputs = { ["x"] = value.ToString(CultureInfo.InvariantCulture) }
                }
            }
        }, site, unit, make, "Somatom");

    [Fact]
    public void Tighter_limits_turn_passes_into_fails_and_keep_the_stored_value()
    {
        var sessions = new[]
        {
            Session(1, 4, TestStatus.Pass, -5, 5), Session(2, 2, TestStatus.Pass, -5, 5), Session(3, 6, TestStatus.Fail, -5, 5),
            Session(4, 9, TestStatus.NotPerformed, -5, 5)
        };

        var result = LimitReplay.Run(new SuiteLimitSource(Def("-3", "3"), "CT · Draft"), sessions);

        Assert.Equal(3, result.Results);
        Assert.Equal(3, result.Units);
        var change = Assert.Single(result.Changes);
        Assert.Equal(("Pass", "Fail", "4.0 %", "± 5.0 %", "± 3.0 %"), (change.Before, change.After, change.ValueText, change.OldLimit, change.NewLimit));
        Assert.Equal(("Cedar", "CT 1", "2026-03-01"), (change.Site, change.Unit, change.DateText));
        Assert.Equal("Replayed 3 results on 3 units: 1 would change (1 Pass → Fail, 0 Fail → Pass).", result.Summary);
        Assert.Equal(4, sessions[0].Session.Results[0].ResultValue);
        Assert.Equal(TestStatus.Pass, sessions[0].Session.Results[0].Status);
    }

    [Fact]
    public void Wider_limits_turn_fails_into_passes_and_strict_bounds_count()
    {
        var sessions = new[] { Session(1, 6, TestStatus.Fail, -5, 5), Session(2, 7, TestStatus.Fail, -5, 5) };

        var wider = LimitReplay.Run(new SuiteLimitSource(Def("-7", "7"), "v2"), sessions);
        Assert.Equal(2, wider.NewPasses);

        var strict = Def("-7", "7");
        strict.Tests[0].Limits!.MaxExclusive = true;
        var result = LimitReplay.Run(new SuiteLimitSource(strict, "v3"), sessions);
        Assert.Equal(1, result.NewPasses);
        Assert.Equal("6.0 %", Assert.Single(result.Changes).ValueText);
    }

    [Fact]
    public void Same_limits_keep_the_stored_status_and_unknown_tests_are_not_counted()
    {
        var sessions = new[] { Session(1, 4, TestStatus.Fail, -5, 5) };
        var result = LimitReplay.Run(new SuiteLimitSource(Def("-5", "5"), "v1"), sessions);
        Assert.Empty(result.Changes);
        Assert.Equal(1, result.Results);
        Assert.Equal("Replayed 1 result on 1 unit: no Pass or Fail would change.", result.Summary);

        var other = new SuiteDefinition { Tests = { new SuiteTest { Id = "hvl", Name = "HVL", Formula = "{x}", Limits = new SuiteLimits { Min = "2.5" } } } };
        Assert.Equal("No stored result of these tests to replay.", LimitReplay.Run(new SuiteLimitSource(other, "x"), sessions).Summary);
    }

    [Fact]
    public void A_make_layer_gives_its_own_limits_to_units_of_that_make()
    {
        var definition = Def("-3", "3");
        definition.Overrides.Add(new OverrideLayer
        {
            Make = "GE", Ops = { new OverrideOp { Op = OverrideOp.Patch, Id = "kvp", Set = JsonNode.Parse("""{"limits":{"min":"-10","max":"10"}}""")!.AsObject() } }
        });
        var sessions = new[] { Session(1, 4, TestStatus.Pass, -5, 5, make: "Siemens"), Session(2, 4, TestStatus.Pass, -5, 5, unit: "CT 2", make: "GE") };

        var result = LimitReplay.Run(new SuiteLimitSource(definition, "v2"), sessions);

        Assert.Equal("CT 1", Assert.Single(result.Changes).Unit);
    }

    [Fact]
    public void Pass_conditions_and_formula_limits_are_worked_out_by_the_suite_engine()
    {
        var sessions = new[] { Session(1, 4, TestStatus.Pass, -5, 5) };
        Assert.Equal(1, LimitReplay.Run(new SuiteLimitSource(Def(null, null, "abs({result}) < 3"), "v2"), sessions).NewFails);
        Assert.Equal(1, LimitReplay.Run(new SuiteLimitSource(Def(null, "{x} - 1"), "v2"), sessions).NewFails);

        var page = LimitReplay.Run(new SuiteLimitSource(Def(null, "{data.p.t.c.1}"), "v2"), sessions);
        Assert.Equal(0, page.Results);
        Assert.Equal("1 result not replayed: 1 limits read an input page.", page.SkippedText);
    }

    [Fact]
    public void A_requirement_set_judges_mapped_deviation_tests_by_its_numbers()
    {
        var dataset = RequirementDataset.Current;
        var set = dataset.Set("ct-tech")!;
        var requirement = dataset.Requirement("ct-tech/water-mean-ct-number")!;
        var mapping = new SuiteDefinition
        {
            Tests =
            {
                new SuiteTest { Id = "water", Name = "Water CT number", Formula = "{x}", ResultUnit = "HU", Requirements = [requirement.Id],
                    Limits = new SuiteLimits { Min = "-3", Max = "3" } },
                new SuiteTest { Id = "raw", Name = "Raw", Formula = "{x}", ResultUnit = "HU", Requirements = [requirement.Id], Limits = new SuiteLimits { Max = "3" } },
                new SuiteTest { Id = "mm", Name = "In mm", Formula = "{x}", ResultUnit = "mm", Requirements = [requirement.Id], Limits = new SuiteLimits { Min = "-3", Max = "3" } }
            }
        };
        static TestSession With(int id, string testId, double value, string status) => new()
        {
            Id = id, UnitId = id, TestDate = new DateTime(2026, 4, id),
            Results = { new TestResult { TestId = testId, TestName = testId, Status = status, ResultValue = value, Decimals = 1, ResultUnit = "HU", LimitMin = -3, LimitMax = 3 } }
        };
        var sessions = new[]
        {
            new LimitReplaySession(With(1, "water", 4, TestStatus.Fail), "Cedar", "CT 1", null, null),
            new LimitReplaySession(With(2, "raw", 4, TestStatus.Fail), "Cedar", "CT 2", null, null),
            new LimitReplaySession(With(3, "mm", 4, TestStatus.Fail), "Cedar", "CT 3", null, null)
        };

        var result = LimitReplay.Run(new RequirementLimitSource(dataset, set, mapping), sessions);

        var change = Assert.Single(result.Changes);
        Assert.Equal(("CT 1", "Fail", "Pass"), (change.Unit, change.Before, change.After));
        Assert.StartsWith("± 5.0 HU", change.NewLimit);
        Assert.Equal(2, result.SkippedCount);
        Assert.Equal(set.Name, result.SourceName);
    }

    [Fact]
    public void Reads_every_stored_test_of_the_modality_with_site_and_unit()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit("Cedar Ridge", "SN-9");
        TestingTestData.CompleteSession(unit, new DateTime(2026, 2, 1));
        TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1), status: TestSession.Draft);

        var sessions = LimitReplayData.Sessions(unit.Modality!);

        var only = Assert.Single(sessions);
        Assert.Equal(site.Name, only.Site);
        Assert.Contains("SN-9", only.Unit);
        Assert.NotEmpty(only.Session.Results);
        Assert.Empty(LimitReplayData.Sessions("MRI"));
    }
}
