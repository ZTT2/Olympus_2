using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Suites;

/// <summary>
/// The change flag per suite test (<see cref="SuiteTest.ChangeFlagPercent"/>, suite file key <c>changeFlagPercent</c>): optional and
/// additive, read and written by the suite file and the test library, and used by the sharp-change check before signing.
/// </summary>
public class ChangeFlagTests
{
    /// <summary>A suite file around one definition object.</summary>
    private static string Wrap(string definition) =>
        "{\"format\":\"olympus-test-suite\",\"schemaVersion\":5,\"suite\":{\"modality\":\"CT\",\"name\":\"CT\"},\"definition\":" + definition + "}";

    private static string File(string extra = "") =>
        Wrap("{\"tests\":[{\"id\":\"output\",\"name\":\"Output\"" + extra + ",\"inputs\":[{\"id\":\"x\",\"label\":\"X\"}],\"formula\":\"{x}\"}]}");

    private static SuiteTest Test(double? changeFlag) => new()
    {
        Id = "output", Name = "Output", ChangeFlagPercent = changeFlag,
        Inputs = { new SuiteInput { Id = "x", Label = "X" } }, Formula = "{x}"
    };

    [Fact]
    public void A_file_without_the_change_flag_reads_as_the_default_and_writes_no_key()
    {
        var read = SuiteJson.Read(File());

        Assert.True(read.Ok, string.Join("; ", read.Errors.Select(e => e.Message)));
        Assert.Null(read.Definition!.Tests.Single().ChangeFlagPercent);
        Assert.DoesNotContain("changeFlagPercent", SuiteJson.Canonical(read.Definition));
    }

    [Fact]
    public void The_change_flag_round_trips_through_the_suite_file_and_the_stored_definition()
    {
        var read = SuiteJson.Read(File(",\"changeFlagPercent\":15"));

        Assert.True(read.Ok, string.Join("; ", read.Errors.Select(e => e.Message)));
        Assert.Equal(15, read.Definition!.Tests.Single().ChangeFlagPercent);
        var canonical = SuiteJson.Canonical(read.Definition);
        Assert.Contains("\"changeFlagPercent\":15", canonical);
        Assert.Equal(15, SuiteJson.Read(Wrap(canonical)).Definition?.Tests.Single().ChangeFlagPercent);

        var stored = SuiteDefinition.FromJson(new SuiteDefinition { Tests = { Test(12.5) } }.ToJson());
        Assert.Equal(12.5, stored.Tests.Single().ChangeFlagPercent);
        Assert.Equal(12.5, SuiteResolver.Resolve(stored, null, null).Find("output")!.Test.ChangeFlagPercent);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("1001")]
    [InlineData("\"15\"")]
    public void A_change_flag_out_of_range_or_not_a_number_is_refused(string value)
    {
        var read = SuiteJson.Read(File(",\"changeFlagPercent\":" + value));

        Assert.False(read.Ok);
        Assert.Contains(read.Errors, e => e.Path.EndsWith(".changeFlagPercent", StringComparison.Ordinal));
    }

    [Fact]
    public void The_suite_diff_names_a_changed_change_flag()
    {
        var before = new SuiteDefinition { Tests = { Test(null) } };
        var after = new SuiteDefinition { Tests = { Test(20) } };

        var change = Assert.Single(Assert.Single(SuiteDiff.Compare(before, after).Changed).FieldChanges);
        Assert.EndsWith("changeFlagPercent", change.Path, StringComparison.Ordinal);
        Assert.Null(change.Old);
        Assert.Equal("20", change.New);
    }

    [Fact]
    public void A_test_library_entry_reads_with_and_without_the_change_flag()
    {
        var old = TestLibrary.ParseDefinition("{\"id\":\"output\",\"name\":\"Output\",\"inputs\":[{\"id\":\"x\",\"label\":\"X\"}],\"formula\":\"{x}\"}");
        Assert.Null(old.Test.ChangeFlagPercent);

        var withFlag = TestLibrary.ParseDefinition("{\"id\":\"output\",\"name\":\"Output\",\"changeFlagPercent\":25,\"formula\":\"{x}\"}");
        Assert.Equal(25, withFlag.Test.ChangeFlagPercent);

        var wrapped = TestLibrary.ParseDefinition("{\"schemaVersion\":5,\"test\":{\"id\":\"output\",\"name\":\"Output\",\"changeFlagPercent\":7.5},\"pages\":[]}");
        Assert.Equal(7.5, wrapped.Test.ChangeFlagPercent);
    }

    [Theory]
    [InlineData(null, 0.10)]
    [InlineData(15.0, 0.15)]
    [InlineData(2.5, 0.025)]
    [InlineData(0.0, 0.10)]
    [InlineData(-3.0, 0.10)]
    public void The_threshold_is_the_change_flag_as_a_fraction_or_ten_percent(double? percent, double expected)
    {
        Assert.Equal(expected, TestSessionFactory.DriftThresholdOf(percent), 10);
    }

    private static TestResult Row(string id, double value) => new()
    {
        TestId = id, TestName = "Test " + id, Status = TestStatus.Pass, ResultValue = value, ResultUnit = "mGy", Method = "formula"
    };

    private static TestSession Session(params TestResult[] rows)
    {
        var session = new TestSession { Status = TestSession.Complete };
        session.Results.AddRange(rows);
        return session;
    }

    [Fact]
    public void The_check_before_signing_uses_each_tests_change_flag()
    {
        // Both moved 12 %: "wide" allows 15 %, "tight" only 5 %, "plain" keeps 10 %.
        var session = Session(Row("wide", 11.2), Row("tight", 11.2), Row("plain", 11.2), Row("small", 10.6));
        var previous = Session(Row("wide", 10), Row("tight", 10), Row("plain", 10), Row("small", 10));
        var flags = new Dictionary<string, double?> { ["wide"] = 15, ["tight"] = 5, ["small"] = 5 };

        var items = SignCheck.Find(session, previous, changeFlagOf: id => flags.GetValueOrDefault(id));

        Assert.Equal(new[] { "tight", "plain", "small" }, items.Select(i => i.TestId));
        Assert.Equal(new[] { "wide", "tight", "plain" }, SignCheck.Find(session, previous).Select(i => i.TestId));
    }
}
