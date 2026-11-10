using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Suites;

/// <summary>New Test, Start from last and Retest Failed from a suite assignment (spec §6, §6.1, §4.8).</summary>
public sealed class StartFromLastTests : IDisposable
{
    private const int UnitId = 1;
    private static readonly DateTime LastDate = new(2027, 3, 12);
    private static readonly DateTime NewDate = new(2027, 9, 1);

    private readonly TestDatabase _db;
    private readonly SuiteManager _manager = new();

    public StartFromLastTests()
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

    private static SuiteTest Numeric(string id, string formula = "{x}", string? unit = "kV", string max = "5", string[]? inputs = null) => new()
    {
        Id = id, Name = "New " + id, Section = "New section", Formula = formula, ResultUnit = unit, Decimals = 3,
        Inputs = (inputs ?? new[] { "x" }).Select(i => new SuiteInput { Id = i, Label = i }).ToList(),
        Limits = new SuiteLimits { Min = "1", Max = max }
    };

    private static SuiteTest Checklist(string id, params string[] items) => new()
    {
        Id = id, Name = "New " + id, Section = "New section", Kind = SuiteTest.Checklist,
        Inputs = items.Select(i => new SuiteInput { Id = i, Label = i }).ToList()
    };

    private static SuiteDefinition Def(params SuiteTest[] tests) => new() { Tests = tests.ToList() };

    private static SuiteAssignment Assignment(SuiteDefinition definition, int versionId = 30, int number = 3,
        string source = AssignmentSources.Default, string? make = null, string? model = null) => new(
        new SuiteVersion { Id = versionId, VersionNumber = number, State = SuiteStates.Published, Definition = definition.ToJson() },
        new Release { Id = 7, Name = "Spring 2027", ReportTemplate = "standard" },
        source, make, model, null,
        new TestSuite { Name = "CT annual survey" },
        SuiteResolver.Resolve(definition, make, model));

    private static (string Key, string? Value)[] In(params (string Key, string? Value)[] readings) => readings;

    private static TestResult Row(string id, (string Key, string? Value)[] inputs, string status = TestStatus.Pass, double? value = 3.5,
        string? unit = "kV", string method = "formula")
    {
        var result = new TestResult
        {
            TestId = id, TestName = "Old " + id, Section = "Old section", Method = method, ResultValue = value, ResultUnit = unit,
            Status = status, LimitMin = 2, LimitMax = 4, Decimals = 1
        };
        foreach (var (key, text) in inputs) result.Inputs[key] = text;
        return result;
    }

    private static void SaveLast(int? versionId, params TestResult[] rows)
    {
        TestManager.SaveSession(new TestSession
        {
            UnitId = UnitId, UnitType = "CT", ProtocolName = "CT annual survey", ProtocolVersion = 2, TestDate = LastDate,
            TestType = "Post-repair", Status = TestSession.Complete, SuiteVersionId = versionId, Results = rows.ToList()
        });
    }

    private static TestSession Start(SuiteAssignment assignment) =>
        TestSessionFactory.StartFromLast(UnitId, NewDate, "Physicist", assignment)!;

    private int StoredVersion(SuiteDefinition definition)
    {
        var draft = _manager.CreateDraft(_manager.GetSuiteByModality("CT")!.Id, null);
        _manager.SaveDraft(draft.Id, definition);
        return draft.Id;
    }

    [Fact]
    public void Stamp_WritesTheAssignment()
    {
        var session = new TestSession();
        TestSessionFactory.Stamp(session, Assignment(Def(Numeric("a")), make: "Siemens", model: "Ysio Max", source: AssignmentSources.Pin));

        Assert.Equal(30, session.SuiteVersionId);
        Assert.Equal(7, session.ReleaseId);
        Assert.Equal("Siemens", session.OverrideMake);
        Assert.Equal("Ysio Max", session.OverrideModel);
        Assert.Equal(AssignmentSources.Pin, session.AssignmentSource);
        Assert.Equal("standard", session.ReportTemplate);
        Assert.Equal("CT annual survey", session.ProtocolName);
        Assert.Equal(3, session.ProtocolVersion);
    }

    [Fact]
    public void NewFromSuite_HoldsTheResolvedTestsWithNoReadings()
    {
        var session = TestSessionFactory.NewFromSuite(UnitId, "CT", "Annual survey", NewDate, "Physicist",
            Assignment(Def(Numeric("a"), Checklist("c", "door"))));

        Assert.Equal(TestSession.Draft, session.Status);
        Assert.Equal(30, session.SuiteVersionId);
        Assert.Equal(new[] { "a", "c" }, session.Results.Select(r => r.TestId));
        Assert.Equal(new[] { 0, 1 }, session.Results.Select(r => r.SortOrder));
        Assert.Equal(new[] { "formula", TestMethods.Checklist }, session.Results.Select(r => r.Method));
        Assert.All(session.Results, r =>
        {
            Assert.Empty(r.Inputs);
            Assert.Equal(TestStatus.Incomplete, r.Status);
        });
    }

