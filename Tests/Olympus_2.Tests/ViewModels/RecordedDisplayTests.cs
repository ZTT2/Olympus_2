using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Olympus_2.Data;
using ShadUI;
using TestResult = Olympus_2.Models.Testing.TestResult;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Stage B step 2: the Recorded status in the unit's Performance tab (pass rates leave it out, the badge is neutral, Retest
/// Failed never takes it), the history join through previous ids, and the "No longer in suite" group.
/// </summary>
public class RecordedDisplayTests
{
    private static TestResult Result(string id, string status, double? value, string? name = null) => new()
    {
        TestId = id, TestName = name ?? id, Section = "General", Method = status == TestStatus.Recorded ? "informational" : "formula",
        ResultValue = value, ResultUnit = "mGy", Decimals = 2, Status = status,
        LimitMin = status == TestStatus.Recorded ? null : 0, LimitMax = status == TestStatus.Recorded ? null : 10
    };

    private static TestSession Save(Units unit, DateTime date, params TestResult[] results)
    {
        var session = new TestSession
        {
            UnitId = unit.id!.Value, UnitType = Modalities.XRayRoom, ProtocolName = "Test", ProtocolVersion = 1, TestDate = date,
            TestType = "Annual survey", Physicist = "Tester", Status = TestSession.Complete
        };
        for (var i = 0; i < results.Length; i++)
        {
            results[i].SortOrder = i;
            session.Results.Add(results[i]);
        }

        TestManager.SaveSession(session);
        return session;
    }

    private static UnitTestingViewModel OpenPerformance(Sites site, Units unit, ResolvedSuite? suite = null)
    {
        var testing = new UnitTestingViewModel(new DialogManager(), readOnly: false, (_, _, _) => { });
        testing.Load(unit, site);
        testing.HistorySuite = suite;
        testing.ActiveTab = UnitTestingViewModel.PerformanceTab;
        return testing;
    }

    private static SuiteTest Renamed(string id, params string[] previousIds) => new() { Id = id, Name = id, PreviousIds = previousIds.ToList() };

    private static void InsertVersion(TestDatabase db, int versionNumber, SuiteDefinition definition, string state = SuiteStates.Published)
    {
        var text = definition.ToJson();
        var version = new SuiteVersion
        {
            SuiteId = SuiteManager.GetSuiteByModality(Modalities.XRayRoom)!.Id, State = state, VersionNumber = versionNumber, Definition = text,
            SchemaVersion = SuiteDefinition.CurrentSchemaVersion, ContentHash = SuiteJson.ComputeHash(SuiteJson.CanonicalOfStored(text)),
            CreatedDate = DateTime.UtcNow, PublishedDate = DateTime.UtcNow
        };
        using var connection = db.Open();
        using var transaction = connection.BeginTransaction();
        SuiteManager.InsertVersion(transaction, version);
        transaction.Commit();
    }

    private static Func<string, IReadOnlyList<string>> PublishedIds() =>
        PerformanceAveragesViewModel.PublishedIdsOf(m => Modalities.Is(m, Modalities.XRayRoom))!;

    [Fact]
    public void A_rename_in_an_override_layer_joins_the_history()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var definition = new SuiteDefinition { Tests = { new SuiteTest { Id = "kvp", Name = "kvp" } } };
        definition.Overrides.Add(new OverrideLayer
        {
            Make = "Siemens",
            Ops =
            {
                new OverrideOp { Op = OverrideOp.Remove, Id = "kvp" },
                new OverrideOp { Op = OverrideOp.Add, Test = Renamed("kvpAccuracy", "kvp") }
            }
        });
        InsertVersion(db, 101, definition);

