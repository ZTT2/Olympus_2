using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The selected unit's testing in the Equipment Manager: its test sessions (Test Results tab), its results
/// over time (Performance tab) and how it compares with every unit of the same make and model
/// (Reference Comparisons tab). The two analysis tabs are worked out when first shown for a unit.
/// </summary>
public partial class UnitTestingViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Action<string, string, bool> _notify;
    private Units? _unit;
    private Sites? _site;
    private List<ResultPoint>? _unitResults;
    private bool _performanceBuilt;
    private bool _comparisonBuilt;

    /// <summary>The tab has no toasts of its own: they go to the page that hosts it.</summary>
    protected override void NotifyUser(string title, string message, bool success = true) => _notify(title, message, success);

    public UnitTestingViewModel(DialogManager dialog, bool readOnly, Action<string, string, bool> notify)
    {
        _dialog = dialog;
        _notify = notify;
        IsReadOnly = readOnly;
        RegisterSuiteViewer();
        SessionSource = new FlatTreeDataGridSource<TestSession>(Sessions)
            .WithTextColumn("Date", s => s.TestDateDisplay, o => { o.CanUserResize = false; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Type", s => s.TestType, o => { o.CanUserResize = false; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Physicist", s => s.Physicist, o => { o.CanUserResize = false; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Status", s => s.Status, o => { o.CanUserResize = false; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Result", s => s.OverallResult, o => { o.CanUserResize = false; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Signed", s => s.IsSigned ? $"{s.SignedBy}{(s.Version > 1 ? $" (v{s.Version})" : "")}" : "—",
                o => { o.CanUserResize = false; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Retest", s => s.RetestOfSessionId == null ? "" : "Retest", o => { o.CanUserResize = false; o.IsReadOnly = true; });
        SessionSource.RowSelection!.SelectionChanged += (_, _) => SelectedSession = SessionSource.RowSelection?.SelectedItem;
    }

    /// <summary>Raised after a session is saved or deleted (the unit's last-tested date and status change).</summary>
    public event Action? Changed;

    public bool IsReadOnly { get; }
    public bool CanEdit => !IsReadOnly;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowNoUnit), nameof(CanAddTest), nameof(CanStartFromLast), nameof(AssignmentText),
        nameof(NewTestTip), nameof(StartFromLastTip), nameof(CanViewSuite), nameof(ViewSuiteTip))]
    private bool _hasUnit;

    public bool ShowNoUnit => !HasUnit;

    /// <summary>The unit's legacy test protocol, or null when its modality has none (used only to reopen test sessions from before suites).</summary>
    [ObservableProperty]
    private TestProtocol? _protocol;

    /// <summary>Loads a unit (or clears for none). The analysis tabs are rebuilt when next shown.</summary>
    public void Load(Units? unit, Sites? site)
    {
        _unit = unit?.id is null ? null : unit;
        _site = site;
        HasUnit = _unit is not null;
        Protocol = _unit is null ? null : TestProtocolService.For(_unit.Modality);
        LoadAssignment();
        _unitResults = null;
        _performanceBuilt = false;
        _comparisonBuilt = false;
        Loading.Forget("this unit's test results");
        Loading.Forget("the comparison with this model's other units");
        ClearPerformance();
        ClearComparison();
        LoadSessions();
        if (ActiveTab == PerformanceTab) EnsurePerformance();
        if (ActiveTab == ComparisonTab) EnsureComparison();
    }

    // The Equipment Manager's unit tabs (Details, Testing, Performance, Reference Comparisons, Reports).
    public const int TestingTab = 1;
    public const int PerformanceTab = 2;
    public const int ComparisonTab = 3;

    [ObservableProperty] private int _activeTab;

    partial void OnActiveTabChanged(int value)
    {
        if (value == PerformanceTab) EnsurePerformance();
        if (value == ComparisonTab) EnsureComparison();
    }

    /// <summary>This unit's results once the Performance or Comparisons tab has read them; none before.</summary>
    private List<ResultPoint> UnitResults => _unitResults ?? new List<ResultPoint>();

    // ================================================================== Test Results tab

    public ObservableCollection<TestSession> Sessions { get; } = new();
    public FlatTreeDataGridSource<TestSession> SessionSource { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedSession), nameof(CanDeleteSession), nameof(OpenText), nameof(CanSign),
        nameof(CanRetest), nameof(RetestTip), nameof(OpenTip))]
    private TestSession? _selectedSession;

    /// <summary>A completed test that nobody has signed yet.</summary>
    public bool CanSign => CanEdit && SelectedSession is { IsComplete: true, IsSigned: false };

    /// <summary>A completed test with failed items can be retested (only those items).</summary>
    public bool CanRetest => CanEdit && !SuitesNotSetUp && SelectedSession is { IsComplete: true, OverallResult: TestStatus.Fail };

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowNoSessions))]
    private int _sessionCount;

    public bool HasSelectedSession => SelectedSession is not null;
    /// <summary>Signed tests are the record of what was measured, so they can't be deleted.</summary>
    public bool CanDeleteSession => HasSelectedSession && CanEdit && SelectedSession?.IsSigned != true;
    public bool ShowNoSessions => HasUnit && SessionCount == 0;
    public string OpenText => CanEdit && !SuitesNotSetUp && SelectedSession is { IsComplete: false } ? "Continue"
        : CanEdit && !SuitesNotSetUp && SelectedSession is { IsSigned: true } ? "Open / Amend" : "Open";

    public string NoSessionsText => CanEdit
        ? "No tests yet. Use New Test to start one."
        : "No completed tests have been recorded for this unit.";

    /// <summary>The unit the sessions were last loaded for.</summary>
    private int? _sessionsUnitId;

    private void LoadSessions()
    {
        var unitId = _unit?.id;
        if (unitId != _sessionsUnitId)
        {
            // Another unit's sessions never stay on screen.
            _sessionsUnitId = unitId;
            Sessions.Clear();
            SessionCount = 0;
            SelectedSession = null;
        }

        if (unitId is not { } id)
        {
            Loading.Forget("test sessions");
            return;
        }

        // Clients only see completed sessions; drafts are work in progress.
        _ = Loading.Run("test sessions", () => TestManager.GetSessions(id).Where(s => CanEdit || s.IsComplete).ToList(),
            sessions =>
            {
                Sessions.Clear();
                foreach (var s in sessions) Sessions.Add(s);
                SessionCount = Sessions.Count;
                SelectedSession = null;
            });
    }

    [RelayCommand]
    private void OpenTest()
    {
        if (SelectedSession?.Id is not { } id || _unit is null || _site is null) return;
        var session = TestManager.GetSession(id);
        if (session is null)
        {
            _notify("Testing", "The test no longer exists.", false);
            LoadSessions();
            return;
        }

        OpenEditor(session);
    }

    /// <summary>Opens a new test of only the selected test's failed items, linked back to it.</summary>
    [RelayCommand]
    private void Retest()
    {
        if (!CanRetest || SelectedSession?.Id is not { } id || _unit is null || _site is null) return;
        var original = TestManager.GetSession(id);
        if (original is null) return;

        // A test session with a stamped suite version is retested on that version and its layers; one without keeps the protocol path.
        if (original.SuiteVersionId is not null &&
            new ReleaseManager().AssignmentFor(original, AssignmentSources.Retest) is { Resolved: not null } assignment)
        {
            var retest = TestSessionFactory.CreateRetest(original, DateTime.Today, CurrentPhysicist, assignment);
            if (retest is null)
            {
                _notify("Testing", "The test has no failed items in its suite version to retest.", false);
                return;
            }

            OpenSuiteEditor(retest, assignment);
            return;
        }

        OpenEditor(null, original);
    }

    /// <summary>Signs the selected completed test (name, credentials, date). It is then locked; changes become amendments.</summary>
    [RelayCommand]
    private void Sign()
    {
        if (!CanSign || SelectedSession is not { Id: { } id } session) return;
        var signer = new SignTestViewModel(_dialog, session);
        _dialog.CreateDialog(signer)
            .WithSuccessCallback(_ =>
            {
                Refresh();
                _notify("Testing", $"Test signed by {signer.SignedBy}", true);
            })
            .Dismissible()
            .Show();
    }

    /// <summary>Opens the testing dialog: an existing test, a new one, or a retest of an earlier test's failures.</summary>
    public void OpenEditor(TestSession? session, TestSession? retestOf = null)
    {
        var unlinked = !SuitesNotSetUp && IsUnlinked(session ?? retestOf);
        if (unlinked && session is null)
        {
            _notify("Testing", NoSuiteText(retestOf!), false);
            return;
        }

        var readOnly = OpensReadOnly(session ?? retestOf);
        if (SuitesNotSetUp && !IsReadOnly) _notify("Testing", ReleaseManager.NotSetUpText, false);

        // A stored test session stamped with a suite version reopens on that version and its layers, whatever has changed since.
        if (session?.SuiteVersionId is not null &&
            new ReleaseManager().AssignmentFor(session) is { Resolved: not null } stamped)
        {
            OpenSuiteEditor(session, stamped, readOnly);
            return;
        }

        // No stamped suite version: the test session reopens through its protocol.
        var protocol = TestProtocolService.For(session?.UnitType ?? retestOf?.UnitType ?? _unit!.Modality) ?? Protocol;
        if (protocol is null)
        {
            _notify("Testing", unlinked ? NoSuiteText(session!) : "No test protocol is defined for this unit's modality.", false);
            return;
        }

        if (unlinked && !IsReadOnly) _notify("Testing", NoSuiteText(session!), false);
        var editor = new TestSessionEditorViewModel(_dialog, _site!, _unit!, protocol, session, readOnly, retestOf)
        {
            ProtocolProblem = TestProtocolService.ProblemFor(protocol.UnitType)
        };
        ShowEditor(editor);
    }

    /// <summary>Opens the testing dialog on a resolved suite.</summary>
    private void OpenSuiteEditor(TestSession session, SuiteAssignment assignment, bool readOnly = false) =>
        ShowEditor(new TestSessionEditorViewModel(_dialog, _site!, _unit!, assignment.Resolved!, session, IsReadOnly || readOnly));

    private void ShowEditor(TestSessionEditorViewModel editor)
    {
        _dialog.CreateDialog(editor)
            .WithSuccessCallback(_ =>
            {
                Refresh();
                var failed = editor.Result?.Results.Count(r => r.Status == TestStatus.Fail) ?? 0;
                _notify("Testing", editor.Result switch
                {
                    { IsSigned: true } => "Amendment saved",
                    { IsComplete: true } when failed > 0 => $"Test completed: {failed} failed item{(failed == 1 ? "" : "s")} added to Follow-ups",
                    { IsComplete: true } => "Test completed",
                    _ => "Test saved as a draft"
                }, true);
            })
            .Show();
    }

    // ================================================================== View Suite

    /// <summary>Registers the View Suite dialog before it is ever opened; one the page already registered is left as it is.</summary>
    private void RegisterSuiteViewer()
    {
        try { _dialog.Register<Olympus_2.Views.SuiteViewerView, SuiteViewerViewModel>(); }
        catch (ArgumentException) { /* Already registered. */ }
    }

    /// <summary>View Suite is read-only, so every user may use it; it needs a unit whose suite assignment resolved a suite.</summary>
    public bool CanViewSuite => HasUnit && Assignment is { Assignment.Resolved: not null };

    /// <summary>The tooltip of View Suite: its purpose, or why it is disabled.</summary>
    public string ViewSuiteTip => CanViewSuite ? "View the test suite this unit is tested with: tests, formulas, limits and walkthroughs"
        : HasUnit && Assignment?.DisabledReason is { } reason ? reason
        : "View the test suite this unit is tested with";

    partial void OnAssignmentChanged(AssignmentResult? value)
    {
        OnPropertyChanged(nameof(CanViewSuite));
        OnPropertyChanged(nameof(ViewSuiteTip));
        ViewSuiteCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Opens the read-only View Suite dialog on the suite this unit gets for the signed-in user.</summary>
    [RelayCommand(CanExecute = nameof(CanViewSuite))]
    private void ViewSuite()
    {
        if (!CanViewSuite || ResolveNow() is not { Resolved: not null } assignment) return;
        var viewer = new SuiteViewerViewModel(_dialog, assignment, AssignmentText, NoticeText);
        _dialog.CreateDialog(viewer).Dismissible().Show();
    }

    /// <summary>Re-reads sessions and results after a change.</summary>
    private void Refresh()
    {
        var unit = _unit;
        var site = _site;
        Load(unit, site);
        Changed?.Invoke();
    }

    [RelayCommand]
    private void DeleteSession()
    {
        if (!CanDeleteSession || SelectedSession is not { Id: { } id } session) return;
        _dialog.CreateDialog($"Delete the {session.TestType.ToLowerInvariant()} of {session.TestDateDisplay}?",
                "The test and all of its results will be permanently removed.")
            .WithPrimaryButton("Delete", () =>
                {
                    try
                    {
                        TestManager.DeleteSession(id);
                        _notify("Testing", "Test deleted", true);
                    }
                    catch (Exception e)
                    {
                        _notify("Testing", $"Could not delete the test: {e.Message}", false);
                    }

                    _dialog.Close(true);
                    Refresh();
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => _dialog.Close(false))
            .Dismissible()
            .Show();
    }

    /// <summary>Shows the selected session's report in the document viewer.</summary>
    [RelayCommand]
    private async Task ViewReport()
    {
        if (await CreateReport() is not { } report) return;
        var file = Path.Combine(Path.GetTempPath(), "Olympus", "Reports", report.FileName);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllBytesAsync(file, report.Pdf);
        }
        catch (Exception e)
        {
            _notify("Testing", $"Could not create the report: {e.Message}", false);
            return;
        }

        var viewer = new DocumentViewerViewModel(_dialog, report.Title, file);
        _dialog.CreateDialog(viewer).Dismissible().Show();
        _ = viewer.LoadAsync();
    }

    [RelayCommand]
    private async Task ExportReport(Control? anchor)
    {
        if (SelectedSession?.Id is not { } id || _unit is null || _site is null) return;
        var session = TestManager.GetSession(id);
        if (session is null) return;
        try
        {
            var data = new TestReportData(_site, _unit, session, TestReportService.ProtocolFor(session));
            var saved = await ExportService.SaveAsync(anchor, "Export test report",
                TestReportService.DefaultFileName(_site, _unit, session), ExportService.PdfFile,
                async () =>
                {
                    var withImages = await ReportImages.AttachAsync(data);
                    return await Task.Run(() => TestReportService.GeneratePdf(withImages with { Letterhead = PracticeBrandManager.LoadLetterhead() }));
                });
            if (saved is not null) _notify("Testing", $"Report saved to {saved}", true);
        }
        catch (Exception e)
        {
            _notify("Testing", $"Could not export the report: {e.Message}", false);
        }
    }

    private async Task<(string Title, string FileName, byte[] Pdf)?> CreateReport()
    {
        if (SelectedSession?.Id is not { } id || _unit is null || _site is null) return null;
        try
        {
            var session = TestManager.GetSession(id) ?? throw new InvalidOperationException("The test no longer exists.");
            var data = await ReportImages.AttachAsync(new TestReportData(_site, _unit, session, TestReportService.ProtocolFor(session)));
            var pdf = await Task.Run(() => TestReportService.GeneratePdf(data with { Letterhead = PracticeBrandManager.LoadLetterhead() }));
            return ($"{session.TestType} · {session.TestDateDisplay}", TestReportService.DefaultFileName(_site, _unit, session), pdf);
        }
        catch (Exception e)
        {
            _notify("Testing", $"Could not create the report: {e.Message}", false);
            return null;
        }
    }

    // ================================================================== Performance tab

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasPerformance), nameof(ShowNoPerformance))]
    private IReadOnlyList<TestAverage> _performanceTests = Array.Empty<TestAverage>();

    [ObservableProperty] private IReadOnlyList<StatTile> _performanceTiles = Array.Empty<StatTile>();

    /// <summary>The Performance tab's tests that are in the unit's current suite (all of them when the unit has no suite), listed first.</summary>
    [ObservableProperty] private IReadOnlyList<TestAverage> _inSuiteTests = Array.Empty<TestAverage>();

    /// <summary>Tests with results but no longer in the unit's current suite, listed below the rest under "No longer in suite".</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasNoLongerInSuite))]
    private IReadOnlyList<TestAverage> _noLongerInSuiteTests = Array.Empty<TestAverage>();

    /// <summary>True when the "No longer in suite" group has a result; the group is hidden otherwise.</summary>
    public bool HasNoLongerInSuite => NoLongerInSuiteTests.Count > 0;

    public bool HasPerformance => PerformanceTests.Count > 0;
    public bool ShowNoPerformance => HasUnit && !HasPerformance;

    /// <summary>Tests with numeric results, for the chart's test picker.</summary>
    [ObservableProperty] private IReadOnlyList<TestAverage> _chartTests = Array.Empty<TestAverage>();

    [ObservableProperty] private TestAverage? _selectedChartTest;

    [ObservableProperty] private ISeries[] _historySeries = Array.Empty<ISeries>();
    [ObservableProperty] private Axis[] _historyXAxes = Array.Empty<Axis>();
    [ObservableProperty] private Axis[] _historyYAxes = Array.Empty<Axis>();
    [ObservableProperty] private IReadOnlyList<ChartKey> _historyKey = Array.Empty<ChartKey>();

    [ObservableProperty] private ISeries[] _passRateSeries = Array.Empty<ISeries>();
    [ObservableProperty] private Axis[] _passRateXAxes = Array.Empty<Axis>();
    [ObservableProperty] private Axis[] _passRateYAxes = Array.Empty<Axis>();

    private void ClearPerformance()
    {
        PerformanceTests = Array.Empty<TestAverage>();
        InSuiteTests = Array.Empty<TestAverage>();
        NoLongerInSuiteTests = Array.Empty<TestAverage>();
        PerformanceTiles = Array.Empty<StatTile>();
        ChartTests = Array.Empty<TestAverage>();
        SelectedChartTest = null;
        PassRateSeries = Array.Empty<ISeries>();
    }

    private void EnsurePerformance()
    {
        if (_performanceBuilt || _unit?.id is not { } id) return;
        if (_unitResults is { } known)
        {
            BuildPerformance(known);
            return;
        }

        // Not marked built until the read has worked, so opening the tab again tries again.
        _ = Loading.Run("this unit's test results", () => TestManager.GetResults(new[] { id }), results =>
        {
            _unitResults = results;
            BuildPerformance(results);
        });
    }

    /// <summary>
    /// The resolved suite the history joins use: the unit's current suite assignment, unless a suite was set here
    /// (tests do that). Null when the unit has no suite, and then ids are used as they are.
    /// </summary>
    internal ResolvedSuite? HistorySuite
    {
        get => _historySuite ?? Assignment?.Assignment?.Resolved;
        set => _historySuite = value;
    }

    private ResolvedSuite? _historySuite;

    /// <summary>Joins a test's previous ids (<c>ResolvedSuite.IdsOf</c>); null when the unit has no suite.</summary>
    private Func<string, IReadOnlyList<string>>? IdsOf => HistorySuite is { } suite ? suite.IdsOf : null;

    /// <summary>True when the suite lists this test, or left it out of this unit on purpose (a condition), so it is not "No longer in suite".</summary>
    private static bool IsInSuite(ResolvedSuite suite, string testId) =>
        suite.Find(testId) is not null || suite.LeftOutIds.Contains(testId, StringComparer.OrdinalIgnoreCase);

    private void BuildPerformance(List<ResultPoint> results)
    {
        _performanceBuilt = true;
        var tests = TestStatistics.Summarize(results, IdsOf);
        PerformanceTests = tests;
        var suite = HistorySuite;
        InSuiteTests = suite is null ? tests : tests.Where(t => IsInSuite(suite, t.TestId)).ToList();
        NoLongerInSuiteTests = suite is null ? Array.Empty<TestAverage>() : tests.Where(t => !IsInSuite(suite, t.TestId)).ToList();
        var c = CultureInfo.CurrentCulture;
        var sessions = results.Select(r => r.SessionId).Distinct().Count();
        var last = results.Count == 0 ? (DateTime?)null : results.Max(r => r.Date);
        var latestSession = results.Where(r => r.Date == last).Select(r => r.SessionId).DefaultIfEmpty().Max();
        var latestResults = results.Where(r => r.SessionId == latestSession).ToList();
        PerformanceTiles = new[]
        {
            new StatTile("Completed tests", sessions.ToString(c), "All years"),
            new StatTile("Last tested", last?.ToString("d", c) ?? "—", latestResults.Count == 0
                ? "—"
                : TestStatus.Overall(latestResults.Select(r => r.Status))),
            new StatTile("Latest within limits", Percent(TestStatistics.PassRate(latestResults)), "Most recent test"),
            new StatTile("All-time within limits", Percent(TestStatistics.PassRate(results)), "Every completed test")
        };

        ChartTests = tests.Where(t => t.IsNumeric).ToList();
        SelectedChartTest = ChartTests.FirstOrDefault();
        BuildUnitPassRate(tests);
    }

    partial void OnSelectedChartTestChanged(TestAverage? value) => BuildHistory(value);

    private void BuildHistory(TestAverage? test)
    {
        HistorySeries = Array.Empty<ISeries>();
        HistoryKey = Array.Empty<ChartKey>();
        if (test is null) return;

        var ids = IdsOf?.Invoke(test.TestId) ?? new[] { test.TestId };
        var points = UnitResults.Where(r => ids.Contains(r.TestId, StringComparer.OrdinalIgnoreCase) && r.Value is not null &&
                                            r.Status is TestStatus.Pass or TestStatus.Fail or TestStatus.Recorded)
            .OrderBy(r => r.Date).ToList();
        if (points.Count == 0) return;

        var series = new List<ISeries> { ChartStyle.Line("This unit", points.Select(p => p.Value)) };
        var key = new List<ChartKey> { new("This unit", ChartStyle.Primary) };
        ChartStyle.AddLimits(series, key, test.LimitMin, test.LimitMax, points.Count);
        HistorySeries = series.ToArray();
        HistoryKey = key;
        HistoryXAxes = new[] { ChartStyle.Axis(points.Select(p => p.Date.ToString("yyyy-MM", CultureInfo.InvariantCulture)).ToArray()) };
        HistoryYAxes = new[] { ChartStyle.Axis() };
    }

    private void BuildUnitPassRate(IReadOnlyList<TestAverage> tests)
    {
        var rows = tests.Where(t => t.PassRate is not null).Reverse().ToList();
        if (rows.Count == 0) return;
        PassRateSeries = new ISeries[] { ChartStyle.Rows("Within limits", rows.Select(t => (double?)Math.Round(t.PassRate!.Value * 100, 1))) };
        PassRateYAxes = new[] { ChartStyle.Axis(rows.Select(t => ChartStyle.ShortName(t.TestName, 26)).ToArray()) };
        var x = ChartStyle.Axis(labeler: v => v.ToString("0", CultureInfo.CurrentCulture) + " %");
        x.MinLimit = 0;
        x.MaxLimit = 100;
        PassRateXAxes = new[] { x };
    }

    // ================================================================== Reference Comparisons tab

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowComparisonMessage))]
    private string _comparisonMessage = string.Empty;

    public bool ShowComparisonMessage => ComparisonMessage.Length > 0;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasComparison))]
    private IReadOnlyList<ComparisonRow> _comparisonRows = Array.Empty<ComparisonRow>();

    public bool HasComparison => ComparisonRows.Count > 0;

    [ObservableProperty] private string _comparisonSummary = string.Empty;
    [ObservableProperty] private IReadOnlyList<StatTile> _comparisonTiles = Array.Empty<StatTile>();

    [ObservableProperty] private ISeries[] _deviationSeries = Array.Empty<ISeries>();
    [ObservableProperty] private Axis[] _deviationXAxes = Array.Empty<Axis>();
    [ObservableProperty] private Axis[] _deviationYAxes = Array.Empty<Axis>();

    [ObservableProperty] private ComparisonRow? _selectedComparison;
    [ObservableProperty] private ISeries[] _trendSeries = Array.Empty<ISeries>();
    [ObservableProperty] private Axis[] _trendXAxes = Array.Empty<Axis>();
    [ObservableProperty] private Axis[] _trendYAxes = Array.Empty<Axis>();
    [ObservableProperty] private IReadOnlyList<ChartKey> _trendKey = Array.Empty<ChartKey>();

    private List<ResultPoint> _fleetResults = new();

    private void ClearComparison()
    {
        ComparisonRows = Array.Empty<ComparisonRow>();
        ComparisonTiles = Array.Empty<StatTile>();
        ComparisonSummary = string.Empty;
        ComparisonMessage = string.Empty;
        DeviationSeries = Array.Empty<ISeries>();
        SelectedComparison = null;
        _fleetResults = new List<ResultPoint>();
    }

    private void EnsureComparison()
    {
        if (_comparisonBuilt || _unit is not { id: { } unitId } unit) return;

        var group = ModalityGroup.ForModality(unit.Modality)?.Name;
        if (group is null)
        {
            _comparisonBuilt = true;
            ComparisonMessage = "This unit's modality has no reference models to compare with.";
            return;
        }

        if (unit.ReferenceModelID is null)
        {
            _comparisonBuilt = true;
            ComparisonMessage = "This unit isn't linked to a reference model. Edit the unit and choose its make and model " +
                                "from the Resources list to compare it with other units of its kind.";
            return;
        }

        // Not marked built until the reads have worked, so opening the tab again tries again.
        var known = _unitResults;
        _ = Loading.Run("the comparison with this model's other units",
            () =>
            {
                var units = PerformanceAverages.FindUnits(group, unit.ReferenceModelID, unit.Make, unit.Model);
                return (Fleet: units,
                    UnitResults: known ?? TestManager.GetResults(new[] { unitId }),
                    FleetResults: TestManager.GetResults(units.Select(u => u.UnitId).ToList()));
            },
            data => BuildComparison(unit, data.Fleet, data.UnitResults, data.FleetResults));
    }

    private void BuildComparison(Units unit,List<PerformanceAverages.UnitRef> fleet, List<ResultPoint> unitResults,
        List<ResultPoint> fleetResults)
    {
        _comparisonBuilt = true;
        _unitResults = unitResults;
        _fleetResults = fleetResults;
        var unitTests = TestStatistics.Summarize(UnitResults, IdsOf).ToDictionary(t => t.TestId, StringComparer.OrdinalIgnoreCase);
        var fleetTests = TestStatistics.Summarize(_fleetResults, IdsOf);
        var sites = fleet.Select(u => u.SiteId).Distinct().Count();
        var testedUnits = _fleetResults.Select(r => r.UnitId).Distinct().Count();

        ComparisonSummary =
            $"Compared with all {fleet.Count} {Plural(fleet.Count, "unit")} of the {unit.Make} {unit.Model} in Olympus " +
            $"({testedUnits} tested, across {sites} {Plural(sites, "site")}), including this one.";

        if (unitTests.Count == 0)
        {
            ComparisonMessage = "This unit has no completed tests yet, so there is nothing to compare.";
            return;
        }

        ComparisonRows = fleetTests.Where(f => unitTests.ContainsKey(f.TestId))
            .Select(f => new ComparisonRow(unitTests[f.TestId], f))
            .ToList();

        var c = CultureInfo.CurrentCulture;
        var unitRate = TestStatistics.PassRate(UnitResults);
        var fleetRate = TestStatistics.PassRate(_fleetResults);
        var outliers = ComparisonRows.Count(r => r.ZScore is { } z && Math.Abs(z) >= 2);
        ComparisonTiles = new[]
        {
            new StatTile("Units of this model", fleet.Count.ToString(c), $"At {sites} {Plural(sites, "site")}"),
            new StatTile("This unit within limits", Percent(unitRate), "All completed tests"),
            new StatTile("Model within limits", Percent(fleetRate), "All units, all tests"),
            new StatTile("Unusual results", outliers.ToString(c), "2+ SD from the model")
        };

        BuildDeviationChart();
        SelectedComparison = ComparisonRows.FirstOrDefault(r => r.Fleet.IsNumeric);
    }

    private void BuildDeviationChart()
    {
        var rows = ComparisonRows.Where(r => r.ZScore is not null).Reverse().ToList();
        if (rows.Count == 0) return;
        DeviationSeries = new ISeries[]
        {
            ChartStyle.Rows("Difference from the model average", rows.Select(r => (double?)Math.Round(r.ZScore!.Value, 2)))
        };
        DeviationYAxes = new[] { ChartStyle.Axis(rows.Select(r => ChartStyle.ShortName(r.TestName, 26)).ToArray()) };
        var x = ChartStyle.Axis(labeler: v => v.ToString("+0.#;−0.#;0", CultureInfo.CurrentCulture) + " SD");
        var extent = Math.Max(3, Math.Ceiling(rows.Max(r => Math.Abs(r.ZScore!.Value))));
        x.MinLimit = -extent;
        x.MaxLimit = extent;
        DeviationXAxes = new[] { x };
    }

    partial void OnSelectedComparisonChanged(ComparisonRow? value) => BuildTrend(value);

    /// <summary>The unit's yearly average for a test, against the yearly average of every unit of the model.</summary>
    private void BuildTrend(ComparisonRow? row)
    {
        TrendSeries = Array.Empty<ISeries>();
        TrendKey = Array.Empty<ChartKey>();
        if (row is null || !row.Fleet.IsNumeric) return;

        var unitYears = TestStatistics.ByYear(UnitResults, row.TestId, IdsOf).ToDictionary(y => y.Year);
        var fleetYears = TestStatistics.ByYear(_fleetResults, row.TestId, IdsOf).ToDictionary(y => y.Year);
        var years = unitYears.Keys.Union(fleetYears.Keys).OrderBy(y => y).ToList();
        if (years.Count == 0) return;

        var series = new List<ISeries>
        {
            ChartStyle.Line("Model average", years.Select(y => fleetYears.TryGetValue(y, out var p) ? p.Mean : (double?)null),
                ChartStyle.Secondary),
            ChartStyle.Line("This unit", years.Select(y => unitYears.TryGetValue(y, out var p) ? p.Mean : (double?)null))
        };
        var key = new List<ChartKey> { new("This unit", ChartStyle.Primary), new("Model average", ChartStyle.Secondary) };
        ChartStyle.AddLimits(series, key, row.Fleet.LimitMin, row.Fleet.LimitMax, years.Count);
        TrendSeries = series.ToArray();
        TrendKey = key;
        TrendXAxes = new[] { ChartStyle.Axis(years.Select(y => y.ToString(CultureInfo.InvariantCulture)).ToArray()) };
        TrendYAxes = new[] { ChartStyle.Axis() };
    }

    private static string Percent(double? rate) =>
        rate is { } r ? (r * 100).ToString("0", CultureInfo.CurrentCulture) + " %" : "—";

    private static string Plural(int n, string word) => n == 1 ? word : word + "s";
}