    [Fact]
    public void StartFromLast_NoCompletedTest_ReturnsNull()
    {
        Assert.Null(TestSessionFactory.StartFromLast(UnitId, NewDate, "Physicist", Assignment(Def(Numeric("a")))));
    }

    [Fact]
    public void StartFromLast_TestsComeFromTheNewSuite()
    {
        SaveLast(null, Row("a", In(("x", "1"))), Row("gone", In(("x", "2"))));

        var session = Start(Assignment(Def(Numeric("fresh"), Numeric("a"))));

        Assert.Equal(new[] { "fresh", "a" }, session.Results.Select(r => r.TestId));
        Assert.Equal(30, session.SuiteVersionId);
        Assert.Equal(AssignmentSources.Default, session.AssignmentSource);
        Assert.Equal("Post-repair", session.TestType);
        Assert.Equal(TestSession.Draft, session.Status);
        var a = session.Results[1];
        Assert.Equal("New a", a.TestName);
        Assert.Equal("New section", a.Section);
        Assert.Equal(3, a.Decimals);
        Assert.Equal(1, a.SortOrder);
        Assert.Empty(session.Results[0].Inputs);
    }

    [Fact]
    public void StartFromLast_CopiesReadingsByTestAndInputId()
    {
        SaveLast(null, Row("A", In(("X", "82"), ("x:target", "80"), ("old", "9"), ("old:target", "8"))));

        var inputs = Start(Assignment(Def(Numeric("a", "{x} + {y}", inputs: new[] { "x", "y" })))).Results.Single().Inputs;

        Assert.Equal("82", inputs["x"]);
        Assert.Equal("80", inputs["x:target"]);
        Assert.False(inputs.ContainsKey("y"));
        Assert.False(inputs.ContainsKey("old"));
        Assert.False(inputs.ContainsKey("old:target"));
        Assert.Equal(2, inputs.Count);
    }

    [Fact]
    public void StartFromLast_CopiesChecklistAnswersByItemId()
    {
        SaveLast(null, Row("c", In(("door", TestStatus.ItemPass), ("removed", TestStatus.ItemFail)), value: null, unit: null, method: TestMethods.Checklist));

        var inputs = Start(Assignment(Def(Checklist("c", "door", "lamp")))).Results.Single().Inputs;

        Assert.Equal(TestStatus.ItemPass, Assert.Single(inputs).Value);
        Assert.True(inputs.ContainsKey("door"));
    }

    [Fact]
    public void StartFromLast_DifferentKind_CopiesNothing()
    {
        SaveLast(null, Row("a", In(("x", "82"))));

        var result = Start(Assignment(Def(Checklist("a", "x")))).Results.Single();

        Assert.Empty(result.Inputs);
        Assert.Null(result.PreviousValue);
    }

    [Fact]
    public void StartFromLast_NeverCopiesResultStatusOrLimits()
    {
        SaveLast(null, Row("a", In(("x", "9.5")), status: TestStatus.Fail, value: 9.5));

        var result = Start(Assignment(Def(Numeric("a")))).Results.Single();

        Assert.Null(result.ResultValue);
        Assert.Equal(TestStatus.Incomplete, result.Status);
        Assert.Null(result.LimitMin);
        Assert.Null(result.LimitMax);
    }

    [Theory]
    [InlineData("kV", 3.5)]
    [InlineData("mGy", null)]
    public void StartFromLast_PreviousValue_OnlyWhenTheResultUnitIsUnchanged(string newUnit, double? expected)
    {
        SaveLast(null, Row("a", In(("x", "3.5")), value: 3.5, unit: "kV"));

        Assert.Equal(expected, Start(Assignment(Def(Numeric("a", unit: newUnit)))).Results.Single().PreviousValue);
    }

    [Fact]
    public void StartFromLast_NewTest_HasNoPreviousValue()
    {
        SaveLast(null, Row("a", In(("x", "1"))));

        Assert.Null(Start(Assignment(Def(Numeric("fresh")))).Results.Single().PreviousValue);
    }

    [Fact]
    public void StartFromLast_SameVersionAndLayers_NoNotice()
    {
        SaveLast(30, Row("a", In(("x", "1"))));

        Assert.Null(Start(Assignment(Def(Numeric("a")))).StartNotice);
    }

    [Fact]
    public void StartFromLast_VersionDiffers_NoticeSummarisesTheChanges()
    {
        var old = StoredVersion(Def(Numeric("a"), Numeric("b"), Numeric("c")));
        SaveLast(old, Row("a", In(("x", "1"))));

        var session = Start(Assignment(Def(Numeric("a"), Numeric("b", max: "6"), Numeric("d"))));

        Assert.Equal("Started from the 12 March 2027 test (CT annual survey v2). This test uses v3: 1 added, 1 removed, " +
                     "1 changed (limits 1). Readings were copied where the test and reading still exist.", session.StartNotice);
    }

