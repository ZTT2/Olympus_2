using System.Globalization;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Suites;

/// <summary>
/// Multi-reading inputs through Start from last, Retest Failed, demonstration data, meter import and the test report;
/// the unit attribute snapshot on a test session (Stage B spec §3, §4, §5).
/// </summary>
public sealed class MultiReadingFlowTests : IDisposable
{
    private const int UnitId = 1;
    private static readonly DateTime LastDate = new(2027, 3, 12);
    private static readonly DateTime NewDate = new(2027, 9, 1);

    private readonly TestDatabase _db;

    public MultiReadingFlowTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    private static SuiteTest Test(string id, string readings, string formula = "mean({x})", string[]? previous = null, string? when = null) => new()
    {
        Id = id, Name = "Test " + id, Section = "Section", Formula = formula, ResultUnit = "mGy", Decimals = 1,
        Inputs = new List<SuiteInput> { new() { Id = "x", Label = "Output", Readings = readings } },
        Limits = new SuiteLimits { Min = "1", Max = "100" },
        PreviousIds = previous?.ToList(), When = when
    };

    private static SuiteDefinition Def(params SuiteTest[] tests) => new() { Tests = tests.ToList() };

    private static SuiteAssignment Assignment(SuiteDefinition definition, string? snapshot = null, bool resolved = true) => new(
        new SuiteVersion { Id = 30, VersionNumber = 3, State = SuiteStates.Published, Definition = definition.ToJson() },
        new Release { Id = 7, Name = "Spring 2027", ReportTemplate = "standard" },
        AssignmentSources.Default, null, null, null,
        new TestSuite { Name = "CT annual survey" },
        resolved ? SuiteResolver.Resolve(definition, null, null, UnitAttributeReader.FromSnapshot(snapshot, "CT")) : null,
        snapshot);

    private static TestResult Row(string id, (string Key, string Value)[] inputs, string status = TestStatus.Pass, string method = "formula")
    {
        var result = new TestResult
        {
            TestId = id, TestName = "Old " + id, Section = "Old", Method = method, ResultValue = 12.2, ResultUnit = "mGy",
            Status = status, LimitMin = 1, LimitMax = 100, Decimals = 1
        };
        foreach (var (key, text) in inputs) result.Inputs[key] = text;
        return result;
    }

    private static void SaveLast(params TestResult[] rows) => TestManager.SaveSession(new TestSession
    {
        UnitId = UnitId, UnitType = "CT", ProtocolName = "CT annual survey", ProtocolVersion = 2, TestDate = LastDate,
        TestType = "Annual survey", Status = TestSession.Complete, Results = rows.ToList()
    });

    private static TestSession Start(SuiteAssignment assignment) =>
        TestSessionFactory.StartFromLast(UnitId, NewDate, "Physicist", assignment)!;

    [Fact]
    public void StartFromLast_CopiesReadingsByIndexAcrossARename()
    {
        SaveLast(Row("old-output", new[] { ("x#1", "12.1"), ("x#2", "12.3"), ("x#3", "12.2"), ("x:target", "12") }));

        var session = Start(Assignment(Def(Test("output", "3", previous: new[] { "old-output" }))));

        var inputs = Assert.Single(session.Results).Inputs;
        Assert.Equal("12.1", inputs["x#1"]);
        Assert.Equal("12.3", inputs["x#2"]);
        Assert.Equal("12.2", inputs["x#3"]);
        Assert.Equal("12", inputs["x:target"]);
        Assert.Equal(12.2, session.Results[0].PreviousValue);
    }

    [Fact]
    public void StartFromLast_WhenReadingsShrink_KeepsOnlyTheIndexesThatStillExist()
    {
        SaveLast(Row("output", new[] { ("x#1", "1"), ("x#2", "2"), ("x#3", "3") }));

        var session = Start(Assignment(Def(Test("output", "2"))));

        var inputs = session.Results[0].Inputs;
        Assert.Equal("1", inputs["x#1"]);
        Assert.Equal("2", inputs["x#2"]);
        Assert.False(inputs.ContainsKey("x#3"));
    }

