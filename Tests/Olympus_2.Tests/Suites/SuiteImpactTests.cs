using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Suites;

/// <summary>SUI.01 impact preview: the draft and the published version worked out on the same stored readings.</summary>
public class SuiteImpactTests
{
    private static SuiteDefinition Def(string max) => new()
    {
        Tests = { new SuiteTest { Id = "kvp", Name = "kVp", Inputs = { new SuiteInput { Id = "x", Label = "X" } }, Formula = "{x}", Limits = new SuiteLimits { Max = max } } }
    };

    private static TestSession Session(int id, double reading, string status = TestStatus.Pass) => new()
    {
        Id = id, TestDate = new DateTime(2026, 3, id),
        Results = { new TestResult { TestId = "kvp", TestName = "kVp", Status = status, Inputs = { ["x"] = reading.ToString(System.Globalization.CultureInfo.InvariantCulture) } } }
    };

    [Fact]
    public void Lists_results_the_draft_would_change_and_skips_not_performed()
    {
        var sessions = new List<(TestSession, string)>
        {
            (Session(1, 4), "CT 1"), (Session(2, 2), "CT 2"), (Session(3, 9, TestStatus.NotPerformed), "CT 3")
        };

        var result = SuiteImpact.Compare(Def("3"), Def("5"), sessions);

        Assert.Equal(3, result.Sessions);
        Assert.Equal(2, result.Results);
        var change = Assert.Single(result.Changes);
        Assert.Equal((TestStatus.Pass, TestStatus.Fail, "CT 1"), (change.Before, change.After, change.Unit));
        Assert.Equal("Checked 2 results in 3 tests: 1 would change (1 to Fail).", result.Summary);
        Assert.Equal("Checked 2 results in 3 tests: no result would change.", SuiteImpact.Compare(Def("5"), Def("5"), sessions).Summary);
        Assert.Equal("No completed tests of this modality to check yet.", SuiteImpact.Compare(Def("5"), null, []).Summary);
    }
}