        Assert.Equal(new[] { "kvpAccuracy", "kvp" }, PublishedIds()("kvp"));
    }

    [Fact]
    public void A_rename_on_a_version_outside_the_practice_default_joins_the_history()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        InsertVersion(db, 101, new SuiteDefinition { Tests = { Renamed("b", "a") } });
        InsertVersion(db, 102, new SuiteDefinition { Tests = { Renamed("c", "a", "b") } });

        var idsOf = PublishedIds();

        Assert.Equal("c", idsOf("a")[0]);
        Assert.Equal("c", idsOf("b")[0]);
        Assert.Equal(new[] { "c", "a", "b" }, idsOf("a"));
    }

    [Fact]
    public void A_rename_only_in_a_draft_does_not_join_the_history()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        InsertVersion(db, 101, new SuiteDefinition { Tests = { Renamed("draftName", "seededId") } }, SuiteStates.Draft);

        Assert.Equal(new[] { "seededId" }, PublishedIds()("seededId"));
    }

    private static ResolvedSuite SuiteOf(params SuiteTest[] tests) => new()
    {
        Tests = tests.Select(t => new ResolvedTest(t, ResolvedOrigin.Base)).ToList()
    };

    [AvaloniaFact]
    public void A_pass_rate_leaves_Recorded_results_out_of_both_numbers()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        Save(unit, new DateTime(2026, 3, 1),
            Result("a", TestStatus.Pass, 5), Result("b", TestStatus.Fail, 20), Result("c", TestStatus.Recorded, 7.5));

        var testing = OpenPerformance(site, unit);

        Assert.Equal("50 %", testing.PerformanceTiles.Single(t => t.Label == "All-time within limits").Value);
        Assert.Equal("50 %", testing.PerformanceTiles.Single(t => t.Label == "Latest within limits").Value);
        Assert.Equal("2026-03-01", testing.PerformanceTiles.Single(t => t.Label == "Last tested").Value);
        var recorded = testing.PerformanceTests.Single(t => t.TestId == "c");
        Assert.False(recorded.HasPassRate);
        Assert.Equal(7.5, recorded.Mean);                       // its value still counts in the average
        Assert.Equal(1, testing.PerformanceTests.Single(t => t.TestId == "a").PassRate);
    }

    [AvaloniaFact]
    public void A_unit_with_only_Recorded_results_shows_no_pass_rate()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        Save(unit, new DateTime(2026, 3, 1), Result("c", TestStatus.Recorded, 7.5), Result("d", TestStatus.Recorded, 1.25));

        var testing = OpenPerformance(site, unit);

        Assert.Equal("—", testing.PerformanceTiles.Single(t => t.Label == "All-time within limits").Value);
        Assert.Equal("—", testing.PerformanceTiles.Single(t => t.Label == "Latest within limits").Value);
        Assert.All(testing.PerformanceTests, t => Assert.Equal("—", t.PassRateText));
        Assert.Empty(testing.PassRateSeries);
        Assert.NotNull(testing.SelectedChartTest);              // the values are still charted
        Assert.NotEmpty(testing.HistorySeries);
    }

    [AvaloniaFact]
    public void A_Recorded_result_shows_the_neutral_badge_with_the_text_Recorded()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        Save(unit, new DateTime(2026, 3, 1), Result("c", TestStatus.Recorded, 7.5));
        var testing = OpenPerformance(site, unit);

        var row = testing.PerformanceTests.Single();
        Assert.Equal("Recorded", row.LatestStatus);
        Assert.False(row.LatestPassed);
        Assert.False(row.LatestFailed);

        var panel = new UnitPerformancePanel { DataContext = testing };
        var window = TestWindows.Show(panel, 1200, 900);
        var badges = panel.GetVisualDescendants().OfType<Border>()
            .Where(b => b.Classes.Contains("StatusBadge") && b.Classes.Contains("Neutral") && b.IsEffectivelyVisible).ToList();
        window.Close();

        var badge = Assert.Single(badges);
        Assert.Contains(badge.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Recorded");
    }

    [AvaloniaFact]
    public void Retest_Failed_takes_the_failed_items_and_never_a_Recorded_one()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var original = Save(unit, new DateTime(2026, 3, 1),
            Result("a", TestStatus.Pass, 5), Result("b", TestStatus.Fail, 20), Result("c", TestStatus.Recorded, 7.5));
        Assert.Equal(TestStatus.Fail, original.OverallResult);

        var retest = TestSessionFactory.CreateRetest(original, new DateTime(2026, 4, 1), "Tester");

        Assert.NotNull(retest);
        Assert.Equal(new[] { "b" }, retest!.Results.Select(r => r.TestId));

        // A Recorded result with no failure beside it gives nothing to retest.
        var onlyRecorded = Save(unit, new DateTime(2026, 5, 1), Result("c", TestStatus.Recorded, 7.5));
        Assert.Null(TestSessionFactory.CreateRetest(onlyRecorded, new DateTime(2026, 6, 1), "Tester"));
    }

    [AvaloniaFact]
    public void A_renamed_tests_history_merges_through_its_previous_ids()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        Save(unit, new DateTime(2025, 3, 1), Result("kvp", TestStatus.Pass, 5, "kV accuracy"));
        Save(unit, new DateTime(2026, 3, 1), Result("kvpAccuracy", TestStatus.Pass, 6, "kV accuracy"));
        var suite = SuiteOf(new SuiteTest { Id = "kvpAccuracy", Name = "kV accuracy", PreviousIds = new List<string> { "kvp" } });

        var testing = OpenPerformance(site, unit, suite);

        var test = Assert.Single(testing.PerformanceTests);
        Assert.Equal("kvpAccuracy", test.TestId);
        Assert.Equal(2, test.Results);
        Assert.Equal(5.5, test.Mean);
        Assert.False(testing.HasNoLongerInSuite);               // the old id is joined, so nothing is left behind
        var chart = testing.SelectedChartTest;
        Assert.Equal("kvpAccuracy", chart!.TestId);
        Assert.NotEmpty(testing.HistorySeries);

        // Without the suite the two ids stay two tests.
        var plain = OpenPerformance(site, unit);
        Assert.Equal(2, plain.PerformanceTests.Count);
    }

    [AvaloniaFact]
    public void The_No_longer_in_suite_group_appears_only_when_it_has_a_result()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        Save(unit, new DateTime(2026, 3, 1), Result("a", TestStatus.Pass, 5), Result("gone", TestStatus.Pass, 3));
        var current = SuiteOf(new SuiteTest { Id = "a", Name = "a" });

        var withGone = OpenPerformance(site, unit, current);
        Assert.True(withGone.HasNoLongerInSuite);
        Assert.Equal(new[] { "gone" }, withGone.NoLongerInSuiteTests.Select(t => t.TestId));
        Assert.Equal(new[] { "a" }, withGone.InSuiteTests.Select(t => t.TestId));

        var both = SuiteOf(new SuiteTest { Id = "a", Name = "a" }, new SuiteTest { Id = "gone", Name = "gone" });
        var allCurrent = OpenPerformance(site, unit, both);
        Assert.False(allCurrent.HasNoLongerInSuite);
        Assert.Equal(2, allCurrent.InSuiteTests.Count);

        // A test a condition leaves out of this unit is not "No longer in suite".
        var conditional = new ResolvedSuite
        {
            Tests = new[] { new ResolvedTest(new SuiteTest { Id = "a", Name = "a" }, ResolvedOrigin.Base) },
            LeftOutIds = new[] { "gone" }
        };
        Assert.False(OpenPerformance(site, unit, conditional).HasNoLongerInSuite);
    }
}
