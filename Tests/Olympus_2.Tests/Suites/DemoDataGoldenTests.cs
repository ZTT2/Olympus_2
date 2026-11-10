using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Suites;

/// <summary>
/// Demonstration data made from the suite definitions (each test's <c>sample.style</c>): every demonstration test session
/// carries the stamp, and re-evaluating its readings through <see cref="SuiteTestEvaluator"/> gives the stored results and result statuses.
/// </summary>
public sealed class DemoDataGoldenTests : IDisposable
{
    private static readonly DateTime Today = new(2026, 11, 6);

    private readonly TestDatabase _db;

    public DemoDataGoldenTests()
    {
        TestEnvironment.UseInvariantNumbers();
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        TestingTestData.AddSite(DemoDataService.MainSite);
        TestingTestData.AddSite(DemoDataService.SecondSite);
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    private static List<TestSession> DemoSessions() =>
        EquipmentManager.GetUnits()
            .Where(u => (u.SerialNumber ?? "").StartsWith("DEMO-", StringComparison.OrdinalIgnoreCase) && u.id is not null)
            .SelectMany(u => TestManager.GetSessions(u.id!.Value))
            .Select(s => TestManager.GetSession(s.Id!.Value)!)
            .ToList();

    [Fact]
    public void Demo_test_sessions_carry_the_stamp()
    {
        var result = DemoDataService.Add(Today);
        Assert.True(result.Units > 0);

        var sessions = DemoSessions();

        Assert.NotEmpty(sessions);
        foreach (var session in sessions)
        {
            Assert.NotNull(session.SuiteVersionId);
            Assert.False(string.IsNullOrEmpty(session.AssignmentSource));
            Assert.False(string.IsNullOrWhiteSpace(session.ProtocolName));
            Assert.NotNull(new SuiteManager().GetVersion(session.SuiteVersionId));
            if (session.RetestOfSessionId is null) Assert.NotNull(session.ReleaseId);
        }
    }

    [Fact]
    public void Demo_test_sessions_re_evaluate_to_the_stored_results_and_statuses()
    {
        DemoDataService.Add(Today);

        var sessions = DemoSessions();
        var checkedResults = 0;
        Assert.NotEmpty(sessions);
        foreach (var session in sessions)
        {
            var version = new SuiteManager().GetVersion(session.SuiteVersionId)!;
            var resolved = SuiteResolver.Resolve(version.ParseDefinition(), session.OverrideMake, session.OverrideModel);

            // A retest holds only some tests; the others keep the readings of the original test.
            var values = new Dictionary<string, IReadOnlyDictionary<string, string?>>(StringComparer.Ordinal);
            if (session.RetestOfSessionId is { } originalId && TestManager.GetSession(originalId) is { } original)
                foreach (var r in original.Results) values[r.TestId] = r.Inputs;
            foreach (var r in session.Results) values[r.TestId] = r.Inputs;

            var evaluated = SuiteTestEvaluator.EvaluateSuite(resolved.TestList, resolved.Constants, values)
                .ToDictionary(e => e.TestId, StringComparer.Ordinal);

            foreach (var stored in session.Results)
            {
                Assert.True(evaluated.TryGetValue(stored.TestId, out var again), $"{stored.TestId} is in the resolved suite.");
                Assert.Equal(stored.Status, again!.Evaluation.Status);
                AssertSameValue(stored, again.StoredValue);
                checkedResults++;
            }
        }

        Assert.True(checkedResults > 100);
    }

    private static void AssertSameValue(TestResult stored, double? expected)
    {
        if (expected is null)
        {
            Assert.Null(stored.ResultValue);
            return;
        }

        Assert.NotNull(stored.ResultValue);
        Assert.Equal(expected.Value, stored.ResultValue!.Value, 9);
    }
}