/// <summary>One test on the Reference Comparisons tab: this unit's average against the model's.</summary>
public sealed record ComparisonRow(TestAverage Unit, TestAverage Fleet)
{
    public string TestId => Fleet.TestId;
    public string TestName => Fleet.TestName;
    public string DisplayName => Fleet.DisplayName;
    public string LimitText => Fleet.LimitText;
    public string UnitMean => Unit.IsNumeric ? Unit.MeanText : "—";
    public string FleetMean => Fleet.IsNumeric ? Fleet.MeanText : "—";
    public string FleetSd => Fleet.IsNumeric ? Fleet.StandardDeviationText : "—";
    public string UnitPassRate => Unit.PassRateText;
    public string FleetPassRate => Fleet.PassRateText;
    public double? ZScore => TestStatistics.ZScore(Unit.Mean, Fleet);

    public string DifferenceText => Unit.Mean is { } u && Fleet.Mean is { } f
        ? (u - f >= 0 ? "+" : "−") + TestFormat.Number(Math.Abs(u - f), Fleet.Decimals) +
          (ZScore is { } z ? $" ({z.ToString("+0.0;−0.0;0.0", CultureInfo.CurrentCulture)} SD)" : "")
        : "—";

    /// <summary>The unit's average is 2 or more standard deviations from the model's.</summary>
    public bool IsUnusual => ZScore is { } z && Math.Abs(z) >= 2;