    [Fact]
    public void StartFromLast_WhenAnInputBecomesMultiReading_TheOldReadingIsTheFirst()
    {
        SaveLast(Row("output", new[] { ("x", "12.5") }));

        var session = Start(Assignment(Def(Test("output", "n"))));

        var inputs = session.Results[0].Inputs;
        Assert.Equal("12.5", inputs["x#1"]);
        Assert.False(inputs.ContainsKey("x"));
    }

    [Fact]
    public void StartFromLast_WhenAnInputBecomesSingleReading_TheFirstReadingIsKept()
    {
        SaveLast(Row("output", new[] { ("x#1", "7"), ("x#2", "8") }));

        var session = Start(Assignment(Def(Test("output", "1", formula: "{x}"))));

        var inputs = session.Results[0].Inputs;
        Assert.Equal("7", inputs["x"]);
        Assert.False(inputs.ContainsKey("x#2"));
    }

    [Fact]
    public void CreateRetest_SkipsARecordedResult()
    {
        var original = new TestSession
        {
            UnitId = UnitId, UnitType = "CT", TestDate = LastDate, TestType = "Annual survey", Status = TestSession.Complete,
            Results = new List<TestResult>
            {
                Row("output", new[] { ("x#1", "500"), ("x#2", "510") }, TestStatus.Fail),
                Row("dose", new[] { ("y", "5") }, TestStatus.Recorded, "informational")
            }
        };
        var definition = Def(Test("output", "2"), new SuiteTest
        {
            Id = "dose", Name = "Dose", Kind = SuiteTest.Informational, Formula = "{y}", Decimals = 1,
            Inputs = new List<SuiteInput> { new() { Id = "y", Label = "Dose" } }
        });

        var retest = TestSessionFactory.CreateRetest(original, NewDate, "Physicist", Assignment(definition));

        Assert.NotNull(retest);
        Assert.Equal("output", Assert.Single(retest!.Results).TestId);
    }

    [Fact]
    public void CreateRetest_OfOnlyARecordedResult_IsNull()
    {
        var original = new TestSession
        {
            UnitId = UnitId, UnitType = "CT", TestDate = LastDate, Status = TestSession.Complete,
            Results = new List<TestResult> { Row("output", new[] { ("x#1", "5"), ("x#2", "6") }, TestStatus.Recorded, "informational") }
        };

        Assert.Null(TestSessionFactory.CreateRetest(original, NewDate, "Physicist", Assignment(Def(Test("output", "2")))));
    }

    [Fact]
    public void NewFromSuite_StoresInformationalAsTheMethod()
    {
        var info = new SuiteTest
        {
            Id = "dose", Name = "Dose", Kind = SuiteTest.Informational, Formula = "{y}",
            Inputs = new List<SuiteInput> { new() { Id = "y", Label = "Dose" } }
        };

        var session = TestSessionFactory.NewFromSuite(UnitId, "CT", "Annual survey", NewDate, "Physicist", Assignment(Def(info, Test("output", "2"))));

        Assert.Equal("informational", session.Results[0].Method);
        Assert.Equal("formula", session.Results[1].Method);
    }

