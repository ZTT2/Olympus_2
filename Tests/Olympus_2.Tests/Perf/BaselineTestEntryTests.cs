using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Perf;

/// <summary>
/// WP-20 baselines for test entry (WP-21a to WP-21e) on the X-ray room example suite (20 input pages, 2 layers) for a Siemens Ysio,
/// with an earlier complete test for Copy Previous. Explicit: the default `dotnet test` skips them. Run:
///
///     dotnet Tests/Olympus_2.Tests/bin/Release/net10.0/Olympus_2.Tests.dll -explicit only -class "Olympus_2.Tests.Perf.BaselineTestEntryTests" -diagnostics
///
/// (after `dotnet build -c Release`). Each fact prints `BASELINE &lt;WP&gt; &lt;what&gt; median=&lt;ms&gt; runs=&lt;5 values&gt;`.
/// </summary>
public sealed class BaselineTestEntryTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly Sites _site;
    private readonly Units _unit;
    private readonly SuiteAssignment _assignment;
    private readonly Units _ctUnit;
    private readonly SuiteAssignment _ctAssignment;

    public BaselineTestEntryTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        TestUsers.SignInAsAdmin(_db);
        TestEnvironment.UseInvariantNumbers();
        (_site, _unit) = _db.AddSiteAndUnit();
        StressData.PublishXRayRoomSuite();
        _assignment = StressData.AssignmentFor(_unit);
        StressData.SaveEarlierTest(_site, _unit, _assignment);

        // The example suite is page driven (three checklist tests only have inputs of their own): a seeded CT suite, whose tests read
        // their own numeric inputs, gives the single-edit and meter-import cases.
        EquipmentManager.AddUnit(new Units { SiteID = _site.SiteID, Modality = Modalities.CT, Make = "Siemens", Model = "Somatom", SerialNumber = "CT-1" });
        _ctUnit = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "CT-1");
        _ctAssignment = StressData.AssignmentFor(_ctUnit);
        StressData.SaveEarlierTest(_site, _ctUnit, _ctAssignment);
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    /// <summary>A new test on the suite, as New Test opens it (a Normal-mode dialog).</summary>
    private TestSessionEditorViewModel NewEntry() => NewEntry(_unit, _assignment);

    private TestSessionEditorViewModel NewEntry(Units unit, SuiteAssignment assignment)
    {
        var session = TestSessionFactory.NewFromSuite(unit.id ?? 0, unit.Modality!, TestSession.TestTypes[0], DateTime.Today, null, assignment);
        return new TestSessionEditorViewModel(new DialogManager(), _site, unit, assignment.Resolved!, session, false);
    }

    [AvaloniaFact(Explicit = true)]
    public void Test_entry_opens_and_edits()
    {
        TestSessionEditorViewModel? editor = null;
        Baseline.Measure("WP-21b", "test entry: open the dialog (X-ray room, 53 tests, 20 pages)", () => editor = NewEntry());
        Baseline.Measure("WP-21b", "test entry: open the dialog (seeded CT suite)", () => editor = NewEntry(_ctUnit, _ctAssignment));

        // One keystroke into a numeric reading of the seeded CT suite (tests with their own inputs, a dependency chain).
        editor = NewEntry(_ctUnit, _ctAssignment);
        StressData.FillReadings(editor);   // every other reading filled: the edit changes a result that is already worked out
        TestContext.Current.SendDiagnosticMessage($"CT suite: tests={editor.Tests.Count}, inputs={editor.Tests.Sum(t => t.Inputs.Count)}");
        var reading = editor.Tests.SelectMany(t => t.Inputs).Where(i => i.IsNumeric && i.Readings.Count > 0).Select(i => i.Readings[0]).First();
        var flip = false;
        Baseline.Measure("WP-21a/WP-21b", "test entry: single edit (seeded CT suite, one reading)", () =>
        {
            flip = !flip;
            reading.Value = flip ? "11.5" : "12.5";
        });

        // The same keystroke in a large input-driven suite: 60 tests with three readings each and a formula over them (a long paper survey).
        var big = BigInputSuite();
        editor = new TestSessionEditorViewModel(new DialogManager(), _site, _ctUnit, big,
            TestSessionFactory.NewFromSuite(_ctUnit.id ?? 0, Modalities.CT, TestSession.TestTypes[0], DateTime.Today, null,
                new SuiteAssignment(new SuiteVersion { Id = 0 }, null, "trial", null, null, null, SuiteManager.GetSuiteByModality(Modalities.CT), big, null)), false);
        StressData.FillReadings(editor);
        var bigReading = editor.Tests[30].Inputs[0].Readings[0];
        bigReading.Value = "11.5";
        var before = editor.Tests[30].ResultText;
        bigReading.Value = "20.5";
        Assert.NotEqual(before, editor.Tests[30].ResultText);   // the edit does reach the result
        TestContext.Current.SendDiagnosticMessage($"60-test suite: result {before} then {editor.Tests[30].ResultText}, status {editor.Tests[30].Status}");
        Baseline.Measure("WP-21a/WP-21b", "test entry: single edit (60 tests x 3 readings, formula each)", () =>
        {
            flip = !flip;
            bigReading.Value = flip ? "11.5" : "12.5";
        });

        // One page cell of the X-ray room suite: the first editable reading cell (every other test of the suite reads the pages).
        editor = NewEntry();
        StressData.FillReadings(editor);
        TestContext.Current.SendDiagnosticMessage($"X-ray room suite: tests={editor.Tests.Count} pages={editor.InputPages.Count}");
        var cell = editor.InputPages.SelectMany(p => p.Tables).SelectMany(t => t.Rows).SelectMany(r => r.Cells).First(c => c.IsReading && c.CanEdit);
        var cellFlip = false;
        Baseline.Measure("WP-21a/WP-21b/WP-21d", "test entry: page-cell edit (X-ray room suite)", () =>
        {
            cellFlip = !cellFlip;
            cell.Text = cellFlip ? "4.5" : "5.5";
        });
    }

    /// <summary>60 tests, each with three single readings and a mean formula with limits: a large suite whose tests read their own inputs.</summary>
    private static ResolvedSuite BigInputSuite()
    {
        var definition = new SuiteDefinition();
        for (var i = 0; i < 60; i++)
            definition.Tests.Add(new SuiteTest
            {
                Id = "t" + i, Name = "Test " + i, Section = "Section " + i / 10, Formula = "({a} + {b} + {c}) / 3", ResultUnit = "mm", Decimals = 2,
                Inputs = { new SuiteInput { Id = "a", Label = "A" }, new SuiteInput { Id = "b", Label = "B" }, new SuiteInput { Id = "c", Label = "C" } },
                Limits = new SuiteLimits { Min = "0", Max = "100" },
            });
        return SuiteResolver.Resolve(definition, null, null);
    }

    [AvaloniaFact(Explicit = true)]
    public void Test_entry_bulk_fills()
    {
        var editor = NewEntry();
        Baseline.Measure("WP-21c", "bulk fill: Copy Previous Readings (X-ray room suite, pages)", () => editor.FillFromPreviousCommand.Execute(null),
            before: () => editor = NewEntry());
        TestContext.Current.SendDiagnosticMessage("Copy Previous (X-ray room): " + editor.InfoMessage);

        editor = NewEntry(_ctUnit, _ctAssignment);
        Baseline.Measure("WP-21c", "bulk fill: Copy Previous Readings (seeded CT suite, inputs)", () => editor.FillFromPreviousCommand.Execute(null),
            before: () => editor = NewEntry(_ctUnit, _ctAssignment));
        TestContext.Current.SendDiagnosticMessage("Copy Previous (CT): " + editor.InfoMessage);

        // A meter file with one reading per distinct single-reading numeric input label of the CT suite.
        var readings = NewEntry(_ctUnit, _ctAssignment).Tests.SelectMany(t => t.Inputs).Where(i => i.IsNumeric && i.Readings.Count == 1)
            .GroupBy(i => i.Label).Select((g, n) => new MeterReading(g.Key, 10 + n % 9, g.First().Unit)).ToList();
        MeterFill? fill = null;
        Baseline.Measure("WP-21c", $"bulk fill: meter import (seeded CT suite, {readings.Count} readings)", () => fill = editor.ApplyReadings(readings),
            before: () => editor = NewEntry(_ctUnit, _ctAssignment));
        TestContext.Current.SendDiagnosticMessage($"meter import filled {fill!.Filled}, unmatched {fill.Unmatched.Count}");
        Baseline.Report("NOTE WP-21c meter import into the X-ray room suite's page tables (PageTableViewModel import) is not measured: its file picker and preview dialog need the window.");
    }

    [AvaloniaFact(Explicit = true)]
    public void View_suite_and_live_preview()
    {
        // The Testing tab's View Suite: resolve the unit's suite (WP-21e), then build the dialog (WP-21d).
        Baseline.Measure("WP-21e", "resolve a unit's suite (ReleaseManager.ResolveFor)", () => ReleaseManager.ResolveFor(GlobalConfig.currentUser, _unit));
        var assignment = ReleaseManager.ResolveFor(GlobalConfig.currentUser, _unit).Assignment!;
        Baseline.Measure("WP-21d", "View Suite: build the dialog", () => _ = new SuiteViewerViewModel(new DialogManager(), assignment, string.Empty));

        // The designer's live preview of one test: a throwaway testing dialog (WP-21b).
        var definition = SuiteDefinition.FromJson(SuiteManager.GetVersion(assignment.SuiteVersion.Id)!.Definition);
        var test = definition.Tests.First(t => !t.IsChecklist);
        LivePreviewViewModel? preview = null;
        Baseline.Measure("WP-21b", "live preview: open (one test)", () => preview = new LivePreviewViewModel(test, definition, Modalities.XRayRoom));
        Baseline.Measure("WP-21b", "live preview: Refresh after an edit", () => preview!.Refresh());
    }
}
