using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.TestSupport;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Suites;

/// <summary>
/// Start from last after retests (finding A09-01): the newest Complete full test session is the base, and each test takes the
/// newest stored result among it and the Complete test sessions after it, matched through the test's id history.
/// </summary>
public sealed class StartFromLastRetestTests : AdminDatabaseTests
{
    private const int UnitId = 1;
    private static readonly DateTime NewDate = new(2027, 9, 1);
    private static DateTime Day(int day) => new(2027, 3, day);

    private static SuiteTest Numeric(string id, params string[] previousIds) => new()
    {
        Id = id, Name = "Test " + id, Section = "Section", Formula = "{x}", ResultUnit = "kV", Decimals = 2,
        Inputs = new List<SuiteInput> { new() { Id = "x", Label = "x" } }, Limits = new SuiteLimits { Min = "0", Max = "100" },
        PreviousIds = previousIds.Length == 0 ? null : previousIds.ToList()
    };

    private static SuiteDefinition Suite() => new() { Tests = new List<SuiteTest> { Numeric("a", "old"), Numeric("b"), Numeric("c") } };

    private static SuiteAssignment Assignment(SuiteDefinition? definition = null)
    {
        definition ??= Suite();
        return new(
            new SuiteVersion { Id = 30, VersionNumber = 3, State = SuiteStates.Published, Definition = definition.ToJson() },
            new Release { Id = 7, Name = "Spring 2027", ReportTemplate = "standard" },
            AssignmentSources.Default, null, null, null, new TestSuite { Name = "CT annual survey" },
            SuiteResolver.Resolve(definition, null, null));
    }

