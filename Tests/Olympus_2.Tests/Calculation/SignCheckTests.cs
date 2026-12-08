using Olympus_2.Models.Testing;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Calculation;

/// <summary>The check before signing: Not performed without a note, a sharp change without a note, a failed test without a note.</summary>
public class SignCheckTests
{
    private static TestResult Row(string id, string status, double? value = null, string? notes = null, string unit = "mGy",
        string method = "formula", int order = 0) => new()
    {
        TestId = id, TestName = "Test " + id, Status = status, ResultValue = value, Notes = notes, ResultUnit = unit, Method = method,
        SortOrder = order
    };

    private static TestSession Session(params TestResult[] rows)
    {
        var session = new TestSession { Status = TestSession.Complete };
        session.Results.AddRange(rows);
        return session;
    }

    [Fact]
    public void A_clean_test_session_finds_nothing()
    {
        var session = Session(Row("a", TestStatus.Pass, 10), Row("b", TestStatus.Recorded, 3));
        var previous = Session(Row("a", TestStatus.Pass, 10.5), Row("b", TestStatus.Recorded, 3.1));

        Assert.Empty(SignCheck.Find(session, previous));
    }

    [Fact]
    public void Not_performed_needs_a_note()
    {
        var items = SignCheck.Find(Session(Row("a", TestStatus.NotPerformed), Row("b", TestStatus.NotPerformed, notes: "No phantom")), null);

        var item = Assert.Single(items);
        Assert.Equal("a", item.TestId);
        Assert.Equal("Test a", item.TestName);
        Assert.Equal(SignCheck.NotPerformedText, item.ProblemText);
    }

    [Fact]
    public void A_test_made_Not_performed_by_a_test_it_reads_is_not_listed_unless_it_was_marked()
    {
        var marked = Row("c", TestStatus.NotPerformed);
        marked.Inputs[":markedNotPerformed"] = "true";
        var session = Session(Row("a", TestStatus.NotPerformed), Row("b", TestStatus.NotPerformed), marked);
        IEnumerable<string> DependsOn(string id) => id == "a" ? Array.Empty<string>() : new[] { "a" };

        var items = SignCheck.Find(session, null, dependsOn: DependsOn);

        Assert.Equal(new[] { "a", "c" }, items.Select(i => i.TestId));
    }

    [Fact]
    public void A_failed_test_needs_a_note()
    {
        var items = SignCheck.Find(Session(Row("a", TestStatus.Fail, 200), Row("b", TestStatus.Fail, 200, notes: "Service called")), null);

        Assert.Equal(SignCheck.FailedText, Assert.Single(items).ProblemText);
    }

    [Fact]
    public void A_sharp_change_from_the_previous_test_needs_a_note()
    {
        var session = Session(Row("a", TestStatus.Pass, 12), Row("b", TestStatus.Pass, 12, notes: "New tube"), Row("c", TestStatus.Pass, 10.5));
        var previous = Session(Row("a", TestStatus.Pass, 10), Row("b", TestStatus.Pass, 10), Row("c", TestStatus.Pass, 10));

        var item = Assert.Single(SignCheck.Find(session, previous));

        Assert.Equal("a", item.TestId);
        Assert.Contains("+20%", item.ProblemText);
        Assert.Contains("previous test", item.ProblemText);
    }

    [Fact]
    public void A_failed_sharp_change_is_one_line_with_both_problems()
    {
        var item = Assert.Single(SignCheck.Find(Session(Row("a", TestStatus.Fail, 5)), Session(Row("a", TestStatus.Pass, 10))));

        Assert.Equal(2, item.Problems.Count);
        Assert.StartsWith(SignCheck.FailedText + "; Changed -50%", item.ProblemText);
    }

    [Fact]
    public void A_change_is_not_compared_across_units_checklists_or_without_a_previous_value()
    {
        var session = Session(Row("a", TestStatus.Pass, 20, unit: "mR"), Row("b", TestStatus.Pass, 1, method: TestMethods.Checklist),
            Row("c", TestStatus.Pass, 20), Row("d", TestStatus.Pass, 20));
        var previous = Session(Row("a", TestStatus.Pass, 10), Row("b", TestStatus.Pass, 0.5, method: TestMethods.Checklist),
            Row("c", TestStatus.Pass));

        Assert.Empty(SignCheck.Find(session, previous));
    }

    [Fact]
    public void A_renamed_test_is_compared_through_its_previous_id()
    {
        var session = Session(Row("new", TestStatus.Pass, 20));
        var previous = Session(Row("old", TestStatus.Pass, 10));

        Assert.Empty(SignCheck.Find(session, previous));
        Assert.Single(SignCheck.Find(session, previous, id => id == "new" ? new[] { "new", "old" } : new[] { id }));
    }

    [Fact]
    public void Rows_kept_for_tests_the_rules_leave_out_are_not_checked()
    {
        var leftOut = Row("a", TestStatus.Fail, 200);
        leftOut.LeftOutByRules = true;

        Assert.Empty(SignCheck.Find(Session(leftOut), null));
    }
}