    public string Flag => IsUnusual ? "Unusual" : "";
}

/// <summary>
/// Signs a completed test, or (through the general constructor) another signed record such as a shielding
/// verification. The physicist's name and credentials are filled in from their account and can be changed.
/// </summary>
public partial class SignTestViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Action<string, string> _sign;

    public SignTestViewModel(DialogManager dialog, TestSession session)
        : this(dialog, "Sign Test", $"{session.TestType} of {session.TestDateDisplay} · {session.OverallResult}", session.Physicist,
            (by, credentials) => TestManager.Sign(session.Id!.Value, by, credentials))
    {
    }

    /// <summary>Signs any record: <paramref name="sign"/> receives the name and credentials and may throw to refuse.</summary>
    public SignTestViewModel(DialogManager dialog, string title, string summary, string? defaultSigner, Action<string, string> sign)
    {
        _dialog = dialog;
        _sign = sign;
        Title = title;
        Summary = summary;
        _signedBy = Olympus_2.Data.GlobalConfig.currentUser?.DisplayName ?? defaultSigner;
        _credentials = Olympus_2.Data.GlobalConfig.currentUser?.Title;
    }

    public string Title { get; }
    public string Summary { get; }

    [ObservableProperty] private string? _signedBy;
    [ObservableProperty] private string? _credentials;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    [RelayCommand]
    private void Sign()
    {
        ValidationMessage = null;
        if (string.IsNullOrWhiteSpace(SignedBy))
        {
            ValidationMessage = "Enter the name of the physicist signing the test.";
            return;
        }

        if (string.IsNullOrWhiteSpace(Credentials))
        {
            ValidationMessage = "Enter the physicist's credentials (for example DABR, MS).";
            return;
        }

        try
        {
            _sign(SignedBy.Trim(), Credentials.Trim());
        }
        catch (Exception e) when (e is Microsoft.Data.Sqlite.SqliteException or UnauthorizedAccessException or InvalidOperationException
                                       or ArgumentException)
        {
            ValidationMessage = e.Message;
            return;
        }

        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