    private static TestResult Row(string id, string reading) => new()
    {
        TestId = id, TestName = "Test " + id, Section = "Section", Method = "formula", ResultUnit = "kV", Decimals = 2,
        ResultValue = double.Parse(reading, System.Globalization.CultureInfo.InvariantCulture), Status = TestStatus.Pass,
        Inputs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["x"] = reading }
    };

    /// <summary>A full test session: every test of the suite, each read as <paramref name="reading"/>.</summary>
    private static int Full(DateTime date, string reading, int? versionId = 30) =>
        Save(date, null, versionId, AssignmentSources.Default, Row("a", reading), Row("b", reading), Row("c", reading));

    private static int Save(DateTime date, int? retestOf, int? versionId, string source, params TestResult[] rows)
    {
        var session = new TestSession
        {
            UnitId = UnitId, UnitType = "CT", ProtocolName = "CT annual survey", ProtocolVersion = 3, TestDate = date,
            TestType = retestOf is null && source != AssignmentSources.Retest ? "Annual survey" : "Post-repair",
            Status = TestSession.Complete, SuiteVersionId = versionId, AssignmentSource = source, RetestOfSessionId = retestOf,
            Results = rows.ToList()
        };
        TestManager.SaveSession(session);
        return session.Id!.Value;
    }

    private static int Retest(DateTime date, int of, params TestResult[] rows) => Save(date, of, 30, AssignmentSources.Retest, rows);

    private static TestSession Start(SuiteDefinition? definition = null) =>
        TestSessionFactory.StartFromLast(UnitId, NewDate, "Physicist", Assignment(definition))!;

    private static string?[] Readings(TestSession session) =>
        new[] { "a", "b", "c" }.Select(id => session.Results.Single(r => r.TestId == id).Inputs.GetValueOrDefault("x")).ToArray();

    [Fact]
    public void After_a_retest_of_two_tests_every_test_is_prefilled_and_the_two_come_from_the_retest()
    {
        var full = Full(Day(1), "1");
        Retest(Day(8), full, Row("a", "2"), Row("b", "2"));

        var session = Start();

        Assert.Equal(new[] { "2", "2", "1" }, Readings(session));
        Assert.Equal(2, session.Results.Single(r => r.TestId == "a").PreviousValue);
        Assert.Equal(1, session.Results.Single(r => r.TestId == "c").PreviousValue);
    }

    [Fact]
    public void A_retest_of_a_retest_adds_its_own_tests()
    {
        var full = Full(Day(1), "1");
        var first = Retest(Day(8), full, Row("a", "2"), Row("b", "2"));
        Retest(Day(15), first, Row("a", "3"));

        Assert.Equal(new[] { "3", "2", "1" }, Readings(Start()));
    }

    [Fact]
    public void A_full_session_newer_than_a_retest_wins()
    {
        var older = Full(Day(1), "1");
        Retest(Day(8), older, Row("a", "2"));
        Full(Day(15), "3");

        Assert.Equal(new[] { "3", "3", "3" }, Readings(Start()));
    }

    [Fact]
    public void A_retest_of_an_older_session_completed_after_a_newer_full_session_adds_only_its_own_tests()
    {
        var older = Full(Day(1), "1");
        Full(Day(8), "2");
        Retest(Day(15), older, Row("a", "9"));

        Assert.Equal(new[] { "9", "2", "2" }, Readings(Start()));
    }

    [Fact]
    public void Of_two_retests_of_one_session_the_newer_wins_for_each_test()
    {
        var full = Full(Day(1), "1");
        Retest(Day(8), full, Row("a", "2"), Row("b", "2"));
        Retest(Day(15), full, Row("b", "3"));

        Assert.Equal(new[] { "2", "3", "1" }, Readings(Start()));
    }

    [Fact]
    public void A_retest_whose_original_was_deleted_still_adds_only_its_own_tests()
    {
        Full(Day(1), "1");
        var deleted = Full(Day(8), "2");
        Retest(Day(15), deleted, Row("a", "9"));
        TestManager.DeleteSession(deleted);

        Assert.Equal(new[] { "9", "1", "1" }, Readings(Start()));
    }

    [Fact]
    public void A_retest_stamp_on_a_session_holding_every_test_is_a_full_session()
    {
        Full(Day(1), "1");
        Save(Day(8), null, 30, AssignmentSources.Retest, Row("a", "2"), Row("b", "2"), Row("c", "2"));

        Assert.Equal(new[] { "2", "2", "2" }, Readings(Start()));
    }

    [Fact]
    public void A_session_saved_back_to_draft_is_never_a_source()
    {
        var full = Full(Day(1), "1");
        var retest = Retest(Day(8), full, Row("a", "2"));
        var stored = TestManager.GetSession(retest)!;
        stored.Status = TestSession.Draft;
        TestManager.SaveSession(stored);

        Assert.Equal(new[] { "1", "1", "1" }, Readings(Start()));
    }

    [Fact]
    public void A_test_renamed_between_the_full_session_and_the_retest_is_prefilled_from_the_retest()
    {
        var full = Save(Day(1), null, 30, AssignmentSources.Default, Row("old", "1"), Row("b", "1"), Row("c", "1"));
        Retest(Day(8), full, Row("a", "5"));

        Assert.Equal(new[] { "5", "1", "1" }, Readings(Start()));
    }

    [Fact]
    public void The_notice_compares_with_the_full_session_not_the_retest()
    {
        var full = Full(Day(1), "1");
        Save(Day(8), full, 99, AssignmentSources.Retest, Row("a", "2"));

        var session = Start();

        Assert.Null(session.StartNotice);
        Assert.Equal("Annual survey", session.TestType);
    }

    [Theory]
    [InlineData(TestStatus.NotPerformed, "5")]
    [InlineData(TestStatus.Incomplete, null)]
    public void A_newer_result_that_is_not_performed_or_has_no_readings_falls_back_to_an_older_one(string status, string? reading)
    {
        var full = Full(Day(1), "1");
        var skipped = new TestResult
        {
            TestId = "a", TestName = "Test a", Section = "Section", Method = "formula", ResultUnit = "kV", Decimals = 2, Status = status,
            Inputs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        };
        if (reading is not null) skipped.Inputs["x"] = reading;
        Retest(Day(8), full, skipped, Row("b", "2"));

        var session = Start();

        Assert.Equal(new[] { "1", "2", "1" }, Readings(session));
        Assert.Equal(1, session.Results.Single(r => r.TestId == "a").PreviousValue);
    }

    [Fact]
    public void A_newer_result_of_the_other_kind_falls_back_to_an_older_result_of_the_same_kind()
    {
        var full = Full(Day(1), "1");
        var checklist = new TestResult
        {
            TestId = "a", TestName = "Test a", Section = "Section", Method = TestMethods.Checklist, Status = TestStatus.Pass,
            Inputs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["x"] = TestStatus.ItemPass }
        };
        Retest(Day(8), full, checklist);

        Assert.Equal(new[] { "1", "1", "1" }, Readings(Start()));
    }

    private const string SharedPageSuite = """
        {"pages":[{"id":"q","name":"Shared","cells":[{"id":"ca","label":"A cell","kind":"reading"},{"id":"cb","label":"B cell","kind":"reading"}]}],
         "tests":[{"id":"a","name":"A","inputs":[],"formula":"{data.q.ca}"},{"id":"b","name":"B","inputs":[],"formula":"{data.q.cb}"}]}
        """;

    private static TestResult PageRow(string id, params (string Key, string Value)[] keys)
    {
        var result = new TestResult { TestId = id, TestName = id, Section = "Section", Method = "formula", Status = TestStatus.Pass };
        foreach (var (key, value) in keys) result.Inputs[key] = value;
        return result;
    }

    [Fact]
    public void A_shared_page_cell_the_retest_left_empty_comes_from_the_full_session()
    {
        var definition = SuiteDefinition.FromJson(SharedPageSuite);
        var page = new[] { ("@q.ca", "1"), ("@q.cb", "2"), ("@q#rev", "1") };
        var full = Save(Day(1), null, 30, AssignmentSources.Default, PageRow("a", page), PageRow("b", page));
        Retest(Day(8), full, PageRow("a", ("@q.ca", "5"), ("@q#rev", "2")));

        var session = Start(definition);

        Assert.All(session.Results, r =>
        {
            Assert.Equal("5", r.Inputs["@q.ca"]);
            Assert.Equal("2", r.Inputs["@q.cb"]);
        });
    }
}