    [Fact]
    public void StartFromLast_LayersDiffer_NoticeComparesTheResolvedSuites()
    {
        var definition = Def(Numeric("a"), Numeric("b"));
        definition.Overrides.Add(new OverrideLayer { Make = "Siemens", Ops = { new OverrideOp { Op = OverrideOp.Remove, Id = "b" } } });
        var version = StoredVersion(definition);
        SaveLast(version, Row("a", In(("x", "1"))));

        var session = Start(Assignment(definition, versionId: version, make: "Siemens"));

        Assert.Contains("This test uses v3: 1 removed.", session.StartNotice);
    }

    [Fact]
    public void StartFromLast_LastVersionUnknown_StillNotices()
    {
        SaveLast(null, Row("a", In(("x", "1"))));

        Assert.Equal("Started from the 12 March 2027 test (CT annual survey v2). This test uses v3. " +
                     "Readings were copied where the test and reading still exist.", Start(Assignment(Def(Numeric("a")))).StartNotice);
    }

    // Chain: b reads a; c reads b; d reads e. Nothing reads f.
    private static SuiteDefinition RetestSuite() => Def(
        Numeric("a"),
        Numeric("b", "{test.a.result} * {x}"),
        Numeric("c", "{test.b.result} + {x}"),
        Numeric("e"),
        Numeric("d", "{test.e.result} + {x}"),
        Numeric("f"));

    private static TestSession Original(params string[] failed) => new()
    {
        Id = 55, UnitId = UnitId, UnitType = "CT", ProtocolName = "CT annual survey", ProtocolVersion = 3, TestDate = LastDate,
        TestType = "Annual survey", Status = TestSession.Complete, ReleaseId = 7, ReportTemplate = "standard",
        Results = new[] { "a", "b", "c", "e", "d", "f" }
            .Select(id => Row(id, In(("x", "reading of " + id)), status: failed.Contains(id) ? TestStatus.Fail : TestStatus.Pass))
            .ToList()
    };

    private static SuiteAssignment RetestAssignment() => new(
        new SuiteVersion { Id = 30, VersionNumber = 3, State = SuiteStates.Published, Definition = RetestSuite().ToJson() },
        null, AssignmentSources.Retest, "Siemens", null, null, null, SuiteResolver.Resolve(RetestSuite(), null, null));

    private static TestSession Retest(TestSession original) =>
        TestSessionFactory.CreateRetest(original, NewDate, "Physicist", RetestAssignment())!;

    [Fact]
    public void Retest_NothingFailed_ReturnsNull()
    {
        Assert.Null(TestSessionFactory.CreateRetest(Original(), NewDate, "Physicist", RetestAssignment()));
    }

    [Fact]
    public void Retest_IsStampedWithTheOriginalVersionAndLayers()
    {
        var retest = Retest(Original("f"));

        Assert.Equal(55, retest.RetestOfSessionId);
        Assert.Equal(30, retest.SuiteVersionId);
        Assert.Equal("Siemens", retest.OverrideMake);
        Assert.Equal(AssignmentSources.Retest, retest.AssignmentSource);
        Assert.Equal("CT annual survey", retest.ProtocolName);
        Assert.Equal(3, retest.ProtocolVersion);
        Assert.Equal(7, retest.ReleaseId);
        Assert.Equal(TestSession.Draft, retest.Status);
    }

    [Fact]
    public void Retest_HoldsFailedTestsEmptyAndTransitiveDependantsPrefilled()
    {
        var retest = Retest(Original("a"));

        Assert.Equal(new[] { "a", "b", "c" }, retest.Results.Select(r => r.TestId));
        Assert.Equal(new[] { 0, 1, 2 }, retest.Results.Select(r => r.SortOrder));
        Assert.Empty(retest.Results[0].Inputs);
        Assert.Equal("reading of b", retest.Results[1].Inputs["x"]);
        Assert.Equal("reading of c", retest.Results[2].Inputs["x"]);
        Assert.All(retest.Results, r =>
        {
            Assert.Null(r.ResultValue);
            Assert.Equal(TestStatus.Incomplete, r.Status);
        });
        Assert.Empty(retest.CarriedResults);
    }

    [Fact]
    public void Retest_FailedDependantStaysEmpty()
    {
        var retest = Retest(Original("a", "b"));

        Assert.Empty(retest.Results.Single(r => r.TestId == "b").Inputs);
        Assert.Equal("reading of c", retest.Results.Single(r => r.TestId == "c").Inputs["x"]);
    }

    [Fact]
    public void Retest_ReferencedTestsOutsideTheRetest_AreCarriedFromTheOriginal()
    {
        var original = Original("b", "d");
        var retest = Retest(original);

        Assert.Equal(new[] { "b", "c", "d" }, retest.Results.Select(r => r.TestId));
        Assert.Equal(new[] { "a", "e" }, retest.CarriedResults.Select(r => r.TestId));
        Assert.Equal(LastDate, retest.CarriedFromDate);
        var carried = retest.CarriedResults[0];
        Assert.Equal(3.5, carried.ResultValue);
        Assert.Equal(TestStatus.Pass, carried.Status);
        Assert.NotSame(original.Results[0], carried);
    }
}