    [Fact]
    public void DemoReadings_AFixedCountInputGetsThatMany_AndNGetsThree_AndOneKeepsItsId()
    {
        var fixedCount = DemoDataService.MakeInputs(Test("a", "4"), new Random(1), 0);
        var open = DemoDataService.MakeInputs(Test("b", "n"), new Random(1), 0);
        var single = DemoDataService.MakeInputs(Test("c", "1", formula: "{x}"), new Random(1), 0);

        Assert.Equal(new[] { "x#1", "x#2", "x#3", "x#4" }, fixedCount.Keys.OrderBy(k => k).ToArray());
        Assert.Equal(new[] { "x#1", "x#2", "x#3" }, open.Keys.OrderBy(k => k).ToArray());
        Assert.Equal(new[] { "x" }, single.Keys.ToArray());
        Assert.All(fixedCount.Values, v => Assert.True(double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out _)));
    }

    [Fact]
    public void MeterImport_FillsTheFirstEmptyReadingOfTheMatchingInput()
    {
        var test = Test("output", "3");
        var session = TestSessionFactory.NewFromSuite(UnitId, "CT", "Annual survey", NewDate, "Physicist", Assignment(Def(test)));
        session.Results[0].Inputs["x#1"] = "12.1";

        var unmatched = MeterImport.Apply(session, new[] { new MeterReading("Output", 12.3, "mGy"), new MeterReading("Nothing", 1, null) },
            new[] { test });

        Assert.Equal(new[] { "Nothing" }, unmatched);
        Assert.Equal("12.1", session.Results[0].Inputs["x#1"]);
        Assert.Equal("12.3", session.Results[0].Inputs["x#2"]);
        Assert.False(session.Results[0].Inputs.ContainsKey("x#3"));
    }

    [Fact]
    public void MeterImport_WhenEveryReadingIsFilled_ChangesNothing()
    {
        var test = Test("output", "2");
        var result = Row("output", new[] { ("x#1", "1"), ("x#2", "2") });

        Assert.False(MeterImport.FillFirstEmptyReading(result, test.Inputs[0], 9));
        Assert.Equal("1", result.Inputs["x#1"]);
        Assert.Equal("2", result.Inputs["x#2"]);
    }

    [Fact]
    public void Report_PrintsReadingsWithTheirMean()
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            var result = Row("output", new[] { ("x#1", "12.1"), ("x#2", "12.3"), ("x#3", "12.2") });
            var definition = new TestDefinition
            {
                Id = "output", Name = "Output", Method = "formula", Decimals = 1,
                Inputs = new List<TestInput> { new() { Id = "x", Label = "Output" } }
            };

            var rows = TestReportService.ReadingRows(result, definition);

            var row = Assert.Single(rows);
            Assert.Equal("12.1, 12.3, 12.2 (mean 12.2)", row.Value);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void Report_ARecordedResultPrintsRecordedAndNoLimits()
    {
        var result = Row("dose", new[] { ("y", "5") }, TestStatus.Recorded, "informational");

        Assert.Equal("Recorded", TestReportService.StatusText(result));
        Assert.Equal("—", TestReportService.LimitText(result));
        Assert.Equal(Row("dose", new[] { ("y", "5") }).LimitDisplay, TestReportService.LimitText(Row("dose", new[] { ("y", "5") })));
    }

    [Fact]
    public void Stamp_StoresTheUnitAttributeSnapshotOnTheSession_AndItSurvivesSaving()
    {
        const string snapshot = "{\"make\":\"Siemens\"}";
        var session = TestSessionFactory.NewFromSuite(UnitId, "CT", "Annual survey", NewDate, "Physicist",
            Assignment(Def(Test("output", "2")), snapshot));

        Assert.Equal(snapshot, session.UnitAttributes);
        TestManager.SaveSession(session);
        Assert.Equal(snapshot, TestManager.GetSession(session.Id!.Value)!.UnitAttributes);
    }

    [Fact]
    public void Snapshot_GivesTheSameTestsWhenTheSuiteIsResolvedAgain()
    {
        var definition = Def(Test("always", "2"), Test("siemens", "2", when: "{unit.make} = \"Siemens\""));
        SaveLast(Row("always", new[] { ("x#1", "1"), ("x#2", "2") }));

        var siemens = Start(Assignment(definition, "{\"make\":\"Siemens\"}", resolved: false));
        var other = Start(Assignment(definition, "{\"make\":\"GE\"}", resolved: false));

        Assert.Equal(new[] { "always", "siemens" }, siemens.Results.Select(r => r.TestId).ToArray());
        Assert.Equal(new[] { "always" }, other.Results.Select(r => r.TestId).ToArray());
        Assert.Equal("{\"make\":\"GE\"}", other.UnitAttributes);
    }
}
